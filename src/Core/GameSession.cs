using Shopkeeper.Core.Extensions;
using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;
using Shopkeeper.Core.Systems;

namespace Shopkeeper.Core;

[Flags]
public enum SessionChangeKind
{
    None = 0,
    Phase = 1 << 0,
    Economy = 1 << 1,
    Inventory = 1 << 2,
    Customer = 1 << 3,
    Dialogue = 1 << 4,
    PressAndMail = 1 << 5,
    Commissions = 1 << 6,
    Notifications = 1 << 7,
    All = Phase | Economy | Inventory | Customer | Dialogue | PressAndMail | Commissions | Notifications
}

public enum SessionNotificationKind
{
    Info = 0,
    Warning,
    TradeBought,
    TradeSold,
    TradeDeclined,
    ItemAcquired,
    ItemDelivered,
    ItemDiscarded,
    MemorialAcquired,
    CashAdjusted,
    CommissionStarted,
    CommissionClaimed,
    MailDelivered,
    Milestone
}

public readonly record struct SessionNotification(SessionNotificationKind Kind, string Text);

public sealed record EndingPresentation(
    string Title,
    string LeadParagraph,
    IReadOnlyList<string> Notes);

public sealed class GameSession
{
    public GameDataRepository Data { get; }
    public GameState State { get; private set; } = new();
    public EconomySystem Economy { get; } = new();
    public StoryProcessor Story { get; }
    public CommissionSystem Commissions { get; }
    public PressAndMailSystem PressAndMail { get; }
    public CustomerScheduler Scheduler { get; }
    public NarrativeRunner Narrative { get; }
    public List<IAfterHoursActivity> AfterHoursActivities { get; } = new();

    public ActiveDialogueState? ActiveDialogue { get; private set; }
    public List<SessionNotification> RecentNotifications { get; } = new();

    public event Action<SessionChangeKind>? StateChanged;
    public event Action<SessionNotification>? NotificationRaised;

    public GameSession(GameDataRepository data)
    {
        Data = data;
        Story = new StoryProcessor(Economy);
        Commissions = Story.Commissions;
        PressAndMail = new PressAndMailSystem(Economy, Story);
        Scheduler = new CustomerScheduler(Economy, Story);
        Narrative = new NarrativeRunner(Economy, Story);
    }

    public void StartNewGame(int seed = 1995)
    {
        State = new GameState
        {
            Day = 1,
            Phase = GamePhase.MorningBriefing,
            Cash = Data.Config.StartingCash,
            WarehouseWidth = Math.Max(2, Data.Config.WarehouseWidth),
            WarehouseHeight = Math.Max(2, Data.Config.WarehouseHeight),
            RngSeed = seed,
            RngStep = 0
        };

        var startingItems = new List<(string ItemId, int Area)>();
        foreach (var (itemId, qty) in Data.Config.StartingInventory)
        {
            if (qty <= 0) continue;
            var (w, h) = Economy.GetItemFootprint(Data, itemId);
            for (int i = 0; i < qty; i++)
            {
                startingItems.Add((itemId, w * h));
            }
        }

        foreach (var entry in startingItems
                     .OrderByDescending(e => e.Area)
                     .ThenBy(e => e.ItemId, StringComparer.Ordinal))
        {
            Economy.AddItemWithFallback(State, Data, entry.ItemId, allowPendingOverflow: true);
        }

        foreach (var recipe in Data.Commissions.Values.Where(r => r.UnlockedByDefault))
        {
            State.Story.Unlock(recipe.Id);
        }

        ActiveDialogue = null;
        RecentNotifications.Clear();
        BeginMorning();
    }

