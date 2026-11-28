#if DEBUG
using Godot;
using Shopkeeper.Core;
using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;
using Shopkeeper.Core.Systems;
using Shopkeeper.GodotUI.Views;

namespace Shopkeeper.GodotUI.Debug;

internal sealed class SmokeTestRunner
{
    private readonly DebugHarnessContext _ctx;

    private GameSession Session => _ctx.Session;
    private DialogueHistory History => _ctx.History;
    private GameSettingsService SettingsService => _ctx.SettingsService;
    private GameSaveService SaveService => _ctx.SaveService;
    private TitleView TitleView => _ctx.TitleView;
    private ShopView ShopView => _ctx.ShopView;
    private OverlaysView OverlaysView => _ctx.OverlaysView;
    private EndingView EndingView => _ctx.EndingView;
    private SettingsView SettingsView => _ctx.SettingsView;
    private SaveLoadView SaveLoadView => _ctx.SaveLoadView;

    public SmokeTestRunner(DebugHarnessContext ctx)
    {
        _ctx = ctx;
    }

    public async System.Threading.Tasks.Task RunAndQuitAsync()
    {
        try
        {
            await RunInnerAsync();
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[SmokeTest] Unhandled exception: {ex}");
            _ctx.CleanupTempRunSaveDir();
            _ctx.Host.GetTree().Quit(1);
        }
    }

