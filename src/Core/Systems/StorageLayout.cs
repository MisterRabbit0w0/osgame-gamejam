using System.Globalization;
using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;

namespace Shopkeeper.Core.Systems;

public sealed record StorageEntry(string Key, string ItemId, bool IsOffer = false);

public sealed record StorageCapacitySnapshot(
    int CabinetTotalCells,
    int CabinetOccupiedCells,
    int CabinetTradableOccupiedCells,
    int CounterTotalCells,
    int CounterOccupiedCells,
    bool HasOverflow,
    bool CanReceive1x1,
    bool CanReceive2x1,
    bool CanReceive2x2)
{
    public double CabinetOccupancy =>
        CabinetTotalCells > 0 ? Math.Clamp((double)CabinetOccupiedCells / CabinetTotalCells, 0.0, 1.0) : 0.0;

    public double CabinetTradableOccupancy =>
        CabinetTotalCells > 0 ? Math.Clamp((double)CabinetTradableOccupiedCells / CabinetTotalCells, 0.0, 1.0) : 0.0;

    public bool CanReceiveFootprint(int width, int height)
    {
        if (width <= 1 && height <= 1) return CanReceive1x1;
        if (width >= 2 && height >= 2) return CanReceive2x2;
        return CanReceive2x1;
    }
}

/// <summary>
/// Continuous cabinet (6x5) and counter (3x3) placement solver.
/// Economic inventory quantities remain authoritative on <see cref="GameState"/>.
/// </summary>
public sealed class StorageLayout(GameState state, Func<string, ItemDef?> findItem)
{
    private const string Probe1x1ItemId = "__capacity_probe_1x1";
    private const string Probe2x1ItemId = "__capacity_probe_2x1";
    private const string Probe2x2ItemId = "__capacity_probe_2x2";

    private static readonly ItemDef Probe1x1Def = new() { Id = Probe1x1ItemId, GridWidth = 1, GridHeight = 1, SellPrice = 1 };
    private static readonly ItemDef Probe2x1Def = new() { Id = Probe2x1ItemId, GridWidth = 2, GridHeight = 1, SellPrice = 1 };
    private static readonly ItemDef Probe2x2Def = new() { Id = Probe2x2ItemId, GridWidth = 2, GridHeight = 2, SellPrice = 1 };

    public const int CounterColumns = 3;
    public const int CounterRows = 3;
    public const int CabinetColumns = 6;
    public const int CabinetRowCount = 5;

