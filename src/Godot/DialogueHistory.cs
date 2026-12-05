using Shopkeeper.Core;
using Shopkeeper.Core.State;

namespace Shopkeeper.GodotUI;

public enum LogEntryKind
{
    Dialogue,
    Choice,
    Trade,
    Notice
}

public sealed record DialogueLogEntry(
    int Day,
    string Speaker,
    string Text,
    LogEntryKind Kind);

public sealed class DialogueHistory
{
    private readonly List<DialogueLogEntry> _entries = new();
    private string _lastSignature = string.Empty;

    public IReadOnlyList<DialogueLogEntry> Entries => _entries;

    public void Clear()
    {
        _entries.Clear();
        _lastSignature = string.Empty;
    }

    public void RecordLine(int day, string speaker, string text, LogEntryKind kind = LogEntryKind.Dialogue, string? dedupeKey = null)
    {
        if (string.IsNullOrWhiteSpace(text)) return;

        var sig = dedupeKey ?? $"{day}|{kind}|{speaker}|{text}";
        if (string.Equals(_lastSignature, sig, StringComparison.Ordinal))
        {
            return;
        }

        _lastSignature = sig;
        _entries.Add(new DialogueLogEntry(day, speaker, ShopTheme.NormalizeQuotes(text.Trim()), kind));
        if (_entries.Count > 160)
        {
            _entries.RemoveAt(0);
        }
    }

    public void SyncFromSession(GameSession session)
    {
        var st = session.State;
        if (st.CurrentVisit is null || st.Phase is GamePhase.Title or GamePhase.Bankruptcy or GamePhase.GoodEnding) return;

        var visit = st.CurrentVisit;
        if (visit.Kind == VisitKind.StoryDialogue && session.ActiveDialogue is not null)
        {
            var node = session.ActiveDialogue.CurrentNode;
            string eventKey = string.IsNullOrWhiteSpace(visit.ScheduledEventId)
                ? session.ActiveDialogue.Graph.Id
                : visit.ScheduledEventId;
            if (ShopTheme.TryUnwrapPureNarration(node.Text, out var narration))
            {
                RecordLine(
                    st.Day,
                    "旁白",
                    narration,
                    LogEntryKind.Notice,
                    $"dlg|{st.Day}|{visit.VisitId}|{eventKey}|{node.Id}");
            }
            else
            {
                RecordLine(
                    st.Day,
                    node.Speaker,
                    node.Text,
                    LogEntryKind.Dialogue,
                    $"dlg|{st.Day}|{visit.VisitId}|{eventKey}|{node.Id}");
            }
        }
        else if (visit.IsInPostTradeDialogue && visit.CurrentPostTradeLine is { } farewellLine)
        {
            RecordLine(
                st.Day,
                visit.DisplayName,
                ShopTheme.QuoteSpeech(farewellLine),
                LogEntryKind.Dialogue,
                $"farewell|{st.Day}|{visit.VisitId}|{visit.PostTradeLineIndex}");
        }
        else
        {
            RecordLine(
                st.Day,
                visit.DisplayName,
                ShopTheme.QuoteSpeech(visit.Greeting),
                LogEntryKind.Dialogue,
                $"greet|{st.Day}|{visit.VisitId}");
        }
    }
}