    public void LoadState(GameState loaded)
    {
        ArgumentNullException.ThrowIfNull(loaded);
        State = loaded;
        ActiveDialogue = null;

        if (State.CurrentVisit is not null)
        {
            State.CurrentVisit.Hydrate(Data, State.Day);
        }

        var notes = new List<SessionNotification>();
        if (State.Phase == GamePhase.CustomerServe)
        {
            if (State.DayQuota <= 0)
            {
                State.DayQuota = Data.Config.GetQuotaForDay(State.Day);
            }

            if (State.CurrentVisit is null)
            {
                EnterClosingSettlement();
            }
            else if (State.CurrentVisit is { Kind: VisitKind.StoryDialogue, DialogueId: not null } visit)
            {
                ActiveDialogue = Narrative.ResumeDialogue(
                    visit.DialogueId,
                    State.ActiveDialogueNodeId,
                    State,
                    Data,
                    visit.EntryNodeId);
                if (ActiveDialogue is null)
                {
                    CompleteCurrentVisit(notes);
                }
                else
                {
                    State.ActiveDialogueNodeId = ActiveDialogue.CurrentNode.Id;
                }
            }
        }

        CommitMutation(notes, drainPending: false, changes: SessionChangeKind.All);
    }

    public DailyPaperDef ReadTodayPaper(bool notify = true)
    {
        // Newspaper reading and daily topic unlocks are temporarily disabled.
        return PressAndMail.ReadTodayPaper(State, Data);
    }

    public ActionResult ReadMail(string mailId, bool claimAttachment = true)
    {
        var result = PressAndMail.ReadMail(State, Data, mailId, claimAttachment, out _);
        if (!result.Success)
        {
            RaiseNotification(new SessionNotification(SessionNotificationKind.Warning, result.Message));
        }
        return result;
    }

    public void OpenShopForToday()
    {
        if (State.Phase != GamePhase.MorningBriefing) return;

        var notes = new List<SessionNotification>();
        State.DayQuota = Data.Config.GetQuotaForDay(State.Day);
        State.ResetDailyVisitorTracking();
        State.Phase = GamePhase.CustomerServe;

        SyncStoryProgress(notes);
        SpawnAndEnterNextVisitor(notes);
        CommitMutation(notes, changes: SessionChangeKind.Phase | SessionChangeKind.Customer | SessionChangeKind.Dialogue);
    }

    private bool CanManageInventory =>
        State.Phase is GamePhase.MorningBriefing or GamePhase.CustomerServe;

    public ActionResult MoveWarehouseItem(string instanceId, int targetX, int targetY)
    {
        if (!CanManageInventory)
        {
            return new ActionResult(false, "当前阶段不能整理仓库。", ActionErrorCode.InvalidPhase);
        }

        var result = Economy.MoveWarehouseItem(State, instanceId, targetX, targetY);
        if (result.Success)
        {
            CommitMutation(changes: SessionChangeKind.Inventory);
        }
        return result;
    }

    public ActionResult MoveWarehouseToCounter(string instanceId)
    {
        if (!CanManageInventory)
        {
            return new ActionResult(false, "当前阶段不能移动物品。", ActionErrorCode.InvalidPhase);
        }

        var result = Economy.MoveWarehouseToCounter(State, instanceId, Data);
        if (result.Success)
        {
            CommitMutation(changes: SessionChangeKind.Inventory);
        }
        return result;
    }

    public ActionResult SwapWarehouseAndCounter(string instanceId)
    {
        if (!CanManageInventory)
        {
            return new ActionResult(false, "当前阶段不能移动物品。", ActionErrorCode.InvalidPhase);
        }

        var result = Economy.SwapWarehouseAndCounter(State, instanceId, Data);
        if (result.Success)
        {
            CommitMutation(changes: SessionChangeKind.Inventory);
        }
        return result;
    }

    public ActionResult MoveCounterToWarehouse(int targetX, int targetY)
    {
        if (!CanManageInventory)
        {
            return new ActionResult(false, "当前阶段不能移动物品。", ActionErrorCode.InvalidPhase);
        }

        var result = Economy.MoveCounterToWarehouse(State, targetX, targetY, Data);
        if (result.Success)
        {
            CommitMutation(changes: SessionChangeKind.Inventory);
        }
        return result;
    }

    public ActionResult TryStoreCounterItemInWarehouse()
    {
        if (!CanManageInventory)
        {
            return new ActionResult(false, "当前阶段不能移动物品。", ActionErrorCode.InvalidPhase);
        }

        var result = Economy.TryStoreCounterItemInWarehouse(State, Data);
        if (result.Success)
        {
            CommitMutation(changes: SessionChangeKind.Inventory);
        }
        return result;
    }

