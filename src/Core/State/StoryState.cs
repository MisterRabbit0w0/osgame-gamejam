namespace Shopkeeper.Core.State;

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

    public bool HasFlag(string key)
    {
        if (string.IsNullOrWhiteSpace(key)) return false;

        var geIdx = key.IndexOf(">=", StringComparison.Ordinal);
        if (geIdx > 0 && int.TryParse(key.AsSpan(geIdx + 2), out var minVal))
        {
            return GetFlag(key[..geIdx].Trim()) >= minVal;
        }

        return Flags.TryGetValue(key, out var val) && val > 0;
    }
    public int GetFlag(string key) => Flags.TryGetValue(key, out var val) ? val : 0;
    public void SetFlag(string key, int value = 1) => Flags[key] = value;
    public void ClearFlag(string key) => Flags.Remove(key);
    public void AddFlag(string key, int delta = 1) => Flags[key] = GetFlag(key) + delta;
}
