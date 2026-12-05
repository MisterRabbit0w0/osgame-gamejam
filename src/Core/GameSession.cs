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
    Milestone,
    CounterItemStolen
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
    public InventoryEncounterDirector Director => Scheduler.Director;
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
        Director.ClearTraceHistory();
        BeginMorning();
    }

    public void LoadState(GameState loaded)
    {
        ArgumentNullException.ThrowIfNull(loaded);
        State = loaded;
        State.EnsureNormalized();
        if (State.TodaySettlementApplied &&
            State.LedgerHistory.Count > 0 &&
            State.LedgerHistory[^1] is not null &&
            State.LedgerHistory[^1].Day == State.Day)
        {
            State.LedgerHistory[^1] = State.TodayLedger;
        }
        var dirCfg = Data.Config.EncounterDirector ?? new EncounterDirectorConfig();
        State.Director.EnsureNormalized(dirCfg.MinAdaptationFactor, dirCfg.MaxAdaptationFactor);
        Director.ClearTraceHistory();
        ActiveDialogue = null;

        if (State.CurrentVisit is not null)
        {
            State.CurrentVisit.Hydrate(Data, State.Day);
        }

        var notes = new List<SessionNotification>();
        bool alreadyCommitted = false;

        if (State.Phase is GamePhase.MorningBriefing or GamePhase.CustomerServe)
        {
            EnsureDailyQuotas();
        }

        if (State.Phase is GamePhase.MorningBriefing or GamePhase.CustomerServe or GamePhase.ClosingSettlement or GamePhase.AfterHours)
        {
            if (State.CurrentVisit is { Kind: VisitKind.StoryDialogue, DialogueId: not null } visit)
            {
                ActiveDialogue = Narrative.ResumeDialogue(
                    visit.DialogueId,
                    State.ActiveDialogueNodeId,
                    State,
                    Data,
                    visit.EntryNodeId);
                if (ActiveDialogue is null)
                {
                    alreadyCommitted = CompleteCurrentVisit(notes);
                }
                else
                {
                    State.ActiveDialogueNodeId = ActiveDialogue.CurrentNode.Id;
                }
            }
            else if (State.CurrentVisit is { Kind: VisitKind.TradeSellToShop or VisitKind.TradeBuyFromShop } tradeVisit &&
                     tradeVisit.TradeOutcome != TradeVisitOutcome.Pending &&
                     !tradeVisit.IsInPostTradeDialogue)
            {
                alreadyCommitted = CompleteCurrentVisit(notes);
            }
            else if (State.CurrentVisit is null && State.Phase is GamePhase.CustomerServe or GamePhase.AfterHours)
            {
                alreadyCommitted = EnterCurrentTimeSlot(notes);
            }
        }

        if (!alreadyCommitted)
        {
            CommitMutation(notes, drainPending: false, changes: SessionChangeKind.All);
        }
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
        if (State.Phase != GamePhase.MorningBriefing || State.CurrentVisit is not null || ActiveDialogue is not null)
        {
            return;
        }

        var notes = new List<SessionNotification>();
        var (forenoonQuota, afternoonQuota) = Data.Config.GetPeriodQuotasForDay(State.Day);
        State.ForenoonQuota = forenoonQuota;
        State.AfternoonQuota = afternoonQuota;
        State.DayQuota = forenoonQuota + afternoonQuota;
        State.ForenoonServed = 0;
        State.AfternoonServed = 0;
        SyncStoryProgress(notes);

        State.Period = DayPeriod.Morning;
        State.Moment = PhaseMoment.After;
        bool alreadyCommitted = EnterCurrentTimeSlot(notes);
        if (!alreadyCommitted)
        {
            CommitMutation(notes, changes: SessionChangeKind.Phase | SessionChangeKind.Customer | SessionChangeKind.Dialogue);
        }
    }

    public bool CanManageInventory =>
        State.Phase is GamePhase.MorningBriefing or GamePhase.CustomerServe;

    public bool IsAwaitingOpenShop =>
        State.Phase == GamePhase.MorningBriefing &&
        State.Period == DayPeriod.Morning &&
        State.Moment == PhaseMoment.During &&
        State.CurrentVisit is null &&
        ActiveDialogue is null;

    public bool IsAwaitingCloseShop =>
        State.Phase == GamePhase.CustomerServe &&
        State.Period == DayPeriod.Closing &&
        State.Moment == PhaseMoment.Before &&
        State.CurrentVisit is null &&
        ActiveDialogue is null;

    public bool IsAwaitingEndDay =>
        State.Phase == GamePhase.AfterHours &&
        State.Period == DayPeriod.Night &&
        State.Moment == PhaseMoment.After &&
        State.CurrentVisit is null &&
        ActiveDialogue is null;

    public bool IsInPostTradeDialogue =>
        State.Phase == GamePhase.CustomerServe &&
        State.CurrentVisit is { IsInPostTradeDialogue: true };

    public void CloseShopForToday()
    {
        if (!IsAwaitingCloseShop)
        {
            return;
        }

        var notes = new List<SessionNotification>();
        SyncStoryProgress(notes);

        State.Period = DayPeriod.Closing;
        State.Moment = PhaseMoment.During;
        bool alreadyCommitted = EnterCurrentTimeSlot(notes);
        if (!alreadyCommitted)
        {
            CommitMutation(
                notes,
                changes: SessionChangeKind.Phase | SessionChangeKind.Economy | SessionChangeKind.Customer | SessionChangeKind.Dialogue);
        }
    }

    public List<string> GetCounterItemNames()
    {
        return Economy
            .GetCounterItemIds(State, Data)
            .Select(id => Data.GetItem(id)?.Name ?? id)
            .ToList();
    }

    public static string FormatItemNameSummary(IReadOnlyList<string> itemNames, bool wrapQuotes = true)
    {
        var grouped = new List<(string Name, int Count)>();
        var indexByName = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var raw in itemNames)
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            if (indexByName.TryGetValue(raw, out int idx))
            {
                grouped[idx] = (grouped[idx].Name, grouped[idx].Count + 1);
            }
            else
            {
                indexByName[raw] = grouped.Count;
                grouped.Add((raw, 1));
            }
        }

        return string.Join(
            "、",
            grouped.Select(g =>
            {
                var label = g.Count > 1 ? $"{g.Name} ×{g.Count}" : g.Name;
                return wrapQuotes ? $"「{label}」" : label;
            }));
    }

    public void EndDay()
    {
        if (!IsAwaitingEndDay)
        {
            return;
        }

        State.CurrentVisit = null;
        ActiveDialogue = null;
        State.ActiveDialogueNodeId = null;
        SyncTodayEndingCash();

        var stealNotes = new List<SessionNotification>();
        var stolenNames = StealCounterItemsForNight(stealNotes);
        var stealChange = stolenNames.Count > 0 ? SessionChangeKind.Inventory : SessionChangeKind.None;

        if (State.Cash < Data.Config.BankruptcyThreshold)
        {
            State.Phase = GamePhase.Bankruptcy;
            CommitMutation(stealNotes, changes: SessionChangeKind.Phase | SessionChangeKind.Economy | stealChange);
            return;
        }

        if (State.Day >= Data.Config.TotalDays)
        {
            State.Story.SonPerspective = Math.Max(State.Story.SonPerspective, 3);
            State.Phase = GamePhase.GoodEnding;
            CommitMutation(stealNotes, changes: SessionChangeKind.Phase | stealChange);
            return;
        }

        State.Day++;
        BeginMorning(stolenNames, stealNotes);
    }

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
        if (existing is not null && GuardActiveDialogueTakeItemDiscard(existing.ItemId) is { } blocked)
        {
            return blocked;
        }
        var itemName = existing is not null ? Data.GetItem(existing.ItemId)?.Name ?? existing.ItemId : null;
        bool hadPendingOverflow = HasPendingStorageOverflow();

        var result = Economy.DiscardWarehouseItem(State, instanceId);
        if (result.Success)
        {
            if (hadPendingOverflow)
            {
                Director.OnOverflowStress(State, Data);
            }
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
        if (existing is not null && GuardActiveDialogueTakeItemDiscard(existing.ItemId) is { } blocked)
        {
            return blocked;
        }
        var itemName = existing is not null ? Data.GetItem(existing.ItemId)?.Name ?? existing.ItemId : null;
        bool hadPendingOverflow = HasPendingStorageOverflow();

        var result = Economy.DiscardCounterItem(State);
        if (result.Success)
        {
            if (hadPendingOverflow)
            {
                Director.OnOverflowStress(State, Data);
            }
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

    public bool CanDiscardOwnedEntry(string storageKey)
    {
        if (!CanManageInventory || string.IsNullOrWhiteSpace(storageKey))
        {
            return false;
        }

        if (storageKey.StartsWith("memorial:", StringComparison.Ordinal) ||
            storageKey.StartsWith("offer:", StringComparison.Ordinal) ||
            storageKey.StartsWith("story_offer:", StringComparison.Ordinal))
        {
            return false;
        }

        if (State.CounterItem is { } counter &&
            string.Equals(counter.InstanceId, storageKey, StringComparison.Ordinal))
        {
            return !Economy.IsMemorialStorageItem(Data, counter.ItemId) &&
                   GuardActiveDialogueTakeItemDiscard(counter.ItemId) is null;
        }

        if (Economy.GetWarehouseItem(State, storageKey) is { } warehouseItem)
        {
            return !Economy.IsMemorialStorageItem(Data, warehouseItem.ItemId) &&
                   GuardActiveDialogueTakeItemDiscard(warehouseItem.ItemId) is null;
        }

        if (TryParsePendingKey(storageKey, out var pendingItemId, out int pendingOrdinal))
        {
            int matches = State.PendingDeliveryItemIds.Count(id =>
                string.Equals(id, pendingItemId, StringComparison.Ordinal));
            return pendingOrdinal < matches &&
                   !Economy.IsMemorialStorageItem(Data, pendingItemId) &&
                   GuardActiveDialogueTakeItemDiscard(pendingItemId) is null;
        }

        return false;
    }

    public ActionResult DiscardOwnedEntry(string storageKey)
    {
        if (!CanManageInventory)
        {
            return new ActionResult(false, "当前阶段不能销毁物品。", ActionErrorCode.InvalidPhase);
        }

        if (string.IsNullOrWhiteSpace(storageKey))
        {
            return new ActionResult(false, "未找到该物品。", ActionErrorCode.ItemNotFound);
        }

        if (storageKey.StartsWith("memorial:", StringComparison.Ordinal) ||
            storageKey.StartsWith("offer:", StringComparison.Ordinal) ||
            storageKey.StartsWith("story_offer:", StringComparison.Ordinal))
        {
            return new ActionResult(false, "该物品不能销毁。", ActionErrorCode.ItemNotTradable);
        }

        if (State.CounterItem is not null &&
            string.Equals(State.CounterItem.InstanceId, storageKey, StringComparison.Ordinal))
        {
            if (Economy.IsMemorialStorageItem(Data, State.CounterItem.ItemId))
            {
                return new ActionResult(false, "留念物不能销毁。", ActionErrorCode.ItemNotTradable);
            }
            return DiscardCounterItem();
        }

        var warehouseItem = Economy.GetWarehouseItem(State, storageKey);
        if (warehouseItem is not null)
        {
            if (Economy.IsMemorialStorageItem(Data, warehouseItem.ItemId))
            {
                return new ActionResult(false, "留念物不能销毁。", ActionErrorCode.ItemNotTradable);
            }
            return DiscardWarehouseItem(warehouseItem.InstanceId);
        }

        if (TryParsePendingKey(storageKey, out var pendingItemId, out int pendingOrdinal))
        {
            if (Economy.IsMemorialStorageItem(Data, pendingItemId))
            {
                return new ActionResult(false, "留念物不能销毁。", ActionErrorCode.ItemNotTradable);
            }
            if (GuardActiveDialogueTakeItemDiscard(pendingItemId) is { } blocked)
            {
                return blocked;
            }

            bool hadPendingOverflow = HasPendingStorageOverflow();
            var pendingName = Data.GetItem(pendingItemId)?.Name ?? pendingItemId;
            var res = Economy.DiscardPendingDeliveryItem(State, pendingItemId, pendingOrdinal);
            if (res.Success)
            {
                if (hadPendingOverflow)
                {
                    Director.OnOverflowStress(State, Data);
                }
                var notes = new List<SessionNotification>
                {
                    new(SessionNotificationKind.ItemDiscarded, $"已丢弃「{pendingName}」。")
                };
                CommitMutation(notes, drainPending: true, changes: SessionChangeKind.Inventory);
            }
            return res;
        }

        return new ActionResult(false, "未找到该物品。", ActionErrorCode.ItemNotFound);
    }

    public ActionResult DiscardItemById(string itemId)
    {
        if (!CanManageInventory)
        {
            return new ActionResult(false, "当前阶段不能销毁物品。", ActionErrorCode.InvalidPhase);
        }

        if (string.IsNullOrWhiteSpace(itemId))
        {
            return new ActionResult(false, "物品编号为空。", ActionErrorCode.UnknownItem);
        }

        if (Economy.IsMemorialStorageItem(Data, itemId))
        {
            return new ActionResult(false, "留念物不能销毁。", ActionErrorCode.ItemNotTradable);
        }

        // 1. Prefer unplaced PendingDeliveryItemIds first to immediately resolve overflow ("待整理").
        int unplacedOrdinal = -1;
        int lastPendingOrdinal = -1;
        int ordinal = 0;
        for (int i = 0; i < State.PendingDeliveryItemIds.Count; i++)
        {
            if (!string.Equals(State.PendingDeliveryItemIds[i], itemId, StringComparison.Ordinal))
            {
                continue;
            }

            string key = $"pending:{itemId}#{ordinal}";
            bool isPlaced = State.StoragePlacements is not null && State.StoragePlacements.ContainsKey(key);
            if (!isPlaced)
            {
                unplacedOrdinal = ordinal;
            }
            lastPendingOrdinal = ordinal;
            ordinal++;
        }

        if (unplacedOrdinal >= 0)
        {
            return DiscardOwnedEntry($"pending:{itemId}#{unplacedOrdinal}");
        }

        if (lastPendingOrdinal >= 0)
        {
            return DiscardOwnedEntry($"pending:{itemId}#{lastPendingOrdinal}");
        }

        // 2. Otherwise discard a warehouse copy (prefer unplaced in StoragePlacements), then CounterItem.
        var unplacedWarehouse = State.WarehouseItems.LastOrDefault(w =>
            string.Equals(w.ItemId, itemId, StringComparison.Ordinal) &&
            (State.StoragePlacements is null || !State.StoragePlacements.ContainsKey(w.InstanceId)));
        var warehouseMatch = unplacedWarehouse ?? State.WarehouseItems.LastOrDefault(w =>
            string.Equals(w.ItemId, itemId, StringComparison.Ordinal));
        if (warehouseMatch is not null)
        {
            return DiscardWarehouseItem(warehouseMatch.InstanceId);
        }

        if (State.CounterItem is not null &&
            string.Equals(State.CounterItem.ItemId, itemId, StringComparison.Ordinal))
        {
            return DiscardCounterItem();
        }

        return new ActionResult(false, "未找到该物品。", ActionErrorCode.ItemNotFound);
    }

    private static bool TryParsePendingKey(string storageKey, out string itemId, out int ordinal)
    {
        itemId = string.Empty;
        ordinal = -1;
        const string prefix = "pending:";
        if (!storageKey.StartsWith(prefix, StringComparison.Ordinal))
        {
            return false;
        }

        int hashIdx = storageKey.LastIndexOf('#');
        if (hashIdx <= prefix.Length || hashIdx >= storageKey.Length - 1)
        {
            return false;
        }

        if (!int.TryParse(storageKey.AsSpan(hashIdx + 1), out int parsed) || parsed < 0)
        {
            return false;
        }

        itemId = storageKey[prefix.Length..hashIdx];
        ordinal = parsed;
        return !string.IsNullOrWhiteSpace(itemId);
    }

    private bool HasPendingStorageOverflow() =>
        State.PendingDeliveryItemIds.Count > 0 &&
        (State.StoragePlacements is null ||
         State.StoragePlacements.Count == 0 ||
         StorageLayout.AnalyzeCapacity(State, Data.GetItem).HasOverflow);

    private ActionResult? GuardActiveDialogueTakeItemDiscard(string itemId)
    {
        int requiredCount = GetActiveDialogueRequiredTakeCount(itemId);
        if (requiredCount <= 0)
        {
            return null;
        }

        int currentOwned = Economy.GetItemCount(
            State,
            itemId,
            includeCounter: true,
            includePending: true,
            includeMemorials: false);
        if (currentOwned - 1 < requiredCount)
        {
            var name = Data.GetItem(itemId)?.Name ?? itemId;
            return new ActionResult(
                false,
                $"当前对话需交付「{name}」，暂不能丢弃。",
                ActionErrorCode.ItemNotTradable);
        }

        return null;
    }

    private int GetActiveDialogueRequiredTakeCount(string itemId)
    {
        if (ActiveDialogue is null || string.IsNullOrWhiteSpace(itemId))
        {
            return 0;
        }

        var graph = ActiveDialogue.Graph;
        if (graph.Nodes.Count == 0)
        {
            return 0;
        }

        int maxRequired = 0;
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var queue = new Queue<(DialogueNodeDef Node, bool IsStart)>();
        queue.Enqueue((ActiveDialogue.CurrentNode, true));
        visited.Add(ActiveDialogue.CurrentNode.Id);

        while (queue.Count > 0)
        {
            var (node, isStart) = queue.Dequeue();

            // OnEnterActions on CurrentNode already executed on entry; only guard downstream OnEnterActions.
            if (!isStart)
            {
                int enterNeed = 0;
                foreach (var act in node.OnEnterActions)
                {
                    if (act.Type == DialogueActionType.TakePlayerItem &&
                        string.Equals(act.Target, itemId, StringComparison.Ordinal))
                    {
                        enterNeed += Math.Max(1, act.Amount);
                    }
                }
                if (enterNeed > maxRequired)
                {
                    maxRequired = enterNeed;
                }
            }

            foreach (var choice in node.Choices)
            {
                int choiceNeed = 0;
                foreach (var act in choice.Actions)
                {
                    if (act.Type == DialogueActionType.TakePlayerItem &&
                        string.Equals(act.Target, itemId, StringComparison.Ordinal))
                    {
                        choiceNeed += Math.Max(1, act.Amount);
                    }
                }
                if (choiceNeed > maxRequired)
                {
                    maxRequired = choiceNeed;
                }

                EnqueueIfPresent(choice.NextNodeId);
            }

            foreach (var branch in node.Branches)
            {
                EnqueueIfPresent(branch.NextNodeId);
            }

            EnqueueIfPresent(node.NextNodeId);
        }

        return maxRequired;

        void EnqueueIfPresent(string? nextId)
        {
            if (!string.IsNullOrWhiteSpace(nextId) &&
                visited.Add(nextId) &&
                graph.Nodes.TryGetValue(nextId, out var nextNode))
            {
                queue.Enqueue((nextNode, false));
            }
        }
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
        if (visit.Kind != VisitKind.TradeBuyFromShop || visit.TradeOutcome != TradeVisitOutcome.Pending)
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
        if (visit.Kind != VisitKind.TradeSellToShop ||
            visit.TradeOutcome != TradeVisitOutcome.Pending ||
            string.IsNullOrWhiteSpace(visit.OfferItemId))
        {
            return new ActionResult(false, "当前顾客并非来出售物品。", ActionErrorCode.InvalidVisitKind);
        }

        string offerKey = "offer:" + visit.VisitId;
        StoragePlacement? offerPlace = null;
        if (State.StoragePlacements is not null &&
            State.StoragePlacements.TryGetValue(offerKey, out var existingOfferPlace) &&
            existingOfferPlace is not null &&
            string.Equals(existingOfferPlace.Area, "counter", StringComparison.Ordinal))
        {
            offerPlace = existingOfferPlace.Copy();
        }

        var result = Economy.BuyFromCustomer(State, Data, visit.OfferItemId);
        if (!result.Success)
        {
            RaiseNotification(new SessionNotification(SessionNotificationKind.Warning, result.Message));
            return result;
        }

        if (State.CounterItem is not null && offerPlace is not null)
        {
            State.StoragePlacements ??= new Dictionary<string, StoragePlacement>(StringComparer.Ordinal);
            State.StoragePlacements.Remove(offerKey);
            State.StoragePlacements[State.CounterItem.InstanceId] = offerPlace;
        }

        Director.OnOrdinaryTradeAccepted(State, Data);

        var notes = new List<SessionNotification>
        {
            new(SessionNotificationKind.TradeBought, result.Message)
        };
        EnterPostTradeDialogue(
            visit,
            TradeVisitOutcome.AcceptedSellToShop,
            notes,
            drainPending: false,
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
        if (visit.Kind != VisitKind.TradeBuyFromShop ||
            visit.TradeOutcome != TradeVisitOutcome.Pending ||
            string.IsNullOrWhiteSpace(visit.RequestItemId))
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

        Director.OnOrdinaryTradeAccepted(State, Data);

        var notes = new List<SessionNotification>
        {
            new(SessionNotificationKind.TradeSold, result.Message)
        };
        EnterPostTradeDialogue(
            visit,
            TradeVisitOutcome.AcceptedBuyFromShop,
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
        if (visit.Kind != VisitKind.TradeBuyFromShop ||
            visit.TradeOutcome != TradeVisitOutcome.Pending ||
            string.IsNullOrWhiteSpace(visit.RequestItemId))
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
            .Select(w => w.Copy())
            .ToList();
        var snapshotCounter = State.CounterItem?.Copy();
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
            bool IsOnCounter(string key) =>
                State.StoragePlacements is not null &&
                State.StoragePlacements.TryGetValue(key, out var place) &&
                place is not null &&
                string.Equals(place.Area, "counter", StringComparison.Ordinal);

            // 1. Prefer a warehouse instance physically placed on the counter.
            var counterWarehouseMatch = State.WarehouseItems.FirstOrDefault(w =>
                string.Equals(w.ItemId, selectedItemId, StringComparison.Ordinal) &&
                IsOnCounter(w.InstanceId));

            // 2. Next prefer a pending-delivery instance physically placed on the counter
            //    (e.g., bought while 6x5 cabinet was full and visually staged on the 3x3 counter).
            int counterPendingListIdx = -1;
            int counterPendingOrdinal = -1;
            if (counterWarehouseMatch is null && State.PendingDeliveryItemIds.Count > 0)
            {
                int ordinal = 0;
                for (int i = 0; i < State.PendingDeliveryItemIds.Count; i++)
                {
                    if (!string.Equals(State.PendingDeliveryItemIds[i], selectedItemId, StringComparison.Ordinal))
                    {
                        continue;
                    }
                    if (IsOnCounter($"pending:{selectedItemId}#{ordinal}"))
                    {
                        counterPendingListIdx = i;
                        counterPendingOrdinal = ordinal;
                        break;
                    }
                    ordinal++;
                }
            }

            if (counterWarehouseMatch is not null)
            {
                var moved = Economy.MoveWarehouseToCounter(State, counterWarehouseMatch.InstanceId, Data);
                if (!moved.Success)
                {
                    RollbackStaging();
                    RaiseNotification(new SessionNotification(SessionNotificationKind.Warning, moved.Message));
                    return moved;
                }
            }
            else if (counterPendingListIdx >= 0)
            {
                var (width, height) = Economy.GetItemFootprint(Data, selectedItemId);
                State.PendingDeliveryItemIds.RemoveAt(counterPendingListIdx);
                EconomySystem.RemoveAndShiftPendingPlacement(State.StoragePlacements, selectedItemId, counterPendingOrdinal);
                State.CounterItem = new CounterItem
                {
                    InstanceId = Economy.NextInstanceId(State),
                    ItemId = selectedItemId,
                    Width = width,
                    Height = height,
                    AcquiredDay = Math.Max(1, State.Day)
                };
            }
            else if (State.WarehouseItems.FirstOrDefault(w =>
                         string.Equals(w.ItemId, selectedItemId, StringComparison.Ordinal)) is { } warehouseMatch)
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

                int pendingOrdinal = 0;
                for (int i = 0; i < pendingIdx; i++)
                {
                    if (string.Equals(State.PendingDeliveryItemIds[i], selectedItemId, StringComparison.Ordinal))
                    {
                        pendingOrdinal++;
                    }
                }

                var (width, height) = Economy.GetItemFootprint(Data, selectedItemId);
                State.PendingDeliveryItemIds.RemoveAt(pendingIdx);
                EconomySystem.RemoveAndShiftPendingPlacement(State.StoragePlacements, selectedItemId, pendingOrdinal);
                State.CounterItem = new CounterItem
                {
                    InstanceId = Economy.NextInstanceId(State),
                    ItemId = selectedItemId,
                    Width = width,
                    Height = height,
                    AcquiredDay = Math.Max(1, State.Day)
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
        if (State.CurrentVisit.TradeOutcome != TradeVisitOutcome.Pending)
        {
            return new ActionResult(false, "当前访客处于对话环节。", ActionErrorCode.InvalidVisitKind);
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
        if (State.CurrentVisit.TradeOutcome != TradeVisitOutcome.Pending) return;

        var visit = State.CurrentVisit;
        Director.OnOrdinaryTradeDeclined(State, Data, visit);
        var displayName = !string.IsNullOrWhiteSpace(visit.DisplayName)
            ? visit.DisplayName
            : Data.GetCustomer(visit.CustomerId)?.Name ?? "顾客";
        var notes = new List<SessionNotification>
        {
            new(SessionNotificationKind.TradeDeclined, $"婉拒了{displayName}。")
        };
        var outcome = visit.Kind == VisitKind.TradeSellToShop
            ? TradeVisitOutcome.DeclinedSellToShop
            : TradeVisitOutcome.DeclinedBuyFromShop;
        EnterPostTradeDialogue(
            visit,
            outcome,
            notes,
            drainPending: false,
            changes: SessionChangeKind.Customer | SessionChangeKind.Phase | SessionChangeKind.Dialogue);
    }

    public void AdvancePostTradeDialogue()
    {
        if (State.Phase != GamePhase.CustomerServe || State.CurrentVisit is not { IsInPostTradeDialogue: true } visit)
        {
            return;
        }

        if (visit.HasMorePostTradeLines)
        {
            visit.PostTradeLineIndex++;
            CommitMutation(changes: SessionChangeKind.Customer | SessionChangeKind.Dialogue);
            return;
        }

        var notes = new List<SessionNotification>();
        bool alreadyCommitted = CompleteCurrentVisit(notes);
        if (!alreadyCommitted)
        {
            CommitMutation(
                notes,
                drainPending: true,
                changes: SessionChangeKind.Customer | SessionChangeKind.Phase | SessionChangeKind.Dialogue | SessionChangeKind.Inventory);
        }
    }

    public void AdvanceDialogue()
    {
        if (State.Phase is GamePhase.Title or GamePhase.Bankruptcy or GamePhase.GoodEnding)
        {
            return;
        }

        if (ActiveDialogue is null)
        {
            if (IsInPostTradeDialogue)
            {
                AdvancePostTradeDialogue();
            }
            return;
        }

        var notes = new List<SessionNotification>();
        bool staysOpen = Narrative.Advance(ActiveDialogue, State, Data, notes);
        bool alreadyCommitted = false;

        if (!staysOpen)
        {
            alreadyCommitted = FinishDialogueVisit(notes);
        }
        else
        {
            State.ActiveDialogueNodeId = ActiveDialogue.CurrentNode.Id;
        }

        if (!alreadyCommitted)
        {
            CommitMutation(notes, drainPending: true, changes: SessionChangeKind.All);
        }
    }

    public void SelectDialogueChoice(int choiceIndex)
    {
        if (ActiveDialogue is null || State.Phase is GamePhase.Title or GamePhase.Bankruptcy or GamePhase.GoodEnding)
        {
            return;
        }

        var notes = new List<SessionNotification>();
        bool staysOpen = Narrative.SelectChoice(ActiveDialogue, choiceIndex, State, Data, notes);
        bool alreadyCommitted = false;

        if (!staysOpen)
        {
            alreadyCommitted = FinishDialogueVisit(notes);
        }
        else
        {
            State.ActiveDialogueNodeId = ActiveDialogue.CurrentNode.Id;
        }

        if (!alreadyCommitted)
        {
            CommitMutation(notes, drainPending: true, changes: SessionChangeKind.All);
        }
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
        if (State.Period == DayPeriod.Closing &&
            State.Moment == PhaseMoment.During &&
            (State.CurrentVisit is not null || ActiveDialogue is not null))
        {
            return;
        }

        State.CurrentVisit = null;
        ActiveDialogue = null;
        State.ActiveDialogueNodeId = null;

        if (State.Cash < Data.Config.BankruptcyThreshold)
        {
            State.Phase = GamePhase.Bankruptcy;
            CommitMutation(changes: SessionChangeKind.Phase | SessionChangeKind.Economy);
            return;
        }

        var notes = new List<SessionNotification>();
        State.Period = DayPeriod.Closing;
        State.Moment = PhaseMoment.After;
        State.Phase = GamePhase.AfterHours;

        bool alreadyCommitted = EnterCurrentTimeSlot(notes);
        if (!alreadyCommitted)
        {
            CommitMutation(notes, changes: SessionChangeKind.All);
        }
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

    private List<string> StealCounterItemsForNight(List<SessionNotification> notes)
    {
        var stolenIds = Economy.RemoveAllCounterItems(State, Data);
        if (stolenIds.Count == 0)
        {
            return new List<string>();
        }

        var stolenNames = stolenIds
            .Select(id => Data.GetItem(id)?.Name ?? id)
            .ToList();
        var summary = FormatItemNameSummary(stolenNames, wrapQuotes: true);
        notes.Add(new SessionNotification(
            SessionNotificationKind.CounterItemStolen,
            $"柜台未收，{summary}夜里被狗偷走了。"));
        return stolenNames;
    }

    private void BeginMorning(
        List<string>? overnightStolenItems = null,
        List<SessionNotification>? carryNotes = null)
    {
        State.Period = DayPeriod.Morning;
        State.Moment = PhaseMoment.Before;
        State.Phase = GamePhase.MorningBriefing;
        State.Story.TodayTopics.Clear();
        var (forenoonQuota, afternoonQuota) = Data.Config.GetPeriodQuotasForDay(State.Day);
        State.ForenoonQuota = forenoonQuota;
        State.AfternoonQuota = afternoonQuota;
        State.DayQuota = forenoonQuota + afternoonQuota;
        State.ResetDailyVisitorTracking();
        State.TodayLedger = new DailyLedger
        {
            Day = State.Day,
            StartingCash = State.Cash
        };

        var notes = new List<SessionNotification>();
        if (overnightStolenItems is { Count: > 0 })
        {
            State.TodayLedger.StolenCounterItems.AddRange(overnightStolenItems);
        }
        if (carryNotes is { Count: > 0 })
        {
            notes.AddRange(carryNotes);
        }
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
        if (blocked.Count > 0 || HasPendingStorageOverflow())
        {
            Director.OnOverflowStress(State, Data);
        }
        Director.PruneDailyTracking(State, Data);

        SyncStoryProgress(notes);
        EnterCurrentTimeSlot(notes);
        CommitMutation(notes, drainPending: false, changes: SessionChangeKind.All);
    }

    private void EnsureDailyQuotas()
    {
        if (State.DayQuota <= 0)
        {
            var (forenoon, afternoon) = Data.Config.GetPeriodQuotasForDay(State.Day);
            State.ForenoonQuota = forenoon;
            State.AfternoonQuota = afternoon;
            State.DayQuota = forenoon + afternoon;
        }
        else if (State.ForenoonQuota + State.AfternoonQuota != State.DayQuota)
        {
            var (forenoon, afternoon) = GameConfig.SplitDailyQuota(State.DayQuota);
            State.ForenoonQuota = forenoon;
            State.AfternoonQuota = afternoon;
        }
    }

    private static bool TryGetNextSlot(
        DayPeriod period,
        PhaseMoment moment,
        out DayPeriod nextPeriod,
        out PhaseMoment nextMoment)
    {
        if (moment < PhaseMoment.After)
        {
            nextPeriod = period;
            nextMoment = moment + 1;
            return true;
        }

        if (period < DayPeriod.Night)
        {
            nextPeriod = period + 1;
            nextMoment = PhaseMoment.Before;
            return true;
        }

        nextPeriod = DayPeriod.Morning;
        nextMoment = PhaseMoment.Before;
        return false;
    }

    private static GamePhase ResolvePhaseForSlot(DayPeriod period, PhaseMoment moment) => (period, moment) switch
    {
        (DayPeriod.Morning, _) => GamePhase.MorningBriefing,
        (DayPeriod.Forenoon, _) => GamePhase.CustomerServe,
        (DayPeriod.Afternoon, _) => GamePhase.CustomerServe,
        (DayPeriod.Closing, PhaseMoment.Before) => GamePhase.CustomerServe,
        (DayPeriod.Closing, PhaseMoment.During) => GamePhase.ClosingSettlement,
        (DayPeriod.Closing, PhaseMoment.After) => GamePhase.AfterHours,
        (DayPeriod.Night, _) => GamePhase.AfterHours,
        _ => GamePhase.MorningBriefing
    };

    private bool EnterCurrentTimeSlot(List<SessionNotification> notes)
    {
        while (true)
        {
            State.Phase = ResolvePhaseForSlot(State.Period, State.Moment);

            switch (State.Period, State.Moment)
            {
                case (DayPeriod.Morning, PhaseMoment.During):
                {
                    var morningVisit = Scheduler.PickStoryEventForSlot(State, Data, DayPeriod.Morning, PhaseMoment.During);
                    if (morningVisit is not null)
                    {
                        State.CurrentVisit = morningVisit;
                        if (EnterCurrentCustomer(notes))
                        {
                            return true;
                        }
                        if (State.CurrentVisit is not null)
                        {
                            return false;
                        }
                        continue;
                    }

                    State.CurrentVisit = null;
                    ActiveDialogue = null;
                    State.ActiveDialogueNodeId = null;
                    return false;
                }

                case (DayPeriod.Forenoon, PhaseMoment.During):
                case (DayPeriod.Afternoon, PhaseMoment.During):
                {
                    EnsureDailyQuotas();
                    var nextVisit = Scheduler.PickNextVisitor(State, Data);
                    if (nextVisit is not null)
                    {
                        State.CurrentVisit = nextVisit;
                        if (EnterCurrentCustomer(notes))
                        {
                            return true;
                        }
                        if (State.CurrentVisit is not null)
                        {
                            return false;
                        }
                        continue;
                    }
                    break;
                }

                case (DayPeriod.Closing, PhaseMoment.Before):
                {
                    var closingBeforeVisit = Scheduler.PickStoryEventForSlot(State, Data, DayPeriod.Closing, PhaseMoment.Before);
                    if (closingBeforeVisit is not null)
                    {
                        State.CurrentVisit = closingBeforeVisit;
                        if (EnterCurrentCustomer(notes))
                        {
                            return true;
                        }
                        if (State.CurrentVisit is not null)
                        {
                            return false;
                        }
                        continue;
                    }

                    State.CurrentVisit = null;
                    ActiveDialogue = null;
                    State.ActiveDialogueNodeId = null;
                    return false;
                }

                case (DayPeriod.Closing, PhaseMoment.During):
                {
                    var closingDuringVisit = Scheduler.PickStoryEventForSlot(State, Data, DayPeriod.Closing, PhaseMoment.During);
                    if (closingDuringVisit is not null)
                    {
                        State.CurrentVisit = closingDuringVisit;
                        if (EnterCurrentCustomer(notes))
                        {
                            return true;
                        }
                        if (State.CurrentVisit is not null)
                        {
                            return false;
                        }
                        continue;
                    }

                    EnterClosingSettlement();
                    return false;
                }

                case (DayPeriod.Night, PhaseMoment.During):
                {
                    if (!State.TodayAfterHoursExecuted)
                    {
                        State.TodayAfterHoursExecuted = true;
                        foreach (var activity in AfterHoursActivities)
                        {
                            if (activity.ShouldTrigger(State, Data))
                            {
                                activity.Execute(State, Data);
                            }
                        }
                        SyncTodayEndingCash();
                    }

                    var nightVisit = Scheduler.PickStoryEventForSlot(State, Data, DayPeriod.Night, PhaseMoment.During);
                    if (nightVisit is not null)
                    {
                        State.CurrentVisit = nightVisit;
                        if (EnterCurrentCustomer(notes))
                        {
                            return true;
                        }
                        if (State.CurrentVisit is not null)
                        {
                            return false;
                        }
                        continue;
                    }
                    break;
                }

                case (DayPeriod.Night, PhaseMoment.After):
                {
                    var nightAfterVisit = Scheduler.PickStoryEventForSlot(State, Data, DayPeriod.Night, PhaseMoment.After);
                    if (nightAfterVisit is not null)
                    {
                        State.CurrentVisit = nightAfterVisit;
                        if (EnterCurrentCustomer(notes))
                        {
                            return true;
                        }
                        if (State.CurrentVisit is not null)
                        {
                            return false;
                        }
                        continue;
                    }

                    State.CurrentVisit = null;
                    ActiveDialogue = null;
                    State.ActiveDialogueNodeId = null;
                    SyncTodayEndingCash();
                    return false;
                }

                default:
                {
                    var slotVisit = Scheduler.PickStoryEventForSlot(State, Data, State.Period, State.Moment);
                    if (slotVisit is not null)
                    {
                        State.CurrentVisit = slotVisit;
                        if (EnterCurrentCustomer(notes))
                        {
                            return true;
                        }
                        if (State.CurrentVisit is not null)
                        {
                            return false;
                        }
                        continue;
                    }
                    break;
                }
            }

            if (TryGetNextSlot(State.Period, State.Moment, out var nextPeriod, out var nextMoment))
            {
                State.Period = nextPeriod;
                State.Moment = nextMoment;
                continue;
            }

            State.CurrentVisit = null;
            ActiveDialogue = null;
            State.ActiveDialogueNodeId = null;
            State.TodayLedger.EndingCash = State.Cash;

            var stolenNames = StealCounterItemsForNight(notes);

            if (State.Cash < Data.Config.BankruptcyThreshold)
            {
                State.Phase = GamePhase.Bankruptcy;
                return false;
            }

            if (State.Day >= Data.Config.TotalDays)
            {
                State.Story.SonPerspective = Math.Max(State.Story.SonPerspective, 3);
                State.Phase = GamePhase.GoodEnding;
                return false;
            }

            State.Day++;
            BeginMorning(stolenNames, notes);
            return true;
        }
    }

    private void EnterPostTradeDialogue(
        CustomerVisit visit,
        TradeVisitOutcome outcome,
        List<SessionNotification> notes,
        bool drainPending,
        SessionChangeKind changes)
    {
        visit.TradeOutcome = outcome;
        visit.PostTradeLineIndex = 0;
        visit.PostTradeLines = CustomerVisit.ResolvePostTradeLines(Data, State.Day, visit, outcome);

        bool alreadyCommitted = false;
        if (visit.PostTradeLines.Count == 0)
        {
            alreadyCommitted = CompleteCurrentVisit(notes);
        }

        if (!alreadyCommitted)
        {
            CommitMutation(notes, drainPending: drainPending, changes: changes);
        }
    }

    private void SyncTodayEndingCash()
    {
        State.TodayLedger.EndingCash = State.Cash;
        if (State.LedgerHistory.Count > 0 && State.LedgerHistory[^1].Day == State.Day)
        {
            State.LedgerHistory[^1].EndingCash = State.Cash;
        }
    }

    private bool EnterCurrentCustomer(List<SessionNotification> notes)
    {
        ActiveDialogue = null;
        State.ActiveDialogueNodeId = null;

        var visit = State.CurrentVisit;
        if (visit is null)
        {
            return false;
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
                return FinishDialogueVisit(notes);
            }
            else
            {
                State.ActiveDialogueNodeId = ActiveDialogue.CurrentNode.Id;
            }
        }

        return false;
    }

    private bool FinishDialogueVisit(List<SessionNotification> notes)
    {
        ActiveDialogue = null;
        State.ActiveDialogueNodeId = null;

        SyncStoryProgress(notes);

        var visit = State.CurrentVisit;
        if (visit is not null)
        {
            Story.CompleteStoryVisit(visit, State, Data);
        }

        return CompleteCurrentVisit(notes);
    }

    private bool CompleteCurrentVisit(List<SessionNotification> notes)
    {
        if (State.Phase == GamePhase.CustomerServe && State.Period == DayPeriod.Morning)
        {
            EnsureDailyQuotas();
            State.Period = State.ForenoonQuota > 0 && State.TodayLedger.CustomersServed >= State.ForenoonQuota
                ? DayPeriod.Afternoon
                : DayPeriod.Forenoon;
            State.Moment = PhaseMoment.During;
        }

        bool isBusinessServingSlot = State.Moment == PhaseMoment.During &&
                                     State.Period is DayPeriod.Forenoon or DayPeriod.Afternoon;
        bool isClosingScene = State.Period == DayPeriod.Closing ||
                              (State.CurrentVisit?.ScheduledEventId is { } id && Data.GetScheduledVisit(id)?.AtClosing == true);

        if (State.CurrentVisit is not null)
        {
            State.CurrentVisit.Resolved = true;
            if (isBusinessServingSlot && !isClosingScene)
            {
                State.TodayLedger.CustomersServed++;
                if (State.Period == DayPeriod.Forenoon)
                {
                    State.ForenoonServed++;
                }
                else
                {
                    State.AfternoonServed++;
                }
            }
        }

        State.CurrentVisit = null;
        ActiveDialogue = null;
        State.ActiveDialogueNodeId = null;

        // Sync milestones and mails BEFORE picking the next visitor/slot so same-day story events
        // see fresh milestone flags and delivered mails immediately.
        SyncStoryProgress(notes);

        return EnterCurrentTimeSlot(notes);
    }

    private void EnterClosingSettlement()
    {
        ActiveDialogue = null;
        State.ActiveDialogueNodeId = null;
        State.CurrentVisit = null;
        State.Period = DayPeriod.Closing;
        State.Moment = PhaseMoment.During;
        State.Phase = GamePhase.ClosingSettlement;
        if (!State.TodaySettlementApplied)
        {
            Economy.ApplyClosingSettlement(State, Data);
            Director.OnDayClosed(State, Data);
            State.TodaySettlementApplied = true;
        }
    }

    public string GetSonEveningReflection()
    {
        var reflections = Data.NarrativeTexts.SonEveningReflections;
        var eligible = reflections
            .Where(r => r.MinPerspective <= State.Story.SonPerspective)
            .ToList();
        if (eligible.Count == 0)
        {
            var fallback = reflections.OrderBy(r => r.MinPerspective).FirstOrDefault();
            return fallback is not null ? FormatStoryTemplate(fallback.Text, State) : string.Empty;
        }

        int bestPerspective = eligible.Max(r => r.MinPerspective);
        var tier = eligible.Where(r => r.MinPerspective == bestPerspective).ToList();
        var match = tier[Math.Abs(Math.Max(0, State.Day - 1)) % tier.Count];

        return FormatStoryTemplate(match.Text, State);
    }

    public bool HasPendingPostSettlementEvents()
    {
        if (State.Cash < Data.Config.BankruptcyThreshold)
        {
            return false;
        }

        if (Story.GetEligibleStoryVisitsForSlot(State, Data, DayPeriod.Closing, PhaseMoment.After).Count > 0)
        {
            return true;
        }

        return Story.GetEligibleStoryVisitsForSlot(State, Data, DayPeriod.Night, PhaseMoment.Before).Count > 0
            || Story.GetEligibleStoryVisitsForSlot(State, Data, DayPeriod.Night, PhaseMoment.During).Count > 0
            || Story.GetEligibleStoryVisitsForSlot(State, Data, DayPeriod.Night, PhaseMoment.After).Count > 0;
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
