using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;

namespace Shopkeeper.Core.Systems;

public sealed class EvaluatedChoice
{
    public int Index { get; init; }
    public DialogueChoiceDef Definition { get; init; } = new();
    public bool IsAvailable { get; init; }
    public string? UnavailableReason { get; init; }
    public bool IsFallback { get; init; }
}

public sealed class ActiveDialogueState
{
    public DialogueGraphDef Graph { get; init; } = new();
    public DialogueNodeDef CurrentNode { get; set; } = new();
    public List<EvaluatedChoice> Choices { get; set; } = new();
    public IReadOnlyDictionary<string, string>? InheritedVars { get; init; }
}

public sealed class NarrativeRunner
{
    private const int MaxRouterHops = 16;

    private readonly EconomySystem _economy;
    private readonly StoryProcessor _story;

    public NarrativeRunner(EconomySystem economy, StoryProcessor? story = null)
    {
        _economy = economy;
        _story = story ?? new StoryProcessor(economy);
    }

    public ActiveDialogueState? StartDialogue(
        string dialogueId,
        GameState state,
        GameDataRepository data,
        List<string> notifications,
        string? entryNodeOverride = null,
        IReadOnlyDictionary<string, string>? inheritedVars = null)
    {
        var graph = data.GetDialogue(dialogueId);
        if (graph is null)
        {
            return null;
        }

        var entryId = ResolveEntryNodeId(graph, entryNodeOverride, state, data, inheritedVars);
        if (string.IsNullOrWhiteSpace(entryId) || !graph.Nodes.TryGetValue(entryId, out var entry))
        {
            return null;
        }

        var active = new ActiveDialogueState
        {
            Graph = graph,
            CurrentNode = entry,
            InheritedVars = inheritedVars
        };

        if (!EnterNodeWithAutoRouting(active, entry, state, data, notifications))
        {
            return null;
        }

        return active;
    }

    /// <summary>
    /// Restores an in-progress dialogue (e.g. after Save/Load) without re-executing OnEnterActions.
    /// </summary>
    public ActiveDialogueState? ResumeDialogue(
        string dialogueId,
        string? nodeId,
        GameState state,
        GameDataRepository data,
        IReadOnlyDictionary<string, string>? inheritedVars = null)
    {
        var graph = data.GetDialogue(dialogueId);
        if (graph is null)
        {
            return null;
        }

        DialogueNodeDef? node = null;
        if (!string.IsNullOrWhiteSpace(nodeId))
        {
            graph.Nodes.TryGetValue(nodeId, out node);
        }
        if (node is null)
        {
            var resolvedEntry = ResolveEntryNodeId(graph, null, state, data, inheritedVars);
            if (!string.IsNullOrWhiteSpace(resolvedEntry))
            {
                graph.Nodes.TryGetValue(resolvedEntry, out node);
            }
        }
        if (node is null && !graph.Nodes.TryGetValue(graph.EntryNodeId, out node))
        {
            return null;
        }

        var active = new ActiveDialogueState
        {
            Graph = graph,
            CurrentNode = node,
            InheritedVars = inheritedVars
        };

        var visited = new HashSet<string>(StringComparer.Ordinal);
        int hops = 0;
        while (true)
        {
            if (!visited.Add(node.Id))
            {
                return null;
            }

            active.CurrentNode = node;
            active.Choices = EvaluateChoices(node, state, data, inheritedVars);

            bool isSilentRouter = string.IsNullOrWhiteSpace(node.Text) &&
                                  active.Choices.Count == 0 &&
                                  (node.Branches.Count > 0 || !string.IsNullOrWhiteSpace(node.NextNodeId));
            if (!isSilentRouter)
            {
                return active;
            }

            if (hops >= MaxRouterHops)
            {
                return null;
            }

            var nextId = ResolveNextNodeId(node, state, data, inheritedVars);
            if (string.IsNullOrWhiteSpace(nextId) || !graph.Nodes.TryGetValue(nextId, out var nextNode))
            {
                return null;
            }

            node = nextNode;
            hops++;
        }
    }