    public IReadOnlyList<MemorialItem> GetMemorialItems() => State.MemorialItems;

    public List<ItemDef> GetMemorialItemDefs() => Economy.GetMemorialItems(State, Data);

    public ActionResult AddMemorialItem(string itemId)
    {
        var item = Data.GetItem(itemId);
        if (item is null)
        {
            return new ActionResult(false, $"未知物品：{itemId}", ActionErrorCode.UnknownItem);
        }
        if (!Economy.IsMemorialStorageItem(item))
        {
            return new ActionResult(false, $"「{item.Name}」不是留念物。", ActionErrorCode.ItemNotTradable);
        }

        Economy.AddMemorial(State, item.Id);
        CommitMutation(changes: SessionChangeKind.Inventory);
        return new ActionResult(true, $"已收入留念库「{item.Name}」。");
    }

    public ActionResult DiscardWarehouseItem(string instanceId)
    {
        if (!CanManageInventory)
        {
            return new ActionResult(false, "当前阶段不能销毁物品。", ActionErrorCode.InvalidPhase);
        }

        var existing = Economy.GetWarehouseItem(State, instanceId);
        var itemName = existing is not null ? Data.GetItem(existing.ItemId)?.Name ?? existing.ItemId : null;

        var result = Economy.DiscardWarehouseItem(State, instanceId);
        if (result.Success)
        {
            if (existing is not null)
            {
                State.StoragePlacements?.Remove(existing.InstanceId);
            }
            var notes = new List<SessionNotification>();
            if (!string.IsNullOrEmpty(itemName))
            {
                notes.Add(new SessionNotification(SessionNotificationKind.ItemDiscarded, $"已丢弃「{itemName}」。"));
            }
            CommitMutation(notes, drainPending: true, changes: SessionChangeKind.Inventory);
        }
        return result;
    }

    public ActionResult DiscardCounterItem()
    {
        if (!CanManageInventory)
        {
            return new ActionResult(false, "当前阶段不能销毁物品。", ActionErrorCode.InvalidPhase);
        }

        var existing = State.CounterItem;
        var itemName = existing is not null ? Data.GetItem(existing.ItemId)?.Name ?? existing.ItemId : null;

        var result = Economy.DiscardCounterItem(State);
        if (result.Success)
        {
            if (existing is not null)
            {
                State.StoragePlacements?.Remove(existing.InstanceId);
            }
            var notes = new List<SessionNotification>();
            if (!string.IsNullOrEmpty(itemName))
            {
                notes.Add(new SessionNotification(SessionNotificationKind.ItemDiscarded, $"已丢弃柜台上的「{itemName}」。"));
            }
            CommitMutation(notes, changes: SessionChangeKind.Inventory);
        }
        return result;
    }

    public int TryDrainPendingDeliveries()
    {
        var arrived = Economy.DrainPendingDeliveries(State, Data);
        if (arrived.Count > 0)
        {
            var notes = new List<SessionNotification>();
            foreach (var item in arrived)
            {
                var name = Data.GetItem(item.ItemId)?.Name ?? item.ItemId;
                notes.Add(new SessionNotification(SessionNotificationKind.Info, $"暂存物品「{name}」已收入仓库。"));
            }
            CommitMutation(notes, changes: SessionChangeKind.Inventory);
        }
        return arrived.Count;
    }

    public CounterMatchStatus CheckCounterForCurrentVisit()
    {
        if (State.Phase != GamePhase.CustomerServe || State.CurrentVisit is null)
        {
            return CounterMatchStatus.NotSellingVisit;
        }

        var visit = State.CurrentVisit;
        if (visit.Kind != VisitKind.TradeBuyFromShop)
        {
            return CounterMatchStatus.NotSellingVisit;
        }

        if (State.CounterItem is null)
        {
            return CounterMatchStatus.Empty;
        }

        var item = Data.GetItem(State.CounterItem.ItemId);
        if (item is null || item.IsNonSellableKeepsake)
        {
            return CounterMatchStatus.Mismatched;
        }

        return string.Equals(item.Id, visit.RequestItemId, StringComparison.Ordinal)
            ? CounterMatchStatus.Matched
            : CounterMatchStatus.Mismatched;
    }

