#if DEBUG
using Godot;
using Shopkeeper.Core;
using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;
using Shopkeeper.Core.Systems;
using Shopkeeper.GodotUI.Views;

namespace Shopkeeper.GodotUI.Debug;

internal sealed class ScreenshotCaptureRunner
{
    private readonly DebugHarnessContext _ctx;

    private GameSession Session => _ctx.Session;
    private DialogueHistory History => _ctx.History;
    private GameSaveService SaveService => _ctx.SaveService;
    private TitleView TitleView => _ctx.TitleView;
    private ShopView ShopView => _ctx.ShopView;
    private OverlaysView OverlaysView => _ctx.OverlaysView;
    private EndingView EndingView => _ctx.EndingView;
    private SettingsView SettingsView => _ctx.SettingsView;
    private SaveLoadView SaveLoadView => _ctx.SaveLoadView;

    public ScreenshotCaptureRunner(DebugHarnessContext ctx)
    {
        _ctx = ctx;
    }

    public async System.Threading.Tasks.Task CaptureAndQuitAsync(string outDir)
    {
        try
        {
            await CaptureInnerAsync(outDir);
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[Capture] Unhandled exception: {ex}");
            _ctx.CleanupTempRunSaveDir();
            _ctx.Host.GetTree().Quit(1);
        }
    }

