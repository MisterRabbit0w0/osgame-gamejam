using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Shopkeeper.Core.Models;

namespace Shopkeeper.Core.Systems;

public static partial class DialogueMarkdown
{
    private static readonly Regex NodeMetaRegex =
        new(@"^-\s*([a-zA-Z_]+)\s*:(.*)$", RegexOptions.Compiled);

    private static readonly Regex ChoiceHeaderRegex =
        new(@"^-\s*\[(.*)\](?:\s*->\s*(\S+))?\s*$", RegexOptions.Compiled);

    private static readonly Regex ChoiceMetaRegex =
        new(@"^\s+-\s*([a-zA-Z_]+)\s*:(.*)$", RegexOptions.Compiled);

    private static readonly Regex BranchSpecRegex =
        new(@"^(.+?)\s*->\s*(\S+)\s*$", RegexOptions.Compiled);

    public static DialogueGraphDef Parse(string markdown, string? fallbackId = null)
    {
        ArgumentNullException.ThrowIfNull(markdown);

        var rawLines = markdown.TrimStart('\uFEFF').Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var graph = new DialogueGraphDef
        {
            Id = fallbackId ?? "",
            EntryNodeId = "start"
        };

        int idx = 0;
        while (idx < rawLines.Length && (string.IsNullOrWhiteSpace(rawLines[idx]) || IsHtmlComment(rawLines[idx])))
        {
            idx++;
        }

        // Optional YAML-like frontmatter
        if (idx < rawLines.Length && rawLines[idx].Trim() == "---")
        {
            idx++;
            while (idx < rawLines.Length && rawLines[idx].Trim() != "---")
            {
                var fmLine = rawLines[idx].Trim();
                if (fmLine.Length > 0 && !fmLine.StartsWith('#') && !IsHtmlComment(fmLine))
                {
                    int colon = fmLine.IndexOf(':');
                    if (colon <= 0)
                    {
                        throw new FormatException($"Line {idx + 1}: Invalid frontmatter line '{fmLine}'.");
                    }
                    var key = fmLine[..colon].Trim().ToLowerInvariant();
                    var val = fmLine[(colon + 1)..].Trim();
                    switch (key)
                    {
                        case "id":
                            graph.Id = val;
                            break;
                        case "entry":
                        case "entrynodeid":
                            if (!string.IsNullOrWhiteSpace(val))
                            {
                                graph.EntryNodeId = val;
                            }
                            break;
                        case "route":
                        case "entrybranch":
                            graph.EntryBranches.Add(ParseBranch(val, idx + 1));
                            break;
                        default:
                            throw new FormatException($"Line {idx + 1}: Unknown frontmatter key '{key}'.");
                    }
                }
                idx++;
            }

            if (idx >= rawLines.Length)
            {
                throw new FormatException("Unterminated frontmatter block (missing closing '---').");
            }
            idx++; // skip closing ---
        }

        if (string.IsNullOrWhiteSpace(graph.Id))
        {
            throw new FormatException("Dialogue Markdown is missing 'id' in frontmatter.");
        }

        DialogueNodeDef? currentNode = null;
        var bodyLines = new List<string>();
        bool inNodeMeta = false;
        bool seenNodeMeta = false;
        bool inChoices = false;
        DialogueChoiceDef? currentChoice = null;

        void FlushNode()
        {
            if (currentNode is null) return;
            currentNode.Text = TrimBlankOuterLines(bodyLines);
            bodyLines.Clear();
            if (graph.Nodes.ContainsKey(currentNode.Id))
            {
                throw new FormatException($"Duplicate dialogue node id '{currentNode.Id}' in '{graph.Id}'.");
            }
            graph.Nodes[currentNode.Id] = currentNode;
            currentNode = null;
            currentChoice = null;
            inChoices = false;
            inNodeMeta = false;
            seenNodeMeta = false;
        }

        for (; idx < rawLines.Length; idx++)
        {
            int lineNo = idx + 1;
            var line = rawLines[idx];
            var trimmed = line.Trim();

            if (IsHtmlComment(trimmed))
            {
                continue;
            }

            if (line.StartsWith("## ", StringComparison.Ordinal) && !line.StartsWith("### ", StringComparison.Ordinal))
            {
                FlushNode();
                var nodeId = line[3..].Trim();
                if (string.IsNullOrWhiteSpace(nodeId))
                {
                    throw new FormatException($"Line {lineNo}: Node heading '##' is missing node id.");
                }
                currentNode = new DialogueNodeDef
                {
                    Id = nodeId,
                    Expression = "neutral"
                };
                inNodeMeta = true;
                seenNodeMeta = false;
                continue;
            }

            if (currentNode is null)
            {
                if (string.IsNullOrWhiteSpace(trimmed))
                {
                    continue;
                }
                throw new FormatException($"Line {lineNo}: Unexpected content before first '## <node_id>' heading: '{trimmed}'.");
            }

            if (trimmed.Equals("### Choices", StringComparison.OrdinalIgnoreCase))
            {
                inNodeMeta = false;
                inChoices = true;
                currentChoice = null;
                continue;
            }

            if (inChoices)
            {
                if (string.IsNullOrWhiteSpace(trimmed))
                {
                    continue;
                }

                var metaMatch = ChoiceMetaRegex.Match(line);
                if (metaMatch.Success)
                {
                    if (currentChoice is null)
                    {
                        throw new FormatException($"Line {lineNo}: Choice metadata appeared before a choice item '- [text] -> next'.");
                    }
                    ApplyChoiceMeta(currentChoice, metaMatch.Groups[1].Value, metaMatch.Groups[2].Value.Trim(), lineNo);
                    continue;
                }

                var choiceMatch = ChoiceHeaderRegex.Match(line);
                if (choiceMatch.Success)
                {
                    var nextId = choiceMatch.Groups[2].Success ? choiceMatch.Groups[2].Value.Trim() : null;
                    currentChoice = new DialogueChoiceDef
                    {
                        Text = choiceMatch.Groups[1].Value,
                        NextNodeId = string.IsNullOrWhiteSpace(nextId) ? null : nextId
                    };
                    currentNode.Choices.Add(currentChoice);
                    continue;
                }

                throw new FormatException($"Line {lineNo}: Invalid line inside '### Choices': '{line}'.");
            }

            if (inNodeMeta)
            {
                if (string.IsNullOrWhiteSpace(trimmed))
                {
                    if (seenNodeMeta)
                    {
                        inNodeMeta = false;
                    }
                    continue;
                }

                var nodeMeta = NodeMetaRegex.Match(line);
                if (nodeMeta.Success)
                {
                    ApplyNodeMeta(currentNode, nodeMeta.Groups[1].Value, nodeMeta.Groups[2].Value.Trim(), lineNo);
                    seenNodeMeta = true;
                    continue;
                }

                inNodeMeta = false;
            }

            bodyLines.Add(line);
        }

        FlushNode();

        if (graph.Nodes.Count == 0)
        {
            throw new FormatException($"Dialogue '{graph.Id}' contains no '## <node_id>' nodes.");
        }

        return graph;
    }

