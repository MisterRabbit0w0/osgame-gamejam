using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;

namespace Shopkeeper.Core.Systems;

public sealed class EvaluatedChoice
{
    public int Index { get; init; }
    public DialogueChoiceDef Definition { get; init; } = new();
    public bool IsAvailable { get; init; }
    public string? UnavailableReason { get; init; }
}

public sealed class ActiveDialogueState
{
    public DialogueGraphDef Graph { get; init; } = new();
    public DialogueNodeDef CurrentNode { get; set; } = new();
    public List<EvaluatedChoice> Choices { get; set; } = new();
}

public sealed class NarrativeRunner
{
    private readonly EconomySystem _economy;

    public NarrativeRunner(EconomySystem economy)
    {
        _economy = economy;
    }

    public ActiveDialogueState? StartDialogue(
        string dialogueId,
        GameState state,
        GameDataRepository data,
        List<string> notifications)
    {
        var graph = data.GetDialogue(dialogueId);
        if (graph is null || !graph.Nodes.TryGetValue(graph.EntryNodeId, out var entry))
        {
            return null;
        }

        var active = new ActiveDialogueState
        {
            Graph = graph,
            CurrentNode = entry
        };
        ExecuteActions(entry.OnEnterActions, state, data, notifications);
        active.Choices = EvaluateChoices(entry, state, data);
        return active;
    }

    /// <summary>
    /// Restores an in-progress dialogue (e.g. after Save/Load) without re-executing OnEnterActions.
    /// </summary>
    public ActiveDialogueState? ResumeDialogue(
        string dialogueId,
        string? nodeId,
        GameState state,
        GameDataRepository data)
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
        if (node is null && !graph.Nodes.TryGetValue(graph.EntryNodeId, out node))
        {
            return null;
        }

        var active = new ActiveDialogueState
        {
            Graph = graph,
            CurrentNode = node
        };
        active.Choices = EvaluateChoices(node, state, data);
        return active;
    }

    public void RefreshChoices(ActiveDialogueState active, GameState state, GameDataRepository data)
    {
        active.Choices = EvaluateChoices(active.CurrentNode, state, data);
    }

    public bool Advance(
        ActiveDialogueState active,
        GameState state,
        GameDataRepository data,
        List<string> notifications)
    {
        if (active.Choices.Count > 0)
        {
            return true;
        }
        return MoveToNode(active, active.CurrentNode.NextNodeId, state, data, notifications);
    }

    public bool SelectChoice(
        ActiveDialogueState active,
        int visibleChoiceIndex,
        GameState state,
        GameDataRepository data,
        List<string> notifications)
    {
        // Re-evaluate choices immediately in case cash or inventory changed (e.g. via commission/mail overlay).
        active.Choices = EvaluateChoices(active.CurrentNode, state, data);

        if (visibleChoiceIndex < 0 || visibleChoiceIndex >= active.Choices.Count)
        {
            return true;
        }

        var choice = active.Choices[visibleChoiceIndex];
        if (!choice.IsAvailable)
        {
            return true;
        }

        ExecuteActions(choice.Definition.Actions, state, data, notifications);
        return MoveToNode(active, choice.Definition.NextNodeId, state, data, notifications);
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

        active.CurrentNode = nextNode;
        ExecuteActions(nextNode.OnEnterActions, state, data, notifications);
        active.Choices = EvaluateChoices(nextNode, state, data);
        return true;
    }

    private List<EvaluatedChoice> EvaluateChoices(
        DialogueNodeDef node,
        GameState state,
        GameDataRepository data)
    {
        var result = new List<EvaluatedChoice>();
        for (int i = 0; i < node.Choices.Count; i++)
        {
            var c = node.Choices[i];
            if (c.RequiredFlags.Any(f => !state.Story.HasFlag(f))) continue;
            if (c.ForbiddenFlags.Any(f => state.Story.HasFlag(f))) continue;

            bool available = true;
            string? reason = null;

            if (!string.IsNullOrWhiteSpace(c.RequireItemId) &&
                _economy.GetItemCount(state, c.RequireItemId) <= 0)
            {
                available = false;
                var name = data.GetItem(c.RequireItemId)?.Name ?? c.RequireItemId;
                reason = $"需要「{name}」";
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
                }
                foreach (var (reqId, reqQty) in requiredItems)
                {
                    if (_economy.GetItemCount(state, reqId) < reqQty)
                    {
                        available = false;
                        var name = data.GetItem(reqId)?.Name ?? reqId;
                        reason = reqQty > 1 ? $"需要「{name}」x{reqQty}" : $"需要「{name}」";
                        break;
                    }
                }
            }

            if (available && c.RequireItemCategory.HasValue &&
                _economy.GetSellableItemsInCategory(state, data, c.RequireItemCategory.Value).Count == 0)
            {
                available = false;
                reason = "缺少对应类别物品";
            }

            if (available)
            {
                var cashOutflow = c.Actions
                    .Where(a => a.Type == DialogueActionType.AdjustCash && a.Amount < 0)
                    .Sum(a => -a.Amount);
                var minCash = Math.Max(c.RequireMinCash ?? 0, cashOutflow);
                if (minCash > 0 && state.Cash < minCash)
                {
                    available = false;
                    reason = $"需要现金 ¥{minCash}";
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
        return result;
    }

    private void ExecuteActions(
        List<DialogueActionDef> actions,
        GameState state,
        GameDataRepository data,
        List<string> notifications)
    {
        foreach (var act in actions)
        {
            switch (act.Type)
            {
                case DialogueActionType.SetFlag:
                    state.Story.SetFlag(act.Target, act.Amount == 0 ? 1 : act.Amount);
                    break;
                case DialogueActionType.ClearFlag:
                    state.Story.ClearFlag(act.Target);
                    break;
                case DialogueActionType.AddFlagCounter:
                    state.Story.AddFlag(act.Target, act.Amount);
                    break;
                case DialogueActionType.GivePlayerItem:
                    _economy.AddItem(state, act.Target, Math.Max(1, act.Amount));
                    notifications.Add($"获得物品「{data.GetItem(act.Target)?.Name ?? act.Target}」");
                    break;
                case DialogueActionType.TakePlayerItem:
                    if (_economy.RemoveItem(state, act.Target, Math.Max(1, act.Amount)))
                    {
                        notifications.Add($"交付物品「{data.GetItem(act.Target)?.Name ?? act.Target}」");
                    }
                    break;
                case DialogueActionType.GiveMemorial:
                    _economy.AddMemorial(state, act.Target);
                    notifications.Add($"店墙陈列了留念物「{data.GetItem(act.Target)?.Name ?? act.Target}」");
                    break;
                case DialogueActionType.AdjustCash:
                    _economy.AdjustCash(state, act.Amount);
                    notifications.Add(act.Amount >= 0 ? $"现金 +¥{act.Amount}" : $"现金 -¥{-act.Amount}");
                    break;
                case DialogueActionType.UnlockCommission:
                    state.UnlockedCommissions.Add(act.Target);
                    notifications.Add($"解锁新委托「{data.GetCommission(act.Target)?.Title ?? act.Target}」");
                    break;
                case DialogueActionType.AdvanceQuest:
                    state.Story.QuestStages[act.Target] = act.Amount;
                    break;
                case DialogueActionType.SetSonPerspective:
                    state.Story.SonPerspective = Math.Max(state.Story.SonPerspective, act.Amount);
                    break;
                case DialogueActionType.RecordNeighborHelp:
                    state.Story.NeighborHelpCount += Math.Max(1, act.Amount);
                    break;
            }
        }
    }
}
