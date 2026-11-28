using System.Text.Json;
using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;

namespace Shopkeeper.Core.Systems;

public sealed class SaveSlotStore
{
    public const string AutoSaveSlotId = "auto";
    public const int AutoSaveSlotIndex = 0;
    public const int DefaultManualSlotCount = 6;

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly string _saveDirectory;
    private readonly Func<DateTimeOffset> _utcNow;

    public int ManualSlotCount { get; }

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

    public bool IsValidSlotId(string? slotId) => TryParseSlotId(slotId, out _, out _);

    public bool TryParseSlotId(string? slotId, out int slotIndex, out bool isAutoSave)
    {
        slotIndex = -1;
        isAutoSave = false;
        if (string.IsNullOrWhiteSpace(slotId)) return false;

        if (string.Equals(slotId, AutoSaveSlotId, StringComparison.Ordinal))
        {
            slotIndex = AutoSaveSlotIndex;
            isAutoSave = true;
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
            isAutoSave = false;
            return true;
        }

        return false;
    }

    public string GetSlotFilePath(string slotId)
    {
        if (!TryParseSlotId(slotId, out int slotIndex, out bool isAutoSave))
        {
            throw new ArgumentException($"Invalid save slot ID '{slotId}'.", nameof(slotId));
        }

        var fileName = isAutoSave ? "auto.json" : $"slot_{slotIndex}.json";
        return Path.Combine(_saveDirectory, fileName);
    }

    public IReadOnlyList<SaveSlotSummary> ListSlots(int totalDays = 20)
    {
        var result = new List<SaveSlotSummary>(ManualSlotCount + 1)
        {
            ReadSlotSummary(AutoSaveSlotId, AutoSaveSlotIndex, isAutoSave: true, totalDays)
        };

        for (int i = 1; i <= ManualSlotCount; i++)
        {
            result.Add(ReadSlotSummary(GetManualSlotId(i), i, isAutoSave: false, totalDays));
        }

        return result;
    }

    public SaveSlotSummary GetSlot(string slotId, int totalDays = 20)
    {
        if (!TryParseSlotId(slotId, out int slotIndex, out bool isAutoSave))
        {
            throw new ArgumentException($"Invalid save slot ID '{slotId}'.", nameof(slotId));
        }

        return ReadSlotSummary(slotId, slotIndex, isAutoSave, totalDays);
    }

    public SaveSlotSummary? GetMostRecentSlot(int totalDays = 20)
    {
        return ListSlots(totalDays)
            .Where(s => s.IsUsable)
            .OrderByDescending(s => s.Metadata!.SavedAtUtc)
            .ThenByDescending(s => !s.IsAutoSave)
            .ThenBy(s => s.SlotIndex)
            .FirstOrDefault();
    }

    public bool HasAnyValidSave(int totalDays = 20) =>
        ListSlots(totalDays).Any(s => s.IsUsable);

    public SaveSlotSummary SaveAuto(GameState state, int totalDays = 20)
    {
        ArgumentNullException.ThrowIfNull(state);
        var meta = WriteEnvelopeAtomic(AutoSaveSlotId, AutoSaveSlotIndex, isAutoSave: true, state, _utcNow(), totalDays);
        return new SaveSlotSummary(AutoSaveSlotId, AutoSaveSlotIndex, true, true, false, meta);
    }

    public SaveSlotSummary SaveManual(int slotIndex, GameState state, int totalDays = 20)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (slotIndex < 1 || slotIndex > ManualSlotCount)
        {
            throw new ArgumentOutOfRangeException(nameof(slotIndex), $"Manual slot index must be between 1 and {ManualSlotCount}.");
        }

