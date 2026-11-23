using System.Text.RegularExpressions;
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
        Commissions = new CommissionSystem(Economy);
        PressAndMail = new PressAndMailSystem(Economy);
        Scheduler = new CustomerScheduler(Economy);
        Narrative = new NarrativeRunner(Economy);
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
        }

        ActiveDialogue = null;
        RecentNotifications.Clear();
        BeginMorning();
    }

    public void LoadState(GameState loaded)
    {
        State = loaded;
        ActiveDialogue = null;
        if (State.Phase == GamePhase.CustomerServe)
        {
            if (State.CurrentVisit is null)
            {
                EnterClosingSettlement();
            }
            else if (State.CurrentVisit is { Kind: VisitKind.StoryDialogue, DialogueId: not null } visit)
            {
                ActiveDialogue = Narrative.ResumeDialogue(visit.DialogueId, State.ActiveDialogueNodeId, State, Data);
                if (ActiveDialogue is null)
                {
                    CompleteCurrentVisit();
                }
                else
                {
                    State.ActiveDialogueNodeId = ActiveDialogue.CurrentNode.Id;
                }
            }
        }
        NotifyChanged();
    }

    public DailyPaperDef ReadTodayPaper(bool notify = true)
    {
        var paper = PressAndMail.ReadTodayPaper(State, Data);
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
        var result = PressAndMail.ReadMail(State, Data, mailId, claimAttachment);
        if (result.Success && ActiveDialogue is not null)
        {
            Narrative.RefreshChoices(ActiveDialogue, State, Data);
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
                break;

            case VisitKind.TradeBuyFromShop when !string.IsNullOrWhiteSpace(visit.RequestItemId):
                result = Economy.SellToCustomer(State, Data, visit.RequestItemId);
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
                    State.Story.AddFlag("collector_sales_count", 1);
                    UpdateCollectorMilestones();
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
        if (result.Success && ActiveDialogue is not null)
        {
            Narrative.RefreshChoices(ActiveDialogue, State, Data);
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
        State.TodayLedger = new DailyLedger
        {
            Day = State.Day,
            StartingCash = State.Cash
        };

        var delivered = Commissions.CollectDueCommissions(State, Data);
        foreach (var itemLabel in delivered)
        {
            RaiseNotification($"委托成品已送达：{itemLabel}");
        }

        UpdateSonPerspectiveMilestone();
        NotifyChanged();
    }

    private void EnterCurrentCustomer()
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
            var notes = new List<string>();
            ActiveDialogue = Narrative.StartDialogue(visit.DialogueId, State, Data, notes);
            EmitNotifications(notes);
            if (ActiveDialogue is null)
            {
                CompleteCurrentVisit();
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
        if (State.CurrentVisit?.ScheduledEventId is { Length: > 0 } eventId)
        {
            State.Story.CompletedVisitDay[eventId] = State.Day;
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
        State.Phase = GamePhase.ClosingSettlement;
        Economy.ApplyClosingSettlement(State, Data);
        UpdateSonPerspectiveMilestone();
    }

    private void UpdateCollectorMilestones()
    {
        var count = State.Story.GetFlag("collector_sales_count");
        foreach (var ms in Data.NarrativeTexts.CollectorMilestones.OrderBy(m => m.RequiredSales))
        {
            if (count < ms.RequiredSales || string.IsNullOrWhiteSpace(ms.Flag) || State.Story.HasFlag(ms.Flag))
            {
                continue;
            }

            State.Story.SetFlag(ms.Flag, 1);
            foreach (var extra in ms.ExtraFlags)
            {
                if (!string.IsNullOrWhiteSpace(extra))
                {
                    State.Story.SetFlag(extra, 1);
                }
            }
            if (!string.IsNullOrWhiteSpace(ms.QuestId) && ms.QuestStage > 0)
            {
                State.Story.QuestStages[ms.QuestId] = Math.Max(State.Story.QuestStages.GetValueOrDefault(ms.QuestId), ms.QuestStage);
            }
            if (ms.NeighborHelpBonus > 0)
            {
                State.Story.NeighborHelpCount += ms.NeighborHelpBonus;
            }
            if (!string.IsNullOrWhiteSpace(ms.Notification))
            {
                RaiseNotification(FormatStoryTemplate(ms.Notification, State));
            }
        }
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

    private void UpdateSonPerspectiveMilestone()
    {
        // Tracks the son's gradual shift from pure profit mindset to valuing neighborhood stewardship.
        if (State.Day >= 14 || State.Story.NeighborHelpCount >= 3)
        {
            State.Story.SonPerspective = Math.Max(State.Story.SonPerspective, 2);
        }
        else if (State.Day >= 7 || State.Story.NeighborHelpCount >= 1)
        {
            State.Story.SonPerspective = Math.Max(State.Story.SonPerspective, 1);
        }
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

    public EndingPresentation BuildEndingPresentation()
    {
        if (State.Phase == GamePhase.Bankruptcy)
        {
            var b = Data.Endings.Bankruptcy;
            var notes = b.Notes
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .Select(n => FormatStoryTemplate(n, State))
                .ToList();
            return new EndingPresentation(
                FormatStoryTemplate(b.Title, State),
                FormatStoryTemplate(b.LeadParagraph, State),
                notes);
        }

        var g = Data.Endings.GoodEnding;
        var epilogueLines = new List<string>();
        foreach (var ep in g.Epilogues)
        {
            bool met = string.IsNullOrWhiteSpace(ep.ConditionFlag) || State.Story.HasFlag(ep.ConditionFlag);
            var raw = met ? ep.Text : ep.FallbackText;
            if (!string.IsNullOrWhiteSpace(raw))
            {
                epilogueLines.Add(FormatStoryTemplate(raw, State));
            }
        }

        return new EndingPresentation(
            FormatStoryTemplate(g.Title, State),
            FormatStoryTemplate(g.LeadParagraph, State),
            epilogueLines);
    }

    public static string FormatStoryTemplate(string template, GameState state)
    {
        if (string.IsNullOrEmpty(template)) return string.Empty;

        return Regex.Replace(template, @"\{([a-zA-Z0-9_]+)\}", m =>
        {
            var key = m.Groups[1].Value;
            return key switch
            {
                "day" => state.Day.ToString(),
                "cash" => state.Cash < 0 ? $"-¥{-state.Cash}" : $"¥{state.Cash}",
                "total_trades" => state.LedgerHistory.Sum(l => l.TradesCompleted).ToString(),
                "memorial_count" => state.MemorialIds.Count.ToString(),
                "neighbor_help_count" => state.Story.NeighborHelpCount.ToString(),
                "son_perspective" => state.Story.SonPerspective.ToString(),
                _ => state.Story.GetFlag(key).ToString()
            };
        });
    }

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
