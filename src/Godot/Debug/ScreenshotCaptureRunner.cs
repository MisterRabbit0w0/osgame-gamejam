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
        SaveService.SaveAuto(sampleAuto);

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
        SaveService.SaveQuick(sampleQuick);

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
        SaveService.SaveManual(1, sampleSlot1);

        var sampleSlot3 = new GameState { Day = 14, Cash = 342, Phase = GamePhase.ClosingSettlement };
        Session.Economy.TryAddItemToWarehouse(sampleSlot3, Session.Data, "working_radio", out _);
        Session.Economy.TryAddItemToWarehouse(sampleSlot3, Session.Data, "cloth_shoes", out _);
        Session.Economy.AddMemorial(sampleSlot3, "memorial_snow_globe");
        Session.Economy.AddMemorial(sampleSlot3, "simin_essay");
        SaveService.SaveManual(3, sampleSlot3);

        var sampleSlot4 = new GameState
        {
            Day = 9,
            Cash = 312,
            Phase = GamePhase.AfterHours,
            Period = DayPeriod.Night,
            Moment = PhaseMoment.During
        };
        Session.Economy.TryAddItemToWarehouse(sampleSlot4, Session.Data, "comic_book", out _);
        SaveService.SaveManual(4, sampleSlot4);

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
            int thermosSellPrice = Session.Data.GetItem("thermos")!.SellPrice;
            cabinet.SimulateHoverAt(cabinet.ItemRect(thermosEntry.Key).GetCenter());
            if (!_ctx.AssertCheck(
                    cabinet.TooltipText == $"铁皮暖水瓶（预估售价：{thermosSellPrice} 元）",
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
            History.RecordLine(Session.State.Day, "李霏", firstChoice.Definition.Text, LogEntryKind.Choice);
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
                    History.RecordLine(Session.State.Day, "李霏", avail.Definition.Text, LogEntryKind.Choice);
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

        OverlaysView.Open(OverlayMode.Commissions);
        await _ctx.WaitFrames(2);
        SaveScreenshot(outDir, "06_workbench_commissions.png");

        // Also capture Commissions with an active in-flight order + armed confirmation + per-recipe daily limit ('今日已派')
        if (OverlaysView.FindChild("CommissionDispatchButton_comm_cloth_shoes", owned: false) is Button capShoesBtn && !capShoesBtn.Disabled)
        {
            capShoesBtn.EmitSignal(BaseButton.SignalName.Pressed);
            await _ctx.WaitFrames(2);
            SaveScreenshot(outDir, "06b_commissions_armed.png");
            if (OverlaysView.FindChild("CommissionDispatchButton_comm_cloth_shoes", owned: false) is Button capShoesConfirm)
            {
                capShoesConfirm.EmitSignal(BaseButton.SignalName.Pressed);
                await _ctx.WaitFrames(2);
                SaveScreenshot(outDir, "06c_commissions_active_limit.png");
            }
        }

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

        // Capture Good Ending (collapsed & expanded drawers) and Bankruptcy Ending
        ShopView.Visible = false;
        TitleView.Visible = false;
        EndingView.Visible = true;
        Session.State.Day = 15;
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

        // Capture prominent Commission exclamation badge on active '委托 1' button
        Session.State.ActiveCommissions[0].DueDay = Session.State.Day;
        ShopView.Refresh(SessionChangeKind.Commissions);
        await _ctx.WaitFrames(2);
        SaveScreenshot(outDir, "14c_commission_alert.png");
        Session.State.ActiveCommissions[0].DueDay = Session.State.Day + 1;
        ShopView.Refresh(SessionChangeKind.Commissions);
        await _ctx.WaitFrames(1);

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

        // Capture longest dialogue lines at Normal (20px) and Large (23px)
        await CaptureLongestLinePairAsync(outDir, "22_long_father_words", "customer_aunt_wang", "main_day1_opening", "father_words");
        await CaptureLongestLinePairAsync(outDir, "23_long_simin_gift", "customer_simin", "sq3_simin_essay", "gift");
        await CaptureLongestLinePairAsync(outDir, "24_long_day9_memory", "customer_uncle_zhang", "main_day9_midgame", "memory");
        _ctx.SettingsService.Update(s => s.DialogueFontSize = DialogueFontSizePreset.Normal);
        await _ctx.WaitFrames(2);

        // Capture 6x5 full cabinet + counter overflow ('待整理 N'), 2-click discard recovery, and drag trash zone
        await CaptureOverflowScenarioAsync(outDir);

        // Capture defensive 4-line auto-fit safety valve, dusk lighting tween midpoint, and title->shop fade midpoint
        await CapturePhase2VisualChecksAsync(outDir);

        // Measure exact Godot Label.GetLineCount() across all 32 dialogues & customer lines for bundled OTF fonts
        await RunDialogueWrapAuditAsync(outDir);

        GD.Print($"[Capture] Saved screenshots to {outDir}");
        _ctx.CleanupTempRunSaveDir();
        _ctx.Host.GetTree().Quit(0);
    }

    private async System.Threading.Tasks.Task CapturePhase2VisualChecksAsync(string outDir)
    {
        // Reset to Day 1 opening for clean dialogue auto-fit & lighting/fade shots
        Session.StartNewGame(1995);
        Session.OpenShopForToday();
        await _ctx.WaitFrames(2);

        // 1. Defensive FitDialogueLabelToBox() stress test on a 104-char synthetic line at 23px
        _ctx.SettingsService.Update(s => s.DialogueFontSize = DialogueFontSizePreset.Large);
        await _ctx.WaitFrames(2);
        ShopView.SetDialoguePreviewTextForCapture(
            "老爷子让我给你捎句话，知道你在城里做过酒店前台，讲究照章办事，可在这老街上还是照他定下的明码实价来，街坊们才敢常来常往。他说这十五天不图你挣大钱，只要水电不断档、把铺子照应稳当就算立功，顺便再多加十几个字测四行截断。");
        await _ctx.WaitFrames(2);
        SaveScreenshot(outDir, "26_autofit_104ch_23px.png");
        _ctx.SettingsService.Update(s => s.DialogueFontSize = DialogueFontSizePreset.Normal);
        await _ctx.WaitFrames(2);

        // 2. Smooth lighting transition midpoint (Afternoon -> Closing dusk)
        ShopView.PreviewLightingBlendForCapture(DayPeriod.Afternoon, DayPeriod.Closing, 0.55f);
        await _ctx.WaitFrames(2);
        SaveScreenshot(outDir, "27_lighting_dusk_mid.png");

        // 3. Title -> Shop fade-in curtain midpoint
        ShopView.PreviewLightingBlendForCapture(DayPeriod.Morning, DayPeriod.Forenoon, 1.0f);
        if (_ctx.Host is GameRoot root)
        {
            root.SetSceneFadeOverlayAlphaForCapture(0.45f);
            await _ctx.WaitFrames(2);
            SaveScreenshot(outDir, "28_title_to_shop_fade_mid.png");
            root.SetSceneFadeOverlayAlphaForCapture(0f);
        }
    }

    private async System.Threading.Tasks.Task CaptureLongestLinePairAsync(
        string outDir,
        string baseName,
        string customerId,
        string dialogueId,
        string nodeId)
    {
        if (!Session.Data.Dialogues.ContainsKey(dialogueId)) return;
        EndingView.Visible = false;
        TitleView.Visible = false;
        OverlaysView.ForceClose();
        ShopView.SetActiveOverlay(OverlayMode.None);
        ShopView.Visible = true;

        Session.State.Phase = GamePhase.CustomerServe;
        Session.State.Period = DayPeriod.Forenoon;
        Session.State.Moment = PhaseMoment.During;
        Session.State.DayQuota = 5;
        Session.State.CurrentVisit = new CustomerVisit
        {
            VisitId = $"cap_{baseName}",
            QueueSlot = 1,
            CustomerId = customerId,
            Kind = VisitKind.StoryDialogue,
            DialogueId = dialogueId
        };
        Session.State.ActiveDialogueNodeId = nodeId;
        Session.LoadState(Session.State);

        _ctx.SettingsService.Update(s => s.DialogueFontSize = DialogueFontSizePreset.Normal);
        await _ctx.WaitFrames(3);
        SaveScreenshot(outDir, $"{baseName}_20px.png");

        _ctx.SettingsService.Update(s => s.DialogueFontSize = DialogueFontSizePreset.Large);
        await _ctx.WaitFrames(3);
        SaveScreenshot(outDir, $"{baseName}_23px.png");
    }

    private async System.Threading.Tasks.Task CaptureOverflowScenarioAsync(string outDir)
    {
        EndingView.Visible = false;
        TitleView.Visible = false;
        OverlaysView.ForceClose();
        ShopView.SetActiveOverlay(OverlayMode.None);
        ShopView.Visible = true;
        ShopView.ResetSceneState();

        Session.StartNewGame(1995);
        Session.State.Story.SetFlag("main_opening_done", 1);
        Session.State.Cash = 180;
        Session.State.WarehouseItems.Clear();
        Session.State.CounterItem = null;
        Session.State.PendingDeliveryItemIds.Clear();
        Session.State.StoragePlacements.Clear();

        // Fill 6x5 = 30 cells in cabinet + 3x3 = 9 cells on counter, then push 2 overflow items
        // 7x working_radio (2x2 = 28 cells) + 2x enamel_mug (1x1 = 2 cells) => 30 cells full cabinet
        for (int i = 0; i < 7; i++) Session.Economy.AddItemWithFallback(Session.State, Session.Data, "working_radio");
        for (int i = 0; i < 2; i++) Session.Economy.AddItemWithFallback(Session.State, Session.Data, "enamel_mug");
        // Fill 3x3 counter (9 cells) with 2x2 + 2x1 + 1x2 + 1x1 + overflow items
        Session.Economy.AddItemWithFallback(Session.State, Session.Data, "stamp_album");    // 2x2 = 4
        Session.Economy.AddItemWithFallback(Session.State, Session.Data, "comic_book");     // 2x1 = 2
        Session.Economy.AddItemWithFallback(Session.State, Session.Data, "thermos");        // 1x2 = 2
        Session.Economy.AddItemWithFallback(Session.State, Session.Data, "milk_candy");     // 1x1 = 1
        // Now both 6x5 cabinet (30/30) and 3x3 counter (9/9) are 100% packed; add 2 more items to trigger overflow!
        Session.Economy.AddItemWithFallback(Session.State, Session.Data, "cloth_shoes");    // 2x1 overflow
        Session.Economy.AddItemWithFallback(Session.State, Session.Data, "vegetables");     // 1x1 overflow

        Session.State.Phase = GamePhase.CustomerServe;
        Session.State.Period = DayPeriod.Forenoon;
        Session.State.Moment = PhaseMoment.During;
        Session.State.DayQuota = 4;
        Session.State.CurrentVisit = new CustomerVisit
        {
            VisitId = "cap_overflow_visit",
            QueueSlot = 1,
            CustomerId = "npc_male_001",
            Kind = VisitKind.TradeSellToShop,
            OfferItemId = "flashlight"
        };
        Session.LoadState(Session.State);
        await _ctx.WaitFrames(3);
        SaveScreenshot(outDir, "25_overflow_cabinet.png");

        // Preview drag-to-discard wooden drop zone at cabinet bottom
        ShopView.SetTrashZonePreviewForCapture(true);
        await _ctx.WaitFrames(2);
        SaveScreenshot(outDir, "25a_overflow_drag_trash_zone.png");
        ShopView.SetTrashZonePreviewForCapture(false);

        // Left-click a cabinet radio -> arm 2-click '确认丢弃' on torn-paper ItemDetailCard
        var cab = ShopView.CabinetBoard;
        var radioEntry = cab.Interaction.Layout.Entries.FirstOrDefault(e => !e.IsOffer && e.ItemId == "working_radio");
        if (radioEntry is not null)
        {
            var center = cab.GetGlobalRect().Position + cab.ItemRect(radioEntry.Key).GetCenter();
            _ctx.PushMouseClick(center, MouseButton.Left);
            await _ctx.WaitFrames(2);
            if (ShopView.ItemDetailCard.FindChild("ItemDetailDiscardButton", owned: false) is Button detailDiscardBtn)
            {
                detailDiscardBtn.EmitSignal(BaseButton.SignalName.Pressed);
                await _ctx.WaitFrames(2);
            }
            SaveScreenshot(outDir, "25b_overflow_detail_discard_armed.png");
            ShopView.DismissItemDetail(playSfx: false);
        }

        // Confirm discarding 1 working_radio (2x2) via ItemDetailCard to verify overflow auto-places onto cabinet
        if (radioEntry is not null)
        {
            var center = cab.GetGlobalRect().Position + cab.ItemRect(radioEntry.Key).GetCenter();
            _ctx.PushMouseClick(center, MouseButton.Left);
            await _ctx.WaitFrames(2);
            if (ShopView.ItemDetailCard.FindChild("ItemDetailDiscardButton", owned: false) is Button armBtn)
            {
                armBtn.EmitSignal(BaseButton.SignalName.Pressed);
                await _ctx.WaitFrames(1);
                armBtn.EmitSignal(BaseButton.SignalName.Pressed);
                await _ctx.WaitFrames(2);
            }
            SaveScreenshot(outDir, "25d_overflow_after_recover.png");
        }
    }

    private async System.Threading.Tasks.Task RunDialogueWrapAuditAsync(string outDir)
    {
        var sb = new System.Text.StringBuilder();
        var liveLbl = ShopView.DialogueLabel;
        float liveWidth = liveLbl.Size.X;
        sb.AppendLine($"DialogueLabel live size: {liveLbl.Size} (width={liveWidth:F2}px), AvgWindow={ShopView.AvgWindowGlobalRect}");
        sb.AppendLine($"ShopView WallRack={ShopView.WallRackGlobalRect}, Footer={ShopView.FooterGlobalRect}");
        sb.AppendLine($"OverlaysView ModalCard={OverlaysView.ModalCardGlobalRect}");
        sb.AppendLine($"EndingView LampGlow={EndingView.LampGlowGlobalRect} (alpha={EndingView.LampGlowAlpha:F2}), Card={EndingView.CardGlobalRect}");

        var fonts = new List<(string Name, Font Font)>
        {
            ("ShopTheme.FontRegular", ShopTheme.FontRegular),
            ("ShopTheme.FontSemibold", ShopTheme.FontSemibold),
            ("ShopTheme.FontSerif", ShopTheme.FontSerif)
        };
        foreach (var (name, f) in new (string, Font)[]
                 {
                     ("ShopTheme.FontRegular", ShopTheme.FontRegular),
                     ("ShopTheme.FontSemibold", ShopTheme.FontSemibold),
                     ("ShopTheme.FontSerif", ShopTheme.FontSerif),
                     ("ShopClock.NumeralFont", ShopClock.NumeralFont)
                 })
        {
            sb.AppendLine($"Font probe {name}: loaded={f is not null}, type={f?.GetType().Name}, HasChar('稳')={f?.HasChar('稳')}, HasChar('¥')={f?.HasChar('¥')}, HasChar('「')={f?.HasChar('「')}, HasChar('▼')={f?.HasChar('▼')}, HasChar('▶')={f?.HasChar('▶')}, HasChar('▸')={f?.HasChar('▸')}, HasChar('‹')={f?.HasChar('‹')}, HasChar('×')={f?.HasChar('×')}, HasChar(':')={f?.HasChar(':')}, Height@20={f?.GetHeight(20):F2}, Height@23={f?.GetHeight(23):F2}");
        }

        // Collect all dialogue texts exactly as rendered in ShopView.Dialogue.cs
        var dialogueEntries = new List<(string Key, string Text)>();
        foreach (var dlg in Session.Data.Dialogues.Values.OrderBy(d => d.Id, StringComparer.Ordinal))
        {
            foreach (var node in dlg.Nodes.Values.OrderBy(n => n.Id, StringComparer.Ordinal))
            {
                bool isPureNarration = ShopTheme.TryUnwrapPureNarration(node.Text, out var unwrapped);
                string rendered = isPureNarration ? unwrapped : node.Text;
                dialogueEntries.Add(($"{dlg.Id}#{node.Id}", rendered));
            }
        }
        var customerEntries = new List<(string Key, string Text)>();
        foreach (var cust in Session.Data.Customers.Values.OrderBy(c => c.Id, StringComparer.Ordinal))
        {
            int idx = 0;
            foreach (var tmpl in cust.SellGreetingTemplates.Concat(cust.BuyGreetingTemplates))
            {
                var expanded = tmpl.Replace("{item}", "坏掉的半导体收音机", StringComparison.Ordinal);
                customerEntries.Add(($"cust:{cust.Id}#greet{idx++}", ShopTheme.QuoteSpeech(expanded)));
            }
            foreach (var group in cust.SellAcceptedLines.Concat(cust.BuyAcceptedLines).Concat(cust.SellDeclinedLines).Concat(cust.BuyDeclinedLines))
            {
                foreach (var line in group)
                {
                    var expanded = line.Replace("{item}", "坏掉的半导体收音机", StringComparison.Ordinal);
                    customerEntries.Add(($"cust:{cust.Id}#post{idx++}", ShopTheme.QuoteSpeech(expanded)));
                }
            }
        }

        float measureWidth = liveWidth > 100f ? liveWidth : 777.6f;
        var probe = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Size = new Vector2(measureWidth, 300f),
            CustomMinimumSize = new Vector2(measureWidth, 0f),
            Visible = true,
            Modulate = new Color(1, 1, 1, 0)
        };
        _ctx.Host.AddChild(probe);
        await _ctx.WaitFrames(1);

        string synthetic110 = "老爷子让我给你捎句话，知道你在城里做过酒店前台，讲究照章办事，可在这老街上还是照他定下的明码实价来，街坊们才敢常来常往。他说这十五天不图你挣大钱，只要水电不断档、把铺子照应稳当就算立功，顺便再多加十几个字测四行截断。";

        foreach (var (fontName, font) in fonts)
        {
            foreach (var (sizeLabel, fontSize, lineSpacing) in new[] { ("Normal_20px", 20, 7), ("Large_23px", 23, 6) })
            {
                probe.AddThemeFontOverride("font", font);
                probe.AddThemeFontSizeOverride("font_size", fontSize);
                probe.AddThemeConstantOverride("line_spacing", lineSpacing);

                // Positive control check using both Label.GetLineCount() and TextParagraph.GetLineCount()
                probe.Text = synthetic110;
                int ctrlLabelLines = probe.GetLineCount();
                int ctrlTpLines;
                using (var tpCtrl = new TextParagraph { Width = measureWidth, BreakFlags = TextServer.LineBreakFlag.Mandatory | TextServer.LineBreakFlag.WordBound | TextServer.LineBreakFlag.Adaptive })
                {
                    tpCtrl.AddString(synthetic110, font, fontSize);
                    ctrlTpLines = tpCtrl.GetLineCount();
                }

                var allOver3 = new List<(int LabelLines, int TpLines, int Chars, float LastLineW, string Key, string Sample)>();
                var topTight = new List<(int LabelLines, int TpLines, int Chars, float LastLineW, string Key, string Sample)>();
                int maxLabelLines = 0;
                int maxTpLines = 0;

                foreach (var (key, text) in dialogueEntries.Concat(customerEntries))
                {
                    probe.Text = text;
                    int lLines = probe.GetLineCount();
                    int tpLines;
                    float lastW;
                    using (var tp = new TextParagraph { Width = measureWidth, BreakFlags = TextServer.LineBreakFlag.Mandatory | TextServer.LineBreakFlag.WordBound | TextServer.LineBreakFlag.Adaptive })
                    {
                        tp.AddString(text, font, fontSize);
                        tpLines = tp.GetLineCount();
                        lastW = tpLines > 0 ? tp.GetLineSize(tpLines - 1).X : 0f;
                    }

                    if (lLines > maxLabelLines) maxLabelLines = lLines;
                    if (tpLines > maxTpLines) maxTpLines = tpLines;

                    var rec = (lLines, tpLines, text.Length, lastW, key, text.Length > 34 ? text[..34] + "…" : text);
                    if (lLines > 3 || tpLines > 3) allOver3.Add(rec);
                    if (lLines >= 3 || tpLines >= 3) topTight.Add(rec);
                }

                sb.AppendLine($"\n=== {fontName} @ {sizeLabel} (width={measureWidth:F1}px | ctrl110: Label={ctrlLabelLines}L, TP={ctrlTpLines}L) ===");
                sb.AppendLine($"  Dialogues={dialogueEntries.Count}, CustomerLines={customerEntries.Count}, >3L={allOver3.Count}, 3L_count={topTight.Count}, maxLabel={maxLabelLines}L, maxTP={maxTpLines}L");
                if (allOver3.Count > 0)
                {
                    sb.AppendLine("  OVER 3 LINES:");
                    foreach (var item in allOver3.OrderByDescending(x => Math.Max(x.LabelLines, x.TpLines)).ThenByDescending(x => x.Chars))
                    {
                        sb.AppendLine($"    [Label={item.LabelLines}L TP={item.TpLines}L | {item.Chars}ch | lastLine={item.LastLineW:F0}/{measureWidth:F0}px] {item.Key}: {item.Sample}");
                    }
                }
                sb.AppendLine("  Top 8 tightest 3-line nodes:");
                foreach (var item in topTight.OrderByDescending(x => x.TpLines).ThenByDescending(x => x.LastLineW).Take(8))
                {
                    sb.AppendLine($"    [Label={item.LabelLines}L TP={item.TpLines}L | {item.Chars}ch | lastLine={item.LastLineW:F0}/{measureWidth:F0}px] {item.Key}: {item.Sample}");
                }
            }
        }

        probe.GetParent()?.RemoveChild(probe);
        probe.QueueFree();

        var reportPath = Path.Combine(outDir, "wrap_audit.txt");
        File.WriteAllText(reportPath, sb.ToString());
        GD.Print($"[Capture] Wrote wrap audit to {reportPath}");
    }

    private void SaveScreenshot(string outDir, string filename)
    {
        _ctx.Host.GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, filename));
    }
}
#endif
