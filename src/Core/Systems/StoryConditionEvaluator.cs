using System.Globalization;
using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;

namespace Shopkeeper.Core.Systems;

public sealed class ConditionValidationContext
{
    public required GameDataRepository Repo { get; init; }
    public required HashSet<string> KnownEventIds { get; init; }
    public required HashSet<string> KnownMailIds { get; init; }
    public required HashSet<string> ProducedFlags { get; init; }
    public required HashSet<string> ProducedUnlocks { get; init; }
    public required HashSet<string> KnownPaperTopics { get; init; }
    public bool CheckProducedFlags { get; init; } = true;
}

public enum ComparisonOp
{
    Equal,
    NotEqual,
    GreaterThan,
    GreaterOrEqual,
    LessThan,
    LessOrEqual
}

public abstract record ConditionExpr;
public sealed record BoolLiteralExpr(bool Value) : ConditionExpr;
public sealed record NotExpr(ConditionExpr Operand) : ConditionExpr;
public sealed record AndExpr(ConditionExpr Left, ConditionExpr Right) : ConditionExpr;
public sealed record OrExpr(ConditionExpr Left, ConditionExpr Right) : ConditionExpr;
public sealed record FlagExpr(string Name) : ConditionExpr;
public sealed record FlagComparisonExpr(string Name, ComparisonOp Op, int Value) : ConditionExpr;
public sealed record MetricComparisonExpr(string Metric, ComparisonOp Op, int Value) : ConditionExpr;
public sealed record ItemExpr(string ItemId, ComparisonOp? Op = null, int Value = 0) : ConditionExpr;
public sealed record EventExpr(string EventId) : ConditionExpr;
public sealed record UnlockedExpr(string TargetId) : ConditionExpr;
public sealed record MailReadExpr(string MailId) : ConditionExpr;
public sealed record MailDeliveredExpr(string MailId) : ConditionExpr;
public sealed record TopicExpr(string Tag) : ConditionExpr;
public sealed record MemorialExpr(string ItemId) : ConditionExpr;

public sealed record ConditionParseResult(ConditionExpr? Root, IReadOnlyList<string> Errors)
{
    public bool IsSuccess => Root is not null && Errors.Count == 0;
}

