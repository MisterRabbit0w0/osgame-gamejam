using Shopkeeper.Core;
using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;
using Shopkeeper.Core.Systems;
using Xunit;

namespace Shopkeeper.Core.Tests;

public sealed class GameSessionTests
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
    public void DataRepository_LoadsAllCoreTablesAndDialogues()
    {
        var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());

        Assert.Equal(20, repo.Config.TotalDays);
        Assert.Equal(6, repo.Config.WarehouseWidth);
        Assert.Equal(5, repo.Config.WarehouseHeight);
        Assert.Equal(0.5, repo.Config.NormalNpcBuyProbability, precision: 6);
        Assert.True(repo.Config.NormalNpcInStockBuyWeight > repo.Config.NormalNpcOutOfStockBuyWeight);

        Assert.True(repo.Items.Count >= 14);
        Assert.All(repo.Items.Values, item =>
            Assert.True(ItemDef.IsAllowedGridSize(item.GridWidth, item.GridHeight),
                $"Item '{item.Id}' has invalid footprint {item.GridWidth}x{item.GridHeight}."));

        var footprints = repo.Items.Values
            .Select(i => (i.GridWidth, i.GridHeight))
            .ToHashSet();
        Assert.Contains((1, 1), footprints);
        Assert.Contains((1, 2), footprints);
        Assert.Contains((2, 1), footprints);
        Assert.Contains((2, 2), footprints);

        Assert.True(repo.Commissions.ContainsKey("comm_fix_radio"));
        Assert.True(repo.Dialogues.ContainsKey("sq1_son_memorial"));
        Assert.True(repo.Dialogues.ContainsKey("sq2_li_deliver_radio"));
        Assert.True(repo.Dialogues.ContainsKey("sq3_simin_first"));
        Assert.True(repo.Dialogues.ContainsKey("sq5_chen_paper_chat"));
    }

    [Fact]
    public void Commission_ConsumesInputsAndDeliversOutputOnDueDay()
    {
        var session = CreateSession();
        var cashBefore = session.State.Cash;
        Assert.Equal(1, session.Economy.GetItemCount(session.State, "cloth_bundle"));

        var res = session.StartCommission("comm_cloth_shoes");
        Assert.True(res.Success);
        Assert.Equal(0, session.Economy.GetItemCount(session.State, "cloth_bundle"));
        Assert.Equal(cashBefore - 14, session.State.Cash);

        // Finish Day 1 and proceed to Day 2 morning
        session.OpenShopForToday();
        FinishDayPassively(session);
        session.ProceedFromSettlement();

        Assert.Equal(2, session.State.Day);
        Assert.Equal(1, session.Economy.GetItemCount(session.State, "cloth_shoes"));

        var delivered = Assert.Single(session.State.WarehouseItems, w => w.ItemId == "cloth_shoes");
        Assert.Equal(2, delivered.Width);
        Assert.Equal(1, delivered.Height);
        Assert.True(session.Economy.IsInBounds(session.State, delivered.X, delivered.Y, delivered.Width, delivered.Height));
    }

    [Fact]
    public void Bankruptcy_TriggersWhenUtilityPushesCashBelowZero()
    {
        var session = CreateSession();
        session.State.Cash = 10; // Utility is 25 -> ends at -15

        session.OpenShopForToday();
        FinishDayPassively(session);

        Assert.Equal(GamePhase.ClosingSettlement, session.State.Phase);
        Assert.Equal(-15, session.State.Cash);

        session.ProceedFromSettlement();
        Assert.Equal(GamePhase.Bankruptcy, session.State.Phase);
    }

    [Fact]
    public void MemorialItems_CannotBeSold()
    {
        var session = CreateSession();
        session.Economy.AddMemorial(session.State, "memorial_pocket_watch");
        session.State.CounterItem = new CounterItem
        {
            InstanceId = session.Economy.NextInstanceId(session.State),
            ItemId = "memorial_pocket_watch",
            Width = 1,
            Height = 1
        };

        var cashBefore = session.State.Cash;
        var sellResult = session.Economy.SellCounterItem(session.State, session.Data);
        Assert.False(sellResult.Success);
        Assert.Equal(ActionErrorCode.ItemNotTradable, sellResult.ErrorCode);
        Assert.Equal(cashBefore, session.State.Cash);
        Assert.NotNull(session.State.CounterItem);

        // Also check through GameSession against a buyer visit
        session.State.DayQuota = 1;
        session.State.TodayLedger.CustomersServed = 0;
        session.State.CurrentVisit = new CustomerVisit
        {
            VisitId = "mem_test",
            QueueSlot = 1,
            CustomerId = "npc_male_001",
            Kind = VisitKind.TradeBuyFromShop,
            RequestItemId = "memorial_pocket_watch"
        };
        session.State.CurrentVisit.Hydrate(session.Data, session.State.Day);
        session.State.Phase = GamePhase.CustomerServe;

        Assert.Equal(CounterMatchStatus.Mismatched, session.CheckCounterForCurrentVisit());
        var sessionSell = session.SellCounterItem();
        Assert.False(sessionSell.Success);
        Assert.Equal(ActionErrorCode.ItemNotTradable, sessionSell.ErrorCode);
        Assert.Equal(0, session.State.TodayLedger.CustomersServed);
    }

    [Fact]
    public void ReadingDay1Paper_UnlocksOutsideWorldTopicAndReaderChen()
    {
        var session = CreateSession();
        session.ReadTodayPaper();
        Assert.Contains("outside_world", session.State.Story.TodayTopics);

        session.OpenShopForToday();
        var visitedEventIds = new List<string?>();
        var visitedCustomerIds = new List<string>();
        while (session.State.Phase == GamePhase.CustomerServe)
        {
            var visit = session.State.CurrentVisit!;
            visitedEventIds.Add(visit.ScheduledEventId);
            visitedCustomerIds.Add(visit.CustomerId);
            if (visit.Kind == VisitKind.StoryDialogue && session.ActiveDialogue is not null)
            {
                while (session.State.Phase == GamePhase.CustomerServe && session.State.CurrentVisit == visit)
                {
                    if (session.ActiveDialogue!.Choices.Count > 0)
                        session.SelectDialogueChoice(session.ActiveDialogue.Choices.Last(c => c.IsAvailable).Index);
                    else
                        session.AdvanceDialogue();
                }
            }
            else
            {
                session.DeclineCurrentTrade();
            }
        }
        Assert.Contains("customer_reader_chen", visitedCustomerIds);
        Assert.Contains("main_day1_opening", visitedEventIds);
    }

    [Fact]
    public void ReadingLetterCanLeaveAttachmentForAnExplicitClaim()
    {
        var session = CreateSession();
        var letter = Assert.Single(session.PressAndMail.GetAvailableMails(session.State, session.Data));
        string itemId = Assert.IsType<string>(letter.AttachedItemId);
        int before = session.Economy.GetItemCount(session.State, itemId);

        Assert.True(session.ReadMail(letter.Id, claimAttachment: false).Success);
        Assert.Contains(letter.Id, session.State.Story.ReadMailIds);
        Assert.DoesNotContain(letter.Id, session.State.Story.ClaimedMailAttachments);
        Assert.Equal(before, session.Economy.GetItemCount(session.State, itemId));

        Assert.True(session.ReadMail(letter.Id).Success);
        Assert.True(session.ReadMail(letter.Id).Success);
        Assert.Equal(before + letter.AttachedQuantity, session.Economy.GetItemCount(session.State, itemId));
    }

    [Fact]
    public void Full20DayPlaythrough_ReachesGoodEndingAndTriggersSideQuests()
    {
        var session = CreateSession(2026);
        int safetyLoops = 0;

        while (session.State.Phase != GamePhase.GoodEnding &&
               session.State.Phase != GamePhase.Bankruptcy &&
               safetyLoops++ < 600)
        {
            if (session.State.Phase == GamePhase.MorningBriefing)
            {
                StoreCounterItemIfPossible(session);
                ClaimAnyReadyCommissions(session);

                session.ReadTodayPaper();
                foreach (var mail in session.PressAndMail.GetAvailableMails(session.State, session.Data))
                {
                    if (!session.State.Story.ReadMailIds.Contains(mail.Id))
                    {
                        session.ReadMail(mail.Id);
                    }
                }

                // Craft radio if possible for SideQuest 2, or cloth shoes for profit
                if (session.Commissions.CanStartCommission(session.State, session.Data, "comm_fix_radio").Success)
                {
                    session.StartCommission("comm_fix_radio");
                }
                else if (session.Commissions.CanStartCommission(session.State, session.Data, "comm_cloth_shoes").Success &&
                         session.State.Cash >= 70)
                {
                    session.StartCommission("comm_cloth_shoes");
                }

                session.OpenShopForToday();
            }
            else if (session.State.Phase == GamePhase.CustomerServe)
            {
                var visit = session.State.CurrentVisit!;
                if (visit.Kind == VisitKind.StoryDialogue && session.ActiveDialogue is not null)
                {
                    if (session.ActiveDialogue.Choices.Count > 0)
                    {
                        var firstAvailable = session.ActiveDialogue.Choices.First(c => c.IsAvailable);
                        session.SelectDialogueChoice(firstAvailable.Index);
                    }
                    else
                    {
                        session.AdvanceDialogue();
                    }
                }
                else if (visit.Kind == VisitKind.TradeSellToShop && visit.OfferItemId is not null)
                {
                    StoreCounterItemIfPossible(session);
                    var (w, h) = session.Economy.GetItemFootprint(session.Data, visit.OfferItemId);
                    bool canFitLater = session.Economy.TryFindFreeSlot(session.State, w, h, out _, out _);

                    // Buy if counter is free, warehouse can store it, and we keep a cash buffer above utility cost
                    if (session.State.CounterItem is null && canFitLater && session.State.Cash - visit.FixedPrice >= 35)
                    {
                        var buyRes = session.BuyFromCurrentCustomer();
                        Assert.True(buyRes.Success);
                        if (session.State.Phase == GamePhase.CustomerServe || session.State.Phase == GamePhase.MorningBriefing)
                        {
                            session.TryStoreCounterItemInWarehouse();
                        }
                    }
                    else
                    {
                        session.DeclineCurrentTrade();
                    }
                }
                else if (visit.Kind == VisitKind.TradeBuyFromShop && visit.RequestItemId is not null)
                {
                    // Hold working_radio for neighbor Li if sidequest 2 isn't done yet
                    if (visit.RequestItemId == "working_radio" && !session.State.Story.HasFlag("sq2_got_radio"))
                    {
                        session.DeclineCurrentTrade();
                    }
                    else if (TryStageAndSellItem(session, visit.RequestItemId))
                    {
                        // Sold in two steps: staged onto counter -> sold
                    }
                    else
                    {
                        session.DeclineCurrentTrade();
                    }
                }
            }
            else if (session.State.Phase == GamePhase.ClosingSettlement)
            {
                session.ProceedFromSettlement();
            }
        }

        Assert.Equal(GamePhase.GoodEnding, session.State.Phase);
        Assert.Equal(20, session.State.Day);
        Assert.True(session.State.Cash >= 0);
        Assert.True(session.State.Story.HasFlag("sq1_completed"));
        Assert.Contains("memorial_pocket_watch", session.State.MemorialIds);
        Assert.True(session.State.Story.HasFlag("sq3_simin_ended") || session.State.Story.HasFlag("sq3_essay_received"));
        Assert.True(session.State.Story.GetFlag("sq5_chats") >= 1);
        var ending = session.BuildEndingPresentation();
        Assert.Equal("二十日期满 · 灯火照常", ending.Title);
        Assert.Equal(5, ending.Notes.Count);

        // Verify JSON save/load roundtrip preserves exact grid state and counter
        var json = SaveManager.Serialize(session.State);
        var restored = SaveManager.Deserialize(json, session.Data);
        Assert.NotNull(restored);
        Assert.Equal(session.State.Cash, restored!.Cash);
        Assert.Equal(session.State.Day, restored.Day);
        Assert.Equal(session.State.WarehouseWidth, restored.WarehouseWidth);
        Assert.Equal(session.State.WarehouseHeight, restored.WarehouseHeight);
        Assert.Equal(session.State.WarehouseItems.Count, restored.WarehouseItems.Count);
        Assert.Equal(session.State.CounterItem?.InstanceId, restored.CounterItem?.InstanceId);
        Assert.Equal(session.State.MemorialIds, restored.MemorialIds);
    }

    private static void StoreCounterItemIfPossible(GameSession session)
    {
        if (session.State.CounterItem is not null &&
            session.State.Phase is GamePhase.MorningBriefing or GamePhase.CustomerServe)
        {
            session.TryStoreCounterItemInWarehouse();
        }
    }

    private static void ClaimAnyReadyCommissions(GameSession session)
    {
        foreach (var comm in session.GetReadyToClaimCommissions())
        {
            session.ClaimCommission(comm.InstanceId);
        }
    }

    private static bool TryStageAndSellItem(GameSession session, string itemId)
    {
        if (session.State.CounterItem is not null &&
            string.Equals(session.State.CounterItem.ItemId, itemId, StringComparison.Ordinal))
        {
            return session.SellCounterItem().Success;
        }

        var warehouseMatch = session.State.WarehouseItems
            .FirstOrDefault(w => string.Equals(w.ItemId, itemId, StringComparison.Ordinal));
        if (warehouseMatch is null)
        {
            return false;
        }

        var moveRes = session.State.CounterItem is null
            ? session.MoveWarehouseToCounter(warehouseMatch.InstanceId)
            : session.SwapWarehouseAndCounter(warehouseMatch.InstanceId);

        if (!moveRes.Success)
        {
            return false;
        }

        Assert.Equal(CounterMatchStatus.Matched, session.CheckCounterForCurrentVisit());
        return session.SellCounterItem().Success;
    }

    private static void FinishDayPassively(GameSession session)
    {
        int guard = 0;
        while (session.State.Phase == GamePhase.CustomerServe && guard++ < 100)
        {
            var visit = session.State.CurrentVisit!;
            if (visit.Kind == VisitKind.StoryDialogue && session.ActiveDialogue is not null)
            {
                if (session.ActiveDialogue.Choices.Count > 0)
                {
                    var fallback = session.ActiveDialogue.Choices.Last(c => c.IsAvailable);
                    session.SelectDialogueChoice(fallback.Index);
                }
                else
                {
                    session.AdvanceDialogue();
                }
            }
            else
            {
                session.DeclineCurrentTrade();
            }
        }
    }
}