    public static string Format(DialogueGraphDef graph)
    {
        ArgumentNullException.ThrowIfNull(graph);

        var sb = new StringBuilder();
        sb.AppendLine("---");
        sb.AppendLine($"id: {graph.Id}");
        sb.AppendLine($"entry: {graph.EntryNodeId}");
        foreach (var route in graph.EntryBranches)
        {
            sb.AppendLine($"route: {FormatBranch(route)}");
        }
        sb.AppendLine("---");

        foreach (var node in graph.Nodes.Values)
        {
            sb.AppendLine();
            sb.AppendLine($"## {node.Id}");
            if (!string.IsNullOrEmpty(node.Speaker))
            {
                sb.AppendLine($"- speaker: {node.Speaker}");
            }
            if (!string.IsNullOrEmpty(node.PortraitKey))
            {
                sb.AppendLine($"- portrait: {node.PortraitKey}");
            }
            if (!string.IsNullOrEmpty(node.Expression))
            {
                sb.AppendLine($"- expression: {node.Expression}");
            }
            if (node.OnEnterActions.Count > 0)
            {
                sb.AppendLine($"- enter: {string.Join(", ", node.OnEnterActions.Select(FormatAction))}");
            }
            foreach (var branch in node.Branches)
            {
                sb.AppendLine($"- branch: {FormatBranch(branch)}");
            }
            if (!string.IsNullOrWhiteSpace(node.NextNodeId))
            {
                sb.AppendLine($"- next: {node.NextNodeId}");
            }

            if (!string.IsNullOrEmpty(node.Text))
            {
                sb.AppendLine();
                sb.AppendLine(node.Text);
            }

            if (node.Choices.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("### Choices");
                foreach (var choice in node.Choices)
                {
                    if (!string.IsNullOrWhiteSpace(choice.NextNodeId))
                    {
                        sb.AppendLine($"- [{choice.Text}] -> {choice.NextNodeId}");
                    }
                    else
                    {
                        sb.AppendLine($"- [{choice.Text}]");
                    }

                    if (choice.RequiredFlags.Count > 0)
                    {
                        sb.AppendLine($"  - requireFlags: {string.Join(", ", choice.RequiredFlags)}");
                    }
                    if (choice.ForbiddenFlags.Count > 0)
                    {
                        sb.AppendLine($"  - forbidFlags: {string.Join(", ", choice.ForbiddenFlags)}");
                    }
                    if (choice.RequiredVars.Count > 0)
                    {
                        sb.AppendLine($"  - requireVars: {string.Join(", ", choice.RequiredVars.Select(kv => $"{kv.Key}={kv.Value}"))}");
                    }
                    if (choice.RequiredEvents.Count > 0)
                    {
                        sb.AppendLine($"  - requireEvents: {string.Join(", ", choice.RequiredEvents)}");
                    }
                    if (choice.ForbiddenEvents.Count > 0)
                    {
                        sb.AppendLine($"  - forbidEvents: {string.Join(", ", choice.ForbiddenEvents)}");
                    }
                    if (choice.RequiredUnlocked.Count > 0)
                    {
                        sb.AppendLine($"  - requireUnlocked: {string.Join(", ", choice.RequiredUnlocked)}");
                    }
                    if (!string.IsNullOrWhiteSpace(choice.RequireItemId))
                    {
                        sb.AppendLine($"  - requireItem: {choice.RequireItemId}");
                    }
                    if (choice.RequireItemCategory.HasValue)
                    {
                        sb.AppendLine($"  - requireCategory: {choice.RequireItemCategory.Value}");
                    }
                    if (choice.RequireMinCash.HasValue)
                    {
                        sb.AppendLine($"  - requireMinCash: {choice.RequireMinCash.Value}");
                    }
                    if (choice.Actions.Count > 0)
                    {
                        sb.AppendLine($"  - do: {string.Join(", ", choice.Actions.Select(FormatAction))}");
                    }
                }
            }
        }

        return sb.ToString();
    }