    /// <summary>
    /// Pure read-only capacity and footprint feasibility snapshot matching <see cref="CanReceive"/> semantics
    /// (including rotation and tradable-over-memorial priority) without mutating <paramref name="sourceState"/>.
    /// </summary>
    public static StorageCapacitySnapshot AnalyzeCapacity(GameState sourceState, Func<string, ItemDef?> findItem)
    {
        ArgumentNullException.ThrowIfNull(sourceState);
        ArgumentNullException.ThrowIfNull(findItem);

        // Shallow copy only the storage-relevant slices so probing never mutates live state or RNG/serials.
        var probeState = new GameState
        {
            Phase = GamePhase.MorningBriefing,
            WarehouseWidth = sourceState.WarehouseWidth,
            WarehouseHeight = sourceState.WarehouseHeight,
            NextItemSerial = Math.Max(1, sourceState.NextItemSerial),
            WarehouseItems = sourceState.WarehouseItems
                .Where(w => w is not null)
                .Select(w => w.Copy())
                .ToList(),
            CounterItem = sourceState.CounterItem?.Copy(),
            PendingDeliveryItemIds = new List<string>(sourceState.PendingDeliveryItemIds),
            MemorialItems = sourceState.MemorialItems
                .Where(m => m is not null)
                .Select(m => m.Copy())
                .ToList(),
            StoragePlacements = sourceState.StoragePlacements is null
                ? new Dictionary<string, StoragePlacement>(StringComparer.Ordinal)
                : sourceState.StoragePlacements
                    .Where(kv => !string.IsNullOrWhiteSpace(kv.Key) && kv.Value is not null)
                    .ToDictionary(kv => kv.Key, kv => kv.Value.Copy(), StringComparer.Ordinal)
        };

        ItemDef? ProbeFind(string id) => id switch
        {
            Probe1x1ItemId => Probe1x1Def,
            Probe2x1ItemId => Probe2x1Def,
            Probe2x2ItemId => Probe2x2Def,
            _ => findItem(id)
        };

        var layout = new StorageLayout(probeState, ProbeFind);
        layout.Sync();

        int cabinetTotal = CabinetColumns * layout.CabinetRows;
        int counterTotal = CounterColumns * CounterRows;
        int cabinetOccupied = 0;
        int cabinetTradableOccupied = 0;
        int counterOccupied = 0;

        foreach (var entry in layout.Entries)
        {
            if (entry.IsOffer ||
                probeState.StoragePlacements is null ||
                !probeState.StoragePlacements.TryGetValue(entry.Key, out var placement) ||
                placement is null)
            {
                continue;
            }

            var (w, h) = layout.Footprint(entry, placement.Rotated);
            int area = Math.Max(1, w * h);
            if (string.Equals(placement.Area, "cabinet", StringComparison.Ordinal))
            {
                cabinetOccupied += area;
                if (!layout.IsMemorial(entry))
                {
                    cabinetTradableOccupied += area;
                }
            }
            else if (string.Equals(placement.Area, "counter", StringComparison.Ordinal))
            {
                counterOccupied += area;
            }
        }

        bool hasUnplacedTradable = layout.UnplacedEntries.Any(e => !e.IsOffer && !layout.IsMemorial(e));
        bool hasOverflow = hasUnplacedTradable;

        bool can1x1 = false;
        bool can2x1 = false;
        bool can2x2 = false;

        if (!hasUnplacedTradable)
        {
            bool ProbeFits(string probeItemId)
            {
                var candidate = new StorageEntry("probe:" + probeItemId, probeItemId);
                layout.Entries.Add(candidate);
                bool fits = layout.FindSpace(candidate, "cabinet") is not null ||
                            layout.FindSpace(candidate, "counter") is not null;
                layout.Entries.Remove(candidate);
                return fits;
            }

            can1x1 = ProbeFits(Probe1x1ItemId);
            can2x1 = ProbeFits(Probe2x1ItemId);
            can2x2 = ProbeFits(Probe2x2ItemId);

            if ((!can1x1 || !can2x1 || !can2x2) && probeState.StoragePlacements is not null)
            {
                // Match CanReceive(): tradable stock takes priority over keepsake display.
                foreach (var mem in layout.Entries.Where(layout.IsMemorial))
                {
                    probeState.StoragePlacements.Remove(mem.Key);
                }
                if (!can1x1) can1x1 = ProbeFits(Probe1x1ItemId);
                if (!can2x1) can2x1 = ProbeFits(Probe2x1ItemId);
                if (!can2x2) can2x2 = ProbeFits(Probe2x2ItemId);
            }
        }

        return new StorageCapacitySnapshot(
            CabinetTotalCells: cabinetTotal,
            CabinetOccupiedCells: Math.Min(cabinetTotal, cabinetOccupied),
            CabinetTradableOccupiedCells: Math.Min(cabinetTotal, cabinetTradableOccupied),
            CounterTotalCells: counterTotal,
            CounterOccupiedCells: Math.Min(counterTotal, counterOccupied),
            HasOverflow: hasOverflow,
            CanReceive1x1: can1x1,
            CanReceive2x1: can2x1,
            CanReceive2x2: can2x2);
    }

