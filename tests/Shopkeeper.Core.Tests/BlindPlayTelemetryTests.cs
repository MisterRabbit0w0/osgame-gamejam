using System.Globalization;
using System.Text;
using Shopkeeper.Core;
using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;
using Shopkeeper.Core.Systems;
using Xunit;
using Xunit.Abstractions;

namespace Shopkeeper.Core.Tests;

/// <summary>
/// 100-seed blind-play telemetry & parameter-sweep experiments.
/// Blind strategies strictly use foreground-visible information only (never peeking at
/// StoryState.Flags, EventRecords, Schedule, StoryRules, or Choice.Definition.Actions).
/// </summary>
public sealed class BlindPlayTelemetryTests
{
    private const int SeedCount = 100;
    private const int SeedStart = 1000;
    private const int TotalDays = 15;

    private readonly ITestOutputHelper _output;

    public BlindPlayTelemetryTests(ITestOutputHelper output)
    {
        _output = output;
    }

    private static string LocateDataDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "data");
            if (Directory.Exists(candidate) && File.Exists(Path.Combine(candidate, "items.json")))
            {
                return candidate;
            }
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate repository data/ directory.");
    }

    private enum StrategyKind
    {
        BlindMindlessZeroBuf,
        BlindMindlessSafe25,
        BlindFriendlyMorningComm,
        BlindFriendlyInstantToast,
        BlindConservativeHoarder,
        OracleNeighborHelpful,
        AdversarialSingleSkuHoarder,
        LowCashBaiter
    }

    /// <summary>
    /// Enforces zero-spoiler visibility for blind strategies: exposes ONLY what is visible on screen.
    /// </summary>
    private sealed class ForegroundSnapshot
    {
        public int Day { get; init; }
        public int Cash { get; init; }
        public int UtilityCost { get; init; }
        public GamePhase Phase { get; init; }
        public DayPeriod Period { get; init; }
        public VisitKind? VisitKind { get; init; }
        public string? VisitCustomerName { get; init; }
        public string? OfferItemId { get; init; }
        public string? RequestItemId { get; init; }
        public int FixedPrice { get; init; }
        public int RequestSellPrice { get; init; }
        public int OfferBuyPrice { get; init; }
        public int OfferSellPrice { get; init; }
        public IReadOnlyDictionary<string, int> StockCounts { get; init; } = new Dictionary<string, int>();
        public IReadOnlyList<CommissionRecipeDef> VisibleAvailableRecipes { get; init; } = Array.Empty<CommissionRecipeDef>();
        public IReadOnlySet<string> ActiveCommissionRecipeIds { get; init; } = new HashSet<string>();
        public string? DialogueSpeaker { get; init; }
        public string? DialogueText { get; init; }
        public IReadOnlyList<ForegroundChoice> VisibleChoices { get; init; } = Array.Empty<ForegroundChoice>();
        public IReadOnlyList<string> RecentToastTexts { get; init; } = Array.Empty<string>();
    }

    private sealed record ForegroundChoice(
        int Index,
        string Text,
        bool IsAvailable,
        int NetCashDelta,
        ChoiceUnavailableKind UnavailableKind);

    private sealed class DayTelemetry
    {
        public int Day { get; init; }
        public int EndCash { get; set; }
        public int MinIntraDayCash { get; set; }
        public bool HitUtilityWarnIntraDay { get; set; }
        public bool HitUtilityWarnEndOfDay { get; set; }
        public double CoreWarehouseOccupancy { get; set; }
        public double VisualCabinetOccupancy { get; set; }
        public bool HadPendingOverflow { get; set; }
        public double AvgStockAgeDays { get; set; }
        public int MaxStockAgeDays { get; set; }
        public int OrdinaryVisits { get; set; }
        public int OrdinaryBuyRequests { get; set; }
        public int OrdinaryBuyStockouts { get; set; }
        public int OrdinaryDeclines { get; set; }
        public int StoryVisits { get; set; }
        public int TotalClicksAndDrags { get; set; }
        public int TradeAndManageOps { get; set; }
        public int StoryDialogueClicks { get; set; }
        public int PostTradeFarewellClicks { get; set; }
        public int DeclineConfirmExtraClicks { get; set; }
        public int CounterClutterClearDrags { get; set; }
        public int DailyGateClicks { get; set; }
        public List<string> TriggeredStoryEventIds { get; } = new();
    }

    private sealed class RunTelemetry
    {
        public int Seed { get; init; }
        public StrategyKind Strategy { get; init; }
        public GamePhase FinalPhase { get; set; }
        public int FinalDay { get; set; }
        public int FinalCash { get; set; }
        public int MinCashEver { get; set; }
        public bool Sq1Stage6Memorial { get; set; }
        public bool Sq1Stage7Complete { get; set; }
        public bool Sq2Completed { get; set; }
        public int Sq2MaxStage { get; set; }
        public bool Sq3EssayReceived { get; set; }
        public bool Sq3CandyGift { get; set; }
        public bool Sq3CandySale { get; set; }
        public bool Sq3EndedEarly { get; set; }
        public bool Sq4Completed { get; set; }
        public int Sq4ToySales { get; set; }
        public bool Sq5Completed { get; set; }
        public bool Sq5EndedEarly { get; set; }
        public int Sq5MaxStage { get; set; }
        public int DirectorDecisionCount { get; set; }
        public int ShuffleBagIntentCount { get; set; }
        public int DdaBiasIntentCount { get; set; }
        public int ContextSmartDropCount { get; set; }
        public int NaturalExploreCount { get; set; }
        public int StoryDirectiveChannelCount { get; set; }
        public int PityTriggerCount { get; set; }
        public int ProtectedFilterEvents { get; set; }
        public int SpatialFilterEvents { get; set; }
        public List<DayTelemetry> Days { get; } = new();
    }

    [Fact]
    public void BlindPlay_100Seeds_FullEconomyPacingAndStoryletTelemetry()
    {
        var baseRepo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        var strategies = new[]
        {
            StrategyKind.BlindMindlessZeroBuf,
            StrategyKind.BlindMindlessSafe25,
            StrategyKind.BlindFriendlyMorningComm,
            StrategyKind.BlindFriendlyInstantToast,
            StrategyKind.BlindConservativeHoarder,
            StrategyKind.OracleNeighborHelpful
        };

        var allResults = new Dictionary<StrategyKind, List<RunTelemetry>>();
        foreach (var strategy in strategies)
        {
            var runs = new List<RunTelemetry>(SeedCount);
            for (int i = 0; i < SeedCount; i++)
            {
                runs.Add(SimulateRun(baseRepo, SeedStart + i, strategy));
            }
            allResults[strategy] = runs;
        }

        // Phase 2 acceptance gates (100 seeds 1000..1099):
        // - Oracle reaches 100% GoodEnding (0% bankruptcy) and 100% SQ1..SQ5.
        // - Blind strategies complete SQ2 reliably while ZeroBuf preserves real bankruptcy tension.
        Assert.Equal(SeedCount, allResults[StrategyKind.BlindMindlessSafe25].Count);
        var oracleRuns = allResults[StrategyKind.OracleNeighborHelpful];
        var oracleSurvivors = oracleRuns.Where(r => r.FinalPhase == GamePhase.GoodEnding).ToList();
        Assert.Equal(SeedCount, oracleSurvivors.Count);
        Assert.All(oracleSurvivors, r =>
        {
            Assert.True(r.Sq1Stage7Complete, $"Oracle seed {r.Seed} SQ1");
            Assert.True(r.Sq2Completed, $"Oracle seed {r.Seed} SQ2");
            Assert.True(r.Sq3EssayReceived, $"Oracle seed {r.Seed} SQ3");
            Assert.True(r.Sq4Completed, $"Oracle seed {r.Seed} SQ4");
            Assert.True(r.Sq5Completed, $"Oracle seed {r.Seed} SQ5 (max={r.Sq5MaxStage}, ended={r.Sq5EndedEarly})");
        });

        int friendlyMorningSq2 = allResults[StrategyKind.BlindFriendlyMorningComm].Count(r => r.Sq2Completed);
        Assert.True(friendlyMorningSq2 >= 95, $"Expected BlindFriendlyMorningComm SQ2 >= 95%, got {friendlyMorningSq2}%");

        int safe25Sq2 = allResults[StrategyKind.BlindMindlessSafe25].Count(r => r.Sq2Completed);
        Assert.True(safe25Sq2 >= 90, $"Expected BlindMindlessSafe25 SQ2 >= 90%, got {safe25Sq2}%");

        int zeroBufBankrupt = allResults[StrategyKind.BlindMindlessZeroBuf].Count(r => r.FinalPhase == GamePhase.Bankruptcy);
        Assert.True(zeroBufBankrupt > 0, $"Expected BlindMindlessZeroBuf Bankrupt% > 0 to retain real tension, got {zeroBufBankrupt}%");

        int utilCost = baseRepo.Config.DailyUtilityCost;
        var sb = new StringBuilder();
        sb.AppendLine("=== 100-SEED BLIND PLAY TELEMETRY SUMMARY (Seeds 1000..1099) ===");
        sb.AppendLine();
        sb.AppendLine($"| Strategy | GoodEnd% | Bankrupt% | FinalCash P10/P50/P90 | Ever<¥{utilCost}% | AvgOcc% | BuyStockout% | AvgOps/Day | SQ1% | SQ2% | SQ3% | SQ4% (toys) | SQ5% |");
        sb.AppendLine("|---|---:|---:|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|");

        foreach (var strategy in strategies)
        {
            var runs = allResults[strategy];
            double goodPct = 100.0 * runs.Count(r => r.FinalPhase == GamePhase.GoodEnding) / runs.Count;
            double bankPct = 100.0 * runs.Count(r => r.FinalPhase == GamePhase.Bankruptcy) / runs.Count;
            var finals = runs.Select(r => r.FinalCash).OrderBy(x => x).ToArray();
            double everWarnPct = 100.0 * runs.Count(r => r.MinCashEver < utilCost) / runs.Count;
            var allDays = runs.SelectMany(r => r.Days).ToList();
            double avgOcc = 100.0 * allDays.Average(d => d.VisualCabinetOccupancy);
            int totalBuyReq = allDays.Sum(d => d.OrdinaryBuyRequests);
            int totalBuyOut = allDays.Sum(d => d.OrdinaryBuyStockouts);
            double stockoutPct = totalBuyReq > 0 ? 100.0 * totalBuyOut / totalBuyReq : 0.0;
            double avgOps = allDays.Average(d => d.TotalClicksAndDrags);

            double sq1 = 100.0 * runs.Count(r => r.Sq1Stage7Complete) / runs.Count;
            double sq2 = 100.0 * runs.Count(r => r.Sq2Completed) / runs.Count;
            double sq3 = 100.0 * runs.Count(r => r.Sq3EssayReceived) / runs.Count;
            double sq4 = 100.0 * runs.Count(r => r.Sq4Completed) / runs.Count;
            double sq4Toys = runs.Average(r => r.Sq4ToySales);
            double sq5 = 100.0 * runs.Count(r => r.Sq5Completed) / runs.Count;

            sb.AppendLine(
                $"| {strategy} | {goodPct:F0}% | {bankPct:F0}% | ¥{Pct(finals, 10)} / ¥{Pct(finals, 50)} / ¥{Pct(finals, 90)} | {everWarnPct:F0}% | {avgOcc:F1}% | {stockoutPct:F1}% | {avgOps:F1} | {sq1:F0}% | {sq2:F0}% | {sq3:F0}% | {sq4:F0}% ({sq4Toys:F1}) | {sq5:F0}% |");
        }

        // Day-by-Day (Day 1..15) telemetry for each blind strategy
        foreach (var strategy in new[]
                 {
                     StrategyKind.BlindMindlessZeroBuf,
                     StrategyKind.BlindMindlessSafe25,
                     StrategyKind.BlindFriendlyMorningComm,
                     StrategyKind.BlindFriendlyInstantToast,
                     StrategyKind.BlindConservativeHoarder
                 })
        {
            sb.AppendLine();
            sb.AppendLine($"--- DAY 1-15 PROFILE: {strategy} ---");
            sb.AppendLine($"| Day | Alive | Cash P10 | Cash P50 | Cash P90 | Intra<¥{utilCost}% | End<¥{utilCost}% | CabOcc% | BuyStockout% | OrdDecline% | Ops/Day | StoryEv/Day | FarewellClk | Arm2ndClk | ClutterDrag | GateClk |");
            sb.AppendLine("|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|");

            var runs = allResults[strategy];
            for (int day = 1; day <= TotalDays; day++)
            {
                var daySamples = runs
                    .Select(r => r.Days.FirstOrDefault(d => d.Day == day))
                    .Where(d => d is not null)
                    .Cast<DayTelemetry>()
                    .ToList();
                if (daySamples.Count == 0) continue;

                var cashes = daySamples.Select(d => d.EndCash).OrderBy(x => x).ToArray();
                double intraWarn = 100.0 * daySamples.Count(d => d.HitUtilityWarnIntraDay) / daySamples.Count;
                double endWarn = 100.0 * daySamples.Count(d => d.HitUtilityWarnEndOfDay) / daySamples.Count;
                double occ = 100.0 * daySamples.Average(d => d.VisualCabinetOccupancy);
                int buyReq = daySamples.Sum(d => d.OrdinaryBuyRequests);
                int buyOut = daySamples.Sum(d => d.OrdinaryBuyStockouts);
                double buyOutPct = buyReq > 0 ? 100.0 * buyOut / buyReq : 0.0;
                int ordVis = daySamples.Sum(d => d.OrdinaryVisits);
                int ordDec = daySamples.Sum(d => d.OrdinaryDeclines);
                double ordDecPct = ordVis > 0 ? 100.0 * ordDec / ordVis : 0.0;

                sb.AppendLine(
                    $"| D{day:00} | {daySamples.Count} | ¥{Pct(cashes, 10)} | ¥{Pct(cashes, 50)} | ¥{Pct(cashes, 90)} | {intraWarn:F0}% | {endWarn:F0}% | {occ:F1}% | {buyOutPct:F1}% | {ordDecPct:F1}% | {daySamples.Average(d => d.TotalClicksAndDrags):F1} | {daySamples.Average(d => d.StoryVisits):F2} | {daySamples.Average(d => d.PostTradeFarewellClicks):F1} | {daySamples.Average(d => d.DeclineConfirmExtraClicks):F1} | {daySamples.Average(d => d.CounterClutterClearDrags):F1} | {daySamples.Average(d => d.DailyGateClicks):F1} |");
            }
        }

        // Side-Quest Drop-off Funnels & Storylet Daily Trigger Heatmap (for BlindFriendlyMorningComm & BlindFriendlyInstantToast)
        foreach (var strategy in new[]
                 {
                     StrategyKind.BlindMindlessSafe25,
                     StrategyKind.BlindFriendlyMorningComm,
                     StrategyKind.BlindFriendlyInstantToast,
                     StrategyKind.BlindConservativeHoarder
                 })
        {
            var runs = allResults[strategy];
            sb.AppendLine();
            sb.AppendLine($"--- SIDE-QUEST FUNNEL: {strategy} (100 seeds) ---");
            sb.AppendLine($"SQ1: Stage6(Memorial)={runs.Count(r => r.Sq1Stage6Memorial)}% -> Stage7(Garden)={runs.Count(r => r.Sq1Stage7Complete)}%");
            sb.AppendLine($"SQ2: MaxStage dist: S0={runs.Count(r => r.Sq2MaxStage == 0)}%, S1={runs.Count(r => r.Sq2MaxStage == 1)}%, S2={runs.Count(r => r.Sq2MaxStage == 2)}%, S3={runs.Count(r => r.Sq2MaxStage == 3)}%, S4={runs.Count(r => r.Sq2MaxStage == 4)}%, Completed(S5)={runs.Count(r => r.Sq2Completed)}%");
            sb.AppendLine($"SQ3: Gift={runs.Count(r => r.Sq3CandyGift)}%, Sale={runs.Count(r => r.Sq3CandySale)}%, Essay={runs.Count(r => r.Sq3EssayReceived)}%, EndedEarly={runs.Count(r => r.Sq3EndedEarly)}%");
            sb.AppendLine($"SQ4: Completed={runs.Count(r => r.Sq4Completed)}%, AvgToys={runs.Average(r => r.Sq4ToySales):F2}, Toys>=3={runs.Count(r => r.Sq4ToySales >= 3)}%, Toys>=5={runs.Count(r => r.Sq4ToySales >= 5)}%");
            sb.AppendLine($"SQ5: MaxStage dist: S0={runs.Count(r => r.Sq5MaxStage == 0)}%, S1={runs.Count(r => r.Sq5MaxStage == 1)}%, S2={runs.Count(r => r.Sq5MaxStage == 2)}%, S3={runs.Count(r => r.Sq5MaxStage == 3)}%, S4={runs.Count(r => r.Sq5MaxStage == 4)}%, Completed(S5)={runs.Count(r => r.Sq5Completed)}%, EndedEarly={runs.Count(r => r.Sq5EndedEarly)}%");
        }

        // Storylet daily trigger heatmap for BlindFriendlyMorningComm vs OracleNeighborHelpful
        AppendStoryletHeatmap(sb, "BlindFriendlyMorningComm", allResults[StrategyKind.BlindFriendlyMorningComm], baseRepo);
        AppendStoryletHeatmap(sb, "BlindFriendlyInstantToast", allResults[StrategyKind.BlindFriendlyInstantToast], baseRepo);
        AppendStoryletHeatmap(sb, "OracleNeighborHelpful", allResults[StrategyKind.OracleNeighborHelpful], baseRepo);

        // Cabinet Occupancy P50/P90/Max & Interaction Friction Breakdown (15-day totals)
        sb.AppendLine();
        sb.AppendLine("=== CABINET OCCUPANCY DISTRIBUTION & 15-DAY FRICTION CLICK BREAKDOWN ===");
        sb.AppendLine("| Strategy | Occ P50% | Occ P90% | Occ Max% | >=75%Days | 15d TotalOps | StoryClicks | Trade/Mgmt | FarewellClk | Arm2ndClk | ClutterDrag | EmptyNightGate | ReducibleFriction% |");
        sb.AppendLine("|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|");
        foreach (var strategy in strategies)
        {
            var runs = allResults[strategy];
            var occs = runs.SelectMany(r => r.Days).Select(d => (int)Math.Round(d.VisualCabinetOccupancy * 1000)).OrderBy(x => x).ToArray();
            double daysGe75 = 100.0 * runs.SelectMany(r => r.Days).Count(d => d.VisualCabinetOccupancy >= 0.75) / Math.Max(1, runs.SelectMany(r => r.Days).Count());
            double totOps = runs.Average(r => r.Days.Sum(d => d.TotalClicksAndDrags));
            double storyClk = runs.Average(r => r.Days.Sum(d => d.StoryDialogueClicks));
            double tradeOps = runs.Average(r => r.Days.Sum(d => d.TradeAndManageOps));
            double fareClk = runs.Average(r => r.Days.Sum(d => d.PostTradeFarewellClicks));
            double armClk = runs.Average(r => r.Days.Sum(d => d.DeclineConfirmExtraClicks));
            double clutterDrags = runs.Average(r => r.Days.Sum(d => d.CounterClutterClearDrags));
            // 13 of 15 nights have zero night dialogue (only D5 sq3_simin_shop and D13 sq4_yy_stage_6)
            double emptyNightGates = runs.Average(r => r.Days.Count(d => !d.TriggeredStoryEventIds.Contains("sq3_simin_shop") && !d.TriggeredStoryEventIds.Contains("sq4_yy_stage_6")));
            double reducible = fareClk + armClk + clutterDrags + emptyNightGates;
            double reduciblePct = totOps > 0 ? 100.0 * reducible / totOps : 0.0;

            sb.AppendLine(
                $"| {strategy} | {Pct(occs, 50) / 10.0:F1}% | {Pct(occs, 90) / 10.0:F1}% | {(occs.Length > 0 ? occs[^1] / 10.0 : 0.0):F1}% | {daysGe75:F1}% | {totOps:F1} | {storyClk:F1} | {tradeOps:F1} | {fareClk:F1} | {armClk:F1} | {clutterDrags:F1} | {emptyNightGates:F1} | {reduciblePct:F1}% |");
        }

        // Day 1 FTUE: Exact linear lines & clicks from Title ('开始游戏') to FIRST forced drag-and-drop
        sb.AppendLine();
        sb.AppendLine("=== DAY 1 FTUE: CLICKS & LINEAR DIALOGUE BEFORE FIRST FORCED DRAG-AND-DROP (100 seeds) ===");
        int v3BuyCount = 0;
        int v3SellCount = 0;
        var linesBeforeFirstDrag = new List<int>();
        var minClicksBeforeFirstDrag = new List<int>();
        var fastReaderClicksBeforeFirstDrag = new List<int>();
        foreach (int seed in Enumerable.Range(SeedStart, SeedCount))
        {
            var s = new GameSession(baseRepo);
            s.StartNewGame(seed);
            // Title '开始游戏' (1) + Morning '开门' (1)
            int minClicks = 2;
            int fastClicks = 2;
            int dialogueLines = 0;
            s.OpenShopForToday();

            bool sawV3 = false;
            int guard = 0;
            while (s.State.Phase == GamePhase.CustomerServe && guard++ < 200)
            {
                if (s.IsInPostTradeDialogue)
                {
                    dialogueLines++;
                    minClicks += 1;
                    fastClicks += 2; // typewriter interrupt + advance
                    s.AdvancePostTradeDialogue();
                    continue;
                }
                var v = s.State.CurrentVisit!;
                if (v.Kind == VisitKind.StoryDialogue && s.ActiveDialogue is not null)
                {
                    var binding = NarrativeRunner.TryResolveStoryTrade(s.ActiveDialogue, v.VisitId);
                    if (binding is { Direction: StoryTradeDirection.SellToNpc })
                    {
                        // Reached sq4_yy_day1::n21_has -> FIRST FORCED DRAG!
                        dialogueLines++; // current node line is displayed before drag
                        break;
                    }
                    dialogueLines++;
                    if (s.ActiveDialogue.Choices.Count == 0)
                    {
                        minClicks += 1;
                        fastClicks += 2;
                        s.AdvanceDialogue();
                    }
                    else
                    {
                        minClicks += 1;
                        fastClicks += 2; // skip typing + click choice
                        s.SelectDialogueChoice(0);
                    }
                }
                else if (v.Kind == VisitKind.TradeBuyFromShop)
                {
                    if (!sawV3) { sawV3 = true; v3BuyCount++; }
                    if (v.RequestItemId is not null && s.Economy.GetItemCount(s.State, v.RequestItemId) > 0)
                    {
                        dialogueLines++; // greeting line
                        break; // FIRST FORCED DRAG!
                    }
                    dialogueLines++;
                    minClicks += 2; // 2-click decline
                    fastClicks += 2;
                    s.DeclineCurrentTrade();
                }
                else if (v.Kind == VisitKind.TradeSellToShop)
                {
                    if (!sawV3) { sawV3 = true; v3SellCount++; }
                    dialogueLines++; // greeting line
                    minClicks += 1; // click 交易 (no drag needed!)
                    fastClicks += 1;
                    s.BuyFromCurrentCustomer();
                    s.TryStoreCounterItemInWarehouse();
                }
            }

            linesBeforeFirstDrag.Add(dialogueLines);
            minClicksBeforeFirstDrag.Add(minClicks);
            fastReaderClicksBeforeFirstDrag.Add(fastClicks);
        }

        linesBeforeFirstDrag.Sort();
        minClicksBeforeFirstDrag.Sort();
        fastReaderClicksBeforeFirstDrag.Sort();
        sb.AppendLine($"Day 1 Slot 3 (v3) split: TradeBuyFromShop={v3BuyCount}% vs TradeSellToShop={v3SellCount}%");
        sb.AppendLine($"Dialogue lines before 1st drag: Min={linesBeforeFirstDrag[0]}, P50={Pct(linesBeforeFirstDrag.ToArray(), 50)}, P90={Pct(linesBeforeFirstDrag.ToArray(), 90)}, Max={linesBeforeFirstDrag[^1]}");
        sb.AppendLine($"Min clicks (wait typewriter) before 1st drag: Min={minClicksBeforeFirstDrag[0]}, P50={Pct(minClicksBeforeFirstDrag.ToArray(), 50)}, P90={Pct(minClicksBeforeFirstDrag.ToArray(), 90)}, Max={minClicksBeforeFirstDrag[^1]}");
        sb.AppendLine($"Fast-reader clicks (skip typewriter) before 1st drag: Min={fastReaderClicksBeforeFirstDrag[0]}, P50={Pct(fastReaderClicksBeforeFirstDrag.ToArray(), 50)}, P90={Pct(fastReaderClicksBeforeFirstDrag.ToArray(), 90)}, Max={fastReaderClicksBeforeFirstDrag[^1]}");

        _output.WriteLine(sb.ToString());
    }

    [Fact]
    public void ParameterSweep_EconomyTensionAndPacingExperiments_100Seeds()
    {
        var sb = new StringBuilder();
        sb.AppendLine("=== EXPERIMENT A: ECONOMY PARAMETER SWEEP (100 seeds, Day 1-15) ===");
        sb.AppendLine("Comparing strategy differentiation & utility-warning tension across config variants.");
        sb.AppendLine();

        var variants = new (string Name, Action<GameDataRepository> Mutate)[]
        {
            ("Baseline (Start=150, Util=25, InStockW=34)", _ => { }),
            ("E1_LowerInStockW (InStockW=8, OutW=1)", repo =>
            {
                repo.Config.NormalNpcInStockBuyWeight = 8.0;
                repo.Config.NormalNpcOutOfStockBuyWeight = 1.0;
            }),
            ("E2_TighterStartAndUtil (Start=110, Util=30, InStockW=10)", repo =>
            {
                repo.Config.StartingCash = 110;
                repo.Config.DailyUtilityCost = 30;
                repo.Config.NormalNpcInStockBuyWeight = 10.0;
            }),
            ("E3_BalancedTension (Start=120, Util=32, InStockW=12, BuyProb=0.48)", repo =>
            {
                repo.Config.StartingCash = 120;
                repo.Config.DailyUtilityCost = 32;
                repo.Config.NormalNpcInStockBuyWeight = 12.0;
                repo.Config.NormalNpcBuyProbability = 0.48;
            }),
            ("E4_CompressedMargin20Pct (Util=28, InStockW=12, Margins*0.8)", repo =>
            {
                repo.Config.DailyUtilityCost = 28;
                repo.Config.NormalNpcInStockBuyWeight = 12.0;
                foreach (var item in repo.Items.Values)
                {
                    if (item.BuyPrice > 0 && item.SellPrice > item.BuyPrice)
                    {
                        int margin = item.SellPrice - item.BuyPrice;
                        item.SellPrice = item.BuyPrice + Math.Max(2, (int)Math.Round(margin * 0.80));
                    }
                }
            })
        };

        sb.AppendLine("| Variant | Strategy | GoodEnd% | D5 P50 | D10 P50 | D15 P10/P50/P90 | Ever<Util% | TensionGoneDay(P10>=3*Util) | Stockout% |");
        sb.AppendLine("|---|---|---:|---:|---:|---|---:|---:|---:|");

        var testStrategies = new[]
        {
            StrategyKind.BlindMindlessZeroBuf,
            StrategyKind.BlindMindlessSafe25,
            StrategyKind.BlindFriendlyMorningComm,
            StrategyKind.BlindConservativeHoarder
        };

        foreach (var (name, mutate) in variants)
        {
            var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());
            mutate(repo);
            int util = repo.Config.DailyUtilityCost;

            foreach (var strat in testStrategies)
            {
                var runs = new List<RunTelemetry>(SeedCount);
                for (int i = 0; i < SeedCount; i++)
                {
                    runs.Add(SimulateRun(repo, SeedStart + i, strat));
                }

                double goodPct = 100.0 * runs.Count(r => r.FinalPhase == GamePhase.GoodEnding) / runs.Count;
                int d5P50 = DayCashPercentile(runs, 5, 50);
                int d10P50 = DayCashPercentile(runs, 10, 50);
                int d15P10 = DayCashPercentile(runs, 15, 10);
                int d15P50 = DayCashPercentile(runs, 15, 50);
                int d15P90 = DayCashPercentile(runs, 15, 90);
                double everWarn = 100.0 * runs.Count(r => r.MinCashEver < util) / runs.Count;

                int tensionGoneDay = -1;
                for (int d = 1; d <= TotalDays; d++)
                {
                    bool staysSafe = true;
                    for (int fd = d; fd <= TotalDays; fd++)
                    {
                        if (DayCashPercentile(runs, fd, 10) < util * 3)
                        {
                            staysSafe = false;
                            break;
                        }
                    }
                    if (staysSafe)
                    {
                        tensionGoneDay = d;
                        break;
                    }
                }

                var allDays = runs.SelectMany(r => r.Days).ToList();
                int req = allDays.Sum(d => d.OrdinaryBuyRequests);
                int outs = allDays.Sum(d => d.OrdinaryBuyStockouts);
                double stockoutPct = req > 0 ? 100.0 * outs / req : 0.0;

                sb.AppendLine(
                    $"| {name} | {strat} | {goodPct:F0}% | ¥{d5P50} | ¥{d10P50} | ¥{d15P10}/¥{d15P50}/¥{d15P90} | {everWarn:F0}% | {(tensionGoneDay > 0 ? $"D{tensionGoneDay}" : "Never")} | {stockoutPct:F1}% |");
            }
        }

        sb.AppendLine();
        sb.AppendLine("=== EXPERIMENT B: SIDE-QUEST BREAKPOINT FIX SIMULATION (100 seeds) ===");
        sb.AppendLine("Testing non-spoiler structural fixes on BlindFriendlyMorningComm & BlindMindlessSafe25:");

        var fixRepo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        // Fix 1: Give SQ5 stage 2 & 4 retry on missing item (minDaysAfterEvent=2 for stage 2, plus completeOnFlags)
        //        AND put rubiks_cube / encyclopedia / novel_book into ordinary seller pools so StoryRules boostChance works!
        foreach (var evt in fixRepo.ScheduledVisits)
        {
            if (evt.Id == "sq5_linan_stage_2")
            {
                evt.Time.MinDay = 4;
                evt.Time.MinDaysAfterEvent["sq5_linan_stage_1"] = 2;
                evt.Time.CooldownDays = 1;
                evt.CompleteOnFlags = new List<string> { "sq5_city_2" };
            }
            else if (evt.Id == "sq5_linan_stage_4")
            {
                evt.Time.CooldownDays = 1;
                evt.CompleteOnFlags = new List<string> { "sq5_city_4" };
            }
        }
        // Remove permanent sq5_ended termination on missing stock in sq5_linan_day2 / day4 so retry works cleanly
        foreach (var dlgId in new[] { "sq5_linan_day2", "sq5_linan_day4" })
        {
            if (fixRepo.Dialogues.TryGetValue(dlgId, out var g) && g.Nodes.TryGetValue("no_leave", out var nl))
            {
                nl.OnEnterActions.RemoveAll(a => a.Type == DialogueActionType.SetFlag && a.Target == "sq5_ended");
            }
        }
        // Ensure story_rules boostChance isn't dead code by adding quest items to ordinary seller pools
        if (fixRepo.Customers.TryGetValue("npc_female_001", out var teacher))
        {
            if (!teacher.SellPoolItemIds.Contains("novel_book")) teacher.SellPoolItemIds.Add("novel_book");
            if (!teacher.SellPoolItemIds.Contains("encyclopedia")) teacher.SellPoolItemIds.Add("encyclopedia");
        }
        if (fixRepo.Customers.TryGetValue("npc_child_001", out var child))
        {
            if (!child.SellPoolItemIds.Contains("rubiks_cube")) child.SellPoolItemIds.Add("rubiks_cube");
        }
        // Align pityDays ahead of arrival for rubiks_cube (D3,5,8), encyclopedia (D8,10,12), novel_book (D11,12,13,14)
        foreach (var dir in fixRepo.StoryRules.ItemDirectives)
        {
            if (dir.Id == "sq5_rubiks_cube_supply") dir.PityDays = new List<int> { 3, 5, 8, 11 };
            if (dir.Id == "sq5_encyclopedia_supply") dir.PityDays = new List<int> { 8, 10, 12, 14 };
            if (dir.Id == "sq2_novel_book_supply") dir.PityDays = new List<int> { 11, 12, 13, 14 };
        }

        var baselineRepo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        sb.AppendLine("| Config | Strategy | SQ1% | SQ2% | SQ3% | SQ4% | SQ5% |");
        sb.AppendLine("|---|---|---:|---:|---:|---:|---:|");
        foreach (var (label, rpo) in new[] { ("Current", baselineRepo), ("PatchedSQ2+SQ5", fixRepo) })
        {
            foreach (var strat in new[] { StrategyKind.BlindMindlessSafe25, StrategyKind.BlindFriendlyMorningComm })
            {
                var runs = Enumerable.Range(SeedStart, SeedCount).Select(s => SimulateRun(rpo, s, strat)).ToList();
                sb.AppendLine(
                    $"| {label} | {strat} | {100.0 * runs.Count(r => r.Sq1Stage7Complete) / SeedCount:F0}% | {100.0 * runs.Count(r => r.Sq2Completed) / SeedCount:F0}% | {100.0 * runs.Count(r => r.Sq3EssayReceived) / SeedCount:F0}% | {100.0 * runs.Count(r => r.Sq4Completed) / SeedCount:F0}% | {100.0 * runs.Count(r => r.Sq5Completed) / SeedCount:F0}% |");
            }
        }

        // Verify the structural fix dramatically lifts blind SQ5 completion
        var fixedMorningRuns = Enumerable.Range(SeedStart, SeedCount)
            .Select(s => SimulateRun(fixRepo, s, StrategyKind.BlindFriendlyMorningComm))
            .ToList();
        Assert.True(fixedMorningRuns.Count(r => r.Sq5Completed) >= 85,
            $"Expected patched SQ5 blind completion >= 85%, got {fixedMorningRuns.Count(r => r.Sq5Completed)}%");

        _output.WriteLine(sb.ToString());
    }

    [Fact]
    public void EncounterDirector_100Seeds_BeforeAfterComparisonAndExploitRegression()
    {
        var beforeRepo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        beforeRepo.Config.EncounterDirector.Enabled = false;

        var afterRepo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        afterRepo.Config.EncounterDirector.Enabled = true;

        var personas = new[]
        {
            StrategyKind.BlindMindlessZeroBuf,
            StrategyKind.BlindMindlessSafe25,
            StrategyKind.BlindFriendlyMorningComm,
            StrategyKind.BlindFriendlyInstantToast,
            StrategyKind.BlindConservativeHoarder,
            StrategyKind.OracleNeighborHelpful,
            StrategyKind.AdversarialSingleSkuHoarder,
            StrategyKind.LowCashBaiter
        };

        var beforeResults = new Dictionary<StrategyKind, List<RunTelemetry>>();
        var afterResults = new Dictionary<StrategyKind, List<RunTelemetry>>();

        foreach (var persona in personas)
        {
            beforeResults[persona] = Enumerable.Range(SeedStart, SeedCount)
                .Select(seed => SimulateRun(beforeRepo, seed, persona))
                .ToList();
            afterResults[persona] = Enumerable.Range(SeedStart, SeedCount)
                .Select(seed => SimulateRun(afterRepo, seed, persona))
                .ToList();
        }

        static (double GoodPct, double BankPct, int P10, int P50, int P90, double StockoutPct, double OverflowDayPct, double AvgAge, double Sq1, double Sq2, double Sq3, double Sq4, double Sq5)
            Summarize(List<RunTelemetry> runs)
        {
            double goodPct = 100.0 * runs.Count(r => r.FinalPhase == GamePhase.GoodEnding) / runs.Count;
            double bankPct = 100.0 * runs.Count(r => r.FinalPhase == GamePhase.Bankruptcy) / runs.Count;
            var finals = runs.Select(r => r.FinalCash).OrderBy(x => x).ToArray();
            var allDays = runs.SelectMany(r => r.Days).ToList();
            int buyReq = allDays.Sum(d => d.OrdinaryBuyRequests);
            int buyOut = allDays.Sum(d => d.OrdinaryBuyStockouts);
            double stockoutPct = buyReq > 0 ? 100.0 * buyOut / buyReq : 0.0;
            double overflowDayPct = allDays.Count > 0 ? 100.0 * allDays.Count(d => d.HadPendingOverflow) / allDays.Count : 0.0;
            double avgAge = allDays.Count > 0 ? allDays.Average(d => d.AvgStockAgeDays) : 0.0;
            double sq1 = 100.0 * runs.Count(r => r.Sq1Stage7Complete) / runs.Count;
            double sq2 = 100.0 * runs.Count(r => r.Sq2Completed) / runs.Count;
            double sq3 = 100.0 * runs.Count(r => r.Sq3EssayReceived) / runs.Count;
            double sq4 = 100.0 * runs.Count(r => r.Sq4Completed) / runs.Count;
            double sq5 = 100.0 * runs.Count(r => r.Sq5Completed) / runs.Count;
            return (goodPct, bankPct, Pct(finals, 10), Pct(finals, 50), Pct(finals, 90), stockoutPct, overflowDayPct, avgAge, sq1, sq2, sq3, sq4, sq5);
        }

        var sb = new StringBuilder();
        sb.AppendLine("=== INVENTORY-AWARE ENCOUNTER DIRECTOR: 100-SEED BEFORE vs AFTER (Seeds 1000..1099) ===");
        sb.AppendLine("| Strategy | Mode | GoodEnd% | Bankrupt% | FinalCash P10/P50/P90 | BuyStockout% | OverflowDay% | AvgAgeDays | SQ1% | SQ2% | SQ3% | SQ4% | SQ5% |");
        sb.AppendLine("|---|---|---:|---:|---|---:|---:|---:|---:|---:|---:|---:|---:|");

        foreach (var persona in personas)
        {
            var b = Summarize(beforeResults[persona]);
            var a = Summarize(afterResults[persona]);
            sb.AppendLine(
                $"| {persona} | Before | {b.GoodPct:F0}% | {b.BankPct:F0}% | ¥{b.P10}/¥{b.P50}/¥{b.P90} | {b.StockoutPct:F1}% | {b.OverflowDayPct:F1}% | {b.AvgAge:F2} | {b.Sq1:F0}% | {b.Sq2:F0}% | {b.Sq3:F0}% | {b.Sq4:F0}% | {b.Sq5:F0}% |");
            sb.AppendLine(
                $"| {persona} | After  | {a.GoodPct:F0}% | {a.BankPct:F0}% | ¥{a.P10}/¥{a.P50}/¥{a.P90} | {a.StockoutPct:F1}% | {a.OverflowDayPct:F1}% | {a.AvgAge:F2} | {a.Sq1:F0}% | {a.Sq2:F0}% | {a.Sq3:F0}% | {a.Sq4:F0}% | {a.Sq5:F0}% |");
        }

        sb.AppendLine();
        sb.AppendLine("=== DECISION ATTRIBUTION BREAKDOWN (AFTER, 100-SEED AVERAGES) ===");
        sb.AppendLine("| Strategy | Decisions/Run | ShuffleBag% | DdaBias% | ContextSmartDrop% | NaturalExplore% | StoryDirective% | Pity/Run | QuestProtect/Run | SpatialFilters/Run |");
        sb.AppendLine("|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|");

        foreach (var persona in personas)
        {
            var runs = afterResults[persona];
            int totDec = Math.Max(1, runs.Sum(r => r.DirectorDecisionCount));
            double decPerRun = runs.Average(r => r.DirectorDecisionCount);
            double bagPct = 100.0 * runs.Sum(r => r.ShuffleBagIntentCount) / totDec;
            double ddaPct = 100.0 * runs.Sum(r => r.DdaBiasIntentCount) / totDec;
            double ctxPct = 100.0 * runs.Sum(r => r.ContextSmartDropCount) / totDec;
            double natPct = 100.0 * runs.Sum(r => r.NaturalExploreCount) / totDec;
            double dirPct = 100.0 * runs.Sum(r => r.StoryDirectiveChannelCount) / totDec;
            double pityPerRun = runs.Average(r => r.PityTriggerCount);
            double protectPerRun = runs.Average(r => r.ProtectedFilterEvents);
            double spatialPerRun = runs.Average(r => r.SpatialFilterEvents);
            sb.AppendLine(
                $"| {persona} | {decPerRun:F1} | {bagPct:F1}% | {ddaPct:F1}% | {ctxPct:F1}% | {natPct:F1}% | {dirPct:F1}% | {pityPerRun:F2} | {protectPerRun:F2} | {spatialPerRun:F2} |");
        }

        _output.WriteLine(sb.ToString());

        // Acceptance & Anti-Exploit Gates:
        var afterZeroBuf = Summarize(afterResults[StrategyKind.BlindMindlessZeroBuf]);
        var afterSafe25 = Summarize(afterResults[StrategyKind.BlindMindlessSafe25]);
        var beforeSafe25 = Summarize(beforeResults[StrategyKind.BlindMindlessSafe25]);
        var afterFriendly = Summarize(afterResults[StrategyKind.BlindFriendlyMorningComm]);
        var beforeFriendly = Summarize(beforeResults[StrategyKind.BlindFriendlyMorningComm]);
        var afterOracle = Summarize(afterResults[StrategyKind.OracleNeighborHelpful]);
        var afterHoarder = Summarize(afterResults[StrategyKind.AdversarialSingleSkuHoarder]);
        var afterBaiter = Summarize(afterResults[StrategyKind.LowCashBaiter]);

        // 1. Preserve genuine bankruptcy tension on reckless zero-buffer play.
        Assert.True(afterZeroBuf.BankPct > 0.0,
            $"Expected BlindMindlessZeroBuf Bankrupt% > 0 under Director, got {afterZeroBuf.BankPct:F0}%.");

        // 2. Preserve 100% Oracle GoodEnding & SQ1..SQ5 and high BlindFriendly completion.
        Assert.Equal(100.0, afterOracle.GoodPct);
        Assert.Equal(100.0, afterOracle.Sq1);
        Assert.Equal(100.0, afterOracle.Sq2);
        Assert.Equal(100.0, afterOracle.Sq3);
        Assert.Equal(100.0, afterOracle.Sq4);
        Assert.Equal(100.0, afterOracle.Sq5);
        Assert.True(afterFriendly.Sq2 >= 95.0, $"Expected BlindFriendlyMorningComm SQ2 >= 95%, got {afterFriendly.Sq2:F0}%");
        Assert.True(afterSafe25.Sq2 >= 90.0, $"Expected BlindMindlessSafe25 SQ2 >= 90%, got {afterSafe25.Sq2:F0}%");

        // 3. Tangible player convenience: strictly lower blind stockout rate than legacy scheduler.
        Assert.True(afterFriendly.StockoutPct < beforeFriendly.StockoutPct,
            $"Expected BlindFriendlyMorningComm stockout% ({afterFriendly.StockoutPct:F1}%) < Before ({beforeFriendly.StockoutPct:F1}%).");
        Assert.True(afterSafe25.StockoutPct < beforeSafe25.StockoutPct,
            $"Expected BlindMindlessSafe25 stockout% ({afterSafe25.StockoutPct:F1}%) < Before ({beforeSafe25.StockoutPct:F1}%).");

        // 4. Anti-exploit regression gates:
        //    - Single-SKU high-margin hoarder must NOT outperform disciplined Oracle median cash (and still experiences real stockout friction).
        Assert.True(afterHoarder.P50 <= afterOracle.P50,
            $"AdversarialSingleSkuHoarder P50 (¥{afterHoarder.P50}) should not beat Oracle P50 (¥{afterOracle.P50}).");
        Assert.True(afterHoarder.StockoutPct >= 15.0,
            $"AdversarialSingleSkuHoarder should still face >= 15% stockout friction, got {afterHoarder.StockoutPct:F1}%.");

        //    - Low-cash DDA baiter must still face real bankruptcy risk (> 0%) and trail disciplined friendly play in median cash.
        Assert.True(afterBaiter.BankPct > 0.0,
            $"LowCashBaiter must retain real bankruptcy risk (> 0%), got {afterBaiter.BankPct:F0}%.");
        Assert.True(afterBaiter.P50 < afterFriendly.P50,
            $"LowCashBaiter P50 (¥{afterBaiter.P50}) should trail disciplined BlindFriendlyMorningComm P50 (¥{afterFriendly.P50}).");

        //    - Verify decision attribution telemetry is actively populated on After runs.
        Assert.True(afterResults[StrategyKind.BlindFriendlyMorningComm].All(r => r.DirectorDecisionCount > 0));
    }

    private static void AppendStoryletHeatmap(
        StringBuilder sb,
        string title,
        List<RunTelemetry> runs,
        GameDataRepository repo)
    {
        sb.AppendLine();
        sb.AppendLine($"--- STORYLET DAILY TRIGGER HEATMAP (% of 100 seeds): {title} ---");
        sb.Append("| EventId | Arc | D01 | D02 | D03 | D04 | D05 | D06 | D07 | D08 | D09 | D10 | D11 | D12 | D13 | D14 | D15 | Total% |");
        sb.AppendLine();
        sb.Append("|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|");
        sb.AppendLine();

        foreach (var evt in repo.ScheduledVisits)
        {
            var counts = new int[TotalDays + 1];
            int everTriggered = 0;
            foreach (var run in runs)
            {
                bool seen = false;
                foreach (var day in run.Days)
                {
                    if (day.TriggeredStoryEventIds.Contains(evt.Id))
                    {
                        counts[day.Day]++;
                        seen = true;
                    }
                }
                if (seen) everTriggered++;
            }

            sb.Append($"| {evt.Id} | {evt.StoryArcId} |");
            for (int d = 1; d <= TotalDays; d++)
            {
                sb.Append(counts[d] > 0 ? $" {counts[d]} |" : " . |");
            }
            sb.AppendLine($" {everTriggered}% |");
        }

        // Total story events per day row
        sb.Append("| **SUM Story Events/Run** | all |");
        for (int d = 1; d <= TotalDays; d++)
        {
            var dayList = runs.Select(r => r.Days.FirstOrDefault(x => x.Day == d)).Where(x => x is not null).Cast<DayTelemetry>().ToList();
            double avg = dayList.Count > 0 ? dayList.Average(x => x.StoryVisits) : 0.0;
            sb.Append($" {avg:F2} |");
        }
        sb.AppendLine($" {runs.Average(r => r.Days.Sum(x => x.StoryVisits)):F1} |");
    }

    private static RunTelemetry SimulateRun(GameDataRepository repo, int seed, StrategyKind strategy)
    {
        var session = new GameSession(repo);
        session.StartNewGame(seed);

        var run = new RunTelemetry
        {
            Seed = seed,
            Strategy = strategy,
            MinCashEver = session.State.Cash
        };

        var recentToasts = new List<string>();
        var unreadUnlockToasts = new Queue<string>();
        var explicitlyRequestedMissingItems = new HashSet<string>(StringComparer.Ordinal);
        bool counterHasBoughtItem = false;

        session.NotificationRaised += n =>
        {
            recentToasts.Add(n.Text);
            if (recentToasts.Count > 12) recentToasts.RemoveAt(0);
            if (n.Text.StartsWith("解锁新委托", StringComparison.Ordinal))
            {
                unreadUnlockToasts.Enqueue(n.Text);
            }
        };

        DayTelemetry? currentDay = null;
        string? lastRecordedStoryVisitId = null;
        string? lastRecordedTraceVisitKey = null;

        void ObserveDirectorTrace()
        {
            var trace = session.Director.LastDecisionTrace;
            if (trace is null) return;
            string key = $"{trace.Day}:{trace.VisitId}:{trace.QueueSlot}";
            if (string.Equals(lastRecordedTraceVisitKey, key, StringComparison.Ordinal)) return;
            lastRecordedTraceVisitKey = key;

            run.DirectorDecisionCount++;
            if (string.Equals(trace.IntentReason, "ShuffleBag", StringComparison.Ordinal))
            {
                run.ShuffleBagIntentCount++;
            }
            else if (trace.IntentReason.StartsWith("Dda", StringComparison.Ordinal))
            {
                run.DdaBiasIntentCount++;
            }

            if (string.Equals(trace.PoolChannel, "ContextSmartDrop", StringComparison.Ordinal) ||
                string.Equals(trace.PoolChannel, "Day1Ftue", StringComparison.Ordinal))
            {
                run.ContextSmartDropCount++;
            }
            else if (string.Equals(trace.PoolChannel, "NaturalExploration", StringComparison.Ordinal))
            {
                run.NaturalExploreCount++;
            }
            else if (trace.PoolChannel.StartsWith("StoryDirective", StringComparison.Ordinal) ||
                     string.Equals(trace.PoolChannel, "CommissionHardPity", StringComparison.Ordinal))
            {
                run.StoryDirectiveChannelCount++;
            }

            if (!string.IsNullOrEmpty(trace.PityTriggered))
            {
                run.PityTriggerCount++;
            }
            if (trace.ProtectedFilteredOutCount > 0)
            {
                run.ProtectedFilterEvents++;
            }
            if (trace.SpatialFilteredOutCount > 0)
            {
                run.SpatialFilterEvents++;
            }
        }

        void EnsureDayRecord()
        {
            if (currentDay is null || currentDay.Day != session.State.Day)
            {
                currentDay = new DayTelemetry
                {
                    Day = session.State.Day,
                    MinIntraDayCash = session.State.Cash
                };
                run.Days.Add(currentDay);
            }
            if (session.State.Cash < currentDay.MinIntraDayCash)
            {
                currentDay.MinIntraDayCash = session.State.Cash;
            }
            if (session.State.Cash < repo.Config.DailyUtilityCost)
            {
                currentDay.HitUtilityWarnIntraDay = true;
            }
            if (session.State.Cash < run.MinCashEver)
            {
                run.MinCashEver = session.State.Cash;
            }
        }

        int safety = 0;
        while (session.State.Phase != GamePhase.GoodEnding &&
               session.State.Phase != GamePhase.Bankruptcy &&
               safety++ < 10000)
        {
            EnsureDayRecord();

            if (session.State.Phase == GamePhase.MorningBriefing)
            {
                StoreCounterItemSilently(session);
                ClaimReadyCommissionsIfPossible(session);

                int commClicks = HandleMorningCommissions(
                    session,
                    strategy,
                    explicitlyRequestedMissingItems,
                    unreadUnlockToasts);
                currentDay!.TotalClicksAndDrags += commClicks;
                currentDay.TradeAndManageOps += commClicks;

                // Click '开门'
                session.OpenShopForToday();
                currentDay.TotalClicksAndDrags += 1;
                currentDay.DailyGateClicks += 1;
                EnsureDayRecord();
            }
            else if (session.IsAwaitingCloseShop)
            {
                session.CloseShopForToday();
                currentDay!.TotalClicksAndDrags += 1;
                currentDay.DailyGateClicks += 1;
                EnsureDayRecord();
            }
            else if (session.IsInPostTradeDialogue)
            {
                // Shipped ShopView.Trade.cs auto-flushes ordinary farewell lines to TradeFeed toast (0 blocking clicks).
                session.AdvancePostTradeDialogue();
            }
            else if (session.State.Phase == GamePhase.CustomerServe ||
                     (session.State.Phase == GamePhase.AfterHours && session.ActiveDialogue is not null))
            {
                var visit = session.State.CurrentVisit!;
                if (visit.Kind == VisitKind.StoryDialogue && session.ActiveDialogue is not null)
                {
                    if (!string.Equals(lastRecordedStoryVisitId, visit.VisitId, StringComparison.Ordinal))
                    {
                        lastRecordedStoryVisitId = visit.VisitId;
                        currentDay!.StoryVisits++;
                        if (!string.IsNullOrWhiteSpace(visit.ScheduledEventId))
                        {
                            currentDay.TriggeredStoryEventIds.Add(visit.ScheduledEventId);
                        }
                    }

                    var dlg = session.ActiveDialogue;
                    if (dlg.Choices.Count == 0)
                    {
                        // Remember visible cues when characters ask for items on screen (non-spoiler human memory)
                        ObserveForegroundDialogueCue(dlg.CurrentNode.Text, explicitlyRequestedMissingItems);
                        session.AdvanceDialogue();
                        currentDay!.TotalClicksAndDrags += 1;
                        currentDay.StoryDialogueClicks += 1;
                        EnsureDayRecord();
                        if (session.CanManageInventory)
                        {
                            int midCommClicks = HandleMidDayCommissions(
                                session,
                                strategy,
                                unreadUnlockToasts);
                            currentDay.TotalClicksAndDrags += midCommClicks;
                            currentDay.TradeAndManageOps += midCommClicks;
                        }
                    }
                    else
                    {
                        ObserveForegroundDialogueCue(dlg.CurrentNode.Text, explicitlyRequestedMissingItems);
                        var binding = NarrativeRunner.TryResolveStoryTrade(dlg, visit.VisitId);
                        int chosenIndex = strategy == StrategyKind.OracleNeighborHelpful
                            ? PickOracleChoice(session, dlg.Choices)
                            : PickBlindChoice(BuildForegroundSnapshot(session, recentToasts), strategy, explicitlyRequestedMissingItems);

                        var chosen = dlg.Choices[chosenIndex];
                        if (binding is not null)
                        {
                            if (chosen.Index == binding.AcceptChoice.Index)
                            {
                                if (binding.Direction == StoryTradeDirection.SellToNpc)
                                {
                                    if (counterHasBoughtItem)
                                    {
                                        currentDay!.CounterClutterClearDrags += 1;
                                        currentDay.TotalClicksAndDrags += 1;
                                        currentDay.TradeAndManageOps += 1;
                                        counterHasBoughtItem = false;
                                    }
                                    // Drag quantity items onto counter + click Trade
                                    currentDay!.TotalClicksAndDrags += binding.Quantity + 1;
                                    currentDay.TradeAndManageOps += binding.Quantity + 1;
                                }
                                else
                                {
                                    // BuyFromNpc: click Trade; auto-shelves into cabinet unless compact 6x5 cabinet is full
                                    currentDay!.TotalClicksAndDrags += 1;
                                    currentDay.TradeAndManageOps += 1;
                                    var (sw, sh) = session.Economy.GetItemFootprint(session.Data, binding.ItemId);
                                    bool cabHasRoom = session.Economy.TryFindFreeSlot(session.State, sw, sh, out _, out _);
                                    if (!cabHasRoom) counterHasBoughtItem = true;
                                }
                            }
                            else
                            {
                                // 2-click Decline confirmation on story counter trade
                                currentDay!.TotalClicksAndDrags += 2;
                                currentDay.TradeAndManageOps += 1;
                                currentDay.DeclineConfirmExtraClicks += 1;
                                if (!binding.AcceptChoice.IsAvailable && !string.IsNullOrWhiteSpace(binding.ItemId))
                                {
                                    explicitlyRequestedMissingItems.Add(binding.ItemId);
                                }
                            }
                        }
                        else
                        {
                            currentDay!.TotalClicksAndDrags += 1;
                            currentDay.StoryDialogueClicks += 1;
                        }

                        session.SelectDialogueChoice(chosenIndex);
                        EnsureDayRecord();

                        // If strategy reacts immediately to mid-day toast unlocks or oracle commissions
                        if (session.CanManageInventory)
                        {
                            int midCommClicks = HandleMidDayCommissions(
                                session,
                                strategy,
                                unreadUnlockToasts);
                            currentDay.TotalClicksAndDrags += midCommClicks;
                            currentDay.TradeAndManageOps += midCommClicks;
                        }
                    }
                }
                else
                {
                    ObserveDirectorTrace();
                    currentDay!.OrdinaryVisits++;
                    if (visit.Kind == VisitKind.TradeBuyFromShop && visit.RequestItemId is not null)
                    {
                        currentDay.OrdinaryBuyRequests++;
                        bool hasStock = session.Economy.GetItemCount(session.State, visit.RequestItemId) > 0;
                        if (!hasStock)
                        {
                            currentDay.OrdinaryBuyStockouts++;
                        }

                        bool wantSell = hasStock && DecideSellToOrdinary(
                            session,
                            BuildForegroundSnapshot(session, recentToasts),
                            strategy);

                        if (wantSell && TryStageAndSell(session, visit.RequestItemId))
                        {
                            if (counterHasBoughtItem)
                            {
                                currentDay.CounterClutterClearDrags += 1;
                                currentDay.TotalClicksAndDrags += 1;
                                currentDay.TradeAndManageOps += 1;
                                counterHasBoughtItem = false;
                            }
                            // 1 drag cabinet->counter + 1 Trade click
                            currentDay.TotalClicksAndDrags += 2;
                            currentDay.TradeAndManageOps += 2;
                        }
                        else
                        {
                            session.DeclineCurrentTrade();
                            currentDay.OrdinaryDeclines++;
                            // Shipped ShopView.Trade.cs: out-of-stock buyer declines in 1 click; in-stock keeps 2-click arming
                            if (!hasStock)
                            {
                                currentDay.TotalClicksAndDrags += 1;
                                currentDay.TradeAndManageOps += 1;
                            }
                            else
                            {
                                currentDay.TotalClicksAndDrags += 2;
                                currentDay.TradeAndManageOps += 1;
                                currentDay.DeclineConfirmExtraClicks += 1;
                            }
                        }
                    }
                    else if (visit.Kind == VisitKind.TradeSellToShop && visit.OfferItemId is not null)
                    {
                        StoreCounterItemSilently(session);
                        bool wantBuy = DecideBuyFromOrdinary(
                            session,
                            BuildForegroundSnapshot(session, recentToasts),
                            strategy);

                        var (w, h) = session.Economy.GetItemFootprint(session.Data, visit.OfferItemId);
                        bool hasSpace = session.Economy.TryFindFreeSlot(session.State, w, h, out _, out _);

                        if (wantBuy && session.State.CounterItem is null && hasSpace && session.State.Cash >= visit.FixedPrice)
                        {
                            var buyRes = session.BuyFromCurrentCustomer();
                            if (buyRes.Success)
                            {
                                // Shipped ShopView.Trade.cs auto-shelves bought items into cabinet when space exists
                                StoreCounterItemSilently(session);
                                if (session.State.CounterItem is not null)
                                {
                                    counterHasBoughtItem = true;
                                }
                                currentDay.TotalClicksAndDrags += 1;
                                currentDay.TradeAndManageOps += 1;
                            }
                            else
                            {
                                session.DeclineCurrentTrade();
                                currentDay.OrdinaryDeclines++;
                                currentDay.TotalClicksAndDrags += 2;
                                currentDay.TradeAndManageOps += 1;
                                currentDay.DeclineConfirmExtraClicks += 1;
                            }
                        }
                        else
                        {
                            session.DeclineCurrentTrade();
                            currentDay.OrdinaryDeclines++;
                            currentDay.TotalClicksAndDrags += 2;
                            currentDay.TradeAndManageOps += 1;
                            currentDay.DeclineConfirmExtraClicks += 1;
                        }
                    }
                    else
                    {
                        session.DeclineCurrentTrade();
                        currentDay.OrdinaryDeclines++;
                        currentDay.TotalClicksAndDrags += 2;
                        currentDay.TradeAndManageOps += 1;
                        currentDay.DeclineConfirmExtraClicks += 1;
                    }
                    EnsureDayRecord();
                }
            }
            else if (session.State.Phase == GamePhase.ClosingSettlement)
            {
                EnsureDayRecord();
                currentDay!.EndCash = session.State.Cash;
                currentDay.HitUtilityWarnEndOfDay = session.State.Cash < repo.Config.DailyUtilityCost;
                int totalCells = Math.Max(1, session.Economy.GetTotalCellCount(session.State));
                int warehouseCells = session.Economy.GetOccupiedCellCount(session.State);
                int memorialCells = session.State.MemorialItems.Count; // 1x1 each in StorageLayout cabinet
                currentDay.CoreWarehouseOccupancy = (double)warehouseCells / totalCells;
                currentDay.VisualCabinetOccupancy = Math.Min(1.0, (double)(warehouseCells + memorialCells) / totalCells);
                currentDay.HadPendingOverflow = session.State.PendingDeliveryItemIds.Count > 0;
                var ages = new List<int>();
                foreach (var w in session.State.WarehouseItems)
                {
                    if (w.AcquiredDay > 0) ages.Add(Math.Max(0, session.State.Day - w.AcquiredDay));
                }
                if (session.State.CounterItem is { AcquiredDay: > 0 } cnt)
                {
                    ages.Add(Math.Max(0, session.State.Day - cnt.AcquiredDay));
                }
                currentDay.AvgStockAgeDays = ages.Count > 0 ? ages.Average() : 0.0;
                currentDay.MaxStockAgeDays = ages.Count > 0 ? ages.Max() : 0;

                bool hadNightEvents = session.HasPendingPostSettlementEvents();
                session.ProceedFromSettlement();
                currentDay.TotalClicksAndDrags += 1;
                currentDay.DailyGateClicks += 1;
                if (!hadNightEvents && session.IsAwaitingEndDay)
                {
                    // Shipped OverlaysView.cs directly ends empty nights on SettlementProceedButton press (0 extra clicks).
                    session.EndDay();
                }
            }
            else if (session.IsAwaitingEndDay)
            {
                // End-of-day cash may change during AfterHours (e.g. sq3_simin_shop -¥2)
                if (currentDay is not null && currentDay.Day == session.State.Day)
                {
                    currentDay.EndCash = session.State.Cash;
                    currentDay.HitUtilityWarnEndOfDay = session.State.Cash < repo.Config.DailyUtilityCost;
                    currentDay.TotalClicksAndDrags += 1;
                    currentDay.DailyGateClicks += 1;
                }
                session.EndDay();
            }
        }

        run.FinalPhase = session.State.Phase;
        run.FinalDay = session.State.Day;
        run.FinalCash = session.State.Cash;
        run.Sq1Stage6Memorial = session.State.Story.HasFlag("sq1_completed");
        run.Sq1Stage7Complete = session.State.Story.HasFlag("sq1_completed") && session.State.Story.HasFlag("sq1_stage_7");
        run.Sq2Completed = session.State.Story.HasFlag("sq2_completed");
        run.Sq2MaxStage = session.State.Story.HasFlag("sq2_completed") ? 5
            : session.State.Story.HasFlag("sq2_stage_4") ? 4
            : session.State.Story.HasFlag("sq2_stage_3") ? 3
            : session.State.Story.HasFlag("sq2_stage_2") ? 2
            : session.State.Story.HasFlag("sq2_stage_1") ? 1 : 0;
        run.Sq3CandyGift = session.State.Story.HasFlag("sq3_candy_gift");
        run.Sq3CandySale = session.State.Story.HasFlag("sq3_candy_sale");
        run.Sq3EssayReceived = session.State.Story.HasFlag("sq3_essay_received");
        run.Sq3EndedEarly = session.State.Story.HasFlag("sq3_simin_ended");
        run.Sq4Completed = session.State.Story.HasFlag("sq4_completed");
        run.Sq4ToySales = session.State.Story.GetFlag("sq4_toy_sales");
        run.Sq5Completed = session.State.Story.HasFlag("sq5_completed");
        run.Sq5EndedEarly = session.State.Story.HasFlag("sq5_ended");
        run.Sq5MaxStage = session.State.Story.HasFlag("sq5_completed") ? 5
            : session.State.Story.HasFlag("sq5_city_4") ? 4
            : session.State.Story.HasFlag("sq5_city_3") ? 3
            : session.State.Story.HasFlag("sq5_city_2") ? 2
            : session.State.Story.HasFlag("sq5_city_1") ? 1 : 0;

        return run;
    }

    private static ForegroundSnapshot BuildForegroundSnapshot(GameSession session, List<string> recentToasts)
    {
        var visit = session.State.CurrentVisit;
        var offerDef = visit?.OfferItemId is not null ? session.Data.GetItem(visit.OfferItemId) : null;
        var reqDef = visit?.RequestItemId is not null ? session.Data.GetItem(visit.RequestItemId) : null;

        var visibleChoices = session.ActiveDialogue is null
            ? Array.Empty<ForegroundChoice>()
            : session.ActiveDialogue.Choices
                .Select(c => new ForegroundChoice(c.Index, c.Definition.Text, c.IsAvailable, c.NetCashDelta, c.UnavailableKind))
                .ToArray();

        return new ForegroundSnapshot
        {
            Day = session.State.Day,
            Cash = session.State.Cash,
            UtilityCost = session.Data.Config.DailyUtilityCost,
            Phase = session.State.Phase,
            Period = session.State.Period,
            VisitKind = visit?.Kind,
            VisitCustomerName = visit?.DisplayName,
            OfferItemId = visit?.OfferItemId,
            RequestItemId = visit?.RequestItemId,
            FixedPrice = visit?.FixedPrice ?? 0,
            OfferBuyPrice = offerDef?.BuyPrice ?? 0,
            OfferSellPrice = offerDef?.SellPrice ?? 0,
            RequestSellPrice = reqDef?.SellPrice ?? 0,
            StockCounts = session.Economy.GetStockCountsByItemId(session.State, includeCounter: true, includePending: true),
            VisibleAvailableRecipes = session.Commissions.GetAvailableRecipes(session.State, session.Data),
            ActiveCommissionRecipeIds = session.State.ActiveCommissions.Where(c => !c.Claimed).Select(c => c.RecipeId).ToHashSet(StringComparer.Ordinal),
            DialogueSpeaker = session.ActiveDialogue?.CurrentNode.Speaker,
            DialogueText = session.ActiveDialogue?.CurrentNode.Text,
            VisibleChoices = visibleChoices,
            RecentToastTexts = recentToasts.ToArray()
        };
    }

    private static void ObserveForegroundDialogueCue(string? text, HashSet<string> requestedItems)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        if (text.Contains("白酒", StringComparison.Ordinal)) requestedItems.Add("baijiu");
        if (text.Contains("两本书", StringComparison.Ordinal) || text.Contains("两本", StringComparison.Ordinal)) requestedItems.Add("novel_book");
        if (text.Contains("魔方", StringComparison.Ordinal) || text.Contains("城里的东西", StringComparison.Ordinal)) requestedItems.Add("rubiks_cube");
        if (text.Contains("城里的书", StringComparison.Ordinal) || text.Contains("百科全书", StringComparison.Ordinal)) requestedItems.Add("encyclopedia");
    }

    private static int HandleMorningCommissions(
        GameSession session,
        StrategyKind strategy,
        HashSet<string> foregroundCues,
        Queue<string> unreadUnlockToasts)
    {
        if (strategy is StrategyKind.BlindMindlessZeroBuf or StrategyKind.BlindMindlessSafe25 or StrategyKind.LowCashBaiter)
        {
            return 0;
        }

        if (strategy == StrategyKind.AdversarialSingleSkuHoarder)
        {
            // Exploiter crafts high-margin working_radio / cloth_shoes when available, skipping story supply orders.
            int craftedDispatches = 0;
            foreach (var cid in new[] { "comm_fix_radio", "comm_cloth_shoes" })
            {
                if (session.State.ActiveCommissions.Any(c => !c.Claimed && c.RecipeId == cid)) continue;
                var check = session.Commissions.CanStartCommission(session.State, session.Data, cid);
                if (check.Success && session.State.Cash - session.Data.Commissions[cid].Fee >= session.Data.Config.DailyUtilityCost + 5)
                {
                    if (session.StartCommission(cid).Success) craftedDispatches++;
                }
            }
            return craftedDispatches > 0 ? 2 + craftedDispatches * 2 : 0;
        }

        if (strategy == StrategyKind.OracleNeighborHelpful)
        {
            return RunOracleCommissions(session);
        }

        int dispatches = 0;
        var recipes = session.Commissions.GetAvailableRecipes(session.State, session.Data);
        var activeIds = session.State.ActiveCommissions.Where(c => !c.Claimed).Select(c => c.RecipeId).ToHashSet(StringComparer.Ordinal);
        int buffer = strategy == StrategyKind.BlindConservativeHoarder ? 80 : 35;

        // Foreground-only player scans visible unlocked recipes in OverlaysView -> 委托 tab
        foreach (var recipe in recipes)
        {
            if (activeIds.Contains(recipe.Id)) continue;
            var check = session.Commissions.CanStartCommission(session.State, session.Data, recipe.Id);
            if (!check.Success) continue;
            if (session.State.Cash - recipe.Fee < buffer) continue;

            bool shouldDispatch = false;
            if (recipe.Inputs.Count == 0)
            {
                // 0-input supply order (e.g. baijiu restock, novel_book bundle, rubiks_cube, encyclopedia)
                int currentOwned = session.Economy.GetItemCount(session.State, recipe.OutputItemId);
                int desiredQty = Math.Max(1, recipe.OutputQuantity);
                if (strategy is StrategyKind.BlindFriendlyMorningComm or StrategyKind.BlindFriendlyInstantToast)
                {
                    // Friendly player who checks the Commissions tab in the morning sees a newly visible
                    // supply order and places it if they currently have less than the order's output batch
                    // (except hoarding endless baijiu if already stocked)
                    if (currentOwned < desiredQty && (recipe.OutputItemId != "baijiu" || currentOwned == 0))
                    {
                        shouldDispatch = true;
                    }
                }
                else if (strategy == StrategyKind.BlindConservativeHoarder)
                {
                    // Conservative player only places supply orders for items someone explicitly asked for AND stock is 0
                    if (currentOwned == 0 && foregroundCues.Contains(recipe.OutputItemId))
                    {
                        shouldDispatch = true;
                    }
                }
            }
            else
            {
                // Material-input crafting (shoes / radio / flashlight)
                if (recipe.Id is "comm_fix_radio" or "comm_cloth_shoes")
                {
                    if (strategy != StrategyKind.BlindConservativeHoarder || session.State.Cash - recipe.Fee >= 100)
                    {
                        shouldDispatch = true;
                    }
                }
            }

            if (shouldDispatch && session.StartCommission(recipe.Id).Success)
            {
                dispatches++;
                activeIds.Add(recipe.Id);
            }
        }

        unreadUnlockToasts.Clear();
        // Open tab (1) + 2 clicks per dispatch (派发 -> 确认派发) + Close tab (1)
        return dispatches > 0 ? 2 + dispatches * 2 : 0;
    }

    private static int HandleMidDayCommissions(
        GameSession session,
        StrategyKind strategy,
        Queue<string> unreadUnlockToasts)
    {
        if (strategy == StrategyKind.OracleNeighborHelpful)
        {
            return RunOracleCommissions(session);
        }

        if (strategy != StrategyKind.BlindFriendlyInstantToast || unreadUnlockToasts.Count == 0)
        {
            return 0;
        }

        int dispatches = 0;
        var recipes = session.Commissions.GetAvailableRecipes(session.State, session.Data);
        var activeIds = session.State.ActiveCommissions.Where(c => !c.Claimed).Select(c => c.RecipeId).ToHashSet(StringComparer.Ordinal);

        while (unreadUnlockToasts.Count > 0)
        {
            var toast = unreadUnlockToasts.Dequeue();
            foreach (var recipe in recipes)
            {
                if (!toast.Contains(recipe.Title, StringComparison.Ordinal)) continue;
                if (activeIds.Contains(recipe.Id)) continue;
                if (recipe.Inputs.Count > 0) continue;
                int owned = session.Economy.GetItemCount(session.State, recipe.OutputItemId);
                if (owned >= Math.Max(1, recipe.OutputQuantity)) continue;
                if (session.State.Cash - recipe.Fee < session.Data.Config.DailyUtilityCost) continue;
                if (session.StartCommission(recipe.Id).Success)
                {
                    dispatches++;
                    activeIds.Add(recipe.Id);
                }
            }
        }

        return dispatches > 0 ? 2 + dispatches * 2 : 0;
    }

    private static bool DecideBuyFromOrdinary(GameSession session, ForegroundSnapshot fg, StrategyKind strategy)
    {
        if (string.IsNullOrWhiteSpace(fg.OfferItemId)) return false;

        if (strategy == StrategyKind.OracleNeighborHelpful)
        {
            bool needQuest = IsOracleQuestItemNeeded(session, fg.OfferItemId);
            if (fg.Day >= 14 && !needQuest) return false;
            int buf = needQuest ? fg.UtilityCost + 2 : fg.UtilityCost + 8;
            return fg.Cash - fg.FixedPrice >= buf;
        }

        return strategy switch
        {
            StrategyKind.BlindMindlessZeroBuf => fg.Cash >= fg.FixedPrice,
            StrategyKind.BlindMindlessSafe25 => fg.Cash - fg.FixedPrice >= fg.UtilityCost,
            StrategyKind.BlindFriendlyMorningComm or StrategyKind.BlindFriendlyInstantToast =>
                fg.Day <= 14 && fg.Cash - fg.FixedPrice >= fg.UtilityCost + 10,
            StrategyKind.BlindConservativeHoarder =>
                fg.Day <= 13 &&
                fg.Cash - fg.FixedPrice >= 75 &&
                (fg.OfferSellPrice - fg.OfferBuyPrice >= 10 || fg.StockCounts.GetValueOrDefault(fg.OfferItemId) == 0),
            StrategyKind.AdversarialSingleSkuHoarder =>
                // Attempts to concentrate shelf exclusively into highest-margin SKUs (>= ¥11 margin or radio/shoes inputs)
                // while keeping narrow SKU diversity to try farming buyer inventory bias.
                fg.Day <= 14 &&
                fg.Cash - fg.FixedPrice >= fg.UtilityCost + 6 &&
                (fg.OfferSellPrice - fg.OfferBuyPrice >= 11 || fg.OfferItemId is "broken_radio" or "cloth_bundle"),
            StrategyKind.LowCashBaiter =>
                // Actively spends cash down into the low-cash DDA zone (< UtilityCost * 1.5) whenever cash is above
                // UtilityCost - 5, trying to farm low-cash buyer bias into risk-free high turnover.
                fg.Day <= 14 &&
                fg.Cash >= fg.FixedPrice &&
                fg.Cash >= fg.UtilityCost - 5,
            _ => false
        };
    }

    private static bool DecideSellToOrdinary(GameSession session, ForegroundSnapshot fg, StrategyKind strategy)
    {
        if (string.IsNullOrWhiteSpace(fg.RequestItemId)) return false;

        if (strategy == StrategyKind.OracleNeighborHelpful)
        {
            if (!session.State.Story.HasFlag("sq2_completed") &&
                ((fg.RequestItemId == "baijiu" && !session.State.Story.HasFlag("sq2_stage_4") && fg.StockCounts.GetValueOrDefault("baijiu") <= 2) ||
                 (fg.RequestItemId == "novel_book" && fg.StockCounts.GetValueOrDefault("novel_book") <= 2)))
            {
                return false;
            }
            if (!session.State.Story.HasFlag("sq5_ended") &&
                ((fg.RequestItemId == "rubiks_cube" && !session.State.Story.HasFlag("sq5_city_2")) ||
                 (fg.RequestItemId == "encyclopedia" && !session.State.Story.HasFlag("sq5_city_4"))) &&
                fg.StockCounts.GetValueOrDefault(fg.RequestItemId) <= 1)
            {
                return false;
            }
            return true;
        }

        if (strategy == StrategyKind.BlindConservativeHoarder)
        {
            // Conservative hoarder clings to last copy of collectibles/story-feeling items when cash is comfortable
            bool keepLastCopy = fg.StockCounts.GetValueOrDefault(fg.RequestItemId) <= 1 &&
                                fg.Cash >= 60 &&
                                fg.RequestItemId is "wooden_toy" or "baijiu" or "novel_book" or "rubiks_cube" or "encyclopedia" or "broken_radio" or "radio_parts";
            return !keepLastCopy;
        }

        // Mindless & foreground friendly sell to any ordinary buyer who asks (no hidden flag reservation!)
        return true;
    }

    private static int PickBlindChoice(
        ForegroundSnapshot fg,
        StrategyKind strategy,
        HashSet<string> requestedItems)
    {
        var available = fg.VisibleChoices.Where(c => c.IsAvailable).ToList();
        if (available.Count == 0) return 0;

        if (strategy is StrategyKind.BlindMindlessZeroBuf or StrategyKind.BlindMindlessSafe25 or StrategyKind.LowCashBaiter or StrategyKind.AdversarialSingleSkuHoarder)
        {
            if (strategy is StrategyKind.BlindMindlessSafe25 or StrategyKind.AdversarialSingleSkuHoarder)
            {
                int safeFloor = fg.Phase == GamePhase.AfterHours ? 0 : fg.UtilityCost;
                var safe = available.FirstOrDefault(c => fg.Cash + c.NetCashDelta >= safeFloor);
                if (safe is not null) return safe.Index;
            }
            return available[0].Index;
        }

        // Foreground friendly & conservative pick purely from visible choice wording & cash delta
        bool alreadyPaidUtilityToday = fg.Phase == GamePhase.AfterHours;
        int minCashAfter = alreadyPaidUtilityToday
            ? 0
            : (strategy == StrategyKind.BlindConservativeHoarder ? 50 : fg.UtilityCost);

        int ScoreVisibleChoice(ForegroundChoice c)
        {
            var txt = c.Text;
            bool looksRefusal = txt.Contains("暂不", StringComparison.Ordinal) ||
                                txt.Contains("不收", StringComparison.Ordinal) ||
                                txt.Contains("算了", StringComparison.Ordinal) ||
                                txt.Contains("没找着", StringComparison.Ordinal) ||
                                txt.Contains("没补", StringComparison.Ordinal) ||
                                txt.Contains("没凑齐", StringComparison.Ordinal) ||
                                txt.Contains("还没寻到", StringComparison.Ordinal) ||
                                txt.Contains("缺货", StringComparison.Ordinal) ||
                                txt.Contains("断货", StringComparison.Ordinal) ||
                                txt.Contains("没有白酒", StringComparison.Ordinal) ||
                                txt.Contains("暂且作罢", StringComparison.Ordinal);

            int score = looksRefusal ? -100 : 100;
            if (c.NetCashDelta < 0 && fg.Cash + c.NetCashDelta < minCashAfter)
            {
                // Still allow ¥2 lollipop order if cash >= utility
                if (!(c.NetCashDelta >= -5 && fg.Cash + c.NetCashDelta >= fg.UtilityCost))
                {
                    score -= 300;
                }
            }
            if (c.NetCashDelta > 0) score += 20;
            return score;
        }

        return available.OrderByDescending(ScoreVisibleChoice).ThenBy(c => c.Index).First().Index;
    }

    private static int PickOracleChoice(GameSession session, List<EvaluatedChoice> choices)
    {
        var available = choices.Where(c => c.IsAvailable).ToList();
        if (available.Count == 0) return 0;

        int Score(EvaluatedChoice c)
        {
            int score = 0;
            foreach (var act in c.Definition.Actions)
            {
                switch (act.Type)
                {
                    case DialogueActionType.SetFlag when act.Target == "sq2_completed": score += 1000; break;
                    case DialogueActionType.SetFlag when act.Target.StartsWith("sq2_stage_", StringComparison.Ordinal): score += 800; break;
                    case DialogueActionType.GiveMemorial: score += 500; break;
                    case DialogueActionType.StartCommission when act.Target == "comm_snack_order": score += 300; break;
                    case DialogueActionType.RecordNeighborHelp: score += 100 * Math.Max(1, act.Amount); break;
                    case DialogueActionType.AdjustCash when act.Amount > 0: score += act.Amount; break;
                    case DialogueActionType.AdjustCash when act.Amount < 0: score += (session.State.Cash + act.Amount >= 30) ? -5 : -500; break;
                }
            }
            return score;
        }

        return available.OrderByDescending(Score).ThenBy(c => c.Index).First().Index;
    }

    private static bool IsOracleQuestItemNeeded(GameSession session, string itemId)
    {
        return (itemId == "baijiu" && !session.State.Story.HasFlag("sq2_stage_4") && !session.State.Story.HasFlag("sq2_completed") &&
                session.Economy.GetItemCount(session.State, "baijiu") == 0 &&
                !session.State.ActiveCommissions.Any(c => !c.Claimed && c.RecipeId == "comm_baijiu_restock"))
            || (itemId == "novel_book" && session.State.Story.HasFlag("sq2_stage_4") && !session.State.Story.HasFlag("sq2_completed") &&
                session.Economy.GetItemCount(session.State, "novel_book") < 2 &&
                !session.State.ActiveCommissions.Any(c => !c.Claimed && c.RecipeId == "comm_book_bundle"))
            || (itemId == "rubiks_cube" && session.State.Story.HasFlag("sq5_city_1") && !session.State.Story.HasFlag("sq5_city_2") && !session.State.Story.HasFlag("sq5_ended") &&
                session.Economy.GetItemCount(session.State, "rubiks_cube") == 0 &&
                !session.State.ActiveCommissions.Any(c => !c.Claimed && c.RecipeId == "comm_city_cube"))
            || (itemId == "encyclopedia" && session.State.Story.HasFlag("sq5_city_3") && !session.State.Story.HasFlag("sq5_city_4") && !session.State.Story.HasFlag("sq5_ended") &&
                session.Economy.GetItemCount(session.State, "encyclopedia") == 0 &&
                !session.State.ActiveCommissions.Any(c => !c.Claimed && c.RecipeId == "comm_city_book"));
    }

    private static int RunOracleCommissions(GameSession session)
    {
        int dispatches = 0;
        void TryStart(string id, int minBuf)
        {
            if (session.State.ActiveCommissions.Any(c => !c.Claimed && c.RecipeId == id)) return;
            if (!session.Commissions.CanStartCommission(session.State, session.Data, id).Success) return;
            if (session.State.Cash - session.Data.Commissions[id].Fee < minBuf) return;
            if (session.StartCommission(id).Success) dispatches++;
        }

        int utilBuf = session.Data.Config.DailyUtilityCost;
        if (!session.State.Story.HasFlag("sq2_stage_4") && !session.State.Story.HasFlag("sq2_completed") &&
            session.Economy.GetItemCount(session.State, "baijiu") == 0)
            TryStart("comm_baijiu_restock", utilBuf);

        if (session.State.Story.HasFlag("sq2_stage_4") && !session.State.Story.HasFlag("sq2_completed") &&
            session.Economy.GetItemCount(session.State, "novel_book") < 2)
            TryStart("comm_book_bundle", utilBuf);

        if (session.Economy.GetItemCount(session.State, "rubiks_cube") == 0)
            TryStart("comm_city_cube", utilBuf);

        if (session.Economy.GetItemCount(session.State, "encyclopedia") == 0)
            TryStart("comm_city_book", utilBuf);

        if (session.State.Phase == GamePhase.MorningBriefing)
        {
            TryStart("comm_fix_radio", 35);
            TryStart("comm_cloth_shoes", 40);
        }

        return dispatches > 0 ? 2 + dispatches * 2 : 0;
    }

    private static void StoreCounterItemSilently(GameSession session)
    {
        if (session.State.CounterItem is not null && session.CanManageInventory)
        {
            session.TryStoreCounterItemInWarehouse();
        }
    }

    private static void ClaimReadyCommissionsIfPossible(GameSession session)
    {
        foreach (var comm in session.GetReadyToClaimCommissions())
        {
            session.ClaimCommission(comm.InstanceId);
        }
    }

    private static bool TryStageAndSell(GameSession session, string itemId)
    {
        if (session.State.CounterItem is not null &&
            string.Equals(session.State.CounterItem.ItemId, itemId, StringComparison.Ordinal))
        {
            return session.SellCounterItem().Success;
        }

        var match = session.State.WarehouseItems
            .FirstOrDefault(w => string.Equals(w.ItemId, itemId, StringComparison.Ordinal));
        if (match is null) return false;

        var moveRes = session.State.CounterItem is null
            ? session.MoveWarehouseToCounter(match.InstanceId)
            : session.SwapWarehouseAndCounter(match.InstanceId);

        return moveRes.Success && session.SellCounterItem().Success;
    }

    private static int DayCashPercentile(List<RunTelemetry> runs, int day, int percentile)
    {
        var vals = runs
            .Select(r => r.Days.FirstOrDefault(d => d.Day == day)?.EndCash ?? r.FinalCash)
            .OrderBy(x => x)
            .ToArray();
        return Pct(vals, percentile);
    }

    private static int Pct(int[] sorted, int p)
    {
        if (sorted.Length == 0) return 0;
        double idx = (sorted.Length - 1) * (p / 100.0);
        int lo = (int)Math.Floor(idx);
        int hi = (int)Math.Ceiling(idx);
        if (lo == hi) return sorted[lo];
        return (int)Math.Round(sorted[lo] + (sorted[hi] - sorted[lo]) * (idx - lo));
    }
}
