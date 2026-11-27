using System.Text.Json;
using Shopkeeper.Core;
using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;
using Shopkeeper.Core.Systems;
using Xunit;

namespace Shopkeeper.Core.Tests;

public sealed class HardeningCoverageTests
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

    private static string CreateTempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"shopkeeper_hardening_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        return dir;
    }

    [Fact]
    public void TryDrainPendingDeliveries_DrainsOnlyFittingItemsAndRaisesNotification()
    {
        var session = CreateSession();
        session.State.WarehouseItems.Clear();
        session.State.CounterItem = null;
        session.State.PendingDeliveryItemIds.Clear();

        // Fill 28 of 30 cells, leaving exactly 2x1 free at (4,4)..(5,4).
        for (int y = 0; y < 5; y++)
        {
            for (int x = 0; x < 6; x++)
            {
                if (y == 4 && x >= 4) continue;
                Assert.True(session.Economy.TryAddItemToWarehouse(session.State, session.Data, "enamel_mug", out _, x, y).Success);
            }
        }

        // Queue a 2x2 item (cannot fit) and a 2x1 item (fits in 2x1 gap).
        session.State.PendingDeliveryItemIds.Add("working_radio");
        session.State.PendingDeliveryItemIds.Add("flashlight");

        var notifications = new List<string>();
        session.NotificationRaised += notifications.Add;

        int drained = session.TryDrainPendingDeliveries();

        Assert.Equal(1, drained);
        Assert.Single(session.State.PendingDeliveryItemIds);
        Assert.Equal("working_radio", session.State.PendingDeliveryItemIds[0]);
        Assert.Contains(session.State.WarehouseItems, w => w.ItemId == "flashlight" && w.X == 4 && w.Y == 4);
        Assert.Single(notifications);
        Assert.Contains("手电筒", notifications[0]);

        // Calling again with no space left for 2x2 returns 0 and emits no notification.
        int drainedAgain = session.TryDrainPendingDeliveries();
        Assert.Equal(0, drainedAgain);
        Assert.Single(notifications);
    }

    [Fact]
    public void DrainPendingDeliveries_RoutesMemorialsToVaultAndLeavesNonFittingTradables()
    {
        var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        var eco = new EconomySystem();
        var state = new GameState { Day = 6, WarehouseWidth = 6, WarehouseHeight = 5 };

        // Fill all 30 cells.
        for (int y = 0; y < 5; y++)
        {
            for (int x = 0; x < 6; x++)
            {
                Assert.True(eco.TryAddItemToWarehouse(state, repo, "enamel_mug", out _, x, y).Success);
            }
        }

        state.PendingDeliveryItemIds.Add("memorial_pocket_watch");
        state.PendingDeliveryItemIds.Add("thermos");

        var drained = eco.DrainPendingDeliveries(state, repo);

        Assert.Empty(drained);
        Assert.Contains(state.MemorialItems, m => m.ItemId == "memorial_pocket_watch");
        Assert.Single(state.PendingDeliveryItemIds);
        Assert.Equal("thermos", state.PendingDeliveryItemIds[0]);
    }

    [Fact]
    public void ApplyClosingSettlement_DistinguishesSolventBoundaryFromBankruptcy()
    {
        var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        var eco = new EconomySystem();
        int utility = repo.Config.DailyUtilityCost; // 25
        int threshold = repo.Config.BankruptcyThreshold; // 0

        // Exact solvent boundary: Cash == utility -> EndingCash == 0 >= threshold -> solvent (false)
        var solventState = new GameState
        {
            Day = 3,
            Cash = threshold + utility,
            TodayLedger = new DailyLedger { Day = 3, StartingCash = threshold + utility }
        };
        bool solventBankrupt = eco.ApplyClosingSettlement(solventState, repo);
        Assert.False(solventBankrupt);
        Assert.Equal(threshold, solventState.Cash);
        Assert.Equal(utility, solventState.TodayLedger.UtilityCost);
        Assert.Equal(threshold, solventState.TodayLedger.EndingCash);
        Assert.Single(solventState.LedgerHistory);

        // Bankruptcy edge: Cash == threshold + utility - 1 -> EndingCash == -1 < threshold -> bankrupt (true)
        var bankruptState = new GameState
        {
            Day = 4,
            Cash = threshold + utility - 1,
            TodayLedger = new DailyLedger { Day = 4, StartingCash = threshold + utility - 1 }
        };
        bool isBankrupt = eco.ApplyClosingSettlement(bankruptState, repo);
        Assert.True(isBankrupt);
        Assert.Equal(threshold - 1, bankruptState.Cash);
        Assert.Equal(utility, bankruptState.TodayLedger.UtilityCost);
        Assert.Equal(threshold - 1, bankruptState.TodayLedger.EndingCash);
        Assert.Single(bankruptState.LedgerHistory);
    }

    [Fact]
    public void NormalizeLoadedState_RepairsGridDimensionsSerialsMemorialsAndOverlaps()
    {
        var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        var eco = new EconomySystem();
        var state = new GameState
        {
            Day = 5,
            WarehouseWidth = 0,
            WarehouseHeight = 1,
            NextItemSerial = 1,
            CounterItem = new CounterItem
            {
                InstanceId = "item_7",
                ItemId = "memorial_teacup",
                Width = 1,
                Height = 1
            }
        };
        state.MemorialItems.Add(new MemorialItem { InstanceId = "item_2", ItemId = "memorial_pocket_watch", AcquiredDay = 0 });
        state.MemorialItems.Add(new MemorialItem { InstanceId = "item_9", ItemId = "memorial_pocket_watch", AcquiredDay = 4 }); // duplicate
        state.WarehouseItems.Add(new WarehouseItem { InstanceId = "item_12", ItemId = "thermos", X = 0, Y = 0, Width = 1, Height = 1 });
        state.WarehouseItems.Add(new WarehouseItem { InstanceId = "item_12", ItemId = "enamel_mug", X = 0, Y = 0, Width = 1, Height = 1 }); // duplicate ID + overlap
        state.WarehouseItems.Add(new WarehouseItem { InstanceId = "item_3", ItemId = "milk_candy", X = 99, Y = 99, Width = 1, Height = 1 }); // OOB

        eco.NormalizeLoadedState(state, repo);

        Assert.Equal(repo.Config.WarehouseWidth, state.WarehouseWidth);
        Assert.Equal(repo.Config.WarehouseHeight, state.WarehouseHeight);
        Assert.Null(state.CounterItem);
        Assert.Equal(2, state.MemorialItems.Count);
        Assert.All(state.MemorialItems, m => Assert.True(m.AcquiredDay >= 1));
        Assert.Equal(3, state.WarehouseItems.Count);
        var thermos = Assert.Single(state.WarehouseItems, w => w.ItemId == "thermos");
        Assert.Equal((1, 2), (thermos.Width, thermos.Height));
        Assert.Equal(3, state.WarehouseItems.Select(w => w.InstanceId).Distinct(StringComparer.Ordinal).Count());
        Assert.True(state.NextItemSerial >= 13);
        Assert.All(state.WarehouseItems, w => Assert.True(eco.IsInBounds(state, w.X, w.Y, w.Width, w.Height)));
    }

    [Fact]
    public void StoryProcessor_IsMailAvailableAndOnMailRead_HandleDeliveryUnlockAndIdempotency()
    {
        var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        var eco = new EconomySystem();
        var story = new StoryProcessor(eco);
        var state = new GameState { Day = 5 };
        state.Story.Unlock("comm_snack_order", 4);

        var testMail = new MailDef
        {
            Id = "test_hardening_mail",
            Day = 5,
            Time = new StoryTimeTriggerDef { MinDay = 5, MinDaysAfterUnlock = 1 },
            Lock = new StoryPrerequisiteLockDef { RequiresUnlock = true, UnlockKey = "test_hardening_mail" },
            Sender = "张叔",
            Title = "来信测试",
            Body = "测试内容。",
            OnReadUnlocks = new() { "test_unlocked_event" },
            OnReadActions = new()
            {
                new DialogueActionDef { Type = DialogueActionType.AdjustCash, Amount = 15 },
                new DialogueActionDef { Type = DialogueActionType.SetFlag, Target = "test_mail_read_flag", Amount = 1 }
            }
        };

        // Not unlocked yet -> unavailable
        Assert.False(story.IsMailAvailable(testMail, state, repo));

        // Unlocked on Day 4, MinDaysAfterUnlock = 1, Day = 5 -> available
        state.Story.Unlock("test_hardening_mail", 4);
        Assert.True(story.IsMailAvailable(testMail, state, repo));

        // First read applies OnReadUnlocks and OnReadActions
        var notes = new List<string>();
        int cashBefore = state.Cash;
        story.OnMailRead(testMail, state, repo, notes);
        Assert.Contains("test_hardening_mail", state.Story.ReadMailIds);
        Assert.True(state.Story.DeliveredMailDays.ContainsKey("test_hardening_mail"));
        Assert.True(state.Story.IsUnlocked("test_unlocked_event"));
        Assert.True(state.Story.HasFlag("test_mail_read_flag"));
        Assert.Equal(cashBefore + 15, state.Cash);

        // Second read is idempotent (no double cash)
        story.OnMailRead(testMail, state, repo, notes);
        Assert.Equal(cashBefore + 15, state.Cash);

        // DeliveredMailDays <= state.Day makes IsMailAvailable return true directly
        state.Story.DeliveredMailDays["future_cached_mail"] = 5;
        Assert.True(story.IsMailAvailable(new MailDef { Id = "future_cached_mail", Day = 99 }, state, repo));
    }

    [Fact]
    public void StoryProcessor_IsLastChanceTodayAndValidateConditionExpression_CheckBoundsAndSyntax()
    {
        var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());

        var evenOnly = new StoryTimeTriggerDef { MinDay = 2, MaxDay = 6, EvenDaysOnly = true };
        var emptyLock = new StoryPrerequisiteLockDef();
        Assert.False(StoryProcessor.IsLastChanceToday(evenOnly, emptyLock, currentDay: 4, repo));
        Assert.True(StoryProcessor.IsLastChanceToday(evenOnly, emptyLock, currentDay: 6, repo));

        // Day 12 has 'color_tv' paper topic; no later day up to 20 has 'color_tv' -> last chance today on Day 12
        var topicLock = new StoryPrerequisiteLockDef { RequiredTodayTopics = new() { "color_tv" } };
        var openWindow = new StoryTimeTriggerDef { MinDay = 1, MaxDay = 20 };
        Assert.True(StoryProcessor.IsLastChanceToday(openWindow, topicLock, currentDay: 12, repo));
        Assert.False(StoryProcessor.IsLastChanceToday(openWindow, topicLock, currentDay: 11, repo));

        var condCtx = new ConditionValidationContext
        {
            Repo = repo,
            KnownEventIds = repo.ScheduledVisits.Select(v => v.Id).ToHashSet(StringComparer.Ordinal),
            KnownMailIds = repo.Mails.Keys.ToHashSet(StringComparer.Ordinal),
            ProducedFlags = new HashSet<string>(StringComparer.Ordinal) { "sq1_visit_1", "sq1_completed" },
            ProducedUnlocks = new HashSet<string>(StringComparer.Ordinal),
            KnownPaperTopics = repo.Papers.Values.SelectMany(p => p.TopicTags).ToHashSet(StringComparer.Ordinal),
            CheckProducedFlags = true
        };

        Assert.Empty(StoryProcessor.ValidateConditionExpression("sq1_visit_1 & !sq1_completed", "valid_test", condCtx));
        Assert.Empty(StoryProcessor.ValidateConditionExpression("var:main_opening_stance==profit", "valid_var", condCtx));
        Assert.NotEmpty(StoryProcessor.ValidateConditionExpression("(sq1_visit_1", "unbalanced_paren", condCtx));
        Assert.NotEmpty(StoryProcessor.ValidateConditionExpression("nonexistent_flag_xyz", "unknown_flag", condCtx));
        Assert.NotEmpty(StoryProcessor.ValidateConditionExpression("item:nonexistent_item_xyz", "unknown_item", condCtx));
    }

    [Fact]
    public void SaveSlotStore_MigrateLegacySaveIfNeeded_RespectsExistingSlotsAndCorruptFiles()
    {
        var root = CreateTempDir();
        try
        {
            var savesDir = Path.Combine(root, "saves");
            var legacyPath = Path.Combine(root, "legacy.json");

            // 1. Missing legacy file -> false
            var store = new SaveSlotStore(savesDir, legacySingleSavePath: legacyPath);
            Assert.False(store.MigrateLegacySaveIfNeeded());

            // 2. Corrupt legacy file -> false (does not crash or create slot_1)
            File.WriteAllText(legacyPath, "{not valid json");
            Assert.False(store.MigrateLegacySaveIfNeeded());
            Assert.False(File.Exists(store.GetSlotFilePath("slot_1")));

            // 3. Valid legacy file -> migrates to slot_1 and renames legacy file to .bak
            SaveManager.SaveToFile(new GameState { Day = 7, Cash = 180, Phase = GamePhase.MorningBriefing }, legacyPath);
            Assert.True(store.MigrateLegacySaveIfNeeded());
            Assert.True(File.Exists(store.GetSlotFilePath("slot_1")));
            Assert.False(File.Exists(legacyPath));
            Assert.True(File.Exists(legacyPath + ".bak"));
            Assert.Equal(180, store.LoadSlot("slot_1")!.Cash);

            // 4. Subsequent legacy file ignored when multi-slot files already exist on disk
            SaveManager.SaveToFile(new GameState { Day = 9, Cash = 999, Phase = GamePhase.MorningBriefing }, legacyPath);
            Assert.False(store.MigrateLegacySaveIfNeeded());
            Assert.Equal(180, store.LoadSlot("slot_1")!.Cash);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void SaveStateMigrator_MigrateBasicAndLegacyHelpers_UpgradeEventsMailsCommissionsQueueSlotsAndRetiredSq3()
    {
        var state = new GameState
        {
            Day = 13,
            Phase = GamePhase.CustomerServe,
            ActiveDialogueNodeId = "start",
            CurrentCustomerIndex = 0
        };
        state.TodayQueue.Add(new CustomerVisit { VisitId = "v_retired", CustomerId = "customer_poor_zhou", DialogueId = "sq3_zhou_return" });
        state.TodayQueue.Add(new CustomerVisit { VisitId = "v_active", CustomerId = "customer_simin", DialogueId = "sq3_simin_first" });
        state.UnlockedCommissions.Add("comm_cloth_shoes");
        state.Story.QuestStages["sq3"] = 2;
        state.Story.Flags["sq3_resolved"] = 1;
        state.Story.CompletedVisitDay["sq3_simin_first"] = 5;
        state.Story.CompletedVisitDay["legacy_event_id"] = 4;
        state.Story.UnlockedIds.Add("legacy_event_id");
        state.Story.UnlockedDay["legacy_event_id"] = 3;
        state.Story.ReadMailIds.Add("legacy_mail_id");
        state.Story.ClaimedMailAttachments.Add("legacy_mail_id");
        state.Story.DeliveredMailDays["legacy_mail_id"] = 12;
        state.Story.UnlockedIds.Add("legacy_mail_id");
        state.Story.UnlockedDay["legacy_mail_id"] = 4;

        SaveStateMigrator.MigrateBasic(state);
        SaveStateMigrator.MigrateMailId(state.Story, "legacy_mail_id", "mail_ming_collector_day10");
        SaveStateMigrator.MigrateEventId(state.Story, "legacy_event_id", "sq2_neighbor_intro");
        bool removedCurrent = SaveStateMigrator.RemoveRetiredSq3Visits(state);

        Assert.True(removedCurrent);
        Assert.Single(state.TodayQueue);
        Assert.Equal("v_active", state.TodayQueue[0].VisitId);
        Assert.Equal(2, state.TodayQueue[0].QueueSlot);
        Assert.False(state.Story.QuestStages.ContainsKey("sq3"));

        Assert.DoesNotContain("legacy_mail_id", state.Story.ReadMailIds);
        Assert.Contains("mail_ming_collector_day10", state.Story.ReadMailIds);
        Assert.Contains("mail_ming_collector_day10", state.Story.ClaimedMailAttachments);
        Assert.Equal(12, state.Story.DeliveredMailDays["mail_ming_collector_day10"]);
        Assert.Equal(4, state.Story.UnlockedDay["mail_ming_collector_day10"]);

        Assert.False(state.Story.CompletedVisitDay.ContainsKey("legacy_event_id"));
        Assert.Equal(4, state.Story.CompletedVisitDay["sq2_neighbor_intro"]);
        Assert.True(state.Story.EventRecords.TryGetValue("sq2_neighbor_intro", out var migratedEvt) && migratedEvt.IsCompleted && migratedEvt.CompletedDay == 4);
        Assert.True(state.Story.EventRecords.TryGetValue("sq3_simin_first", out var rec) && rec.IsCompleted && rec.CompletedDay == 5);
        Assert.True(state.Story.IsUnlocked("comm_cloth_shoes"));
    }
}
