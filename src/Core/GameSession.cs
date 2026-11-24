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
        Commissions = new CommissionSystem(Economy, Story);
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
            RngSeed = seed,
            RngStep = 0
        };

        foreach (var (itemId, qty) in Data.Config.StartingInventory)
        {
            Economy.AddItem(State, itemId, qty);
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
        Story.HydrateLegacySave(State, Data);

        ActiveDialogue = null;

        if (State.Phase == GamePhase.CustomerServe)
        {
            if (State.CurrentVisit is null)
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

    public ActionResult AcceptCurrentTrade(string? selectedItemId = null)
    {
        if (State.Phase != GamePhase.CustomerServe || State.CurrentVisit is null)
        {
            return new ActionResult(false, "当前没有待接待的顾客。");
        }

        var visit = State.CurrentVisit;
        ActionResult result;

        switch (visit.Kind)
        {
            case VisitKind.TradeSellToShop when !string.IsNullOrWhiteSpace(visit.OfferItemId):
                result = Economy.BuyFromCustomer(State, Data, visit.OfferItemId);
                if (result.Success && !string.IsNullOrWhiteSpace(visit.SalesCounterFlag))
                {
                    var notes = new List<string>();
                    Story.OnRecurringTradeCompleted(visit, State, Data, notes);
                    EmitNotifications(notes);
                }
                break;

            case VisitKind.TradeBuyFromShop when !string.IsNullOrWhiteSpace(visit.RequestItemId):
                result = Economy.SellToCustomer(State, Data, visit.RequestItemId);
                if (result.Success && !string.IsNullOrWhiteSpace(visit.SalesCounterFlag))
                {
                    var notes = new List<string>();
                    Story.OnRecurringTradeCompleted(visit, State, Data, notes);
                    EmitNotifications(notes);
                }
                break;

            case VisitKind.TradeBuyCategoryFromShop when visit.RequestCategory.HasValue:
                var sellable = Economy.GetSellableItemsInCategory(State, Data, visit.RequestCategory.Value);
                var chosenId = selectedItemId ?? sellable.FirstOrDefault()?.Id;
                if (string.IsNullOrWhiteSpace(chosenId) || sellable.All(i => i.Id != chosenId))
                {
                    return new ActionResult(false, "店内暂无该类别可出售的物品。");
                }
                result = Economy.SellToCustomer(State, Data, chosenId);
                if (result.Success)
                {
                    var notes = new List<string>();
                    Story.OnRecurringTradeCompleted(visit, State, Data, notes);
                    EmitNotifications(notes);
                }
                break;

            default:
                return new ActionResult(false, "当前访客处于对话环节。");
        }

        RaiseNotification(result.Message);
        if (result.Success)
        {
            CompleteCurrentVisit();
        }
        NotifyChanged();
        return result;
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
        if (State.Phase != GamePhase.MorningBriefing && State.Phase != GamePhase.CustomerServe)
        {
            return new ActionResult(false, "当前阶段不能派发委托。");
        }

        var result = Commissions.StartCommission(State, Data, recipeId);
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

        var notes = new List<string>();
        var delivered = Commissions.CollectDueCommissions(State, Data, notes);
        foreach (var itemLabel in delivered)
        {
            RaiseNotification($"委托成品已送达：{itemLabel}");
        }

        Story.OnMorningStarted(State, Data, notes);
        EmitNotifications(notes);
        NotifyChanged();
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
        if (State.CurrentVisit is not null)
        {
            State.CurrentVisit.Resolved = true;
            State.TodayLedger.CustomersServed++;
        }

        if (State.Phase == GamePhase.CustomerServe)
        {
            Story.SyncDeliveredMails(State, Data);
            Scheduler.RefreshRemainingQueue(State, Data);
        }

        State.CurrentCustomerIndex++;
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
        var salesCount = State.Story.GetFlag("collector_sales_count");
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
            Sq3Resolved: State.Story.HasFlag("sq3_resolved"),
            Sq3Helped: State.Story.HasFlag("sq3_helped"),
            Sq4SalesCount: salesCount,
            Sq4MilestoneReached: State.Story.HasFlag("sq4_milestone_3") || salesCount >= 3,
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
