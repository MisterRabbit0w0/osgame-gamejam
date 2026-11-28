#if DEBUG
using Godot;
using Shopkeeper.Core;
using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;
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
        Session.Economy.TryAddItemToWarehouse(sampleAuto, Session.Data, "comic_book", out _);
        Session.Economy.TryAddItemToWarehouse(sampleAuto, Session.Data, "thermos", out _);
        SaveService.SaveAuto(sampleAuto, Session.Data.Config.TotalDays);

        var sampleSlot1 = new GameState { Day = 2, Cash = 168, Phase = GamePhase.CustomerServe, DayQuota = 3 };
        Session.Economy.TryAddItemToWarehouse(sampleSlot1, Session.Data, "cloth_bundle", out _);
        Session.Economy.TryAddItemToWarehouse(sampleSlot1, Session.Data, "enamel_mug", out _);
        Session.Economy.TryAddItemToWarehouse(sampleSlot1, Session.Data, "enamel_mug", out _);
        sampleSlot1.CurrentVisit = new CustomerVisit
        {
            VisitId = "cap_v1",
            QueueSlot = 1,
            CustomerId = "customer_oldman",
            Kind = VisitKind.StoryDialogue,
            DialogueId = "sq1_oldman_regular"
        };
        sampleSlot1.CurrentVisit.Hydrate(Session.Data, sampleSlot1.Day);
        SaveService.SaveManual(1, sampleSlot1, Session.Data.Config.TotalDays);

        var sampleSlot3 = new GameState { Day = 14, Cash = 342, Phase = GamePhase.ClosingSettlement };
        Session.Economy.TryAddItemToWarehouse(sampleSlot3, Session.Data, "working_radio", out _);
        Session.Economy.TryAddItemToWarehouse(sampleSlot3, Session.Data, "cloth_shoes", out _);
        Session.Economy.TryAddItemToWarehouse(sampleSlot3, Session.Data, "cloth_shoes", out _);
        Session.Economy.AddMemorial(sampleSlot3, "memorial_pocket_watch");
        Session.Economy.AddMemorial(sampleSlot3, "memorial_teacup");
        SaveService.SaveManual(3, sampleSlot3, Session.Data.Config.TotalDays);

        _ctx.RefreshSaveEntryPoints();

        await _ctx.WaitFrames(2);
        SaveScreenshot(outDir, "01_title.png");

        if (TitleView.FindChild("TitleContinueDetailToggle", owned: false) is Button titleDetailBtn)
        {
            titleDetailBtn.EmitSignal(BaseButton.SignalName.Pressed);
            await _ctx.WaitFrames(2);
            SaveScreenshot(outDir, "01d_title_continue_detail.png");
            TitleView.TryCollapseDetails();
            await _ctx.WaitFrames(1);
        }

        SettingsView.Open(SettingsContext.Title);
        await _ctx.WaitFrames(2);
        SaveScreenshot(outDir, "01b_title_settings.png");
        SettingsView.Close();

        SaveLoadView.Open(SaveLoadContext.Title, SaveLoadMode.Load);
        await _ctx.WaitFrames(2);
        SaveScreenshot(outDir, "01c_title_load_slots.png");
        SaveLoadView.Close();

        SaveService.ClearActiveManualSlot();
        History.Clear();
        Session.StartNewGame(1995);
        await _ctx.WaitFrames(2);
        SaveScreenshot(outDir, "02_morning.png");

        if (ShopView.FindChild("HudTelemetryToggle", owned: false) is Button capHudTelemetryBtn)
        {
            capHudTelemetryBtn.EmitSignal(BaseButton.SignalName.Pressed);
            await _ctx.WaitFrames(2);
            SaveScreenshot(outDir, "02d_hud_telemetry_open.png");
            _ctx.PushKeyPress(Key.Escape);
            await _ctx.WaitFrames(1);
        }

        if (!OpenCounterOverlayForCapture("Newspaper", OverlayMode.Newspaper)) return;
        if (!_ctx.AssertCheck(Session.State.Story.ReadPaperDays.Contains(Session.State.Day), "Opening newspaper sets today's topics")) return;
        await _ctx.WaitFrames(2);
        SaveScreenshot(outDir, "02a_morning_newspaper.png");
        OverlaysView.Close();
        ShopView.SetActiveOverlay(OverlayMode.None);

        if (!OpenCounterOverlayForCapture("Letters", OverlayMode.Letters)) return;
        var letter = Session.PressAndMail.GetAvailableMails(Session.State, Session.Data).Single();
        if (!_ctx.AssertCheck(Session.State.Story.ReadMailIds.Contains(letter.Id) &&
                              !Session.State.Story.ClaimedMailAttachments.Contains(letter.Id),
                              "Opening the letter marks it read and leaves the attachment unclaimed")) return;
        await _ctx.WaitFrames(2);
        SaveScreenshot(outDir, "02b_morning_letter.png");
        OverlaysView.Close();
        ShopView.SetActiveOverlay(OverlayMode.None);

        if (!OpenCounterOverlayForCapture("Commissions", OverlayMode.Commissions)) return;
        await _ctx.WaitFrames(2);
        SaveScreenshot(outDir, "02c_morning_commissions.png");
        OverlaysView.Close();
        ShopView.SetActiveOverlay(OverlayMode.None);

        Session.OpenShopForToday();
        // Day 1 Slot #1 is Wang Aunt's opening dialogue whose 'start' node is linear -> advance to its choice node
        // so 03_avg_dialogue.png captures the branching choice layout and 03b_avg_linear.png captures the linear reply.
        int choiceSeekGuard = 0;
        while (Session.ActiveDialogue is { Choices.Count: 0 } && choiceSeekGuard++ < 10)
        {
            Session.AdvanceDialogue();
        }
        if (!_ctx.AssertCheck(Session.ActiveDialogue is { Choices.Count: > 0 }, "Expected branching choice node for 03_avg_dialogue.png")) return;
        await _ctx.WaitFrames(2);
        SaveScreenshot(outDir, "03_avg_dialogue.png");

        var firstDlg = Session.ActiveDialogue!;
        var firstChoice = firstDlg.Choices.First(c => c.IsAvailable);
        History.RecordLine(Session.State.Day, "阿林", firstChoice.Definition.Text, LogEntryKind.Choice);
        Session.SelectDialogueChoice(firstChoice.Index);
        if (!_ctx.AssertCheck(Session.ActiveDialogue is { Choices.Count: 0 }, "Expected linear reply node for 03b_avg_linear.png")) return;
        await _ctx.WaitFrames(2);
        SaveScreenshot(outDir, "03b_avg_linear.png");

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
                else break;
            }
            else
            {
                Session.AdvanceDialogue();
            }
        }
        await _ctx.WaitFrames(2);
        SaveScreenshot(outDir, "04_counter_trade.png");

        if (ShopView.FindChild("TradeDetailToggle", owned: false) is Button capTradeDetail04)
        {
            capTradeDetail04.EmitSignal(BaseButton.SignalName.Pressed);
            await _ctx.WaitFrames(2);
            SaveScreenshot(outDir, "04c_trade_expanded_drawers.png");
            capTradeDetail04.EmitSignal(BaseButton.SignalName.Pressed);
            await _ctx.WaitFrames(1);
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

        OverlaysView.Open(OverlayMode.PaperAndMail);
        await _ctx.WaitFrames(2);
        SaveScreenshot(outDir, "08_workbench_paper_mail.png");

        // Finish Day 1 to inspect Settlement + Day 2 Ledger with real history
        OverlaysView.Close();
        ShopView.SetActiveOverlay(OverlayMode.None);
        int finishGuard = 0;
        while (Session.State.Phase == GamePhase.CustomerServe && finishGuard++ < 30)
        {
            var curVisit = Session.State.CurrentVisit;
            if (curVisit?.Kind == VisitKind.StoryDialogue && Session.ActiveDialogue is not null)
            {
                if (Session.ActiveDialogue.Choices.Count > 0)
                {
                    var avail = Session.ActiveDialogue.Choices.First(c => c.IsAvailable);
                    Session.SelectDialogueChoice(avail.Index);
                }
                else Session.AdvanceDialogue();
            }
            else if (curVisit?.Kind == VisitKind.TradeSellToShop)
            {
                if (Session.State.CounterItem is not null) Session.TryStoreCounterItemInWarehouse();
                if (!Session.BuyFromCurrentCustomer().Success) Session.DeclineCurrentTrade();
            }
            else if (curVisit?.Kind == VisitKind.TradeBuyFromShop && curVisit.RequestItemId is not null)
            {
                var match = Session.State.WarehouseItems.FirstOrDefault(w => w.ItemId == curVisit.RequestItemId);
                if (match is not null)
                {
                    if (Session.State.CounterItem is not null) Session.TryStoreCounterItemInWarehouse();
                    Session.MoveWarehouseToCounter(match.InstanceId);
                }
                if (!Session.SellCounterItem().Success) Session.DeclineCurrentTrade();
            }
            else
            {
                Session.DeclineCurrentTrade();
            }
        }
        await _ctx.WaitFrames(2);
        SaveScreenshot(outDir, "09_settlement.png");

        Session.ProceedFromSettlement();
        OverlaysView.Open(OverlayMode.Ledger);
        await _ctx.WaitFrames(2);
        SaveScreenshot(outDir, "10_workbench_ledger.png");
        if (OverlaysView.FindChild("LedgerDayRow_1", owned: false) is Button capLedgerRow1)
        {
            capLedgerRow1.EmitSignal(BaseButton.SignalName.Pressed);
            await _ctx.WaitFrames(2);
            SaveScreenshot(outDir, "10b_workbench_ledger_expanded.png");
        }

        // Capture Good Ending & Bankruptcy Ending views
        OverlaysView.Close();
        ShopView.SetActiveOverlay(OverlayMode.None);
        ShopView.Visible = false;
        EndingView.Visible = true;
        Session.State.Day = 20;
        Session.State.Cash = 328;
        Session.State.Phase = GamePhase.GoodEnding;
        Session.Economy.AddMemorial(Session.State, "memorial_pocket_watch");
        Session.Economy.AddMemorial(Session.State, "memorial_teacup");
        Session.State.Story.SetFlag("sq1_completed", 1);
        Session.State.Story.SetFlag("sq2_got_radio", 1);
        Session.State.Story.SetFlag("sq3_essay_received", 1);
        Session.State.Story.SetFlag("sq4_toy_sales", 4);
        Session.State.Story.SetFlag("sq4_completed", 1);
        Session.State.Story.SetFlag("sq5_chats", 3);
        EndingView.ShowEnding(Session);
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

        // Stress & Showcase Screenshots: Grid Warehouse (1x1/1x2/2x1/2x2), Buy onto Counter, Two-step Sell Match & Mismatch, Inventory Overlay
        EndingView.Visible = false;
        ShopView.Visible = true;
        Session.StartNewGame(1995);
        Session.State.Story.SetFlag("main_opening_done", 1);
        Session.State.Cash = 220;
        Session.State.WarehouseItems.Clear();
        Session.State.CounterItem = null;
        Session.State.PendingDeliveryItemIds.Clear();

        Session.Economy.TryAddItemToWarehouse(Session.State, Session.Data, "working_radio", out _, 0, 0); // 2x2
        Session.Economy.TryAddItemToWarehouse(Session.State, Session.Data, "thermos", out _, 2, 0);       // 1x2
        Session.Economy.TryAddItemToWarehouse(Session.State, Session.Data, "kerosene_lamp", out _, 3, 0); // 1x2
        Session.Economy.TryAddItemToWarehouse(Session.State, Session.Data, "flashlight", out _, 4, 0);    // 2x1
        Session.Economy.TryAddItemToWarehouse(Session.State, Session.Data, "cloth_shoes", out _, 0, 2);   // 2x1
        Session.Economy.TryAddItemToWarehouse(Session.State, Session.Data, "enamel_mug", out _, 2, 2);    // 1x1
        Session.Economy.TryAddItemToWarehouse(Session.State, Session.Data, "milk_candy", out _, 3, 2);    // 1x1
        Session.Economy.TryAddItemToWarehouse(Session.State, Session.Data, "comic_book", out _, 4, 1);    // 1x1
        Session.Economy.TryAddItemToWarehouse(Session.State, Session.Data, "stamp_album", out _, 4, 2);   // 2x2
        Session.Economy.AddMemorial(Session.State, "memorial_pocket_watch");
        Session.Economy.AddMemorial(Session.State, "memorial_teacup");
        Session.State.ActiveCommissions.Add(new ActiveCommission { InstanceId = "c1", RecipeId = "comm_cloth_shoes", StartDay = 1, DueDay = 2 });
        Session.State.Phase = GamePhase.CustomerServe;
        Session.State.DayQuota = 3;
        Session.State.ResetDailyVisitorTracking();
        Session.State.TodayLedger.CustomersServed = 0;
        Session.State.CurrentVisit = new CustomerVisit
        {
            VisitId = "cap_trade_buy_from_npc",
            QueueSlot = 1,
            CustomerId = "npc_male_001",
            Kind = VisitKind.TradeSellToShop,
            OfferItemId = "malted_milk"
        };
        Session.LoadState(Session.State);
        await _ctx.WaitFrames(3);
        SaveScreenshot(outDir, "13_grid_buy_empty_counter.png");

        // Capture all folded drawers open simultaneously (HUD telemetry + RackComm + RackMemorial + TradeDetail)
        var capHud13 = ShopView.FindChild("HudTelemetryToggle", owned: false) as Button;
        var capComm13 = ShopView.FindChild("RackCommToggle", owned: false) as Button;
        var capMem13 = ShopView.FindChild("RackMemorialToggle", owned: false) as Button;
        var capTrade13 = ShopView.FindChild("TradeDetailToggle", owned: false) as Button;
        capHud13?.EmitSignal(BaseButton.SignalName.Pressed);
        capComm13?.EmitSignal(BaseButton.SignalName.Pressed);
        capMem13?.EmitSignal(BaseButton.SignalName.Pressed);
        capTrade13?.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(2);
        SaveScreenshot(outDir, "13c_trade_expanded_drawers.png");

        _ctx.PushKeyPress(Key.Escape);
        capComm13?.EmitSignal(BaseButton.SignalName.Pressed);
        capMem13?.EmitSignal(BaseButton.SignalName.Pressed);
        capTrade13?.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(2);

        if (DisplayServer.GetName() != "headless")
        {
            DisplayServer.WindowSetSize(new Vector2I(960, 540));
            await _ctx.WaitFrames(2);
            SaveScreenshot(outDir, "21_compact_960x540_trade.png");
            DisplayServer.WindowSetSize(new Vector2I(1280, 720));
            await _ctx.WaitFrames(2);
        }

        // Buy malted_milk -> lands on Counter Slot! Visit 2 (TradeSellToShop) is now blocked ('柜台已满')!
        // Go through the real button so the transaction beat (seal + flying delta) is exercised.
        await PressTradePrimary();
        Session.State.CurrentVisit = new CustomerVisit
        {
            VisitId = "cap_trade_buy_blocked",
            QueueSlot = 2,
            CustomerId = "npc_male_002",
            Kind = VisitKind.TradeSellToShop,
            OfferItemId = "broken_radio"
        };
        Session.LoadState(Session.State);
        await _ctx.WaitFrames(3);
        SaveScreenshot(outDir, "13b_grid_buy_counter_occupied.png");

        // Pass Visit 2 -> Visit 3 (wants thermos) has mismatched malted_milk on counter!
        Session.DeclineCurrentTrade();
        Session.State.CurrentVisit = new CustomerVisit
        {
            VisitId = "cap_trade_sell_to_npc",
            QueueSlot = 3,
            CustomerId = "npc_female_001",
            Kind = VisitKind.TradeBuyFromShop,
            RequestItemId = "thermos"
        };
        Session.LoadState(Session.State);
        await _ctx.WaitFrames(3);
        SaveScreenshot(outDir, "14_grid_sell_mismatch_counter.png");

        // Swap thermos (at 2,0) onto counter so Wang Shen sees matching thermos ready to sell!
        var capThermos = Session.Economy.GetItemAtCell(Session.State, 2, 0);
        if (capThermos is not null)
        {
            Session.SwapWarehouseAndCounter(capThermos.InstanceId);
        }
        await _ctx.WaitFrames(3);
        SaveScreenshot(outDir, "15_grid_sell_match_counter.png");

        // Open Inventory workbench overlay showing Grid + Counter + Trash + Memorials
        OverlaysView.Open(OverlayMode.Inventory);
        await _ctx.WaitFrames(3);
        SaveScreenshot(outDir, "16_overlay_grid_inventory.png");
        OverlaysView.Close();
        ShopView.SetActiveOverlay(OverlayMode.None);

        // Dedicated Separate Memorial Vault showcase: 0/30 warehouse cells used, Counter empty, 2 memorials in separate vault
        Session.State.WarehouseItems.Clear();
        Session.State.CounterItem = null;
        Session.State.PendingDeliveryItemIds.Clear();
        Session.State.ActiveCommissions.Clear();
        ShopView.ResetSceneState();
        ShopView.Refresh();
        await _ctx.WaitFrames(3);
        SaveScreenshot(outDir, "16b_memorial_vault_zero_cells_trade.png");

        OverlaysView.Open(OverlayMode.Inventory);
        await _ctx.WaitFrames(3);
        SaveScreenshot(outDir, "16c_memorial_vault_zero_cells_overlay.png");
        OverlaysView.Close();
        ShopView.SetActiveOverlay(OverlayMode.None);

        // Stress 3-choice dialogue with unavailable cash/item reasons (sq1_oldman_regular on Day 2)
        Session.StartNewGame(1995);
        Session.State.Day = 2;
        Session.State.Cash = 8;
        Session.State.WarehouseItems.Clear();
        Session.State.CounterItem = null;
        Session.State.PendingDeliveryItemIds.Clear();
        Session.OpenShopForToday();
        await _ctx.WaitFrames(2);
        SaveScreenshot(outDir, "17_stress_3choices_wrapped.png");

        // 3-choice dialogue with enabled cash/item tags (-¥14 / +¥19) + Wang Aunt linear intro
        Session.StartNewGame(1995);
        Session.State.Day = 2;
        Session.OpenShopForToday();
        await _ctx.WaitFrames(2);
        SaveScreenshot(outDir, "18_avg_3choices_enabled.png");

        // Stress Day 19 multi-mail split in PaperAndMail overlay: earlier letters read & claimed, Day 19 letter unread
        Session.State.Day = 19;
        Session.State.Story.SetFlag("sq4_toy_sales", 4);
        Session.State.Story.SetFlag("sq1_completed", 1);
        Session.State.Story.SetFlag("sq2_got_radio", 1);
        Session.State.Story.SetFlag("sq3_essay_received", 1);
        Session.State.Story.SetFlag("sq4_stage_5", 1, 13);
        Session.State.Story.SetFlag("sq4_stage_6", 1, 14);
        Session.State.Story.SetFlag("sq4_milestone_3", 1);
        Session.State.Story.SetFlag("sq5_chats", 3);
        Session.Story.SyncDeliveredMails(Session.State, Session.Data);
        foreach (var m in Session.PressAndMail.GetAvailableMails(Session.State, Session.Data))
        {
            if ((m.Time.MinDay ?? 1) < 19)
            {
                Session.State.Story.ReadMailIds.Add(m.Id);
                if (!string.IsNullOrWhiteSpace(m.AttachedItemId))
                {
                    Session.State.Story.ClaimedMailAttachments.Add(m.Id);
                }
            }
        }
        OverlaysView.Open(OverlayMode.PaperAndMail);
        await _ctx.WaitFrames(2);
        SaveScreenshot(outDir, "19_stress_mail_scroll_day19.png");
        if (FindFirstMailAccordionHeader(OverlaysView) is Button capMailHeader)
        {
            capMailHeader.EmitSignal(BaseButton.SignalName.Pressed);
            await _ctx.WaitFrames(2);
            SaveScreenshot(outDir, "19b_stress_mail_expanded.png");
        }

        // Capture Simin handing over her composition book.
        OverlaysView.Close();
        ShopView.SetActiveOverlay(OverlayMode.None);
        Session.State.Cash = 50;
        Session.State.DayQuota = 5;
        Session.State.TodayLedger.CustomersServed = 0;
        Session.State.CurrentVisit = new CustomerVisit
        {
            VisitId = "cap_simin",
            QueueSlot = 1,
            CustomerId = "customer_simin",
            Kind = VisitKind.StoryDialogue,
            DialogueId = "sq3_simin_essay"
        };
        Session.State.ActiveDialogueNodeId = "notebook";
        Session.LoadState(Session.State);
        await _ctx.WaitFrames(2);
        SaveScreenshot(outDir, "20_pure_narration_avg.png");

        GD.Print($"[Capture] Saved screenshots to {outDir}");
        _ctx.CleanupTempRunSaveDir();
        _ctx.Host.GetTree().Quit(0);
    }

    private void SaveScreenshot(string outDir, string filename)
    {
        _ctx.Host.GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, filename));
    }

    private bool OpenCounterOverlayForCapture(string buttonName, OverlayMode mode)
    {
        var button = ShopView.FindChild(buttonName, owned: false) as Button;
        if (!_ctx.AssertCheck(button is not null, $"Missing counter button {buttonName}")) return false;
        _ctx.PushMouseClick(button!.GetGlobalTransformWithCanvas() * (button.Size / 2), MouseButton.Left);
        return _ctx.AssertCheck(OverlaysView.IsOpen && OverlaysView.CurrentMode == mode, $"Counter button opens {mode}");
    }

    private async System.Threading.Tasks.Task PressTradePrimary()
    {
        if (ShopView.FindChild("TradePrimaryButton", recursive: true, owned: false) is not Button btn) return;
        if (btn.Disabled) return;
        btn.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(2);
    }

    private static Button? FindFirstMailAccordionHeader(Node root)
    {
        if (root is Button btn && btn.Name.ToString().StartsWith("MailAccordionHeader_", StringComparison.Ordinal))
        {
            return btn;
        }
        for (int i = 0; i < root.GetChildCount(); i++)
        {
            var found = FindFirstMailAccordionHeader(root.GetChild(i));
            if (found is not null) return found;
        }
        return null;
    }
}
#endif