    public ActionResult BuyFromCurrentCustomer()
    {
        if (State.Phase != GamePhase.CustomerServe || State.CurrentVisit is null)
        {
            return new ActionResult(false, "当前没有待接待的顾客。", ActionErrorCode.NoActiveVisit);
        }

        var visit = State.CurrentVisit;
        if (visit.Kind != VisitKind.TradeSellToShop || string.IsNullOrWhiteSpace(visit.OfferItemId))
        {
            return new ActionResult(false, "当前顾客并非来出售物品。", ActionErrorCode.InvalidVisitKind);
        }

        var result = Economy.BuyFromCustomer(State, Data, visit.OfferItemId);
        if (!result.Success)
        {
            RaiseNotification(new SessionNotification(SessionNotificationKind.Warning, result.Message));
            return result;
        }

        var notes = new List<SessionNotification>
        {
            new(SessionNotificationKind.TradeBought, result.Message)
        };
        CompleteCurrentVisit(notes);
        CommitMutation(
            notes,
            changes: SessionChangeKind.Economy | SessionChangeKind.Inventory | SessionChangeKind.Customer | SessionChangeKind.Phase | SessionChangeKind.Dialogue);
        return result;
    }

    public ActionResult SellCounterItem()
    {
        if (State.Phase != GamePhase.CustomerServe || State.CurrentVisit is null)
        {
            return new ActionResult(false, "当前没有待接待的顾客。", ActionErrorCode.NoActiveVisit);
        }

        var visit = State.CurrentVisit;
        if (visit.Kind != VisitKind.TradeBuyFromShop || string.IsNullOrWhiteSpace(visit.RequestItemId))
        {
            return new ActionResult(false, "当前顾客并非来购买物品。", ActionErrorCode.InvalidVisitKind);
        }

        var soldInstanceId = State.CounterItem?.InstanceId;
        var result = Economy.SellCounterItem(State, Data, expectedItemId: visit.RequestItemId);
        if (!result.Success)
        {
            RaiseNotification(new SessionNotification(SessionNotificationKind.Warning, result.Message));
            return result;
        }

        if (!string.IsNullOrWhiteSpace(soldInstanceId))
        {
            State.StoragePlacements?.Remove(soldInstanceId);
        }

        var notes = new List<SessionNotification>
        {
            new(SessionNotificationKind.TradeSold, result.Message)
        };
        CompleteCurrentVisit(notes);
        CommitMutation(
            notes,
            drainPending: true,
            changes: SessionChangeKind.Economy | SessionChangeKind.Inventory | SessionChangeKind.Customer | SessionChangeKind.Phase | SessionChangeKind.Dialogue);
        return result;
    }

