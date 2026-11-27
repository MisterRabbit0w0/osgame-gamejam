using Shopkeeper.Core.Extensions;
using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;
using Shopkeeper.Core.Systems;

namespace Shopkeeper.Core;

public sealed record EndingPresentation(
    string Title,
    string LeadParagraph,
    IReadOnlyList<string> Notes);

public sealed record EndingSummary(
    int Day,
    GamePhase Phase,
    int FinalCash,
    int InventorySellValue,
    int TotalTrades,
    int SonPerspective,
    int NeighborHelpCount,
    bool Sq1Completed,
    bool Sq2Completed,
    bool Sq3Resolved,
    bool Sq3Helped,
    int Sq4SalesCount,
    bool Sq4MilestoneReached,
    int Sq5ChatCount);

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
    public List<string> RecentNotifications { get; } = new();

    public event Action? StateChanged;
    public event Action<string>? NotificationRaised;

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
            State.UnlockedCommissions.Add(recipe.Id);
            State.Story.Unlock(recipe.Id, 1);
        }

        ActiveDialogue = null;
        State.ActiveVisitSnapshot = null;
        RecentNotifications.Clear();
        BeginMorning();
    }

    public void LoadState(GameState loaded)
    {
        State = loaded;
        Economy.NormalizeLoadedState(State, Data);
        Story.HydrateLegacySave(State, Data);
        bool retiredSq3 = SaveStateMigrator.RemoveRetiredSq3Visits(State);
        bool retiredSq4 = SaveStateMigrator.MigrateRetiredSq4CollectorState(State, Data);
        bool retiredCurrentVisit = retiredSq3 || retiredSq4;

        ActiveDialogue = null;

        if (State.Phase == GamePhase.CustomerServe)
        {
            if (retiredCurrentVisit)
            {
                EnterCurrentCustomer();
            }
            else if (State.CurrentVisit is null)
            {
                State.ActiveVisitSnapshot = null;
                EnterClosingSettlement();
            }
            else if (State.CurrentVisit is { Kind: VisitKind.StoryDialogue, DialogueId: not null } visit)
            {
                if (visit.InheritedVars.Count == 0 && !string.IsNullOrWhiteSpace(visit.ScheduledEventId))
                {
                    var scheduledEvt = Data.GetScheduledVisit(visit.ScheduledEventId);
                    if (scheduledEvt is not null)
                    {
                        visit.InheritedVars = Story.BuildInheritedContext(scheduledEvt, State, Data);
                    }
                }

                if (State.ActiveVisitSnapshot is null ||
                    !string.Equals(State.ActiveVisitSnapshot.EventId, visit.ScheduledEventId, StringComparison.Ordinal))
                {
                    State.ActiveVisitSnapshot = Story.CaptureVisitSnapshot(visit, State);
                }

                ActiveDialogue = Narrative.ResumeDialogue(
                    visit.DialogueId,
                    State.ActiveDialogueNodeId,
                    State,
                    Data,
                    visit.InheritedVars);
                if (ActiveDialogue is null)
                {
                    CompleteCurrentVisit();
                }
                else
                {
                    State.ActiveDialogueNodeId = ActiveDialogue.CurrentNode.Id;
                }
            }
            else
            {
                State.ActiveVisitSnapshot = null;
            }
        }
        else
        {
            State.ActiveVisitSnapshot = null;
        }
        NotifyChanged();
    }

    public DailyPaperDef ReadTodayPaper(bool notify = true)
    {
        var paper = PressAndMail.ReadTodayPaper(State, Data);
        var notes = new List<string>();
        Story.SyncDeliveredMails(State, Data);
        Story.EvaluateMilestones(State, Data, notes);
        EmitNotifications(notes);

        if (State.Phase == GamePhase.CustomerServe)
        {
            Scheduler.RefreshRemainingQueue(State, Data);
        }
        if (ActiveDialogue is not null)
        {
            Narrative.RefreshChoices(ActiveDialogue, State, Data);
        }
        if (notify)
        {
            RaiseNotification($"已翻阅今日《青山镇报》：{paper.Headline}");
        }
        NotifyChanged();
        return paper;
    }

    public ActionResult ReadMail(string mailId, bool claimAttachment = true)
    {
        var notes = new List<string>();
        var result = PressAndMail.ReadMail(State, Data, mailId, claimAttachment, notes);
        EmitNotifications(notes);

        if (result.Success)
        {
            if (State.Phase == GamePhase.CustomerServe)
            {
                Scheduler.RefreshRemainingQueue(State, Data);
            }
            if (ActiveDialogue is not null)
            {
                Narrative.RefreshChoices(ActiveDialogue, State, Data);
            }
        }
        if (claimAttachment || !result.Success)
        {
            RaiseNotification(result.Message);
        }
        NotifyChanged();
        return result;
    }

    public void OpenShopForToday()
    {
        if (State.Phase != GamePhase.MorningBriefing) return;

        Story.SyncDeliveredMails(State, Data);
        State.TodayQueue = Scheduler.BuildDailyQueue(State, Data);
        State.CurrentCustomerIndex = 0;
        State.Phase = GamePhase.CustomerServe;
        EnterCurrentCustomer();
        NotifyChanged();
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
            NotifyChanged();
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
            if (ActiveDialogue is not null)
            {
                Narrative.RefreshChoices(ActiveDialogue, State, Data);
            }
            NotifyChanged();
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
            if (ActiveDialogue is not null)
            {
                Narrative.RefreshChoices(ActiveDialogue, State, Data);
            }
            NotifyChanged();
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
            if (ActiveDialogue is not null)
            {
                Narrative.RefreshChoices(ActiveDialogue, State, Data);
            }
            NotifyChanged();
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
            if (ActiveDialogue is not null)
            {
                Narrative.RefreshChoices(ActiveDialogue, State, Data);
            }
            NotifyChanged();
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
        Story.SyncDeliveredMails(State, Data);
        if (State.Phase == GamePhase.CustomerServe)
        {
            Scheduler.RefreshRemainingQueue(State, Data);
        }
        if (ActiveDialogue is not null)
        {
            Narrative.RefreshChoices(ActiveDialogue, State, Data);
        }
        NotifyChanged();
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
            if (!string.IsNullOrEmpty(itemName))
            {
                RaiseNotification($"已丢弃「{itemName}」。");
            }
            DrainAndNotifyPendingDeliveries();
            if (ActiveDialogue is not null)
            {
                Narrative.RefreshChoices(ActiveDialogue, State, Data);
            }
            NotifyChanged();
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
            if (!string.IsNullOrEmpty(itemName))
            {
                RaiseNotification($"已丢弃柜台上的「{itemName}」。");
            }
            if (ActiveDialogue is not null)
            {
                Narrative.RefreshChoices(ActiveDialogue, State, Data);
            }
            NotifyChanged();
        }
        return result;
    }

    public int TryDrainPendingDeliveries()
    {
        var count = DrainAndNotifyPendingDeliveries();
        if (count > 0)
        {
            Story.SyncDeliveredMails(State, Data);
            if (State.Phase == GamePhase.CustomerServe)
            {
                Scheduler.RefreshRemainingQueue(State, Data);
            }
            if (ActiveDialogue is not null)
            {
                Narrative.RefreshChoices(ActiveDialogue, State, Data);
            }
            NotifyChanged();
        }
        return count;
    }

    public CounterMatchStatus CheckCounterForCurrentVisit()
    {
        if (State.Phase != GamePhase.CustomerServe || State.CurrentVisit is null)
        {
            return CounterMatchStatus.NotSellingVisit;
        }

        var visit = State.CurrentVisit;
        if (visit.Kind != VisitKind.TradeBuyFromShop && visit.Kind != VisitKind.TradeBuyCategoryFromShop)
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

        if (visit.Kind == VisitKind.TradeBuyFromShop)
        {
            return string.Equals(item.Id, visit.RequestItemId, StringComparison.Ordinal)
                ? CounterMatchStatus.Matched
                : CounterMatchStatus.Mismatched;
        }

        if (visit.RequestCategory.HasValue && item.Category == visit.RequestCategory.Value)
        {
            return CounterMatchStatus.Matched;
        }

        return CounterMatchStatus.Mismatched;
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
        if (result.Success && !string.IsNullOrWhiteSpace(visit.SalesCounterFlag))
        {
            var notes = new List<string>();
            Story.OnRecurringTradeCompleted(visit, State, Data, notes);
            EmitNotifications(notes);
        }
        RaiseNotification(result.Message);
        if (result.Success)
        {
            CompleteCurrentVisit();
            NotifyChanged();
        }
        return result;
    }

    public ActionResult SellCounterItem()
    {
        if (State.Phase != GamePhase.CustomerServe || State.CurrentVisit is null)
        {
            return new ActionResult(false, "当前没有待接待的顾客。", ActionErrorCode.NoActiveVisit);
        }

        var visit = State.CurrentVisit;
        ActionResult result;
        switch (visit.Kind)
        {
            case VisitKind.TradeBuyFromShop when !string.IsNullOrWhiteSpace(visit.RequestItemId):
                result = Economy.SellCounterItem(State, Data, expectedItemId: visit.RequestItemId);
                if (result.Success && !string.IsNullOrWhiteSpace(visit.SalesCounterFlag))
                {
                    var notes = new List<string>();
                    Story.OnRecurringTradeCompleted(visit, State, Data, notes);
                    EmitNotifications(notes);
                }
                break;

            case VisitKind.TradeBuyCategoryFromShop when visit.RequestCategory.HasValue:
                result = Economy.SellCounterItem(State, Data, expectedCategory: visit.RequestCategory.Value);
                if (result.Success)
                {
                    var notes = new List<string>();
                    Story.OnRecurringTradeCompleted(visit, State, Data, notes);
                    EmitNotifications(notes);
                }
                break;

            default:
                return new ActionResult(false, "当前顾客并非来购买物品。", ActionErrorCode.InvalidVisitKind);
        }

        RaiseNotification(result.Message);
        if (result.Success)
        {
            DrainAndNotifyPendingDeliveries();
            CompleteCurrentVisit();
            NotifyChanged();
        }
        return result;
    }

    public ActionResult AcceptCurrentTrade(string selectedItemId)
    {
        if (State.CounterItem?.ItemId != selectedItemId)
        {
            if (State.CounterItem is not null)
                return new ActionResult(false, "柜台物品不符。", ActionErrorCode.CounterItemMismatch);
            Economy.DrainPendingDeliveries(State, Data);
            var item = State.WarehouseItems.FirstOrDefault(i => i.ItemId == selectedItemId);
            if (item is not null)
            {
                var moved = Economy.MoveWarehouseToCounter(State, item.InstanceId, Data);
                if (!moved.Success) return moved;
            }
            else
            {
                int pending = State.PendingDeliveryItemIds.FindIndex(id => id == selectedItemId);
                if (pending < 0) return new ActionResult(false, "库存中没有所需物品。", ActionErrorCode.UnknownItem);
                var (width, height) = Economy.GetItemFootprint(Data, selectedItemId);
                State.PendingDeliveryItemIds.RemoveAt(pending);
                State.CounterItem = new CounterItem { InstanceId = Economy.NextInstanceId(State), ItemId = selectedItemId, Width = width, Height = height };
            }
        }
        return AcceptCurrentTrade();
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
            VisitKind.TradeBuyFromShop or VisitKind.TradeBuyCategoryFromShop => SellCounterItem(),
            _ => new ActionResult(false, "当前访客处于对话环节。", ActionErrorCode.InvalidVisitKind)
        };
    }

    public void DeclineCurrentTrade()
    {
        if (State.Phase != GamePhase.CustomerServe || State.CurrentVisit is null) return;
        if (State.CurrentVisit.Kind == VisitKind.StoryDialogue) return;

        RaiseNotification($"婉拒了{State.CurrentVisit.DisplayName}。");
        CompleteCurrentVisit();
        NotifyChanged();
    }

    public void AdvanceDialogue()
    {
        if (State.Phase != GamePhase.CustomerServe || ActiveDialogue is null) return;

        var notes = new List<string>();
        bool staysOpen = Narrative.Advance(ActiveDialogue, State, Data, notes);
        EmitNotifications(notes);

        if (!staysOpen)
        {
            FinishDialogueVisit();
        }
        else
        {
            State.ActiveDialogueNodeId = ActiveDialogue.CurrentNode.Id;
        }
        NotifyChanged();
    }

    public void SelectDialogueChoice(int choiceIndex)
    {
        if (State.Phase != GamePhase.CustomerServe || ActiveDialogue is null) return;

        var notes = new List<string>();
        bool staysOpen = Narrative.SelectChoice(ActiveDialogue, choiceIndex, State, Data, notes);
        EmitNotifications(notes);

        if (!staysOpen)
        {
            FinishDialogueVisit();
        }
        else
        {
            State.ActiveDialogueNodeId = ActiveDialogue.CurrentNode.Id;
        }
        NotifyChanged();
    }

    public ActionResult StartCommission(string recipeId)
    {
        if (!CanManageInventory)
        {
            return new ActionResult(false, "当前阶段不能派发委托。", ActionErrorCode.InvalidPhase);
        }

        var result = Commissions.StartCommission(State, Data, recipeId);
        if (result.Success)
        {
            DrainAndNotifyPendingDeliveries();
            Story.SyncDeliveredMails(State, Data);
            if (State.Phase == GamePhase.CustomerServe)
            {
                Scheduler.RefreshRemainingQueue(State, Data);
            }
            if (ActiveDialogue is not null)
            {
                Narrative.RefreshChoices(ActiveDialogue, State, Data);
            }
        }
        RaiseNotification(result.Message);
        NotifyChanged();
        return result;
    }

    public ActionResult ClaimCommission(string commissionInstanceId)
    {
        if (!CanManageInventory)
        {
            return new ActionResult(false, "当前阶段不能领取委托。", ActionErrorCode.InvalidPhase);
        }

        var notes = new List<string>();
        var result = Commissions.ClaimCommission(State, Data, commissionInstanceId, notes);
        EmitNotifications(notes);
        if (result.Success)
        {
            Story.SyncDeliveredMails(State, Data);
            if (State.Phase == GamePhase.CustomerServe)
            {
                Scheduler.RefreshRemainingQueue(State, Data);
            }
            if (ActiveDialogue is not null)
            {
                Narrative.RefreshChoices(ActiveDialogue, State, Data);
            }
        }
        RaiseNotification(result.Message);
        NotifyChanged();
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
            NotifyChanged();
            return;
        }

        if (State.Day >= Data.Config.TotalDays)
        {
            State.Story.SonPerspective = Math.Max(State.Story.SonPerspective, 3);
            State.Phase = GamePhase.GoodEnding;
            NotifyChanged();
            return;
        }

        State.Day++;
        BeginMorning();
    }

    private void BeginMorning()
    {
        State.Phase = GamePhase.MorningBriefing;
        State.Story.TodayTopics.Clear();
        State.TodayQueue.Clear();
        State.CurrentCustomerIndex = 0;
        State.ActiveDialogueNodeId = null;
        State.ActiveVisitSnapshot = null;
        State.TodayLedger = new DailyLedger
        {
            Day = State.Day,
            StartingCash = State.Cash
        };

        DrainAndNotifyPendingDeliveries();

        var notes = new List<string>();
        var blocked = new List<ActiveCommission>();
        var delivered = Commissions.CollectDueCommissions(State, Data, notes, blocked);
        foreach (var itemLabel in delivered)
        {
            RaiseNotification($"委托成品已送达：{itemLabel}");
        }
        foreach (var pendingComm in blocked)
        {
            var recipe = Data.GetCommission(pendingComm.RecipeId);
            var outName = recipe is not null ? Data.GetItem(recipe.OutputItemId)?.Name ?? recipe.OutputItemId : pendingComm.RecipeId;
            RaiseNotification($"委托成品「{outName}」已完工，仓库腾出空位后可领取。");
        }

        Story.OnMorningStarted(State, Data, notes);
        EmitNotifications(notes);
        NotifyChanged();
    }

    private int DrainAndNotifyPendingDeliveries()
    {
        var arrived = Economy.DrainPendingDeliveries(State, Data);
        foreach (var item in arrived)
        {
            var name = Data.GetItem(item.ItemId)?.Name ?? item.ItemId;
            RaiseNotification($"暂存物品「{name}」已收入仓库。");
        }
        return arrived.Count;
    }

    private void EnterCurrentCustomer()
    {
        ActiveDialogue = null;
        State.ActiveDialogueNodeId = null;
        State.ActiveVisitSnapshot = null;

        var visit = State.CurrentVisit;
        if (visit is null)
        {
            EnterClosingSettlement();
            return;
        }

        if (visit.Kind == VisitKind.StoryDialogue && !string.IsNullOrWhiteSpace(visit.DialogueId))
        {
            // Refresh inherited context & route right when the customer steps up to the counter so
            // same-day earlier visits, OnComplete outcomes, or mid-day mail/paper reads are never stale.
            if (!string.IsNullOrWhiteSpace(visit.ScheduledEventId))
            {
                var scheduledEvt = Data.GetScheduledVisit(visit.ScheduledEventId);
                if (scheduledEvt is not null)
                {
                    var liveInherited = Story.BuildInheritedContext(scheduledEvt, State, Data);
                    foreach (var (k, v) in liveInherited)
                    {
                        visit.InheritedVars[k] = v;
                    }
                    var (resolvedDialogueId, resolvedEntryNodeId) =
                        Story.ResolveVisitDialogue(scheduledEvt, State, Data, visit.InheritedVars);
                    if (!string.IsNullOrWhiteSpace(resolvedDialogueId) &&
                        Data.Dialogues.ContainsKey(resolvedDialogueId))
                    {
                        visit.DialogueId = resolvedDialogueId;
                        visit.EntryNodeId = resolvedEntryNodeId;
                    }
                }
            }

            State.ActiveVisitSnapshot = Story.CaptureVisitSnapshot(visit, State);
            var notes = new List<string>();
            ActiveDialogue = Narrative.StartDialogue(
                visit.DialogueId,
                State,
                Data,
                notes,
                entryNodeOverride: visit.EntryNodeId,
                inheritedVars: visit.InheritedVars);
            EmitNotifications(notes);

            if (ActiveDialogue is null)
            {
                FinishDialogueVisit();
            }
            else
            {
                State.ActiveDialogueNodeId = ActiveDialogue.CurrentNode.Id;
            }
        }
    }

    private void FinishDialogueVisit()
    {
        ActiveDialogue = null;
        State.ActiveDialogueNodeId = null;

        var visit = State.CurrentVisit;
        var snapshot = State.ActiveVisitSnapshot;
        State.ActiveVisitSnapshot = null;

        if (visit is not null)
        {
            var notes = new List<string>();
            Story.CompleteStoryVisit(visit, snapshot, State, Data, notes);
            EmitNotifications(notes);
        }

        CompleteCurrentVisit();
    }

    private void CompleteCurrentVisit()
    {
        bool closingScene = State.CurrentVisit?.ScheduledEventId is { } id && Data.GetScheduledVisit(id)?.AtClosing == true;
        if (State.CurrentVisit is not null)
        {
            State.CurrentVisit.Resolved = true;
            if (!closingScene) State.TodayLedger.CustomersServed++;
        }

        if (State.Phase == GamePhase.CustomerServe)
        {
            Story.SyncDeliveredMails(State, Data);
            if (!closingScene) Scheduler.RefreshRemainingQueue(State, Data);
        }

        State.CurrentCustomerIndex++;
        if (!closingScene && State.CurrentCustomerIndex == State.TodayQueue.Count &&
            Story.PlanClosingVisit(State, Data) is { } plan)
        {
            var visit = CustomerScheduler.CreateStoryVisit(plan, State.TodayQueue.Count + 1);
            visit.VisitId = $"d{State.Day}_closing";
            State.TodayQueue.Add(visit);
        }
        if (State.CurrentCustomerIndex >= State.TodayQueue.Count)
        {
            EnterClosingSettlement();
        }
        else
        {
            EnterCurrentCustomer();
        }
    }

    private void EnterClosingSettlement()
    {
        ActiveDialogue = null;
        State.ActiveDialogueNodeId = null;
        State.ActiveVisitSnapshot = null;
        State.Phase = GamePhase.ClosingSettlement;
        Economy.ApplyClosingSettlement(State, Data);

        var notes = new List<string>();
        Story.OnClosingSettlement(State, Data, notes);
        EmitNotifications(notes);
    }

    public EndingSummary GetEndingSummary()
    {
        var salesCount = State.Story.GetFlag("sq4_toy_sales");
        return new EndingSummary(
            Day: State.Day,
            Phase: State.Phase,
            FinalCash: State.Cash,
            InventorySellValue: Economy.GetInventorySellValue(State, Data),
            TotalTrades: State.LedgerHistory.Sum(l => l.TradesCompleted),
            SonPerspective: State.Story.SonPerspective,
            NeighborHelpCount: State.Story.NeighborHelpCount,
            Sq1Completed: State.Story.HasFlag("sq1_completed"),
            Sq2Completed: State.Story.HasFlag("sq2_got_radio"),
            Sq3Resolved: State.Story.HasFlag("sq3_simin_ended") || State.Story.HasFlag("sq3_essay_received"),
            Sq3Helped: State.Story.HasFlag("sq3_candy_gift"),
            Sq4SalesCount: salesCount,
            Sq4MilestoneReached: State.Story.HasFlag("sq4_completed") || State.Story.HasFlag("sq4_milestone_3") || salesCount >= 3,
            Sq5ChatCount: State.Story.GetFlag("sq5_chats"));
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

    private void EmitNotifications(List<string> notes)
    {
        foreach (var note in notes)
        {
            RaiseNotification(note);
        }
    }

    private void RaiseNotification(string message)
    {
        if (string.IsNullOrWhiteSpace(message)) return;
        RecentNotifications.Add(message);
        if (RecentNotifications.Count > 30)
        {
            RecentNotifications.RemoveAt(0);
        }
        NotificationRaised?.Invoke(message);
    }

    private void NotifyChanged() => StateChanged?.Invoke();
}
