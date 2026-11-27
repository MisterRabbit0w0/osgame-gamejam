using System.Text.RegularExpressions;

namespace Shopkeeper.Core.Systems;

public static class DialoguePortraitRules
{
    private static readonly Regex KeyFormatRegex = new(@"^[a-z][a-z0-9_]*$", RegexOptions.Compiled);

    public static readonly IReadOnlyList<string> CanonicalExpressions = new[]
    {
        "neutral",
        "warm",
        "smile",
        "tired",
        "somber",
        "grateful",
        "hopeful",
        "nervous",
        "ashamed",
        "excited",
        "curious",
        "serious",
        "surprised"
    };

    private static readonly HashSet<string> AllowedExpressionSet =
        new(CanonicalExpressions, StringComparer.Ordinal);

    public static bool IsValidKeyFormat(string? value) =>
        !string.IsNullOrWhiteSpace(value) && KeyFormatRegex.IsMatch(value.Trim());

    public static string NormalizeExpression(string? expression) =>
        string.IsNullOrWhiteSpace(expression) ? "neutral" : expression.Trim().ToLowerInvariant();

    public static bool IsAllowedExpression(string? expression)
    {
        var normalized = NormalizeExpression(expression);
        return AllowedExpressionSet.Contains(normalized);
    }

    public static bool IsKnownPortraitKey(string portraitKey, IReadOnlySet<string> knownCustomerPortraitKeys)
    {
        if (!IsValidKeyFormat(portraitKey)) return false;

        var trimmed = portraitKey.Trim();
        if (knownCustomerPortraitKeys.Contains(trimmed)) return true;

        foreach (var baseKey in knownCustomerPortraitKeys)
        {
            if (trimmed.StartsWith(baseKey + "_", StringComparison.Ordinal) &&
                trimmed.Length > baseKey.Length + 1)
            {
                return true;
            }
        }

        return false;
    }

    public static IReadOnlyList<string> GetCandidatePortraitKeys(
        string? portraitKey,
        string? expression,
        string? fallbackPortraitKey = null)
    {
        var candidates = new List<string>(4);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void AddCandidate(string candidate)
        {
            if (!string.IsNullOrWhiteSpace(candidate) && seen.Add(candidate))
            {
                candidates.Add(candidate);
            }
        }

        var pk = portraitKey?.Trim() ?? string.Empty;
        var fb = fallbackPortraitKey?.Trim() ?? string.Empty;
        var expr = string.IsNullOrWhiteSpace(expression)
            ? string.Empty
            : expression.Trim().ToLowerInvariant();

        if (pk.Length > 0)
        {
            if (expr.Length > 0)
            {
                AddCandidate($"{pk}_{expr}");
            }
            AddCandidate(pk);
            AddCandidate($"{pk}_neutral");
        }

        if (fb.Length > 0 && !string.Equals(fb, pk, StringComparison.OrdinalIgnoreCase))
        {
            if (expr.Length > 0)
            {
                AddCandidate($"{fb}_{expr}");
            }
            AddCandidate(fb);
            AddCandidate($"{fb}_neutral");
        }

        return candidates;
    }
}
