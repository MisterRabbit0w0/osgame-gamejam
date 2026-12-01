namespace Shopkeeper.Core.State;

public sealed class StoryEventRecord
{
    public int CompletedDay { get; set; }
    public int LastTriggeredDay { get; set; }
    public bool IsCompleted { get; set; }

    internal StoryEventRecord Copy() => (StoryEventRecord)MemberwiseClone();
}

public sealed class StoryState
{
    public Dictionary<string, int> Flags { get; set; } = new(StringComparer.Ordinal);
    public int SonPerspective { get; set; }
    public int NeighborHelpCount { get; set; }
    public HashSet<int> ReadPaperDays { get; set; } = new();
    public HashSet<string> ReadMailIds { get; set; } = new(StringComparer.Ordinal);
    public HashSet<string> ClaimedMailAttachments { get; set; } = new(StringComparer.Ordinal);
    public HashSet<string> TodayTopics { get; set; } = new(StringComparer.Ordinal);

    public HashSet<string> UnlockedIds { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, int> FlagSetDay { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, StoryEventRecord> EventRecords { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, int> DeliveredMailDays { get; set; } = new(StringComparer.Ordinal);

    internal StoryState Copy()
    {
        var copy = (StoryState)MemberwiseClone();
        copy.Flags = new Dictionary<string, int>(Flags, Flags.Comparer);
        copy.ReadPaperDays = new HashSet<int>(ReadPaperDays, ReadPaperDays.Comparer);
        copy.ReadMailIds = new HashSet<string>(ReadMailIds, ReadMailIds.Comparer);
        copy.ClaimedMailAttachments = new HashSet<string>(ClaimedMailAttachments, ClaimedMailAttachments.Comparer);
        copy.TodayTopics = new HashSet<string>(TodayTopics, TodayTopics.Comparer);
        copy.UnlockedIds = new HashSet<string>(UnlockedIds, UnlockedIds.Comparer);
        copy.FlagSetDay = new Dictionary<string, int>(FlagSetDay, FlagSetDay.Comparer);
        copy.EventRecords = EventRecords.ToDictionary(
            entry => entry.Key, entry => entry.Value?.Copy()!, EventRecords.Comparer);
        copy.DeliveredMailDays = new Dictionary<string, int>(DeliveredMailDays, DeliveredMailDays.Comparer);
        return copy;
    }

    public void EnsureNormalized()
    {
        Flags = Flags is null
            ? new Dictionary<string, int>(StringComparer.Ordinal)
            : new Dictionary<string, int>(Flags, StringComparer.Ordinal);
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
        UnlockedIds = UnlockedIds is null
            ? new HashSet<string>(StringComparer.Ordinal)
            : new HashSet<string>(UnlockedIds, StringComparer.Ordinal);
        FlagSetDay = FlagSetDay is null
            ? new Dictionary<string, int>(StringComparer.Ordinal)
            : new Dictionary<string, int>(FlagSetDay, StringComparer.Ordinal);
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
        DeliveredMailDays = DeliveredMailDays is null
            ? new Dictionary<string, int>(StringComparer.Ordinal)
            : new Dictionary<string, int>(DeliveredMailDays, StringComparer.Ordinal);
    }

    public bool HasFlag(string key) =>
        !string.IsNullOrWhiteSpace(key) && GetFlag(key) > 0;

    public int GetFlag(string key) =>
        !string.IsNullOrWhiteSpace(key) && Flags.TryGetValue(key, out var val) ? val : 0;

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

    public bool Unlock(string id) =>
        !string.IsNullOrWhiteSpace(id) && UnlockedIds.Add(id);

    public bool IsUnlocked(string id) =>
        !string.IsNullOrWhiteSpace(id) && UnlockedIds.Contains(id);

    public void RecordEventVisit(string eventId, int day, bool completed = true)
    {
        if (string.IsNullOrWhiteSpace(eventId)) return;
        if (!EventRecords.TryGetValue(eventId, out var rec))
        {
            rec = new StoryEventRecord();
            EventRecords[eventId] = rec;
        }
        rec.LastTriggeredDay = day;
        if (completed)
        {
            rec.IsCompleted = true;
            rec.CompletedDay = day;
        }
    }

    public bool HasCompletedEvent(string eventId) =>
        !string.IsNullOrWhiteSpace(eventId) &&
        EventRecords.TryGetValue(eventId, out var rec) &&
        rec.IsCompleted;

    public int? GetEventCompletedDay(string eventId) =>
        !string.IsNullOrWhiteSpace(eventId) &&
        EventRecords.TryGetValue(eventId, out var rec) &&
        rec.IsCompleted &&
        rec.CompletedDay > 0
            ? rec.CompletedDay
            : null;

    public int? GetEventLastTriggeredDay(string eventId)
    {
        if (string.IsNullOrWhiteSpace(eventId) || !EventRecords.TryGetValue(eventId, out var rec))
        {
            return null;
        }
        var day = Math.Max(rec.LastTriggeredDay, rec.CompletedDay);
        return day > 0 ? day : null;
    }
}