    public ActionResult AcceptCurrentTrade(string selectedItemId)
    {
        if (State.Phase != GamePhase.CustomerServe || State.CurrentVisit is null)
        {
            return new ActionResult(false, "当前没有待接待的顾客。", ActionErrorCode.NoActiveVisit);
        }

        var visit = State.CurrentVisit;
        if (visit.Kind != VisitKind.TradeBuyFromShop || string.IsNullOrWhiteSpace(visit.RequestItemId))
        {
            return new ActionResult(false, "当前顾客并非来购买物品。", ActionErrorCode.InvalidVisitKind);
        }

        if (string.IsNullOrWhiteSpace(selectedItemId))
        {
            return new ActionResult(false, "物品编号为空。", ActionErrorCode.UnknownItem);
        }

        var itemDef = Data.GetItem(selectedItemId);
        if (itemDef is null)
        {
            return new ActionResult(false, $"未知物品：{selectedItemId}", ActionErrorCode.UnknownItem);
        }

        if (Economy.IsMemorialStorageItem(itemDef))
        {
            var keepsakeErr = new ActionResult(false, $"「{itemDef.Name}」是留念物，不能出售。", ActionErrorCode.ItemNotTradable);
            RaiseNotification(new SessionNotification(SessionNotificationKind.Warning, keepsakeErr.Message));
            return keepsakeErr;
        }

        if (!string.Equals(selectedItemId, visit.RequestItemId, StringComparison.Ordinal))
        {
            var mismatchErr = new ActionResult(false, "柜台物品不符。", ActionErrorCode.CounterItemMismatch);
            RaiseNotification(new SessionNotification(SessionNotificationKind.Warning, mismatchErr.Message));
            return mismatchErr;
        }

        if (State.CounterItem is not null &&
            !string.Equals(State.CounterItem.ItemId, selectedItemId, StringComparison.Ordinal))
        {
            var occupiedErr = new ActionResult(false, "柜台物品不符。", ActionErrorCode.CounterItemMismatch);
            RaiseNotification(new SessionNotification(SessionNotificationKind.Warning, occupiedErr.Message));
            return occupiedErr;
        }

        var snapshotWarehouse = State.WarehouseItems
            .Select(w => new WarehouseItem
            {
                InstanceId = w.InstanceId,
                ItemId = w.ItemId,
                X = w.X,
                Y = w.Y,
                Width = w.Width,
                Height = w.Height
            })
            .ToList();
        var snapshotCounter = State.CounterItem is null
            ? null
            : new CounterItem
            {
                InstanceId = State.CounterItem.InstanceId,
                ItemId = State.CounterItem.ItemId,
                Width = State.CounterItem.Width,
                Height = State.CounterItem.Height
            };
        var snapshotPending = new List<string>(State.PendingDeliveryItemIds);
        int snapshotSerial = State.NextItemSerial;
        var snapshotPlacements = State.StoragePlacements?
            .Where(kv => !string.IsNullOrWhiteSpace(kv.Key) && kv.Value is not null)
            .ToDictionary(kv => kv.Key, kv => kv.Value.Copy(), StringComparer.Ordinal)
            ?? new Dictionary<string, StoragePlacement>(StringComparer.Ordinal);

        void RollbackStaging()
        {
            State.WarehouseItems = snapshotWarehouse;
            State.CounterItem = snapshotCounter;
            State.PendingDeliveryItemIds = snapshotPending;
            State.NextItemSerial = snapshotSerial;
            State.StoragePlacements = snapshotPlacements;
        }

        if (State.CounterItem is null)
        {
            var warehouseMatch = State.WarehouseItems.FirstOrDefault(w =>
                    string.Equals(w.ItemId, selectedItemId, StringComparison.Ordinal) &&
                    State.StoragePlacements is not null &&
                    State.StoragePlacements.TryGetValue(w.InstanceId, out var place) &&
                    place is not null &&
                    place.Area == "counter")
                ?? State.WarehouseItems.FirstOrDefault(w =>
                    string.Equals(w.ItemId, selectedItemId, StringComparison.Ordinal));

            if (warehouseMatch is not null)
            {
                var moved = Economy.MoveWarehouseToCounter(State, warehouseMatch.InstanceId, Data);
                if (!moved.Success)
                {
                    RollbackStaging();
                    RaiseNotification(new SessionNotification(SessionNotificationKind.Warning, moved.Message));
                    return moved;
                }
            }
            else
            {
                int pendingIdx = State.PendingDeliveryItemIds.FindLastIndex(
                    id => string.Equals(id, selectedItemId, StringComparison.Ordinal));
                if (pendingIdx < 0)
                {
                    var missingErr = new ActionResult(false, "库存中没有所需物品。", ActionErrorCode.ItemNotFound);
                    RaiseNotification(new SessionNotification(SessionNotificationKind.Warning, missingErr.Message));
                    return missingErr;
                }

                var (width, height) = Economy.GetItemFootprint(Data, selectedItemId);
                State.PendingDeliveryItemIds.RemoveAt(pendingIdx);
                State.CounterItem = new CounterItem
                {
                    InstanceId = Economy.NextInstanceId(State),
                    ItemId = selectedItemId,
                    Width = width,
                    Height = height
                };
            }
        }

        var tradeResult = AcceptCurrentTrade();
        if (!tradeResult.Success)
        {
            RollbackStaging();
        }
        return tradeResult;
    }

