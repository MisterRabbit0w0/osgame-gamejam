using System.Text.Json.Serialization;
using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;

namespace Shopkeeper.Core.Systems;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum CommissionUnavailableKind
{
    None = 0,
    NotFound,
    Locked,
    AlreadyActive,
    DailyLimitReached,
    DailyRecipeLimitReached,
    InsufficientCash,
    MissingMaterial,
    WarehouseFull,
    PastFinalDay
}

public readonly record struct CommissionCheckResult(
    bool Success,
    string Message,
    ActionErrorCode ErrorCode = ActionErrorCode.None,
    CommissionUnavailableKind UnavailableKind = CommissionUnavailableKind.None,
    string? MissingItemId = null,
    int MissingItemQty = 0,
    int RequiredCash = 0)
{
    public ActionResult ToActionResult() => new(Success, Message, ErrorCode);
}

public sealed class CommissionSystem
{
    private static readonly GameDataRepository EmptyRepository = new();

    private readonly EconomySystem _economy;
    private readonly StoryProcessor _story;

    public CommissionSystem(EconomySystem economy, StoryProcessor? story = null)
    {
        _economy = economy;
        _story = story ?? new StoryProcessor(economy);
    }

    public bool IsUnlocked(GameState state, CommissionRecipeDef recipe) =>
        IsUnlocked(state, recipe, EmptyRepository);

    public bool IsUnlocked(GameState state, CommissionRecipeDef recipe, GameDataRepository data) =>
        _story.IsCommissionUnlocked(recipe, state, data);

    public List<CommissionRecipeDef> GetAvailableRecipes(GameState state, GameDataRepository data)
    {
        return data.Commissions.Values
            .Where(r => IsUnlocked(state, r, data))
            .ToList();
    }

    public List<ActiveCommission> GetReadyToClaimCommissions(GameState state)
    {
        return state.ActiveCommissions
            .Where(c => !c.Claimed && state.Day >= c.DueDay)
            .ToList();
    }

    public int GetDailyLimit(GameDataRepository data) =>
        data.Config.DailyCommissionLimit > 0
            ? data.Config.DailyCommissionLimit
            : GameConfig.DefaultDailyCommissionLimit;

    public int GetPerRecipeDailyLimit(GameDataRepository data) =>
        data.Config.DailyCommissionPerRecipeLimit > 0
            ? data.Config.DailyCommissionPerRecipeLimit
            : GameConfig.DefaultDailyCommissionPerRecipeLimit;

    public int GetTodayDispatchedCount(GameState state) =>
        state.ActiveCommissions.Count(c => c.StartDay == state.Day && !c.IgnoredDailyLimit);

    public int GetTodayRecipeDispatchedCount(GameState state, string recipeId) =>
        state.ActiveCommissions.Count(c =>
            c.StartDay == state.Day &&
            !c.IgnoredDailyLimit &&
            string.Equals(c.RecipeId, recipeId, StringComparison.Ordinal));

    public CommissionCheckResult CanStartCommission(
        GameState state,
        GameDataRepository data,
        string recipeId,
        bool ignoreDailyLimits = false)
    {
        var recipe = data.GetCommission(recipeId);
        if (recipe is null)
        {
            return new CommissionCheckResult(
                false,
                "未找到该委托配方。",
                ActionErrorCode.CommissionNotFound,
                CommissionUnavailableKind.NotFound);
        }
        if (!IsUnlocked(state, recipe, data))
        {
            return new CommissionCheckResult(
                false,
                "该委托尚未解锁。",
                ActionErrorCode.CommissionLocked,
                CommissionUnavailableKind.Locked);
        }
        int dueDay = state.Day + Math.Max(1, recipe.LeadDays);
        if (data.Config.TotalDays > 0 && dueDay > data.Config.TotalDays)
        {
            return new CommissionCheckResult(
                false,
                $"工期已超出第 {data.Config.TotalDays} 日，无法按期送达。",
                ActionErrorCode.CommissionPastFinalDay,
                CommissionUnavailableKind.PastFinalDay);
        }
        if (!ignoreDailyLimits)
        {
            int perRecipeLimit = GetPerRecipeDailyLimit(data);
            if (GetTodayRecipeDispatchedCount(state, recipe.Id) >= perRecipeLimit)
            {
                return new CommissionCheckResult(
                    false,
                    $"「{recipe.Title}」今日已派发（每类每日限 {perRecipeLimit} 次）。",
                    ActionErrorCode.CommissionRecipeDailyLimitReached,
                    CommissionUnavailableKind.DailyRecipeLimitReached);
            }

            int dailyLimit = GetDailyLimit(data);
            if (GetTodayDispatchedCount(state) >= dailyLimit)
            {
                return new CommissionCheckResult(
                    false,
                    $"今日委托已达上限（{dailyLimit}/{dailyLimit}）。",
                    ActionErrorCode.CommissionDailyLimitReached,
                    CommissionUnavailableKind.DailyLimitReached);
            }
        }
        if (state.Cash < recipe.Fee)
        {
            return new CommissionCheckResult(
                false,
                $"资金不足，派发委托需要 ¥{recipe.Fee}。",
                ActionErrorCode.InsufficientCash,
                CommissionUnavailableKind.InsufficientCash,
                RequiredCash: recipe.Fee);
        }
        foreach (var input in recipe.Inputs)
        {
            if (_economy.GetItemCount(state, input.ItemId) < input.Quantity)
            {
                var itemName = data.GetItem(input.ItemId)?.Name ?? input.ItemId;
                return new CommissionCheckResult(
                    false,
                    $"缺少原料「{itemName}」×{input.Quantity}。",
                    ActionErrorCode.InsufficientMaterial,
                    CommissionUnavailableKind.MissingMaterial,
                    MissingItemId: input.ItemId,
                    MissingItemQty: input.Quantity);
            }
        }
        return new CommissionCheckResult(true, "可派发委托。");
    }

