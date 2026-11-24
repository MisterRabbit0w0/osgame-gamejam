using Shopkeeper.Core.Models;

namespace Shopkeeper.Core.Systems;

public static class GameDataValidator
{
    public static List<string> Validate(GameDataRepository repo)
    {
        var errors = new List<string>();

        foreach (var comm in repo.Commissions.Values)
        {
            foreach (var input in comm.Inputs)
            {
                if (!repo.Items.ContainsKey(input.ItemId))
                {
                    errors.Add($"Commission '{comm.Id}' references unknown input item '{input.ItemId}'.");
                }
                if (input.Quantity <= 0)
                {
                    errors.Add($"Commission '{comm.Id}' has non-positive quantity {input.Quantity} for '{input.ItemId}'.");
                }
            }
            if (!repo.Items.ContainsKey(comm.OutputItemId))
            {
                errors.Add($"Commission '{comm.Id}' references unknown output item '{comm.OutputItemId}'.");
            }
        }

        foreach (var mail in repo.Mails.Values)
        {
            if (!string.IsNullOrWhiteSpace(mail.AttachedItemId) && !repo.Items.ContainsKey(mail.AttachedItemId))
            {
                errors.Add($"Mail '{mail.Id}' references unknown attached item '{mail.AttachedItemId}'.");
            }
        }

        var knownPortraitKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var customer in repo.Customers.Values)
        {
            if (string.IsNullOrWhiteSpace(customer.PortraitKey) || !DialoguePortraitRules.IsValidKeyFormat(customer.PortraitKey))
            {
                errors.Add($"Customer '{customer.Id}' has invalid portraitKey '{customer.PortraitKey}'.");
            }
            else
            {
                knownPortraitKeys.Add(customer.PortraitKey.Trim());
            }

            foreach (var itemId in customer.SellPoolItemIds)
            {
                if (!repo.Items.ContainsKey(itemId))
                {
                    errors.Add($"Customer '{customer.Id}' sellPool references unknown item '{itemId}'.");
                }
            }
            foreach (var itemId in customer.BuyPoolItemIds)
            {
                if (!repo.Items.ContainsKey(itemId))
                {
                    errors.Add($"Customer '{customer.Id}' buyPool references unknown item '{itemId}'.");
                }
            }
        }

        foreach (var evt in repo.ScheduledVisits)
        {
            if (!repo.Customers.ContainsKey(evt.CustomerId))
            {
                errors.Add($"Schedule '{evt.Id}' references unknown customer '{evt.CustomerId}'.");
            }
            if (!repo.Dialogues.ContainsKey(evt.DialogueId))
            {
                errors.Add($"Schedule '{evt.Id}' references unknown dialogue '{evt.DialogueId}'.");
            }
            if (!string.IsNullOrWhiteSpace(evt.RequireInventoryItemId) && !repo.Items.ContainsKey(evt.RequireInventoryItemId))
            {
                errors.Add($"Schedule '{evt.Id}' references unknown inventory item '{evt.RequireInventoryItemId}'.");
            }
        }

