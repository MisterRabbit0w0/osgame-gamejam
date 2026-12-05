using Shopkeeper.Core;
using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;
using Shopkeeper.Core.Systems;
using Xunit;

namespace Shopkeeper.Core.Tests;

public sealed class SideQuestDataFixRegressionTests
{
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

    private static GameSession CreateSession(int seed = 1995)
    {
        var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        var session = new GameSession(repo);
        session.StartNewGame(seed);
        return session;
    }

    [Fact]
    public void Sq1Day7_DecliningVegetablesAfterPriorPurchases_ReachesN06None()
    {
        var session = CreateSession();
        var state = new GameState { Day = 15, Cash = 100 };
        state.Story.SetFlag("sq1_veg_bought", 4, 9);
        var notes = new List<SessionNotification>();

        var declineDlg = session.Narrative.StartDialogue("sq1_day7", state, session.Data, notes);
        Assert.NotNull(declineDlg);
        while (declineDlg!.Choices.Count == 0)
        {
            Assert.True(session.Narrative.Advance(declineDlg, state, session.Data, notes));
        }
        Assert.Equal("n02", declineDlg.CurrentNode.Id);

        // Decline vegetables on Day 15 despite having bought 4 earlier batches
        Assert.True(session.Narrative.SelectChoice(declineDlg, 1, state, session.Data, notes));
        Assert.False(state.Story.HasFlag("sq1_day7_bought"));

        var visitedNodes = new List<string> { declineDlg.CurrentNode.Id };
        while (session.Narrative.Advance(declineDlg, state, session.Data, notes))
        {
            visitedNodes.Add(declineDlg.CurrentNode.Id);
        }

        Assert.Contains("n06_none", visitedNodes);
        Assert.DoesNotContain("n06_bought", visitedNodes);

        // Accepting vegetables on Day 15 sets sq1_day7_bought and routes to n06_bought
        var acceptState = new GameState { Day = 15, Cash = 100 };
        var acceptDlg = session.Narrative.StartDialogue("sq1_day7", acceptState, session.Data, notes);
        Assert.NotNull(acceptDlg);
        while (acceptDlg!.Choices.Count == 0)
        {
            Assert.True(session.Narrative.Advance(acceptDlg, acceptState, session.Data, notes));
        }
        Assert.True(session.Narrative.SelectChoice(acceptDlg, 0, acceptState, session.Data, notes));
        Assert.True(acceptState.Story.HasFlag("sq1_day7_bought"));

        var acceptVisited = new List<string> { acceptDlg.CurrentNode.Id };
        while (session.Narrative.Advance(acceptDlg, acceptState, session.Data, notes))
        {
            acceptVisited.Add(acceptDlg.CurrentNode.Id);
        }

        Assert.Contains("n06_bought", acceptVisited);
        Assert.DoesNotContain("n06_none", acceptVisited);
    }

    [Fact]
    public void Sq1Stage7_RemainsEligibleOnDay15_WhenSq1Stage6CompletesOnMaxDay14()
    {
        var session = CreateSession();
        var stage7 = session.Data.GetScheduledVisit("sq1_stage_7");
        Assert.NotNull(stage7);
        Assert.Equal(1, stage7!.Time.MinDaysAfterEvent["sq1_stage_6"]);

        var state = new GameState { Day = 14 };
        state.Story.RecordEventVisit("sq1_stage_6", 14, completed: true);
        state.Story.SetFlag("sq1_completed", 1, 14);

        // Day 14 is still gated by minDay: 15
        Assert.False(session.Story.IsEventEligible(stage7, state, session.Data));

        // Day 15 is eligible even when sq1_stage_6 completed on its maxDay (Day 14)
        state.Day = 15;
        Assert.True(session.Story.IsEventEligible(stage7, state, session.Data));
        var forenoon = session.Story.GetEligibleStoryVisitsForSlot(state, session.Data, DayPeriod.Forenoon, PhaseMoment.During);
        Assert.Contains(forenoon, p => p.Event.Id == "sq1_stage_7");
    }