    /// <summary>
    /// Pure read-only check verifying whether <paramref name="quantity"/> copies of <paramref name="itemId"/>
    /// can all be placed across the continuous cabinet (6x5) + counter (3x3) layout (including rotation and
    /// tradable-over-memorial priority) without mutating <paramref name="sourceState"/>.
    /// </summary>
    public static bool CanReceiveMultiple(
        GameState sourceState,
        Func<string, ItemDef?> findItem,
        string itemId,
        int quantity)
    {
        ArgumentNullException.ThrowIfNull(sourceState);
        ArgumentNullException.ThrowIfNull(findItem);

        if (quantity <= 0)
        {
            return true;
        }
        if (string.IsNullOrWhiteSpace(itemId))
        {
            return false;
        }

        var item = findItem(itemId);
        if (item is not null && item.IsNonSellableKeepsake)
        {
            return true;
        }

        var probeState = new GameState
        {
            Phase = GamePhase.MorningBriefing,
            WarehouseWidth = sourceState.WarehouseWidth,
            WarehouseHeight = sourceState.WarehouseHeight,
            NextItemSerial = Math.Max(1, sourceState.NextItemSerial),
            WarehouseItems = sourceState.WarehouseItems
                .Where(w => w is not null)
                .Select(w => w.Copy())
                .ToList(),
            CounterItem = sourceState.CounterItem?.Copy(),
            PendingDeliveryItemIds = new List<string>(sourceState.PendingDeliveryItemIds),
            MemorialItems = sourceState.MemorialItems
                .Where(m => m is not null)
                .Select(m => m.Copy())
                .ToList(),
            StoragePlacements = sourceState.StoragePlacements is null
                ? new Dictionary<string, StoragePlacement>(StringComparer.Ordinal)
                : sourceState.StoragePlacements
                    .Where(kv => !string.IsNullOrWhiteSpace(kv.Key) && kv.Value is not null)
                    .ToDictionary(kv => kv.Key, kv => kv.Value.Copy(), StringComparer.Ordinal)
        };

        var layout = new StorageLayout(probeState, findItem);
        layout.Sync();
        if (layout.UnplacedEntries.Any(e => !e.IsOffer && !layout.IsMemorial(e)))
        {
            return false;
        }

        bool evictedMemorials = false;
        for (int k = 0; k < quantity; k++)
        {
            var candidate = new StorageEntry($"probe-multi:{k}:{itemId}", itemId);
            layout.Entries.Add(candidate);
            var spot = layout.FindSpace(candidate, "cabinet") ?? layout.FindSpace(candidate, "counter");
            if (spot is null && !evictedMemorials && probeState.StoragePlacements is not null)
            {
                evictedMemorials = true;
                foreach (var mem in layout.Entries.Where(layout.IsMemorial))
                {
                    probeState.StoragePlacements.Remove(mem.Key);
                }
                spot = layout.FindSpace(candidate, "cabinet") ?? layout.FindSpace(candidate, "counter");
            }

            if (spot is null)
            {
                return false;
            }

            probeState.StoragePlacements ??= new Dictionary<string, StoragePlacement>(StringComparer.Ordinal);
            probeState.StoragePlacements[candidate.Key] = spot;
        }

        return true;
    }

    public List<StorageEntry> Entries { get; } = new();
    public GameState State => state;
    public (string Key, string ItemId)? ActiveStoryOffer { get; set; }
    public int CabinetRows => state.WarehouseHeight > 0 ? state.WarehouseHeight : CabinetRowCount;
    public List<StorageEntry> UnplacedEntries =>
        Entries.Where(e => state.StoragePlacements is null || !state.StoragePlacements.ContainsKey(e.Key)).ToList();