    public ActionResult StartCommission(
        GameState state,
        GameDataRepository data,
        string recipeId,
        bool ignoreDailyLimits = false)
    {
        var check = CanStartCommission(state, data, recipeId, ignoreDailyLimits);
        if (!check.Success)
        {
            return check.ToActionResult();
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
            Claimed = false,
            IgnoredDailyLimit = ignoreDailyLimits
        };
        state.ActiveCommissions.Add(active);

        return new ActionResult(true, $"已派发「{recipe.Title}」，预计第 {active.DueDay} 日送达。");
    }

    public ActionResult ClaimCommission(
        GameState state,
        GameDataRepository data,
        string commissionInstanceId)
    {
        var comm = state.ActiveCommissions.FirstOrDefault(
            c => string.Equals(c.InstanceId, commissionInstanceId, StringComparison.Ordinal));
        if (comm is null)
        {
            return new ActionResult(false, "未找到该委托。", ActionErrorCode.CommissionNotFound);
        }
        if (comm.Claimed)
        {
            return new ActionResult(false, "该委托成品已领取。", ActionErrorCode.CommissionAlreadyClaimed);
        }
        if (state.Day < comm.DueDay)
        {
            return new ActionResult(false, $"该委托预计第 {comm.DueDay} 日完工。", ActionErrorCode.CommissionNotDue);
        }

        var recipe = data.GetCommission(comm.RecipeId);
        if (recipe is null)
        {
            comm.Claimed = true;
            return new ActionResult(false, "未找到该委托配方。", ActionErrorCode.CommissionNotFound);
        }

        var qty = Math.Max(1, recipe.OutputQuantity);

        // Non-sellable keepsake/memorial outputs go straight to the separate memorial vault
        // without requiring warehouse or counter space.
        if (_economy.IsMemorialStorageItem(data, recipe.OutputItemId))
        {
            for (int k = 0; k < qty; k++)
            {
                _economy.AddMemorial(state, recipe.OutputItemId);
            }

            comm.Claimed = true;
            _story.OnCommissionCompleted(recipe, state);

            var memName = data.GetItem(recipe.OutputItemId)?.Name ?? recipe.OutputItemId;
            state.TodayLedger.CompletedCommissionOutputs.Add(memName);
            return new ActionResult(true, $"已将委托留念物「{memName}」收入留念库。");
        }

        var (w, h) = _economy.GetItemFootprint(data, recipe.OutputItemId);

        // Atomically plan placement for every produced unit into warehouse (unrotated then rotated) -> fallback empty counter.
        var simulatedRects = state.WarehouseItems
            .Select(i => (i.X, i.Y, i.Width, i.Height))
            .ToList();
        bool counterAvailable = state.CounterItem is null;
        var placements = new List<(bool ToCounter, bool ToPending, int X, int Y, int W, int H)>(qty);
        bool legacyFitsAll = true;

        for (int k = 0; k < qty; k++)
        {
            if (TryFindSimulatedFreeSlotAllowRotate(
                    state.WarehouseWidth,
                    state.WarehouseHeight,
                    simulatedRects,
                    w,
                    h,
                    out int fx,
                    out int fy,
                    out int fw,
                    out int fh))
            {
                simulatedRects.Add((fx, fy, fw, fh));
                placements.Add((false, false, fx, fy, fw, fh));
            }
            else if (counterAvailable)
            {
                counterAvailable = false;
                placements.Add((true, false, 0, 0, w, h));
            }
            else
            {
                legacyFitsAll = false;
                break;
            }
        }

        if (!legacyFitsAll)
        {
            // When StorageLayout is active (StoragePlacements.Count > 0), honor the player's actual cabinet + counter
            // layout (including drags and rotations) before reporting WarehouseFull. Remaining units are placed via
            // PendingDeliveryItemIds (keeping WarehouseItems 100% collision-free) so StorageLayout.Sync() packs them
            // directly into the verified open cabinet/counter cells.
            if (state.StoragePlacements is null ||
                state.StoragePlacements.Count == 0 ||
                !StorageLayout.CanReceiveMultiple(state, data.GetItem, recipe.OutputItemId, qty))
            {
                return new ActionResult(false, "仓库已满，请先腾出空间再领取。", ActionErrorCode.WarehouseFull);
            }

            while (placements.Count < qty)
            {
                placements.Add((false, true, 0, 0, w, h));
            }
        }

        foreach (var (toCounter, toPending, px, py, pw, ph) in placements)
        {
            if (toPending)
            {
                state.PendingDeliveryItemIds.Add(recipe.OutputItemId);
            }
            else if (toCounter)
            {
                state.CounterItem = new CounterItem
                {
                    InstanceId = _economy.NextInstanceId(state),
                    ItemId = recipe.OutputItemId,
                    Width = w,
                    Height = h,
                    AcquiredDay = Math.Max(1, state.Day),
                    AcquiredFromCommission = true,
                    AcquiredFromOrdinaryPurchase = false
                };
            }
            else
            {
                state.WarehouseItems.Add(new WarehouseItem
                {
                    InstanceId = _economy.NextInstanceId(state),
                    ItemId = recipe.OutputItemId,
                    X = px,
                    Y = py,
                    Width = pw,
                    Height = ph,
                    AcquiredDay = Math.Max(1, state.Day),
                    AcquiredFromCommission = true,
                    AcquiredFromOrdinaryPurchase = false
                });
            }
        }

        comm.Claimed = true;
        _story.OnCommissionCompleted(recipe, state);

        var outputName = data.GetItem(recipe.OutputItemId)?.Name ?? recipe.OutputItemId;
        state.TodayLedger.CompletedCommissionOutputs.Add(outputName);
        return new ActionResult(true, $"已领取委托成品「{outputName}」×{qty}。");
    }

