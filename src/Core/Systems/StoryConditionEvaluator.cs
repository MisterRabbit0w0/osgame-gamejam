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

/// <summary>
/// Parses, evaluates, and statically validates boolean condition expressions used by
/// StoryProcessor locks, dialogue branches, event routes, and ending branches.
/// </summary>
public sealed class StoryConditionEvaluator
{
    private readonly EconomySystem _economy;
    private readonly Func<string, GameState, GameDataRepository, HashSet<string>?, int?>? _mailDeliveredDayResolver;

    public StoryConditionEvaluator(
        EconomySystem economy,
        Func<string, GameState, GameDataRepository, HashSet<string>?, int?>? mailDeliveredDayResolver = null)
    {
        _economy = economy;
        _mailDeliveredDayResolver = mailDeliveredDayResolver;
    }

    public bool Evaluate(
        string expression,
        GameState state,
        GameDataRepository data,
        IReadOnlyDictionary<string, string>? inheritedVars = null,
        HashSet<string>? visitingMails = null)
    {
        if (string.IsNullOrWhiteSpace(expression)) return true;
        var parser = new ConditionExpressionParser(expression, this, state, data, inheritedVars, visitingMails);
        bool result = parser.ParseRoot();
        return !parser.HasSyntaxError && result;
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

        var validator = new ConditionSyntaxValidator(expression, context, validation, errors);
        validator.ValidateRoot();
        return errors;
    }

    internal static bool IsUnlocked(string id, GameState state, GameDataRepository data)
    {
        var canonical = data.GetScheduledVisit(id)?.Id ?? data.GetMail(id)?.Id ?? id;
        return state.Story.IsUnlocked(canonical) ||
               state.Story.IsUnlocked(id) ||
               state.UnlockedCommissions.Contains(canonical) ||
               state.UnlockedCommissions.Contains(id);
    }

    internal static string? ResolveVar(
        string key,
        GameState state,
        IReadOnlyDictionary<string, string>? inheritedVars)
    {
        if (state.Story.StoryVars.TryGetValue(key, out var val))
        {
            return val;
        }
        if (inheritedVars is not null && inheritedVars.TryGetValue(key, out var inherited))
        {
            return inherited;
        }
        return null;
    }

    private int? ResolveMailDeliveredDay(
        string mailId,
        GameState state,
        GameDataRepository data,
        HashSet<string>? visitingMails)
    {
        if (_mailDeliveredDayResolver is not null)
        {
            return _mailDeliveredDayResolver(mailId, state, data, visitingMails);
        }

        var canonical = data.GetMail(mailId)?.Id ?? mailId;
        if (state.Story.DeliveredMailDays.TryGetValue(canonical, out var deliveredDay) &&
            deliveredDay > 0 &&
            deliveredDay <= state.Day)
        {
            return deliveredDay;
        }
        return null;
    }

