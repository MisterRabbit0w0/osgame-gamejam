using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;

namespace Shopkeeper.Core.Systems;

public sealed record StorageEntry(string Key, string ItemId, bool IsOffer = false);

/// <summary>Physical layout is saved separately from economic inventory quantities.</summary>
public sealed class StorageLayout(GameState state, Func<string, ItemDef?> findItem)
{
    public const int CounterColumns = 12;
    public const int CounterRows = 3;
    public const int CabinetColumns = 6;
    public const int CabinetRowCount = 8;
    public List<StorageEntry> Entries { get; } = new();
    public GameState State => state;
    public int CabinetRows => CabinetRowCount;
    public List<StorageEntry> UnplacedEntries => Entries.Where(e => !state.StoragePlacements.ContainsKey(e.Key)).ToList();

    public (int Width, int Height) Footprint(StorageEntry entry, bool rotated)
    {
        var item = findItem(entry.ItemId);
        int width = Math.Clamp(item?.StorageWidth ?? 1, 1, CabinetColumns);
        int height = Math.Clamp(item?.StorageHeight ?? 1, 1, CounterRows);
        return rotated ? (height, width) : (width, height);
    }

    public void Sync()
    {
        Entries.Clear();
        if (state.Phase == GamePhase.CustomerServe &&
            state.CurrentVisit is { Kind: VisitKind.TradeSellToShop, OfferItemId: not null } visit)
            Entries.Add(new StorageEntry("offer:" + visit.VisitId, visit.OfferItemId, true));
        foreach (var (id, quantity) in state.Inventory.OrderBy(p => p.Key))
            for (int index = 0; index < quantity; index++)
                Entries.Add(new StorageEntry($"{id}#{index}", id));
        foreach (string id in state.MemorialIds.Distinct())
            Entries.Add(new StorageEntry("memorial:" + id, id));

        var old = state.StoragePlacements;
        state.StoragePlacements = new Dictionary<string, StoragePlacement>(StringComparer.Ordinal);
        foreach (var entry in Entries)
        {
            if (old.TryGetValue(entry.Key, out var saved) && saved is not null &&
                CanPlace(entry.Key, saved))
                state.StoragePlacements[entry.Key] = saved;
            else
            {
                StoragePlacement? free = entry.IsOffer ? FindSpace(entry, "counter", old) : null;
                free ??= entry.IsOffer ? new StoragePlacement { Area = "counter" } : FindSpace(entry, "cabinet") ?? FindSpace(entry, "counter");
                if (free is not null) state.StoragePlacements[entry.Key] = free;
            }
        }
    }

    public bool CanPlace(string key, StoragePlacement proposed)
    {
        var entry = Entries.FirstOrDefault(e => e.Key == key);
        if (entry is null || proposed.Area is not ("counter" or "cabinet") ||
            (entry.IsOffer && proposed.Area != "counter")) return false;
        var (width, height) = Footprint(entry, proposed.Rotated);
        int columns = proposed.Area == "counter" ? CounterColumns : CabinetColumns;
        int rows = proposed.Area == "counter" ? CounterRows : CabinetRows;
        if (proposed.X < 0 || proposed.Y < 0 || proposed.X > columns - width || proposed.Y > rows - height) return false;
        foreach (var other in Entries)
        {
            if (other.Key == key || !state.StoragePlacements.TryGetValue(other.Key, out var p) || p.Area != proposed.Area) continue;
            var (w, h) = Footprint(other, p.Rotated);
            if (proposed.X < p.X + w && proposed.X + width > p.X && proposed.Y < p.Y + h && proposed.Y + height > p.Y)
                return false;
        }
        return true;
    }

    public bool TryMove(string key, StoragePlacement proposed)
    {
        if (Entries.Any(e => e.Key == key && e.IsOffer)) return false;
        if (!CanPlace(key, proposed)) return false;
        state.StoragePlacements[key] = proposed.Copy();
        return true;
    }

    public StorageEntry? GetMatchingCounterSale(CustomerVisit visit)
    {
        var counter = Entries.Where(e => state.StoragePlacements.TryGetValue(e.Key, out var p) && p.Area == "counter").ToList();
        if (counter.Count != 1) return null;
        var entry = counter[0];
        var item = findItem(entry.ItemId);
        if (entry.IsOffer || entry.Key.StartsWith("memorial:", StringComparison.Ordinal) || item is null || item.IsMemorial ||
            state.Inventory.GetValueOrDefault(entry.ItemId) <= 0) return null;
        return visit.Kind switch
        {
            VisitKind.TradeBuyFromShop when visit.RequestItemId == entry.ItemId => entry,
            VisitKind.TradeBuyCategoryFromShop when visit.RequestCategory == item.Category => entry,
            _ => null
        };
    }

    private StoragePlacement? FindSpace(StorageEntry entry, string area, Dictionary<string, StoragePlacement>? obstacles = null)
    {
        int columns = area == "counter" ? CounterColumns : CabinetColumns;
        int rows = area == "counter" ? CounterRows : CabinetRows;
        for (int y = 0; y < rows; y++)
        for (int x = 0; x < columns; x++)
        {
            var p = new StoragePlacement { Area = area, X = x, Y = y };
            if (!CanPlace(entry.Key, p)) continue;
            var (w, h) = Footprint(entry, false);
            if (obstacles is not null && Entries.Where(e => e.Key != entry.Key).Any(e =>
                obstacles.TryGetValue(e.Key, out var other) && other is not null && other.Area == area &&
                x < other.X + Footprint(e, other.Rotated).Width && x + w > other.X &&
                y < other.Y + Footprint(e, other.Rotated).Height && y + h > other.Y)) continue;
            return p;
        }
        return null;
    }

    public bool CanReceive(string itemId)
    {
        var original = state.StoragePlacements;
        try
        {
            Sync();
            if (UnplacedEntries.Any(e => !e.IsOffer)) return false;
            if (Entries.Any(e => e.IsOffer && e.ItemId == itemId && state.StoragePlacements.ContainsKey(e.Key))) return true;
            var candidate = new StorageEntry("capacity-check", itemId);
            Entries.Add(candidate);
            bool fits = FindSpace(candidate, "cabinet") is not null || FindSpace(candidate, "counter") is not null;
            Entries.Remove(candidate);
            return fits;
        }
        finally { state.StoragePlacements = original; }
    }
}