    public List<string> CollectDueCommissions(
        GameState state,
        GameDataRepository data,
        List<ActiveCommission>? blockedBySpace = null)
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

            var claimResult = ClaimCommission(state, data, comm.InstanceId);
            if (claimResult.Success)
            {
                var outputName = data.GetItem(recipe.OutputItemId)?.Name ?? recipe.OutputItemId;
                deliveredNames.Add($"{outputName} ×{Math.Max(1, recipe.OutputQuantity)}");
            }
            else if (claimResult.ErrorCode == ActionErrorCode.WarehouseFull)
            {
                blockedBySpace?.Add(comm);
            }
        }

        return deliveredNames;
    }

    private static bool TryFindSimulatedFreeSlotAllowRotate(
        int gridW,
        int gridH,
        List<(int X, int Y, int W, int H)> occupied,
        int itemW,
        int itemH,
        out int foundX,
        out int foundY,
        out int placedW,
        out int placedH)
    {
        if (TryFindSimulatedFreeSlot(gridW, gridH, occupied, itemW, itemH, out foundX, out foundY))
        {
            placedW = itemW;
            placedH = itemH;
            return true;
        }

        if (itemW != itemH && TryFindSimulatedFreeSlot(gridW, gridH, occupied, itemH, itemW, out foundX, out foundY))
        {
            placedW = itemH;
            placedH = itemW;
            return true;
        }

        placedW = itemW;
        placedH = itemH;
        return false;
    }

    private static bool TryFindSimulatedFreeSlot(
        int gridW,
        int gridH,
        List<(int X, int Y, int W, int H)> occupied,
        int itemW,
        int itemH,
        out int foundX,
        out int foundY)
    {
        for (int cy = 0; cy <= gridH - itemH; cy++)
        {
            for (int cx = 0; cx <= gridW - itemW; cx++)
            {
                bool blocked = false;
                foreach (var rect in occupied)
                {
                    if (EconomySystem.RectanglesOverlap(cx, cy, itemW, itemH, rect.X, rect.Y, rect.W, rect.H))
                    {
                        blocked = true;
                        break;
                    }
                }
                if (!blocked)
                {
                    foundX = cx;
                    foundY = cy;
                    return true;
                }
            }
        }

        foundX = -1;
        foundY = -1;
        return false;
    }
}