    public void RefreshChoices(ActiveDialogueState active, GameState state, GameDataRepository data)
    {
        active.Choices = EvaluateChoices(active.CurrentNode, state, data, active.InheritedVars);
    }

    public bool Advance(
        ActiveDialogueState active,
        GameState state,
        GameDataRepository data,
        List<string> notifications)
    {
        if (active.Choices.Count > 0 && active.Choices.Any(c => c.IsAvailable))
        {
            return true;
        }

        var nextId = ResolveNextNodeId(active.CurrentNode, state, data, active.InheritedVars);
        return MoveToNode(active, nextId, state, data, notifications);
    }

    public bool SelectChoice(
        ActiveDialogueState active,
        int visibleChoiceIndex,
        GameState state,
        GameDataRepository data,
        List<string> notifications)
    {
        // Re-evaluate choices immediately in case cash or inventory changed (e.g. via commission/mail overlay).
        active.Choices = EvaluateChoices(active.CurrentNode, state, data, active.InheritedVars);

        if (visibleChoiceIndex < 0 || visibleChoiceIndex >= active.Choices.Count)
        {
            return true;
        }

        var choice = active.Choices[visibleChoiceIndex];
        if (!choice.IsAvailable)
        {
            return true;
        }

        _story.ExecuteActions(choice.Definition.Actions, state, data, notifications);
        return MoveToNode(active, choice.Definition.NextNodeId, state, data, notifications);
    }

    private string? ResolveEntryNodeId(
        DialogueGraphDef graph,
        string? entryNodeOverride,
        GameState state,
        GameDataRepository data,
        IReadOnlyDictionary<string, string>? inheritedVars)
    {
        if (!string.IsNullOrWhiteSpace(entryNodeOverride) && graph.Nodes.ContainsKey(entryNodeOverride))
        {
            return entryNodeOverride;
        }

        foreach (var branch in graph.EntryBranches)
        {
            if (_story.EvaluateDialogueBranch(branch, state, data, inheritedVars) &&
                !string.IsNullOrWhiteSpace(branch.NextNodeId) &&
                graph.Nodes.ContainsKey(branch.NextNodeId))
            {
                return branch.NextNodeId;
            }
        }

        return graph.EntryNodeId;
    }

    private string? ResolveNextNodeId(
        DialogueNodeDef node,
        GameState state,
        GameDataRepository data,
        IReadOnlyDictionary<string, string>? inheritedVars)
    {
        foreach (var branch in node.Branches)
        {
            if (_story.EvaluateDialogueBranch(branch, state, data, inheritedVars))
            {
                return branch.NextNodeId;
            }
        }

        return node.NextNodeId;
    }

    private bool MoveToNode(
        ActiveDialogueState active,
        string? nextNodeId,
        GameState state,
        GameDataRepository data,
        List<string> notifications)
    {
        if (string.IsNullOrWhiteSpace(nextNodeId) ||
            !active.Graph.Nodes.TryGetValue(nextNodeId, out var nextNode))
        {
            return false;
        }

        return EnterNodeWithAutoRouting(active, nextNode, state, data, notifications);
    }

    private bool EnterNodeWithAutoRouting(
        ActiveDialogueState active,
        DialogueNodeDef initialNode,
        GameState state,
        GameDataRepository data,
        List<string> notifications)
    {
        var current = initialNode;
        var visited = new HashSet<string>(StringComparer.Ordinal);
        int hops = 0;

        while (true)
        {
            if (!visited.Add(current.Id))
            {
                return false;
            }

            active.CurrentNode = current;
            _story.ExecuteActions(current.OnEnterActions, state, data, notifications);
            active.Choices = EvaluateChoices(current, state, data, active.InheritedVars);

            // Silent router node (empty text, no choices, has branches or next): auto-forward with cycle guard.
            bool isSilentRouter = string.IsNullOrWhiteSpace(current.Text) &&
                                  active.Choices.Count == 0 &&
                                  (current.Branches.Count > 0 || !string.IsNullOrWhiteSpace(current.NextNodeId));

            if (!isSilentRouter)
            {
                return true;
            }

            if (hops >= MaxRouterHops)
            {
                return false;
            }

            var nextId = ResolveNextNodeId(current, state, data, active.InheritedVars);
            if (string.IsNullOrWhiteSpace(nextId) || !active.Graph.Nodes.TryGetValue(nextId, out var nextNode))
            {
                return false;
            }

            current = nextNode;
            hops++;
        }
    }