        foreach (var graph in repo.Dialogues.Values)
        {
            if (!graph.Nodes.ContainsKey(graph.EntryNodeId))
            {
                errors.Add($"Dialogue '{graph.Id}' entryNodeId '{graph.EntryNodeId}' does not exist.");
            }

            foreach (var (nodeKey, node) in graph.Nodes)
            {
                if (!string.Equals(nodeKey, node.Id, StringComparison.Ordinal))
                {
                    errors.Add($"Dialogue '{graph.Id}' node key '{nodeKey}' mismatches node.Id '{node.Id}'.");
                }
                if (!string.IsNullOrWhiteSpace(node.PortraitKey) &&
                    !DialoguePortraitRules.IsKnownPortraitKey(node.PortraitKey, knownPortraitKeys))
                {
                    errors.Add($"Dialogue '{graph.Id}' node '{node.Id}' references unknown or invalid portraitKey '{node.PortraitKey}'.");
                }
                if (!DialoguePortraitRules.IsAllowedExpression(node.Expression))
                {
                    var allowed = string.Join(", ", DialoguePortraitRules.CanonicalExpressions);
                    errors.Add($"Dialogue '{graph.Id}' node '{node.Id}' has unknown expression '{node.Expression}'. Allowed: {allowed}.");
                }
                if (!string.IsNullOrWhiteSpace(node.NextNodeId) && !graph.Nodes.ContainsKey(node.NextNodeId))
                {
                    errors.Add($"Dialogue '{graph.Id}' node '{node.Id}' references missing nextNodeId '{node.NextNodeId}'.");
                }

                ValidateActions(repo, $"Dialogue '{graph.Id}' node '{node.Id}'", node.OnEnterActions, errors);

                for (int i = 0; i < node.Choices.Count; i++)
                {
                    var choice = node.Choices[i];
                    var ctx = $"Dialogue '{graph.Id}' node '{node.Id}' choice #{i + 1}";
                    if (string.IsNullOrWhiteSpace(choice.Text))
                    {
                        errors.Add($"{ctx} has empty text.");
                    }
                    if (!string.IsNullOrWhiteSpace(choice.NextNodeId) && !graph.Nodes.ContainsKey(choice.NextNodeId))
                    {
                        errors.Add($"{ctx} references missing nextNodeId '{choice.NextNodeId}'.");
                    }
                    if (!string.IsNullOrWhiteSpace(choice.RequireItemId) && !repo.Items.ContainsKey(choice.RequireItemId))
                    {
                        errors.Add($"{ctx} references unknown requireItemId '{choice.RequireItemId}'.");
                    }
                    ValidateActions(repo, ctx, choice.Actions, errors);
                }
            }
        }

        if (string.IsNullOrWhiteSpace(repo.Endings.Bankruptcy.Title) ||
            string.IsNullOrWhiteSpace(repo.Endings.Bankruptcy.LeadParagraph))
        {
            errors.Add("Endings.Bankruptcy is missing title or leadParagraph.");
        }
        if (string.IsNullOrWhiteSpace(repo.Endings.GoodEnding.Title) ||
            string.IsNullOrWhiteSpace(repo.Endings.GoodEnding.LeadParagraph))
        {
            errors.Add("Endings.GoodEnding is missing title or leadParagraph.");
        }
        if (repo.NarrativeTexts.SonEveningReflections.Count == 0 ||
            repo.NarrativeTexts.SonEveningReflections.All(r => r.MinPerspective > 0))
        {
            errors.Add("NarrativeTexts.SonEveningReflections must include a baseline reflection with minPerspective <= 0.");
        }

        return errors;
    }

    private static void ValidateActions(
        GameDataRepository repo,
        string context,
        List<DialogueActionDef> actions,
        List<string> errors)
    {
        foreach (var act in actions)
        {
            switch (act.Type)
            {
                case DialogueActionType.GivePlayerItem:
                case DialogueActionType.TakePlayerItem:
                    if (!repo.Items.ContainsKey(act.Target))
                    {
                        errors.Add($"{context} action {act.Type} references unknown item '{act.Target}'.");
                    }
                    break;
                case DialogueActionType.GiveMemorial:
                    if (!repo.Items.TryGetValue(act.Target, out var memItem))
                    {
                        errors.Add($"{context} action GiveMemorial references unknown item '{act.Target}'.");
                    }
                    else if (!memItem.IsMemorial)
                    {
                        errors.Add($"{context} action GiveMemorial targets non-memorial item '{act.Target}'.");
                    }
                    break;
                case DialogueActionType.UnlockCommission:
                    if (!repo.Commissions.ContainsKey(act.Target))
                    {
                        errors.Add($"{context} action UnlockCommission references unknown commission '{act.Target}'.");
                    }
                    break;
                case DialogueActionType.SetFlag:
                case DialogueActionType.ClearFlag:
                case DialogueActionType.AddFlagCounter:
                case DialogueActionType.AdvanceQuest:
                    if (string.IsNullOrWhiteSpace(act.Target))
                    {
                        errors.Add($"{context} action {act.Type} has empty target.");
                    }
                    break;
            }
        }
    }
}