    private bool EvaluateAtomicCondition(
        string atom,
        GameState state,
        GameDataRepository data,
        IReadOnlyDictionary<string, string>? inheritedVars,
        HashSet<string>? visitingMails)
    {
        var trimmed = atom.Trim();
        if (trimmed.Length == 0) return false;

        if (trimmed.Equals("true", StringComparison.OrdinalIgnoreCase)) return true;
        if (trimmed.Equals("false", StringComparison.OrdinalIgnoreCase)) return false;

        if (trimmed.StartsWith("var:", StringComparison.OrdinalIgnoreCase))
        {
            var expr = trimmed[4..].Trim();
            int neIdx = expr.IndexOf("!=", StringComparison.Ordinal);
            if (neIdx > 0)
            {
                var k = expr[..neIdx].Trim();
                var expected = expr[(neIdx + 2)..].Trim();
                return !string.Equals(ResolveVar(k, state, inheritedVars), expected, StringComparison.Ordinal);
            }
            int eqIdx = expr.IndexOf("==", StringComparison.Ordinal);
            if (eqIdx > 0)
            {
                var k = expr[..eqIdx].Trim();
                var expected = expr[(eqIdx + 2)..].Trim();
                return string.Equals(ResolveVar(k, state, inheritedVars), expected, StringComparison.Ordinal);
            }
            int singleEq = expr.IndexOf('=');
            if (singleEq > 0)
            {
                var k = expr[..singleEq].Trim();
                var expected = expr[(singleEq + 1)..].Trim();
                return string.Equals(ResolveVar(k, state, inheritedVars), expected, StringComparison.Ordinal);
            }
            return !string.IsNullOrEmpty(ResolveVar(expr, state, inheritedVars));
        }

        if (trimmed.StartsWith("event:", StringComparison.OrdinalIgnoreCase))
        {
            var evtId = trimmed[6..].Trim();
            var canonical = data.GetScheduledVisit(evtId)?.Id ?? evtId;
            return state.Story.HasCompletedEvent(canonical);
        }

        if (trimmed.StartsWith("unlocked:", StringComparison.OrdinalIgnoreCase))
        {
            return IsUnlocked(trimmed[9..].Trim(), state, data);
        }

        if (trimmed.StartsWith("mail_read:", StringComparison.OrdinalIgnoreCase))
        {
            var mailId = trimmed[10..].Trim();
            var canonical = data.GetMail(mailId)?.Id ?? mailId;
            return state.Story.ReadMailIds.Contains(canonical);
        }

        if (trimmed.StartsWith("mail_delivered:", StringComparison.OrdinalIgnoreCase))
        {
            var mailId = trimmed[15..].Trim();
            return ResolveMailDeliveredDay(mailId, state, data, visitingMails).HasValue;
        }

        if (trimmed.StartsWith("topic:", StringComparison.OrdinalIgnoreCase))
        {
            return state.Story.TodayTopics.Contains(trimmed[6..].Trim());
        }

        if (trimmed.StartsWith("memorial:", StringComparison.OrdinalIgnoreCase))
        {
            return _economy.HasMemorial(state, trimmed[9..].Trim());
        }

        if (trimmed.StartsWith("quest:", StringComparison.OrdinalIgnoreCase))
        {
            var expr = trimmed[6..].Trim();
            if (StoryState.TrySplitComparison(expr, out var qid, out var op, out var rhs))
            {
                return CompareInt(state.Story.QuestStages.GetValueOrDefault(qid), op, rhs);
            }
            return state.Story.QuestStages.GetValueOrDefault(expr) > 0;
        }

        if (trimmed.StartsWith("item:", StringComparison.OrdinalIgnoreCase))
        {
            var expr = trimmed[5..].Trim();
            if (StoryState.TrySplitComparison(expr, out var itemId, out var op, out var rhs))
            {
                return CompareInt(_economy.GetItemCount(state, itemId), op, rhs);
            }
            return _economy.GetItemCount(state, expr) > 0;
        }

        if (StoryState.TrySplitComparison(trimmed, out var metric, out var mop, out var mrhs))
        {
            if (metric.Equals("day", StringComparison.OrdinalIgnoreCase))
                return CompareInt(state.Day, mop, mrhs);
            if (metric.Equals("cash", StringComparison.OrdinalIgnoreCase))
                return CompareInt(state.Cash, mop, mrhs);
            if (metric.Equals("perspective", StringComparison.OrdinalIgnoreCase))
                return CompareInt(state.Story.SonPerspective, mop, mrhs);
            if (metric.Equals("help", StringComparison.OrdinalIgnoreCase))
                return CompareInt(state.Story.NeighborHelpCount, mop, mrhs);
        }

        if (trimmed.Contains(':'))
        {
            return false;
        }

        return state.Story.HasFlag(trimmed);
    }

    private static bool CompareInt(int lhs, string op, int rhs) => op switch
    {
        ">=" => lhs >= rhs,
        "<=" => lhs <= rhs,
        "==" => lhs == rhs,
        "!=" => lhs != rhs,
        ">" => lhs > rhs,
        "<" => lhs < rhs,
        _ => false
    };