    public ActionResult AcceptCurrentTrade()
    {
        if (State.Phase != GamePhase.CustomerServe || State.CurrentVisit is null)
        {
            return new ActionResult(false, "当前没有待接待的顾客。", ActionErrorCode.NoActiveVisit);
        }

        return State.CurrentVisit.Kind switch
        {
            VisitKind.TradeSellToShop => BuyFromCurrentCustomer(),
            VisitKind.TradeBuyFromShop => SellCounterItem(),
            _ => new ActionResult(false, "当前访客处于对话环节。", ActionErrorCode.InvalidVisitKind)
        };
    }

    public void DeclineCurrentTrade()
    {
        if (State.Phase != GamePhase.CustomerServe || State.CurrentVisit is null) return;
        if (State.CurrentVisit.Kind == VisitKind.StoryDialogue) return;

        var displayName = !string.IsNullOrWhiteSpace(State.CurrentVisit.DisplayName)
            ? State.CurrentVisit.DisplayName
            : Data.GetCustomer(State.CurrentVisit.CustomerId)?.Name ?? "顾客";
        var notes = new List<SessionNotification>
        {
            new(SessionNotificationKind.TradeDeclined, $"婉拒了{displayName}。")
        };
        CompleteCurrentVisit(notes);
        CommitMutation(notes, changes: SessionChangeKind.Customer | SessionChangeKind.Phase | SessionChangeKind.Dialogue);
    }

    public void AdvanceDialogue()
    {
        if (State.Phase != GamePhase.CustomerServe || ActiveDialogue is null) return;

        var notes = new List<SessionNotification>();
        bool staysOpen = Narrative.Advance(ActiveDialogue, State, Data, notes);

        if (!staysOpen)
        {
            FinishDialogueVisit(notes);
        }
        else
        {
            State.ActiveDialogueNodeId = ActiveDialogue.CurrentNode.Id;
        }
        CommitMutation(notes, drainPending: true, changes: SessionChangeKind.All);
    }

    public void SelectDialogueChoice(int choiceIndex)
    {
        if (State.Phase != GamePhase.CustomerServe || ActiveDialogue is null) return;

        var notes = new List<SessionNotification>();
        bool staysOpen = Narrative.SelectChoice(ActiveDialogue, choiceIndex, State, Data, notes);

        if (!staysOpen)
        {
            FinishDialogueVisit(notes);
        }
        else
        {
            State.ActiveDialogueNodeId = ActiveDialogue.CurrentNode.Id;
        }
        CommitMutation(notes, drainPending: true, changes: SessionChangeKind.All);
    }

    public ActionResult StartCommission(string recipeId)
    {
        if (!CanManageInventory)
        {
            return new ActionResult(false, "当前阶段不能派发委托。", ActionErrorCode.InvalidPhase);
        }

        var result = Commissions.StartCommission(State, Data, recipeId);
        if (!result.Success)
        {
            RaiseNotification(new SessionNotification(SessionNotificationKind.Warning, result.Message));
            return result;
        }

        var notes = new List<SessionNotification>
        {
            new(SessionNotificationKind.CommissionStarted, result.Message)
        };
        CommitMutation(
            notes,
            drainPending: true,
            changes: SessionChangeKind.Economy | SessionChangeKind.Inventory | SessionChangeKind.Commissions);
        return result;
    }

    public ActionResult ClaimCommission(string commissionInstanceId)
    {
        if (!CanManageInventory)
        {
            return new ActionResult(false, "当前阶段不能领取委托。", ActionErrorCode.InvalidPhase);
        }

        var result = Commissions.ClaimCommission(State, Data, commissionInstanceId);
        if (!result.Success)
        {
            RaiseNotification(new SessionNotification(SessionNotificationKind.Warning, result.Message));
            return result;
        }

        var notes = new List<SessionNotification>
        {
            new(SessionNotificationKind.CommissionClaimed, result.Message)
        };
        CommitMutation(notes, changes: SessionChangeKind.Inventory | SessionChangeKind.Commissions);
        return result;
    }

    public List<ActiveCommission> GetReadyToClaimCommissions() =>
        Commissions.GetReadyToClaimCommissions(State);