    private List<EvaluatedChoice> EvaluateChoices(
        DialogueNodeDef node,
        GameState state,
        GameDataRepository data,
        IReadOnlyDictionary<string, string>? inheritedVars)
    {
        var result = new List<EvaluatedChoice>();
        for (int i = 0; i < node.Choices.Count; i++)
        {
            var c = node.Choices[i];
            if (!_story.EvaluateChoiceVisibility(c, state, data, inheritedVars)) continue;

            bool available = true;
            string? reason = null;
            int commissionFees = 0;

            if (!string.IsNullOrWhiteSpace(c.RequireItemId) &&
                _economy.GetItemCount(state, c.RequireItemId) <= 0)
            {
                available = false;
                var name = data.GetItem(c.RequireItemId)?.Name ?? c.RequireItemId;
                reason = $"缺 {name}";
            }

            if (available)
            {
                var requiredItems = new Dictionary<string, int>(StringComparer.Ordinal);
                foreach (var act in c.Actions)
                {
                    if (act.Type == DialogueActionType.TakePlayerItem && !string.IsNullOrWhiteSpace(act.Target))
                    {
                        var qty = Math.Max(1, act.Amount);
                        requiredItems[act.Target] = requiredItems.GetValueOrDefault(act.Target) + qty;
                    }
                    else if (act.Type == DialogueActionType.StartCommission)
                    {
                        var recipe = data.GetCommission(act.Target);
                        var check = _story.Commissions.CanStartCommission(state, data, act.Target);
                        if (!check.Success && check.ErrorCode != ActionErrorCode.InsufficientCash)
                        {
                            available = false;
                            reason = check.Message;
                            break;
                        }
                        if (recipe is null) continue;
                        commissionFees += recipe.Fee;
                        foreach (var input in recipe.Inputs)
                        {
                            requiredItems[input.ItemId] = requiredItems.GetValueOrDefault(input.ItemId) + input.Quantity;
                        }
                    }
                }
                foreach (var (reqId, reqQty) in requiredItems)
                {
                    if (_economy.GetItemCount(state, reqId) < reqQty)
                    {
                        available = false;
                        var name = data.GetItem(reqId)?.Name ?? reqId;
                        reason = reqQty > 1 ? $"缺 {name} ×{reqQty}" : $"缺 {name}";
                        break;
                    }
                }
            }

            if (available && c.RequireItemCategory.HasValue &&
                _economy.GetSellableItemsInCategory(state, data, c.RequireItemCategory.Value).Count == 0)
            {
                available = false;
                reason = "无此类现货";
            }

            if (available)
            {
                var cashOutflow = c.Actions
                    .Where(a => a.Type == DialogueActionType.AdjustCash && a.Amount < 0)
                    .Sum(a => -a.Amount);
                var minCash = Math.Max(c.RequireMinCash ?? 0, cashOutflow + commissionFees);
                if (minCash > 0 && state.Cash < minCash)
                {
                    available = false;
                    reason = $"需现金 ¥{minCash}";
                }
            }

            result.Add(new EvaluatedChoice
            {
                Index = result.Count,
                Definition = c,
                IsAvailable = available,
                UnavailableReason = reason
            });
        }

        // Runtime soft-lock prevention: if every visible choice is disabled (e.g. player lacks cash/items),
        // append a safe fallback exit choice so the dialogue can never lock the player permanently.
        if (result.Count > 0 && result.All(c => !c.IsAvailable))
        {
            var fallbackNext = ResolveNextNodeId(node, state, data, inheritedVars);
            result.Add(new EvaluatedChoice
            {
                Index = result.Count,
                Definition = new DialogueChoiceDef
                {
                    Text = "暂且作罢",
                    NextNodeId = fallbackNext
                },
                IsAvailable = true,
                UnavailableReason = null,
                IsFallback = true
            });
        }

        return result;
    }
}