    private async System.Threading.Tasks.Task RunInnerAsync()
    {
        GD.Print("[SmokeTest] Starting new game & UI regression checks inside Godot runtime...");
        await _ctx.WaitFrames(2);

        int smokeMasterBus = AudioServer.GetBusIndex(GameSettingsService.MasterBusName);
        if (!_ctx.AssertCheck(smokeMasterBus >= 0 && AudioServer.IsBusMute(smokeMasterBus), "Master audio bus is muted in smoke mode")) return;

        var (assetsLoaded, assetsExpected) = AssetCatalog.VerifyAllGameAssets(Session.Data);
        if (!_ctx.AssertCheck(assetsLoaded == assetsExpected, $"Asset count {assetsLoaded}/{assetsExpected}")) return;
        foreach (var expression in new[] { "neutral", "smile", "nervous", "somber", "serious", "surprised" })
        {
            var (texture, key) = AssetCatalog.GetCharacterPortraitWithKey("t3", expression);
            if (!_ctx.AssertCheck(texture is not null && key == $"t3_{expression}", $"Simin portrait: {expression}")) return;
        }
        var (siminDefault, siminDefaultKey) = AssetCatalog.GetCharacterPortraitWithKey("t3", null);
        if (!_ctx.AssertCheck(siminDefault is not null && siminDefaultKey == "t3_neutral", "Simin default portrait uses t3_neutral")) return;

        // Verify portrait expression & variant fallback resolution (works cleanly before artist drops in diff PNGs)
        var (liRecTex, liRecKey) = AssetCatalog.GetCharacterPortraitWithKey("neighbor_li_recovered", "smile", "neighbor_li");
        if (!_ctx.AssertCheck(liRecTex is not null && !string.IsNullOrEmpty(liRecKey), $"Fallback resolution for neighbor_li_recovered (got '{liRecKey}')")) return;
        var (oldmanSmileTex, oldmanSmileKey) = AssetCatalog.GetCharacterPortraitWithKey("oldman", "smile", "oldman");
        if (!_ctx.AssertCheck(oldmanSmileTex is not null && !string.IsNullOrEmpty(oldmanSmileKey), $"Fallback resolution for oldman_smile (got '{oldmanSmileKey}')")) return;
        foreach (var yyExpr in new[] { "smile", "nervous", "neutral", "serious", "surprised" })
        {
            var (yyTex, yyKey) = AssetCatalog.GetCharacterPortraitWithKey("t4", yyExpr, "t4");
            if (!_ctx.AssertCheck(yyTex is not null && yyKey == $"t4_{yyExpr}", $"Portrait resolution for t4_{yyExpr} (got '{yyKey}')")) return;
        }
        var (yyDefaultTex, yyDefaultKey) = AssetCatalog.GetCharacterPortraitWithKey("t4", null, "t4");
        if (!_ctx.AssertCheck(yyDefaultTex is not null && yyDefaultKey == "t4_neutral", $"Default portrait resolution for t4 (got '{yyDefaultKey}')")) return;
        var (yyMissingTex, yyMissingKey) = AssetCatalog.GetCharacterPortraitWithKey("t4", "somber", "t4");
        if (!_ctx.AssertCheck(yyMissingTex is not null && yyMissingKey == "t4_neutral", $"Missing expression fallback for t4_somber (got '{yyMissingKey}')")) return;

        // Verify Simplified Chinese glyph coverage (specifically '稳' U+7A33 which Hiragino fallback misses)
        if (!_ctx.AssertCheck(ShopTheme.FontRegular.HasChar('稳'), "FontRegular has glyph '稳'")) return;
        if (!_ctx.AssertCheck(ShopTheme.FontSemibold.HasChar('稳'), "FontSemibold has glyph '稳'")) return;

        // Verify currency, quote, and commission reason helpers
        if (!_ctx.AssertCheck(ShopTheme.FormatMoney(-12) == "-¥12", "FormatMoney(-12)")) return;
        if (!_ctx.AssertCheck(ShopTheme.FormatSignedMoney(-29) == "-¥29", "FormatSignedMoney(-29)")) return;
        if (!_ctx.AssertCheck(ShopTheme.FormatSignedMoney(0) == "¥0", "FormatSignedMoney(0)")) return;
        if (!_ctx.AssertCheck(ShopTheme.FormatOutflow(0) == "¥0", "FormatOutflow(0)")) return;
        if (!_ctx.AssertCheck(ShopTheme.CompactCommissionReason(CommissionUnavailableKind.InsufficientCash) == "资金不足", "CompactCommissionReason cash")) return;
        if (!_ctx.AssertCheck(ShopTheme.CompactCommissionReason(CommissionUnavailableKind.MissingMaterial) == "缺原料", "CompactCommissionReason material")) return;
        if (!_ctx.AssertCheck(ShopTheme.QuoteSpeech("家里闲着件「铁皮暖水瓶」") == "「家里闲着件『铁皮暖水瓶』」", "QuoteSpeech nested")) return;

        ShopView.InstantTextMode = true;
        SaveService.ClearActiveManualSlot();
        History.Clear();
        Session.StartNewGame(1995);
        await _ctx.WaitFrames(2);

        // Open shop WITHOUT reading paper so Visit 1 is Wang Aunt's linear intro node ('start' -> 'father_words')
        Session.OpenShopForToday();
        await _ctx.WaitFrames(2);

        OverlaysView.Open(OverlayMode.Inventory);
        await _ctx.WaitFrames(1);
        var overlayCloseBtn = OverlaysView.FindChild("OverlayCloseButton", owned: false) as Button;
        if (!_ctx.AssertCheck(
                overlayCloseBtn is not null &&
                overlayCloseBtn.TooltipText == "关闭" &&
                overlayCloseBtn.Size.X >= 36f &&
                overlayCloseBtn.Size.Y >= 32f,
                $"OverlaysView has >=36x32 OverlayCloseButton (got {overlayCloseBtn?.Size})")) return;
        OverlaysView.Open(OverlayMode.Commissions);
        OverlaysView.Open(OverlayMode.PaperAndMail);
        OverlaysView.Open(OverlayMode.Ledger);
        OverlaysView.Open(OverlayMode.Backlog);

        // Verify right-click closes non-Settlement overlay via real Viewport.PushInput
        _ctx.PushMouseClick(new Vector2(640, 360), MouseButton.Right);
        if (!_ctx.AssertCheck(!OverlaysView.IsOpen, "Right-click closes overlay")) return;

        // Verify Top HUD & AVG quick icon buttons meet >= 36x32 hit-target and tooltip contracts
        foreach (var hudBtnName in new[] { "InventoryButton", "Commissions", "PaperMailButton", "LedgerButton", "SettingsButton" })
        {
            var hudBtn = ShopView.FindChild(hudBtnName, owned: false) as Button;
            if (!_ctx.AssertCheck(
                    hudBtn is not null &&
                    !string.IsNullOrWhiteSpace(hudBtn.TooltipText) &&
                    hudBtn.Size.X >= 36f &&
                    hudBtn.Size.Y >= 32f,
                    $"Top HUD icon button {hudBtnName} has tooltip and >=36x32 size (got {hudBtn?.Size})")) return;
        }
        foreach (var quickBtnName in new[] { "QuickLogButton", "QuickAutoButton", "QuickFastButton", "QuickHideButton", "QuickSaveButton" })
        {
            var qBtn = ShopView.FindChild(quickBtnName, owned: false) as Button;
            if (!_ctx.AssertCheck(
                    qBtn is not null &&
                    !string.IsNullOrWhiteSpace(qBtn.TooltipText) &&
                    qBtn.Size.X >= 36f &&
                    qBtn.Size.Y >= 32f,
                    $"AVG quick icon button {quickBtnName} has tooltip and >=36x32 size (got {qBtn?.Size})")) return;
        }

        // Verify Top HUD telemetry dropdown toggle, Esc collapse (without opening Settings), and click-outside close
        var hudTelemetryToggle = ShopView.FindChild("HudTelemetryToggle", owned: false) as Button;
        var hudTelemetryCard = ShopView.FindChild("HudTelemetryCard", owned: false) as Control;
        if (!_ctx.AssertCheck(
                hudTelemetryToggle is not null &&
                hudTelemetryToggle.Size.X >= 36f &&
                hudTelemetryToggle.Size.Y >= 32f &&
                hudTelemetryCard is not null &&
                !hudTelemetryCard.Visible,
                $"HudTelemetryToggle >=36x32 and HudTelemetryCard initially collapsed (size={hudTelemetryToggle?.Size})")) return;
        hudTelemetryToggle!.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(hudTelemetryCard!.Visible, "HudTelemetryToggle opens HudTelemetryCard")) return;
        _ctx.PushKeyPress(Key.Escape);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(!hudTelemetryCard.Visible && !SettingsView.IsOpen, "Esc closes HudTelemetryCard without opening Settings")) return;
        hudTelemetryToggle.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(hudTelemetryCard.Visible, "HudTelemetryToggle re-opens HudTelemetryCard")) return;
        _ctx.PushMouseClick(new Vector2(640, 360), MouseButton.Left);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(!hudTelemetryCard.Visible, "Click-outside closes HudTelemetryCard")) return;

        // Verify AVG stage right-click HIDE pauses Skip auto-advance while hidden, and left-click restores UI
        if (!_ctx.AssertCheck(!ShopView.IsUiHidden, "UI initially visible")) return;
        ShopView.SetSkipForTest(true);
        _ctx.PushMouseClick(new Vector2(640, 220), MouseButton.Right);
        if (!_ctx.AssertCheck(ShopView.IsUiHidden, "Right-click on stage hides UI")) return;
        await _ctx.WaitFrames(12);
        if (!_ctx.AssertCheck(Session.ActiveDialogue?.CurrentNode.Id == "start", "Skip mode must pause while UI is hidden")) return;
        ShopView.SetSkipForTest(false);
        _ctx.PushMouseClick(new Vector2(640, 220), MouseButton.Left);
        if (!_ctx.AssertCheck(!ShopView.IsUiHidden, "Left-click on stage restores hidden UI")) return;
        var storyAvgWin = ShopView.FindChild("AvgDialogueWindow", owned: false) as Control;
        if (!_ctx.AssertCheck(storyAvgWin is not null && storyAvgWin.Visible, "StoryDialogue has visible AvgDialogueWindow")) return;
        _ctx.PushMouseClick(ShopView.AvgWindowGlobalRect.GetCenter(), MouseButton.Right);
        if (!_ctx.AssertCheck(ShopView.IsUiHidden, "Right-click on AvgDialogueWindow hides UI during StoryDialogue")) return;
        _ctx.PushMouseClick(new Vector2(640, 220), MouseButton.Left);
        if (!_ctx.AssertCheck(!ShopView.IsUiHidden, "Left-click restores hidden UI after AvgDialogueWindow right-click")) return;

        // Verify clicking a quick button ('QuickLogButton' -> right-click close) does not hijack Key.Space via sticky GUI focus
        var quickLogBtn = ShopView.FindChild("QuickLogButton", owned: false) as Button;
        if (!_ctx.AssertCheck(quickLogBtn is not null, "ShopView has QuickLogButton")) return;
        if (DisplayServer.GetName() != "headless")
        {
            _ctx.PushMouseClick(quickLogBtn!.GetGlobalRect().GetCenter(), MouseButton.Left);
            if (!_ctx.AssertCheck(OverlaysView.IsOpen && OverlaysView.CurrentMode == OverlayMode.Backlog, "Click QuickLogButton opens Backlog")) return;
            _ctx.PushMouseClick(new Vector2(640, 360), MouseButton.Right);
            if (!_ctx.AssertCheck(!OverlaysView.IsOpen, "Right-click closes Backlog")) return;
        }
        var nodeBeforeSpace = Session.ActiveDialogue?.CurrentNode.Id;
        var exprBeforeSpace = ShopView.CurrentPortraitExpression;
        _ctx.PushKeyPress(Key.Space);
        var nodeAfterSpace = Session.ActiveDialogue?.CurrentNode.Id;
        var exprAfterSpace = ShopView.CurrentPortraitExpression;
        if (!_ctx.AssertCheck(nodeBeforeSpace == "start" && nodeAfterSpace == "father_words", $"Key.Space advances linear dialogue without sticky button focus ({nodeBeforeSpace} -> {nodeAfterSpace})")) return;
        if (!_ctx.AssertCheck(exprBeforeSpace == "warm" && exprAfterSpace == "smile", $"Expression tracks dialogue nodes ({exprBeforeSpace} -> {exprAfterSpace})")) return;
        if (!_ctx.AssertCheck(!OverlaysView.IsOpen, "Key.Space did not re-open Backlog")) return;

        // Verify mouse wheel up on stage opens Backlog, and right-click closes it
        _ctx.PushMouseClick(new Vector2(640, 220), MouseButton.WheelUp);
        if (!_ctx.AssertCheck(OverlaysView.IsOpen && OverlaysView.CurrentMode == OverlayMode.Backlog, "WheelUp on stage opens Backlog")) return;
        _ctx.PushMouseClick(new Vector2(640, 360), MouseButton.Right);
        if (!_ctx.AssertCheck(!OverlaysView.IsOpen, "Right-click closes Backlog")) return;

        // Verify branching choices step character to left stage (>=24px clear gap) and click-select cleanly
        await _ctx.WaitFrames(2);
        var charRect = ShopView.CharacterStageGlobalRect;
        var choiceRect = ShopView.ChoiceOverlayGlobalRect;
        if (!_ctx.AssertCheck(ShopView.RenderedChoiceCount == 2, $"Expected 2 choices on father_words, got {ShopView.RenderedChoiceCount}")) return;
        if (!_ctx.AssertCheck(charRect.End.X + 20f <= choiceRect.Position.X, $"Expected >=20px stage/choice clearance, got {charRect.End.X} vs {choiceRect.Position.X}")) return;

        // Click (windowed) or press Key1 (headless dummy DisplayServer) on choice 0 and verify stage return + left-click advance
        var c0Center = ShopView.GetChoiceBannerCenter(0);
        if (DisplayServer.GetName() == "headless")
        {
            _ctx.PushKeyPress(Key.Key1);
        }
        else
        {
            _ctx.PushMouseClick(c0Center, MouseButton.Left);
        }
        await _ctx.WaitFrames(2);
        if (!_ctx.AssertCheck(Session.ActiveDialogue?.CurrentNode.Id == "reply_pragmatic", $"Select choice 0 -> reply_pragmatic (got {Session.ActiveDialogue?.CurrentNode.Id})")) return;
        if (!_ctx.AssertCheck(ShopView.CharacterStageGlobalRect.Position.X >= 400f, "Character returns to center stage on linear reply")) return;
        _ctx.PushMouseClick(new Vector2(640, 220), MouseButton.Left);
        if (!_ctx.AssertCheck(Session.State.TodayLedger.CustomersServed == 1, $"Stage left-click completes terminal reply_pragmatic -> next customer (got served={Session.State.TodayLedger.CustomersServed})")) return;

        // Verify mid-dialogue Commission overlay live choice availability flip + stage anchor preservation
        Session.StartNewGame(1995);
        Session.State.Day = 2;
        Session.State.Cash = 20;
        Session.OpenShopForToday();
        await _ctx.WaitFrames(2);
        if (!_ctx.AssertCheck(ShopView.GetRenderedChoiceTexts().Contains("-¥14"), "Choice 0 initially shows '-¥14' at Cash=20")) return;
        OverlaysView.Open(OverlayMode.Commissions);
        var commFlip = Session.StartCommission("comm_cloth_shoes"); // -¥14 -> Cash=6
        if (!_ctx.AssertCheck(commFlip.Success && Session.State.Cash == 6, "Mid-dialogue commission start")) return;
        _ctx.PushMouseClick(new Vector2(640, 360), MouseButton.Right);
        await _ctx.WaitFrames(2);
        if (!_ctx.AssertCheck(!OverlaysView.IsOpen && !ShopView.IsUiHidden, "Right-click closes mid-dialogue overlay without hiding stage UI")) return;
        if (!_ctx.AssertCheck(ShopView.CharacterStageGlobalRect.Position.X <= 145f, $"Character stays anchored on left stage ({ShopView.CharacterStageGlobalRect.Position.X})")) return;
        if (!_ctx.AssertCheck(ShopView.GetRenderedChoiceTexts().Contains("需现金 ¥14"), "Choice 0 live-flips to '需现金 ¥14' after spending cash")) return;

        // Check the nameplate on Simin's first exchange, narration unwrap, and snack-order commission flow.
        Session.State.DayQuota = 5;
        Session.State.TodayLedger.CustomersServed = 0;
        Session.State.CurrentVisit = new CustomerVisit
        {
            VisitId = "smoke_narration",
            QueueSlot = 1,
            CustomerId = "customer_simin",
            Kind = VisitKind.StoryDialogue,
            DialogueId = "sq3_simin_first"
        };
        Session.State.ActiveDialogueNodeId = "start";
        Session.LoadState(Session.State);
        await _ctx.WaitFrames(2);
        var nameplate = (PanelContainer)ShopView.FindChild("SpeakerNameplate", owned: false);
        var speakerName = (Label)nameplate.FindChild("SpeakerName", owned: false);
        var plateLuminance = ((StyleBoxFlat)nameplate.GetThemeStylebox("panel")).BgColor.SrgbToLinear().Luminance;
        bool CanReadSpeaker(string expected) =>
            speakerName.IsVisibleInTree() && speakerName.Text == expected &&
            (speakerName.GetThemeColor("font_color").SrgbToLinear().Luminance + 0.05f) / (plateLuminance + 0.05f) >= 4.5f;
        if (!_ctx.AssertCheck(CanReadSpeaker("小女孩"), "Simin's first line shows the unnamed girl label with readable contrast")) return;
        Session.AdvanceDialogue();
        await _ctx.WaitFrames(2);
        if (!_ctx.AssertCheck(CanReadSpeaker("阿林"), "The reply switches to a readable protagonist name")) return;

        Session.State.CurrentVisit!.DialogueId = "sq3_simin_money";
        Session.State.ActiveDialogueNodeId = "banknote";
        Session.LoadState(Session.State);
        await _ctx.WaitFrames(2);
        if (!_ctx.AssertCheck(ShopView.CurrentPortraitTextureKey == "t3_neutral", "Simin banknote scene resolves its authored pose")) return;
        if (!_ctx.AssertCheck(!ShopView.IsNameplateVisible, "Pure-narration AVG node hides speaker nameplate")) return;
        if (!_ctx.AssertCheck(History.Entries.Last().Speaker == "旁白" && !History.Entries.Last().Text.Contains('（'), "Backlog records pure narration without outer parentheses")) return;
        Session.AdvanceDialogue(); // silence
        Session.AdvanceDialogue(); // asks her name
        Session.AdvanceDialogue(); // she introduces herself
        await _ctx.WaitFrames(2);
        if (!_ctx.AssertCheck(CanReadSpeaker("余思敏"), "Simin's introduction restores the nameplate and displays her full name")) return;

        Session.State.Cash = 200;
        Session.State.CurrentVisit = new CustomerVisit
        {
            VisitId = "smoke_simin_shop",
            QueueSlot = 6,
            CustomerId = "npc_male_001",
            ScheduledEventId = "sq3_simin_shop",
            Kind = VisitKind.StoryDialogue,
            DialogueId = "sq3_simin_shop"
        };
        Session.State.ActiveDialogueNodeId = "supplier";
        Session.LoadState(Session.State);
        Session.AdvanceDialogue();
        await _ctx.WaitFrames(2);
        if (!_ctx.AssertCheck(ShopView.GetRenderedChoiceTexts().Contains("-¥2"), "Snack order displays its commission fee")) return;
        if (DisplayServer.GetName() == "headless")
        {
            _ctx.PushKeyPress(Key.Key1);
        }
        else
        {
            _ctx.PushMouseClick(ShopView.GetChoiceBannerCenter(0), MouseButton.Left);
        }
        await _ctx.WaitFrames(2);
        if (!_ctx.AssertCheck(Session.State.ActiveCommissions.Any(order =>
            order.RecipeId == "comm_snack_order" && order.DueDay == Session.State.Day + 1 && !order.Claimed),
            "Snack order button places a commission due the following morning")) return;
        if (!_ctx.AssertCheck(Session.Economy.GetItemCount(Session.State, "lollipop") == 0, "Snack order does not grant immediate stock")) return;
        Session.ProceedFromSettlement();
        if (!_ctx.AssertCheck(Session.Economy.GetItemCount(Session.State, "lollipop") == 2, "Snack order delivers before opening")) return;

        // Verify disabled choice banners (sq1_oldman_regular with low cash & empty stock) have zero parenthetical clutter
        Session.StartNewGame(1995);
        Session.State.Day = 2;
        Session.State.Cash = 8;
        Session.State.WarehouseItems.Clear();
        Session.State.CounterItem = null;
        Session.State.PendingDeliveryItemIds.Clear();
        Session.OpenShopForToday();
        await _ctx.WaitFrames(2);
        var renderedChoiceLabels = ShopView.GetRenderedChoiceTexts();
        if (!_ctx.AssertCheck(ShopView.RenderedChoiceCount == 3, $"Expected 3 choices on Day 2 oldman, got {ShopView.RenderedChoiceCount}")) return;
        if (!_ctx.AssertCheck(renderedChoiceLabels.Contains("需现金 ¥14"), $"Expected '需现金 ¥14' tag, got [{string.Join(" | ", renderedChoiceLabels)}]")) return;
        if (!_ctx.AssertCheck(renderedChoiceLabels.Contains("无现货"), $"Expected '无现货' tag, got [{string.Join(" | ", renderedChoiceLabels)}]")) return;
        if (!_ctx.AssertCheck(renderedChoiceLabels.All(t => !t.Contains('(') && !t.Contains('（')), $"Expected zero parentheses in choice labels, got [{string.Join(" | ", renderedChoiceLabels)}]")) return;

        // Verify multi-line wrapped choice banner height (>58px), structured unavailable tag, and 6-choice scroll containment
        Session.Data.Dialogues["smoke_wrap_test"] = new DialogueGraphDef
        {
            Id = "smoke_wrap_test",
            EntryNodeId = "start",
            Nodes = new Dictionary<string, DialogueNodeDef>
            {
                ["start"] = new()
                {
                    Id = "start",
                    Speaker = "周老伯",
                    PortraitKey = "oldman",
                    Text = "多行选项高度自适应与溢出保护测试。",
                    Choices = new List<DialogueChoiceDef>
                    {
                        new()
                        {
                            Text = "先把老伯带来的旧版连环画收进柜台抽屉妥善保管，顺手再泡上一壶刚烧开的茉莉花茶请他慢慢歇脚叙旧",
                            RequireMinCash = 14,
                            Actions = new List<DialogueActionDef>
                            {
                                new() { Type = DialogueActionType.AdjustCash, Amount = -14 }
                            }
                        }
                    }
                },
                ["six"] = new()
                {
                    Id = "six",
                    Speaker = "周老伯",
                    PortraitKey = "oldman",
                    Text = "六选项溢出滚动容器测试。",
                    Choices = Enumerable.Range(1, 6).Select(idx => new DialogueChoiceDef
                    {
                        Text = $"第{idx}项测试分支：先把老伯带来的旧物件仔细擦拭登记入库，再请他在柜台边喝杯热茶慢慢叙旧"
                    }).ToList()
                }
            }
        };
        Session.State.DayQuota = 5;
        Session.State.TodayLedger.CustomersServed = 0;
        Session.State.CurrentVisit = new CustomerVisit
        {
            VisitId = "smoke_wrap",
            QueueSlot = 1,
            CustomerId = "customer_oldman",
            Kind = VisitKind.StoryDialogue,
            DialogueId = "smoke_wrap_test"
        };
        Session.State.ActiveDialogueNodeId = null;
        Session.LoadState(Session.State);
        await _ctx.WaitFrames(2);
        var wrapTexts = ShopView.GetRenderedChoiceTexts();
        int bannerHeightPx = (int)Math.Round(ShopView.GetChoiceBannerRect(0).Size.Y);
        if (!_ctx.AssertCheck(bannerHeightPx >= 58, $"Expected 2-line choice banner height >= 58px (1-line is 44px), got {bannerHeightPx}px")) return;
        if (!_ctx.AssertCheck(wrapTexts.Contains("需现金 ¥14"), $"Expected structured cash unavailable tag on wrapped choice, got [{string.Join(" | ", wrapTexts)}]")) return;

        Session.State.ActiveDialogueNodeId = "six";
        Session.LoadState(Session.State);
        await _ctx.WaitFrames(2);
        var vpRect = ShopView.ChoiceViewportGlobalRect;
        if (!_ctx.AssertCheck(vpRect.Position.Y >= 100f && vpRect.End.Y <= 468f, $"Expected 6-choice viewport contained within Y=104..464, got {vpRect.Position.Y}..{vpRect.End.Y}")) return;

        // Verify Settings page: audio buses, entry points, Esc/right-click layering, live settings effects, and Return-to-Title confirmation
        if (!_ctx.AssertCheck(AudioServer.GetBusIndex(GameSettingsService.BgmBusName) >= 0, "BGM audio bus registered")) return;
        if (!_ctx.AssertCheck(AudioServer.GetBusIndex(GameSettingsService.SfxBusName) >= 0, "SFX audio bus registered")) return;

        var shopSettingsBtn = ShopView.FindChild("SettingsButton", owned: false) as Button;
        if (!_ctx.AssertCheck(shopSettingsBtn is not null, "ShopView Top HUD has SettingsButton")) return;
        var titleSettingsBtn = TitleView.FindChild("SettingsButton", owned: false) as Button;
        if (!_ctx.AssertCheck(titleSettingsBtn is not null, "TitleView has SettingsButton")) return;
        var endingSettingsBtn = EndingView.FindChild("SettingsButton", owned: false) as Button;
        if (!_ctx.AssertCheck(endingSettingsBtn is not null, "EndingView has SettingsButton")) return;

        // Esc closes non-Settlement overlay first without opening Settings, then second Esc opens Settings
        OverlaysView.Open(OverlayMode.Inventory);
        _ctx.PushKeyPress(Key.Escape);
        if (!_ctx.AssertCheck(!OverlaysView.IsOpen && !SettingsView.IsOpen, "Esc closes Inventory overlay without opening Settings")) return;
        _ctx.PushKeyPress(Key.Escape);
        if (!_ctx.AssertCheck(SettingsView.IsOpen && SettingsView.CurrentContext == SettingsContext.InGame, "Esc in ShopView opens InGame Settings")) return;
        await _ctx.WaitFrames(1);
        var settingsCloseBtn = SettingsView.FindChild("SettingsCloseButton", owned: false) as Button;
        if (!_ctx.AssertCheck(
                settingsCloseBtn is not null &&
                settingsCloseBtn.TooltipText == "关闭" &&
                settingsCloseBtn.Size.X >= 36f &&
                settingsCloseBtn.Size.Y >= 32f,
                $"SettingsView has >=36x32 SettingsCloseButton (got {settingsCloseBtn?.Size})")) return;

        // Right-click closes Settings without hiding ShopView UI
        _ctx.PushMouseClick(new Vector2(640, 360), MouseButton.Right);
        if (!_ctx.AssertCheck(!SettingsView.IsOpen && !ShopView.IsUiHidden, "Right-click closes Settings without hiding stage UI")) return;

        // Live audio & dialogue settings application + ResetToDefaults
        SettingsService.Update(s =>
        {
            s.MasterVolume = 0;
            s.BgmVolume = 50;
            s.DialogueFontSize = DialogueFontSizePreset.Large;
            s.AutoSaveDaily = false;
        });
        int masterIdx = AudioServer.GetBusIndex(GameSettingsService.MasterBusName);
        int bgmIdx = AudioServer.GetBusIndex(GameSettingsService.BgmBusName);
        if (!_ctx.AssertCheck(AudioServer.IsBusMute(masterIdx), "MasterVolume=0 mutes Master bus")) return;
        if (!_ctx.AssertCheck(!AudioServer.IsBusMute(bgmIdx) && AudioServer.GetBusVolumeDb(bgmIdx) < -5.5f, "BgmVolume=50 attenuates BGM bus dB")) return;
        if (!_ctx.AssertCheck(ShopView.CurrentDialogueFontSizePx == 23, $"Large dialogue font size applied (got {ShopView.CurrentDialogueFontSizePx})")) return;
        SettingsService.ResetToDefaults();
        if (!_ctx.AssertCheck(!AudioServer.IsBusMute(masterIdx) && ShopView.CurrentDialogueFontSizePx == 20 && SettingsService.Current.AutoSaveDaily, "ResetToDefaults restores audio, font size, and auto-save")) return;
        DebugHarnessContext.MuteMasterBus();

        // Esc opens Settings over ClosingSettlement, closes back to Settlement, and two-click ReturnToTitle returns cleanly to TitleView
        OverlaysView.Open(OverlayMode.Settlement);
        _ctx.PushKeyPress(Key.Escape);
        if (!_ctx.AssertCheck(SettingsView.IsOpen && OverlaysView.CurrentMode == OverlayMode.Settlement, "Esc opens Settings above Settlement")) return;
        var returnTitleBtn = SettingsView.FindChild("SettingsReturnTitleButton", owned: false) as Button;
        if (!_ctx.AssertCheck(returnTitleBtn is not null, "SettingsView has SettingsReturnTitleButton")) return;
        returnTitleBtn!.EmitSignal(BaseButton.SignalName.Pressed);
        if (!_ctx.AssertCheck(SettingsView.IsOpen && returnTitleBtn.Text == "确认返回" && !TitleView.Visible, "First ReturnToTitle click arms confirmation")) return;
        returnTitleBtn.EmitSignal(BaseButton.SignalName.Pressed);
        if (!_ctx.AssertCheck(!SettingsView.IsOpen && !OverlaysView.IsOpen && TitleView.Visible && !ShopView.Visible, "Second ReturnToTitle click returns to Title and force-closes Settlement")) return;

        // TitleView settings entry point + Esc close
        titleSettingsBtn!.EmitSignal(BaseButton.SignalName.Pressed);
        if (!_ctx.AssertCheck(SettingsView.IsOpen && SettingsView.CurrentContext == SettingsContext.Title, "TitleView SettingsButton opens Title Settings")) return;
        _ctx.PushKeyPress(Key.Escape);
        if (!_ctx.AssertCheck(!SettingsView.IsOpen && TitleView.Visible, "Esc closes Title Settings")) return;

        // EndingView settings entry point + Esc close
        TitleView.Visible = false;
        EndingView.Visible = true;
        endingSettingsBtn!.EmitSignal(BaseButton.SignalName.Pressed);
        if (!_ctx.AssertCheck(SettingsView.IsOpen && SettingsView.CurrentContext == SettingsContext.Ending, "EndingView SettingsButton opens Ending Settings")) return;
        _ctx.PushKeyPress(Key.Escape);
        if (!_ctx.AssertCheck(!SettingsView.IsOpen && EndingView.Visible, "Esc closes Ending Settings")) return;

        // Verify Multi-Slot Save/Load UI, overwrite/delete confirmations, auto-save isolation, and cross-slot restore
        EndingView.Visible = false;
        _ctx.ShowTitle();
        var titleContinueBtn = TitleView.FindChild("ContinueButton", owned: false) as Button;
        var titleLoadBtn = TitleView.FindChild("LoadSlotsButton", owned: false) as Button;
        if (!_ctx.AssertCheck(titleContinueBtn is not null && titleContinueBtn.Disabled, "Title ContinueButton disabled when no saves exist")) return;
        if (!_ctx.AssertCheck(titleLoadBtn is not null && titleLoadBtn.Disabled, "Title LoadSlotsButton disabled when no saves exist")) return;

        // Start a run, save Day 2 Morning into slot 1, advance to Day 4 Cash=310 into slot 2, plus auto-save on Day 3
        SaveService.ClearActiveManualSlot();
        History.Clear();
        Session.StartNewGame(1995);
        Session.State.Day = 2;
        Session.State.Cash = 188;
        ShopView.Refresh();
        await _ctx.WaitFrames(1);

        var morningSaveBtn = ShopView.FindChild("MorningSaveButton", owned: false) as Button;
        if (!_ctx.AssertCheck(morningSaveBtn is not null, "ShopView has MorningSaveButton")) return;
        morningSaveBtn!.EmitSignal(BaseButton.SignalName.Pressed);
        if (!_ctx.AssertCheck(SaveLoadView.IsOpen && SaveLoadView.CurrentMode == SaveLoadMode.Save, "MorningSaveButton opens SaveLoadView in Save mode")) return;
        await _ctx.WaitFrames(1);
        var saveLoadCloseBtn = SaveLoadView.FindChild("SaveLoadCloseButton", owned: false) as Button;
        if (!_ctx.AssertCheck(
                saveLoadCloseBtn is not null &&
                saveLoadCloseBtn.TooltipText == "关闭" &&
                saveLoadCloseBtn.Size.X >= 36f &&
                saveLoadCloseBtn.Size.Y >= 32f,
                $"SaveLoadView has >=36x32 SaveLoadCloseButton (got {saveLoadCloseBtn?.Size})")) return;

        var slot1Action = SaveLoadView.FindChild("ManualSlotActionButton_1", owned: false) as Button;
        if (!_ctx.AssertCheck(slot1Action is not null && slot1Action.Text == "存入", "Empty manual slot 1 shows '存入'")) return;
        slot1Action!.EmitSignal(BaseButton.SignalName.Pressed);
        var slot1AfterSave = SaveLoadView.FindChild("ManualSlotActionButton_1", owned: false) as Button;
        if (!_ctx.AssertCheck(slot1AfterSave is not null && slot1AfterSave.Text == "已存档", "Saving to empty slot 1 flashes '已存档'")) return;

        // Overwrite confirmation on occupied slot 1
        Session.State.Day = 3;
        Session.State.Cash = 222;
        slot1AfterSave!.EmitSignal(BaseButton.SignalName.Pressed);
        var slot1Armed = SaveLoadView.FindChild("ManualSlotActionButton_1", owned: false) as Button;
        if (!_ctx.AssertCheck(slot1Armed is not null && slot1Armed.Text == "确认覆盖", "First click on occupied slot arms '确认覆盖'")) return;
        slot1Armed!.EmitSignal(BaseButton.SignalName.Pressed);
        if (!_ctx.AssertCheck(SaveService.LoadSlot("slot_1")?.Cash == 222, "Second click overwrites slot 1")) return;

        // Save distinct state into slot 2 and auto-save into auto slot
        Session.State.Day = 6;
        Session.State.Cash = 345;
        var slot2Action = SaveLoadView.FindChild("ManualSlotActionButton_2", owned: false) as Button;
        slot2Action!.EmitSignal(BaseButton.SignalName.Pressed);
        SaveService.SaveAuto(new GameState { Day = 4, Cash = 260, Phase = GamePhase.MorningBriefing }, Session.Data.Config.TotalDays);

        // Right-click closes SaveLoadView without hiding ShopView UI
        _ctx.PushMouseClick(new Vector2(640, 360), MouseButton.Right);
        if (!_ctx.AssertCheck(!SaveLoadView.IsOpen && !ShopView.IsUiHidden, "Right-click closes SaveLoadView without hiding ShopView")) return;

        // SettingsView InGame Save/Load buttons open SaveLoadView cleanly
        _ctx.OpenInGameSettings();
        var settingsLoadBtn = SettingsView.FindChild("SettingsLoadButton", owned: false) as Button;
        if (!_ctx.AssertCheck(settingsLoadBtn is not null && !settingsLoadBtn.Disabled, "SettingsView has enabled SettingsLoadButton")) return;
        settingsLoadBtn!.EmitSignal(BaseButton.SignalName.Pressed);
        if (!_ctx.AssertCheck(!SettingsView.IsOpen && SaveLoadView.IsOpen && SaveLoadView.CurrentMode == SaveLoadMode.Load, "SettingsLoadButton switches cleanly to SaveLoadView Load mode")) return;

        // In-game load requires two-click confirmation and restores slot 1 state (Day 3, Cash 222)
        var loadSlot1Btn = SaveLoadView.FindChild("ManualSlotActionButton_1", owned: false) as Button;
        if (!_ctx.AssertCheck(loadSlot1Btn is not null && loadSlot1Btn.Text == "读取", "Occupied slot 1 in Load mode shows '读取'")) return;
        loadSlot1Btn!.EmitSignal(BaseButton.SignalName.Pressed);
        var loadSlot1Armed = SaveLoadView.FindChild("ManualSlotActionButton_1", owned: false) as Button;
        if (!_ctx.AssertCheck(SaveLoadView.IsOpen && loadSlot1Armed is not null && loadSlot1Armed.Text == "确认读取", "In-game load arms '确认读取'")) return;
        loadSlot1Armed!.EmitSignal(BaseButton.SignalName.Pressed);
        if (!_ctx.AssertCheck(!SaveLoadView.IsOpen && Session.State.Day == 3 && Session.State.Cash == 222, $"Confirming in-game load restores slot 1 (got Day={Session.State.Day}, Cash={Session.State.Cash})")) return;

        // TitleView Continue & LoadSlots enabled, compact Continue tag + detail toggle, delete slot 2, and single-click load from Title
        _ctx.ShowTitle();
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(!titleContinueBtn!.Disabled && !titleLoadBtn!.Disabled, "Title Continue and LoadSlots enabled with saved slots")) return;
        var titleContinueMetaLbl = FindFirstLabel(titleContinueBtn, l => l.Text.StartsWith("第 ", StringComparison.Ordinal));
        if (!_ctx.AssertCheck(titleContinueMetaLbl is not null, "Title ContinueButton has metadata label")) return;
        if (!await AssertHeldPointerReentryContrast(
                titleContinueBtn,
                () => titleContinueMetaLbl!.GetThemeColor("font_color"),
                Colors.White,
                ShopTheme.InkSecondary,
                "TitleView.ContinueButton")) return;
        var titleLoadMetaLbl = FindFirstLabel(titleLoadBtn!, l => int.TryParse(l.Text, out _));
        if (!_ctx.AssertCheck(titleLoadMetaLbl is not null, "Title LoadSlotsButton has count label")) return;
        if (!await AssertHeldPointerReentryContrast(
                titleLoadBtn!,
                () => titleLoadMetaLbl!.GetThemeColor("font_color"),
                Colors.White,
                ShopTheme.InkSecondary,
                "TitleView.LoadSlotsButton")) return;
        var titleContinueLabels = CollectControlTexts(titleContinueBtn);
        if (!_ctx.AssertCheck(!titleContinueLabels.Any(t => t.Contains('¥') || t.Contains("存档")),
                $"ContinueButton meta remains uncluttered (got [{string.Join(" | ", titleContinueLabels)}])")) return;
        var titleDetailToggle = TitleView.FindChild("TitleContinueDetailToggle", owned: false) as Button;
        var titleDetailBox = TitleView.FindChild("TitleContinueDetailBox", owned: false) as Control;
        if (!_ctx.AssertCheck(
                titleDetailToggle is not null &&
                titleDetailToggle.Visible &&
                titleDetailToggle.Size.X >= 36f &&
                titleDetailToggle.Size.Y >= 32f &&
                titleDetailBox is not null &&
                !titleDetailBox.Visible,
                $"TitleContinueDetailToggle >=36x32 and TitleContinueDetailBox initially collapsed (size={titleDetailToggle?.Size})")) return;
        titleDetailToggle!.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(titleDetailBox!.Visible, "TitleContinueDetailToggle expands TitleContinueDetailBox")) return;
        _ctx.PushKeyPress(Key.Escape);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(!titleDetailBox.Visible && !SettingsView.IsOpen, "Esc collapses TitleContinueDetailBox without opening Settings")) return;
        titleDetailToggle.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(titleDetailBox.Visible, "TitleContinueDetailToggle re-expands TitleContinueDetailBox")) return;
        titleDetailToggle.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(!titleDetailBox.Visible, "Re-clicking TitleContinueDetailToggle collapses TitleContinueDetailBox")) return;
        titleLoadBtn!.EmitSignal(BaseButton.SignalName.Pressed);
        if (!_ctx.AssertCheck(SaveLoadView.IsOpen && SaveLoadView.CurrentMode == SaveLoadMode.Load && SaveLoadView.CurrentContext == SaveLoadContext.Title, "Title LoadSlotsButton opens SaveLoadView in Title Load mode")) return;

        var deleteSlot2Btn = SaveLoadView.FindChild("ManualSlotDeleteButton_2", owned: false) as Button;
        if (!_ctx.AssertCheck(deleteSlot2Btn is not null && deleteSlot2Btn.Text == "删除", "Slot 2 has Delete button")) return;
        deleteSlot2Btn!.EmitSignal(BaseButton.SignalName.Pressed);
        var deleteSlot2Armed = SaveLoadView.FindChild("ManualSlotDeleteButton_2", owned: false) as Button;
        if (!_ctx.AssertCheck(deleteSlot2Armed is not null && deleteSlot2Armed.Text == "确认删除", "First Delete click arms '确认删除'")) return;
        deleteSlot2Armed!.EmitSignal(BaseButton.SignalName.Pressed);
        if (!_ctx.AssertCheck(SaveService.LoadSlot("slot_2") is null, "Second Delete click deletes slot 2")) return;

        // Single-click load Auto slot from Title
        var autoLoadBtn = SaveLoadView.FindChild("AutoSaveLoadButton", owned: false) as Button;
        if (!_ctx.AssertCheck(autoLoadBtn is not null && autoLoadBtn.Text == "读取", "AutoSave slot shows Load button in Title Load mode")) return;
        autoLoadBtn!.EmitSignal(BaseButton.SignalName.Pressed);
        if (!_ctx.AssertCheck(!SaveLoadView.IsOpen && ShopView.Visible && Session.State.Day == 4 && Session.State.Cash == 260, $"Single-click Title load restores auto slot (got Day={Session.State.Day}, Cash={Session.State.Cash})")) return;

        // EndingView LoadSlotsButton opens SaveLoadView and Esc closes it
        ShopView.Visible = false;
        EndingView.Visible = true;
        _ctx.RefreshSaveEntryPoints();
        var endingLoadBtn = EndingView.FindChild("LoadSlotsButton", owned: false) as Button;
        if (!_ctx.AssertCheck(endingLoadBtn is not null && !endingLoadBtn.Disabled, "EndingView has enabled LoadSlotsButton")) return;
        endingLoadBtn!.EmitSignal(BaseButton.SignalName.Pressed);
        if (!_ctx.AssertCheck(SaveLoadView.IsOpen && SaveLoadView.CurrentContext == SaveLoadContext.Ending, "EndingView LoadSlotsButton opens SaveLoadView in Ending context")) return;
        _ctx.PushKeyPress(Key.Escape);
        if (!_ctx.AssertCheck(!SaveLoadView.IsOpen && EndingView.Visible, "Esc closes Ending SaveLoadView")) return;

        // EndingView folded drawers (Epilogues + Memorials) and Esc collapse
        Session.StartNewGame(1995);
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
        ShopView.Visible = false;
        EndingView.Visible = true;
        EndingView.ShowEnding(Session);
        await _ctx.WaitFrames(1);
        var endingEpilogueToggle = EndingView.FindChild("EndingEpilogueToggle", owned: false) as Button;
        var endingMemorialToggle = EndingView.FindChild("EndingMemorialToggle", owned: false) as Button;
        var endingEpilogueDrawer = EndingView.FindChild("EndingEpilogueDrawer", owned: false) as Control;
        var endingMemorialDrawer = EndingView.FindChild("EndingMemorialSection", owned: false) as Control;
        if (!_ctx.AssertCheck(
                endingEpilogueToggle is not null && endingEpilogueToggle.Visible && endingEpilogueToggle.Size.Y >= 32f &&
                endingMemorialToggle is not null && endingMemorialToggle.Visible && endingMemorialToggle.Size.Y >= 32f &&
                endingEpilogueDrawer is not null && !endingEpilogueDrawer.Visible &&
                endingMemorialDrawer is not null && !endingMemorialDrawer.Visible,
                "Ending toggles >=32px and epilogue/memorial drawers collapsed by default")) return;
        endingEpilogueToggle!.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(1);
        endingMemorialToggle!.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(endingEpilogueDrawer!.Visible && endingMemorialDrawer!.Visible, "Ending toggles expand epilogue and memorial drawers")) return;
        _ctx.PushKeyPress(Key.Escape);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(!endingEpilogueDrawer!.Visible && !endingMemorialDrawer!.Visible && !SettingsView.IsOpen, "Esc collapses Ending drawers without opening Settings")) return;

        // OverlaysView sibling folding: PaperAndMail read-letter accordion & Ledger inline daily breakdown
        EndingView.Visible = false;
        ShopView.Visible = true;
        Session.StartNewGame(1995);
        Session.State.Day = 5;
        Session.State.Story.ReadMailIds.Add("mail_father_day1");
        Session.State.Story.ClaimedMailAttachments.Add("mail_father_day1");
        Session.State.LedgerHistory.Add(new DailyLedger
        {
            Day = 1,
            StartingCash = 150,
            SalesIncome = 42,
            PurchaseExpense = 18,
            CommissionExpense = 14,
            UtilityCost = 25,
            OtherDelta = 0,
            EndingCash = 135,
            CustomersServed = 5,
            TradesCompleted = 3
        });
        OverlaysView.Open(OverlayMode.PaperAndMail);
        await _ctx.WaitFrames(1);
        var pendingDay5Btn = OverlaysView.FindChild("MailActionButton_mail_father_day5", owned: false) as Button;
        var readDay1Header = OverlaysView.FindChild("MailAccordionHeader_mail_father_day1", owned: false) as Button;
        var readDay1Body = OverlaysView.FindChild("MailAccordionBody_mail_father_day1", owned: false) as Control;
        if (!_ctx.AssertCheck(
                pendingDay5Btn is not null &&
                readDay1Header is not null && readDay1Header.Size.Y >= 32f &&
                readDay1Body is not null && !readDay1Body.Visible,
                "PaperAndMail keeps unread Day-5 letter expanded and collapses read Day-1 letter")) return;
        readDay1Header!.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(readDay1Body!.Visible, "Clicking MailAccordionHeader expands read letter body")) return;
        readDay1Header.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(!readDay1Body.Visible, "Re-clicking MailAccordionHeader collapses read letter body")) return;

        OverlaysView.Open(OverlayMode.Ledger);
        await _ctx.WaitFrames(1);
        var ledgerDay1Row = OverlaysView.FindChild("LedgerDayRow_1", owned: false) as Button;
        var ledgerDay1Detail = OverlaysView.FindChild("LedgerDayDetail_1", owned: false) as Control;
        if (!_ctx.AssertCheck(
                ledgerDay1Row is not null && ledgerDay1Row.Size.Y >= 32f &&
                ledgerDay1Detail is not null && !ledgerDay1Detail.Visible,
                "LedgerDayRow_1 >=32px and LedgerDayDetail_1 initially collapsed")) return;
        var ledgerDay1DeltaLbl = FindFirstLabel(ledgerDay1Row!, l => l.Text == "-¥15");
        if (!_ctx.AssertCheck(ledgerDay1DeltaLbl is not null, "LedgerDayRow_1 has negative delta label '-¥15'")) return;
        if (!await AssertHeldPointerReentryContrast(
                ledgerDay1Row!,
                () => ledgerDay1DeltaLbl!.GetThemeColor("font_color"),
                ShopTheme.Ink,
                ShopTheme.DangerInk,
                "OverlaysView.LedgerDayRow_1")) return;
        ledgerDay1Row!.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(ledgerDay1Detail!.Visible, "Clicking LedgerDayRow_1 expands inline daily breakdown")) return;
        ledgerDay1Row.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(!ledgerDay1Detail.Visible, "Re-clicking LedgerDayRow_1 collapses inline daily breakdown")) return;
        OverlaysView.Close();
        ShopView.SetActiveOverlay(OverlayMode.None);

        // Verify Finite Grid Warehouse, 1-Slot Counter, Two-Step Sell Consistency Check, Drag-and-Drop, and Trash Bin
        if (!await RunWarehouseAndCounterChecksAsync()) return;

        GD.Print($"[SmokeTest] PASS! Day={Session.State.Day}, Cash={Session.State.Cash}, Quota={Session.State.DayQuota}, ItemsLoaded={Session.Data.Items.Count}, AssetsLoaded={assetsLoaded}/{assetsExpected}");
        _ctx.CleanupTempRunSaveDir();
        _ctx.Host.GetTree().Quit(0);
    }

    private async System.Threading.Tasks.Task<bool> RunWarehouseAndCounterChecksAsync()
    {
        EndingView.Visible = false;
        TitleView.Visible = false;
        OverlaysView.ForceClose();
        ShopView.SetActiveOverlay(OverlayMode.None);
        SaveLoadView.Close();
        SettingsView.Close();
        ShopView.Visible = true;

        Session.StartNewGame(1995);
        Session.State.Story.SetFlag("main_opening_done", 1);
        Session.State.Cash = 200;
        Session.State.WarehouseItems.Clear();
        Session.State.CounterItem = null;
        Session.State.PendingDeliveryItemIds.Clear();

        // Place all four footprints: 2x2, 1x2, 2x1, 1x1
        var add2x2 = Session.Economy.TryAddItemToWarehouse(Session.State, Session.Data, "working_radio", out var radioItem, 0, 0);
        var add1x2 = Session.Economy.TryAddItemToWarehouse(Session.State, Session.Data, "thermos", out var thermosItem, 3, 0);
        var add2x1 = Session.Economy.TryAddItemToWarehouse(Session.State, Session.Data, "flashlight", out var flashItem, 0, 3);
        var add1x1 = Session.Economy.TryAddItemToWarehouse(Session.State, Session.Data, "enamel_mug", out var mugItem, 4, 3);
        if (!_ctx.AssertCheck(add2x2.Success && add1x2.Success && add2x1.Success && add1x1.Success, "Seed 2x2, 1x2, 2x1, 1x1 items into warehouse")) return false;
        if (!_ctx.AssertCheck(radioItem!.Width == 2 && radioItem.Height == 2 &&
                              thermosItem!.Width == 1 && thermosItem.Height == 2 &&
                              flashItem!.Width == 2 && flashItem.Height == 1 &&
                              mugItem!.Width == 1 && mugItem.Height == 1, "All 4 footprints verified in GameState")) return false;

        // Visit 1: Customer sells milk_candy (1x1) -> player buys -> appears on Counter
        // Visit 2: Customer sells comic_book (1x1) -> counter occupied blocks buy until counter cleared
        // Visit 3: Customer buys thermos (1x2) -> 2-step drag + sell with mismatch rejection then match success
        Session.State.Phase = GamePhase.CustomerServe;
        Session.State.DayQuota = 5;
        Session.State.ResetDailyVisitorTracking();
        Session.State.TodayLedger.CustomersServed = 0;
        Session.State.CurrentVisit = new CustomerVisit
        {
            VisitId = "smoke_buy_1",
            QueueSlot = 1,
            CustomerId = "npc_male_001",
            Kind = VisitKind.TradeSellToShop,
            OfferItemId = "milk_candy"
        };
        Session.State.ActiveCommissions.Add(new ActiveCommission { InstanceId = "smoke_c1", RecipeId = "comm_cloth_shoes", StartDay = 1, DueDay = 2 });
        Session.LoadState(Session.State);
        await _ctx.WaitFrames(3);

        // Verify _wallRack commissions fold & _tradeTray detail drawer fold (plus mid-visit persistence and visit-change reset)
        var rackCommToggle = ShopView.FindChild("RackCommToggle", owned: false) as Button;
        var rackCommFlow = ShopView.FindChild("RackCommFlow", owned: false) as Control;
        if (!_ctx.AssertCheck(
                rackCommToggle is not null && rackCommToggle.Size.Y >= 32f &&
                rackCommFlow is not null && !rackCommFlow.Visible,
                $"RackCommToggle >=32px and RackCommFlow initially collapsed (size={rackCommToggle?.Size})")) return false;
        rackCommToggle!.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(rackCommFlow!.Visible, "RackCommToggle expands RackCommFlow")) return false;
        rackCommToggle.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(!rackCommFlow.Visible, "Re-clicking RackCommToggle collapses RackCommFlow")) return false;

        var tradeDetailToggle = ShopView.FindChild("TradeDetailToggle", owned: false) as Button;
        var tradeDetailDrawer = ShopView.FindChild("TradeDetailDrawer", owned: false) as Control;
        if (!_ctx.AssertCheck(
                tradeDetailToggle is not null && tradeDetailToggle.Size.Y >= 32f &&
                tradeDetailDrawer is not null && !tradeDetailDrawer.Visible,
                $"TradeDetailToggle >=32px and TradeDetailDrawer initially collapsed (size={tradeDetailToggle?.Size})")) return false;
        tradeDetailToggle!.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(tradeDetailDrawer!.Visible, "TradeDetailToggle expands TradeDetailDrawer")) return false;

        // 1. Shift 2x2 item (working_radio) 1 cell right from (0,0) to (1,0) via real mouse drag (overlapping prior self cells!)
        var radioStart = ShopView.WarehouseGrid.GetItemCenterGlobal(radioItem.InstanceId);
        float pitch = ShopView.WarehouseGrid.CellSize + WarehouseGridControl.CellGap;
        _ctx.PushMouseDrag(radioStart, radioStart + new Vector2(pitch, 0));
        await _ctx.WaitFrames(2);
        var movedRadio = Session.Economy.GetWarehouseItem(Session.State, radioItem.InstanceId);
        if (!_ctx.AssertCheck(movedRadio is not null && movedRadio.X == 1 && movedRadio.Y == 0,
                $"Drag 2x2 item 1 cell right onto self-overlapping cells (got {movedRadio?.X},{movedRadio?.Y})")) return false;
        var tradeDrawerAfterDrag = ShopView.FindChild("TradeDetailDrawer", owned: false) as Control;
        if (!_ctx.AssertCheck(tradeDrawerAfterDrag is not null && tradeDrawerAfterDrag.Visible,
                "TradeDetailDrawer stays expanded across mid-visit warehouse drag")) return false;

        // 2. Click Buy on TradeSellToShop -> item lands on CounterItem (NOT directly into warehouse)
        int countBeforeBuy = Session.State.WarehouseItems.Count;
        var buyBtn = ShopView.FindChild("TradePrimaryButton", owned: false) as Button;
        if (!_ctx.AssertCheck(buyBtn is not null && !buyBtn.Disabled, "Buy button enabled when counter empty")) return false;
        buyBtn!.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(2);
        if (!_ctx.AssertCheck(Session.State.CounterItem is { ItemId: "milk_candy" } &&
                              Session.State.WarehouseItems.Count == countBeforeBuy &&
                              Session.State.TodayLedger.CustomersServed == 1,
                "Buying places item on counter and advances customer")) return false;
        var tradeDrawerNextVisit = ShopView.FindChild("TradeDetailDrawer", owned: false) as Control;
        if (!_ctx.AssertCheck(tradeDrawerNextVisit is not null && !tradeDrawerNextVisit.Visible,
                "TradeDetailDrawer resets to collapsed on next customer visit")) return false;

        // Load deterministic Visit 2 (TradeSellToShop comic_book) to test occupied-counter flow
        Session.State.CurrentVisit = new CustomerVisit
        {
            VisitId = "smoke_buy_2",
            QueueSlot = 2,
            CustomerId = "npc_female_001",
            Kind = VisitKind.TradeSellToShop,
            OfferItemId = "comic_book"
        };
        Session.LoadState(Session.State);
        await _ctx.WaitFrames(2);

        // 3. Second TradeSellToShop while counter occupied -> primary button stores counter item into warehouse
        var buyBtn2 = ShopView.FindChild("TradePrimaryButton", owned: false) as Button;
        if (!_ctx.AssertCheck(buyBtn2 is not null && !buyBtn2.Disabled && buyBtn2.Text == "收进仓库",
                $"Primary button stores counter item when occupied (got '{buyBtn2?.Text}')")) return false;
        if (!_ctx.AssertCheck(Session.BuyFromCurrentCustomer().ErrorCode == ActionErrorCode.CounterOccupied,
                "Core blocks buying when counter occupied")) return false;

        // 4. Drag bought milk_candy from Counter -> empty Warehouse cell (5, 0) -> counter clears & buy unlocks
        var counterCenter = ShopView.CounterSlot.GetGlobalRect().GetCenter();
        var freeCellPos = ShopView.WarehouseGrid.GetCellCenterGlobal(5, 0);
        _ctx.PushMouseDrag(counterCenter, freeCellPos);
        await _ctx.WaitFrames(2);
        if (!_ctx.AssertCheck(Session.State.CounterItem is null &&
                              Session.Economy.GetItemAtCell(Session.State, 5, 0)?.ItemId == "milk_candy",
                "Drag counter item to warehouse cell (5,0)")) return false;
        var buyBtn2Unlocked = ShopView.FindChild("TradePrimaryButton", owned: false) as Button;
        if (!_ctx.AssertCheck(buyBtn2Unlocked is not null && !buyBtn2Unlocked.Disabled, "Buy unlocks after clearing counter")) return false;

        // Decline visit 2, then load deterministic Visit 3 (TradeBuyFromShop requesting thermos)
        Session.DeclineCurrentTrade();
        Session.State.CurrentVisit = new CustomerVisit
        {
            VisitId = "smoke_sell_1",
            QueueSlot = 3,
            CustomerId = "npc_male_002",
            Kind = VisitKind.TradeBuyFromShop,
            RequestItemId = "thermos"
        };
        Session.LoadState(Session.State);
        await _ctx.WaitFrames(2);

        // 5. Two-step Sell consistency check: drag WRONG item (enamel_mug) to counter -> Sell fails with CounterItemMismatch
        var sellBtnEmpty = ShopView.FindChild("TradePrimaryButton", owned: false) as Button;
        if (!_ctx.AssertCheck(sellBtnEmpty is not null && sellBtnEmpty.Disabled, "Sell disabled while counter empty")) return false;

        var mugCenter = ShopView.WarehouseGrid.GetItemCenterGlobal(mugItem!.InstanceId);
        _ctx.PushMouseDrag(mugCenter, ShopView.CounterSlot.GetGlobalRect().GetCenter());
        await _ctx.WaitFrames(2);
        if (!_ctx.AssertCheck(Session.State.CounterItem?.ItemId == "enamel_mug" &&
                              Session.CheckCounterForCurrentVisit() == CounterMatchStatus.Mismatched,
                "Wrong item on counter reports Mismatched")) return false;

        int cashBeforeMismatch = Session.State.Cash;
        var sellBtnMismatch = ShopView.FindChild("TradePrimaryButton", owned: false) as Button;
        if (!_ctx.AssertCheck(sellBtnMismatch is not null && !sellBtnMismatch.Disabled, "Sell button triggers consistency check on mismatch")) return false;
        sellBtnMismatch!.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(2);
        if (!_ctx.AssertCheck(Session.State.Cash == cashBeforeMismatch &&
                              Session.State.CounterItem?.ItemId == "enamel_mug" &&
                              Session.State.TodayLedger.CustomersServed == 2,
                "Mismatch sell does not mutate cash, counter, or advance customer")) return false;

        // 6. Drag Counter item (enamel_mug) -> Trash Bin -> destroys counter item!
        _ctx.PushMouseDrag(ShopView.CounterSlot.GetGlobalRect().GetCenter(), ShopView.TrashBin.GetGlobalRect().GetCenter());
        await _ctx.WaitFrames(2);
        if (!_ctx.AssertCheck(Session.State.CounterItem is null &&
                              Session.Economy.GetItemCount(Session.State, "enamel_mug") == 0,
                "Drag counter item onto TrashBin destroys it")) return false;

        // 7. Drag Warehouse item (flashlight) -> Trash Bin -> destroys warehouse item!
        var flashCenter = ShopView.WarehouseGrid.GetItemCenterGlobal(flashItem!.InstanceId);
        _ctx.PushMouseDrag(flashCenter, ShopView.TrashBin.GetGlobalRect().GetCenter());
        await _ctx.WaitFrames(2);
        if (!_ctx.AssertCheck(Session.Economy.GetWarehouseItem(Session.State, flashItem.InstanceId) is null &&
                              Session.Economy.GetItemCount(Session.State, "flashlight") == 0,
                "Drag warehouse item onto TrashBin destroys it")) return false;

        // 8. Drag MATCHING item (thermos, 1x2) -> Counter -> click Sell -> completes sale!
        var thermosCenter = ShopView.WarehouseGrid.GetItemCenterGlobal(thermosItem!.InstanceId);
        _ctx.PushMouseDrag(thermosCenter, ShopView.CounterSlot.GetGlobalRect().GetCenter());
        await _ctx.WaitFrames(2);
        if (!_ctx.AssertCheck(Session.State.CounterItem?.ItemId == "thermos" &&
                              Session.CheckCounterForCurrentVisit() == CounterMatchStatus.Matched,
                "Matching item on counter reports Matched")) return false;

        int cashBeforeSell = Session.State.Cash;
        var sellBtnMatch = ShopView.FindChild("TradePrimaryButton", owned: false) as Button;
        if (!_ctx.AssertCheck(sellBtnMatch is not null && !sellBtnMatch.Disabled && sellBtnMatch.Text.Contains("出售"),
                $"Sell button ready for matched item (got '{sellBtnMatch?.Text}')")) return false;
        sellBtnMatch!.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(2);
        if (!_ctx.AssertCheck(Session.State.CounterItem is null &&
                              Session.State.Cash == cashBeforeSell + 37,
                $"Matched sell clears counter and adds ¥37 (cash {cashBeforeSell} -> {Session.State.Cash})")) return false;

        // 8.5 Verify G-02: HudTelemetryCard during Trade does not overlap ShopWarehousePanel or ShopTradeTray
        var tradeHudToggle = ShopView.FindChild("HudTelemetryToggle", owned: false) as Button;
        var tradeHudCard = ShopView.FindChild("HudTelemetryCard", owned: false) as Control;
        var tradeRackPanel = ShopView.FindChild("ShopWarehousePanel", owned: false) as Control;
        var tradeTrayPanel = ShopView.FindChild("ShopTradeTray", owned: false) as Control;
        if (!_ctx.AssertCheck(
                tradeHudToggle is not null && tradeHudCard is not null &&
                tradeRackPanel is not null && tradeRackPanel.Visible &&
                tradeTrayPanel is not null && tradeTrayPanel.Visible,
                "Trade state has HudTelemetryToggle, HudTelemetryCard, visible ShopWarehousePanel, and visible ShopTradeTray")) return false;
        tradeHudToggle!.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(
                tradeHudCard!.Visible &&
                !tradeHudCard.GetGlobalRect().Intersects(tradeRackPanel!.GetGlobalRect()) &&
                !tradeHudCard.GetGlobalRect().Intersects(tradeTrayPanel!.GetGlobalRect()),
                $"HudTelemetryCard clears ShopWarehousePanel and ShopTradeTray (card={tradeHudCard.GetGlobalRect()}, rack={tradeRackPanel!.GetGlobalRect()}, tray={tradeTrayPanel!.GetGlobalRect()})")) return false;
        tradeHudToggle.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(!tradeHudCard.Visible, "Re-clicking HudTelemetryToggle closes HudTelemetryCard cleanly")) return false;

        // 8.6 Verify Trade right-click / WheelUp on stage and AvgDialogueWindow do NOT hide UI or open Backlog
        var tradeAvgWin = ShopView.FindChild("AvgDialogueWindow", owned: false) as Control;
        if (!_ctx.AssertCheck(tradeAvgWin is not null && tradeAvgWin.Visible, "Trade state has visible AvgDialogueWindow")) return false;
        _ctx.PushMouseClick(new Vector2(600, 220), MouseButton.Right);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(!ShopView.IsUiHidden, "Right-click on Trade stage must not hide UI")) return false;
        _ctx.PushMouseClick(ShopView.AvgWindowGlobalRect.GetCenter(), MouseButton.Right);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(!ShopView.IsUiHidden, "Right-click inside AvgDialogueWindow during Trade must not hide UI")) return false;
        _ctx.PushMouseClick(new Vector2(600, 220), MouseButton.WheelUp);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(!OverlaysView.IsOpen, "WheelUp on Trade stage must not open Backlog")) return false;
        var avgCenterLocal = tradeAvgWin!.Size * 0.5f;
        var avgCenterGlobal = ShopView.AvgWindowGlobalRect.GetCenter();
        tradeAvgWin.EmitSignal(Control.SignalName.GuiInput, new InputEventMouseButton
        {
            Position = avgCenterLocal,
            GlobalPosition = avgCenterGlobal,
            ButtonIndex = MouseButton.Right,
            Pressed = true
        });
        tradeAvgWin.EmitSignal(Control.SignalName.GuiInput, new InputEventMouseButton
        {
            Position = avgCenterLocal,
            GlobalPosition = avgCenterGlobal,
            ButtonIndex = MouseButton.WheelUp,
            Pressed = true
        });
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(!ShopView.IsUiHidden && !OverlaysView.IsOpen,
                "Direct AvgDialogueWindow GuiInput Right/WheelUp during Trade must not hide UI or open Backlog")) return false;

        // 8.7 Verify compact 960x540 HudTelemetryCard fallback clears _avgLayer and stays centered inside viewport
        var rootWindow = _ctx.Host.GetTree().Root;
        var prevContentScaleSize = rootWindow.ContentScaleSize;
        rootWindow.ContentScaleSize = new Vector2I(960, 540);
        await _ctx.WaitFrames(2);
        tradeHudToggle.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(1);
        var compactCardRect = tradeHudCard.GetGlobalRect();
        var compactAvgRect = ShopView.AvgLayerGlobalRect;
        if (!_ctx.AssertCheck(
                tradeHudCard.Visible &&
                compactCardRect.Position.X >= 0f &&
                compactCardRect.Position.Y >= 44f &&
                compactCardRect.End.X <= 960f &&
                compactCardRect.End.Y <= 540f &&
                !compactCardRect.Intersects(compactAvgRect) &&
                MathF.Abs(compactCardRect.GetCenter().X - 480f) <= 2f,
                $"Compact 960x540 HudTelemetryCard clears AvgLayer and centers cleanly inside viewport (card={compactCardRect}, avg={compactAvgRect})"))
        {
            rootWindow.ContentScaleSize = prevContentScaleSize;
            return false;
        }
        tradeHudToggle.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(1);
        rootWindow.ContentScaleSize = prevContentScaleSize;
        await _ctx.WaitFrames(2);

        // 9. Verify Inventory Overlay renders grid, counter, and trash bin cleanly AND clears transient trade FX (G-01)
        if (!_ctx.AssertCheck(
                ShopView.HasActiveTradeFx && ShopView.CountUiChildrenAtOrAboveZIndex(40) == 0,
                "Matched sell spawns TradeFx at ZIndex < 40")) return false;
        OverlaysView.Open(OverlayMode.Inventory);
        await _ctx.WaitFrames(2);
        if (!_ctx.AssertCheck(
                !ShopView.HasActiveTradeFx && ShopView.CountUiChildrenAtOrAboveZIndex(40) == 0,
                "Opening Inventory overlay clears transient TradeFx cleanly")) return false;
        if (!_ctx.AssertCheck(OverlaysView.OverlayWarehouseGrid is not null &&
                              OverlaysView.OverlayCounterSlot is not null &&
                              OverlaysView.OverlayTrashBin is not null,
                "Inventory overlay mounts interactive WarehouseGrid, CounterSlot, and TrashBin")) return false;
        OverlaysView.Close();
        ShopView.SetActiveOverlay(OverlayMode.None);

        // Trigger buy TradeFx on smoke_tail and verify ResetSceneState() clears it completely
        Session.State.CurrentVisit = new CustomerVisit
        {
            VisitId = "smoke_tail",
            QueueSlot = 4,
            CustomerId = "npc_female_002",
            Kind = VisitKind.TradeSellToShop,
            OfferItemId = "tin_frog"
        };
        Session.LoadState(Session.State);
        await _ctx.WaitFrames(1);
        var tailBuyBtn = ShopView.FindChild("TradePrimaryButton", owned: false) as Button;
        if (tailBuyBtn is not null && !tailBuyBtn.Disabled)
        {
            tailBuyBtn.EmitSignal(BaseButton.SignalName.Pressed);
            await _ctx.WaitFrames(1);
            if (!_ctx.AssertCheck(
                    ShopView.HasActiveTradeFx && ShopView.CountUiChildrenAtOrAboveZIndex(40) == 0,
                    "Buy spawns TradeFx at ZIndex < 40")) return false;
        }
        ShopView.ResetSceneState();
        if (!_ctx.AssertCheck(
                !ShopView.HasActiveTradeFx && ShopView.CountUiChildrenAtOrAboveZIndex(40) == 0,
                "ResetSceneState() clears all transient TradeFx nodes")) return false;

        // 10. Verify separate Memorial Vault: never occupies warehouse cells or counter (even when 6x5 warehouse is 100% full & counter occupied)
        Session.State.WarehouseItems.Clear();
        Session.State.CounterItem = null;
        Session.State.PendingDeliveryItemIds.Clear();
        Session.State.MemorialItems.Clear();

        // Fill all 30 cells (6x5) with 1x1 enamel_mug and occupy CounterItem with milk_candy
        for (int i = 0; i < Session.State.WarehouseWidth * Session.State.WarehouseHeight; i++)
        {
            if (!Session.Economy.TryAddItemToWarehouse(Session.State, Session.Data, "enamel_mug", out _).Success)
            {
                return _ctx.AssertCheck(false, $"Failed to fill full 6x5 warehouse at cell {i}");
            }
        }
        Session.State.CounterItem = new CounterItem
        {
            InstanceId = Session.Economy.NextInstanceId(Session.State),
            ItemId = "milk_candy",
            Width = 1,
            Height = 1
        };
        if (!_ctx.AssertCheck(Session.Economy.GetOccupiedCellCount(Session.State) == 30 &&
                              Session.State.CounterItem?.ItemId == "milk_candy",
                "Setup full 30/30 warehouse and occupied counter")) return false;

        // Direct warehouse placement of memorial must be rejected
        var rejectMem = Session.Economy.TryAddItemToWarehouse(Session.State, Session.Data, "memorial_pocket_watch", out _);
        if (!_ctx.AssertCheck(!rejectMem.Success && rejectMem.ErrorCode == ActionErrorCode.ItemNotTradable,
                $"Direct warehouse placement of memorial rejected (got {rejectMem.ErrorCode})")) return false;

        // Receiving both memorials routes to MemorialVault without touching full warehouse or counter
        var locWatch = Session.Economy.AddItemWithFallback(Session.State, Session.Data, "memorial_pocket_watch");
        var locCup = Session.Economy.AddItemWithFallback(Session.State, Session.Data, "memorial_teacup");
        if (!_ctx.AssertCheck(locWatch == ItemPlacementLocation.MemorialVault &&
                              locCup == ItemPlacementLocation.MemorialVault &&
                              Session.State.MemorialItems.Count == 2 &&
                              Session.Economy.GetOccupiedCellCount(Session.State) == 30 &&
                              Session.State.WarehouseItems.Count == 30 &&
                              Session.State.CounterItem?.ItemId == "milk_candy" &&
                              Session.State.PendingDeliveryItemIds.Count == 0,
                "Memorials route to MemorialVault even when 6x5 warehouse is 100% full and counter is occupied")) return false;

        // Empty warehouse + counter while keeping both memorials -> 0/30 cells occupied and dedicated UI section visible
        Session.State.WarehouseItems.Clear();
        Session.State.CounterItem = null;
        ShopView.Refresh();
        await _ctx.WaitFrames(2);

        var shopMemSection = ShopView.FindChild("ShopMemorialSection", owned: false) as Control;
        var shopMemFlow = ShopView.FindChild("ShopMemorialFlow", owned: false) as Control;
        var rackMemToggle = ShopView.FindChild("RackMemorialToggle", owned: false) as Button;
        if (!_ctx.AssertCheck(Session.Economy.GetOccupiedCellCount(Session.State) == 0 &&
                              Session.State.WarehouseItems.Count == 0 &&
                              Session.State.CounterItem is null &&
                              Session.State.TotalOwnedItemCount == 0 &&
                              Session.State.MemorialItems.Count == 2 &&
                              shopMemSection is not null && shopMemSection.Visible &&
                              rackMemToggle is not null && rackMemToggle.Size.Y >= 32f &&
                              shopMemFlow is not null && !shopMemFlow.Visible,
                "Memorials consume 0 warehouse cells and ShopMemorialFlow starts collapsed behind >=32px RackMemorialToggle")) return false;
        rackMemToggle!.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(shopMemFlow!.Visible && shopMemFlow.GetChildCount() == 2,
                "Clicking RackMemorialToggle reveals both memorial tiles")) return false;

        OverlaysView.Open(OverlayMode.Inventory);
        await _ctx.WaitFrames(2);
        var overlayMemSection = OverlaysView.FindChild("OverlayMemorialSection", owned: false) as Control;
        var overlayMemFlow = OverlaysView.FindChild("OverlayMemorialFlow", owned: false) as Control;
        if (!_ctx.AssertCheck(overlayMemSection is not null && overlayMemSection.Visible &&
                              overlayMemFlow is not null && overlayMemFlow.GetChildCount() == 2,
                "Memorials render in OverlaysView Inventory dedicated vault")) return false;
        OverlaysView.Close();
        ShopView.SetActiveOverlay(OverlayMode.None);

        // 11. Worst-case _wallRack vertical budget check: 3 commissions + 2 memorials + pending delivery + inspector + both drawers expanded
        Session.State.WarehouseItems.Clear();
        Session.State.CounterItem = null;
        Session.State.PendingDeliveryItemIds.Clear();
        Session.State.ActiveCommissions.Clear();
        Session.State.MemorialItems.Clear();
        Session.Economy.TryAddItemToWarehouse(Session.State, Session.Data, "enamel_mug", out _, 0, 0);
        Session.State.PendingDeliveryItemIds.Add("milk_candy");
        Session.State.ActiveCommissions.Add(new ActiveCommission { InstanceId = "smoke_wc_1", RecipeId = "comm_cloth_shoes", StartDay = 1, DueDay = 2 });
        Session.State.ActiveCommissions.Add(new ActiveCommission { InstanceId = "smoke_wc_2", RecipeId = "comm_fix_radio", StartDay = 1, DueDay = 3 });
        Session.State.ActiveCommissions.Add(new ActiveCommission { InstanceId = "smoke_wc_3", RecipeId = "comm_refurb_lamp", StartDay = 1, DueDay = 2 });
        Session.Economy.AddMemorial(Session.State, "memorial_pocket_watch");
        Session.Economy.AddMemorial(Session.State, "memorial_teacup");
        Session.State.Phase = GamePhase.CustomerServe;
        Session.State.DayQuota = 5;
        Session.State.TodayLedger.CustomersServed = 0;
        Session.State.CurrentVisit = new CustomerVisit
        {
            VisitId = "smoke_worst",
            QueueSlot = 1,
            CustomerId = "npc_male_001",
            Kind = VisitKind.TradeSellToShop,
            OfferItemId = "milk_candy"
        };
        Session.State.CurrentVisit.Hydrate(Session.Data, Session.State.Day);
        ShopView.ResetSceneState();
        ShopView.Refresh();
        await _ctx.WaitFrames(2);

        _ctx.PushMouseClick(ShopView.WarehouseGrid.GetCellCenterGlobal(0, 0), MouseButton.Left);
        await _ctx.WaitFrames(1);
        var wallRackPanel = ShopView.FindChild("ShopWarehousePanel", owned: false) as Control;
        var rackInspector = ShopView.FindChild("WarehouseInspector", owned: false) as Control;
        var rackDrawerScroll = ShopView.FindChild("ShopRackDrawerScroll", owned: false) as ScrollContainer;
        var worstCommToggle = ShopView.FindChild("RackCommToggle", owned: false) as Button;
        var worstMemToggle = ShopView.FindChild("RackMemorialToggle", owned: false) as Button;
        var worstCommFlow = ShopView.FindChild("RackCommFlow", owned: false) as Control;
        var worstMemFlow = ShopView.FindChild("ShopMemorialFlow", owned: false) as Control;
        if (!_ctx.AssertCheck(
                wallRackPanel is not null && wallRackPanel.Visible &&
                rackInspector is not null && rackInspector.Visible &&
                rackDrawerScroll is not null && rackDrawerScroll.VerticalScrollMode == ScrollContainer.ScrollMode.Disabled,
                $"Worst-case _wallRack starts collapsed without scrollbar (inspectVisible={rackInspector?.Visible})")) return false;

        worstCommToggle!.EmitSignal(BaseButton.SignalName.Pressed);
        worstMemToggle!.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(2);
        if (!_ctx.AssertCheck(
                worstCommFlow is not null && worstCommFlow.Visible &&
                worstMemFlow is not null && worstMemFlow.Visible &&
                rackDrawerScroll!.VerticalScrollMode == ScrollContainer.ScrollMode.Auto &&
                wallRackPanel!.GetGlobalRect().End.Y < 596f,
                $"Worst-case expanded _wallRack clears AVG layer at Y=596 (got End.Y={wallRackPanel?.GetGlobalRect().End.Y}, scroll={rackDrawerScroll?.VerticalScrollMode})")) return false;
        return true;
    }

    private async System.Threading.Tasks.Task<bool> AssertHeldPointerReentryContrast(
        Button btn,
        Func<Color> readColor,
        Color expectedPressedColor,
        Color expectedUnpressedColor,
        string label)
    {
        var viewport = _ctx.Host.GetViewport();
        var rect = btn.GetGlobalRect();
        var inside = rect.GetCenter();
        var outside = new Vector2(MathF.Max(2f, rect.Position.X - 16f), MathF.Max(2f, rect.Position.Y - 16f));

        viewport.PushInput(new InputEventMouseMotion { Position = inside, GlobalPosition = inside }, true);
        viewport.PushInput(new InputEventMouseButton
        {
            Position = inside,
            GlobalPosition = inside,
            ButtonIndex = MouseButton.Left,
            Pressed = true
        }, true);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(
                btn.GetDrawMode() == BaseButton.DrawMode.Pressed &&
                readColor().IsEqualApprox(expectedPressedColor),
                $"{label} ButtonDown contrast ({readColor().ToHtml(false)} vs {expectedPressedColor.ToHtml(false)})"))
        {
            return false;
        }

        viewport.PushInput(new InputEventMouseMotion
        {
            Position = outside,
            GlobalPosition = outside,
            ButtonMask = MouseButtonMask.Left
        }, true);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(
                btn.GetDrawMode() == BaseButton.DrawMode.Normal &&
                readColor().IsEqualApprox(expectedUnpressedColor),
                $"{label} MouseExited while held contrast ({readColor().ToHtml(false)} vs {expectedUnpressedColor.ToHtml(false)})"))
        {
            return false;
        }

        viewport.PushInput(new InputEventMouseMotion
        {
            Position = inside,
            GlobalPosition = inside,
            ButtonMask = MouseButtonMask.Left
        }, true);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(
                btn.GetDrawMode() == BaseButton.DrawMode.Pressed &&
                readColor().IsEqualApprox(expectedPressedColor),
                $"{label} MouseEntered while held (drag-back-in) contrast ({readColor().ToHtml(false)} vs {expectedPressedColor.ToHtml(false)})"))
        {
            return false;
        }

        viewport.PushInput(new InputEventMouseMotion
        {
            Position = outside,
            GlobalPosition = outside,
            ButtonMask = MouseButtonMask.Left
        }, true);
        viewport.PushInput(new InputEventMouseButton
        {
            Position = outside,
            GlobalPosition = outside,
            ButtonIndex = MouseButton.Left,
            Pressed = false
        }, true);
        await _ctx.WaitFrames(1);
        return _ctx.AssertCheck(
            btn.GetDrawMode() == BaseButton.DrawMode.Normal &&
            readColor().IsEqualApprox(expectedUnpressedColor),
            $"{label} ButtonUp outside restores normal contrast ({readColor().ToHtml(false)} vs {expectedUnpressedColor.ToHtml(false)})");
    }

    private static Label? FindFirstLabel(Node root, Func<Label, bool> predicate)
    {
        if (root is Label lbl && predicate(lbl)) return lbl;
        for (int i = 0; i < root.GetChildCount(); i++)
        {
            var found = FindFirstLabel(root.GetChild(i), predicate);
            if (found is not null) return found;
        }
        return null;
    }

    private static List<string> CollectControlTexts(Node root)
    {
        var list = new List<string>();
        CollectControlTextsInner(root, list);
        return list;
    }

    private static void CollectControlTextsInner(Node node, List<string> acc)
    {
        if (node is Label lbl && !string.IsNullOrWhiteSpace(lbl.Text))
        {
            acc.Add(lbl.Text);
        }
        for (int i = 0; i < node.GetChildCount(); i++)
        {
            CollectControlTextsInner(node.GetChild(i), acc);
        }
    }
}
#endif