    [Theory]
    [InlineData("sq2_du_day2", "order_baijiu", "sq2_day2_intro_seen", "sq2_stage_2", "baijiu", 1, 6)]
    [InlineData("sq2_du_day4", "not_tavern", "sq2_day4_intro_seen", "sq2_stage_4", "baijiu", 1, 10)]
    [InlineData("sq2_du_day5", "just_surprised", "sq2_day5_intro_seen", "sq2_completed", "novel_book", 2, 14)]
    public void Sq2DuDay2Day4Day5_RetryAfterIntroSeen_AutoRoutesDirectlyToRetryOrder(
        string dialogueId,
        string firstChoiceNodeId,
        string introSeenFlag,
        string completionFlag,
        string requiredItemId,
        int requiredQty,
        int day)
    {
        var session = CreateSession();
        var state = new GameState { Day = day, Cash = 200 };
        var notes = new List<SessionNotification>();

        // First attempt without stock: silent entry_router forwards to start, intro plays once and sets introSeenFlag
        var firstTry = session.Narrative.StartDialogue(dialogueId, state, session.Data, notes);
        Assert.NotNull(firstTry);
        Assert.Equal("start", firstTry!.CurrentNode.Id);

        while (firstTry.Choices.Count == 0)
        {
            Assert.True(session.Narrative.Advance(firstTry, state, session.Data, notes));
        }

        Assert.Equal(firstChoiceNodeId, firstTry.CurrentNode.Id);
        Assert.True(state.Story.HasFlag(introSeenFlag));
        Assert.False(firstTry.Choices[0].IsAvailable);

        // Decline because out of stock
        Assert.True(session.Narrative.SelectChoice(firstTry, 1, state, session.Data, notes));
        while (session.Narrative.Advance(firstTry, state, session.Data, notes)) { }
        Assert.False(state.Story.HasFlag(completionFlag));

        // Second attempt with stock: silent entry_router jumps straight to retry_order without replaying start
        for (int i = 0; i < requiredQty; i++)
        {
            Assert.True(session.Economy.TryAddItemToWarehouse(state, session.Data, requiredItemId, out _).Success);
        }

        var retryDlg = session.Narrative.StartDialogue(dialogueId, state, session.Data, notes);
        Assert.NotNull(retryDlg);
        Assert.Equal("retry_order", retryDlg!.CurrentNode.Id);
        Assert.True(retryDlg.Choices[0].IsAvailable);

        Assert.True(session.Narrative.SelectChoice(retryDlg, 0, state, session.Data, notes));
        while (session.Narrative.Advance(retryDlg, state, session.Data, notes)) { }
        Assert.True(state.Story.HasFlag(completionFlag));
        Assert.Equal(0, session.Economy.GetItemCount(state, requiredItemId));
    }

    [Fact]
    public void StoryRules_CraftRadioPityAndSq5CubePityAndProtectionWindows_AreBounded()
    {
        var session = CreateSession();
        var radioDir = Assert.Single(session.Data.StoryRules.ItemDirectives, d => d.Id == "craft_broken_radio_supply");
        Assert.Equal(new[] { 4, 7, 10 }, radioDir.PityDays);
        Assert.DoesNotContain(14, radioDir.PityDays);

        var cubeSupply = Assert.Single(session.Data.StoryRules.ItemDirectives, d => d.Id == "sq5_rubiks_cube_supply");
        Assert.Equal(new[] { 4, 7, 9 }, cubeSupply.PityDays);
        Assert.All(cubeSupply.PityDays, d => Assert.True(d <= 10));

        // sq5_protect_rubiks_cube stays active through Day 12 and turns off on Day 13+ after stage 2 expires
        var state = new GameState { Day = 12 };
        Assert.Contains(
            session.Story.GetActiveItemDirectives(state, session.Data),
            d => d.Id == "sq5_protect_rubiks_cube");

        state.Day = 13;
        Assert.DoesNotContain(
            session.Story.GetActiveItemDirectives(state, session.Data),
            d => d.Id == "sq5_protect_rubiks_cube");
    }

