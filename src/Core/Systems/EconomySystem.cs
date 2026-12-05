using System.Text.Json.Serialization;
using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;

namespace Shopkeeper.Core.Systems;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ActionErrorCode
{
    None = 0,
    InvalidPhase,
    NoActiveVisit,
    InvalidVisitKind,
    UnknownItem,
    ItemNotTradable,
    InsufficientCash,
    InsufficientMaterial,
    ItemNotFound,
    CounterOccupied,
    CounterEmpty,
    CounterItemMismatch,
    WarehouseFull,
    OutOfBounds,
    CellOccupied,
    CommissionNotFound,
    CommissionLocked,
    CommissionNotDue,
    CommissionAlreadyClaimed,
    CommissionDailyLimitReached,
    CommissionRecipeDailyLimitReached,
    CommissionPastFinalDay,
    MailNotFound,
    MailNotArrived
}

public readonly record struct ActionResult(
    bool Success,
    string Message,
    ActionErrorCode ErrorCode = ActionErrorCode.None);

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ItemPlacementLocation
{
    None = 0,
    Warehouse,
    Counter,
    PendingDelivery,
    MemorialVault
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum CounterMatchStatus
{
    NotSellingVisit = 0,
    Empty,
    Matched,
    Mismatched
}

public sealed class EconomySystem
{
    public bool IsMemorialStorageItem(ItemDef? item) =>
        item is not null && item.IsNonSellableKeepsake;

    public bool IsMemorialStorageItem(GameDataRepository? data, string? itemId) =>
        data is not null &&
        !string.IsNullOrWhiteSpace(itemId) &&
        IsMemorialStorageItem(data.GetItem(itemId));

    public string NextInstanceId(GameState state)
    {
        if (state.NextItemSerial < 1)
        {
            state.NextItemSerial = 1;
        }

        while (true)
        {
            var candidate = $"item_{state.NextItemSerial++}";
            bool inUse = (state.CounterItem is not null &&
                          string.Equals(state.CounterItem.InstanceId, candidate, StringComparison.Ordinal)) ||
                         state.WarehouseItems.Any(w => string.Equals(w.InstanceId, candidate, StringComparison.Ordinal)) ||
                         state.MemorialItems.Any(m => string.Equals(m.InstanceId, candidate, StringComparison.Ordinal));
            if (!inUse)
            {
                return candidate;
            }
        }
    }

    public (int Width, int Height) GetItemFootprint(GameDataRepository? data, string itemId)
    {
        var item = data?.GetItem(itemId);
        if (item is not null && ItemDef.IsAllowedGridSize(item.GridWidth, item.GridHeight))
        {
            return (item.GridWidth, item.GridHeight);
        }
        return (1, 1);
    }

    public bool IsInBounds(GameState state, int x, int y, int width, int height)
    {
        return width > 0 &&
               height > 0 &&
               x >= 0 &&
               y >= 0 &&
               x + width <= state.WarehouseWidth &&
               y + height <= state.WarehouseHeight;
    }

    public bool CanPlaceInWarehouse(
        GameState state,
        int width,
        int height,
        int x,
        int y,
        string? ignoreInstanceId = null)
    {
        if (!IsInBounds(state, x, y, width, height))
        {
            return false;
        }

        foreach (var other in state.WarehouseItems)
        {
            if (!string.IsNullOrEmpty(ignoreInstanceId) &&
                string.Equals(other.InstanceId, ignoreInstanceId, StringComparison.Ordinal))
            {
                continue;
            }

            if (RectanglesOverlap(x, y, width, height, other.X, other.Y, other.Width, other.Height))
            {
                return false;
            }
        }

        return true;
    }

    public bool CanPlaceItemInWarehouse(
        GameState state,
        GameDataRepository data,
        string itemId,
        int x,
        int y,
        string? ignoreInstanceId = null)
    {
        if (IsMemorialStorageItem(data, itemId))
        {
            return false;
        }

        var (w, h) = GetItemFootprint(data, itemId);
        return CanPlaceInWarehouse(state, w, h, x, y, ignoreInstanceId);
    }

    public bool TryFindFreeSlot(
        GameState state,
        int width,
        int height,
        out int x,
        out int y,
        string? ignoreInstanceId = null)
    {
        for (int cy = 0; cy <= state.WarehouseHeight - height; cy++)
        {
            for (int cx = 0; cx <= state.WarehouseWidth - width; cx++)
            {
                if (CanPlaceInWarehouse(state, width, height, cx, cy, ignoreInstanceId))
                {
                    x = cx;
                    y = cy;
                    return true;
                }
            }
        }

        x = -1;
        y = -1;
        return false;
    }

    public bool TryFindFreeSlotAllowRotate(
        GameState state,
        int width,
        int height,
        out int x,
        out int y,
        out int placedWidth,
        out int placedHeight,
        string? ignoreInstanceId = null)
    {
        if (TryFindFreeSlot(state, width, height, out x, out y, ignoreInstanceId))
        {
            placedWidth = width;
            placedHeight = height;
            return true;
        }

        if (width != height && TryFindFreeSlot(state, height, width, out x, out y, ignoreInstanceId))
        {
            placedWidth = height;
            placedHeight = width;
            return true;
        }

        placedWidth = width;
        placedHeight = height;
        return false;
    }

    public bool TryFindFreeSlotForItem(
        GameState state,
        GameDataRepository data,
        string itemId,
        out int x,
        out int y,
        string? ignoreInstanceId = null)
    {
        if (IsMemorialStorageItem(data, itemId))
        {
            x = -1;
            y = -1;
            return false;
        }

        var (w, h) = GetItemFootprint(data, itemId);
        return TryFindFreeSlot(state, w, h, out x, out y, ignoreInstanceId);
    }

    public WarehouseItem? GetWarehouseItem(GameState state, string instanceId)
    {
        if (string.IsNullOrWhiteSpace(instanceId)) return null;
        return state.WarehouseItems.FirstOrDefault(
            w => string.Equals(w.InstanceId, instanceId, StringComparison.Ordinal));
    }

    public WarehouseItem? GetItemAtCell(GameState state, int x, int y)
    {
        if (x < 0 || y < 0 || x >= state.WarehouseWidth || y >= state.WarehouseHeight)
        {
            return null;
        }

        return state.WarehouseItems.FirstOrDefault(w => w.OccupiesCell(x, y));
    }

    public int GetTotalCellCount(GameState state) =>
        Math.Max(0, state.WarehouseWidth) * Math.Max(0, state.WarehouseHeight);

    public int GetOccupiedCellCount(GameState state) =>
        state.WarehouseItems.Sum(w => Math.Max(0, w.Width) * Math.Max(0, w.Height));

    public int GetFreeCellCount(GameState state) =>
        Math.Max(0, GetTotalCellCount(state) - GetOccupiedCellCount(state));

    public int GetItemCount(
        GameState state,
        string itemId,
        bool includeCounter = true,
        bool includePending = true,
        bool includeMemorials = true)
    {
        if (string.IsNullOrWhiteSpace(itemId)) return 0;

        int count = 0;
        foreach (var item in state.WarehouseItems)
        {
            if (string.Equals(item.ItemId, itemId, StringComparison.Ordinal))
            {
                count++;
            }
        }

        if (includeCounter &&
            state.CounterItem is not null &&
            string.Equals(state.CounterItem.ItemId, itemId, StringComparison.Ordinal))
        {
            count++;
        }

        if (includePending)
        {
            foreach (var pendingId in state.PendingDeliveryItemIds)
            {
                if (string.Equals(pendingId, itemId, StringComparison.Ordinal))
                {
                    count++;
                }
            }
        }

        if (includeMemorials)
        {
            foreach (var memorial in state.MemorialItems)
            {
                if (string.Equals(memorial.ItemId, itemId, StringComparison.Ordinal))
                {
                    count++;
                }
            }
        }

        return count;
    }

    public Dictionary<string, int> GetStockCountsByItemId(
        GameState state,
        bool includeCounter = true,
        bool includePending = false)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var item in state.WarehouseItems)
        {
            counts[item.ItemId] = counts.GetValueOrDefault(item.ItemId) + 1;
        }

        if (includeCounter && state.CounterItem is not null)
        {
            counts[state.CounterItem.ItemId] = counts.GetValueOrDefault(state.CounterItem.ItemId) + 1;
        }

        if (includePending)
        {
            foreach (var pendingId in state.PendingDeliveryItemIds)
            {
                counts[pendingId] = counts.GetValueOrDefault(pendingId) + 1;
            }
        }

        return counts;
    }

    public ActionResult TryAddItemToWarehouse(
        GameState state,
        GameDataRepository? data,
        string itemId,
        out WarehouseItem? placed,
        int? preferredX = null,
        int? preferredY = null)
    {
        placed = null;
        if (string.IsNullOrWhiteSpace(itemId))
        {
            return new ActionResult(false, "物品编号为空。", ActionErrorCode.UnknownItem);
        }

        if (data is not null && !data.Items.ContainsKey(itemId))
        {
            return new ActionResult(false, $"未知物品：{itemId}", ActionErrorCode.UnknownItem);
        }

        if (IsMemorialStorageItem(data, itemId))
        {
            var memName = data?.GetItem(itemId)?.Name ?? itemId;
            return new ActionResult(false, $"「{memName}」是留念物，只能存放在留念库。", ActionErrorCode.ItemNotTradable);
        }

        var (w, h) = GetItemFootprint(data, itemId);
        int tx;
        int ty;
        int placedW = w;
        int placedH = h;

        if (preferredX.HasValue && preferredY.HasValue)
        {
            tx = preferredX.Value;
            ty = preferredY.Value;
            if (!IsInBounds(state, tx, ty, w, h))
            {
                return new ActionResult(false, "超出仓库范围。", ActionErrorCode.OutOfBounds);
            }
            if (!CanPlaceInWarehouse(state, w, h, tx, ty))
            {
                return new ActionResult(false, "该位置已被占用。", ActionErrorCode.CellOccupied);
            }
        }
        else if (!TryFindFreeSlotAllowRotate(state, w, h, out tx, out ty, out placedW, out placedH))
        {
            return new ActionResult(false, "仓库已满。", ActionErrorCode.WarehouseFull);
        }

        placed = new WarehouseItem
        {
            InstanceId = NextInstanceId(state),
            ItemId = itemId,
            X = tx,
            Y = ty,
            Width = placedW,
            Height = placedH,
            AcquiredDay = Math.Max(1, state.Day)
        };
        state.WarehouseItems.Add(placed);

        var name = data?.GetItem(itemId)?.Name ?? itemId;
        return new ActionResult(true, $"已将「{name}」放入仓库。");
    }

    public ItemPlacementLocation AddItemWithFallback(
        GameState state,
        GameDataRepository? data,
        string itemId,
        bool allowPendingOverflow = true)
    {
        if (string.IsNullOrWhiteSpace(itemId))
        {
            return ItemPlacementLocation.None;
        }

        // Non-sellable keepsake/memorial items ALWAYS go straight into the separate memorial vault
        // without occupying any warehouse cells or the counter slot.
        if (IsMemorialStorageItem(data, itemId))
        {
            AddMemorial(state, itemId);
            return ItemPlacementLocation.MemorialVault;
        }

        if (TryAddItemToWarehouse(state, data, itemId, out _).Success)
        {
            return ItemPlacementLocation.Warehouse;
        }

        if (state.CounterItem is null)
        {
            var (w, h) = GetItemFootprint(data, itemId);
            state.CounterItem = new CounterItem
            {
                InstanceId = NextInstanceId(state),
                ItemId = itemId,
                Width = w,
                Height = h,
                AcquiredDay = Math.Max(1, state.Day)
            };
            return ItemPlacementLocation.Counter;
        }

        if (allowPendingOverflow)
        {
            state.PendingDeliveryItemIds.Add(itemId);
            return ItemPlacementLocation.PendingDelivery;
        }

        return ItemPlacementLocation.None;
    }

    public List<WarehouseItem> DrainPendingDeliveries(GameState state, GameDataRepository? data)
    {
        var materialized = new List<WarehouseItem>();
        if (state.PendingDeliveryItemIds.Count == 0)
        {
            return materialized;
        }

        var remaining = new List<string>();
        var remainingOrdinals = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var itemId in state.PendingDeliveryItemIds)
        {
            int liveOrdinal = remainingOrdinals.GetValueOrDefault(itemId);
            if (IsMemorialStorageItem(data, itemId))
            {
                AddMemorial(state, itemId);
                RemoveAndShiftPendingPlacement(state.StoragePlacements, itemId, liveOrdinal);
                continue;
            }

            if (TryAddItemToWarehouse(state, data, itemId, out var placed).Success && placed is not null)
            {
                materialized.Add(placed);
                if (state.StoragePlacements is not null)
                {
                    string pendingKey = $"pending:{itemId}#{liveOrdinal}";
                    if (state.StoragePlacements.TryGetValue(pendingKey, out var savedPlacement) &&
                        savedPlacement is not null)
                    {
                        state.StoragePlacements[placed.InstanceId] = savedPlacement.Copy();
                    }
                    RemoveAndShiftPendingPlacement(state.StoragePlacements, itemId, liveOrdinal);
                }
            }
            else
            {
                remaining.Add(itemId);
                remainingOrdinals[itemId] = liveOrdinal + 1;
            }
        }

        state.PendingDeliveryItemIds = remaining;
        return materialized;
    }

    public ActionResult MoveWarehouseItem(GameState state, string instanceId, int targetX, int targetY)
    {
        var item = GetWarehouseItem(state, instanceId);
        if (item is null)
        {
            return new ActionResult(false, "未找到该仓库物品。", ActionErrorCode.ItemNotFound);
        }

        if (!IsInBounds(state, targetX, targetY, item.Width, item.Height))
        {
            return new ActionResult(false, "超出仓库范围。", ActionErrorCode.OutOfBounds);
        }

        if (!CanPlaceInWarehouse(state, item.Width, item.Height, targetX, targetY, ignoreInstanceId: item.InstanceId))
        {
            return new ActionResult(false, "该位置已被占用。", ActionErrorCode.CellOccupied);
        }

        item.X = targetX;
        item.Y = targetY;
        return new ActionResult(true, "已调整仓库摆放。");
    }

    public ActionResult MoveWarehouseToCounter(GameState state, string instanceId, GameDataRepository? data = null)
    {
        if (state.CounterItem is not null)
        {
            return new ActionResult(false, "柜台已有物品。", ActionErrorCode.CounterOccupied);
        }

        var item = GetWarehouseItem(state, instanceId);
        if (item is null)
        {
            return new ActionResult(false, "未找到该仓库物品。", ActionErrorCode.ItemNotFound);
        }

        if (IsMemorialStorageItem(data, item.ItemId))
        {
            return new ActionResult(false, "留念物不能摆上柜台。", ActionErrorCode.ItemNotTradable);
        }

        state.WarehouseItems.Remove(item);
        state.CounterItem = new CounterItem
        {
            InstanceId = item.InstanceId,
            ItemId = item.ItemId,
            Width = item.Width,
            Height = item.Height,
            AcquiredDay = item.AcquiredDay,
            AcquiredFromCommission = item.AcquiredFromCommission,
            AcquiredFromOrdinaryPurchase = item.AcquiredFromOrdinaryPurchase
        };
        return new ActionResult(true, "已将物品放到柜台。");
    }

    public ActionResult SwapWarehouseAndCounter(GameState state, string instanceId, GameDataRepository? data = null)
    {
        var source = GetWarehouseItem(state, instanceId);
        if (source is null)
        {
            return new ActionResult(false, "未找到该仓库物品。", ActionErrorCode.ItemNotFound);
        }

        if (IsMemorialStorageItem(data, source.ItemId))
        {
            return new ActionResult(false, "留念物不能摆上柜台。", ActionErrorCode.ItemNotTradable);
        }

        if (state.CounterItem is null)
        {
            return MoveWarehouseToCounter(state, instanceId, data);
        }

        var counter = state.CounterItem;
        if (IsMemorialStorageItem(data, counter.ItemId))
        {
            return new ActionResult(false, "留念物不能放入仓库。", ActionErrorCode.ItemNotTradable);
        }

        int destX;
        int destY;

        if (CanPlaceInWarehouse(state, counter.Width, counter.Height, source.X, source.Y, ignoreInstanceId: source.InstanceId))
        {
            destX = source.X;
            destY = source.Y;
        }
        else if (!TryFindFreeSlot(state, counter.Width, counter.Height, out destX, out destY, ignoreInstanceId: source.InstanceId))
        {
            return new ActionResult(false, "仓库空间不足。", ActionErrorCode.WarehouseFull);
        }

        state.WarehouseItems.Remove(source);
        state.WarehouseItems.Add(new WarehouseItem
        {
            InstanceId = counter.InstanceId,
            ItemId = counter.ItemId,
            X = destX,
            Y = destY,
            Width = counter.Width,
            Height = counter.Height,
            AcquiredDay = counter.AcquiredDay,
            AcquiredFromCommission = counter.AcquiredFromCommission,
            AcquiredFromOrdinaryPurchase = counter.AcquiredFromOrdinaryPurchase
        });
        state.CounterItem = new CounterItem
        {
            InstanceId = source.InstanceId,
            ItemId = source.ItemId,
            Width = source.Width,
            Height = source.Height,
            AcquiredDay = source.AcquiredDay,
            AcquiredFromCommission = source.AcquiredFromCommission,
            AcquiredFromOrdinaryPurchase = source.AcquiredFromOrdinaryPurchase
        };
        return new ActionResult(true, "已互换柜台与仓库物品。");
    }

    public ActionResult MoveCounterToWarehouse(
        GameState state,
        int targetX,
        int targetY,
        GameDataRepository? data = null)
    {
        var counter = state.CounterItem;
        if (counter is null)
        {
            return new ActionResult(false, "柜台为空。", ActionErrorCode.CounterEmpty);
        }

        if (IsMemorialStorageItem(data, counter.ItemId))
        {
            return new ActionResult(false, "留念物不能放入仓库。", ActionErrorCode.ItemNotTradable);
        }

        if (!IsInBounds(state, targetX, targetY, counter.Width, counter.Height))
        {
            return new ActionResult(false, "超出仓库范围。", ActionErrorCode.OutOfBounds);
        }

        if (!CanPlaceInWarehouse(state, counter.Width, counter.Height, targetX, targetY))
        {
            return new ActionResult(false, "该位置已被占用。", ActionErrorCode.CellOccupied);
        }

        state.CounterItem = null;
        state.WarehouseItems.Add(new WarehouseItem
        {
            InstanceId = counter.InstanceId,
            ItemId = counter.ItemId,
            X = targetX,
            Y = targetY,
            Width = counter.Width,
            Height = counter.Height,
            AcquiredDay = counter.AcquiredDay,
            AcquiredFromCommission = counter.AcquiredFromCommission,
            AcquiredFromOrdinaryPurchase = counter.AcquiredFromOrdinaryPurchase
        });
        return new ActionResult(true, "已将柜台物品收入仓库。");
    }

    public ActionResult TryStoreCounterItemInWarehouse(GameState state, GameDataRepository? data = null)
    {
        var counter = state.CounterItem;
        if (counter is null)
        {
            return new ActionResult(false, "柜台为空。", ActionErrorCode.CounterEmpty);
        }

        if (IsMemorialStorageItem(data, counter.ItemId))
        {
            return new ActionResult(false, "留念物不能放入仓库。", ActionErrorCode.ItemNotTradable);
        }

        if (!TryFindFreeSlotAllowRotate(state, counter.Width, counter.Height, out int x, out int y, out int placedW, out int placedH))
        {
            return new ActionResult(false, "仓库已满。", ActionErrorCode.WarehouseFull);
        }

        if (placedW == counter.Width && placedH == counter.Height)
        {
            return MoveCounterToWarehouse(state, x, y, data);
        }

        state.CounterItem = null;
        state.WarehouseItems.Add(new WarehouseItem
        {
            InstanceId = counter.InstanceId,
            ItemId = counter.ItemId,
            X = x,
            Y = y,
            Width = placedW,
            Height = placedH,
            AcquiredDay = counter.AcquiredDay,
            AcquiredFromCommission = counter.AcquiredFromCommission,
            AcquiredFromOrdinaryPurchase = counter.AcquiredFromOrdinaryPurchase
        });
        return new ActionResult(true, "已将柜台物品收入仓库。");
    }

    public ActionResult DiscardWarehouseItem(GameState state, string instanceId)
    {
        var item = GetWarehouseItem(state, instanceId);
        if (item is null)
        {
            return new ActionResult(false, "未找到该仓库物品。", ActionErrorCode.ItemNotFound);
        }

        state.WarehouseItems.Remove(item);
        return new ActionResult(true, "已销毁物品。");
    }

    public ActionResult DiscardCounterItem(GameState state)
    {
        if (state.CounterItem is null)
        {
            return new ActionResult(false, "柜台为空。", ActionErrorCode.CounterEmpty);
        }

        state.CounterItem = null;
        return new ActionResult(true, "已销毁柜台物品。");
    }

    public List<string> GetCounterItemIds(GameState state, GameDataRepository? data = null)
    {
        var result = new List<string>();
        var placements = state.StoragePlacements;

        bool IsPlacedOnCounter(string? key) =>
            placements is not null &&
            !string.IsNullOrWhiteSpace(key) &&
            placements.TryGetValue(key, out var place) &&
            place is not null &&
            string.Equals(place.Area, "counter", StringComparison.Ordinal);

        foreach (var w in state.WarehouseItems)
        {
            if (w is null || string.IsNullOrWhiteSpace(w.ItemId))
            {
                continue;
            }
            if (IsPlacedOnCounter(w.InstanceId))
            {
                result.Add(w.ItemId);
            }
        }

        if (state.CounterItem is { } counter &&
            !string.IsNullOrWhiteSpace(counter.ItemId))
        {
            bool hasPlacement = placements is not null &&
                                !string.IsNullOrWhiteSpace(counter.InstanceId) &&
                                placements.TryGetValue(counter.InstanceId, out var counterPlace) &&
                                counterPlace is not null;
            if (!hasPlacement || IsPlacedOnCounter(counter.InstanceId))
            {
                result.Add(counter.ItemId);
            }
        }

        if (placements is not null && state.PendingDeliveryItemIds.Count > 0)
        {
            var ordinals = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var pendingId in state.PendingDeliveryItemIds)
            {
                if (string.IsNullOrWhiteSpace(pendingId)) continue;
                int ordinal = ordinals.GetValueOrDefault(pendingId);
                ordinals[pendingId] = ordinal + 1;
                if (IsPlacedOnCounter($"pending:{pendingId}#{ordinal}"))
                {
                    result.Add(pendingId);
                }
            }
        }

        if (placements is not null && state.MemorialItems.Count > 0)
        {
            foreach (var memorial in state.MemorialItems)
            {
                if (memorial is null || string.IsNullOrWhiteSpace(memorial.ItemId)) continue;
                if (IsPlacedOnCounter("memorial:" + memorial.ItemId))
                {
                    result.Add(memorial.ItemId);
                }
            }
        }

        return result;
    }

    public List<string> RemoveAllCounterItems(GameState state, GameDataRepository? data = null)
    {
        var removed = new List<string>();
        var placements = state.StoragePlacements;

        bool IsPlacedOnCounter(string? key) =>
            placements is not null &&
            !string.IsNullOrWhiteSpace(key) &&
            placements.TryGetValue(key, out var place) &&
            place is not null &&
            string.Equals(place.Area, "counter", StringComparison.Ordinal);

        var warehouseIndices = new List<int>();
        for (int i = 0; i < state.WarehouseItems.Count; i++)
        {
            var w = state.WarehouseItems[i];
            if (w is null || string.IsNullOrWhiteSpace(w.ItemId))
            {
                continue;
            }
            if (IsPlacedOnCounter(w.InstanceId))
            {
                removed.Add(w.ItemId);
                warehouseIndices.Add(i);
            }
        }
        for (int i = warehouseIndices.Count - 1; i >= 0; i--)
        {
            var w = state.WarehouseItems[warehouseIndices[i]];
            placements?.Remove(w.InstanceId);
            state.WarehouseItems.RemoveAt(warehouseIndices[i]);
        }

        if (state.CounterItem is { } counter &&
            !string.IsNullOrWhiteSpace(counter.ItemId))
        {
            bool hasPlacement = placements is not null &&
                                !string.IsNullOrWhiteSpace(counter.InstanceId) &&
                                placements.TryGetValue(counter.InstanceId, out var counterPlace) &&
                                counterPlace is not null;
            if (!hasPlacement || IsPlacedOnCounter(counter.InstanceId))
            {
                removed.Add(counter.ItemId);
                if (!string.IsNullOrWhiteSpace(counter.InstanceId))
                {
                    placements?.Remove(counter.InstanceId);
                }
                state.CounterItem = null;
            }
        }

        if (placements is not null && state.PendingDeliveryItemIds.Count > 0)
        {
            var pendingMatches = new List<(int ListIndex, string ItemId, int Ordinal)>();
            var ordinals = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < state.PendingDeliveryItemIds.Count; i++)
            {
                var pendingId = state.PendingDeliveryItemIds[i];
                if (string.IsNullOrWhiteSpace(pendingId)) continue;
                int ordinal = ordinals.GetValueOrDefault(pendingId);
                ordinals[pendingId] = ordinal + 1;
                if (IsPlacedOnCounter($"pending:{pendingId}#{ordinal}"))
                {
                    removed.Add(pendingId);
                    pendingMatches.Add((i, pendingId, ordinal));
                }
            }

            for (int i = pendingMatches.Count - 1; i >= 0; i--)
            {
                var (listIdx, itemId, ordinal) = pendingMatches[i];
                state.PendingDeliveryItemIds.RemoveAt(listIdx);
                RemoveAndShiftPendingPlacement(placements, itemId, ordinal);
            }
        }

        if (placements is not null && state.MemorialItems.Count > 0)
        {
            var memorialIndices = new List<int>();
            var stolenMemorialKeys = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < state.MemorialItems.Count; i++)
            {
                var memorial = state.MemorialItems[i];
                if (memorial is null || string.IsNullOrWhiteSpace(memorial.ItemId)) continue;
                string memKey = "memorial:" + memorial.ItemId;
                if (IsPlacedOnCounter(memKey))
                {
                    removed.Add(memorial.ItemId);
                    memorialIndices.Add(i);
                    stolenMemorialKeys.Add(memKey);
                }
            }

            for (int i = memorialIndices.Count - 1; i >= 0; i--)
            {
                state.MemorialItems.RemoveAt(memorialIndices[i]);
            }
            foreach (var key in stolenMemorialKeys)
            {
                placements.Remove(key);
            }
        }

        return removed;
    }

    public ActionResult DiscardPendingDeliveryItem(
        GameState state,
        string itemId,
        int? pendingOrdinal = null)
    {
        if (string.IsNullOrWhiteSpace(itemId))
        {
            return new ActionResult(false, "物品编号为空。", ActionErrorCode.UnknownItem);
        }

        int listIdx = -1;
        int removedOrdinal = -1;
        int ordinal = 0;
        for (int i = 0; i < state.PendingDeliveryItemIds.Count; i++)
        {
            if (!string.Equals(state.PendingDeliveryItemIds[i], itemId, StringComparison.Ordinal))
            {
                continue;
            }

            if (pendingOrdinal.HasValue)
            {
                if (ordinal == pendingOrdinal.Value)
                {
                    listIdx = i;
                    removedOrdinal = ordinal;
                    break;
                }
            }
            else
            {
                listIdx = i;
                removedOrdinal = ordinal;
            }

            ordinal++;
        }

        if (listIdx < 0)
        {
            return new ActionResult(false, "未找到该待整理物品。", ActionErrorCode.ItemNotFound);
        }

        state.PendingDeliveryItemIds.RemoveAt(listIdx);
        RemoveAndShiftPendingPlacement(state.StoragePlacements, itemId, removedOrdinal);
        return new ActionResult(true, "已销毁待整理物品。");
    }

    internal static void RemoveAndShiftPendingPlacement(
        Dictionary<string, StoragePlacement>? placements,
        string itemId,
        int removedOrdinal)
    {
        if (placements is null || string.IsNullOrWhiteSpace(itemId) || removedOrdinal < 0)
        {
            return;
        }

        string prefix = $"pending:{itemId}#";
        placements.Remove($"{prefix}{removedOrdinal}");

        var toShift = new List<(int Ordinal, string Key, StoragePlacement Value)>();
        foreach (var (key, value) in placements)
        {
            if (key.StartsWith(prefix, StringComparison.Ordinal) &&
                int.TryParse(key.AsSpan(prefix.Length), out int idx) &&
                idx > removedOrdinal)
            {
                toShift.Add((idx, key, value));
            }
        }

        foreach (var (_, oldKey, _) in toShift)
        {
            placements.Remove(oldKey);
        }

        foreach (var (idx, _, value) in toShift.OrderBy(x => x.Ordinal))
        {
            placements[$"{prefix}{idx - 1}"] = value;
        }
    }

    public bool RemoveItem(GameState state, string itemId, int quantity = 1)
    {
        if (quantity <= 0) return true;
        if (GetItemCount(state, itemId, includeCounter: true, includePending: true, includeMemorials: true) < quantity)
        {
            return false;
        }

        int remaining = quantity;
        var placements = state.StoragePlacements;

        bool IsPlacedOnCounter(string key) =>
            placements is not null &&
            !string.IsNullOrWhiteSpace(key) &&
            placements.TryGetValue(key, out var place) &&
            place is not null &&
            string.Equals(place.Area, "counter", StringComparison.Ordinal);

        // 1. Prefer consuming items physically placed on the counter so cabinet stock keeps its layout.
        for (int i = state.WarehouseItems.Count - 1; i >= 0 && remaining > 0; i--)
        {
            var w = state.WarehouseItems[i];
            if (string.Equals(w.ItemId, itemId, StringComparison.Ordinal) && IsPlacedOnCounter(w.InstanceId))
            {
                placements?.Remove(w.InstanceId);
                state.WarehouseItems.RemoveAt(i);
                remaining--;
            }
        }

        if (remaining > 0 && placements is not null && state.PendingDeliveryItemIds.Count > 0)
        {
            var pendingCounterIndices = new List<(int ListIndex, int Ordinal)>();
            int ordinal = 0;
            for (int i = 0; i < state.PendingDeliveryItemIds.Count; i++)
            {
                if (!string.Equals(state.PendingDeliveryItemIds[i], itemId, StringComparison.Ordinal))
                {
                    continue;
                }

                string key = $"pending:{itemId}#{ordinal}";
                if (IsPlacedOnCounter(key))
                {
                    pendingCounterIndices.Add((i, ordinal));
                }
                ordinal++;
            }

            for (int i = pendingCounterIndices.Count - 1; i >= 0 && remaining > 0; i--)
            {
                var (listIdx, pendOrd) = pendingCounterIndices[i];
                state.PendingDeliveryItemIds.RemoveAt(listIdx);
                RemoveAndShiftPendingPlacement(placements, itemId, pendOrd);
                remaining--;
            }
        }

        // 2. Consume from warehouse first, then counter, then pending overflow, then memorial vault.
        for (int i = state.WarehouseItems.Count - 1; i >= 0 && remaining > 0; i--)
        {
            if (string.Equals(state.WarehouseItems[i].ItemId, itemId, StringComparison.Ordinal))
            {
                placements?.Remove(state.WarehouseItems[i].InstanceId);
                state.WarehouseItems.RemoveAt(i);
                remaining--;
            }
        }

        if (remaining > 0 &&
            state.CounterItem is not null &&
            string.Equals(state.CounterItem.ItemId, itemId, StringComparison.Ordinal))
        {
            placements?.Remove(state.CounterItem.InstanceId);
            state.CounterItem = null;
            remaining--;
        }

        for (int i = state.PendingDeliveryItemIds.Count - 1; i >= 0 && remaining > 0; i--)
        {
            if (string.Equals(state.PendingDeliveryItemIds[i], itemId, StringComparison.Ordinal))
            {
                int ordinalBeforeRemove = 0;
                for (int j = 0; j < i; j++)
                {
                    if (string.Equals(state.PendingDeliveryItemIds[j], itemId, StringComparison.Ordinal))
                    {
                        ordinalBeforeRemove++;
                    }
                }
                state.PendingDeliveryItemIds.RemoveAt(i);
                RemoveAndShiftPendingPlacement(placements, itemId, ordinalBeforeRemove);
                remaining--;
            }
        }

        for (int i = state.MemorialItems.Count - 1; i >= 0 && remaining > 0; i--)
        {
            if (string.Equals(state.MemorialItems[i].ItemId, itemId, StringComparison.Ordinal))
            {
                state.MemorialItems.RemoveAt(i);
                remaining--;
            }
        }

        return remaining == 0;
    }

    public MemorialItem AddMemorial(GameState state, string itemId, bool allowDuplicate = false)
    {
        if (!allowDuplicate)
        {
            var existing = state.MemorialItems.FirstOrDefault(
                m => string.Equals(m.ItemId, itemId, StringComparison.Ordinal));
            if (existing is not null)
            {
                return existing;
            }
        }

        var added = new MemorialItem
        {
            InstanceId = NextInstanceId(state),
            ItemId = itemId,
            AcquiredDay = Math.Max(1, state.Day)
        };
        state.MemorialItems.Add(added);
        return added;
    }

    public IReadOnlyList<MemorialItem> GetMemorialEntries(GameState state) => state.MemorialItems;

    public List<ItemDef> GetMemorialItems(GameState state, GameDataRepository data)
    {
        var list = new List<ItemDef>();
        foreach (var entry in state.MemorialItems)
        {
            var def = data.GetItem(entry.ItemId);
            if (def is not null)
            {
                list.Add(def);
            }
        }
        return list;
    }

    public bool HasMemorial(GameState state, string itemId) =>
        !string.IsNullOrWhiteSpace(itemId) &&
        state.MemorialItems.Any(m => string.Equals(m.ItemId, itemId, StringComparison.Ordinal));

    public int GetMemorialCount(GameState state, string? itemId = null)
    {
        if (string.IsNullOrWhiteSpace(itemId))
        {
            return state.MemorialItems.Count;
        }
        return state.MemorialItems.Count(m => string.Equals(m.ItemId, itemId, StringComparison.Ordinal));
    }

    public List<ItemDef> GetAllSellableStock(GameState state, GameDataRepository data)
    {
        var list = new List<ItemDef>();
        var counts = GetStockCountsByItemId(state, includeCounter: true, includePending: false);
        foreach (var (itemId, qty) in counts.OrderBy(kv => kv.Key, StringComparer.Ordinal))
        {
            if (qty <= 0) continue;
            var def = data.GetItem(itemId);
            if (def is not null && !IsMemorialStorageItem(def) && def.SellPrice > 0)
            {
                list.Add(def);
            }
        }
        return list;
    }

    public int GetTotalSellableUnitCount(GameState state, GameDataRepository data)
    {
        var total = 0;
        var counts = GetStockCountsByItemId(state, includeCounter: true, includePending: true);
        foreach (var (itemId, qty) in counts)
        {
            if (qty <= 0) continue;
            var def = data.GetItem(itemId);
            if (def is not null && !IsMemorialStorageItem(def) && def.SellPrice > 0)
            {
                total += qty;
            }
        }
        return total;
    }

    public int GetInventorySellValue(GameState state, GameDataRepository data)
    {
        var total = 0;
        var counts = GetStockCountsByItemId(state, includeCounter: true, includePending: true);
        foreach (var (itemId, qty) in counts)
        {
            if (qty <= 0) continue;
            var def = data.GetItem(itemId);
            if (def is not null && !IsMemorialStorageItem(def) && def.SellPrice > 0)
            {
                total += def.SellPrice * qty;
            }
        }
        return total;
    }

    public ActionResult BuyFromCustomer(GameState state, GameDataRepository data, string itemId)
    {
        var item = data.GetItem(itemId);
        if (item is null)
        {
            return new ActionResult(false, $"未知物品：{itemId}", ActionErrorCode.UnknownItem);
        }
        if (IsMemorialStorageItem(item) || item.BuyPrice <= 0)
        {
            return new ActionResult(false, $"「{item.Name}」不能收购。", ActionErrorCode.ItemNotTradable);
        }
        if (state.CounterItem is not null)
        {
            return new ActionResult(false, "柜台已有物品。", ActionErrorCode.CounterOccupied);
        }
        if (state.Cash < item.BuyPrice)
        {
            return new ActionResult(false, $"现金不足，收购「{item.Name}」需要 ¥{item.BuyPrice}。", ActionErrorCode.InsufficientCash);
        }

        var (w, h) = GetItemFootprint(data, item.Id);
        state.Cash -= item.BuyPrice;
        state.CounterItem = new CounterItem
        {
            InstanceId = NextInstanceId(state),
            ItemId = item.Id,
            Width = w,
            Height = h,
            AcquiredDay = Math.Max(1, state.Day),
            AcquiredFromOrdinaryPurchase = true,
            AcquiredFromCommission = false
        };
        state.TodayLedger.PurchaseExpense += item.BuyPrice;
        state.TodayLedger.TradesCompleted++;
        return new ActionResult(true, $"以 ¥{item.BuyPrice} 收购了「{item.Name}」。");
    }

    public ActionResult SellCounterItem(
        GameState state,
        GameDataRepository data,
        string? expectedItemId = null)
    {
        var counter = state.CounterItem;
        if (counter is null)
        {
            return new ActionResult(false, "柜台为空。", ActionErrorCode.CounterEmpty);
        }

        var item = data.GetItem(counter.ItemId);
        if (item is null)
        {
            return new ActionResult(false, $"未知物品：{counter.ItemId}", ActionErrorCode.UnknownItem);
        }
        if (IsMemorialStorageItem(item))
        {
            return new ActionResult(false, $"「{item.Name}」是留念物，不能出售。", ActionErrorCode.ItemNotTradable);
        }

        if (!string.IsNullOrWhiteSpace(expectedItemId) &&
            !string.Equals(item.Id, expectedItemId, StringComparison.Ordinal))
        {
            return new ActionResult(false, "物品不符。", ActionErrorCode.CounterItemMismatch);
        }

        state.CounterItem = null;
        state.Cash += item.SellPrice;
        state.TodayLedger.SalesIncome += item.SellPrice;
        state.TodayLedger.TradesCompleted++;
        return new ActionResult(true, $"以 ¥{item.SellPrice} 售出了「{item.Name}」。");
    }

    public void AdjustCash(GameState state, int delta)
    {
        state.Cash += delta;
        state.TodayLedger.OtherDelta += delta;
    }

    public void RecordStorySale(GameState state, int income)
    {
        state.Cash += income;
        state.TodayLedger.SalesIncome += income;
        state.TodayLedger.TradesCompleted++;
    }

    public void RecordStoryPurchase(GameState state, int cost)
    {
        state.Cash -= cost;
        state.TodayLedger.PurchaseExpense += cost;
        state.TodayLedger.TradesCompleted++;
    }

    public bool ApplyClosingSettlement(GameState state, GameDataRepository data)
    {
        var utility = data.Config.DailyUtilityCost;
        state.Cash -= utility;
        state.TodayLedger.UtilityCost = utility;
        state.TodayLedger.EndingCash = state.Cash;
        state.LedgerHistory.Add(state.TodayLedger);
        return state.Cash < data.Config.BankruptcyThreshold;
    }

    internal static bool RectanglesOverlap(
        int ax, int ay, int aw, int ah,
        int bx, int by, int bw, int bh)
    {
        return ax < bx + bw &&
               ax + aw > bx &&
               ay < by + bh &&
               ay + ah > by;
    }
}