        var slotId = GetManualSlotId(slotIndex);
        var meta = WriteEnvelopeAtomic(slotId, slotIndex, isAutoSave: false, state, _utcNow(), totalDays);
        return new SaveSlotSummary(slotId, slotIndex, false, true, false, meta);
    }

    public SaveSlotSummary SaveManual(string slotId, GameState state, int totalDays = 20)
    {
        if (!TryParseSlotId(slotId, out int slotIndex, out bool isAutoSave) || isAutoSave)
        {
            throw new ArgumentException($"'{slotId}' is not a valid manual save slot ID.", nameof(slotId));
        }

        return SaveManual(slotIndex, state, totalDays);
    }

    public GameState? LoadSlot(string slotId, GameDataRepository? data = null)
    {
        if (!TryParseSlotId(slotId, out int slotIndex, out bool isAutoSave))
        {
            throw new ArgumentException($"Invalid save slot ID '{slotId}'.", nameof(slotId));
        }

        var path = GetSlotFilePath(slotId);
        if (!File.Exists(path))
        {
            return null;
        }

        return TryReadSlotFile(path, slotId, slotIndex, isAutoSave, totalDays: 20, data, out _, out var state, out _)
            ? state
            : null;
    }

    public bool DeleteSlot(string slotId)
    {
        if (!TryParseSlotId(slotId, out _, out _))
        {
            throw new ArgumentException($"Invalid save slot ID '{slotId}'.", nameof(slotId));
        }

        var path = GetSlotFilePath(slotId);
        if (!File.Exists(path))
        {
            return false;
        }

        File.Delete(path);
        return true;
    }

    private SaveSlotMetadata WriteEnvelopeAtomic(
        string slotId,
        int slotIndex,
        bool isAutoSave,
        GameState state,
        DateTimeOffset savedAtUtc,
        int totalDays)
    {
        Directory.CreateDirectory(_saveDirectory);

        var metadata = SaveSlotMetadata.FromState(slotId, slotIndex, isAutoSave, state, savedAtUtc, totalDays);
        var envelope = new SaveSlotFile
        {
            Version = SaveSlotFile.CurrentVersion,
            Metadata = metadata,
            State = state
        };

        var json = JsonSerializer.Serialize(envelope, Options);
        var path = GetSlotFilePath(slotId);
        var tempPath = $"{path}.{Guid.NewGuid():N}.tmp";

        try
        {
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, path, overwrite: true);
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

        return metadata;
    }

    private SaveSlotSummary ReadSlotSummary(string slotId, int slotIndex, bool isAutoSave, int totalDays)
    {
        var path = GetSlotFilePath(slotId);
        if (!File.Exists(path))
        {
            return new SaveSlotSummary(slotId, slotIndex, isAutoSave, HasSave: false, IsCorrupted: false, Metadata: null);
        }

        if (TryReadSlotFile(path, slotId, slotIndex, isAutoSave, totalDays, data: null, out var metadata, out _, out var isIncompatibleVersion))
        {
            return new SaveSlotSummary(slotId, slotIndex, isAutoSave, HasSave: true, IsCorrupted: false, Metadata: metadata);
        }

        return new SaveSlotSummary(slotId, slotIndex, isAutoSave, HasSave: true, IsCorrupted: true, Metadata: null, IsIncompatibleVersion: isIncompatibleVersion);
    }

    private static bool TryReadSlotFile(
        string path,
        string slotId,
        int slotIndex,
        bool isAutoSave,
        int totalDays,
        GameDataRepository? data,
        out SaveSlotMetadata? metadata,
        out GameState? state,
        out bool isIncompatibleVersion)
    {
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
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                return false;
            }

            if (!SaveManager.TryGetPropertyIgnoreCase(doc.RootElement, "Version", out var versionElem) ||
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

            if (!SaveManager.TryGetPropertyIgnoreCase(doc.RootElement, "State", out var stateElem))
            {
                return false;
            }

            var parsedState = SaveManager.DeserializeElement(stateElem, data);
            if (parsedState is null || parsedState.Day < 1 || !Enum.IsDefined(parsedState.Phase))
            {
                return false;
            }

            SaveSlotMetadata? fileMeta = null;
            if (SaveManager.TryGetPropertyIgnoreCase(doc.RootElement, "Metadata", out var metaElem))
            {
                fileMeta = metaElem.Deserialize<SaveSlotMetadata>(Options);
            }

            var savedAt = fileMeta is not null && fileMeta.SavedAtUtc != default
                ? fileMeta.SavedAtUtc
                : GetFileLastWriteUtcSafe(path);
            int effectiveTotalDays = fileMeta is not null && fileMeta.TotalDays > 0
                ? fileMeta.TotalDays
                : totalDays;

            // Always derive authoritative summary fields from State so UI matches loaded state even if edited.
            metadata = SaveSlotMetadata.FromState(
                slotId,
                slotIndex,
                isAutoSave,
                parsedState,
                savedAt,
                effectiveTotalDays,
                data,
                fallbackCustomerName: fileMeta?.CustomerName);
            state = parsedState;
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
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