    [Fact]
    public void StoryRules_Sq2SupplyAndProtectionDirectives_StopAfterStageExpirationAndStayActiveDuringProgression()
    {
        var session = CreateSession();

        // 1. Active progression: exactly one baijiu supply directive and active protections at each stage
        var active = new GameState { Day = 5 };
        var d5 = session.Story.GetActiveItemDirectives(active, session.Data);
        Assert.Single(d5, d => d.StoryArcId == "sq2" && d.ItemId == "baijiu" && d.BoostChance > 0);
        Assert.Contains(d5, d => d.Id == "sq2_baijiu_supply");
        Assert.Contains(d5, d => d.ItemId == "baijiu" && d.ProtectFromOrdinaryBuyers);
        Assert.Contains(d5, d => d.ItemId == "novel_book" && d.ProtectFromOrdinaryBuyers);

        active.Story.SetFlag("sq2_stage_1", 1, 4);
        active.Day = 10;
        var d10 = session.Story.GetActiveItemDirectives(active, session.Data);
        Assert.Single(d10, d => d.StoryArcId == "sq2" && d.ItemId == "baijiu" && d.BoostChance > 0);
        Assert.Contains(d10, d => d.Id == "sq2_baijiu_supply_stage2");
        Assert.Contains(d10, d => d.ItemId == "novel_book" && d.ProtectFromOrdinaryBuyers);

        active.Story.SetFlag("sq2_stage_2", 1, 10);
        active.Day = 12;
        var d12 = session.Story.GetActiveItemDirectives(active, session.Data);
        Assert.Single(d12, d => d.StoryArcId == "sq2" && d.ItemId == "baijiu" && d.BoostChance > 0);
        Assert.Contains(d12, d => d.Id == "sq2_baijiu_supply_stage3");
        Assert.Contains(d12, d => d.ItemId == "novel_book" && d.ProtectFromOrdinaryBuyers);

        active.Story.SetFlag("sq2_stage_3", 1, 12);
        active.Day = 14;
        var d14 = session.Story.GetActiveItemDirectives(active, session.Data);
        Assert.Single(d14, d => d.StoryArcId == "sq2" && d.ItemId == "baijiu" && d.BoostChance > 0);
        Assert.Contains(d14, d => d.Id == "sq2_baijiu_supply_stage4");
        Assert.Contains(d14, d => d.ItemId == "novel_book" && d.ProtectFromOrdinaryBuyers);

        active.Story.SetFlag("sq2_stage_4", 1, 14);
        active.Day = 15;
        var d15 = session.Story.GetActiveItemDirectives(active, session.Data);
        Assert.DoesNotContain(d15, d => d.StoryArcId == "sq2" && d.ItemId == "baijiu");
        Assert.Contains(d15, d => d.Id == "sq2_novel_book_supply");
        Assert.Contains(d15, d => d.ItemId == "novel_book" && d.ProtectFromOrdinaryBuyers);

        // 2. Post-expiration leak checks: missing stage 1 (D9), stage 2 (D11), or stage 3 (D13) stops supply & protections
        var missedStage1 = new GameState { Day = 10 };
        var m1 = session.Story.GetActiveItemDirectives(missedStage1, session.Data);
        Assert.DoesNotContain(m1, d => d.StoryArcId == "sq2" && d.ItemId == "baijiu");
        Assert.DoesNotContain(m1, d => d.StoryArcId == "sq2" && d.ItemId == "novel_book");

        var missedStage2 = new GameState { Day = 12 };
        missedStage2.Story.SetFlag("sq2_stage_1", 1, 4);
        var m2 = session.Story.GetActiveItemDirectives(missedStage2, session.Data);
        Assert.DoesNotContain(m2, d => d.StoryArcId == "sq2" && d.ItemId == "baijiu");
        Assert.DoesNotContain(m2, d => d.StoryArcId == "sq2" && d.ItemId == "novel_book");

        var missedStage3 = new GameState { Day = 14 };
        missedStage3.Story.SetFlag("sq2_stage_1", 1, 4);
        missedStage3.Story.SetFlag("sq2_stage_2", 1, 6);
        var m3 = session.Story.GetActiveItemDirectives(missedStage3, session.Data);
        Assert.DoesNotContain(m3, d => d.StoryArcId == "sq2" && d.ItemId == "baijiu");
        Assert.DoesNotContain(m3, d => d.StoryArcId == "sq2" && d.ItemId == "novel_book");

        // On Day 15 without sq2_stage_4, stage 5 (novel_book) can no longer trigger so novel_book protection stops
        var missedStage4Cutoff = new GameState { Day = 15 };
        missedStage4Cutoff.Story.SetFlag("sq2_stage_1", 1, 4);
        missedStage4Cutoff.Story.SetFlag("sq2_stage_2", 1, 6);
        missedStage4Cutoff.Story.SetFlag("sq2_stage_3", 1, 8);
        var m4 = session.Story.GetActiveItemDirectives(missedStage4Cutoff, session.Data);
        Assert.DoesNotContain(m4, d => d.StoryArcId == "sq2" && d.ItemId == "novel_book");
    }