    private async System.Threading.Tasks.Task CaptureInnerAsync(string outDir)
    {
        Directory.CreateDirectory(outDir);
        ShopView.InstantTextMode = true;

        // Seed realistic save slots in the isolated temp directory so Title & SaveLoad screenshots show rich data
        var sampleAuto = new GameState { Day = 5, Cash = 214, Phase = GamePhase.MorningBriefing };
        Session.Economy.TryAddItemToWarehouse(sampleAuto, Session.Data, "comic_book", out _);
        Session.Economy.TryAddItemToWarehouse(sampleAuto, Session.Data, "thermos", out _);
        SaveService.SaveAuto(sampleAuto, Session.Data.Config.TotalDays);

        var sampleQuick = new GameState
        {
            Day = 6,
            Cash = 288,
            Phase = GamePhase.CustomerServe,
            Period = DayPeriod.Afternoon,
            Moment = PhaseMoment.During
        };
        Session.Economy.TryAddItemToWarehouse(sampleQuick, Session.Data, "flashlight", out _);
        Session.Economy.TryAddItemToWarehouse(sampleQuick, Session.Data, "thermos", out _);
        SaveService.SaveQuick(sampleQuick, Session.Data.Config.TotalDays);

        var sampleSlot1 = new GameState { Day = 2, Cash = 168, Phase = GamePhase.CustomerServe, DayQuota = 3 };
        Session.Economy.TryAddItemToWarehouse(sampleSlot1, Session.Data, "cloth_bundle", out _);
        Session.Economy.TryAddItemToWarehouse(sampleSlot1, Session.Data, "enamel_mug", out _);
        sampleSlot1.CurrentVisit = new CustomerVisit
        {
            VisitId = "cap_v1",
            QueueSlot = 1,
            CustomerId = "customer_oldman",
            Kind = VisitKind.StoryDialogue,
            DialogueId = "sq1_day2"
        };
        sampleSlot1.CurrentVisit.Hydrate(Session.Data, sampleSlot1.Day);
        SaveService.SaveManual(1, sampleSlot1, Session.Data.Config.TotalDays);

        var sampleSlot3 = new GameState { Day = 14, Cash = 342, Phase = GamePhase.ClosingSettlement };
        Session.Economy.TryAddItemToWarehouse(sampleSlot3, Session.Data, "working_radio", out _);
        Session.Economy.TryAddItemToWarehouse(sampleSlot3, Session.Data, "cloth_shoes", out _);
        Session.Economy.AddMemorial(sampleSlot3, "memorial_snow_globe");
        Session.Economy.AddMemorial(sampleSlot3, "simin_essay");
        SaveService.SaveManual(3, sampleSlot3, Session.Data.Config.TotalDays);

        var sampleSlot4 = new GameState
        {
            Day = 9,
            Cash = 312,
            Phase = GamePhase.AfterHours,
            Period = DayPeriod.Night,
            Moment = PhaseMoment.During
        };
        Session.Economy.TryAddItemToWarehouse(sampleSlot4, Session.Data, "comic_book", out _);
        SaveService.SaveManual(4, sampleSlot4, Session.Data.Config.TotalDays);

        _ctx.ShowTitle();
        await _ctx.WaitFrames(2);
        SaveScreenshot(outDir, "01_title.png");

        if (TitleView.FindChild("LoadSlotsButton", owned: false) is Button titleBookmarksBtn)
        {
            titleBookmarksBtn.EmitSignal(BaseButton.SignalName.Pressed);
            await _ctx.Host.ToSignal(_ctx.Host.GetTree().CreateTimer(0.45), SceneTreeTimer.SignalName.Timeout);
            if (TitleView.FindChild("BookmarkNextPageButton", owned: false) is Button nextPageBtn)
            {
                for (int step = 0; step < 3; step++)
                {
                    int pageNum = TitleView.CurrentBookmarkPage + 1;
                    string file = pageNum == 1 ? "01a_title_bookmarks.png" : $"01a_title_bookmarks_p{pageNum}.png";
                    SaveScreenshot(outDir, file);
                    nextPageBtn.EmitSignal(BaseButton.SignalName.Pressed);
                    await _ctx.Host.ToSignal(_ctx.Host.GetTree().CreateTimer(0.20), SceneTreeTimer.SignalName.Timeout);
                }
            }

            TitleView.TryCloseBookmarks();
            await _ctx.Host.ToSignal(_ctx.Host.GetTree().CreateTimer(0.42), SceneTreeTimer.SignalName.Timeout);
        }

        SettingsView.Open(SettingsContext.Title);
        await _ctx.WaitFrames(2);
        SaveScreenshot(outDir, "01b_title_settings.png");
        SettingsView.Close();

        SaveLoadView.Open(SaveLoadContext.Title, SaveLoadMode.Load);
        await _ctx.WaitFrames(2);
        SaveScreenshot(outDir, "01c_title_load_slots.png");
        SaveLoadView.Close();

        // Day 1 morning gate + opened shop
        SaveService.ClearActiveManualSlot();
        History.Clear();
        Session.StartNewGame(1995);
        await _ctx.WaitFrames(2);
        SaveScreenshot(outDir, "02_morning.png");
        Session.OpenShopForToday();
        await _ctx.WaitFrames(2);
        SaveScreenshot(outDir, "02_day1_open.png");

        var cabinet = ShopView.CabinetBoard;
        var thermosEntry = cabinet.Interaction.Layout.Entries.FirstOrDefault(e => !e.IsOffer && e.ItemId == "thermos");
        if (thermosEntry is not null)
        {
            cabinet.SimulateHoverAt(cabinet.ItemRect(thermosEntry.Key).GetCenter());
            if (!_ctx.AssertCheck(
                    cabinet.TooltipText == "铁皮暖水瓶（预估售价：37 元）",
                    $"Thermos tooltip verified during capture (got '{cabinet.TooltipText}')")) return;
        }

        OverlaysView.Open(OverlayMode.Commissions);
        await _ctx.WaitFrames(2);
        SaveScreenshot(outDir, "02c_commissions.png");
        OverlaysView.Close();
        ShopView.SetActiveOverlay(OverlayMode.None);

        // Advance Wang Aunt's linear intro to choice node & linear reply
        int seekGuard = 0;
        while (Session.ActiveDialogue is { Choices.Count: 0 } && seekGuard++ < 10)
        {
            Session.AdvanceDialogue();
        }
        await _ctx.WaitFrames(2);
        SaveScreenshot(outDir, "03_avg_dialogue.png");

        if (Session.ActiveDialogue is { Choices.Count: > 0 } firstDlg)
        {
            var firstChoice = firstDlg.Choices.First(c => c.IsAvailable);
            History.RecordLine(Session.State.Day, "阿林", firstChoice.Definition.Text, LogEntryKind.Choice);
            Session.SelectDialogueChoice(firstChoice.Index);
            await _ctx.WaitFrames(2);
            SaveScreenshot(outDir, "03b_avg_linear.png");
        }

        _ctx.OpenInGameSettings();
        await _ctx.WaitFrames(2);
        SaveScreenshot(outDir, "03c_ingame_settings.png");
        SettingsView.Close();

        _ctx.OpenInGameSaveLoad(SaveLoadMode.Save);
        await _ctx.WaitFrames(2);
        SaveScreenshot(outDir, "03d_ingame_save_slots.png");
        SaveLoadView.Close();

        // Advance through story dialogue to reach a trade visit
        int guard = 0;
        while (Session.State.Phase == GamePhase.CustomerServe &&
               Session.State.CurrentVisit?.Kind == VisitKind.StoryDialogue &&
               guard++ < 20)
        {
            if (Session.ActiveDialogue is { Choices.Count: > 0 } dlg)
            {
                var avail = dlg.Choices.FirstOrDefault(c => c.IsAvailable);
                if (avail is not null)
                {
                    History.RecordLine(Session.State.Day, "阿林", avail.Definition.Text, LogEntryKind.Choice);
                    Session.SelectDialogueChoice(avail.Index);
                }
                else Session.AdvanceDialogue();
            }
            else
            {
                Session.AdvanceDialogue();
            }
        }
        await _ctx.WaitFrames(2);
        SaveScreenshot(outDir, "04_counter_trade.png");

        // Deterministic drag + rotate thermos onto centered 3x3 counter for connected storage screenshot
        var counter = ShopView.CounterBoard;
        var dragThermos = cabinet.Interaction.Layout.Entries.FirstOrDefault(e => !e.IsOffer && e.ItemId == "thermos");
        if (dragThermos is not null)
        {
            cabinet.SimulateBeginDragAt(cabinet.ItemRect(dragThermos.Key).Position + new Vector2(20, 20));
            var targetLocal = counter.GridRect.Position + new Vector2(0.4f, 1.4f) * counter.CellSize;
            counter.SimulateHoverAt(targetLocal);
            _ctx.PushKeyPress(Key.R);
            await _ctx.WaitFrames(1);
            counter.SimulateDropAt(targetLocal);
            await _ctx.WaitFrames(2);
            SaveScreenshot(outDir, "04c_connected_storage.png");
        }

        OverlaysView.Open(OverlayMode.Inventory);
        await _ctx.WaitFrames(2);
        SaveScreenshot(outDir, "05_workbench_inventory.png");

        OverlaysView.Open(OverlayMode.Commissions);
        await _ctx.WaitFrames(2);
        SaveScreenshot(outDir, "06_workbench_commissions.png");

        OverlaysView.Open(OverlayMode.Backlog);
        await _ctx.WaitFrames(2);
        SaveScreenshot(outDir, "07_avg_backlog.png");
        OverlaysView.Close();
        ShopView.SetActiveOverlay(OverlayMode.None);

        // Finish Day 1 through CloseShop -> torn-paper Settlement receipt -> Night -> Day 2 Ledger
        int finishGuard = 0;
        while (Session.State.Phase == GamePhase.CustomerServe && finishGuard++ < 60)
        {
            if (Session.IsAwaitingCloseShop)
            {
                await _ctx.WaitFrames(2);
                SaveScreenshot(outDir, "08b_closing_gate.png");
                Session.CloseShopForToday();
                break;
            }
            if (Session.IsInPostTradeDialogue)
            {
                Session.AdvancePostTradeDialogue();
                continue;
            }
            if (Session.State.CurrentVisit?.Kind == VisitKind.StoryDialogue && Session.ActiveDialogue is not null)
            {
                var avail = Session.ActiveDialogue.Choices.FirstOrDefault(c => c.IsAvailable);
                if (avail is not null) Session.SelectDialogueChoice(avail.Index);
                else Session.AdvanceDialogue();
            }
            else
            {
                Session.DeclineCurrentTrade();
            }
        }
        await _ctx.WaitFrames(2);
        SaveScreenshot(outDir, "09_settlement.png");

        Session.ProceedFromSettlement();
        await _ctx.WaitFrames(2);
        SaveScreenshot(outDir, "09b_night_gate.png");
        if (Session.IsAwaitingEndDay)
        {
            Session.EndDay();
        }
        OverlaysView.Open(OverlayMode.Ledger);
        await _ctx.WaitFrames(2);
        SaveScreenshot(outDir, "10_workbench_ledger.png");
        OverlaysView.Close();
        ShopView.SetActiveOverlay(OverlayMode.None);

        // Capture Good Ending (collapsed & expanded drawers) and Bankruptcy Ending
        ShopView.Visible = false;
        TitleView.Visible = false;
        EndingView.Visible = true;
        Session.State.Day = 20;
        Session.State.Cash = 328;
        Session.State.Phase = GamePhase.GoodEnding;
        Session.Economy.AddMemorial(Session.State, "memorial_snow_globe");
        Session.Economy.AddMemorial(Session.State, "simin_essay");
        Session.State.Story.SetFlag("sq1_completed", 1);
        Session.State.Story.SetFlag("sq2_completed", 1);
        Session.State.Story.SetFlag("sq3_essay_received", 1);
        Session.State.Story.SetFlag("sq4_toy_sales", 4);
        Session.State.Story.SetFlag("sq4_completed", 1);
        Session.State.Story.SetFlag("sq5_completed", 1);
        EndingView.ShowEnding(Session);
        _ctx.RefreshSaveEntryPoints();
        await _ctx.WaitFrames(2);
        SaveScreenshot(outDir, "11_ending_good.png");

        if (EndingView.FindChild("EndingEpilogueToggle", owned: false) is Button capEndEp &&
            EndingView.FindChild("EndingMemorialToggle", owned: false) is Button capEndMem)
        {
            capEndEp.EmitSignal(BaseButton.SignalName.Pressed);
            capEndMem.EmitSignal(BaseButton.SignalName.Pressed);
            await _ctx.WaitFrames(2);
            SaveScreenshot(outDir, "11b_ending_good_expanded.png");
            EndingView.TryCollapseDrawers();
        }

        Session.State.Day = 8;
        Session.State.Cash = -12;
        Session.State.MemorialItems.Clear();
        Session.State.Phase = GamePhase.Bankruptcy;
        EndingView.ShowEnding(Session);
        await _ctx.WaitFrames(2);
        SaveScreenshot(outDir, "12_ending_bankruptcy.png");

        // Showcase multi-cell items in 6x8 wooden cabinet: comic_book (2x1), flashlight (1x2), thermos (1x2), working_radio (2x2), radio_parts (1x1)
        EndingView.Visible = false;
        ShopView.Visible = true;
        ShopView.ResetSceneState();
        Session.StartNewGame(1995);
        Session.State.Story.SetFlag("main_opening_done", 1);
        Session.State.Cash = 220;
        Session.State.WarehouseItems.Clear();
        Session.State.CounterItem = null;
        Session.State.PendingDeliveryItemIds.Clear();
        Session.State.StoragePlacements.Clear();

        Session.Economy.TryAddItemToWarehouse(Session.State, Session.Data, "comic_book", out _);
        Session.Economy.TryAddItemToWarehouse(Session.State, Session.Data, "flashlight", out _);
        Session.Economy.TryAddItemToWarehouse(Session.State, Session.Data, "thermos", out _);
        Session.Economy.TryAddItemToWarehouse(Session.State, Session.Data, "working_radio", out _);
        Session.Economy.TryAddItemToWarehouse(Session.State, Session.Data, "radio_parts", out _);
        Session.Economy.TryAddItemToWarehouse(Session.State, Session.Data, "enamel_mug", out _);
        Session.Economy.TryAddItemToWarehouse(Session.State, Session.Data, "rubiks_cube", out _);
        Session.Economy.TryAddItemToWarehouse(Session.State, Session.Data, "encyclopedia", out _);
        Session.Economy.AddMemorial(Session.State, "memorial_snow_globe");
        Session.Economy.AddMemorial(Session.State, "simin_essay");
        Session.State.ActiveCommissions.Add(new ActiveCommission { InstanceId = "c1", RecipeId = "comm_cloth_shoes", StartDay = 1, DueDay = 2 });
        Session.State.Phase = GamePhase.CustomerServe;
        Session.State.DayQuota = 3;
        Session.State.ResetDailyVisitorTracking();
        Session.State.TodayLedger.CustomersServed = 0;
        Session.State.CurrentVisit = new CustomerVisit
        {
            VisitId = "cap_showcase_trade",
            QueueSlot = 1,
            CustomerId = "npc_male_001",
            Kind = VisitKind.TradeSellToShop,
            OfferItemId = "malted_milk"
        };
        Session.LoadState(Session.State);
        await _ctx.WaitFrames(3);
        SaveScreenshot(outDir, "14_showcase_footprints.png");

        // Capture left-click item detail card on cabinet (with commission hint) and on counter offer
        var showcaseRadioParts = cabinet.Interaction.Layout.Entries.FirstOrDefault(e => !e.IsOffer && e.ItemId == "radio_parts");
        if (showcaseRadioParts is not null)
        {
            var radioCenter = cabinet.GetGlobalRect().Position + cabinet.ItemRect(showcaseRadioParts.Key).GetCenter();
            _ctx.PushMouseClick(radioCenter, MouseButton.Left);
            await _ctx.WaitFrames(2);
            SaveScreenshot(outDir, "04d_item_detail_cabinet.png");
        }

        var showcaseOffer = counter.Interaction.Layout.Entries.FirstOrDefault(e => e.IsOffer && e.ItemId == "malted_milk");
        if (showcaseOffer is not null)
        {
            var offerCenter = counter.GetGlobalRect().Position + counter.ItemRect(showcaseOffer.Key).GetCenter();
            _ctx.PushMouseClick(offerCenter, MouseButton.Left);
            await _ctx.WaitFrames(2);
            SaveScreenshot(outDir, "04e_item_detail_counter_offer.png");
        }

        if (ShopView.FindChild("CounterTradeButton", owned: false) is Button showcaseTradeBtn && !showcaseTradeBtn.Disabled)
        {
            showcaseTradeBtn.EmitSignal(BaseButton.SignalName.Pressed);
            await _ctx.WaitFrames(2);
            SaveScreenshot(outDir, "14b_trade_feedback.png");
        }

        // Simin pure narration composition book scene
        Session.State.CurrentVisit = new CustomerVisit
        {
            VisitId = "cap_story_trade",
            QueueSlot = 2,
            CustomerId = "customer_oldman",
            Kind = VisitKind.StoryDialogue,
            DialogueId = "sq1_day2"
        };
        Session.State.ActiveDialogueNodeId = "n05";
        Session.LoadState(Session.State);
        await _ctx.WaitFrames(2);
        SaveScreenshot(outDir, "03e_story_trade.png");

        Session.State.CurrentVisit = new CustomerVisit
        {
            VisitId = "cap_simin",
            QueueSlot = 2,
            CustomerId = "customer_simin",
            Kind = VisitKind.StoryDialogue,
            DialogueId = "sq3_simin_essay"
        };
        Session.State.ActiveDialogueNodeId = "notebook";
        Session.LoadState(Session.State);
        await _ctx.WaitFrames(2);
        SaveScreenshot(outDir, "20_pure_narration_avg.png");

        if (Session.Data.Dialogues.ContainsKey("sq5_linan_day1"))
        {
            Session.State.CurrentVisit = new CustomerVisit
            {
                VisitId = "cap_linan",
                QueueSlot = 3,
                CustomerId = "customer_linan",
                Kind = VisitKind.StoryDialogue,
                DialogueId = "sq5_linan_day1"
            };
            Session.State.ActiveDialogueNodeId = null;
            Session.LoadState(Session.State);
            await _ctx.WaitFrames(2);
            SaveScreenshot(outDir, "21_sq5_linan_avg.png");
        }

        GD.Print($"[Capture] Saved screenshots to {outDir}");
        _ctx.CleanupTempRunSaveDir();
        _ctx.Host.GetTree().Quit(0);
    }

    private void SaveScreenshot(string outDir, string filename)
    {
        _ctx.Host.GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, filename));
    }
}
#endif
