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
            return new ActionResult(false, $"「{memName}」为不可出售留念品，应存放在独立留念库。", ActionErrorCode.ItemNotTradable);
        }

        var (w, h) = GetItemFootprint(data, itemId);
        int tx;
        int ty;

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
        else if (!TryFindFreeSlot(state, w, h, out tx, out ty))
        {
            return new ActionResult(false, "仓库已满。", ActionErrorCode.WarehouseFull);
        }

        placed = new WarehouseItem
        {
            InstanceId = NextInstanceId(state),
            ItemId = itemId,
            X = tx,
            Y = ty,
            Width = w,
            Height = h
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
                Height = h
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
        foreach (var itemId in state.PendingDeliveryItemIds)
        {
            if (IsMemorialStorageItem(data, itemId))
            {
                AddMemorial(state, itemId);
                continue;
            }

            if (TryAddItemToWarehouse(state, data, itemId, out var placed).Success && placed is not null)
            {
                materialized.Add(placed);
            }
            else
            {
                remaining.Add(itemId);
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
            return new ActionResult(false, "不可出售留念品不能摆上柜台。", ActionErrorCode.ItemNotTradable);
        }

        state.WarehouseItems.Remove(item);
        state.CounterItem = new CounterItem
        {
            InstanceId = item.InstanceId,
            ItemId = item.ItemId,
            Width = item.Width,
            Height = item.Height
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
            return new ActionResult(false, "不可出售留念品不能摆上柜台。", ActionErrorCode.ItemNotTradable);
        }

        if (state.CounterItem is null)
        {
            return MoveWarehouseToCounter(state, instanceId, data);
        }

        var counter = state.CounterItem;
        if (IsMemorialStorageItem(data, counter.ItemId))
        {
            return new ActionResult(false, "不可出售留念品不能放入仓库。", ActionErrorCode.ItemNotTradable);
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
            Height = counter.Height
        });
        state.CounterItem = new CounterItem
        {
            InstanceId = source.InstanceId,
            ItemId = source.ItemId,
            Width = source.Width,
            Height = source.Height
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
            return new ActionResult(false, "不可出售留念品不能放入仓库。", ActionErrorCode.ItemNotTradable);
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
            Height = counter.Height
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
            return new ActionResult(false, "不可出售留念品不能放入仓库。", ActionErrorCode.ItemNotTradable);
        }

        if (!TryFindFreeSlot(state, counter.Width, counter.Height, out int x, out int y))
        {
            return new ActionResult(false, "仓库已满。", ActionErrorCode.WarehouseFull);
        }

        return MoveCounterToWarehouse(state, x, y, data);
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

    public bool RemoveItem(GameState state, string itemId, int quantity = 1)
    {
        if (quantity <= 0) return true;
        if (GetItemCount(state, itemId, includeCounter: true, includePending: true, includeMemorials: true) < quantity)
        {
            return false;
        }

        int remaining = quantity;

        // Consume from warehouse first, then counter, then pending overflow, then memorial vault.
        for (int i = state.WarehouseItems.Count - 1; i >= 0 && remaining > 0; i--)
        {
            if (string.Equals(state.WarehouseItems[i].ItemId, itemId, StringComparison.Ordinal))
            {
                state.WarehouseItems.RemoveAt(i);
                remaining--;
            }
        }

        if (remaining > 0 &&
            state.CounterItem is not null &&
            string.Equals(state.CounterItem.ItemId, itemId, StringComparison.Ordinal))
        {
            state.CounterItem = null;
            remaining--;
        }

        for (int i = state.PendingDeliveryItemIds.Count - 1; i >= 0 && remaining > 0; i--)
        {
            if (string.Equals(state.PendingDeliveryItemIds[i], itemId, StringComparison.Ordinal))
            {
                state.PendingDeliveryItemIds.RemoveAt(i);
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

    public List<ItemDef> GetSellableItemsInCategory(GameState state, GameDataRepository data, ItemCategory category)
    {
        var list = new List<ItemDef>();
        var counts = GetStockCountsByItemId(state, includeCounter: true, includePending: false);
        foreach (var (itemId, qty) in counts.OrderBy(kv => kv.Key, StringComparer.Ordinal))
        {
            if (qty <= 0) continue;
            var def = data.GetItem(itemId);
            if (def is not null && !IsMemorialStorageItem(def) && def.Category == category)
            {
                list.Add(def);
            }
        }
        return list;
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
            return new ActionResult(false, $"「{item.Name}」不可通过常规渠道收购。", ActionErrorCode.ItemNotTradable);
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
            Height = h
        };
        state.TodayLedger.PurchaseExpense += item.BuyPrice;
        state.TodayLedger.TradesCompleted++;
        return new ActionResult(true, $"以 ¥{item.BuyPrice} 收购了「{item.Name}」，已放上柜台。");
    }

    public ActionResult SellCounterItem(
        GameState state,
        GameDataRepository data,
        string? expectedItemId = null,
        ItemCategory? expectedCategory = null)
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
            return new ActionResult(false, $"「{item.Name}」是街坊留念物品，不能出售。", ActionErrorCode.ItemNotTradable);
        }

        if (!string.IsNullOrWhiteSpace(expectedItemId) &&
            !string.Equals(item.Id, expectedItemId, StringComparison.Ordinal))
        {
            return new ActionResult(false, "物品不符。", ActionErrorCode.CounterItemMismatch);
        }

        if (expectedCategory.HasValue && item.Category != expectedCategory.Value)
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

    public bool ApplyClosingSettlement(GameState state, GameDataRepository data)
    {
        var utility = data.Config.DailyUtilityCost;
        state.Cash -= utility;
        state.TodayLedger.UtilityCost = utility;
        state.TodayLedger.EndingCash = state.Cash;
        state.LedgerHistory.Add(state.TodayLedger);
        return state.Cash < data.Config.BankruptcyThreshold;
    }

    public void NormalizeLoadedState(GameState state, GameDataRepository data)
    {
        if (state.WarehouseWidth < 2)
        {
            state.WarehouseWidth = Math.Max(2, data.Config.WarehouseWidth);
        }
        if (state.WarehouseHeight < 2)
        {
            state.WarehouseHeight = Math.Max(2, data.Config.WarehouseHeight);
        }

        state.WarehouseItems ??= new List<WarehouseItem>();
        state.PendingDeliveryItemIds ??= new List<string>();
        state.MemorialItems ??= new List<MemorialItem>();

        int maxSerial = Math.Max(0, state.NextItemSerial - 1);
        void TrackSerial(string? id)
        {
            if (!string.IsNullOrEmpty(id) &&
                id.StartsWith("item_", StringComparison.Ordinal) &&
                int.TryParse(id.AsSpan(5), out int num) &&
                num > maxSerial)
            {
                maxSerial = num;
            }
        }

        if (state.CounterItem is not null)
        {
            TrackSerial(state.CounterItem.InstanceId);
        }
        foreach (var w in state.WarehouseItems)
        {
            TrackSerial(w.InstanceId);
        }
        foreach (var m in state.MemorialItems)
        {
            TrackSerial(m.InstanceId);
        }
        state.NextItemSerial = Math.Max(1, maxSerial + 1);

        var seenIds = new HashSet<string>(StringComparer.Ordinal);

        // 1. Normalize existing separate memorial vault entries (deduplicating by ItemId).
        var normalizedMemorials = new List<MemorialItem>();
        var seenMemorialItemIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var mem in state.MemorialItems)
        {
            if (string.IsNullOrWhiteSpace(mem.ItemId)) continue;
            if (!seenMemorialItemIds.Add(mem.ItemId)) continue;

            if (string.IsNullOrWhiteSpace(mem.InstanceId) || !seenIds.Add(mem.InstanceId))
            {
                mem.InstanceId = NextInstanceId(state);
                seenIds.Add(mem.InstanceId);
            }
            if (mem.AcquiredDay < 1)
            {
                mem.AcquiredDay = Math.Max(1, state.Day);
            }
            normalizedMemorials.Add(mem);
        }
        state.MemorialItems = normalizedMemorials;

        // 2. Migrate any non-sellable keepsake/memorial item off the counter into the separate memorial vault.
        if (state.CounterItem is not null)
        {
            if (IsMemorialStorageItem(data, state.CounterItem.ItemId))
            {
                AddMemorial(state, state.CounterItem.ItemId);
                state.CounterItem = null;
            }
            else
            {
                var (cw, ch) = GetItemFootprint(data, state.CounterItem.ItemId);
                state.CounterItem.Width = cw;
                state.CounterItem.Height = ch;
                if (string.IsNullOrWhiteSpace(state.CounterItem.InstanceId) || !seenIds.Add(state.CounterItem.InstanceId))
                {
                    state.CounterItem.InstanceId = NextInstanceId(state);
                    seenIds.Add(state.CounterItem.InstanceId);
                }
            }
        }

        // 3. Migrate any non-sellable keepsake/memorial items out of WarehouseItems & repack collisions.
        var existing = state.WarehouseItems;
        var valid = new List<WarehouseItem>();
        var needsRepack = new List<WarehouseItem>();

        foreach (var item in existing)
        {
            if (string.IsNullOrWhiteSpace(item.ItemId)) continue;

            if (IsMemorialStorageItem(data, item.ItemId))
            {
                AddMemorial(state, item.ItemId);
                continue;
            }

            var (w, h) = GetItemFootprint(data, item.ItemId);
            item.Width = w;
            item.Height = h;

            if (string.IsNullOrWhiteSpace(item.InstanceId) || !seenIds.Add(item.InstanceId))
            {
                item.InstanceId = NextInstanceId(state);
                seenIds.Add(item.InstanceId);
            }

            bool fits = IsInBounds(state, item.X, item.Y, item.Width, item.Height) &&
                        !valid.Any(v => RectanglesOverlap(item.X, item.Y, item.Width, item.Height, v.X, v.Y, v.Width, v.Height));
            if (fits)
            {
                valid.Add(item);
            }
            else
            {
                needsRepack.Add(item);
            }
        }

        state.WarehouseItems = valid;

        foreach (var item in needsRepack
                     .OrderByDescending(i => i.Width * i.Height)
                     .ThenBy(i => i.ItemId, StringComparer.Ordinal))
        {
            if (TryFindFreeSlot(state, item.Width, item.Height, out int fx, out int fy))
            {
                item.X = fx;
                item.Y = fy;
                state.WarehouseItems.Add(item);
            }
            else if (state.CounterItem is null)
            {
                state.CounterItem = new CounterItem
                {
                    InstanceId = item.InstanceId,
                    ItemId = item.ItemId,
                    Width = item.Width,
                    Height = item.Height
                };
            }
            else
            {
                state.PendingDeliveryItemIds.Add(item.ItemId);
            }
        }

        // 4. Migrate any memorial items out of PendingDeliveryItemIds & drain tradable pending deliveries into freed cells.
        DrainPendingDeliveries(state, data);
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