    private sealed class ConditionExpressionParser
    {
        private readonly string _src;
        private readonly StoryConditionEvaluator _evaluator;
        private readonly GameState _state;
        private readonly GameDataRepository _data;
        private readonly IReadOnlyDictionary<string, string>? _inheritedVars;
        private readonly HashSet<string>? _visitingMails;
        private int _pos;

        public bool HasSyntaxError { get; private set; }

        public ConditionExpressionParser(
            string src,
            StoryConditionEvaluator evaluator,
            GameState state,
            GameDataRepository data,
            IReadOnlyDictionary<string, string>? inheritedVars,
            HashSet<string>? visitingMails)
        {
            _src = src;
            _evaluator = evaluator;
            _state = state;
            _data = data;
            _inheritedVars = inheritedVars;
            _visitingMails = visitingMails;
        }

        public bool ParseRoot()
        {
            bool result = ParseOr();
            SkipWs();
            if (_pos < _src.Length)
            {
                HasSyntaxError = true;
                return false;
            }
            return result;
        }

        private bool ParseOr()
        {
            bool left = ParseAnd();
            while (true)
            {
                SkipWs();
                if (Match("||") || Match("|"))
                {
                    bool right = ParseAnd();
                    left = left || right;
                }
                else
                {
                    break;
                }
            }
            return left;
        }

        private bool ParseAnd()
        {
            bool left = ParseUnary();
            while (true)
            {
                SkipWs();
                if (Match("&&") || Match("&"))
                {
                    bool right = ParseUnary();
                    left = left && right;
                }
                else
                {
                    break;
                }
            }
            return left;
        }