    public void ProceedFromSettlement()
    {
        if (State.Phase != GamePhase.ClosingSettlement) return;

        // Run deferred extension hooks (e.g. old warehouse search / SideQuest 6)
        State.Phase = GamePhase.AfterHours;
        foreach (var activity in AfterHoursActivities)
        {
            if (activity.ShouldTrigger(State, Data))
            {
                activity.Execute(State, Data);
            }
        }
        State.TodayLedger.EndingCash = State.Cash;

        if (State.Cash < Data.Config.BankruptcyThreshold)
        {
            State.Phase = GamePhase.Bankruptcy;
            CommitMutation(changes: SessionChangeKind.Phase | SessionChangeKind.Economy);
            return;
        }

        if (State.Day >= Data.Config.TotalDays)
        {
            State.Story.SonPerspective = Math.Max(State.Story.SonPerspective, 3);
            State.Phase = GamePhase.GoodEnding;
            CommitMutation(changes: SessionChangeKind.Phase | SessionChangeKind.Economy);
            return;
        }

        State.Day++;
        BeginMorning();
    }

    internal void CommitMutation(
        List<SessionNotification>? notes = null,
        bool drainPending = false,
        SessionChangeKind changes = SessionChangeKind.All)
    {
        notes ??= new List<SessionNotification>();

        // 1. Optional DrainPendingDeliveries
        if (drainPending)
        {
            var arrived = Economy.DrainPendingDeliveries(State, Data);
            foreach (var item in arrived)
            {
                var name = Data.GetItem(item.ItemId)?.Name ?? item.ItemId;
                notes.Add(new SessionNotification(SessionNotificationKind.Info, $"暂存物品「{name}」已收入仓库。"));
            }
            if (arrived.Count > 0)
            {
                changes |= SessionChangeKind.Inventory;
            }
        }

        // 2. EvaluateMilestones BEFORE SyncDeliveredMails
        // 3. SyncDeliveredMails
        int notesBeforeStory = notes.Count;
        int deliveredMails = SyncStoryProgress(notes);
        if (deliveredMails > 0)
        {
            changes |= SessionChangeKind.PressAndMail;
        }
        if (notes.Count > notesBeforeStory)
        {
            changes |= SessionChangeKind.Notifications;
        }

        // 4. Emit structured notifications
        if (notes.Count > 0)
        {
            changes |= SessionChangeKind.Notifications;
            EmitNotifications(notes);
        }

        // 5. Refresh active dialogue choices if currently in dialogue
        if (ActiveDialogue is not null)
        {
            Narrative.RefreshChoices(ActiveDialogue, State, Data);
            changes |= SessionChangeKind.Dialogue;
        }

        // 6. Raise StateChanged
        StateChanged?.Invoke(changes);
    }

    private int SyncStoryProgress(List<SessionNotification> notes)
    {
        Story.EvaluateMilestones(State, Data, notes);
        return Story.SyncDeliveredMails(State, Data, notes);
    }

    private void BeginMorning()
    {
        State.Phase = GamePhase.MorningBriefing;
        State.Story.TodayTopics.Clear();
        State.DayQuota = Data.Config.GetQuotaForDay(State.Day);
        State.ResetDailyVisitorTracking();
        State.TodayLedger = new DailyLedger
        {
            Day = State.Day,
            StartingCash = State.Cash
        };

        var notes = new List<SessionNotification>();
        var arrived = Economy.DrainPendingDeliveries(State, Data);
        foreach (var item in arrived)
        {
            var name = Data.GetItem(item.ItemId)?.Name ?? item.ItemId;
            notes.Add(new SessionNotification(SessionNotificationKind.Info, $"暂存物品「{name}」已收入仓库。"));
        }

        var blocked = new List<ActiveCommission>();
        var delivered = Commissions.CollectDueCommissions(State, Data, blocked);
        foreach (var itemLabel in delivered)
        {
            notes.Add(new SessionNotification(SessionNotificationKind.CommissionClaimed, $"委托成品已送达：{itemLabel}"));
        }
        foreach (var pendingComm in blocked)
        {
            var recipe = Data.GetCommission(pendingComm.RecipeId);
            var outName = recipe is not null ? Data.GetItem(recipe.OutputItemId)?.Name ?? recipe.OutputItemId : pendingComm.RecipeId;
            notes.Add(new SessionNotification(SessionNotificationKind.Warning, $"委托成品「{outName}」已完工，仓库腾出空位后可领取。"));
        }

        CommitMutation(notes, drainPending: false, changes: SessionChangeKind.All);
    }

