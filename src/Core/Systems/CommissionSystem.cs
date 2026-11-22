using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;

namespace Shopkeeper.Core.Systems;

public sealed class CommissionSystem
{
    private readonly EconomySystem _economy;

    public CommissionSystem(EconomySystem economy)
    {
        _economy = economy;
    }

    public bool IsUnlocked(GameState state, CommissionRecipeDef recipe)
    {
        if (!recipe.UnlockedByDefault && !state.UnlockedCommissions.Contains(recipe.Id))
        {
            return false;
        }
        foreach (var flag in recipe.RequiredFlags)
        {
            if (!state.Story.HasFlag(flag))
            {
                return false;
            }
        }
        return true;
    }

    public List<CommissionRecipeDef> GetAvailableRecipes(GameState state, GameDataRepository data)
    {
        return data.Commissions.Values
            .Where(r => IsUnlocked(state, r))
            .ToList();
    }

    public ActionResult CanStartCommission(GameState state, GameDataRepository data, string recipeId)
    {
        var recipe = data.GetCommission(recipeId);
        if (recipe is null)
        {
            return new ActionResult(false, "未找到该委托配方。");
        }
        if (!IsUnlocked(state, recipe))
        {
            return new ActionResult(false, "该委托尚未解锁。");
        }
        if (state.Cash < recipe.Fee)
        {
            return new ActionResult(false, $"资金不足，派发委托需要 ¥{recipe.Fee}。");
        }
        foreach (var input in recipe.Inputs)
        {
            if (_economy.GetItemCount(state, input.ItemId) < input.Quantity)
            {
                var itemName = data.GetItem(input.ItemId)?.Name ?? input.ItemId;
                return new ActionResult(false, $"缺少原材料「{itemName}」x{input.Quantity}。");
            }
        }
        return new ActionResult(true, "可派发委托。");
    }

    public ActionResult StartCommission(GameState state, GameDataRepository data, string recipeId)
    {
        var check = CanStartCommission(state, data, recipeId);
        if (!check.Success)
        {
            return check;
        }

        var recipe = data.Commissions[recipeId];
        state.Cash -= recipe.Fee;
        state.TodayLedger.CommissionExpense += recipe.Fee;

        foreach (var input in recipe.Inputs)
        {
            _economy.RemoveItem(state, input.ItemId, input.Quantity);
        }

        var active = new ActiveCommission
        {
            InstanceId = $"comm_{state.NextCommissionSerial++}",
            RecipeId = recipe.Id,
            StartDay = state.Day,
            DueDay = state.Day + Math.Max(1, recipe.LeadDays),
            Claimed = false
        };
        state.ActiveCommissions.Add(active);

        return new ActionResult(true, $"已派发「{recipe.Title}」，预计第 {active.DueDay} 天送达。");
    }

    public List<string> CollectDueCommissions(GameState state, GameDataRepository data)
    {
        var deliveredNames = new List<string>();
        foreach (var comm in state.ActiveCommissions)
        {
            if (comm.Claimed || state.Day < comm.DueDay)
            {
                continue;
            }
            var recipe = data.GetCommission(comm.RecipeId);
            if (recipe is null)
            {
                comm.Claimed = true;
                continue;
            }

            _economy.AddItem(state, recipe.OutputItemId, recipe.OutputQuantity);
            comm.Claimed = true;

            foreach (var flag in recipe.SetFlagsOnComplete)
            {
                state.Story.SetFlag(flag);
            }

            var outputName = data.GetItem(recipe.OutputItemId)?.Name ?? recipe.OutputItemId;
            deliveredNames.Add($"{outputName} x{recipe.OutputQuantity}");
            state.TodayLedger.CompletedCommissionOutputs.Add(outputName);
        }

        return deliveredNames;
    }
}