        private bool ParseUnary()
        {
            SkipWs();
            if (_pos < _src.Length && _src[_pos] == '!')
            {
                _pos++;
                return !ParseUnary();
            }
            if (_pos < _src.Length && _src[_pos] == '(')
            {
                _pos++;
                bool inner = ParseOr();
                SkipWs();
                if (_pos < _src.Length && _src[_pos] == ')')
                {
                    _pos++;
                }
                else
                {
                    HasSyntaxError = true;
                    return false;
                }
                return inner;
            }

            int start = _pos;
            while (_pos < _src.Length)
            {
                char ch = _src[_pos];
                if (ch is '&' or '|' or '(' or ')')
                {
                    break;
                }
                _pos++;
            }
            var atom = _src[start.._pos].Trim();
            if (atom.Length == 0)
            {
                HasSyntaxError = true;
                return false;
            }
            return _evaluator.EvaluateAtomicCondition(atom, _state, _data, _inheritedVars, _visitingMails);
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

    private sealed class ConditionSyntaxValidator
    {
        private static readonly HashSet<string> MetricNames = new(StringComparer.OrdinalIgnoreCase)
        {
            "day", "cash", "perspective", "help"
        };

        private readonly string _src;
        private readonly string _context;
        private readonly ConditionValidationContext _ctx;
        private readonly List<string> _errors;
        private int _pos;

        public ConditionSyntaxValidator(
            string src,
            string context,
            ConditionValidationContext ctx,
            List<string> errors)
        {
            _src = src;
            _context = context;
            _ctx = ctx;
            _errors = errors;
        }

        public void ValidateRoot()
        {
            ParseOr();
            SkipWs();
            if (_pos < _src.Length)
            {
                _errors.Add($"{_context} has invalid condition syntax '{_src}' (unexpected trailing token '{_src[_pos..].Trim()}').");
            }
        }

        private void ParseOr()
        {
            ParseAnd();
            while (true)
            {
                SkipWs();
                if (Match("||") || Match("|"))
                {
                    ParseAnd();
                }
                else
                {
                    break;
                }
            }
        }

        private void ParseAnd()
        {
            ParseUnary();
            while (true)
            {
                SkipWs();
                if (Match("&&") || Match("&"))
                {
                    ParseUnary();
                }
                else
                {
                    break;
                }
            }
        }

        private void ParseUnary()
        {
            SkipWs();
            if (_pos < _src.Length && _src[_pos] == '!')
            {
                _pos++;
                ParseUnary();
                return;
            }
            if (_pos < _src.Length && _src[_pos] == '(')
            {
                _pos++;
                SkipWs();
                if (_pos < _src.Length && _src[_pos] == ')')
                {
                    _errors.Add($"{_context} has empty parentheses '()' in condition '{_src}'.");
                    _pos++;
                    return;
                }
                ParseOr();
                SkipWs();
                if (_pos < _src.Length && _src[_pos] == ')')
                {
                    _pos++;
                }
                else
                {
                    _errors.Add($"{_context} has unclosed '(' in condition '{_src}'.");
                }
                return;
            }

            int start = _pos;
            while (_pos < _src.Length)
            {
                char ch = _src[_pos];
                if (ch is '&' or '|' or '(' or ')')
                {
                    break;
                }
                _pos++;
            }
            var atom = _src[start.._pos].Trim();
            if (atom.Length == 0)
            {
                _errors.Add($"{_context} has missing operand in condition '{_src}'.");
                return;
            }

            ValidateAtom(atom);
        }

        private void ValidateAtom(string atom)
        {
            if (atom.Equals("true", StringComparison.OrdinalIgnoreCase) ||
                atom.Equals("false", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            if (atom.StartsWith("var:", StringComparison.OrdinalIgnoreCase))
            {
                var expr = atom[4..].Trim();
                if (expr.Length == 0)
                {
                    _errors.Add($"{_context} condition '{_src}' has empty var: expression.");
                    return;
                }
                int neIdx = expr.IndexOf("!=", StringComparison.Ordinal);
                int eqIdx = expr.IndexOf("==", StringComparison.Ordinal);
                int singleEq = expr.IndexOf('=');
                if (neIdx >= 0)
                {
                    if (neIdx == 0 || expr[(neIdx + 2)..].Trim().Length == 0)
                        _errors.Add($"{_context} condition '{_src}' has malformed var comparison '{atom}'.");
                }
                else if (eqIdx >= 0)
                {
                    if (eqIdx == 0 || expr[(eqIdx + 2)..].Trim().Length == 0)
                        _errors.Add($"{_context} condition '{_src}' has malformed var comparison '{atom}'.");
                }
                else if (singleEq >= 0)
                {
                    if (singleEq == 0 || expr[(singleEq + 1)..].Trim().Length == 0)
                        _errors.Add($"{_context} condition '{_src}' has malformed var comparison '{atom}'.");
                }
                return;
            }

            if (atom.StartsWith("event:", StringComparison.OrdinalIgnoreCase))
            {
                var evtId = atom[6..].Trim();
                if (evtId.Length == 0 || (!_ctx.KnownEventIds.Contains(evtId) && _ctx.Repo.GetScheduledVisit(evtId) is null))
                {
                    _errors.Add($"{_context} condition '{_src}' references unknown event '{evtId}'.");
                }
                return;
            }

            if (atom.StartsWith("unlocked:", StringComparison.OrdinalIgnoreCase))
            {
                var key = atom[9..].Trim();
                var canonical = _ctx.Repo.GetScheduledVisit(key)?.Id ?? _ctx.Repo.GetMail(key)?.Id ?? key;
                if (key.Length == 0)
                {
                    _errors.Add($"{_context} condition '{_src}' has empty unlocked: target.");
                }
                else if (!_ctx.ProducedUnlocks.Contains(key) && !_ctx.ProducedUnlocks.Contains(canonical))
                {
                    _errors.Add($"{_context} condition '{_src}' checks unlocked:'{key}' which is never unlocked.");
                }
                return;
            }

            if (atom.StartsWith("mail_read:", StringComparison.OrdinalIgnoreCase))
            {
                var mailId = atom[10..].Trim();
                if (mailId.Length == 0 || (!_ctx.KnownMailIds.Contains(mailId) && _ctx.Repo.GetMail(mailId) is null))
                {
                    _errors.Add($"{_context} condition '{_src}' references unknown mail '{mailId}'.");
                }
                return;
            }

            if (atom.StartsWith("mail_delivered:", StringComparison.OrdinalIgnoreCase))
            {
                var mailId = atom[15..].Trim();
                if (mailId.Length == 0 || (!_ctx.KnownMailIds.Contains(mailId) && _ctx.Repo.GetMail(mailId) is null))
                {
                    _errors.Add($"{_context} condition '{_src}' references unknown mail '{mailId}'.");
                }
                return;
            }

            if (atom.StartsWith("topic:", StringComparison.OrdinalIgnoreCase))
            {
                var tag = atom[6..].Trim();
                if (tag.Length == 0)
                {
                    _errors.Add($"{_context} condition '{_src}' has empty topic: tag.");
                }
                else if (_ctx.KnownPaperTopics.Count > 0 && !_ctx.KnownPaperTopics.Contains(tag))
                {
                    _errors.Add($"{_context} condition '{_src}' references unknown topic '{tag}' not present in papers.json.");
                }
                return;
            }

            if (atom.StartsWith("memorial:", StringComparison.OrdinalIgnoreCase))
            {
                var memId = atom[9..].Trim();
                if (!_ctx.Repo.Items.TryGetValue(memId, out var memItem))
                {
                    _errors.Add($"{_context} condition '{_src}' references unknown memorial item '{memId}'.");
                }
                else if (!memItem.IsNonSellableKeepsake)
                {
                    _errors.Add($"{_context} condition '{_src}' targets non-memorial item '{memId}'.");
                }
                return;
            }

            if (atom.StartsWith("quest:", StringComparison.OrdinalIgnoreCase))
            {
                var expr = atom[6..].Trim();
                if (expr.Length == 0)
                {
                    _errors.Add($"{_context} condition '{_src}' has empty quest: target.");
                    return;
                }
                if (HasComparisonSymbol(expr) && !StoryState.TrySplitComparison(expr, out _, out _, out _))
                {
                    _errors.Add($"{_context} condition '{_src}' has invalid integer comparison '{atom}'.");
                }
                return;
            }

            if (atom.StartsWith("item:", StringComparison.OrdinalIgnoreCase))
            {
                var expr = atom[5..].Trim();
                if (expr.Length == 0)
                {
                    _errors.Add($"{_context} condition '{_src}' has empty item: target.");
                    return;
                }
                string itemId = expr;
                if (HasComparisonSymbol(expr))
                {
                    if (!StoryState.TrySplitComparison(expr, out itemId, out _, out _))
                    {
                        _errors.Add($"{_context} condition '{_src}' has invalid integer comparison '{atom}'.");
                        return;
                    }
                }
                if (!_ctx.Repo.Items.ContainsKey(itemId))
                {
                    _errors.Add($"{_context} condition '{_src}' references unknown item '{itemId}'.");
                }
                return;
            }

            if (atom.Contains(':'))
            {
                _errors.Add($"{_context} condition '{_src}' uses unknown prefix in '{atom}'.");
                return;
            }

            if (StoryState.TrySplitComparison(atom, out var lhs, out _, out _))
            {
                if (MetricNames.Contains(lhs))
                {
                    return;
                }
                if (_ctx.CheckProducedFlags && !_ctx.ProducedFlags.Contains(lhs))
                {
                    _errors.Add($"{_context} condition '{_src}' references flag '{lhs}' which is never produced.");
                }
                return;
            }

            if (HasComparisonSymbol(atom))
            {
                _errors.Add($"{_context} condition '{_src}' has invalid comparison '{atom}'.");
                return;
            }

            if (MetricNames.Contains(atom))
            {
                _errors.Add($"{_context} condition '{_src}' metric '{atom}' requires a comparison operator (e.g. '{atom}>=1').");
                return;
            }

            if (_ctx.CheckProducedFlags && !_ctx.ProducedFlags.Contains(atom))
            {
                _errors.Add($"{_context} condition '{_src}' references flag '{atom}' which is never produced.");
            }
        }

        private static bool HasComparisonSymbol(string s) =>
            s.Contains('=') || s.Contains('<') || s.Contains('>') || s.Contains('!');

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