    [Fact]
    public void Commissions_TimeAndLockGuards_PreventDeadStockAndPostHorizonOrders()
    {
        var session = CreateSession();
        session.State.Cash = 500;
        session.State.Day = 5;
        session.State.Story.Unlock("comm_snack_order");

        // comm_snack_order is available with 0 lollipops and no in-flight order
        Assert.True(session.Commissions.CanStartCommission(session.State, session.Data, "comm_snack_order").Success);
        Assert.True(session.StartCommission("comm_snack_order").Success);

        // Locked while an identical order is already in-flight (even next day before claim)
        session.State.Day = 6;
        Assert.False(session.Commissions.IsUnlocked(session.State, session.Data.GetCommission("comm_snack_order")!, session.Data));

        // Claiming delivers 2 lollipops -> stays locked while holding >= 1 lollipop
        var snackOrder = Assert.Single(session.State.ActiveCommissions, c => c.RecipeId == "comm_snack_order");
        Assert.True(session.ClaimCommission(snackOrder.InstanceId).Success);
        Assert.Equal(2, session.Economy.GetItemCount(session.State, "lollipop"));
        Assert.False(session.Commissions.IsUnlocked(session.State, session.Data.GetCommission("comm_snack_order")!, session.Data));

        // Still locked with 1 lollipop remaining after sq3_simin_money
        Assert.True(session.Economy.RemoveItem(session.State, "lollipop", 1));
        Assert.False(session.Commissions.IsUnlocked(session.State, session.Data.GetCommission("comm_snack_order")!, session.Data));

        // Recovery: if player loses all lollipops before sq3_candy_sale on Day <= 14, comm_snack_order re-opens
        Assert.True(session.Economy.RemoveItem(session.State, "lollipop", 1));
        Assert.True(session.Commissions.IsUnlocked(session.State, session.Data.GetCommission("comm_snack_order")!, session.Data));

        // Day 15 locks comm_snack_order (maxDay: 14)
        session.State.Day = 15;
        Assert.False(session.Commissions.IsUnlocked(session.State, session.Data.GetCommission("comm_snack_order")!, session.Data));

        // Unlock quest commissions and verify exact maxDay boundaries
        session.State.Story.SetFlag("sq2_met", 1, 4);
        session.State.Story.Unlock("comm_book_bundle");
        session.State.Story.Unlock("comm_city_cube");
        session.State.Story.Unlock("comm_city_book");

        session.State.Day = 11;
        Assert.True(session.Commissions.IsUnlocked(session.State, session.Data.GetCommission("comm_city_cube")!, session.Data));
        session.State.Day = 12;
        Assert.False(session.Commissions.IsUnlocked(session.State, session.Data.GetCommission("comm_city_cube")!, session.Data));

        session.State.Day = 13;
        Assert.True(session.Commissions.IsUnlocked(session.State, session.Data.GetCommission("comm_fix_radio")!, session.Data));
        session.State.Day = 14;
        Assert.False(session.Commissions.IsUnlocked(session.State, session.Data.GetCommission("comm_fix_radio")!, session.Data));

        Assert.True(session.Commissions.IsUnlocked(session.State, session.Data.GetCommission("comm_baijiu_restock")!, session.Data));
        Assert.True(session.Commissions.IsUnlocked(session.State, session.Data.GetCommission("comm_book_bundle")!, session.Data));
        Assert.True(session.Commissions.IsUnlocked(session.State, session.Data.GetCommission("comm_city_book")!, session.Data));

        session.State.Day = 15;
        Assert.False(session.Commissions.IsUnlocked(session.State, session.Data.GetCommission("comm_baijiu_restock")!, session.Data));
        Assert.False(session.Commissions.IsUnlocked(session.State, session.Data.GetCommission("comm_book_bundle")!, session.Data));
        Assert.False(session.Commissions.IsUnlocked(session.State, session.Data.GetCommission("comm_city_book")!, session.Data));
    }
}