    private static DialogueBranchDef ParseBranch(string raw, int lineNo)
    {
        var match = BranchSpecRegex.Match(raw.Trim());
        if (!match.Success)
        {
            throw new FormatException($"Line {lineNo}: Invalid branch syntax '{raw}'. Expected '<condition> -> <nodeId>'.");
        }
        return new DialogueBranchDef
        {
            Condition = match.Groups[1].Value.Trim(),
            NextNodeId = match.Groups[2].Value.Trim()
        };
    }

    private static string FormatBranch(DialogueBranchDef branch)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(branch.Condition))
        {
            parts.Add(branch.Condition.Trim());
        }
        foreach (var flag in branch.RequiredFlags)
        {
            parts.Add(flag);
        }
        foreach (var flag in branch.ForbiddenFlags)
        {
            parts.Add($"!{flag}");
        }
        foreach (var (k, v) in branch.RequiredVars)
        {
            parts.Add($"var:{k}=={v}");
        }
        var cond = parts.Count > 0 ? string.Join(" & ", parts) : "true";
        return $"{cond} -> {branch.NextNodeId}";
    }

    private static void ApplyNodeMeta(DialogueNodeDef node, string rawKey, string value, int lineNo)
    {
        switch (rawKey.ToLowerInvariant())
        {
            case "speaker":
                node.Speaker = value;
                break;
            case "portrait":
            case "portraitkey":
                if (!string.IsNullOrEmpty(value) && !DialoguePortraitRules.IsValidKeyFormat(value))
                {
                    throw new FormatException(
                        $"Line {lineNo}: Invalid portrait key '{value}'. Expected lowercase ASCII snake_case (e.g. 'oldman' or 'neighbor_li_recovered').");
                }
                node.PortraitKey = value;
                break;
            case "expression":
                var normalizedExpr = DialoguePortraitRules.NormalizeExpression(value);
                if (!DialoguePortraitRules.IsValidKeyFormat(normalizedExpr))
                {
                    throw new FormatException(
                        $"Line {lineNo}: Invalid expression '{value}'. Expected lowercase ASCII identifier (e.g. 'neutral', 'warm', 'smile').");
                }
                node.Expression = normalizedExpr;
                break;
            case "enter":
            case "onenter":
                node.OnEnterActions.AddRange(ParseActions(value, lineNo));
                break;
            case "branch":
                node.Branches.Add(ParseBranch(value, lineNo));
                break;
            case "next":
            case "nextnodeid":
                node.NextNodeId = string.IsNullOrWhiteSpace(value) ? null : value;
                break;
            default:
                throw new FormatException(
                    $"Line {lineNo}: Unknown node metadata key '{rawKey}'. Expected one of: speaker, portrait, expression, enter, branch, next.");
        }
    }

    private static void ApplyChoiceMeta(DialogueChoiceDef choice, string rawKey, string value, int lineNo)
    {
        switch (rawKey.ToLowerInvariant())
        {
            case "requireflags":
                choice.RequiredFlags.AddRange(SplitCsv(value));
                break;
            case "forbidflags":
                choice.ForbiddenFlags.AddRange(SplitCsv(value));
                break;
            case "requirevars":
                foreach (var entry in SplitCsv(value))
                {
                    int eq = entry.IndexOf('=');
                    if (eq <= 0)
                    {
                        throw new FormatException($"Line {lineNo}: Invalid requireVars entry '{entry}'. Expected 'key=value'.");
                    }
                    choice.RequiredVars[entry[..eq].Trim()] = entry[(eq + 1)..].Trim();
                }
                break;
            case "requireevents":
                choice.RequiredEvents.AddRange(SplitCsv(value));
                break;
            case "forbidevents":
                choice.ForbiddenEvents.AddRange(SplitCsv(value));
                break;
            case "requireunlocked":
                choice.RequiredUnlocked.AddRange(SplitCsv(value));
                break;
            case "requireitem":
            case "requireitemid":
                choice.RequireItemId = string.IsNullOrWhiteSpace(value) ? null : value;
                break;
            case "requirecategory":
            case "requireitemcategory":
                if (!Enum.TryParse<ItemCategory>(value, ignoreCase: true, out var cat))
                {
                    throw new FormatException($"Line {lineNo}: Unknown ItemCategory '{value}'.");
                }
                choice.RequireItemCategory = cat;
                break;
            case "requiremincash":
                if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var minCash))
                {
                    throw new FormatException($"Line {lineNo}: Invalid requireMinCash integer '{value}'.");
                }
                choice.RequireMinCash = minCash;
                break;
            case "do":
            case "actions":
                choice.Actions.AddRange(ParseActions(value, lineNo));
                break;
            default:
                throw new FormatException($"Line {lineNo}: Unknown choice metadata key '{rawKey}'.");
        }
    }

    private static List<DialogueActionDef> ParseActions(string raw, int lineNo)
    {
        var actions = new List<DialogueActionDef>();
        foreach (var part in SplitCsv(raw))
        {
            var tokens = part.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length == 0) continue;

            if (!Enum.TryParse<DialogueActionType>(tokens[0], ignoreCase: true, out var actionType))
            {
                throw new FormatException($"Line {lineNo}: Unknown DialogueActionType '{tokens[0]}'.");
            }

            bool isTargetless = actionType is
                DialogueActionType.AdjustCash or
                DialogueActionType.SetSonPerspective or
                DialogueActionType.RecordNeighborHelp;

            if (isTargetless)
            {
                if (tokens.Length == 1)
                {
                    actions.Add(new DialogueActionDef { Type = actionType, Target = "", Amount = 1 });
                }
                else if (tokens.Length == 2)
                {
                    if (!int.TryParse(tokens[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var amt))
                    {
                        throw new FormatException($"Line {lineNo}: Invalid action amount '{tokens[1]}' in '{part}'.");
                    }
                    actions.Add(new DialogueActionDef { Type = actionType, Target = "", Amount = amt });
                }
                else
                {
                    throw new FormatException($"Line {lineNo}: Unexpected tokens in action '{part}'.");
                }
            }
            else if (actionType == DialogueActionType.SetStoryVar)
            {
                if (tokens.Length == 2 && tokens[1].Contains('='))
                {
                    int eq = tokens[1].IndexOf('=');
                    var key = tokens[1][..eq].Trim();
                    var val = tokens[1][(eq + 1)..].Trim();
                    if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(val))
                    {
                        throw new FormatException($"Line {lineNo}: Action '{part}' expects 'SetStoryVar <Key> <Value>' or 'SetStoryVar <Key>=<Value>'.");
                    }
                    actions.Add(new DialogueActionDef { Type = actionType, Target = key, Amount = 1, Value = val });
                }
                else if (tokens.Length == 3)
                {
                    actions.Add(new DialogueActionDef { Type = actionType, Target = tokens[1], Amount = 1, Value = tokens[2] });
                }
                else
                {
                    throw new FormatException($"Line {lineNo}: Action '{part}' expects 'SetStoryVar <Key> <Value>'.");
                }
            }
            else
            {
                if (tokens.Length < 2 || tokens.Length > 3)
                {
                    throw new FormatException($"Line {lineNo}: Action '{part}' expects '<Type> <Target> [Amount]'.");
                }
                int amt = 1;
                if (tokens.Length == 3 && !int.TryParse(tokens[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out amt))
                {
                    throw new FormatException($"Line {lineNo}: Invalid action amount '{tokens[2]}' in '{part}'.");
                }
                actions.Add(new DialogueActionDef
                {
                    Type = actionType,
                    Target = tokens[1],
                    Amount = amt
                });
            }
        }
        return actions;
    }

    private static string FormatAction(DialogueActionDef act)
    {
        return act.Type switch
        {
            DialogueActionType.AdjustCash => act.Amount > 0 ? $"AdjustCash +{act.Amount}" : $"AdjustCash {act.Amount}",
            DialogueActionType.SetSonPerspective => $"SetSonPerspective {act.Amount}",
            DialogueActionType.RecordNeighborHelp => $"RecordNeighborHelp {act.Amount}",
            DialogueActionType.SetStoryVar => $"SetStoryVar {act.Target} {act.Value ?? act.Amount.ToString(CultureInfo.InvariantCulture)}",
            DialogueActionType.ClearFlag
                or DialogueActionType.GiveMemorial
                or DialogueActionType.UnlockCommission
                or DialogueActionType.StartCommission
                or DialogueActionType.UnlockStory
                or DialogueActionType.ClearStoryVar
                or DialogueActionType.CompleteEvent =>
                act.Amount == 1 ? $"{act.Type} {act.Target}" : $"{act.Type} {act.Target} {act.Amount}",
            _ => $"{act.Type} {act.Target} {act.Amount}"
        };
    }

    private static IEnumerable<string> SplitCsv(string raw) =>
        raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
           .Where(s => s.Length > 0);

    private static bool IsHtmlComment(string trimmed) =>
        trimmed.StartsWith("<!--", StringComparison.Ordinal) && trimmed.EndsWith("-->", StringComparison.Ordinal);

    private static string TrimBlankOuterLines(List<string> lines)
    {
        int start = 0;
        int end = lines.Count - 1;
        while (start <= end && string.IsNullOrWhiteSpace(lines[start])) start++;
        while (end >= start && string.IsNullOrWhiteSpace(lines[end])) end--;
        if (start > end) return "";
        return string.Join("\n", lines.GetRange(start, end - start + 1)).TrimEnd();
    }
}
