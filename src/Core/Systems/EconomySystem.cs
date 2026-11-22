using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;

namespace Shopkeeper.Core.Systems;

public readonly record struct ActionResult(bool Success, string Message);

public sealed class EconomySystem
{
    public int GetItemCount(GameState state, string itemId) =>
        state.Inventory.TryGetValue(itemId, out var qty) ? qty : 0;

    public void AddItem(GameState state, string itemId, int quantity = 1)
    {
        if (quantity <= 0) return;
        state.Inventory[itemId] = GetItemCount(state, itemId) + quantity;
    }

    public bool RemoveItem(GameState state, string itemId, int quantity = 1)
    {
        if (quantity <= 0) return true;
        var current = GetItemCount(state, itemId);
        if (current < quantity) return false;
        var remaining = current - quantity;
        if (remaining == 0)
        {
            state.Inventory.Remove(itemId);
        }
        else
        {
            state.Inventory[itemId] = remaining;
        }
        return true;
    }

    public void AddMemorial(GameState state, string itemId)
    {
        if (!state.MemorialIds.Contains(itemId))
        {
            state.MemorialIds.Add(itemId);
        }
    }

    public List<ItemDef> GetSellableItemsInCategory(GameState state, GameDataRepository data, ItemCategory category)
    {
        var list = new List<ItemDef>();
        foreach (var (itemId, qty) in state.Inventory)
        {
            if (qty <= 0) continue;
            var def = data.GetItem(itemId);
            if (def is not null && !def.IsMemorial && def.Category == category)
            {
                list.Add(def);
            }
        }
        return list;
    }

    public List<ItemDef> GetAllSellableStock(GameState state, GameDataRepository data)
    {
        var list = new List<ItemDef>();
        foreach (var (itemId, qty) in state.Inventory)
        {
            if (qty <= 0) continue;
            var def = data.GetItem(itemId);
            if (def is not null && !def.IsMemorial && def.SellPrice > 0)
            {
                list.Add(def);
            }
        }
        return list;
    }

    public int GetTotalSellableUnitCount(GameState state, GameDataRepository data)
    {
        var total = 0;
        foreach (var (itemId, qty) in state.Inventory)
        {
            if (qty <= 0) continue;
            var def = data.GetItem(itemId);
            if (def is not null && !def.IsMemorial && def.SellPrice > 0)
            {
                total += qty;
            }
        }
        return total;
    }

    public int GetInventorySellValue(GameState state, GameDataRepository data)
    {
        var total = 0;
        foreach (var (itemId, qty) in state.Inventory)
        {
            if (qty <= 0) continue;
            var def = data.GetItem(itemId);
            if (def is not null && !def.IsMemorial && def.SellPrice > 0)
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
            return new ActionResult(false, $"未知物品：{itemId}");
        }
        if (item.IsMemorial || item.BuyPrice <= 0)
        {
            return new ActionResult(false, $"「{item.Name}」不可通过常规渠道收购。");
        }
        if (state.Cash < item.BuyPrice)
        {
            return new ActionResult(false, $"现金不足，收购「{item.Name}」需要 ¥{item.BuyPrice}。");
        }

        state.Cash -= item.BuyPrice;
        AddItem(state, item.Id, 1);
        state.TodayLedger.PurchaseExpense += item.BuyPrice;
        state.TodayLedger.TradesCompleted++;
        return new ActionResult(true, $"以 ¥{item.BuyPrice} 收购了「{item.Name}」。");
    }

    public ActionResult SellToCustomer(GameState state, GameDataRepository data, string itemId)
    {
        var item = data.GetItem(itemId);
        if (item is null)
        {
            return new ActionResult(false, $"未知物品：{itemId}");
        }
        if (item.IsMemorial)
        {
            return new ActionResult(false, $"「{item.Name}」是街坊留念物品，不能出售。");
        }
        if (!RemoveItem(state, item.Id, 1))
        {
            return new ActionResult(false, $"库存中没有「{item.Name}」。");
        }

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
}
