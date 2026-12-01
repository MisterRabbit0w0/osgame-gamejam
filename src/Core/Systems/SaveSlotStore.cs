using System.Text.Json;
using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;

namespace Shopkeeper.Core.Systems;

public sealed record PreparedSaveEnvelope(
    string SlotId,
    int SlotIndex,
    bool IsAutoSave,
    int TotalDays,
    string Json,
    SaveSlotSummary Summary,
    bool IsQuickSave = false);

public sealed class SaveSlotStore
{
    public const string AutoSaveSlotId = "auto";
    public const int AutoSaveSlotIndex = 0;
    public const string QuickSaveSlotId = "quick";
    public const int QuickSaveSlotIndex = -1;
    public const int DefaultManualSlotCount = 6;

    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = false,
        PropertyNameCaseInsensitive = true
    };

    private static readonly JsonSerializerOptions ReadOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private sealed record CachedSlotEntry(
        bool Exists,
        long Length,
        long LastWriteTicksUtc,
        int TotalDays,
        SaveSlotSummary Summary);

    private readonly string _saveDirectory;
    private readonly Func<DateTimeOffset> _utcNow;
    private readonly object _cacheLock = new();
    private readonly Dictionary<string, CachedSlotEntry> _summaryCache = new(StringComparer.Ordinal);
    private int _summaryDiskReadCount;

    public int ManualSlotCount { get; }

    /// <summary>
    /// Diagnostic counter incremented whenever a slot summary is read and parsed from disk (cache miss).
    /// </summary>
    public int SummaryDiskReadCount => Volatile.Read(ref _summaryDiskReadCount);

    public SaveSlotStore(
        string saveDirectory,
        int manualSlotCount = DefaultManualSlotCount,
        Func<DateTimeOffset>? utcNowProvider = null)
    {
        if (string.IsNullOrWhiteSpace(saveDirectory))
        {
            throw new ArgumentException("Save directory cannot be empty.", nameof(saveDirectory));
        }
        if (manualSlotCount < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(manualSlotCount), "At least one manual save slot is required.");
        }

        _saveDirectory = saveDirectory;
        ManualSlotCount = manualSlotCount;
        _utcNow = utcNowProvider ?? (() => DateTimeOffset.UtcNow);
    }

    public static string GetManualSlotId(int slotIndex) => $"slot_{slotIndex}";

    public bool IsValidSlotId(string? slotId) => TryParseSlotId(slotId, out _, out SaveSlotKind _);

    public bool TryParseSlotId(string? slotId, out int slotIndex, out bool isAutoSave)
    {
        bool ok = TryParseSlotId(slotId, out slotIndex, out SaveSlotKind kind);
        isAutoSave = ok && kind == SaveSlotKind.Auto;
        return ok;
    }

    public bool TryParseSlotId(string? slotId, out int slotIndex, out SaveSlotKind kind)
    {
        slotIndex = -1;
        kind = SaveSlotKind.Manual;
        if (string.IsNullOrWhiteSpace(slotId)) return false;

        if (string.Equals(slotId, AutoSaveSlotId, StringComparison.Ordinal))
        {
            slotIndex = AutoSaveSlotIndex;
            kind = SaveSlotKind.Auto;
            return true;
        }

        if (string.Equals(slotId, QuickSaveSlotId, StringComparison.Ordinal))
        {
            slotIndex = QuickSaveSlotIndex;
            kind = SaveSlotKind.Quick;
            return true;
        }

        const string prefix = "slot_";
        if (slotId.StartsWith(prefix, StringComparison.Ordinal) &&
            int.TryParse(slotId[prefix.Length..], out int parsed) &&
            parsed >= 1 &&
            parsed <= ManualSlotCount &&
            string.Equals(slotId, GetManualSlotId(parsed), StringComparison.Ordinal))
        {
            slotIndex = parsed;
            kind = SaveSlotKind.Manual;
            return true;
        }

        return false;
    }

    public string GetSlotFilePath(string slotId)
    {
        if (!TryParseSlotId(slotId, out int slotIndex, out SaveSlotKind kind))
        {
            throw new ArgumentException($"Invalid save slot ID '{slotId}'.", nameof(slotId));
        }

        var fileName = kind switch
        {
            SaveSlotKind.Auto => "auto.json",
            SaveSlotKind.Quick => "quick.json",
            _ => $"slot_{slotIndex}.json"
        };
        return Path.Combine(_saveDirectory, fileName);
    }

    public IReadOnlyList<SaveSlotSummary> ListSlots(int totalDays = 20)
    {
        var result = new List<SaveSlotSummary>(ManualSlotCount + 2)
        {
            ReadSlotSummary(AutoSaveSlotId, AutoSaveSlotIndex, SaveSlotKind.Auto, totalDays),
            ReadSlotSummary(QuickSaveSlotId, QuickSaveSlotIndex, SaveSlotKind.Quick, totalDays)
        };

        for (int i = 1; i <= ManualSlotCount; i++)
        {
            result.Add(ReadSlotSummary(GetManualSlotId(i), i, SaveSlotKind.Manual, totalDays));
        }

        return result;
    }

    public SaveSlotSummary GetSlot(string slotId, int totalDays = 20)
    {
        if (!TryParseSlotId(slotId, out int slotIndex, out SaveSlotKind kind))
        {
            throw new ArgumentException($"Invalid save slot ID '{slotId}'.", nameof(slotId));
        }

        return ReadSlotSummary(slotId, slotIndex, kind, totalDays);
    }

    public SaveSlotSummary GetEmptySlot(string slotId)
    {
        if (!TryParseSlotId(slotId, out int slotIndex, out SaveSlotKind kind))
        {
            throw new ArgumentException($"Invalid save slot ID '{slotId}'.", nameof(slotId));
        }

        return EmptySlot(slotId, slotIndex, kind);
    }

    public static SaveSlotSummary? ResolveQuickLoadSlot(IReadOnlyList<SaveSlotSummary> slots)
    {
        var quick = slots.FirstOrDefault(s => s.IsQuickSave);
        return quick is { IsUsable: true } ? quick : null;
    }

    public static SaveSlotSummary? ResolveMostRecentSlot(IReadOnlyList<SaveSlotSummary> slots) =>
        slots
            .Where(s => s.IsUsable)
            .OrderByDescending(s => s.Metadata!.SavedAtUtc)
            .ThenByDescending(s => s.IsQuickSave ? 2 : (!s.IsAutoSave ? 1 : 0))
            .ThenBy(s => s.SlotIndex)
            .FirstOrDefault();

    public SaveSlotSummary? ResolveQuickLoadSlot(int totalDays = 20)
    {
        var quick = ReadSlotSummary(QuickSaveSlotId, QuickSaveSlotIndex, SaveSlotKind.Quick, totalDays);
        return quick.IsUsable ? quick : null;
    }

    public SaveSlotSummary? GetMostRecentSlot(int totalDays = 20) =>
        ResolveMostRecentSlot(ListSlots(totalDays));

    public bool HasAnyValidSave(int totalDays = 20) =>
        ListSlots(totalDays).Any(s => s.IsUsable);

    public PreparedSaveEnvelope PrepareAuto(GameState state, int totalDays = 20)
    {
        ArgumentNullException.ThrowIfNull(state);
        return BuildPreparedEnvelope(AutoSaveSlotId, AutoSaveSlotIndex, SaveSlotKind.Auto, state, _utcNow(), totalDays);
    }

    public PreparedSaveEnvelope PrepareQuick(GameState state, int totalDays = 20)
    {
        ArgumentNullException.ThrowIfNull(state);
        return BuildPreparedEnvelope(QuickSaveSlotId, QuickSaveSlotIndex, SaveSlotKind.Quick, state, _utcNow(), totalDays);
    }

    public PreparedSaveEnvelope PrepareManual(int slotIndex, GameState state, int totalDays = 20)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (slotIndex < 1 || slotIndex > ManualSlotCount)
        {
            throw new ArgumentOutOfRangeException(nameof(slotIndex), $"Manual slot index must be between 1 and {ManualSlotCount}.");
        }

        var slotId = GetManualSlotId(slotIndex);
        return BuildPreparedEnvelope(slotId, slotIndex, SaveSlotKind.Manual, state, _utcNow(), totalDays);
    }

    public PreparedSaveEnvelope PrepareManual(string slotId, GameState state, int totalDays = 20)
    {
        if (!TryParseSlotId(slotId, out int slotIndex, out SaveSlotKind kind) || kind != SaveSlotKind.Manual)
        {
            throw new ArgumentException($"'{slotId}' is not a valid manual save slot ID.", nameof(slotId));
        }

        return PrepareManual(slotIndex, state, totalDays);
    }

    public SaveSlotSummary DescribeSave(string slotId, GameState snapshot, int totalDays)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (!TryParseSlotId(slotId, out int slotIndex, out SaveSlotKind kind))
        {
            throw new ArgumentException($"Invalid save slot ID '{slotId}'.", nameof(slotId));
        }

        return DescribeSave(slotId, slotIndex, kind, snapshot, _utcNow(), totalDays);
    }

    public SaveSlotSummary WriteSnapshotAtomic(
        GameState snapshot, SaveSlotSummary summary, int totalDays, bool overwrite) =>
        WritePreparedAtomic(BuildPreparedEnvelope(snapshot, summary, totalDays), overwrite);

    public SaveSlotSummary WritePreparedAtomic(PreparedSaveEnvelope prepared, bool overwrite = true)
    {
        ArgumentNullException.ThrowIfNull(prepared);
        Directory.CreateDirectory(_saveDirectory);

        var path = GetSlotFilePath(prepared.SlotId);
        var tempPath = $"{path}.{Guid.NewGuid():N}.tmp";

        try
        {
            File.WriteAllText(tempPath, prepared.Json);
            File.Move(tempPath, path, overwrite);
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                try
                {
                    File.Delete(tempPath);
                }
                catch (IOException)
                {
                    // Ignore best-effort temp cleanup errors.
                }
            }
        }

        var info = new FileInfo(path);
        lock (_cacheLock)
        {
            _summaryCache[prepared.SlotId] = new CachedSlotEntry(
                Exists: info.Exists,
                Length: info.Exists ? info.Length : 0,
                LastWriteTicksUtc: info.Exists ? info.LastWriteTimeUtc.Ticks : 0,
                TotalDays: prepared.TotalDays,
                Summary: prepared.Summary);
        }

        return prepared.Summary;
    }

    public SaveSlotSummary SaveAuto(GameState state, int totalDays = 20)
    {
        var prepared = PrepareAuto(state, totalDays);
        return WritePreparedAtomic(prepared);
    }

    public SaveSlotSummary SaveQuick(GameState state, int totalDays = 20)
    {
        var prepared = PrepareQuick(state, totalDays);
        return WritePreparedAtomic(prepared);
    }

    public SaveSlotSummary SaveManual(int slotIndex, GameState state, int totalDays = 20)
    {
        var prepared = PrepareManual(slotIndex, state, totalDays);
        return WritePreparedAtomic(prepared);
    }

    public SaveSlotSummary SaveManual(string slotId, GameState state, int totalDays = 20)
    {
        var prepared = PrepareManual(slotId, state, totalDays);
        return WritePreparedAtomic(prepared);
    }

    public GameState? LoadSlot(string slotId, GameDataRepository? data = null)
    {
        if (!TryParseSlotId(slotId, out int slotIndex, out SaveSlotKind kind))
        {
            throw new ArgumentException($"Invalid save slot ID '{slotId}'.", nameof(slotId));
        }

        var path = GetSlotFilePath(slotId);
        if (!File.Exists(path))
        {
            return null;
        }

        return TryReadSlotFile(path, slotId, slotIndex, kind, totalDays: 20, data, out _, out var state, out _)
            ? state
            : null;
    }

    public static GameState? DeserializeEnvelopeJson(string json, GameDataRepository? data = null)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!TryValidateEnvelopeRoot(doc.RootElement, out var stateElem, out _))
            {
                return null;
            }

            var parsedState = SaveManager.DeserializeElement(stateElem, data);
            if (parsedState is null || parsedState.Day < 1 || !Enum.IsDefined(parsedState.Phase))
            {
                return null;
            }

            return parsedState;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public bool DeleteSlot(string slotId)
    {
        if (!TryParseSlotId(slotId, out _, out SaveSlotKind _))
        {
            throw new ArgumentException($"Invalid save slot ID '{slotId}'.", nameof(slotId));
        }

        var path = GetSlotFilePath(slotId);
        if (!File.Exists(path))
        {
            lock (_cacheLock)
            {
                _summaryCache.Remove(slotId);
            }
            return false;
        }

        File.Delete(path);
        lock (_cacheLock)
        {
            _summaryCache.Remove(slotId);
        }
        return true;
    }

    private static PreparedSaveEnvelope BuildPreparedEnvelope(
        string slotId,
        int slotIndex,
        SaveSlotKind kind,
        GameState state,
        DateTimeOffset savedAtUtc,
        int totalDays) =>
        BuildPreparedEnvelope(state, DescribeSave(slotId, slotIndex, kind, state, savedAtUtc, totalDays), totalDays);

    private static PreparedSaveEnvelope BuildPreparedEnvelope(
        GameState state, SaveSlotSummary summary, int totalDays)
    {
        var envelope = new SaveSlotFile
        {
            Metadata = summary.Metadata!,
            State = state
        };
        var json = JsonSerializer.Serialize(envelope, WriteOptions);
        return new PreparedSaveEnvelope(
            summary.SlotId, summary.SlotIndex, summary.IsAutoSave, totalDays, json, summary, summary.IsQuickSave);
    }

    private static SaveSlotSummary DescribeSave(
        string slotId, int slotIndex, SaveSlotKind kind, GameState state, DateTimeOffset savedAtUtc, int totalDays)
    {
        bool isAutoSave = kind == SaveSlotKind.Auto;
        bool isQuickSave = kind == SaveSlotKind.Quick;
        var metadata = SaveSlotMetadata.FromState(
            slotId,
            slotIndex,
            isAutoSave,
            state,
            savedAtUtc,
            totalDays,
            isQuickSave: isQuickSave);
        return new SaveSlotSummary(
            slotId,
            slotIndex,
            isAutoSave,
            HasSave: true,
            IsCorrupted: false,
            Metadata: metadata,
            IsIncompatibleVersion: false,
            IsQuickSave: isQuickSave);
    }

    private static SaveSlotSummary EmptySlot(string slotId, int slotIndex, SaveSlotKind kind) =>
        new(slotId, slotIndex, kind == SaveSlotKind.Auto, HasSave: false, IsCorrupted: false, Metadata: null,
            IsQuickSave: kind == SaveSlotKind.Quick);

    private SaveSlotSummary ReadSlotSummary(string slotId, int slotIndex, SaveSlotKind kind, int totalDays)
    {
        bool isAutoSave = kind == SaveSlotKind.Auto;
        bool isQuickSave = kind == SaveSlotKind.Quick;
        var path = GetSlotFilePath(slotId);
        var info = new FileInfo(path);
        bool exists = info.Exists;
        long length = exists ? info.Length : 0;
        long mtimeTicks = exists ? info.LastWriteTimeUtc.Ticks : 0;

        lock (_cacheLock)
        {
            if (_summaryCache.TryGetValue(slotId, out var cached) &&
                cached.Exists == exists &&
                cached.Length == length &&
                cached.LastWriteTicksUtc == mtimeTicks &&
                cached.TotalDays == totalDays)
            {
                return cached.Summary;
            }
        }

        SaveSlotSummary summary;
        if (!exists)
        {
            summary = EmptySlot(slotId, slotIndex, kind);
        }
        else
        {
            Interlocked.Increment(ref _summaryDiskReadCount);
            if (TryReadSlotSummaryFast(path, slotId, slotIndex, kind, totalDays, out var metadata, out var isIncompatibleVersion))
            {
                summary = new SaveSlotSummary(
                    slotId,
                    slotIndex,
                    isAutoSave,
                    HasSave: true,
                    IsCorrupted: false,
                    Metadata: metadata,
                    IsIncompatibleVersion: false,
                    IsQuickSave: isQuickSave);
            }
            else
            {
                summary = new SaveSlotSummary(
                    slotId,
                    slotIndex,
                    isAutoSave,
                    HasSave: true,
                    IsCorrupted: true,
                    Metadata: null,
                    IsIncompatibleVersion: isIncompatibleVersion,
                    IsQuickSave: isQuickSave);
            }
        }

        lock (_cacheLock)
        {
            _summaryCache[slotId] = new CachedSlotEntry(exists, length, mtimeTicks, totalDays, summary);
        }

        return summary;
    }

    private static bool TryReadSlotSummaryFast(
        string path,
        string slotId,
        int slotIndex,
        SaveSlotKind kind,
        int totalDays,
        out SaveSlotMetadata? metadata,
        out bool isIncompatibleVersion)
    {
        bool isAutoSave = kind == SaveSlotKind.Auto;
        bool isQuickSave = kind == SaveSlotKind.Quick;
        metadata = null;
        isIncompatibleVersion = false;

        string json;
        try
        {
            json = File.ReadAllText(path);
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(json))
        {
            return false;
        }

        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!TryValidateEnvelopeRoot(doc.RootElement, out var stateElem, out isIncompatibleVersion))
            {
                return false;
            }

            if (!IsValidStateHeader(stateElem))
            {
                return false;
            }

            // Fast path: read only the lightweight Metadata object without deserializing the full GameState.
            if (SaveManager.TryGetPropertyIgnoreCase(doc.RootElement, "Metadata", out var metaElem) &&
                metaElem.ValueKind == JsonValueKind.Object)
            {
                var fileMeta = metaElem.Deserialize<SaveSlotMetadata>(ReadOptions);
                if (fileMeta is not null &&
                    fileMeta.Day >= 1 &&
                    Enum.IsDefined(fileMeta.Phase) &&
                    Enum.IsDefined(fileMeta.Period) &&
                    Enum.IsDefined(fileMeta.Moment))
                {
                    fileMeta.SlotId = slotId;
                    fileMeta.SlotIndex = slotIndex;
                    fileMeta.IsAutoSave = isAutoSave;
                    fileMeta.IsQuickSave = isQuickSave;
                    if (fileMeta.SavedAtUtc == default)
                    {
                        fileMeta.SavedAtUtc = GetFileLastWriteUtcSafe(path);
                    }
                    if (fileMeta.TotalDays <= 0)
                    {
                        fileMeta.TotalDays = Math.Max(1, totalDays);
                    }

                    metadata = fileMeta;
                    return true;
                }
            }

            // Fallback for hand-authored v5 envelopes that omit Metadata.
            var parsedState = SaveManager.DeserializeElement(stateElem, data: null);
            if (parsedState is null || parsedState.Day < 1 || !Enum.IsDefined(parsedState.Phase))
            {
                return false;
            }

            metadata = SaveSlotMetadata.FromState(
                slotId,
                slotIndex,
                isAutoSave,
                parsedState,
                GetFileLastWriteUtcSafe(path),
                totalDays,
                isQuickSave: isQuickSave);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static bool TryReadSlotFile(
        string path,
        string slotId,
        int slotIndex,
        SaveSlotKind kind,
        int totalDays,
        GameDataRepository? data,
        out SaveSlotMetadata? metadata,
        out GameState? state,
        out bool isIncompatibleVersion)
    {
        bool isAutoSave = kind == SaveSlotKind.Auto;
        bool isQuickSave = kind == SaveSlotKind.Quick;
        metadata = null;
        state = null;
        isIncompatibleVersion = false;

        string json;
        try
        {
            json = File.ReadAllText(path);
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(json))
        {
            return false;
        }

        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!TryValidateEnvelopeRoot(doc.RootElement, out var stateElem, out isIncompatibleVersion))
            {
                return false;
            }

            var parsedState = SaveManager.DeserializeElement(stateElem, data);
            if (parsedState is null || parsedState.Day < 1 || !Enum.IsDefined(parsedState.Phase))
            {
                return false;
            }

            SaveSlotMetadata? fileMeta = null;
            if (SaveManager.TryGetPropertyIgnoreCase(doc.RootElement, "Metadata", out var metaElem) &&
                metaElem.ValueKind == JsonValueKind.Object)
            {
                fileMeta = metaElem.Deserialize<SaveSlotMetadata>(ReadOptions);
            }

            var savedAt = fileMeta is not null && fileMeta.SavedAtUtc != default
                ? fileMeta.SavedAtUtc
                : GetFileLastWriteUtcSafe(path);
            int effectiveTotalDays = fileMeta is not null && fileMeta.TotalDays > 0
                ? fileMeta.TotalDays
                : totalDays;

            metadata = SaveSlotMetadata.FromState(
                slotId,
                slotIndex,
                isAutoSave,
                parsedState,
                savedAt,
                effectiveTotalDays,
                data,
                fallbackCustomerName: fileMeta?.CustomerName,
                isQuickSave: isQuickSave);
            state = parsedState;
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static bool TryValidateEnvelopeRoot(
        JsonElement root,
        out JsonElement stateElem,
        out bool isIncompatibleVersion)
    {
        stateElem = default;
        isIncompatibleVersion = false;

        if (root.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        if (!SaveManager.TryGetPropertyIgnoreCase(root, "Version", out var versionElem) ||
            versionElem.ValueKind != JsonValueKind.Number ||
            !versionElem.TryGetInt32(out int version))
        {
            return false;
        }

        if (version != SaveSlotFile.CurrentVersion)
        {
            isIncompatibleVersion = true;
            return false;
        }

        if (!SaveManager.TryGetPropertyIgnoreCase(root, "State", out stateElem) ||
            stateElem.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        return true;
    }

    private static bool IsValidStateHeader(JsonElement stateElem)
    {
        if (stateElem.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        if (SaveManager.TryGetPropertyIgnoreCase(stateElem, nameof(GameState.Day), out var dayElem))
        {
            if (dayElem.ValueKind != JsonValueKind.Number ||
                !dayElem.TryGetInt32(out int day) ||
                day < 1)
            {
                return false;
            }
        }

        if (SaveManager.TryGetPropertyIgnoreCase(stateElem, nameof(GameState.Phase), out var phaseElem))
        {
            if (phaseElem.ValueKind == JsonValueKind.Number)
            {
                if (!phaseElem.TryGetInt32(out int phaseInt) || !Enum.IsDefined((GamePhase)phaseInt))
                {
                    return false;
                }
            }
            else if (phaseElem.ValueKind == JsonValueKind.String)
            {
                var raw = phaseElem.GetString();
                if (string.IsNullOrWhiteSpace(raw) ||
                    !Enum.TryParse<GamePhase>(raw, ignoreCase: true, out var phaseEnum) ||
                    !Enum.IsDefined(phaseEnum))
                {
                    return false;
                }
            }
            else
            {
                return false;
            }
        }

        return true;
    }

    private static DateTimeOffset GetFileLastWriteUtcSafe(string path)
    {
        try
        {
            return new DateTimeOffset(File.GetLastWriteTimeUtc(path), TimeSpan.Zero);
        }
        catch (IOException)
        {
            return DateTimeOffset.UtcNow;
        }
    }
}