    private void SpawnAndEnterNextVisitor(List<SessionNotification> notes)
    {
        var nextVisit = Scheduler.PickNextVisitor(State, Data);
        if (nextVisit is null)
        {
            State.CurrentVisit = null;
            EnterClosingSettlement();
            return;
        }

        State.CurrentVisit = nextVisit;
        EnterCurrentCustomer(notes);
    }

    private void EnterCurrentCustomer(List<SessionNotification> notes)
    {
        ActiveDialogue = null;
        State.ActiveDialogueNodeId = null;

        var visit = State.CurrentVisit;
        if (visit is null)
        {
            EnterClosingSettlement();
            return;
        }

        if (visit.Kind == VisitKind.StoryDialogue && !string.IsNullOrWhiteSpace(visit.DialogueId))
        {
            ActiveDialogue = Narrative.StartDialogue(
                visit.DialogueId,
                State,
                Data,
                notes,
                visit.EntryNodeId);

            if (ActiveDialogue is null)
            {
                FinishDialogueVisit(notes);
            }
            else
            {
                State.ActiveDialogueNodeId = ActiveDialogue.CurrentNode.Id;
            }
        }
    }

    private void FinishDialogueVisit(List<SessionNotification> notes)
    {
        ActiveDialogue = null;
        State.ActiveDialogueNodeId = null;

        var visit = State.CurrentVisit;
        if (visit is not null)
        {
            Story.CompleteStoryVisit(visit, State, Data);
        }

        CompleteCurrentVisit(notes);
    }

    private void CompleteCurrentVisit(List<SessionNotification> notes)
    {
        bool closingScene = State.CurrentVisit?.ScheduledEventId is { } id && Data.GetScheduledVisit(id)?.AtClosing == true;
        if (State.CurrentVisit is not null)
        {
            State.CurrentVisit.Resolved = true;
            if (!closingScene) State.TodayLedger.CustomersServed++;
        }

        // Sync milestones and mails BEFORE picking the next visitor so same-day story events
        // see fresh milestone flags and delivered mails immediately.
        SyncStoryProgress(notes);

        if (closingScene)
        {
            State.CurrentVisit = null;
            EnterClosingSettlement();
            return;
        }

        SpawnAndEnterNextVisitor(notes);
    }

    private void EnterClosingSettlement()
    {
        ActiveDialogue = null;
        State.ActiveDialogueNodeId = null;
        State.CurrentVisit = null;
        State.Phase = GamePhase.ClosingSettlement;
        Economy.ApplyClosingSettlement(State, Data);
    }

    public string GetSonEveningReflection()
    {
        var reflections = Data.NarrativeTexts.SonEveningReflections;
        var match = reflections
            .Where(r => r.MinPerspective <= State.Story.SonPerspective)
            .OrderByDescending(r => r.MinPerspective)
            .FirstOrDefault() ?? reflections.OrderBy(r => r.MinPerspective).FirstOrDefault();

        return match is not null ? FormatStoryTemplate(match.Text, State) : string.Empty;
    }

    public EndingPresentation BuildEndingPresentation() =>
        Story.BuildEndingPresentation(State, Data);

    public static string FormatStoryTemplate(string template, GameState state) =>
        StoryProcessor.FormatStoryTemplate(template, state);

    private void EmitNotifications(List<SessionNotification> notes)
    {
        foreach (var note in notes)
        {
            RaiseNotification(note);
        }
    }

    private void RaiseNotification(SessionNotification notification)
    {
        if (string.IsNullOrWhiteSpace(notification.Text)) return;
        RecentNotifications.Add(notification);
        if (RecentNotifications.Count > 30)
        {
            RecentNotifications.RemoveAt(0);
        }
        NotificationRaised?.Invoke(notification);
    }
}
