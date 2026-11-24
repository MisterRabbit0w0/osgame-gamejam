namespace Shopkeeper.Core.State;

public sealed class StoryVisitSnapshot
{
    public string EventId { get; set; } = "";
    public Dictionary<string, int> FlagsBefore { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> VarsBefore { get; set; } = new(StringComparer.Ordinal);

    public void EnsureNormalized()
    {
        EventId ??= "";
        FlagsBefore = FlagsBefore is null
            ? new Dictionary<string, int>(StringComparer.Ordinal)
            : new Dictionary<string, int>(FlagsBefore, StringComparer.Ordinal);
        VarsBefore = VarsBefore is null
            ? new Dictionary<string, string>(StringComparer.Ordinal)
            : new Dictionary<string, string>(VarsBefore, StringComparer.Ordinal);
    }
}

public sealed class StoryEventRecord
{
    public string EventId { get; set; } = "";
    public string? StoryArcId { get; set; }
    public int CompletedDay { get; set; }
    public int LastTriggeredDay { get; set; }
    public int CustomerSlot { get; set; }
    public string? DialogueId { get; set; }
    public bool IsCompleted { get; set; }
    public int TriggerCount { get; set; }
    public Dictionary<string, int> RecordedFlags { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> RecordedVars { get; set; } = new(StringComparer.Ordinal);
}

public sealed class StoryState
{
    public Dictionary<string, int> Flags { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, int> QuestStages { get; set; } = new(StringComparer.Ordinal);
    public int SonPerspective { get; set; }
    public int NeighborHelpCount { get; set; }
    public HashSet<int> ReadPaperDays { get; set; } = new();
    public HashSet<string> ReadMailIds { get; set; } = new(StringComparer.Ordinal);
    public HashSet<string> ClaimedMailAttachments { get; set; } = new(StringComparer.Ordinal);
    public HashSet<string> TodayTopics { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, int> CompletedVisitDay { get; set; } = new(StringComparer.Ordinal);

    // Version 3 additive story-processor fields (default-initialized for Version 1/2 save compatibility).
    public HashSet<string> UnlockedIds { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, int> UnlockedDay { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, int> FlagSetDay { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> StoryVars { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, StoryEventRecord> EventRecords { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, int> DeliveredMailDays { get; set; } = new(StringComparer.Ordinal);

    public void EnsureNormalized()
    {
        Flags = Flags is null
            ? new Dictionary<string, int>(StringComparer.Ordinal)
            : new Dictionary<string, int>(Flags, StringComparer.Ordinal);
        QuestStages = QuestStages is null
            ? new Dictionary<string, int>(StringComparer.Ordinal)
            : new Dictionary<string, int>(QuestStages, StringComparer.Ordinal);
        ReadPaperDays ??= new HashSet<int>();
        ReadMailIds = ReadMailIds is null
            ? new HashSet<string>(StringComparer.Ordinal)
            : new HashSet<string>(ReadMailIds, StringComparer.Ordinal);
        ClaimedMailAttachments = ClaimedMailAttachments is null
            ? new HashSet<string>(StringComparer.Ordinal)
            : new HashSet<string>(ClaimedMailAttachments, StringComparer.Ordinal);
        TodayTopics = TodayTopics is null
            ? new HashSet<string>(StringComparer.Ordinal)
            : new HashSet<string>(TodayTopics, StringComparer.Ordinal);
        CompletedVisitDay = CompletedVisitDay is null
            ? new Dictionary<string, int>(StringComparer.Ordinal)
            : new Dictionary<string, int>(CompletedVisitDay, StringComparer.Ordinal);
        UnlockedIds = UnlockedIds is null
            ? new HashSet<string>(StringComparer.Ordinal)
            : new HashSet<string>(UnlockedIds, StringComparer.Ordinal);
        UnlockedDay = UnlockedDay is null
            ? new Dictionary<string, int>(StringComparer.Ordinal)
            : new Dictionary<string, int>(UnlockedDay, StringComparer.Ordinal);
        FlagSetDay = FlagSetDay is null
            ? new Dictionary<string, int>(StringComparer.Ordinal)
            : new Dictionary<string, int>(FlagSetDay, StringComparer.Ordinal);
        StoryVars = StoryVars is null
            ? new Dictionary<string, string>(StringComparer.Ordinal)
            : new Dictionary<string, string>(StoryVars, StringComparer.Ordinal);
        EventRecords = EventRecords is null
            ? new Dictionary<string, StoryEventRecord>(StringComparer.Ordinal)
            : new Dictionary<string, StoryEventRecord>(EventRecords, StringComparer.Ordinal);
        var nullRecordKeys = EventRecords
            .Where(kv => kv.Value is null)
            .Select(kv => kv.Key)
            .ToList();
        foreach (var badKey in nullRecordKeys)
        {
            EventRecords.Remove(badKey);
        }
        foreach (var rec in EventRecords.Values)
        {
            rec.RecordedFlags = rec.RecordedFlags is null
                ? new Dictionary<string, int>(StringComparer.Ordinal)
                : new Dictionary<string, int>(rec.RecordedFlags, StringComparer.Ordinal);
            rec.RecordedVars = rec.RecordedVars is null
                ? new Dictionary<string, string>(StringComparer.Ordinal)
                : new Dictionary<string, string>(rec.RecordedVars, StringComparer.Ordinal);
        }
        DeliveredMailDays = DeliveredMailDays is null
            ? new Dictionary<string, int>(StringComparer.Ordinal)
            : new Dictionary<string, int>(DeliveredMailDays, StringComparer.Ordinal);
    }

    public bool HasFlag(string key)
    {
        if (string.IsNullOrWhiteSpace(key)) return false;

        var trimmed = key.Trim();
        if (trimmed.StartsWith('!'))
        {
            return !HasFlag(trimmed[1..]);
        }

        if (TrySplitComparison(trimmed, out var flagName, out var op, out var rhs))
        {
            var lhs = GetFlag(flagName);
            return op switch
            {
                ">=" => lhs >= rhs,
                "<=" => lhs <= rhs,
                "==" => lhs == rhs,
                "!=" => lhs != rhs,
                ">" => lhs > rhs,
                "<" => lhs < rhs,
                _ => false
            };
        }

        return Flags.TryGetValue(trimmed, out var val) && val > 0;
    }

    public int GetFlag(string key) => Flags.TryGetValue(key, out var val) ? val : 0;

    public void SetFlag(string key, int value = 1)
    {
        if (string.IsNullOrWhiteSpace(key)) return;
        Flags[key] = value;
    }

    public void SetFlag(string key, int value, int day)
    {
        if (string.IsNullOrWhiteSpace(key)) return;
        Flags[key] = value;
        if (day > 0)
        {
            FlagSetDay[key] = day;
        }
    }

    public void ClearFlag(string key)
    {
        if (string.IsNullOrWhiteSpace(key)) return;
        Flags.Remove(key);
        FlagSetDay.Remove(key);
    }

    public void AddFlag(string key, int delta = 1)
    {
        if (string.IsNullOrWhiteSpace(key)) return;
        Flags[key] = GetFlag(key) + delta;
    }

    public void AddFlag(string key, int delta, int day)
    {
        if (string.IsNullOrWhiteSpace(key)) return;
        Flags[key] = GetFlag(key) + delta;
        if (day > 0)
        {
            FlagSetDay[key] = day;
        }
    }

    public string? GetVar(string key) =>
        !string.IsNullOrWhiteSpace(key) && StoryVars.TryGetValue(key, out var val) ? val : null;

    public void SetVar(string key, string value)
    {
        if (string.IsNullOrWhiteSpace(key)) return;
        StoryVars[key] = value;
    }

    public void ClearVar(string key)
    {
        if (string.IsNullOrWhiteSpace(key)) return;
        StoryVars.Remove(key);
    }

    public bool Unlock(string id, int day)
    {
        if (string.IsNullOrWhiteSpace(id)) return false;
        bool added = UnlockedIds.Add(id);
        if (day > 0 && !UnlockedDay.ContainsKey(id))
        {
            UnlockedDay[id] = day;
        }
        return added;
    }

    public bool IsUnlocked(string id) =>
        !string.IsNullOrWhiteSpace(id) && UnlockedIds.Contains(id);

    public bool HasCompletedEvent(string eventId)
    {
        if (string.IsNullOrWhiteSpace(eventId)) return false;
        if (EventRecords.TryGetValue(eventId, out var rec))
        {
            return rec.IsCompleted;
        }
        return CompletedVisitDay.ContainsKey(eventId);
    }

    public int? GetEventCompletedDay(string eventId)
    {
        if (string.IsNullOrWhiteSpace(eventId)) return null;
        if (EventRecords.TryGetValue(eventId, out var rec) && rec.IsCompleted && rec.CompletedDay > 0)
        {
            return rec.CompletedDay;
        }
        if (CompletedVisitDay.TryGetValue(eventId, out var day) && day > 0)
        {
            return day;
        }
        return null;
    }

    public int? GetEventLastTriggeredDay(string eventId)
    {
        if (string.IsNullOrWhiteSpace(eventId)) return null;
        if (EventRecords.TryGetValue(eventId, out var rec))
        {
            var d = Math.Max(rec.LastTriggeredDay, rec.CompletedDay);
            if (d > 0) return d;
        }
        if (CompletedVisitDay.TryGetValue(eventId, out var day) && day > 0)
        {
            return day;
        }
        return null;
    }

    public static bool TrySplitComparison(string expr, out string name, out string op, out int value)
    {
        name = "";
        op = "";
        value = 0;

        string[] operators = [">=", "<=", "==", "!=", ">", "<"];
        foreach (var candidate in operators)
        {
            var idx = expr.IndexOf(candidate, StringComparison.Ordinal);
            if (idx > 0 && int.TryParse(expr.AsSpan(idx + candidate.Length).Trim(), out var parsed))
            {
                name = expr[..idx].Trim();
                op = candidate;
                value = parsed;
                return name.Length > 0;
            }
        }
        return false;
    }
}
