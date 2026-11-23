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
        Assert.True(repo.Items.Count >= 14);
        Assert.True(repo.Commissions.ContainsKey("comm_fix_radio"));
        Assert.True(repo.Dialogues.ContainsKey("sq1_son_memorial"));
        Assert.True(repo.Dialogues.ContainsKey("sq2_li_deliver_radio"));
        Assert.True(repo.Dialogues.ContainsKey("sq3_zhou_steal"));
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
        session.Economy.AddItem(session.State, "memorial_pocket_watch", 1);

        var sellResult = session.Economy.SellToCustomer(session.State, session.Data, "memorial_pocket_watch");
        Assert.False(sellResult.Success);
    }

    [Fact]
    public void ReadingDay1Paper_UnlocksOutsideWorldTopicAndReaderChen()
    {
        var session = CreateSession();
        session.ReadTodayPaper();
        Assert.Contains("outside_world", session.State.Story.TodayTopics);

        session.OpenShopForToday();
        Assert.Contains(session.State.TodayQueue, v => v.CustomerId == "customer_reader_chen");
        Assert.Contains(session.State.TodayQueue, v => v.CustomerId == "customer_collector");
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
               safetyLoops++ < 500)
        {
            if (session.State.Phase == GamePhase.MorningBriefing)
            {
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
                    // Buy if we keep a cash buffer above utility cost
                    if (session.State.Cash - visit.FixedPrice >= 35)
                    {
                        session.AcceptCurrentTrade();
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
                    else if (session.Economy.GetItemCount(session.State, visit.RequestItemId) > 0)
                    {
                        session.AcceptCurrentTrade();
                    }
                    else
                    {
                        session.DeclineCurrentTrade();
                    }
                }
                else if (visit.Kind == VisitKind.TradeBuyCategoryFromShop && visit.RequestCategory.HasValue)
                {
                    var items = session.Economy.GetSellableItemsInCategory(session.State, session.Data, visit.RequestCategory.Value);
                    if (items.Count > 0)
                    {
                        session.AcceptCurrentTrade(items[0].Id);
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
        Assert.True(session.State.Story.HasFlag("sq3_resolved"));
        Assert.True(session.State.Story.GetFlag("sq5_chats") >= 1);

        // Verify JSON save/load roundtrip preserves exact state
        var json = SaveManager.Serialize(session.State);
        var restored = SaveManager.Deserialize(json);
        Assert.NotNull(restored);
        Assert.Equal(session.State.Cash, restored!.Cash);
        Assert.Equal(session.State.Day, restored.Day);
        Assert.Equal(session.State.MemorialIds, restored.MemorialIds);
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