    public (int Width, int Height) Footprint(StorageEntry entry, bool rotated)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var item = findItem(entry.ItemId);
        int rawW = item?.StorageWidth ?? 1;
        int rawH = item?.StorageHeight ?? 1;
        var (width, height) = ItemDef.IsAllowedGridSize(rawW, rawH)
            ? (rawW, rawH)
            : (Math.Clamp(rawW, 1, 2), Math.Clamp(rawH, 1, 2));
        return rotated ? (height, width) : (width, height);
    }

    public void Sync()
    {
        Entries.Clear();

        if (state.Phase == GamePhase.CustomerServe &&
            state.CurrentVisit is { Kind: VisitKind.TradeSellToShop, TradeOutcome: TradeVisitOutcome.Pending, OfferItemId: { Length: > 0 } offerItemId } visit)
        {
            Entries.Add(new StorageEntry("offer:" + visit.VisitId, offerItemId, IsOffer: true));
        }
        else if (ActiveStoryOffer is { Key.Length: > 0, ItemId.Length: > 0 } storyOffer)
        {
            Entries.Add(new StorageEntry(storyOffer.Key, storyOffer.ItemId, IsOffer: true));
        }

        var economy = new EconomySystem();
        var ownedEntries = new List<StorageEntry>();

        foreach (var w in state.WarehouseItems)
        {
            if (w is null || string.IsNullOrWhiteSpace(w.ItemId)) continue;
            if (string.IsNullOrWhiteSpace(w.InstanceId))
            {
                w.InstanceId = economy.NextInstanceId(state);
            }
            ownedEntries.Add(new StorageEntry(w.InstanceId, w.ItemId));
        }

        if (state.CounterItem is { ItemId.Length: > 0 } counter)
        {
            if (string.IsNullOrWhiteSpace(counter.InstanceId))
            {
                counter.InstanceId = economy.NextInstanceId(state);
            }
            ownedEntries.Add(new StorageEntry(counter.InstanceId, counter.ItemId));
        }

        var pendingCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var pendingId in state.PendingDeliveryItemIds)
        {
            if (string.IsNullOrWhiteSpace(pendingId)) continue;
            int idx = pendingCounts.GetValueOrDefault(pendingId);
            pendingCounts[pendingId] = idx + 1;
            ownedEntries.Add(new StorageEntry($"pending:{pendingId}#{idx}", pendingId));
        }

        // Preserve stable per-item instance ordering while sorting deterministically by ItemId.
        foreach (var group in ownedEntries.GroupBy(e => e.ItemId, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            Entries.AddRange(group);
        }

        foreach (string id in state.MemorialIds.Where(s => !string.IsNullOrWhiteSpace(s)).Distinct(StringComparer.Ordinal))
        {
            Entries.Add(new StorageEntry("memorial:" + id, id));
        }

        var old = new Dictionary<string, StoragePlacement>(StringComparer.Ordinal);
        if (state.StoragePlacements is not null)
        {
            foreach (var (k, v) in state.StoragePlacements)
            {
                if (!string.IsNullOrWhiteSpace(k) && v is not null)
                {
                    old[k] = v;
                }
            }
        }

        var resolvedSaved = ResolveSavedPlacements(ownedEntries, old);
        state.StoragePlacements = new Dictionary<string, StoragePlacement>(StringComparer.Ordinal);

        var tradableOwned = Entries.Where(e => !e.IsOffer && !IsMemorialEntry(e)).ToList();
        var memorialEntries = Entries.Where(e => !e.IsOffer && IsMemorialEntry(e)).ToList();
        var offerEntries = Entries.Where(e => e.IsOffer).ToList();

        // 1. Restore existing valid placements for tradable owned stock first so new items never steal saved cells.
        foreach (var entry in tradableOwned)
        {
            if (resolvedSaved.TryGetValue(entry.Key, out var saved) && CanPlace(entry.Key, saved))
            {
                state.StoragePlacements[entry.Key] = saved;
            }
        }

        // 2. Auto-pack newly acquired tradable stock: counter-origin items stay on counter first;
        //    other stock (starting inventory, commissions) packs into cabinet first, then counter.
        //    Preserve original deterministic order whenever everything fits; only if any new entry
        //    remains unplaced, retry those newly acquired entries largest-footprint-first so 1x1
        //    items do not shatter 2x2/2x1 holes on tight boards.
        var newTradable = tradableOwned
            .Where(e => !state.StoragePlacements.ContainsKey(e.Key))
            .ToList();

        void AutoPackTradable(IEnumerable<StorageEntry> entries)
        {
            foreach (var entry in entries)
            {
                bool preferCounter = state.CounterItem is not null &&
                                     string.Equals(state.CounterItem.InstanceId, entry.Key, StringComparison.Ordinal);
                var free = preferCounter
                    ? (FindSpace(entry, "counter") ?? FindSpace(entry, "cabinet"))
                    : (FindSpace(entry, "cabinet") ?? FindSpace(entry, "counter"));
                if (free is not null)
                {
                    state.StoragePlacements[entry.Key] = free;
                }
            }
        }

        AutoPackTradable(newTradable);
        int initialUnplaced = newTradable.Count(e => !state.StoragePlacements.ContainsKey(e.Key));
        if (initialUnplaced > 0 && newTradable.Count > 1)
        {
            var initialPlacements = new Dictionary<string, StoragePlacement>(StringComparer.Ordinal);
            foreach (var entry in newTradable)
            {
                if (state.StoragePlacements.Remove(entry.Key, out var placed))
                {
                    initialPlacements[entry.Key] = placed;
                }
            }

            AutoPackTradable(newTradable.OrderByDescending(e =>
            {
                var (fw, fh) = Footprint(e, rotated: false);
                return fw * fh;
            }));

            int repackUnplaced = newTradable.Count(e => !state.StoragePlacements.ContainsKey(e.Key));
            if (repackUnplaced >= initialUnplaced)
            {
                foreach (var entry in newTradable)
                {
                    state.StoragePlacements.Remove(entry.Key);
                }
                foreach (var (k, v) in initialPlacements)
                {
                    state.StoragePlacements[k] = v;
                }
            }
        }

        // 3. Keepsakes/memorials enter on the counter first so the player manually stores them in the cabinet
        //    (falling back to cabinet only when the counter is full).
        foreach (var entry in memorialEntries)
        {
            if (resolvedSaved.TryGetValue(entry.Key, out var saved) && CanPlace(entry.Key, saved))
            {
                state.StoragePlacements[entry.Key] = saved;
            }
        }
        foreach (var entry in memorialEntries)
        {
            if (state.StoragePlacements.ContainsKey(entry.Key)) continue;
            var free = FindSpace(entry, "counter") ?? FindSpace(entry, "cabinet");
            if (free is not null)
            {
                state.StoragePlacements[entry.Key] = free;
            }
        }

        // 4. Place customer offer strictly on free counter space without evicting owned items.
        foreach (var entry in offerEntries)
        {
            if (resolvedSaved.TryGetValue(entry.Key, out var saved) && CanPlace(entry.Key, saved))
            {
                state.StoragePlacements[entry.Key] = saved;
            }
            else if (FindSpace(entry, "counter") is { } freeOffer)
            {
                state.StoragePlacements[entry.Key] = freeOffer;
            }
        }
    }

    public bool CanPlace(string key, StoragePlacement proposed)
    {
        if (string.IsNullOrWhiteSpace(key) || proposed is null)
        {
            return false;
        }

        var entry = Entries.FirstOrDefault(e => string.Equals(e.Key, key, StringComparison.Ordinal));
        if (entry is null || proposed.Area is not ("counter" or "cabinet"))
        {
            return false;
        }

        if (entry.IsOffer && proposed.Area != "counter")
        {
            return false;
        }

        var (width, height) = Footprint(entry, proposed.Rotated);
        int columns = proposed.Area == "counter" ? CounterColumns : CabinetColumns;
        int rows = proposed.Area == "counter" ? CounterRows : CabinetRows;
        if (proposed.X < 0 || proposed.Y < 0 || proposed.X > columns - width || proposed.Y > rows - height)
        {
            return false;
        }

        if (state.StoragePlacements is null)
        {
            return true;
        }

        foreach (var other in Entries)
        {
            if (string.Equals(other.Key, key, StringComparison.Ordinal) ||
                !state.StoragePlacements.TryGetValue(other.Key, out var p) ||
                p is null ||
                !string.Equals(p.Area, proposed.Area, StringComparison.Ordinal))
            {
                continue;
            }

            var (w, h) = Footprint(other, p.Rotated);
            if (proposed.X < p.X + w && proposed.X + width > p.X &&
                proposed.Y < p.Y + h && proposed.Y + height > p.Y)
            {
                return false;
            }
        }

        return true;
    }

    public bool TryMove(string key, StoragePlacement proposed)
    {
        if (string.IsNullOrWhiteSpace(key) || proposed is null)
        {
            return false;
        }
        if (Entries.Any(e => string.Equals(e.Key, key, StringComparison.Ordinal) && e.IsOffer))
        {
            return false;
        }
        if (!CanPlace(key, proposed))
        {
            return false;
        }

        state.StoragePlacements ??= new Dictionary<string, StoragePlacement>(StringComparer.Ordinal);
        state.StoragePlacements[key] = proposed.Copy();
        return true;
    }

    public List<StorageEntry>? GetMatchingCounterItems(string requiredItemId, int requiredQuantity = 1)
    {
        if (string.IsNullOrWhiteSpace(requiredItemId) ||
            requiredQuantity <= 0 ||
            state.StoragePlacements is null)
        {
            return null;
        }

        var item = findItem(requiredItemId);
        if (item is null ||
            item.IsNonSellableKeepsake ||
            state.Inventory.GetValueOrDefault(requiredItemId) < requiredQuantity)
        {
            return null;
        }

        var counter = Entries
            .Where(e => !IsMemorialEntry(e) &&
                        state.StoragePlacements.TryGetValue(e.Key, out var p) &&
                        p is not null &&
                        p.Area == "counter")
            .ToList();
        if (counter.Count != requiredQuantity)
        {
            return null;
        }

        foreach (var entry in counter)
        {
            if (entry.IsOffer ||
                IsMemorialEntry(entry) ||
                !string.Equals(entry.ItemId, requiredItemId, StringComparison.Ordinal))
            {
                return null;
            }
        }

        return counter;
    }

    public StorageEntry? GetMatchingCounterSale(CustomerVisit visit)
    {
        if (visit is null ||
            visit.Kind != VisitKind.TradeBuyFromShop ||
            visit.TradeOutcome != TradeVisitOutcome.Pending ||
            string.IsNullOrWhiteSpace(visit.RequestItemId))
        {
            return null;
        }

        var matched = GetMatchingCounterItems(visit.RequestItemId, 1);
        return matched is { Count: 1 } ? matched[0] : null;
    }

    public StoragePlacement? FindSpace(
        StorageEntry entry,
        string area,
        Dictionary<string, StoragePlacement>? obstacles = null)
    {
        if (entry is null || area is not ("counter" or "cabinet"))
        {
            return null;
        }

        var (unrotatedW, unrotatedH) = Footprint(entry, rotated: false);
        bool[] orientations = unrotatedW == unrotatedH ? [false] : [false, true];
        int columns = area == "counter" ? CounterColumns : CabinetColumns;
        int rows = area == "counter" ? CounterRows : CabinetRows;

        foreach (bool rotated in orientations)
        {
            var (w, h) = Footprint(entry, rotated);
            for (int y = 0; y <= rows - h; y++)
            {
                for (int x = 0; x <= columns - w; x++)
                {
                    var p = new StoragePlacement { Area = area, X = x, Y = y, Rotated = rotated };
                    if (!CanPlace(entry.Key, p))
                    {
                        continue;
                    }

                    if (obstacles is not null && Entries.Any(e =>
                        !string.Equals(e.Key, entry.Key, StringComparison.Ordinal) &&
                        obstacles.TryGetValue(e.Key, out var other) &&
                        other is not null &&
                        string.Equals(other.Area, area, StringComparison.Ordinal) &&
                        x < other.X + Footprint(e, other.Rotated).Width &&
                        x + w > other.X &&
                        y < other.Y + Footprint(e, other.Rotated).Height &&
                        y + h > other.Y))
                    {
                        continue;
                    }

                    return p;
                }
            }
        }

        return null;
    }

    public bool CanReceive(string itemId)
    {
        if (string.IsNullOrWhiteSpace(itemId))
        {
            return false;
        }

        var item = findItem(itemId);
        if (item is not null && item.IsNonSellableKeepsake)
        {
            return true;
        }

        var originalEntries = new List<StorageEntry>(Entries);
        var originalPlacements = state.StoragePlacements is null
            ? new Dictionary<string, StoragePlacement>(StringComparer.Ordinal)
            : state.StoragePlacements
                .Where(kv => !string.IsNullOrWhiteSpace(kv.Key) && kv.Value is not null)
                .ToDictionary(kv => kv.Key, kv => kv.Value.Copy(), StringComparer.Ordinal);

        try
        {
            Sync();
            if (UnplacedEntries.Any(e => !e.IsOffer && !IsMemorialEntry(e)))
            {
                return false;
            }
            if (Entries.Any(e => e.IsOffer &&
                                 string.Equals(e.ItemId, itemId, StringComparison.Ordinal) &&
                                 state.StoragePlacements is not null &&
                                 state.StoragePlacements.ContainsKey(e.Key)))
            {
                return true;
            }

            var candidate = new StorageEntry("capacity-check", itemId);
            Entries.Add(candidate);
            bool fits = FindSpace(candidate, "cabinet") is not null ||
                        FindSpace(candidate, "counter") is not null;
            if (!fits && state.StoragePlacements is not null)
            {
                // Tradable stock takes priority over keepsake display in Sync(), so memorials never lock out capacity.
                foreach (var mem in Entries.Where(IsMemorialEntry))
                {
                    state.StoragePlacements.Remove(mem.Key);
                }
                fits = FindSpace(candidate, "cabinet") is not null ||
                       FindSpace(candidate, "counter") is not null;
            }
            Entries.Remove(candidate);
            return fits;
        }
        finally
        {
            Entries.Clear();
            Entries.AddRange(originalEntries);
            state.StoragePlacements = originalPlacements;
        }
    }

    public bool CanReceiveOnCounter(string itemId)
    {
        if (string.IsNullOrWhiteSpace(itemId))
        {
            return false;
        }

        var item = findItem(itemId);
        if (item is not null && item.IsNonSellableKeepsake)
        {
            return true;
        }

        var originalEntries = new List<StorageEntry>(Entries);
        var originalPlacements = state.StoragePlacements is null
            ? new Dictionary<string, StoragePlacement>(StringComparer.Ordinal)
            : state.StoragePlacements
                .Where(kv => !string.IsNullOrWhiteSpace(kv.Key) && kv.Value is not null)
                .ToDictionary(kv => kv.Key, kv => kv.Value.Copy(), StringComparer.Ordinal);

        try
        {
            Sync();
            if (UnplacedEntries.Any(e => !e.IsOffer && !IsMemorialEntry(e)))
            {
                return false;
            }
            if (Entries.Any(e => e.IsOffer &&
                                 string.Equals(e.ItemId, itemId, StringComparison.Ordinal) &&
                                 state.StoragePlacements is not null &&
                                 state.StoragePlacements.TryGetValue(e.Key, out var p) &&
                                 p is not null &&
                                 string.Equals(p.Area, "counter", StringComparison.Ordinal)))
            {
                return true;
            }

            var candidate = new StorageEntry("counter-capacity-check", itemId);
            Entries.Add(candidate);
            bool fits = FindSpace(candidate, "counter") is not null;
            Entries.Remove(candidate);
            return fits;
        }
        finally
        {
            Entries.Clear();
            Entries.AddRange(originalEntries);
            state.StoragePlacements = originalPlacements;
        }
    }

    public bool IsMemorial(StorageEntry entry) => IsMemorialEntry(entry);

    private bool IsMemorialEntry(StorageEntry entry) =>
        entry.Key.StartsWith("memorial:", StringComparison.Ordinal) ||
        (findItem(entry.ItemId)?.IsNonSellableKeepsake ?? false);

    private Dictionary<string, StoragePlacement> ResolveSavedPlacements(
        List<StorageEntry> ownedEntries,
        Dictionary<string, StoragePlacement> old)
    {
        var resolved = new Dictionary<string, StoragePlacement>(StringComparer.Ordinal);
        var claimedOldKeys = new HashSet<string>(StringComparer.Ordinal);

        foreach (var entry in Entries)
        {
            if (old.TryGetValue(entry.Key, out var exact) && exact is not null)
            {
                resolved[entry.Key] = exact.Copy();
                claimedOldKeys.Add(entry.Key);
            }
        }

        // Migrate unclaimed legacy "${itemId}#${index}" or drained "pending:${itemId}#${index}" placements
        // onto instance-keyed entries so neither legacy saves nor purchase handoffs lose placement/rotation.
        foreach (var group in ownedEntries.GroupBy(e => e.ItemId, StringComparer.Ordinal))
        {
            var itemId = group.Key;
            var groupList = group.ToList();
            var legacyCandidates = FindUnclaimedIndexedKeys(old, claimedOldKeys, itemId);
            if (legacyCandidates.Count == 0)
            {
                continue;
            }

            for (int ordinal = 0; ordinal < groupList.Count; ordinal++)
            {
                var entry = groupList[ordinal];
                if (resolved.ContainsKey(entry.Key))
                {
                    continue;
                }

                string preferredLegacy = $"{itemId}#{ordinal}";
                string preferredPending = $"pending:{itemId}#{ordinal}";
                string? chosenOldKey = null;

                if (!claimedOldKeys.Contains(preferredLegacy) && old.ContainsKey(preferredLegacy))
                {
                    chosenOldKey = preferredLegacy;
                }
                else if (!claimedOldKeys.Contains(preferredPending) && old.ContainsKey(preferredPending))
                {
                    chosenOldKey = preferredPending;
                }
                else
                {
                    chosenOldKey = legacyCandidates
                        .FirstOrDefault(c => !claimedOldKeys.Contains(c.Key)).Key;
                }

                if (chosenOldKey is not null &&
                    old.TryGetValue(chosenOldKey, out var migrated) &&
                    migrated is not null)
                {
                    resolved[entry.Key] = migrated.Copy();
                    claimedOldKeys.Add(chosenOldKey);
                }
            }
        }

        return resolved;
    }

    private static List<(string Key, int Index)> FindUnclaimedIndexedKeys(
        Dictionary<string, StoragePlacement> old,
        HashSet<string> claimedOldKeys,
        string itemId)
    {
        var result = new List<(string Key, int Index, int KindOrder)>();
        string legacyPrefix = itemId + "#";
        string pendingPrefix = "pending:" + itemId + "#";

        foreach (var key in old.Keys)
        {
            if (claimedOldKeys.Contains(key)) continue;

            if (key.StartsWith(legacyPrefix, StringComparison.Ordinal) &&
                int.TryParse(key.AsSpan(legacyPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out int legacyIdx))
            {
                result.Add((key, legacyIdx, 0));
            }
            else if (key.StartsWith(pendingPrefix, StringComparison.Ordinal) &&
                     int.TryParse(key.AsSpan(pendingPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out int pendingIdx))
            {
                result.Add((key, pendingIdx, 1));
            }
        }

        return result
            .OrderBy(x => x.KindOrder)
            .ThenBy(x => x.Index)
            .ThenBy(x => x.Key, StringComparer.Ordinal)
            .Select(x => (x.Key, x.Index))
            .ToList();
    }
}