/// <summary>
/// Single-AST parser, runtime evaluator, and static validator for boolean condition expressions.
/// </summary>
public sealed class StoryConditionEvaluator
{
    private static readonly HashSet<string> MetricNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "day", "cash", "perspective", "help"
    };

    private static readonly (string Token, ComparisonOp Op)[] ComparisonTokens =
    [
        (">=", ComparisonOp.GreaterOrEqual),
        ("<=", ComparisonOp.LessOrEqual),
        ("==", ComparisonOp.Equal),
        ("!=", ComparisonOp.NotEqual),
        (">", ComparisonOp.GreaterThan),
        ("<", ComparisonOp.LessThan)
    ];

    private readonly EconomySystem _economy;
    private readonly Func<string, GameState, int?>? _mailDeliveredDayResolver;

    public StoryConditionEvaluator(
        EconomySystem economy,
        Func<string, GameState, int?>? mailDeliveredDayResolver = null)
    {
        _economy = economy;
        _mailDeliveredDayResolver = mailDeliveredDayResolver;
    }

    public static ConditionParseResult Parse(string expression)
    {
        if (string.IsNullOrWhiteSpace(expression))
        {
            return new ConditionParseResult(new BoolLiteralExpr(true), Array.Empty<string>());
        }

        var parser = new ConditionParser(expression);
        var root = parser.ParseRoot();
        return new ConditionParseResult(root, parser.Errors);
    }

    public bool Evaluate(
        string expression,
        GameState state,
        GameDataRepository data)
    {
        if (string.IsNullOrWhiteSpace(expression)) return true;
        var parsed = Parse(expression);
        return parsed.IsSuccess && EvaluateNode(parsed.Root!, state);
    }

    public static List<string> Validate(
        string expression,
        string context,
        ConditionValidationContext validation)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(expression))
        {
            return errors;
        }

        var parsed = Parse(expression);
        foreach (var parseError in parsed.Errors)
        {
            errors.Add($"{context} condition '{expression}' {parseError}.");
        }
        if (parsed.Root is not null)
        {
            ValidateNode(parsed.Root, expression, context, validation, errors);
        }
        return errors;
    }

    private bool EvaluateNode(ConditionExpr expr, GameState state) => expr switch
    {
        BoolLiteralExpr lit => lit.Value,
        NotExpr not => !EvaluateNode(not.Operand, state),
        AndExpr and => EvaluateNode(and.Left, state) && EvaluateNode(and.Right, state),
        OrExpr or => EvaluateNode(or.Left, state) || EvaluateNode(or.Right, state),
        FlagExpr flag => state.Story.HasFlag(flag.Name),
        FlagComparisonExpr fc => CompareInt(state.Story.GetFlag(fc.Name), fc.Op, fc.Value),
        MetricComparisonExpr mc => CompareInt(ReadMetric(mc.Metric, state), mc.Op, mc.Value),
        ItemExpr item => item.Op.HasValue
            ? CompareInt(_economy.GetItemCount(state, item.ItemId), item.Op.Value, item.Value)
            : _economy.GetItemCount(state, item.ItemId) > 0,
        EventExpr evt => state.Story.HasCompletedEvent(evt.EventId),
        UnlockedExpr unlocked => state.Story.IsUnlocked(unlocked.TargetId),
        MailReadExpr mailRead => state.Story.ReadMailIds.Contains(mailRead.MailId),
        MailDeliveredExpr mailDel => ResolveMailDeliveredDay(mailDel.MailId, state).HasValue,
        TopicExpr topic => state.Story.TodayTopics.Contains(topic.Tag),
        MemorialExpr mem => _economy.HasMemorial(state, mem.ItemId),
        _ => false
    };

    private static void ValidateNode(
        ConditionExpr expr,
        string src,
        string context,
        ConditionValidationContext ctx,
        List<string> errors)
    {
        switch (expr)
        {
            case BoolLiteralExpr:
            case MetricComparisonExpr:
                break;

            case NotExpr not:
                ValidateNode(not.Operand, src, context, ctx, errors);
                break;

            case AndExpr and:
                ValidateNode(and.Left, src, context, ctx, errors);
                ValidateNode(and.Right, src, context, ctx, errors);
                break;

            case OrExpr or:
                ValidateNode(or.Left, src, context, ctx, errors);
                ValidateNode(or.Right, src, context, ctx, errors);
                break;

            case FlagExpr flag:
                if (ctx.CheckProducedFlags && !ctx.ProducedFlags.Contains(flag.Name))
                {
                    errors.Add($"{context} condition '{src}' references flag '{flag.Name}' which is never produced.");
                }
                break;

            case FlagComparisonExpr fc:
                if (ctx.CheckProducedFlags && !ctx.ProducedFlags.Contains(fc.Name))
                {
                    errors.Add($"{context} condition '{src}' references flag '{fc.Name}' which is never produced.");
                }
                break;

            case EventExpr evt:
                if (!ctx.KnownEventIds.Contains(evt.EventId))
                {
                    errors.Add($"{context} condition '{src}' references unknown event '{evt.EventId}'.");
                }
                break;

            case UnlockedExpr unlocked:
                if (!ctx.ProducedUnlocks.Contains(unlocked.TargetId))
                {
                    errors.Add($"{context} condition '{src}' checks unlocked:'{unlocked.TargetId}' which is never unlocked.");
                }
                break;

            case MailReadExpr mailRead:
                if (!ctx.KnownMailIds.Contains(mailRead.MailId))
                {
                    errors.Add($"{context} condition '{src}' references unknown mail '{mailRead.MailId}'.");
                }
                break;

            case MailDeliveredExpr mailDel:
                if (!ctx.KnownMailIds.Contains(mailDel.MailId))
                {
                    errors.Add($"{context} condition '{src}' references unknown mail '{mailDel.MailId}'.");
                }
                break;

            case TopicExpr topic:
                if (ctx.KnownPaperTopics.Count > 0 && !ctx.KnownPaperTopics.Contains(topic.Tag))
                {
                    errors.Add($"{context} condition '{src}' references unknown topic '{topic.Tag}' not present in papers.json.");
                }
                break;

            case MemorialExpr mem:
                if (!ctx.Repo.Items.TryGetValue(mem.ItemId, out var memItem))
                {
                    errors.Add($"{context} condition '{src}' references unknown memorial item '{mem.ItemId}'.");
                }
                else if (!memItem.IsNonSellableKeepsake)
                {
                    errors.Add($"{context} condition '{src}' targets non-memorial item '{mem.ItemId}'.");
                }
                break;

            case ItemExpr item:
                if (!ctx.Repo.Items.ContainsKey(item.ItemId))
                {
                    errors.Add($"{context} condition '{src}' references unknown item '{item.ItemId}'.");
                }
                break;
        }
    }

    private int? ResolveMailDeliveredDay(string mailId, GameState state)
    {
        if (_mailDeliveredDayResolver is not null)
        {
            return _mailDeliveredDayResolver(mailId, state);
        }

        if (state.Story.DeliveredMailDays.TryGetValue(mailId, out var deliveredDay) &&
            deliveredDay > 0 &&
            deliveredDay <= state.Day)
        {
            return deliveredDay;
        }
        return null;
    }

    private static int ReadMetric(string metric, GameState state) => metric switch
    {
        "day" => state.Day,
        "cash" => state.Cash,
        "perspective" => state.Story.SonPerspective,
        "help" => state.Story.NeighborHelpCount,
        _ => 0
    };

    private static bool CompareInt(int lhs, ComparisonOp op, int rhs) => op switch
    {
        ComparisonOp.GreaterOrEqual => lhs >= rhs,
        ComparisonOp.LessOrEqual => lhs <= rhs,
        ComparisonOp.Equal => lhs == rhs,
        ComparisonOp.NotEqual => lhs != rhs,
        ComparisonOp.GreaterThan => lhs > rhs,
        ComparisonOp.LessThan => lhs < rhs,
        _ => false
    };

    private static bool TrySplitComparison(string expr, out string name, out ComparisonOp op, out int value)
    {
        name = "";
        op = default;
        value = 0;

        foreach (var (token, candidateOp) in ComparisonTokens)
        {
            int idx = expr.IndexOf(token, StringComparison.Ordinal);
            if (idx > 0 &&
                int.TryParse(expr.AsSpan(idx + token.Length).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
            {
                var lhs = expr[..idx].Trim();
                if (lhs.Length > 0 && !HasComparisonSymbol(lhs))
                {
                    name = lhs;
                    op = candidateOp;
                    value = parsed;
                    return true;
                }
            }
        }
        return false;
    }

    private static bool HasComparisonSymbol(string s) =>
        s.Contains('=') || s.Contains('<') || s.Contains('>') || s.Contains('!');

    private sealed class ConditionParser
    {
        private readonly string _src;
        private int _pos;

        public List<string> Errors { get; } = new();

        public ConditionParser(string src)
        {
            _src = src;
        }

        public ConditionExpr? ParseRoot()
        {
            var root = ParseOr();
            SkipWs();
            if (_pos < _src.Length)
            {
                Errors.Add($"has invalid syntax (unexpected trailing token '{_src[_pos..].Trim()}')");
            }
            return root;
        }

        private ConditionExpr? ParseOr()
        {
            var left = ParseAnd();
            while (true)
            {
                SkipWs();
                if (Match("||") || Match("|"))
                {
                    var right = ParseAnd();
                    left = left is not null && right is not null
                        ? new OrExpr(left, right)
                        : left ?? right;
                }
                else
                {
                    break;
                }
            }
            return left;
        }

        private ConditionExpr? ParseAnd()
        {
            var left = ParseUnary();
            while (true)
            {
                SkipWs();
                if (Match("&&") || Match("&"))
                {
                    var right = ParseUnary();
                    left = left is not null && right is not null
                        ? new AndExpr(left, right)
                        : left ?? right;
                }
                else
                {
                    break;
                }
            }
            return left;
        }

        private ConditionExpr? ParseUnary()
        {
            SkipWs();
            if (_pos < _src.Length && _src[_pos] == '!')
            {
                _pos++;
                var inner = ParseUnary();
                return inner is not null ? new NotExpr(inner) : null;
            }
            if (_pos < _src.Length && _src[_pos] == '(')
            {
                _pos++;
                SkipWs();
                if (_pos < _src.Length && _src[_pos] == ')')
                {
                    Errors.Add("has empty parentheses '()'");
                    _pos++;
                    return null;
                }
                var inner = ParseOr();
                SkipWs();
                if (_pos < _src.Length && _src[_pos] == ')')
                {
                    _pos++;
                }
                else
                {
                    Errors.Add("has unclosed '('");
                }
                return inner;
            }

            int start = _pos;
            while (_pos < _src.Length && _src[_pos] is not ('&' or '|' or '(' or ')'))
            {
                _pos++;
            }
            var atom = _src[start.._pos].Trim();
            if (atom.Length == 0)
            {
                Errors.Add("has missing operand");
                return null;
            }

            return ParseAtom(atom);
        }

        private ConditionExpr? ParseAtom(string atom)
        {
            if (atom.Equals("true", StringComparison.OrdinalIgnoreCase)) return new BoolLiteralExpr(true);
            if (atom.Equals("false", StringComparison.OrdinalIgnoreCase)) return new BoolLiteralExpr(false);

            int colonIdx = atom.IndexOf(':');
            if (colonIdx >= 0)
            {
                var prefix = atom[..colonIdx].Trim().ToLowerInvariant();
                var rest = atom[(colonIdx + 1)..].Trim();

                switch (prefix)
                {
                    case "event":
                        if (rest.Length == 0) { Errors.Add("references unknown event ''"); return null; }
                        return new EventExpr(rest);

                    case "unlocked":
                        if (rest.Length == 0) { Errors.Add("has empty unlocked: target"); return null; }
                        return new UnlockedExpr(rest);

                    case "mail_read":
                        if (rest.Length == 0) { Errors.Add("references unknown mail ''"); return null; }
                        return new MailReadExpr(rest);

                    case "mail_delivered":
                        if (rest.Length == 0) { Errors.Add("references unknown mail ''"); return null; }
                        return new MailDeliveredExpr(rest);

                    case "topic":
                        if (rest.Length == 0) { Errors.Add("has empty topic: tag"); return null; }
                        return new TopicExpr(rest);

                    case "memorial":
                        if (rest.Length == 0) { Errors.Add("references unknown memorial item ''"); return null; }
                        return new MemorialExpr(rest);

                    case "item":
                        if (rest.Length == 0) { Errors.Add("has empty item: target"); return null; }
                        if (HasComparisonSymbol(rest))
                        {
                            if (TrySplitComparison(rest, out var itemId, out var itemOp, out var itemVal))
                            {
                                return new ItemExpr(itemId, itemOp, itemVal);
                            }
                            Errors.Add($"has invalid integer comparison '{atom}'");
                            return null;
                        }
                        return new ItemExpr(rest);

                    default:
                        Errors.Add($"uses unknown prefix in '{atom}'");
                        return null;
                }
            }

            if (TrySplitComparison(atom, out var lhs, out var op, out var rhs))
            {
                if (MetricNames.Contains(lhs))
                {
                    return new MetricComparisonExpr(lhs.ToLowerInvariant(), op, rhs);
                }
                return new FlagComparisonExpr(lhs, op, rhs);
            }

            if (HasComparisonSymbol(atom))
            {
                Errors.Add($"has invalid comparison '{atom}'");
                return null;
            }

            if (MetricNames.Contains(atom))
            {
                Errors.Add($"metric '{atom}' requires a comparison operator (e.g. '{atom}>=1')");
                return null;
            }

            return new FlagExpr(atom);
        }

        private void SkipWs()
        {
            while (_pos < _src.Length && char.IsWhiteSpace(_src[_pos]))
            {
                _pos++;
            }
        }

        private bool Match(string token)
        {
            if (_pos + token.Length <= _src.Length &&
                string.Compare(_src, _pos, token, 0, token.Length, StringComparison.Ordinal) == 0)
            {
                _pos += token.Length;
                return true;
            }
            return false;
        }
    }
}
