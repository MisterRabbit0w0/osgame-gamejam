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
        GD.Print("[SmokeTest] Starting wooden shop & torn-paper UI regression checks inside Godot runtime...");
        await _ctx.WaitFrames(2);

        int smokeMasterBus = AudioServer.GetBusIndex(GameSettingsService.MasterBusName);
        if (!_ctx.AssertCheck(smokeMasterBus >= 0 && AudioServer.IsBusMute(smokeMasterBus), "Master audio bus is muted in smoke mode")) return;

        var (assetsLoaded, assetsExpected) = AssetCatalog.VerifyAllGameAssets(Session.Data);
        if (!_ctx.AssertCheck(assetsLoaded == assetsExpected, $"Asset count {assetsLoaded}/{assetsExpected}")) return;

        var (sfxLoaded, sfxExpected, sfxMissing) = Sfx.VerifyAllAudioAssets();
        if (!_ctx.AssertCheck(
                sfxLoaded == sfxExpected && sfxExpected == 24,
                $"SFX asset count {sfxLoaded}/{sfxExpected} (missing: {string.Join(", ", sfxMissing)})")) return;

        var (bgmLoaded, bgmExpected, bgmMissing) = BgmPlayer.VerifyAllBgmAssets();
        if (!_ctx.AssertCheck(
                bgmLoaded == bgmExpected && bgmExpected == 4,
                $"BGM asset count {bgmLoaded}/{bgmExpected} (missing: {string.Join(", ", bgmMissing)})")) return;

        var (auntTex, auntKey) = AssetCatalog.GetCharacterPortraitWithKey("town_aunt", "neutral", "town_aunt");
        if (!_ctx.AssertCheck(auntTex is not null && auntKey == "town_aunt", $"Town aunt portrait resolution (got '{auntKey}')")) return;
        var (uncleTex, uncleKey) = AssetCatalog.GetCharacterPortraitWithKey("town_uncle", "neutral", "town_uncle");
        if (!_ctx.AssertCheck(uncleTex is not null && uncleKey == "town_uncle", $"Town uncle portrait resolution (got '{uncleKey}')")) return;

        foreach (var expression in new[] { "neutral", "serious", "smile", "somber" })
        {
            var (t1Tex, t1Key) = AssetCatalog.GetCharacterPortraitWithKey("t1_older", expression, "t1_older");
            if (!_ctx.AssertCheck(t1Tex is not null && t1Key == $"t1_older_{expression}", $"Ji Shu portrait: {expression}")) return;
        }
        var (sonTex, sonKey) = AssetCatalog.GetCharacterPortraitWithKey("t1_son", "somber", "t1_son");
        if (!_ctx.AssertCheck(sonTex is not null && sonKey == "t1_son", $"Ji Shu son fallback resolution (got '{sonKey}')")) return;
        foreach (var expression in new[] { "ashamed", "curious", "nervous", "neutral", "somber", "warm" })
        {
            var (t2Tex, t2Key) = AssetCatalog.GetCharacterPortraitWithKey("t2", expression, "t2");
            if (!_ctx.AssertCheck(t2Tex is not null && t2Key == $"t2_{expression}", $"Du Ziyin portrait: {expression}")) return;
        }
        foreach (var expression in new[] { "neutral", "smile", "nervous", "somber", "serious", "surprised" })
        {
            var (texture, key) = AssetCatalog.GetCharacterPortraitWithKey("t3", expression);
            if (!_ctx.AssertCheck(texture is not null && key == $"t3_{expression}", $"Simin portrait: {expression}")) return;

            var (linanTex, linanKey) = AssetCatalog.GetCharacterPortraitWithKey("t5", expression);
            if (!_ctx.AssertCheck(linanTex is not null && linanKey == $"t5_{expression}", $"Lin Wangyang portrait: {expression}")) return;
        }

        // Verify bundled FontFile loading (zero SystemFont), CJK/UI glyph coverage & theme helpers
        var builtTheme = ShopTheme.BuildTheme();
        var fontChecks = new (string Name, Font Font)[]
        {
            ("ShopTheme.FontRegular", ShopTheme.FontRegular),
            ("ShopTheme.FontSemibold", ShopTheme.FontSemibold),
            ("ShopTheme.FontSerif", ShopTheme.FontSerif),
            ("ShopTheme.FontNarrative", ShopTheme.FontNarrative),
            ("ShopClock.NumeralFont", ShopClock.NumeralFont),
            ("BuiltTheme.DefaultFont", builtTheme.DefaultFont)
        };
        foreach (var (fontName, fontObj) in fontChecks)
        {
            if (!_ctx.AssertCheck(
                    fontObj is FontFile && fontObj is not SystemFont,
                    $"{fontName} loads bundled FontFile instead of SystemFont (got {fontObj?.GetType().Name ?? "null"})")) return;
        }
        foreach (var ch in new[] { '稳', '铺', '¥', '「', '」', '×', '▼', '▶', '0', '9', ':' })
        {
            if (!_ctx.AssertCheck(ShopTheme.FontRegular.HasChar(ch), $"FontRegular has glyph '{ch}'")) return;
            if (!_ctx.AssertCheck(ShopTheme.FontSemibold.HasChar(ch), $"FontSemibold has glyph '{ch}'")) return;
            if (!_ctx.AssertCheck(ShopTheme.FontSerif.HasChar(ch), $"FontSerif has glyph '{ch}'")) return;
        }
        foreach (var ch in "0123456789:")
        {
            if (!_ctx.AssertCheck(ShopClock.NumeralFont.HasChar(ch), $"ShopClock.NumeralFont has glyph '{ch}'")) return;
        }
        if (!_ctx.AssertCheck(ShopTheme.FormatMoney(-12) == "-¥12", "FormatMoney(-12)")) return;
        if (!_ctx.AssertCheck(ShopTheme.FormatSignedMoney(-29) == "-¥29", "FormatSignedMoney(-29)")) return;
        if (!_ctx.AssertCheck(ShopTheme.FormatSignedMoney(0) == "¥0", "FormatSignedMoney(0)")) return;
        if (!_ctx.AssertCheck(ShopTheme.FormatOutflow(0) == "¥0", "FormatOutflow(0)")) return;
        if (!_ctx.AssertCheck(ShopTheme.CompactCommissionReason(CommissionUnavailableKind.InsufficientCash) == "资金不足", "CompactCommissionReason cash")) return;
        if (!_ctx.AssertCheck(ShopTheme.CompactCommissionReason(CommissionUnavailableKind.MissingMaterial) == "缺原料", "CompactCommissionReason material")) return;
        if (!_ctx.AssertCheck(ShopTheme.CompactCommissionReason(CommissionUnavailableKind.WarehouseFull) == "仓库已满", "CompactCommissionReason warehouse full")) return;
        if (!_ctx.AssertCheck(ShopTheme.QuoteSpeech("家里闲着件「铁皮暖水瓶」") == "「家里闲着件『铁皮暖水瓶』」", "QuoteSpeech nested")) return;

        // 1. Verify Morning explicit gate, Period x Moment ShopClock & LightingVeil
        ShopView.InstantTextMode = true;
        SaveService.ClearActiveManualSlot();
        History.Clear();
        Session.StartNewGame(1995);
        await _ctx.WaitFrames(2);

        var counterTradeBtnEarly = (Button)ShopView.FindChild("CounterTradeButton", owned: false);
        var counterDeclineBtnEarly = (Button)ShopView.FindChild("CounterDeclineButton", owned: false);
        if (!_ctx.AssertCheck(
                Session.IsAwaitingOpenShop &&
                Session.State.Phase == GamePhase.MorningBriefing &&
                Session.State.Period == DayPeriod.Morning &&
                Session.State.Moment == PhaseMoment.During &&
                Session.State.CurrentVisit is null &&
                counterTradeBtnEarly.Text == "开门" &&
                !counterTradeBtnEarly.Disabled &&
                counterDeclineBtnEarly.Disabled,
                $"New game pauses at MorningBriefing awaiting '开门' (btn='{counterTradeBtnEarly.Text}')")) return;
        if (!_ctx.AssertCheck(ShopView.DisplayedTime == "08:00", $"Morning.During starts at 08:00 (got {ShopView.DisplayedTime})")) return;
        if (!_ctx.AssertCheck(ShopView.CurrentLightingVeilColor == ShopTheme.MorningVeil, "Morning uses MorningVeil")) return;

        // Pressing Space at Morning gate must NOT accidentally open shop
        _ctx.PushKeyPress(Key.Space);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(Session.IsAwaitingOpenShop, "Pressing Space does not bypass Morning '开门' gate")) return;

        // Verify Commission exclamation badge sprite visibility, bounds, and non-overlap with SettingsButton
        var commAlertBadge = ShopView.FindChild("CommissionAlertBadge", owned: false) as TextureRect;
        var settingsFooterBtn = ShopView.FindChild("SettingsButton", owned: false) as Control;
        if (!_ctx.AssertCheck(
                commAlertBadge is not null &&
                commAlertBadge.Texture is not null &&
                !commAlertBadge.Visible &&
                commAlertBadge.Size.X >= 20f &&
                commAlertBadge.Size.Y >= 40f,
                $"CommissionAlertBadge uses prominent sprite texture and stays hidden without notice (size={commAlertBadge?.Size}, tex={commAlertBadge?.Texture is not null})")) return;

        Session.State.ActiveCommissions.Add(new ActiveCommission
        {
            InstanceId = "smoke_ready_comm",
            RecipeId = "comm_cloth_shoes",
            StartDay = 1,
            DueDay = 1
        });
        ShopView.Refresh(SessionChangeKind.Commissions);
        await _ctx.WaitFrames(1);
        var badgeRect = GetScreenRect(commAlertBadge!);
        var settingsRectFooter = GetScreenRect(settingsFooterBtn!);
        var vpEarly = _ctx.Host.GetViewportRect().Size;
        if (!_ctx.AssertCheck(
                commAlertBadge!.Visible &&
                IsRectInViewport(badgeRect, vpEarly) &&
                !RectsOverlap(badgeRect, settingsRectFooter),
                $"CommissionAlertBadge becomes visible inside viewport without overlapping SettingsButton when ready (badge={badgeRect}, settings={settingsRectFooter})")) return;
        Session.State.ActiveCommissions.RemoveAll(c => c.InstanceId == "smoke_ready_comm");
        ShopView.Refresh(SessionChangeKind.Commissions);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(!commAlertBadge.Visible, "CommissionAlertBadge hides once no commission notice remains")) return;

        // Verify Commission two-click confirmation, frameless icon close, quota header, and absence of tab switchers during Morning prep
        OverlaysView.Open(OverlayMode.Commissions);
        await _ctx.WaitFrames(1);
        var overlayCloseBtn = OverlaysView.FindChild("OverlayCloseButton", owned: false) as ShopIcons.VectorIconButton;
        var quotaLbl = OverlaysView.FindChild("CommissionQuotaLabel", owned: false) as Label;
        if (!_ctx.AssertCheck(
                overlayCloseBtn is not null &&
                overlayCloseBtn.Kind == ShopIconKind.Close &&
                string.IsNullOrEmpty(overlayCloseBtn.Text) &&
                OverlaysView.FindChild("OverlayTab_Commissions", owned: false) is null &&
                OverlaysView.FindChild("OverlayTab_Backlog", owned: false) is null &&
                quotaLbl is { Visible: true, Text: "今日 0/3" },
                $"Commissions overlay uses Close icon, removes top tabs, and shows daily quota (quota='{quotaLbl?.Text}')")) return;
        var shoesDispatchBtn = OverlaysView.FindChild("CommissionDispatchButton_comm_cloth_shoes", owned: false) as Button;
        if (!_ctx.AssertCheck(shoesDispatchBtn is not null && !shoesDispatchBtn.Disabled, "Commission dispatch button ready in Morning")) return;
        int cashBeforeCommArm = Session.State.Cash;
        shoesDispatchBtn!.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(1);
        var shoesArmedBtn = OverlaysView.FindChild("CommissionDispatchButton_comm_cloth_shoes", owned: false) as Button;
        if (!_ctx.AssertCheck(
                shoesArmedBtn?.Text == "确认派发" &&
                Session.State.Cash == cashBeforeCommArm &&
                Session.State.ActiveCommissions.Count == 0,
                $"First commission click arms '确认派发' without spending resources (text='{shoesArmedBtn?.Text}')")) return;
        OverlaysView.Close();
        ShopView.SetActiveOverlay(OverlayMode.None);

        // Click '开门' to open shop into Forenoon.During
        Sfx.ClearRecentPlayed();
        counterTradeBtnEarly.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(2);

        if (!_ctx.AssertCheck(Sfx.RecentPlayed.Contains(SfxId.ShutterOpen), "Clicking '开门' triggers ShutterOpen SFX")) return;
        if (!_ctx.AssertCheck(
                Session.State.Phase == GamePhase.CustomerServe &&
                Session.State.Period == DayPeriod.Forenoon &&
                Session.State.Moment == PhaseMoment.During &&
                Session.State.TodayLedger.CustomersServed == 0 &&
                Session.State.CurrentVisit is not null,
                "Clicking '开门' opens shop into Forenoon.During and serves first customer")) return;
        if (!_ctx.AssertCheck(ShopView.DisplayedTime == "08:30", $"Forenoon.During starts at 08:30 (got {ShopView.DisplayedTime})")) return;
        if (!_ctx.AssertCheck(ShopView.CurrentLightingVeilColor == ShopTheme.ClearVeil, "Forenoon uses ClearVeil")) return;
        if (!_ctx.AssertCheck(ShopClock.FormatTime(DayPeriod.Morning, PhaseMoment.During, 0, 3) == "08:00", "Morning.During clock is 08:00")) return;
        if (!_ctx.AssertCheck(ShopClock.FormatTime(DayPeriod.Afternoon, PhaseMoment.During, 0, 2) == "13:30", "Afternoon.During starts at 13:30")) return;
        if (!_ctx.AssertCheck(ShopClock.FormatTime(DayPeriod.Closing, PhaseMoment.Before, 0, 2) == "17:45", "Closing.Before clock is 17:45")) return;
        if (!_ctx.AssertCheck(ShopClock.FormatTime(DayPeriod.Closing, PhaseMoment.During, 0, 2) == "19:00", "Closing.During clock is 19:00")) return;
        if (!_ctx.AssertCheck(ShopClock.FormatTime(DayPeriod.Night, PhaseMoment.During, 0, 2) == "20:30", "Night.During clock is 20:30")) return;
        if (!_ctx.AssertCheck(ShopTheme.ResolveLightingVeil(DayPeriod.Closing, PhaseMoment.Before) == ShopTheme.DuskVeil, "Closing.Before uses DuskVeil")) return;
        if (!_ctx.AssertCheck(ShopTheme.ResolveLightingVeil(DayPeriod.Night, PhaseMoment.During) == ShopTheme.NightVeil, "Night.During uses NightVeil")) return;
        if (!_ctx.AssertCheck(
                Session.Economy.GetItemCount(Session.State, "radio_parts") >= 1,
                "Initial inventory provides radio_parts without requiring Day 1 father letter")) return;
        if (!_ctx.AssertCheck(
                Session.State.WarehouseWidth == StorageLayout.CabinetColumns &&
                Session.State.WarehouseHeight == StorageLayout.CabinetRowCount &&
                StorageLayout.CabinetRowCount == 5,
                $"Warehouse dimensions align with 6x5 cabinet (got {Session.State.WarehouseWidth}x{Session.State.WarehouseHeight})")) return;

        // Verify Close -> Settlement ('结束一天' on empty night skips 21:30 gate directly to Day 2 Morning '开门')
        Session.State.Period = DayPeriod.Closing;
        Session.State.Moment = PhaseMoment.Before;
        Session.State.Phase = GamePhase.CustomerServe;
        Session.State.CurrentVisit = null;
        Session.LoadState(Session.State);
        await _ctx.WaitFrames(2);
        if (!_ctx.AssertCheck(
                Session.IsAwaitingCloseShop &&
                counterTradeBtnEarly.Text == "打烊" &&
                ShopView.DisplayedTime == "17:45" &&
                ShopView.CurrentLightingVeilColor == ShopTheme.DuskVeil,
                $"Closing.Before pauses awaiting '打烊' at 17:45 DuskVeil (btn='{counterTradeBtnEarly.Text}', time='{ShopView.DisplayedTime}')")) return;

        Sfx.ClearRecentPlayed();
        counterTradeBtnEarly.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(2);
        var settlementBtn = OverlaysView.FindChild("SettlementProceedButton", owned: false) as Button;
        if (!_ctx.AssertCheck(
                Sfx.RecentPlayed.Contains(SfxId.ShutterClose) && Sfx.RecentPlayed.Contains(SfxId.SettlementTally),
                "Clicking '打烊' triggers ShutterClose and SettlementTally SFX")) return;
        if (!_ctx.AssertCheck(
                Session.State.Phase == GamePhase.ClosingSettlement &&
                OverlaysView.IsOpen &&
                OverlaysView.CurrentMode == OverlayMode.Settlement &&
                settlementBtn?.Text == "结束一天",
                $"Clicking '打烊' on empty night opens Settlement with '结束一天' button (got '{settlementBtn?.Text}')")) return;

        Sfx.ClearRecentPlayed();
        settlementBtn!.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(2);
        if (!_ctx.AssertCheck(Sfx.RecentPlayed.Contains(SfxId.DayEnd), "Clicking empty-night Settlement '结束一天' triggers DayEnd SFX")) return;
        if (!_ctx.AssertCheck(
                Session.State.Day == 2 &&
                Session.IsAwaitingOpenShop &&
                Session.State.Phase == GamePhase.MorningBriefing &&
                Session.State.Period == DayPeriod.Morning &&
                Session.State.TodayLedger.CustomersServed == 0 &&
                counterTradeBtnEarly.Text == "开门",
                "Clicking empty-night Settlement '结束一天' skips empty 21:30 gate straight into Day 2 MorningBriefing")) return;
        if (!_ctx.AssertCheck(ShopView.DisplayedTime == "08:00", $"Clock resets to 08:00 on next day morning (got {ShopView.DisplayedTime})")) return;

        Session.LoadState(new GameState { Day = 3, Cash = 180, Phase = GamePhase.MorningBriefing });
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(
                Session.IsAwaitingOpenShop && Session.State.Phase == GamePhase.MorningBriefing && Session.State.CurrentVisit is null,
                "Loading a MorningBriefing save stays paused awaiting '开门'")) return;

        // 2. Verify multi-cell item footprints & deterministic StorageBoard drag, rotation, right-click cancel, and modal block
        SaveService.ClearActiveManualSlot();
        History.Clear();
        Session.StartNewGame(1995);
        Session.OpenShopForToday();
        await _ctx.WaitFrames(2);
        if (!await VerifyStorageDragAndRotationAsync()) return;
        if (!await VerifyItemDetailInspectionAsync()) return;

        // 3. Verify Newspaper/Letters overlays are disabled and PR #11 UI omits removed buttons
        OverlaysView.Open(OverlayMode.Newspaper);
        OverlaysView.Open(OverlayMode.Letters);
        OverlaysView.Open(OverlayMode.PaperAndMail);
        if (!_ctx.AssertCheck(!OverlaysView.IsOpen, "Newspaper and Letters overlays remain disabled")) return;

        if (!_ctx.AssertCheck(
                ShopView.FindChild("PaperMailButton", owned: false) is null &&
                ShopView.FindChild("MorningSaveButton", owned: false) is null &&
                ShopView.FindChild("QuickLogButton", owned: false) is null &&
                ShopView.FindChild("QuickAutoButton", owned: false) is null &&
                ShopView.FindChild("QuickSaveButton", owned: false) is null &&
                ShopView.FindChild("Newspaper", owned: false) is null &&
                ShopView.FindChild("Letters", owned: false) is null,
                "Removed newspaper/mailbox and shortcut buttons are absent from ShopView")) return;

        OverlaysView.Open(OverlayMode.Commissions);
        OverlaysView.Open(OverlayMode.Backlog);
        _ctx.PushMouseClick(new Vector2(640, 360), MouseButton.Right);
        if (!_ctx.AssertCheck(!OverlaysView.IsOpen, "Right-click closes non-Settlement overlay")) return;

        // 4. Verify StoryDialogue right-click HIDE (without removed Auto/Skip), linear Space/click progression, fixed 3-line dialogue window, and 30-min clock step
        if (!_ctx.AssertCheck(!ShopView.IsUiHidden, "UI initially visible")) return;
        _ctx.PushMouseClick(new Vector2(400, 220), MouseButton.Right);
        if (!_ctx.AssertCheck(ShopView.IsUiHidden, "Right-click on StoryDialogue stage hides UI")) return;
        await _ctx.WaitFrames(6);
        if (!_ctx.AssertCheck(Session.ActiveDialogue?.CurrentNode.Id == "start", "Dialogue stays paused while UI is hidden")) return;
        _ctx.PushMouseClick(new Vector2(400, 220), MouseButton.Left);
        if (!_ctx.AssertCheck(!ShopView.IsUiHidden, "Left-click restores hidden UI")) return;
        if (!_ctx.AssertCheck(Session.ActiveDialogue?.CurrentNode.Id == "start", "Restoring hidden UI does not consume click to skip dialogue")) return;

        var fixedDialogueSize = ShopView.DialogueWindowGlobalRect.Size;
        var nodeBeforeSpace = Session.ActiveDialogue?.CurrentNode.Id;
        var exprBeforeSpace = ShopView.CurrentPortraitExpression;
        _ctx.PushKeyPress(Key.Space);
        await _ctx.WaitFrames(1);
        var nodeAfterSpace = Session.ActiveDialogue?.CurrentNode.Id;
        var exprAfterSpace = ShopView.CurrentPortraitExpression;
        if (!_ctx.AssertCheck(
                nodeBeforeSpace == "start" && nodeAfterSpace == "father_words",
                $"Key.Space advances linear dialogue ({nodeBeforeSpace} -> {nodeAfterSpace})")) return;
        if (!_ctx.AssertCheck(
                exprBeforeSpace == "warm" && exprAfterSpace == "smile",
                $"Expression tracks dialogue nodes ({exprBeforeSpace} -> {exprAfterSpace})")) return;
        if (!_ctx.AssertCheck(
                ShopView.IsChoiceOverlayVisible &&
                ShopView.RenderedChoiceCount == 2,
                $"Pure-text choice node renders 2 top-right choices (visible={ShopView.IsChoiceOverlayVisible}, count={ShopView.RenderedChoiceCount})")) return;
        var choiceTexts = ShopView.GetRenderedChoiceTexts();
        if (!_ctx.AssertCheck(
                choiceTexts.Count == 2 &&
                choiceTexts.All(t => !t.StartsWith("1.", StringComparison.Ordinal) && !t.StartsWith("2.", StringComparison.Ordinal)),
                $"Top-right choices omit numeric prefixes (texts='{string.Join(" | ", choiceTexts)}')")) return;
        if (!_ctx.AssertCheck(
                ShopView.ChoiceOverlayGlobalRect.End.Y <= ShopView.DialogueWindowGlobalRect.Position.Y + 1f &&
                ShopView.ChoiceOverlayGlobalRect.End.X <= ShopView.CabinetHeaderGlobalRect.Position.X + 1f &&
                !ShopView.ChoiceOverlayGlobalRect.Intersects(ShopView.TradeFeedGlobalRect),
                $"Top-right choices sit cleanly above dialogue window without overlap (choices={ShopView.ChoiceOverlayGlobalRect}, dlg={ShopView.DialogueWindowGlobalRect})")) return;
        if (!_ctx.AssertCheck(
                counterTradeBtnEarly.Disabled && counterDeclineBtnEarly.Disabled,
                "Counter Trade/Decline buttons are disabled during pure-text choice node")) return;

        // Clicking dialogue box, stage, or pressing Space/Enter must NOT advance past a choice node
        _ctx.PushMouseClick(ShopView.DialogueWindowGlobalRect.GetCenter(), MouseButton.Left);
        _ctx.PushMouseClick(new Vector2(400, 220), MouseButton.Left);
        _ctx.PushKeyPress(Key.Space);
        _ctx.PushKeyPress(Key.Enter);
        await _ctx.WaitFrames(2);
        if (!_ctx.AssertCheck(
                Session.ActiveDialogue?.CurrentNode.Id == "father_words",
                $"Dialogue click and Space/Enter are blocked on choice node (got {Session.ActiveDialogue?.CurrentNode.Id})")) return;

        _ctx.PushMouseClick(new Vector2(400, 220), MouseButton.WheelUp);
        if (!_ctx.AssertCheck(OverlaysView.IsOpen && OverlaysView.CurrentMode == OverlayMode.Backlog, "WheelUp on stage opens Backlog")) return;
        _ctx.PushMouseClick(new Vector2(640, 360), MouseButton.Right);
        if (!_ctx.AssertCheck(!OverlaysView.IsOpen, "Right-click closes Backlog")) return;

        var secondChoiceBtn = ShopView.FindChild("DialogueChoiceButton_1", owned: false) as Button;
        if (!_ctx.AssertCheck(secondChoiceBtn is not null && !secondChoiceBtn.Disabled, "Second pure-text choice button exists and is enabled")) return;
        secondChoiceBtn!.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(2);
        if (!_ctx.AssertCheck(
                Session.ActiveDialogue?.CurrentNode.Id == "reply_skeptic" &&
                !ShopView.IsChoiceOverlayVisible &&
                History.Entries.Any(e => e.Kind == LogEntryKind.Choice),
                $"Clicking second top-right choice selects reply_skeptic and logs Choice (got {Session.ActiveDialogue?.CurrentNode.Id})")) return;
        if (!_ctx.AssertCheck(ShopView.DisplayedTime == "08:30", $"Advancing within dialogue does not advance clock (got {ShopView.DisplayedTime})")) return;
        if (!_ctx.AssertCheck(
                (ShopView.DialogueWindowGlobalRect.Size - fixedDialogueSize).Length() < 1f,
                "Short and long lines keep the fixed three-line dialogue window height")) return;

        _ctx.PushKeyPress(Key.Space);
        await _ctx.WaitFrames(2);
        if (!_ctx.AssertCheck(
                Session.State.TodayLedger.CustomersServed == 1,
                $"Completing first customer increments CustomersServed (got {Session.State.TodayLedger.CustomersServed})")) return;
        if (!_ctx.AssertCheck(ShopView.DisplayedTime == "09:30", $"Completing 1 of 3 forenoon customers advances clock to 09:30 (got {ShopView.DisplayedTime})")) return;

        // 5. Verify Simin pure narration unwrap, top-right choices (commission + 0-cash handoff + deadlock), and story counter trades
        Session.State.DayQuota = 5;
        Session.State.TodayLedger.CustomersServed = 1;
        Session.State.CurrentVisit = new CustomerVisit
        {
            VisitId = "smoke_simin_money",
            QueueSlot = 2,
            CustomerId = "customer_simin",
            Kind = VisitKind.StoryDialogue,
            DialogueId = "sq3_simin_money"
        };
        Session.State.ActiveDialogueNodeId = "banknote";
        Session.LoadState(Session.State);
        await _ctx.WaitFrames(2);
        if (!_ctx.AssertCheck(!ShopView.IsNameplateVisible, "Pure-narration node hides SpeakerNameplate")) return;
        if (!_ctx.AssertCheck(
                History.Entries.Last().Speaker == "旁白" && !History.Entries.Last().Text.Contains('（'),
                "Backlog records pure narration without outer parentheses")) return;

        var counterTradeBtn = (Button)ShopView.FindChild("CounterTradeButton", owned: false);
        var counterDeclineBtn = (Button)ShopView.FindChild("CounterDeclineButton", owned: false);

        // 0-cash physical item handoff (sq3_simin_money::found_it) unifies onto the 3x3 wooden counter ('递出')
        Session.State.WarehouseItems.RemoveAll(w => w.ItemId == "lollipop");
        Session.State.ActiveDialogueNodeId = "found_it";
        Session.LoadState(Session.State);
        await _ctx.WaitFrames(2);
        if (!_ctx.AssertCheck(
                !ShopView.IsChoiceOverlayVisible &&
                ShopView.RenderedChoiceCount == 0 &&
                counterTradeBtn.Text == "递出" &&
                counterTradeBtn.Disabled &&
                !counterDeclineBtn.Disabled,
                $"0-cash handoff unifies onto 3x3 counter with disabled '递出' when out of stock (text='{counterTradeBtn.Text}')")) return;
        _ctx.PushMouseClick(ShopView.DialogueWindowGlobalRect.GetCenter(), MouseButton.Left);
        _ctx.PushKeyPress(Key.Space);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(Session.ActiveDialogue?.CurrentNode.Id == "found_it", "Dialogue click/Space blocked on 0-cash counter handoff")) return;

        Session.Economy.TryAddItemToWarehouse(Session.State, Session.Data, "lollipop", out var lollipopInst);
        Session.LoadState(Session.State);
        await _ctx.WaitFrames(2);
        if (!_ctx.AssertCheck(counterTradeBtn.Disabled, "0-cash handoff remains disabled until lollipop is placed on 3x3 counter")) return;
        ShopView.CounterBoard.Interaction.Layout.TryMove(lollipopInst!.InstanceId, new StoragePlacement { Area = "counter", X = 0, Y = 0 });
        ShopView.Refresh();
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(!counterTradeBtn.Disabled && counterTradeBtn.Text == "递出", "Placing lollipop on 3x3 counter enables '递出' button")) return;
        counterTradeBtn.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(2);
        if (!_ctx.AssertCheck(
                Session.ActiveDialogue?.CurrentNode.Id == "found" &&
                Session.Economy.GetItemCount(Session.State, "lollipop") == 1,
                "Clicking '递出' advances to 'found' before 'reward' consumes lollipop")) return;

        int rewardGuard = 0;
        while (Session.ActiveDialogue is { Choices.Count: 0 } &&
               Session.ActiveDialogue.CurrentNode.Id != "reward" &&
               rewardGuard++ < 30)
        {
            Session.AdvanceDialogue();
        }
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(
                Session.ActiveDialogue?.CurrentNode.Id == "reward" &&
                Session.Economy.GetItemCount(Session.State, "lollipop") == 0,
                "Advancing to 'reward' consumes lollipop")) return;

        // Dialogue commission choice (sq3_simin_shop::hobby) renders in top-right overlay with -¥2 tag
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
        Session.AdvanceDialogue(); // -> hobby choice node with StartCommission("comm_snack_order", fee=2)
        await _ctx.WaitFrames(2);
        var orderChoiceBtn = ShopView.FindChild("DialogueChoiceButton_0", owned: false) as Button;
        if (!_ctx.AssertCheck(
                ShopView.IsChoiceOverlayVisible &&
                ShopView.RenderedChoiceCount == 2 &&
                orderChoiceBtn is { Disabled: false } &&
                counterTradeBtn.Disabled && counterDeclineBtn.Disabled &&
                ShopView.GetRenderedChoiceTexts().Contains("-¥2"),
                $"StartCommission choice renders in top-right overlay with '-¥2' tag (texts='{string.Join(" | ", ShopView.GetRenderedChoiceTexts())}')")) return;
        _ctx.PushMouseClick(ShopView.DialogueWindowGlobalRect.GetCenter(), MouseButton.Left);
        _ctx.PushKeyPress(Key.Space);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(Session.ActiveDialogue?.CurrentNode.Id == "hobby", "Dialogue click/Space blocked on StartCommission choice")) return;
        orderChoiceBtn!.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(2);
        if (!_ctx.AssertCheck(
                Session.State.ActiveCommissions.Any(c => c.RecipeId == "comm_snack_order" && !c.Claimed) &&
                Session.State.Cash == 198,
                "Clicking top-right StartCommission choice dispatches comm_snack_order for -¥2")) return;

        // Deadlock protection: node where ALL choices are unavailable renders disabled choice + enabled fallback in top-right overlay
        Session.Data.Dialogues["smoke_deadlock_guard"] = new DialogueGraphDef
        {
            Id = "smoke_deadlock_guard",
            EntryNodeId = "locked_choices",
            Nodes = new Dictionary<string, DialogueNodeDef>
            {
                ["locked_choices"] = new()
                {
                    Id = "locked_choices",
                    Speaker = "纪叔",
                    PortraitKey = "t1_older",
                    Text = "如果所有选项都不满足条件，也不能卡死。",
                    Choices = new List<DialogueChoiceDef>
                    {
                        new()
                        {
                            Text = "需要天价资金",
                            RequireMinCash = 99999,
                            Actions = new List<DialogueActionDef>
                            {
                                new() { Type = DialogueActionType.AdjustCash, Amount = -99999 }
                            }
                        }
                    }
                }
            }
        };
        Session.State.Phase = GamePhase.CustomerServe;
        Session.State.DayQuota = 5;
        Session.State.TodayLedger.CustomersServed = 1;
        Session.State.CurrentVisit = new CustomerVisit
        {
            VisitId = "smoke_deadlock_visit",
            QueueSlot = 2,
            CustomerId = "customer_oldman",
            Kind = VisitKind.StoryDialogue,
            DialogueId = "smoke_deadlock_guard"
        };
        Session.State.ActiveDialogueNodeId = "locked_choices";
        Session.LoadState(Session.State);
        await _ctx.WaitFrames(2);
        var lockedBtn = ShopView.FindChild("DialogueChoiceButton_0", owned: false) as Button;
        var fallbackBtn = ShopView.FindChild("DialogueChoiceButton_1", owned: false) as Button;
        if (!_ctx.AssertCheck(
                ShopView.IsChoiceOverlayVisible &&
                lockedBtn is { Disabled: true } &&
                fallbackBtn is { Disabled: false } &&
                counterTradeBtn.Disabled && counterDeclineBtn.Disabled,
                "All-unavailable choice node shows disabled item + enabled fallback in top-right overlay")) return;
        _ctx.PushKeyPress(Key.Space);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(Session.ActiveDialogue?.CurrentNode.Id == "locked_choices", "Space does not bypass fallback choice")) return;
        fallbackBtn!.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(2);
        if (!_ctx.AssertCheck(
                Session.State.CurrentVisit?.VisitId != "smoke_deadlock_visit",
                "Clicking fallback choice safely finishes the dialogue visit")) return;

        // Story BuyFromNpc (sq1_day2::n05, Ji Shu vegetables -¥8): offer preview on 3x3 counter, blocked dialogue click, 2-click decline, buy preserves placement
        if (!await VerifyStoryCounterTradesAsync()) return;

        // 6. Verify Counter buy/sell flow, counter retention, Memorial non-counter constraint & end-of-day dog theft
        if (!await VerifyCounterTransactionsAsync()) return;
        if (!await VerifyEndDayCounterDogTheftAsync()) return;

        // 6b. Verify full 32-script + customer/narrative text wrapping @ 20px & 23px + FitDialogueLabelToBox safety valve
        if (!await VerifyDialogueWrappingAndSafetyValveAsync()) return;

        // 6c. Verify full-cabinet 6x5 + 3x3 overflow ('待整理 N') interactive recovery & keepsake protection
        if (!await VerifyStorageOverflowRecoveryAsync()) return;

        // 6d. Verify BgmPlayer true parallel crossfade, rapid-switch zero-ghost, Somber mood & dialogue ducking
        if (!await VerifyBgmPlayerTransitionsAsync()) return;

        // Restore clean Day 1 Forenoon ShopView before modal/save-load/ending/title checks
        SaveService.ClearActiveManualSlot();
        History.Clear();
        Session.StartNewGame(1995);
        Session.OpenShopForToday();
        await _ctx.WaitFrames(2);

        // 7. Verify SettingsView, SaveLoadView (including IconActionButton margin >= 30), EndingView, and TitleView bookmarks
        if (!await VerifyModalsSaveLoadEndingAndTitleAsync()) return;

        // 8. Verify global 1280x720 viewport bounds, zero-overlap layout, torn-paper Backlog, EndingView _lampGlow,
        //    IconActionButton margins, and AGENTS.md zero-explanation UI compliance across all views
        if (!await VerifyViewportBoundsAndUiComplianceAsync()) return;

        GD.Print($"[SmokeTest] PASS! Day={Session.State.Day}, Cash={Session.State.Cash}, Quota={Session.State.DayQuota}, ItemsLoaded={Session.Data.Items.Count}, AssetsLoaded={assetsLoaded}/{assetsExpected}, SfxLoaded={sfxLoaded}/{sfxExpected}, BgmLoaded={bgmLoaded}/{bgmExpected}");
        _ctx.CleanupTempRunSaveDir();
        _ctx.Host.GetTree().Quit(0);
    }

    private async System.Threading.Tasks.Task<bool> VerifyStoryCounterTradesAsync()
    {
        var cabinet = ShopView.CabinetBoard;
        var counter = ShopView.CounterBoard;
        var tradeBtn = (Button)ShopView.FindChild("CounterTradeButton", owned: false);
        var declineBtn = (Button)ShopView.FindChild("CounterDeclineButton", owned: false);

        // A. Story BuyFromNpc: Ji Shu vegetables (-¥8)
        Session.State.Cash = 200;
        Session.State.Phase = GamePhase.CustomerServe;
        Session.State.DayQuota = 5;
        Session.State.TodayLedger.CustomersServed = 1;
        foreach (var kv in Session.State.StoragePlacements.Where(p => p.Value.Area == "counter").ToList())
        {
            var free = cabinet.Interaction.Layout.FindSpace(
                cabinet.Interaction.Layout.Entries.First(e => e.Key == kv.Key), "cabinet");
            if (free is not null) cabinet.Interaction.Layout.TryMove(kv.Key, free);
        }

        void LoadStoryNode(string visitId, string customerId, string dialogueId, string nodeId)
        {
            Session.State.CurrentVisit = new CustomerVisit
            {
                VisitId = visitId,
                QueueSlot = 2,
                CustomerId = customerId,
                Kind = VisitKind.StoryDialogue,
                DialogueId = dialogueId
            };
            Session.State.ActiveDialogueNodeId = nodeId;
            Session.LoadState(Session.State);
        }

        LoadStoryNode("smoke_story_buy_decline", "customer_oldman", "sq1_day2", "n05");
        await _ctx.WaitFrames(2);

        var storyOffer = counter.Interaction.Layout.Entries.FirstOrDefault(e => e.IsOffer && e.ItemId == "vegetables");
        if (!_ctx.AssertCheck(
                !ShopView.IsChoiceOverlayVisible &&
                ShopView.RenderedChoiceCount == 0 &&
                storyOffer is not null &&
                Session.State.StoragePlacements.TryGetValue(storyOffer.Key, out var storyOfferPos) &&
                storyOfferPos.Area == "counter" &&
                storyOfferPos.X is >= 0 and < StorageLayout.CounterColumns &&
                tradeBtn.Text == "交易（-8 元）" && !tradeBtn.Disabled &&
                declineBtn.Text == "拒绝" && !declineBtn.Disabled,
                $"Story BuyFromNpc shows gold offer on 3x3 counter and Trade/Decline buttons (trade='{tradeBtn.Text}')")) return false;

        if (!_ctx.AssertCheck(
                counter._GetDragData(counter.ItemRect(storyOffer!.Key).Position + new Vector2(15, 15)).VariantType == Variant.Type.Nil,
                "Story BuyFromNpc offer preview cannot be dragged")) return false;

        // Issue #15 #3: clicking dialogue box or pressing Space must NOT accept or advance
        int vegBefore = Session.Economy.GetItemCount(Session.State, "vegetables");
        _ctx.PushMouseClick(ShopView.DialogueWindowGlobalRect.GetCenter(), MouseButton.Left);
        _ctx.PushKeyPress(Key.Space);
        await _ctx.WaitFrames(2);
        if (!_ctx.AssertCheck(
                Session.ActiveDialogue?.CurrentNode.Id == "n05" &&
                Session.State.Cash == 200 &&
                Session.Economy.GetItemCount(Session.State, "vegetables") == vegBefore,
                "Dialogue click and Space do not trigger story buy trade")) return false;

        // Two-click confirmation on Decline
        Sfx.ClearRecentPlayed();
        declineBtn.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(
                Sfx.RecentPlayed.Contains(SfxId.UiArm) &&
                declineBtn.Text == "确认拒绝" &&
                Session.ActiveDialogue?.CurrentNode.Id == "n05",
                $"First story decline click arms '确认拒绝' (got '{declineBtn.Text}')")) return false;

        Sfx.ClearRecentPlayed();
        declineBtn.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(2);
        if (!_ctx.AssertCheck(
                Sfx.RecentPlayed.Contains(SfxId.TradeDecline) &&
                Session.ActiveDialogue?.CurrentNode.Id == "n06" &&
                Session.State.Cash == 200 &&
                Session.Economy.GetItemCount(Session.State, "vegetables") == vegBefore &&
                !counter.Interaction.Layout.Entries.Any(e => e.IsOffer),
                "Second story decline click executes decline branch without buying and clears offer preview")) return false;

        // Now accept story buy and verify purchased item stays on 3x3 counter at offer spot (no auto-shelving)
        LoadStoryNode("smoke_story_buy_accept", "customer_oldman", "sq1_day2", "n05");
        await _ctx.WaitFrames(2);
        var acceptOffer = counter.Interaction.Layout.Entries.FirstOrDefault(e => e.IsOffer && e.ItemId == "vegetables");
        var acceptOfferPos = acceptOffer is not null && Session.State.StoragePlacements.TryGetValue(acceptOffer.Key, out var aop)
            ? aop.Copy()
            : null;
        var keysBeforeBuy = cabinet.Interaction.Layout.Entries.Where(e => !e.IsOffer).Select(e => e.Key).ToHashSet(StringComparer.Ordinal);
        Sfx.ClearRecentPlayed();
        tradeBtn.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(2);
        var boughtVeg = cabinet.Interaction.Layout.Entries.FirstOrDefault(e => !e.IsOffer && e.ItemId == "vegetables" && !keysBeforeBuy.Contains(e.Key));
        if (!_ctx.AssertCheck(
                Sfx.RecentPlayed.Contains(SfxId.TradeBuy) &&
                Session.ActiveDialogue?.CurrentNode.Id == "n06" &&
                Session.State.Cash == 192 &&
                Session.Economy.GetItemCount(Session.State, "vegetables") == vegBefore + 1 &&
                boughtVeg is not null &&
                acceptOfferPos is not null &&
                Session.State.StoragePlacements.TryGetValue(boughtVeg.Key, out var boughtPos) &&
                boughtPos.Area == "counter" &&
                boughtPos.X == acceptOfferPos.X &&
                boughtPos.Y == acceptOfferPos.Y &&
                boughtPos.Rotated == acceptOfferPos.Rotated,
                "Story BuyFromNpc deducts ¥8, advances to n06, and keeps acquired vegetables on 3x3 counter")) return false;

        // Player manually puts acquired vegetables away into 6x5 cabinet before the next counter sale test
        var vegCabSpot = cabinet.Interaction.Layout.FindSpace(boughtVeg!, "cabinet");
        if (!_ctx.AssertCheck(vegCabSpot is not null && cabinet.Interaction.Layout.TryMove(boughtVeg!.Key, vegCabSpot),
                "Player can drag story-purchased vegetables from counter into 6x5 cabinet")) return false;
        ShopView.Refresh();
        await _ctx.WaitFrames(1);

        // B. Story SellToNpc single item: Du Ziyin baijiu (+¥22) with 2 bottles (one rotated in cabinet)
        Session.State.WarehouseItems.RemoveAll(w => w.ItemId == "baijiu");
        Session.Economy.TryAddItemToWarehouse(Session.State, Session.Data, "baijiu", out var wine1);
        Session.Economy.TryAddItemToWarehouse(Session.State, Session.Data, "baijiu", out var wine2);
        LoadStoryNode("smoke_story_sell_baijiu", "customer_du_ziyin", "sq2_du_day1", "start");
        await _ctx.WaitFrames(2);

        // Place wine2 rotated in cabinet at an open bottom-right spot
        var wine2Cab = Enumerable.Range(0, StorageLayout.CabinetRowCount).Reverse()
            .SelectMany(y => Enumerable.Range(0, StorageLayout.CabinetColumns - 1).Reverse()
                .Select(x => new StoragePlacement { Area = "cabinet", X = x, Y = y, Rotated = true }))
            .First(p => cabinet.Interaction.Layout.CanPlace(wine2!.InstanceId, p));
        cabinet.Interaction.Layout.TryMove(wine2!.InstanceId, wine2Cab);
        ShopView.Refresh();
        await _ctx.WaitFrames(1);

        if (!_ctx.AssertCheck(
                !ShopView.IsChoiceOverlayVisible &&
                tradeBtn.Text == "交易（+22 元）" && tradeBtn.Disabled &&
                !declineBtn.Disabled,
                $"Story SellToNpc disables Trade button until baijiu is placed on 3x3 counter (text='{tradeBtn.Text}')")) return false;

        _ctx.PushMouseClick(ShopView.DialogueWindowGlobalRect.GetCenter(), MouseButton.Left);
        _ctx.PushKeyPress(Key.Space);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(Session.ActiveDialogue?.CurrentNode.Id == "start", "Dialogue click/Space blocked on story sell choice")) return false;

        counter.Interaction.Layout.TryMove(wine1!.InstanceId, new StoragePlacement { Area = "counter", X = 0, Y = 0 });
        ShopView.Refresh();
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(!tradeBtn.Disabled, "Placing baijiu onto 3x3 counter enables story SellToNpc button")) return false;

        int cashBeforeWine = Session.State.Cash;
        Sfx.ClearRecentPlayed();
        tradeBtn.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(2);
        var keptWinePos = Session.State.StoragePlacements[wine2.InstanceId];
        if (!_ctx.AssertCheck(
                Sfx.RecentPlayed.Contains(SfxId.TradeSell) &&
                Session.ActiveDialogue?.CurrentNode.Id == "staring" &&
                Session.State.Cash == cashBeforeWine + 22 &&
                Session.State.Story.HasFlag("sq2_stage_1") &&
                !Session.State.StoragePlacements.ContainsKey(wine1.InstanceId) &&
                keptWinePos.Area == "cabinet" && keptWinePos.X == wine2Cab.X && keptWinePos.Y == wine2Cab.Y && keptWinePos.Rotated,
                "Story SellToNpc consumes counter baijiu, adds ¥22, advances to staring, and preserves cabinet baijiu")) return false;

        // C. Story SellToNpc multi-item: Du Ziyin novel_book x2 (+¥44) on 3x3 counter
        Session.State.WarehouseItems.RemoveAll(w => w.ItemId == "novel_book");
        Session.Economy.TryAddItemToWarehouse(Session.State, Session.Data, "novel_book", out var nb1);
        Session.Economy.TryAddItemToWarehouse(Session.State, Session.Data, "novel_book", out var nb2);
        LoadStoryNode("smoke_story_sell_books", "customer_du_ziyin", "sq2_du_day5", "retry_order");
        await _ctx.WaitFrames(2);

        if (!_ctx.AssertCheck(tradeBtn.Text == "交易（+44 元）" && tradeBtn.Disabled, "2-book story trade disabled when counter is empty")) return false;
        counter.Interaction.Layout.TryMove(nb1!.InstanceId, new StoragePlacement { Area = "counter", X = 0, Y = 0 });
        ShopView.Refresh();
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(tradeBtn.Disabled, "2-book story trade still disabled with only 1 book on counter")) return false;

        counter.Interaction.Layout.TryMove(nb2!.InstanceId, new StoragePlacement { Area = "counter", X = 1, Y = 0 });
        ShopView.Refresh();
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(!tradeBtn.Disabled, "2-book story trade enables when both books are placed on 3x3 counter")) return false;

        int cashBeforeBooks = Session.State.Cash;
        tradeBtn.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(2);
        return _ctx.AssertCheck(
            Session.ActiveDialogue?.CurrentNode.Id == "recent_life" &&
            Session.State.Cash == cashBeforeBooks + 44 &&
            Session.State.Story.HasFlag("sq2_completed") &&
            Session.Economy.GetItemCount(Session.State, "novel_book") == 0,
            "2-book story trade consumes both counter books, adds ¥44, and advances to recent_life");
    }

    private async System.Threading.Tasks.Task<bool> VerifyStorageDragAndRotationAsync()
    {
        var cabinet = ShopView.CabinetBoard;
        var counter = ShopView.CounterBoard;
        var propsLeft = ShopView.FindChild("CounterPropsLeftArt", owned: false) as TextureRect;
        var propsRight = ShopView.FindChild("CounterPropsRightArt", owned: false) as TextureRect;
        if (!_ctx.AssertCheck(
                propsLeft is { Visible: true, Texture: not null } &&
                propsRight is { Visible: true, Texture: not null } &&
                Mathf.Abs(propsLeft.GetGlobalRect().Size.X - propsRight.GetGlobalRect().Size.X) <= 4f &&
                propsLeft.GetGlobalRect().End.X <= counter.GetGlobalRect().Position.X + 2f &&
                counter.GetGlobalRect().End.X <= propsRight.GetGlobalRect().Position.X + 2f,
                "3x3 CounterStorage is centered between symmetric left and right decorative prop bays")) return false;

        var comicDef = Session.Data.GetItem("comic_book");
        var flashDef = Session.Data.GetItem("flashlight");
        var cubeDef = Session.Data.GetItem("rubiks_cube");
        var bookDef = Session.Data.GetItem("encyclopedia");
        if (!_ctx.AssertCheck(
                comicDef is not null && comicDef.GridWidth == 2 && comicDef.GridHeight == 1 &&
                flashDef is not null && flashDef.GridWidth == 1 && flashDef.GridHeight == 2 &&
                cubeDef is not null && cubeDef.GridWidth == 1 && cubeDef.GridHeight == 1 &&
                bookDef is not null && bookDef.GridWidth == 2 && bookDef.GridHeight == 1,
                $"Item footprints configured accurately (comic_book={comicDef?.GridWidth}x{comicDef?.GridHeight}, flashlight={flashDef?.GridWidth}x{flashDef?.GridHeight}, rubiks_cube={cubeDef?.GridWidth}x{cubeDef?.GridHeight}, encyclopedia={bookDef?.GridWidth}x{bookDef?.GridHeight})")) return false;

        var thermosEntry = cabinet.Interaction.Layout.Entries.FirstOrDefault(e => !e.IsOffer && e.ItemId == "thermos");
        var mugEntry = cabinet.Interaction.Layout.Entries.FirstOrDefault(e => !e.IsOffer && e.ItemId == "enamel_mug");
        if (!_ctx.AssertCheck(thermosEntry is not null && mugEntry is not null, "Initial stock contains thermos and enamel_mug entries")) return false;

        string key = thermosEntry!.Key;
        string mugKey = mugEntry!.Key;
        int thermosCountBefore = Session.Economy.GetItemCount(Session.State, "thermos");
        var mugBefore = Session.State.StoragePlacements[mugKey].Copy();

        // Hover tooltip check without OS cursor dependency
        int thermosSellPrice = Session.Data.GetItem("thermos")!.SellPrice;
        cabinet.SimulateHoverAt(cabinet.ItemRect(key).GetCenter());
        if (!_ctx.AssertCheck(
                cabinet.TooltipText == $"铁皮暖水瓶（预估售价：{thermosSellPrice} 元）",
                $"Thermos hover tooltip matches expected text (got '{cabinet.TooltipText}')")) return false;

        // Start dragging thermos and verify right-click cancels drag WITHOUT hiding ShopView UI
        var grabPoint = cabinet.ItemRect(key).Position + new Vector2(20, 20);
        if (!_ctx.AssertCheck(cabinet.SimulateBeginDragAt(grabPoint), "SimulateBeginDragAt starts thermos drag")) return false;
        var counterTargetLocal = counter.GridRect.Position + new Vector2(1.4f, 1.4f) * counter.CellSize;
        counter.SimulateHoverAt(counterTargetLocal);
        _ctx.PushMouseClick(new Vector2(400, 220), MouseButton.Right);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(
                counter.Interaction.DragKey is null && !ShopView.IsUiHidden,
                "Right-click during active storage drag cancels drag without hiding ShopView UI")) return false;

        // Begin drag again, verify modal blocks R key, then rotate and drop onto counter (1, 1)
        if (!_ctx.AssertCheck(cabinet.SimulateBeginDragAt(grabPoint), "Restart thermos drag")) return false;
        counter.SimulateHoverAt(counterTargetLocal);

        OverlaysView.Open(OverlayMode.Commissions);
        await _ctx.WaitFrames(1);
        bool rotBeforeBlockedR = counter.Interaction.Rotated;
        _ctx.PushKeyPress(Key.R);
        if (!_ctx.AssertCheck(
                counter.Interaction.Rotated == rotBeforeBlockedR,
                "StorageBoard._Input ignores Key.R when modal overlay is blocking")) return false;
        OverlaysView.Close();
        ShopView.SetActiveOverlay(OverlayMode.None);

        // Re-initiate drag cleanly after modal close (since SetActiveOverlay cancels active drag)
        Sfx.ClearRecentPlayed();
        if (!_ctx.AssertCheck(cabinet.SimulateBeginDragAt(grabPoint), "Start thermos drag after modal close")) return false;
        counter.SimulateHoverAt(counterTargetLocal);
        _ctx.PushKeyPress(Key.R);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(counter.Interaction.Rotated, "Key.R rotates active dragged item")) return false;
        if (!_ctx.AssertCheck(counter.SimulateDropAt(counterTargetLocal), "Drop rotated thermos onto counter (1,1)")) return false;
        if (!_ctx.AssertCheck(
                Sfx.RecentPlayed.Contains(SfxId.ItemPick) &&
                Sfx.RecentPlayed.Contains(SfxId.ItemRotate) &&
                Sfx.RecentPlayed.Contains(SfxId.ItemPlace),
                "Storage drag, rotate, and valid drop trigger ItemPick/ItemRotate/ItemPlace SFX")) return false;

        var moved = Session.State.StoragePlacements[key];
        if (!_ctx.AssertCheck(
                moved.Area == "counter" && moved.X == 1 && moved.Y == 1 && moved.Rotated,
                $"Thermos transferred and rotated to counter 1,1 (got {moved.Area} {moved.X},{moved.Y} rotated={moved.Rotated})")) return false;
        if (!_ctx.AssertCheck(
                Session.Economy.GetItemCount(Session.State, "thermos") == thermosCountBefore,
                "Storage transfer preserves economic inventory count")) return false;

        // Dropping mug onto occupied counter (4, 1) must reject and preserve original cabinet coordinates
        var mugGrab = cabinet.ItemRect(mugKey).Position + new Vector2(20, 20);
        if (!_ctx.AssertCheck(cabinet.SimulateBeginDragAt(mugGrab), "Start enamel_mug drag")) return false;
        counter.SimulateHoverAt(counterTargetLocal);
        Sfx.ClearRecentPlayed();
        bool occupiedAccepted = counter.SimulateDropAt(counterTargetLocal);
        if (!_ctx.AssertCheck(Sfx.RecentPlayed.Contains(SfxId.UiInvalid), "Invalid storage drop triggers UiInvalid SFX")) return false;
        var mugAfter = Session.State.StoragePlacements[mugKey];
        if (!_ctx.AssertCheck(
                !occupiedAccepted &&
                mugAfter.Area == mugBefore.Area && mugAfter.X == mugBefore.X && mugAfter.Y == mugBefore.Y,
                "Dropping onto occupied cells restores original position")) return false;

        // Return thermos from counter back to free cabinet slot and un-rotate
        var returnGrab = counter.ItemRect(key).Position + new Vector2(20, 20);
        if (!_ctx.AssertCheck(counter.SimulateBeginDragAt(returnGrab), "Start return drag from counter")) return false;
        var freeReturn = Enumerable.Range(0, StorageLayout.CabinetRowCount)
            .SelectMany(y => Enumerable.Range(0, StorageLayout.CabinetColumns - 1).Select(x => new StoragePlacement { Area = "cabinet", X = x, Y = y, Rotated = false }))
            .First(p => cabinet.Interaction.Layout.CanPlace(key, p));
        var returnLocal = cabinet.GridRect.Position + new Vector2(freeReturn.X + 0.4f, freeReturn.Y + 0.4f) * cabinet.CellSize;
        cabinet.SimulateHoverAt(returnLocal);
        _ctx.PushKeyPress(Key.R);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(cabinet.SimulateDropAt(returnLocal), "Return thermos to cabinet")) return false;
        return _ctx.AssertCheck(
            Session.State.StoragePlacements[key].Area == "cabinet" && !Session.State.StoragePlacements[key].Rotated,
            "Thermos returned to cabinet unrotated");
    }

    private async System.Threading.Tasks.Task<bool> VerifyItemDetailInspectionAsync()
    {
        var cabinet = ShopView.CabinetBoard;
        var card = ShopView.ItemDetailCard;

        var clothEntry = cabinet.Interaction.Layout.Entries.FirstOrDefault(e => !e.IsOffer && e.ItemId == "cloth_bundle");
        var thermosEntry = cabinet.Interaction.Layout.Entries.FirstOrDefault(e => !e.IsOffer && e.ItemId == "thermos");
        if (!_ctx.AssertCheck(clothEntry is not null && thermosEntry is not null, "Cabinet contains cloth_bundle and thermos for detail inspection")) return false;

        string clothKey = clothEntry!.Key;
        string thermosKey = thermosEntry!.Key;
        string? dialogueNodeBefore = Session.ActiveDialogue?.CurrentNode.Id;

        // 1. Left-click cabinet item with commission output -> opens torn-paper card outside cabinet
        Sfx.ClearRecentPlayed();
        var clothGlobalRect = new Rect2(cabinet.GetGlobalRect().Position + cabinet.ItemRect(clothKey).Position, cabinet.ItemRect(clothKey).Size);
        var clothGlobalCenter = clothGlobalRect.GetCenter();
        _ctx.PushMouseClick(clothGlobalCenter, MouseButton.Left);
        await _ctx.WaitFrames(2);

        var clothDef = Session.Data.GetItem("cloth_bundle")!;
        var thermosDef = Session.Data.GetItem("thermos")!;
        if (!_ctx.AssertCheck(
                ShopView.IsItemDetailOpen &&
                ShopView.InspectedItemId == "cloth_bundle" &&
                cabinet.Interaction.InspectedKey == clothKey &&
                Sfx.RecentPlayed.Contains(SfxId.Paper) &&
                card.DisplayedName == "粗布与麻线卷" &&
                card.DisplayedCategory == "原料配件" &&
                card.IsPriceSectionVisible &&
                card.DisplayedBuyPrice == $"¥{clothDef.BuyPrice}" &&
                card.DisplayedSellPrice == $"¥{clothDef.SellPrice}" &&
                card.DisplayedCommission.Contains("千层底手工布鞋", StringComparison.Ordinal) &&
                !string.IsNullOrWhiteSpace(card.DisplayedDescription) &&
                Session.ActiveDialogue?.CurrentNode.Id == dialogueNodeBefore,
                $"Left-clicking cloth_bundle opens ItemDetailCard with buy/sell/desc/commission (open={ShopView.IsItemDetailOpen}, name='{card.DisplayedName}', comm='{card.DisplayedCommission}')")) return false;

        // Verify no margin ("差价") label is rendered inside the card
        var cardLabels = new List<string>();
        void CollectCardTexts(Node n)
        {
            if (n is Label l && !string.IsNullOrEmpty(l.Text)) cardLabels.Add(l.Text);
            for (int i = 0; i < n.GetChildCount(); i++) CollectCardTexts(n.GetChild(i));
        }
        CollectCardTexts(card);
        if (!_ctx.AssertCheck(!cardLabels.Any(t => t.Contains("差价", StringComparison.Ordinal)), $"ItemDetailCard omits margin label (labels='{string.Join(" | ", cardLabels)}')")) return false;

        // Hover tooltip suppressed for currently inspected item to avoid overlapping double paper
        cabinet.SimulateHoverAt(cabinet.ItemRect(clothKey).GetCenter());
        if (!_ctx.AssertCheck(string.IsNullOrEmpty(cabinet.TooltipText), $"Hover tooltip suppressed for inspected item (got '{cabinet.TooltipText}')")) return false;

        var cardRect = ShopView.ItemDetailGlobalRect;
        var viewportSize = ShopView.GetViewportRect().Size;
        if (!_ctx.AssertCheck(
                cardRect.Position.X >= 0f &&
                cardRect.Position.Y >= 0f &&
                cardRect.End.X <= clothGlobalRect.Position.X + 1f &&
                !cardRect.Intersects(clothGlobalRect) &&
                MathF.Abs(cardRect.Position.Y - clothGlobalRect.Position.Y) <= 2f &&
                cardRect.End.Y <= viewportSize.Y,
                $"Cabinet ItemDetailCard positioned left of item and top-aligned (card={cardRect}, item={clothGlobalRect})")) return false;

        // 2. Directly left-click another item -> seamlessly switches without closing first
        Sfx.ClearRecentPlayed();
        var thermosGlobalCenter = cabinet.GetGlobalRect().Position + cabinet.ItemRect(thermosKey).GetCenter();
        _ctx.PushMouseClick(thermosGlobalCenter, MouseButton.Left);
        await _ctx.WaitFrames(2);
        if (!_ctx.AssertCheck(
                ShopView.IsItemDetailOpen &&
                ShopView.InspectedItemId == "thermos" &&
                Sfx.RecentPlayed.Contains(SfxId.UiClick) &&
                card.DisplayedName == "铁皮暖水瓶" &&
                card.DisplayedBuyPrice == $"¥{thermosDef.BuyPrice}" &&
                card.DisplayedSellPrice == $"¥{thermosDef.SellPrice}" &&
                string.IsNullOrEmpty(card.DisplayedCommission),
                $"Clicking thermos switches ItemDetailCard seamlessly (item='{ShopView.InspectedItemId}', name='{card.DisplayedName}')")) return false;

        // 3. Re-clicking the same item toggles detail card closed
        _ctx.PushMouseClick(thermosGlobalCenter, MouseButton.Left);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(
                !ShopView.IsItemDetailOpen && cabinet.Interaction.InspectedKey is null,
                "Clicking the same item again toggles ItemDetailCard closed")) return false;

        // 4. Esc, Right-click, dialogue Left-click, and Space close ItemDetailCard without triggering Settings/HideUI/Advance
        _ctx.PushMouseClick(thermosGlobalCenter, MouseButton.Left);
        await _ctx.WaitFrames(1);
        _ctx.PushKeyPress(Key.Escape);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(!ShopView.IsItemDetailOpen && !SettingsView.IsOpen, "Esc closes ItemDetailCard without opening Settings")) return false;

        _ctx.PushMouseClick(thermosGlobalCenter, MouseButton.Left);
        await _ctx.WaitFrames(1);
        _ctx.PushMouseClick(new Vector2(400, 220), MouseButton.Right);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(!ShopView.IsItemDetailOpen && !ShopView.IsUiHidden, "Right-click closes ItemDetailCard without hiding ShopView UI")) return false;

        _ctx.PushMouseClick(thermosGlobalCenter, MouseButton.Left);
        await _ctx.WaitFrames(1);
        _ctx.PushMouseClick(ShopView.DialogueWindowGlobalRect.GetCenter(), MouseButton.Left);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(
                !ShopView.IsItemDetailOpen && Session.ActiveDialogue?.CurrentNode.Id == dialogueNodeBefore,
                "Left-clicking dialogue box dismisses ItemDetailCard without advancing dialogue")) return false;

        _ctx.PushMouseClick(thermosGlobalCenter, MouseButton.Left);
        await _ctx.WaitFrames(1);
        _ctx.PushKeyPress(Key.Space);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(
                !ShopView.IsItemDetailOpen && Session.ActiveDialogue?.CurrentNode.Id == dialogueNodeBefore,
                "Pressing Space dismisses ItemDetailCard without advancing dialogue")) return false;

        // 5. Starting a drag auto-dismisses open ItemDetailCard
        _ctx.PushMouseClick(thermosGlobalCenter, MouseButton.Left);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(cabinet.SimulateBeginDragAt(cabinet.ItemRect(thermosKey).GetCenter()), "Begin drag while ItemDetailCard open")) return false;
        if (!_ctx.AssertCheck(!ShopView.IsItemDetailOpen && cabinet.Interaction.DragKey == thermosKey, "Starting item drag auto-dismisses ItemDetailCard")) return false;
        cabinet.Interaction.Cancel();
        await _ctx.WaitFrames(1);

        // 6. Close button & opening modal overlay dismiss ItemDetailCard
        _ctx.PushMouseClick(thermosGlobalCenter, MouseButton.Left);
        await _ctx.WaitFrames(1);
        var closeBtn = card.FindChild("ItemDetailCloseButton", owned: false) as Button;
        if (!_ctx.AssertCheck(closeBtn is not null, "ItemDetailCloseButton exists")) return false;
        closeBtn!.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(!ShopView.IsItemDetailOpen, "Clicking close button dismisses ItemDetailCard")) return false;

        _ctx.PushMouseClick(thermosGlobalCenter, MouseButton.Left);
        await _ctx.WaitFrames(1);
        OverlaysView.Open(OverlayMode.Commissions);
        ShopView.SetActiveOverlay(OverlayMode.Commissions);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(!ShopView.IsItemDetailOpen, "Opening overlay auto-dismisses ItemDetailCard")) return false;
        OverlaysView.Close();
        ShopView.SetActiveOverlay(OverlayMode.None);
        await _ctx.WaitFrames(1);

        // 7. Clicking an empty cabinet cell dismisses ItemDetailCard
        var emptyCell = Enumerable.Range(0, StorageLayout.CabinetRowCount)
            .SelectMany(y => Enumerable.Range(0, StorageLayout.CabinetColumns).Select(x => new Vector2I(x, y)))
            .FirstOrDefault(cell =>
            {
                var p = cabinet.GridRect.Position + (new Vector2(cell.X, cell.Y) + Vector2.One * 0.5f) * cabinet.CellSize;
                return !cabinet.Interaction.Layout.Entries.Any(e =>
                    Session.State.StoragePlacements.TryGetValue(e.Key, out var sp) &&
                    sp.Area == "cabinet" &&
                    cabinet.ItemRect(e.Key).HasPoint(p));
            });
        _ctx.PushMouseClick(thermosGlobalCenter, MouseButton.Left);
        await _ctx.WaitFrames(1);
        var emptyGlobal = cabinet.GetGlobalRect().Position + cabinet.GridRect.Position + (new Vector2(emptyCell.X, emptyCell.Y) + Vector2.One * 0.5f) * cabinet.CellSize;
        _ctx.PushMouseClick(emptyGlobal, MouseButton.Left);
        await _ctx.WaitFrames(1);
        return _ctx.AssertCheck(!ShopView.IsItemDetailOpen, "Clicking empty cabinet wood dismisses ItemDetailCard");
    }

    private async System.Threading.Tasks.Task<bool> VerifyCounterTransactionsAsync()
    {
        var cabinet = ShopView.CabinetBoard;
        var counter = ShopView.CounterBoard;
        var tradeBtn = (Button)ShopView.FindChild("CounterTradeButton", owned: false);
        var declineBtn = (Button)ShopView.FindChild("CounterDeclineButton", owned: false);

        if (!_ctx.AssertCheck(
                tradeBtn.GetGlobalRect().End.Y <= declineBtn.GetGlobalRect().Position.Y + 1f,
                "CounterTradeButton is stacked above CounterDeclineButton")) return false;

        // Visit A: Customer offers milk_candy -> unpurchased offer is non-draggable, purchasing preserves counter placement
        Session.State.Cash = 200;
        Session.State.Phase = GamePhase.CustomerServe;
        Session.State.DayQuota = 5;
        Session.State.TodayLedger.CustomersServed = 0;
        Session.State.CurrentVisit = new CustomerVisit
        {
            VisitId = "smoke_offer_candy",
            QueueSlot = 1,
            CustomerId = "npc_male_001",
            Kind = VisitKind.TradeSellToShop,
            OfferItemId = "milk_candy"
        };
        Session.LoadState(Session.State);
        await _ctx.WaitFrames(2);

        // Right-click during Trade must NOT hide ShopView UI
        _ctx.PushMouseClick(new Vector2(400, 220), MouseButton.Right);
        if (!_ctx.AssertCheck(!ShopView.IsUiHidden, "Right-click during Trade does not hide UI")) return false;

        var offered = counter.Interaction.Layout.Entries.FirstOrDefault(e => e.IsOffer);
        if (!_ctx.AssertCheck(offered is not null, "Customer offer entry appears on counter")) return false;
        var offeredPos = Session.State.StoragePlacements[offered!.Key].Copy();
        if (!_ctx.AssertCheck(
                counter._GetDragData(counter.ItemRect(offered.Key).Position + new Vector2(15, 15)).VariantType == Variant.Type.Nil,
                "Unpurchased offer item cannot be dragged")) return false;

        // Left-clicking an unpurchased counter offer opens ItemDetailCard beside the item (right side) with '客售' tag,
        // and clicking the same offer again toggles it closed
        var offerLocalRect = counter.ItemRect(offered.Key);
        var offerGlobalRect = new Rect2(counter.GetGlobalRect().Position + offerLocalRect.Position, offerLocalRect.Size);
        var offerGlobalCenter = offerGlobalRect.GetCenter();
        _ctx.PushMouseClick(offerGlobalCenter, MouseButton.Left);
        await _ctx.WaitFrames(2);
        var candyDef = Session.Data.GetItem("milk_candy")!;
        var offerCard = ShopView.ItemDetailCard;
        if (!_ctx.AssertCheck(
                ShopView.IsItemDetailOpen &&
                ShopView.InspectedItemId == "milk_candy" &&
                offerCard.DisplayedStatusTag == "客售" &&
                offerCard.DisplayedBuyPrice == $"¥{candyDef.BuyPrice}" &&
                offerCard.DisplayedSellPrice == $"¥{candyDef.SellPrice}" &&
                ShopView.ItemDetailGlobalRect.Position.X >= offerGlobalRect.End.X - 1f &&
                !ShopView.ItemDetailGlobalRect.Intersects(offerGlobalRect),
                $"Left-clicking counter offer shows detail card right beside item (open={ShopView.IsItemDetailOpen}, tag='{offerCard.DisplayedStatusTag}', card={ShopView.ItemDetailGlobalRect}, item={offerGlobalRect})")) return false;

        _ctx.PushMouseClick(offerGlobalCenter, MouseButton.Left);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(!ShopView.IsItemDetailOpen, "Clicking open counter offer item a second time closes ItemDetailCard")) return false;

        // Reopen before buying to verify buy auto-closes detail card
        _ctx.PushMouseClick(offerGlobalCenter, MouseButton.Left);
        await _ctx.WaitFrames(1);

        int candyBefore = Session.Economy.GetItemCount(Session.State, "milk_candy");
        int candyBuyPrice = Session.Data.GetItem("milk_candy")!.BuyPrice;
        var keysBeforeBuy = counter.Interaction.Layout.Entries.Where(e => !e.IsOffer).Select(e => e.Key).ToHashSet(StringComparer.Ordinal);
        Sfx.ClearRecentPlayed();
        tradeBtn.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(2);

        if (!_ctx.AssertCheck(!ShopView.IsItemDetailOpen, "Completing counter buy auto-closes offer ItemDetailCard")) return false;

        if (!_ctx.AssertCheck(
                Sfx.RecentPlayed.Contains(SfxId.TradeBuy) && !Sfx.RecentPlayed.Contains(SfxId.DoorLeave),
                "Buying customer item triggers TradeBuy SFX and stays for post-trade dialogue")) return false;
        var buyFarewellLine = Session.State.CurrentVisit?.CurrentPostTradeLine;
        var buyFeedTexts = ShopView.GetVisibleTradeFeedTexts();
        if (!_ctx.AssertCheck(
                Session.IsInPostTradeDialogue &&
                !string.IsNullOrWhiteSpace(buyFarewellLine) &&
                ShopView.DialogueLabel.Text == ShopTheme.QuoteSpeech(buyFarewellLine!) &&
                !tradeBtn.Disabled &&
                tradeBtn.Text == (Session.State.CurrentVisit!.HasMorePostTradeLines ? "继续" : "送客") &&
                declineBtn.Disabled,
                $"Buying customer item displays post-trade small talk in AVG dialogue box (btn='{tradeBtn.Text}', dlg='{ShopView.DialogueLabel.Text}')")) return false;
        if (!_ctx.AssertCheck(
                ShopView.VisibleTradeFeedCount >= 1 &&
                buyFeedTexts.Any(t => t.Contains($"收购了「{candyDef.Name}」", StringComparison.Ordinal)) &&
                !buyFeedTexts.Any(t => t.Contains(buyFarewellLine!, StringComparison.Ordinal)) &&
                !ShopView.TradeFeedGlobalRect.Intersects(ShopView.CabinetHeaderGlobalRect),
                $"Trade feed keeps purchase record without post-trade small talk (feed='{string.Join(" | ", buyFeedTexts)}')")) return false;
        if (!_ctx.AssertCheck(
                ShopView.LastCashDeltaText == ShopTheme.FormatSignedMoney(-candyBuyPrice),
                $"Buying candy emits cash delta popup '{ShopTheme.FormatSignedMoney(-candyBuyPrice)}' (got '{ShopView.LastCashDeltaText}')")) return false;

        // Verify WheelUp opens Backlog with recorded trade logs during post-trade dialogue
        _ctx.PushMouseClick(new Vector2(400, 220), MouseButton.WheelUp);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(
                OverlaysView.IsOpen && OverlaysView.CurrentMode == OverlayMode.Backlog && History.Entries.Any(e => e.Kind == LogEntryKind.Trade),
                "WheelUp on stage during ordinary trade opens Backlog with recorded trade logs")) return false;
        OverlaysView.Close();
        ShopView.SetActiveOverlay(OverlayMode.None);
        await _ctx.WaitFrames(1);

        var acquiredCandy = cabinet.Interaction.Layout.Entries.FirstOrDefault(e => !e.IsOffer && e.ItemId == "milk_candy" && !keysBeforeBuy.Contains(e.Key));
        if (!_ctx.AssertCheck(
                Session.Economy.GetItemCount(Session.State, "milk_candy") == candyBefore + 1 &&
                acquiredCandy is not null &&
                Session.State.StoragePlacements.TryGetValue(acquiredCandy.Key, out var candyPlaced) &&
                candyPlaced.Area == "counter" &&
                candyPlaced.X == offeredPos.X &&
                candyPlaced.Y == offeredPos.Y &&
                candyPlaced.Rotated == offeredPos.Rotated,
                "Buying customer item keeps it on 3x3 counter at offer spot without auto-shelving")) return false;

        // Advance through post-trade farewell in dialogue box via Space until customer departs
        Sfx.ClearRecentPlayed();
        int buyFarewellGuard = 0;
        while (Session.IsInPostTradeDialogue && buyFarewellGuard++ < 6)
        {
            _ctx.PushKeyPress(Key.Space);
            await _ctx.WaitFrames(1);
        }
        if (!_ctx.AssertCheck(
                !Session.IsInPostTradeDialogue &&
                Sfx.RecentPlayed.Contains(SfxId.DoorLeave) &&
                Session.State.TodayLedger.CustomersServed == 1,
                "Advancing post-trade dialogue plays DoorLeave SFX and completes Visit A")) return false;

        // Verify clicking FloatingCash does not open removed Ledger page
        var cashPlaque = ShopView.FindChild("FloatingCash", owned: false) as Control;
        if (!_ctx.AssertCheck(cashPlaque is not null, "FloatingCash plaque exists")) return false;
        _ctx.PushMouseClick(cashPlaque!.GetGlobalRect().GetCenter(), MouseButton.Left);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(!OverlaysView.IsOpen, "Clicking FloatingCash does not open removed Ledger overlay")) return false;

        // Player manually puts acquired milk_candy into 6x5 cabinet so subsequent counter sale starts clean
        var candyCabSpot = cabinet.Interaction.Layout.FindSpace(acquiredCandy!, "cabinet");
        if (!_ctx.AssertCheck(candyCabSpot is not null && cabinet.Interaction.Layout.TryMove(acquiredCandy!.Key, candyCabSpot),
                "Player can drag bought milk_candy from counter into 6x5 cabinet")) return false;
        ShopView.Refresh();
        await _ctx.WaitFrames(1);

        // Visit B: Verify Decline two-click confirmation for seller (arms '确认拒绝', second click enters decline farewell in dialogue box)
        Session.State.Period = DayPeriod.Forenoon;
        Session.State.Moment = PhaseMoment.During;
        Session.State.TodayLedger.CustomersServed = 1;
        Session.State.ForenoonServed = 1;
        Session.State.CurrentVisit = new CustomerVisit
        {
            VisitId = "smoke_decline_confirm",
            QueueSlot = 2,
            CustomerId = "npc_male_002",
            Kind = VisitKind.TradeSellToShop,
            OfferItemId = "enamel_mug"
        };
        Session.LoadState(Session.State);
        await _ctx.WaitFrames(2);

        Sfx.ClearRecentPlayed();
        declineBtn.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(Sfx.RecentPlayed.Contains(SfxId.UiArm), "First decline click triggers UiArm SFX")) return false;
        if (!_ctx.AssertCheck(
                declineBtn.Text == "确认拒绝" &&
                !Session.IsInPostTradeDialogue &&
                Session.State.CurrentVisit?.VisitId == "smoke_decline_confirm",
                $"First decline click arms '确认拒绝' without dismissing customer (got '{declineBtn.Text}')")) return false;

        Sfx.ClearRecentPlayed();
        declineBtn.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(2);
        var declineFarewellLine = Session.State.CurrentVisit?.CurrentPostTradeLine;
        var declineFeedTexts = ShopView.GetVisibleTradeFeedTexts();
        if (!_ctx.AssertCheck(
                Sfx.RecentPlayed.Contains(SfxId.TradeDecline) && !Sfx.RecentPlayed.Contains(SfxId.DoorLeave),
                "Second decline click triggers TradeDecline SFX and enters post-trade dialogue")) return false;
        if (!_ctx.AssertCheck(
                Session.IsInPostTradeDialogue &&
                Session.State.CurrentVisit?.TradeOutcome == TradeVisitOutcome.DeclinedSellToShop &&
                !string.IsNullOrWhiteSpace(declineFarewellLine) &&
                ShopView.DialogueLabel.Text == ShopTheme.QuoteSpeech(declineFarewellLine!) &&
                declineFeedTexts.Any(t => t.Contains("婉拒了阿强", StringComparison.Ordinal)) &&
                !declineFeedTexts.Any(t => t.Contains(declineFarewellLine!, StringComparison.Ordinal)),
                $"Second decline click shows farewell in dialogue box while keeping decline record in trade feed (dlg='{ShopView.DialogueLabel.Text}', feed='{string.Join(" | ", declineFeedTexts)}')")) return false;
        Sfx.ClearRecentPlayed();
        int declineGuard = 0;
        while (Session.IsInPostTradeDialogue && declineGuard++ < 6)
        {
            tradeBtn.EmitSignal(BaseButton.SignalName.Pressed);
            await _ctx.WaitFrames(1);
        }
        if (!_ctx.AssertCheck(
                !Session.IsInPostTradeDialogue &&
                Sfx.RecentPlayed.Contains(SfxId.DoorLeave) &&
                Session.State.CurrentVisit?.VisitId != "smoke_decline_confirm",
                "Completing decline farewell plays DoorLeave SFX and advances Visit B")) return false;

        // Visit B2: Out-of-stock ordinary buyer declines in 1 click without redundant arming, showing farewell in dialogue box
        Session.State.WarehouseItems.RemoveAll(w => w.ItemId == "stamp_album");
        Session.State.Period = DayPeriod.Forenoon;
        Session.State.Moment = PhaseMoment.During;
        Session.State.TodayLedger.CustomersServed = 1;
        Session.State.ForenoonServed = 1;
        Session.State.CurrentVisit = new CustomerVisit
        {
            VisitId = "smoke_oos_buyer_decline",
            QueueSlot = 2,
            CustomerId = "npc_female_002",
            Kind = VisitKind.TradeBuyFromShop,
            RequestItemId = "stamp_album"
        };
        Session.LoadState(Session.State);
        await _ctx.WaitFrames(2);

        Sfx.ClearRecentPlayed();
        declineBtn.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(2);
        var oosFarewellLine = Session.State.CurrentVisit?.CurrentPostTradeLine;
        var oosFeedTexts = ShopView.GetVisibleTradeFeedTexts();
        if (!_ctx.AssertCheck(
                !Sfx.RecentPlayed.Contains(SfxId.UiArm) &&
                Sfx.RecentPlayed.Contains(SfxId.TradeDecline) &&
                !Sfx.RecentPlayed.Contains(SfxId.DoorLeave) &&
                Session.IsInPostTradeDialogue &&
                Session.State.CurrentVisit?.TradeOutcome == TradeVisitOutcome.DeclinedBuyFromShop &&
                !string.IsNullOrWhiteSpace(oosFarewellLine) &&
                ShopView.DialogueLabel.Text == ShopTheme.QuoteSpeech(oosFarewellLine!) &&
                !oosFeedTexts.Any(t => t.Contains(oosFarewellLine!, StringComparison.Ordinal)),
                "Out-of-stock ordinary buyer declines in 1 click without arming and shows farewell in dialogue box")) return false;
        Sfx.ClearRecentPlayed();
        int oosGuard = 0;
        while (Session.IsInPostTradeDialogue && oosGuard++ < 6)
        {
            tradeBtn.EmitSignal(BaseButton.SignalName.Pressed);
            await _ctx.WaitFrames(1);
        }
        if (!_ctx.AssertCheck(
                !Session.IsInPostTradeDialogue &&
                Sfx.RecentPlayed.Contains(SfxId.DoorLeave) &&
                Session.State.CurrentVisit?.VisitId != "smoke_oos_buyer_decline",
                "Completing out-of-stock decline farewell plays DoorLeave SFX and advances Visit B2")) return false;

        // Visit C: Customer requests thermos -> move thermos to counter -> sell succeeds, adds sell price, enters farewell in dialogue box
        Session.State.Period = DayPeriod.Forenoon;
        Session.State.Moment = PhaseMoment.During;
        Session.State.TodayLedger.CustomersServed = 1;
        Session.State.ForenoonServed = 1;
        Session.State.CurrentVisit = new CustomerVisit
        {
            VisitId = "smoke_buy_thermos",
            QueueSlot = 2,
            CustomerId = "npc_female_001",
            Kind = VisitKind.TradeBuyFromShop,
            RequestItemId = "thermos"
        };
        Session.LoadState(Session.State);
        await _ctx.WaitFrames(2);

        if (!_ctx.AssertCheck(tradeBtn.Disabled, "CounterTradeButton disabled while counter has no matching item")) return false;
        var thermosEntry = cabinet.Interaction.Layout.Entries.First(e => !e.IsOffer && e.ItemId == "thermos");

        // Left-clicking requested thermos shows '客求' tag; clicking memorial keepsake hides price section
        var thermosReqCenter = cabinet.GetGlobalRect().Position + cabinet.ItemRect(thermosEntry.Key).GetCenter();
        _ctx.PushMouseClick(thermosReqCenter, MouseButton.Left);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(
                ShopView.IsItemDetailOpen && ShopView.ItemDetailCard.DisplayedStatusTag == "客求",
                $"Left-clicking requested item shows '客求' status (got '{ShopView.ItemDetailCard.DisplayedStatusTag}')")) return false;

        Session.Economy.AddMemorial(Session.State, "memorial_snow_globe");
        ShopView.Refresh();
        await _ctx.WaitFrames(1);
        var snowGlobeEntry = counter.Interaction.Layout.Entries.FirstOrDefault(e => e.ItemId == "memorial_snow_globe");
        if (!_ctx.AssertCheck(
                snowGlobeEntry is not null &&
                Session.State.StoragePlacements.TryGetValue(snowGlobeEntry.Key, out var snowInitialPos) &&
                snowInitialPos.Area == "counter",
                "Snow globe memorial enters on 3x3 counter first")) return false;
        var snowGlobeCenter = counter.GetGlobalRect().Position + counter.ItemRect(snowGlobeEntry!.Key).GetCenter();
        _ctx.PushMouseClick(snowGlobeCenter, MouseButton.Left);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(
                ShopView.IsItemDetailOpen &&
                ShopView.ItemDetailCard.DisplayedName == "雪景球" &&
                ShopView.ItemDetailCard.DisplayedStatusTag == "留念" &&
                !ShopView.ItemDetailCard.IsPriceSectionVisible &&
                ShopView.ItemDetailCard.DisplayedMeta.Contains("非卖留念", StringComparison.Ordinal) &&
                ShopView.ItemDetailCard.DisplayedDescription.Contains("大雪纷飞", StringComparison.Ordinal),
                $"Memorial keepsake on counter hides price section and shows keepsake flavor text (name='{ShopView.ItemDetailCard.DisplayedName}', meta='{ShopView.ItemDetailCard.DisplayedMeta}')")) return false;
        ShopView.DismissItemDetail(playSfx: false);

        // Player manually drags/moves snow globe memorial from counter into 6x5 cabinet
        var snowCabSpot = cabinet.Interaction.Layout.FindSpace(snowGlobeEntry, "cabinet");
        if (!_ctx.AssertCheck(
                snowCabSpot is not null && cabinet.Interaction.Layout.TryMove(snowGlobeEntry.Key, snowCabSpot),
                "Player can store snow globe memorial from counter into 6x5 cabinet")) return false;
        ShopView.Refresh();
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(
                Session.State.StoragePlacements.TryGetValue(snowGlobeEntry.Key, out var snowStoredPos) &&
                snowStoredPos.Area == "cabinet",
                "Stored snow globe memorial remains in 6x5 cabinet after refresh")) return false;

        Session.State.MemorialItems.RemoveAll(m => m.ItemId == "memorial_snow_globe");
        ShopView.Refresh();
        await _ctx.WaitFrames(1);

        counter.Interaction.Layout.TryMove(thermosEntry.Key, new StoragePlacement { Area = "counter", X = 1, Y = 0 });
        ShopView.Refresh();
        await _ctx.WaitFrames(1);

        var thermosItem = Session.Data.GetItem("thermos")!;
        int thermosSellPrice = thermosItem.SellPrice;
        if (!_ctx.AssertCheck(!tradeBtn.Disabled && tradeBtn.Text == $"交易（+{thermosSellPrice} 元）", $"CounterTradeButton enabled for thermos sale (got '{tradeBtn.Text}')")) return false;
        int cashBeforeSale = Session.State.Cash;
        Sfx.ClearRecentPlayed();
        tradeBtn.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(2);
        var sellFarewellLine = Session.State.CurrentVisit?.CurrentPostTradeLine;
        var sellFeedTexts = ShopView.GetVisibleTradeFeedTexts();
        if (!_ctx.AssertCheck(
                Sfx.RecentPlayed.Contains(SfxId.TradeSell) && !Sfx.RecentPlayed.Contains(SfxId.DoorLeave),
                "Selling thermos triggers TradeSell (ca-ching) SFX and stays for post-trade dialogue")) return false;
        if (!_ctx.AssertCheck(ShopView.LastCashDeltaText == $"+¥{thermosSellPrice}", $"Selling thermos emits cash delta '+¥{thermosSellPrice}' (got '{ShopView.LastCashDeltaText}')")) return false;
        if (!_ctx.AssertCheck(
                Session.State.Cash == cashBeforeSale + thermosSellPrice &&
                Session.IsInPostTradeDialogue &&
                !string.IsNullOrWhiteSpace(sellFarewellLine) &&
                ShopView.DialogueLabel.Text == ShopTheme.QuoteSpeech(sellFarewellLine!) &&
                sellFeedTexts.Any(t => t.Contains($"售出了「{thermosItem.Name}」", StringComparison.Ordinal)) &&
                !sellFeedTexts.Any(t => t.Contains(sellFarewellLine!, StringComparison.Ordinal)),
                $"Selling thermos adds ¥{thermosSellPrice}, shows farewell in dialogue box, and keeps sale record in trade feed (dlg='{ShopView.DialogueLabel.Text}', feed='{string.Join(" | ", sellFeedTexts)}')")) return false;
        Sfx.ClearRecentPlayed();
        int sellGuard = 0;
        while (Session.IsInPostTradeDialogue && sellGuard++ < 6)
        {
            tradeBtn.EmitSignal(BaseButton.SignalName.Pressed);
            await _ctx.WaitFrames(1);
        }
        return _ctx.AssertCheck(
            !Session.IsInPostTradeDialogue && Sfx.RecentPlayed.Contains(SfxId.DoorLeave),
            "Completing thermos sale farewell plays DoorLeave SFX and finishes cleanly");
    }

    private async System.Threading.Tasks.Task<bool> VerifyEndDayCounterDogTheftAsync()
    {
        var cabinet = ShopView.CabinetBoard;
        var counter = ShopView.CounterBoard;
        var tradeBtn = (Button)ShopView.FindChild("CounterTradeButton", owned: false);
        var vp = ShopView.GetViewportRect().Size;

        // 1. Verify full 3x3 counter disables buying even when 6x5 cabinet is empty, and clearing a counter cell re-enables it
        Session.StartNewGame(1995);
        Session.State.Cash = 300;
        Session.State.WarehouseItems.Clear();
        Session.State.CounterItem = null;
        Session.State.PendingDeliveryItemIds.Clear();
        Session.State.StoragePlacements.Clear();
        Session.State.MemorialItems.Clear();

        var counterMugs = new List<WarehouseItem>();
        for (int y = 0; y < StorageLayout.CounterRows; y++)
        {
            for (int x = 0; x < StorageLayout.CounterColumns; x++)
            {
                Session.Economy.TryAddItemToWarehouse(Session.State, Session.Data, "enamel_mug", out var mug);
                Session.State.StoragePlacements[mug!.InstanceId] = new StoragePlacement { Area = "counter", X = x, Y = y };
                counterMugs.Add(mug);
            }
        }
        Session.State.Phase = GamePhase.CustomerServe;
        Session.State.Period = DayPeriod.Forenoon;
        Session.State.Moment = PhaseMoment.During;
        Session.State.DayQuota = 4;
        Session.State.TodayLedger.CustomersServed = 0;
        Session.State.CurrentVisit = new CustomerVisit
        {
            VisitId = "smoke_full_counter_buy",
            QueueSlot = 1,
            CustomerId = "npc_male_001",
            Kind = VisitKind.TradeSellToShop,
            OfferItemId = "milk_candy"
        };
        Session.LoadState(Session.State);
        await _ctx.WaitFrames(2);

        if (!_ctx.AssertCheck(
                tradeBtn.Disabled &&
                tradeBtn.TooltipText == "柜台空间不足" &&
                !counter.Interaction.Layout.CanReceiveOnCounter("milk_candy"),
                $"Full 3x3 counter disables buy button even with empty cabinet (disabled={tradeBtn.Disabled}, tip='{tradeBtn.TooltipText}')"))
        {
            return false;
        }

        // Move one mug from counter to cabinet -> offer snaps onto counter and buy button enables
        if (!_ctx.AssertCheck(
                cabinet.Interaction.Layout.TryMove(counterMugs[0].InstanceId, new StoragePlacement { Area = "cabinet", X = 0, Y = 0 }),
                "Moving mug from full counter to cabinet succeeds")) return false;
        ShopView.Refresh();
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(
                !tradeBtn.Disabled && counter.Interaction.Layout.Entries.Any(e => e.IsOffer && e.ItemId == "milk_candy"),
                "Freeing one counter cell places offer on counter and enables buy button")) return false;

        // 2. Leave owned items + unstored memorial on counter (thermos + milk_candy + memorial_snow_globe)
        //    and keep comic_book + stored memorial (simin_essay) in cabinet, then close shop & end day
        Session.State.WarehouseItems.Clear();
        Session.State.CounterItem = null;
        Session.State.PendingDeliveryItemIds.Clear();
        Session.State.StoragePlacements.Clear();
        Session.State.MemorialItems.Clear();
        Session.Economy.TryAddItemToWarehouse(Session.State, Session.Data, "comic_book", out var cabComic, 0, 0);
        Session.Economy.TryAddItemToWarehouse(Session.State, Session.Data, "thermos", out var cntThermos, 2, 0);
        Session.Economy.TryAddItemToWarehouse(Session.State, Session.Data, "milk_candy", out var cntCandy, 3, 0);
        Session.Economy.AddMemorial(Session.State, "simin_essay");
        Session.Economy.AddMemorial(Session.State, "memorial_snow_globe");
        Session.State.StoragePlacements[cabComic!.InstanceId] = new StoragePlacement { Area = "cabinet", X = 0, Y = 0 };
        Session.State.StoragePlacements["memorial:simin_essay"] = new StoragePlacement { Area = "cabinet", X = 5, Y = 4 };
        Session.State.StoragePlacements[cntThermos!.InstanceId] = new StoragePlacement { Area = "counter", X = 0, Y = 0 };
        Session.State.StoragePlacements[cntCandy!.InstanceId] = new StoragePlacement { Area = "counter", X = 2, Y = 0 };
        Session.State.StoragePlacements["memorial:memorial_snow_globe"] = new StoragePlacement { Area = "counter", X = 1, Y = 0 };

        Session.State.Phase = GamePhase.CustomerServe;
        Session.State.Period = DayPeriod.Closing;
        Session.State.Moment = PhaseMoment.Before;
        Session.State.CurrentVisit = null;
        Session.LoadState(Session.State);
        await _ctx.WaitFrames(2);

        // Click '打烊' -> BEFORE closing/settlement, opens CounterLeaveConfirm two-step popup modal
        Sfx.ClearRecentPlayed();
        tradeBtn.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(2);
        var confirmMsgLbl = OverlaysView.FindChild("CounterLeaveConfirmMessage", owned: false) as Label;
        var cancelConfirmBtn = OverlaysView.FindChild("CounterLeaveCancelButton", owned: false) as Button;
        var proceedConfirmBtn = OverlaysView.FindChild("CounterLeaveConfirmButton", owned: false) as Button;
        if (!_ctx.AssertCheck(
                Session.IsAwaitingCloseShop &&
                Session.State.Phase == GamePhase.CustomerServe &&
                OverlaysView.IsOpen &&
                OverlaysView.CurrentMode == OverlayMode.CounterLeaveConfirm &&
                Sfx.RecentPlayed.Contains(SfxId.UiArm) &&
                confirmMsgLbl is { Visible: true } &&
                confirmMsgLbl.Text.Contains("狗", StringComparison.Ordinal) &&
                confirmMsgLbl.Text.Contains("偷走", StringComparison.Ordinal) &&
                confirmMsgLbl.Text.Contains("消失", StringComparison.Ordinal) &&
                confirmMsgLbl.Text.Contains("铁皮暖水瓶", StringComparison.Ordinal) &&
                confirmMsgLbl.Text.Contains("铁盒奶糖", StringComparison.Ordinal) &&
                confirmMsgLbl.Text.Contains("雪景球", StringComparison.Ordinal) &&
                !confirmMsgLbl.Text.Contains("丰菜甲的作文", StringComparison.Ordinal) &&
                cancelConfirmBtn is { Visible: true, Text: "返回收起" } &&
                proceedConfirmBtn is { Visible: true, Text: "仍要打烊" } &&
                IsRectInViewport(OverlaysView.ModalCardGlobalRect, vp),
                $"Clicking '打烊' with items on counter opens CounterLeaveConfirm popup before closing (mode={OverlaysView.CurrentMode}, text='{confirmMsgLbl?.Text}', rect={OverlaysView.ModalCardGlobalRect})"))
        {
            return false;
        }
        if (!AssertNoExplanatoryUiCopy(OverlaysView, "OverlaysView.CounterLeaveConfirm")) return false;

        // Cancel ('返回收起') returns to Closing.Before so player can rescue milk_candy into cabinet
        cancelConfirmBtn!.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(2);
        if (!_ctx.AssertCheck(
                !OverlaysView.IsOpen && Session.IsAwaitingCloseShop,
                "Clicking '返回收起' closes popup and stays at Closing.Before"))
        {
            return false;
        }
        if (!_ctx.AssertCheck(
                cabinet.Interaction.Layout.TryMove(cntCandy.InstanceId, new StoragePlacement { Area = "cabinet", X = 2, Y = 0 }),
                "Player rescues milk_candy from counter into cabinet after canceling close popup"))
        {
            return false;
        }
        ShopView.Refresh();
        await _ctx.WaitFrames(1);

        // Click '打烊' again -> popup reopens listing only the remaining counter items (thermos + snow globe)
        tradeBtn.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(2);
        confirmMsgLbl = OverlaysView.FindChild("CounterLeaveConfirmMessage", owned: false) as Label;
        proceedConfirmBtn = OverlaysView.FindChild("CounterLeaveConfirmButton", owned: false) as Button;
        if (!_ctx.AssertCheck(
                OverlaysView.IsOpen &&
                OverlaysView.CurrentMode == OverlayMode.CounterLeaveConfirm &&
                confirmMsgLbl is { Visible: true } &&
                confirmMsgLbl.Text.Contains("铁皮暖水瓶", StringComparison.Ordinal) &&
                confirmMsgLbl.Text.Contains("雪景球", StringComparison.Ordinal) &&
                !confirmMsgLbl.Text.Contains("铁盒奶糖", StringComparison.Ordinal),
                $"Second '打烊' popup reflects remaining counter items after rescue (text='{confirmMsgLbl?.Text}')"))
        {
            return false;
        }

        // Confirm ('仍要打烊') enters Settlement WITHOUT showing dog warning inside Settlement
        Sfx.ClearRecentPlayed();
        proceedConfirmBtn!.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(2);
        var settlementBtn = OverlaysView.FindChild("SettlementProceedButton", owned: false) as Button;
        if (!_ctx.AssertCheck(
                Session.State.Phase == GamePhase.ClosingSettlement &&
                OverlaysView.IsOpen &&
                OverlaysView.CurrentMode == OverlayMode.Settlement &&
                Sfx.RecentPlayed.Contains(SfxId.ShutterClose) &&
                OverlaysView.FindChild("SettlementCounterDogWarning", owned: false) is null &&
                IsRectInViewport(OverlaysView.ModalCardGlobalRect, vp),
                "Confirming '仍要打烊' enters Settlement without embedding the dog warning inside Settlement"))
        {
            return false;
        }

        // Click '结束一天' -> dog logically steals remaining counter items (thermos + snow globe); rescued milk_candy + cabinet survive
        int dayBeforeEnd = Session.State.Day;
        Sfx.ClearRecentPlayed();
        settlementBtn!.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(2);

        var morningStolenNotice = ShopView.FindChild("MorningStolenNotice", owned: false) as Control;
        var morningStolenLabel = ShopView.FindChild("MorningStolenLabel", owned: false) as Label;
        var counterNode = ShopView.FindChild("WoodenCounter", owned: false) as Control;
        var morningFeedTexts = ShopView.GetVisibleTradeFeedTexts();

        if (!_ctx.AssertCheck(
                Session.State.Day == dayBeforeEnd + 1 &&
                Session.State.Phase == GamePhase.MorningBriefing &&
                Session.Economy.GetItemCount(Session.State, "thermos") == 0 &&
                Session.Economy.GetItemCount(Session.State, "milk_candy") == 1 &&
                Session.Economy.GetItemCount(Session.State, "comic_book") == 1 &&
                !Session.Economy.HasMemorial(Session.State, "memorial_snow_globe") &&
                Session.Economy.HasMemorial(Session.State, "simin_essay") &&
                !Session.State.StoragePlacements.Values.Any(p => p.Area == "counter") &&
                Session.State.StoragePlacements.TryGetValue(cabComic.InstanceId, out var cabPos) &&
                cabPos.Area == "cabinet" &&
                Session.State.StoragePlacements.TryGetValue(cntCandy.InstanceId, out var rescuedPos) &&
                rescuedPos.Area == "cabinet" &&
                Session.State.StoragePlacements.TryGetValue("memorial:simin_essay", out var cabMemPos) &&
                cabMemPos.Area == "cabinet",
                "EndDay logically removes uncollected counter items/memorial while preserving cabinet and rescued items"))
        {
            return false;
        }

        if (!_ctx.AssertCheck(
                morningStolenNotice is { Visible: true } &&
                morningStolenLabel is { Visible: true } &&
                morningStolenLabel.Text.Contains("狗", StringComparison.Ordinal) &&
                morningStolenLabel.Text.Contains("偷走", StringComparison.Ordinal) &&
                morningStolenLabel.Text.Contains("铁皮暖水瓶", StringComparison.Ordinal) &&
                morningStolenLabel.Text.Contains("雪景球", StringComparison.Ordinal) &&
                !morningStolenLabel.Text.Contains("铁盒奶糖", StringComparison.Ordinal) &&
                IsRectInViewport(GetScreenRect(morningStolenNotice), vp) &&
                (counterNode is null || !RectsOverlap(GetScreenRect(morningStolenNotice), GetScreenRect(counterNode))),
                $"Next morning displays non-overlapping dog-theft notice above counter (text='{morningStolenLabel?.Text}', rect={GetScreenRect(morningStolenNotice!)})"))
        {
            return false;
        }

        if (!_ctx.AssertCheck(
                morningFeedTexts.Any(t => t.Contains("狗", StringComparison.Ordinal) && t.Contains("偷走", StringComparison.Ordinal)) &&
                History.Entries.Any(e => e.Kind == LogEntryKind.Notice && e.Text.Contains("狗", StringComparison.Ordinal) && e.Text.Contains("偷走", StringComparison.Ordinal)),
                $"Dog-theft notification appears in trade feed and Backlog (feed='{string.Join(" | ", morningFeedTexts)}')"))
        {
            return false;
        }

        if (!AssertNoExplanatoryUiCopy(ShopView, "ShopView.MorningAfterDogTheft")) return false;

        // 3. Also verify Night.After ('结束一天') gate triggers confirmation popup, Esc cancels cleanly, and confirm steals counter item
        Session.State.Phase = GamePhase.AfterHours;
        Session.State.Period = DayPeriod.Night;
        Session.State.Moment = PhaseMoment.After;
        Session.State.CurrentVisit = null;
        Session.State.StoragePlacements[cabComic.InstanceId] = new StoragePlacement { Area = "counter", X = 0, Y = 0 };
        Session.LoadState(Session.State);
        await _ctx.WaitFrames(2);

        tradeBtn.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(2);
        var nightConfirmBtn = OverlaysView.FindChild("CounterLeaveConfirmButton", owned: false) as Button;
        if (!_ctx.AssertCheck(
                Session.IsAwaitingEndDay &&
                OverlaysView.IsOpen &&
                OverlaysView.CurrentMode == OverlayMode.CounterLeaveConfirm &&
                nightConfirmBtn is { Visible: true, Text: "仍要结束" },
                $"Night.After '结束一天' opens CounterLeaveConfirm popup with '仍要结束' (text='{nightConfirmBtn?.Text}')"))
        {
            return false;
        }

        // Esc dismisses popup without ending day or opening Settings
        _ctx.PushKeyPress(Key.Escape);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(
                !OverlaysView.IsOpen && !SettingsView.IsOpen && Session.IsAwaitingEndDay,
                "Esc cancels Night.After CounterLeaveConfirm popup without opening Settings or ending day"))
        {
            return false;
        }

        int nightDayBefore = Session.State.Day;
        tradeBtn.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(2);
        nightConfirmBtn = OverlaysView.FindChild("CounterLeaveConfirmButton", owned: false) as Button;
        nightConfirmBtn!.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(2);
        return _ctx.AssertCheck(
            Session.State.Day == nightDayBefore + 1 &&
            Session.Economy.GetItemCount(Session.State, "comic_book") == 0,
            "Confirming Night.After '仍要结束' advances day and steals counter comic_book");
    }

    private async System.Threading.Tasks.Task<bool> VerifyModalsSaveLoadEndingAndTitleAsync()
    {
        if (!_ctx.AssertCheck(AudioServer.GetBusIndex(GameSettingsService.BgmBusName) >= 0, "BGM audio bus registered")) return false;
        if (!_ctx.AssertCheck(AudioServer.GetBusIndex(GameSettingsService.SfxBusName) >= 0, "SFX audio bus registered")) return false;

        var shopSettingsBtn = ShopView.FindChild("SettingsButton", owned: false) as Button;
        var titleSettingsBtn = TitleView.FindChild("SettingsButton", owned: false) as Button;
        var endingSettingsBtn = EndingView.FindChild("SettingsButton", owned: false) as Button;
        if (!_ctx.AssertCheck(shopSettingsBtn is not null && titleSettingsBtn is not null && endingSettingsBtn is not null,
                "All three views expose SettingsButton")) return false;

        // Esc closes non-Settlement overlay first, second Esc opens Settings
        OverlaysView.Open(OverlayMode.Commissions);
        _ctx.PushKeyPress(Key.Escape);
        if (!_ctx.AssertCheck(!OverlaysView.IsOpen && !SettingsView.IsOpen, "Esc closes Commissions overlay first")) return false;
        _ctx.PushKeyPress(Key.Escape);
        if (!_ctx.AssertCheck(SettingsView.IsOpen && SettingsView.CurrentContext == SettingsContext.InGame, "Second Esc opens InGame Settings")) return false;
        var settingsTexts = CollectDescendantLabelTexts(SettingsView);
        if (!_ctx.AssertCheck(
                !settingsTexts.Any(t => t.Contains("自动速度", StringComparison.Ordinal)),
                "Orphaned '自动速度' row is removed from SettingsView")) return false;

        _ctx.PushMouseClick(new Vector2(640, 360), MouseButton.Right);
        if (!_ctx.AssertCheck(!SettingsView.IsOpen && !ShopView.IsUiHidden, "Right-click closes Settings without hiding ShopView")) return false;

        // Settings updates & ResetToDefaults
        SettingsService.Update(s =>
        {
            s.MasterVolume = 0;
            s.BgmVolume = 50;
            s.DialogueFontSize = DialogueFontSizePreset.Large;
            s.AutoSaveDaily = false;
        });
        int masterIdx = AudioServer.GetBusIndex(GameSettingsService.MasterBusName);
        int bgmIdx = AudioServer.GetBusIndex(GameSettingsService.BgmBusName);
        if (!_ctx.AssertCheck(AudioServer.IsBusMute(masterIdx), "MasterVolume=0 mutes Master bus")) return false;
        if (!_ctx.AssertCheck(!AudioServer.IsBusMute(bgmIdx) && AudioServer.GetBusVolumeDb(bgmIdx) < -5.5f, "BgmVolume=50 attenuates BGM")) return false;
        if (!_ctx.AssertCheck(ShopView.CurrentDialogueFontSizePx == 23, "Large dialogue font size applied")) return false;
        SettingsService.ResetToDefaults();
        if (!_ctx.AssertCheck(!AudioServer.IsBusMute(masterIdx) && ShopView.CurrentDialogueFontSizePx == 20 && SettingsService.Current.AutoSaveDaily,
                "ResetToDefaults restores defaults")) return false;
        DebugHarnessContext.MuteMasterBus();

        // Settlement -> Esc -> two-click ReturnToTitle
        OverlaysView.Open(OverlayMode.Settlement);
        _ctx.PushKeyPress(Key.Escape);
        if (!_ctx.AssertCheck(SettingsView.IsOpen && OverlaysView.CurrentMode == OverlayMode.Settlement, "Esc opens Settings above Settlement")) return false;
        var returnTitleBtn = (Button)SettingsView.FindChild("SettingsReturnTitleButton", owned: false);
        returnTitleBtn.EmitSignal(BaseButton.SignalName.Pressed);
        if (!_ctx.AssertCheck(SettingsView.IsOpen && returnTitleBtn.Text == "确认返回", "First ReturnToTitle click arms confirmation")) return false;
        returnTitleBtn.EmitSignal(BaseButton.SignalName.Pressed);
        if (!_ctx.AssertCheck(!SettingsView.IsOpen && !OverlaysView.IsOpen && TitleView.Visible && !ShopView.Visible, "Second click returns to Title")) return false;

        // Verify time-matrix save card labels (no customer name spoiler, no middle dot '·')
        var hiddenNameMeta = new SaveSlotMetadata
        {
            Day = 5,
            TotalDays = 15,
            Phase = GamePhase.AfterHours,
            Period = DayPeriod.Night,
            Moment = PhaseMoment.During,
            CustomerName = "周师傅"
        };
        var duMeta = new SaveSlotMetadata
        {
            Day = 4,
            TotalDays = 15,
            Phase = GamePhase.CustomerServe,
            Period = DayPeriod.Afternoon,
            Moment = PhaseMoment.During,
            CustomerIndex = 2,
            CustomerCount = 5,
            CustomerName = "杜子隐"
        };
        if (!_ctx.AssertCheck(
                GameSaveService.FormatPhaseLabel(hiddenNameMeta) == "夜晚" &&
                GameSaveService.FormatPhaseLabel(duMeta) == "下午" &&
                GameSaveService.FormatPhaseLabel(new SaveSlotMetadata { Phase = GamePhase.MorningBriefing, Period = DayPeriod.Morning, Moment = PhaseMoment.During }) == "清晨" &&
                GameSaveService.FormatPhaseLabel(new SaveSlotMetadata { Phase = GamePhase.CustomerServe, Period = DayPeriod.Closing, Moment = PhaseMoment.Before }) == "打烊前" &&
                GameSaveService.FormatPhaseLabel(new SaveSlotMetadata { Phase = GamePhase.AfterHours, Period = DayPeriod.Night, Moment = PhaseMoment.After }) == "夜晚后" &&
                GameSaveService.FormatPhaseLabel(new SaveSlotMetadata { Phase = GamePhase.GoodEnding }) == "十五日终" &&
                GameSaveService.FormatPhaseLabel(new SaveSlotMetadata { Phase = GamePhase.Bankruptcy }) == "资金断裂" &&
                !GameSaveService.FormatPhaseLabel(hiddenNameMeta).Contains('·') &&
                !GameSaveService.FormatPhaseLabel(duMeta).Contains("杜子隐"),
                "Save card phase labels show pure DayPeriod x PhaseMoment time matrix without customer names or '·'")) return false;

        // SaveLoadView: verify icon left margin >= 30 (no icon overlap!) + save/overwrite/load/delete + spoiler-free card text
        SaveService.ClearActiveManualSlot();
        History.Clear();
        Session.StartNewGame(1995);
        Session.State.Day = 2;
        Session.State.Period = DayPeriod.Forenoon;
        Session.State.Moment = PhaseMoment.During;
        Session.State.Cash = 188;
        ShopView.Refresh();
        await _ctx.WaitFrames(1);

        _ctx.OpenInGameSaveLoad(SaveLoadMode.Save);
        await _ctx.WaitFrames(1);
        var saveTabBtn = SaveLoadView.FindChild("SaveModeTabButton", owned: false) as Button;
        var slot1Action = SaveLoadView.FindChild("ManualSlotActionButton_1", owned: false) as Button;
        if (!_ctx.AssertCheck(
                saveTabBtn is not null && saveTabBtn.GetThemeStylebox("normal").ContentMarginLeft >= 30f &&
                slot1Action is not null && slot1Action.GetThemeStylebox("normal").ContentMarginLeft >= 30f &&
                slot1Action.Text == "存入",
                $"SaveLoadView icon buttons preserve ContentMarginLeft >= 30 (tab={saveTabBtn?.GetThemeStylebox("normal").ContentMarginLeft}, slot1={slot1Action?.GetThemeStylebox("normal").ContentMarginLeft})")) return false;

        Sfx.ClearRecentPlayed();
        slot1Action!.EmitSignal(BaseButton.SignalName.Pressed);
        if (!_ctx.AssertCheck(Sfx.RecentPlayed.Contains(SfxId.Stamp), "Manual save triggers Stamp SFX")) return false;
        Session.State.Day = 3;
        Session.State.Period = DayPeriod.Afternoon;
        Session.State.Moment = PhaseMoment.During;
        Session.State.Cash = 222;
        Session.State.CurrentVisit = new CustomerVisit
        {
            VisitId = "smoke_spoiler_guard",
            QueueSlot = 2,
            CustomerId = "customer_du_ziyin",
            DisplayName = "杜子隐",
            Kind = VisitKind.StoryDialogue,
            DialogueId = "sq2_du_day1"
        };
        var slot1Overwrite = (Button)SaveLoadView.FindChild("ManualSlotActionButton_1", owned: false);
        slot1Overwrite.EmitSignal(BaseButton.SignalName.Pressed);
        var slot1Armed = (Button)SaveLoadView.FindChild("ManualSlotActionButton_1", owned: false);
        if (!_ctx.AssertCheck(slot1Armed.Text == "确认覆盖", "First click on occupied slot arms '确认覆盖'")) return false;
        slot1Armed.EmitSignal(BaseButton.SignalName.Pressed);
        var slot1CardLabels = CollectDescendantLabelTexts(SaveLoadView.FindChild("ManualSlotCard_1", owned: false));
        if (!_ctx.AssertCheck(
                (await SaveService.LoadSlotAsync("slot_1"))?.Cash == 222 &&
                slot1CardLabels.Contains("下午") &&
                slot1CardLabels.All(t => !t.Contains("杜子隐") && !t.Contains('·')),
                "Second click overwrites slot 1 and renders pure time-matrix label without spoilers")) return false;

        Session.State.Day = 6;
        Session.State.Period = DayPeriod.Night;
        Session.State.Moment = PhaseMoment.During;
        Session.State.Cash = 345;
        ((Button)SaveLoadView.FindChild("ManualSlotActionButton_2", owned: false)).EmitSignal(BaseButton.SignalName.Pressed);
        SaveService.SaveAuto(new GameState
        {
            Day = 4,
            Cash = 260,
            Phase = GamePhase.CustomerServe,
            Period = DayPeriod.Forenoon,
            Moment = PhaseMoment.During
        });
        _ctx.PushMouseClick(new Vector2(640, 360), MouseButton.Right);
        if (!_ctx.AssertCheck(!SaveLoadView.IsOpen, "Right-click closes SaveLoadView")) return false;

        _ctx.OpenInGameSettings();
        ((Button)SettingsView.FindChild("SettingsLoadButton", owned: false)).EmitSignal(BaseButton.SignalName.Pressed);
        var loadSlot1 = (Button)SaveLoadView.FindChild("ManualSlotActionButton_1", owned: false);
        loadSlot1.EmitSignal(BaseButton.SignalName.Pressed);
        var loadSlot1Armed = (Button)SaveLoadView.FindChild("ManualSlotActionButton_1", owned: false);
        loadSlot1Armed.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitUntil(() => !SaveLoadView.IsOpen);
        if (!_ctx.AssertCheck(!SaveLoadView.IsOpen && Session.State.Day == 3 && Session.State.Cash == 222, "In-game load restores slot 1")) return false;

        // Qload strict AVG/SL rule: when quick is absent (even with valid auto + slot_1 + slot_2), F9 does nothing!
        Sfx.ClearRecentPlayed();
        _ctx.PushKeyPress(Key.F9);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(
                !_ctx.IsQuickLoadArmed() &&
                Sfx.RecentPlayed.Count == 0 &&
                Session.State.Day == 3 &&
                Session.State.Cash == 222,
                "F9 with no quick save performs strict no-op even when auto and manual saves exist")) return false;

        // SettingsView in-game quick save/load controls
        _ctx.OpenInGameSettings();
        await _ctx.WaitFrames(1);
        var settingsQSaveBtn = SettingsView.FindChild("SettingsQuickSaveButton", owned: false) as Button;
        var settingsQLoadBtn = SettingsView.FindChild("SettingsQuickLoadButton", owned: false) as Button;
        if (!_ctx.AssertCheck(
                settingsQSaveBtn is { Visible: true, Disabled: false } &&
                settingsQLoadBtn is { Visible: true, Disabled: true },
                "In-game Settings enables QuickSave and disables QuickLoad when quick slot is empty")) return false;

        Sfx.ClearRecentPlayed();
        settingsQSaveBtn!.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(
                Sfx.RecentPlayed.Contains(SfxId.Stamp) &&
                settingsQSaveBtn.Text == "已快存" &&
                !settingsQLoadBtn!.Disabled &&
                settingsQLoadBtn.Text.Contains("第 3 日"),
                $"Settings QuickSave writes quick slot and enables QuickLoad (btn='{settingsQLoadBtn?.Text}')")) return false;
        SettingsView.Close();
        await _ctx.WaitFrames(1);

        // F5 isolates the quick slot. F9 confirms before replacing the live state.
        Session.State.Day = 5;
        Session.State.Period = DayPeriod.Afternoon;
        Session.State.Moment = PhaseMoment.During;
        Session.State.Cash = 512;
        ShopView.Refresh();
        await _ctx.WaitFrames(1);

        Sfx.ClearRecentPlayed();
        _ctx.PushKeyPress(Key.F5);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(
                Sfx.RecentPlayed.Contains(SfxId.Stamp) &&
                SaveService.ActiveManualSlotId == "slot_1" &&
                (await SaveService.LoadSlotAsync("slot_1"))?.Cash == 222 &&
                (await SaveService.LoadSlotAsync(SaveSlotStore.AutoSaveSlotId))?.Cash == 260 &&
                SaveService.GetQuickLoadTarget()?.Metadata?.Cash == 512 &&
                _ctx.GetLastQuickToastText().Contains("已快存"),
                "F5 quick-saves into dedicated quick slot without overwriting auto, manual slots, or ActiveManualSlotId")) return false;

        Session.State.Day = 7;
        Session.State.Cash = 99;
        Sfx.ClearRecentPlayed();
        _ctx.PushKeyPress(Key.F9);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(
                _ctx.IsQuickLoadArmed() &&
                Sfx.RecentPlayed.Contains(SfxId.UiArm) &&
                Session.State.Day == 7 && Session.State.Cash == 99 &&
                _ctx.GetLastQuickToastText().Contains("再按读档"),
                "First in-game F9 arms 3s confirmation without immediately overwriting live state")) return false;

        // Session state transition must auto-disarm pending F9 confirmation
        Session.State.Cash = 105;
        Session.LoadState(Session.State);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(!_ctx.IsQuickLoadArmed(), "State transition automatically disarms pending F9 confirmation")) return false;

        // Double-tap F9 restores the quick save without flushing the write queue on the scene thread.
        Sfx.ClearRecentPlayed();
        _ctx.PushKeyPress(Key.F9);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(_ctx.IsQuickLoadArmed(), "Re-arming F9 sets armed flag")) return false;
        _ctx.PushKeyPress(Key.F9);
        await _ctx.WaitUntil(() => Session.State.Cash == 512);
        if (!_ctx.AssertCheck(
                !_ctx.IsQuickLoadArmed() &&
                Sfx.RecentPlayed.Contains(SfxId.BookFlip) &&
                Session.State.Day == 5 && Session.State.Cash == 512 &&
                SaveService.ActiveManualSlotId is null &&
                _ctx.GetLastQuickToastText().Contains("已读档"),
                $"Second F9 restores quick save (Day={Session.State.Day}, Cash={Session.State.Cash})")) return false;

        // SettingsView two-click QuickLoad confirmation
        Session.State.Cash = 401;
        _ctx.OpenInGameSettings();
        await _ctx.WaitFrames(1);
        settingsQLoadBtn = (Button)SettingsView.FindChild("SettingsQuickLoadButton", owned: false);
        Sfx.ClearRecentPlayed();
        settingsQLoadBtn.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(
                SettingsView.IsOpen && settingsQLoadBtn.Text == "确认读档" && Sfx.RecentPlayed.Contains(SfxId.UiArm) && Session.State.Cash == 401,
                "First Settings QuickLoad click arms '确认读档'")) return false;
        settingsQLoadBtn.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitUntil(() => Session.State.Cash == 512);
        if (!_ctx.AssertCheck(!SettingsView.IsOpen && Session.State.Day == 5 && Session.State.Cash == 512,
                "Second Settings QuickLoad click closes Settings and restores quick save")) return false;

        // Verify F5/F9 during ClosingSettlement (while Settlement overlay is open) & top-layer toast + no utility double-charge
        Session.State.Day = 5;
        Session.State.Period = DayPeriod.Closing;
        Session.State.Moment = PhaseMoment.During;
        Session.State.Phase = GamePhase.ClosingSettlement;
        Session.State.TodaySettlementApplied = true;
        Session.State.CurrentVisit = null;
        Session.State.Cash = 512;
        Session.LoadState(Session.State);
        await _ctx.WaitFrames(2);
        if (!_ctx.AssertCheck(OverlaysView.IsOpen && OverlaysView.CurrentMode == OverlayMode.Settlement,
                "ClosingSettlement opens Settlement overlay")) return false;
        Sfx.ClearRecentPlayed();
        _ctx.PushKeyPress(Key.F5);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(Sfx.RecentPlayed.Contains(SfxId.Stamp) && SaveService.GetQuickLoadTarget()?.Metadata?.Phase == GamePhase.ClosingSettlement,
                "F5 works while Settlement overlay is open")) return false;
        Session.State.Cash = 400;
        _ctx.PushKeyPress(Key.F9);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(_ctx.IsQuickLoadArmed(), "First F9 during Settlement arms quick-load")) return false;
        _ctx.PushKeyPress(Key.F9);
        await _ctx.WaitUntil(() => Session.State.Cash == 512);
        if (!_ctx.AssertCheck(
                !_ctx.IsQuickLoadArmed() &&
                Session.State.Phase == GamePhase.ClosingSettlement &&
                Session.State.Cash == 512 &&
                OverlaysView.IsOpen && OverlaysView.CurrentMode == OverlayMode.Settlement,
                "Double-F9 restores ClosingSettlement without double-charging utilities")) return false;

        // Restore Day 5 Afternoon quick save for downstream EndingView & TitleView checks
        Session.State.Phase = GamePhase.CustomerServe;
        Session.State.Period = DayPeriod.Afternoon;
        Session.State.Moment = PhaseMoment.During;
        Session.State.Cash = 512;
        Session.LoadState(Session.State);
        await _ctx.WaitFrames(1);
        _ctx.PushKeyPress(Key.F5);
        await _ctx.WaitFrames(1);

        // SaveLoadView dual special row (Quick + Auto side by side in Load mode; Quick only in Save mode) + save slot_4 for Title page 2
        _ctx.OpenInGameSaveLoad(SaveLoadMode.Load);
        await _ctx.WaitFrames(1);
        var specialGrid = SaveLoadView.FindChild("SpecialSlotsGrid", owned: false) as GridContainer;
        var quickCard = SaveLoadView.FindChild("QuickSaveSlotCard", owned: false) as Control;
        var autoCard = SaveLoadView.FindChild("AutoSaveSlotCard", owned: false) as Control;
        var quickLoadBtn = SaveLoadView.FindChild("QuickSaveLoadButton", owned: false) as Button;
        var autoLoadBtn = SaveLoadView.FindChild("AutoSaveLoadButton", owned: false) as Button;
        if (!_ctx.AssertCheck(
                specialGrid is { Visible: true, Columns: 2 } &&
                quickCard is { Visible: true } && autoCard is { Visible: true } &&
                quickLoadBtn is not null && autoLoadBtn is not null,
                "SaveLoadView Load mode shows Quick and Auto side-by-side in 2 columns")) return false;

        ((Button)SaveLoadView.FindChild("SaveModeTabButton", owned: false)).EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(1);
        var quickSaveActionBtn = SaveLoadView.FindChild("QuickSaveActionButton", owned: false) as Button;
        if (!_ctx.AssertCheck(
                specialGrid is { Visible: true, Columns: 1 } &&
                quickCard is { Visible: true } && autoCard is { Visible: false } &&
                quickSaveActionBtn is not null,
                "SaveLoadView Save mode shows Quick slot full-width and hides Auto slot")) return false;

        Session.State.Day = 8;
        Session.State.Period = DayPeriod.Night;
        Session.State.Moment = PhaseMoment.During;
        Session.State.Cash = 388;
        ((Button)SaveLoadView.FindChild("ManualSlotActionButton_4", owned: false)).EmitSignal(BaseButton.SignalName.Pressed);
        SaveLoadView.Close();
        await _ctx.WaitFrames(1);

        // EndingView: verify icon button margin >= 30, drawers expand, Esc collapses drawers, QuickLoad button & single-press F9
        Session.StartNewGame(1995);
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
        ShopView.Visible = false;
        TitleView.Visible = false;
        EndingView.Visible = true;
        EndingView.ShowEnding(Session);
        _ctx.RefreshSaveEntryPoints();
        await _ctx.WaitFrames(1);

        var endingEpToggle = (Button)EndingView.FindChild("EndingEpilogueToggle", owned: false);
        var endingMemToggle = (Button)EndingView.FindChild("EndingMemorialToggle", owned: false);
        var endingEpDrawer = (Control)EndingView.FindChild("EndingEpilogueDrawer", owned: false);
        var endingMemDrawer = (Control)EndingView.FindChild("EndingMemorialSection", owned: false);
        var endingQuickLoadBtn = EndingView.FindChild("EndingQuickLoadButton", owned: false) as Button;
        if (!_ctx.AssertCheck(
                endingEpToggle.GetThemeStylebox("normal").ContentMarginLeft >= 30f &&
                endingSettingsBtn!.GetThemeStylebox("normal").ContentMarginLeft >= 30f &&
                endingQuickLoadBtn is { Disabled: false },
                "EndingView icon buttons preserve ContentMarginLeft >= 30 and enable QuickLoad when quick save exists")) return false;

        endingEpToggle.EmitSignal(BaseButton.SignalName.Pressed);
        endingMemToggle.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(endingEpDrawer.Visible && endingMemDrawer.Visible, "Ending drawers expand")) return false;
        _ctx.PushKeyPress(Key.Escape);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(!endingEpDrawer.Visible && !endingMemDrawer.Visible && !SettingsView.IsOpen,
                "Esc collapses EndingView drawers before opening Settings")) return false;

        // Single-click Ending QuickLoad restores quick save directly
        endingQuickLoadBtn!.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitUntil(() => !EndingView.Visible);
        if (!_ctx.AssertCheck(
                ShopView.Visible && !EndingView.Visible && Session.State.Day == 5 && Session.State.Cash == 512,
                "EndingView QuickLoad single-click restores quick save directly")) return false;

        // TitleView offers a fresh start, bookmark selection, and the F9 quick-load shortcut.
        _ctx.ShowTitle();
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(TitleView.FindChild("BookmarkAllSavesButton", owned: false) is null,
                "TitleView removes modal '全部' button in favor of in-place bookmark paging")) return false;

        var titleStartBtn = (Button)TitleView.FindChild("StartButton", owned: false);
        var titleLoadBtn = (Button)TitleView.FindChild("LoadSlotsButton", owned: false);
        if (!_ctx.AssertCheck(
                titleStartBtn is { Visible: true, Disabled: false } &&
                titleLoadBtn is { Visible: true, Disabled: false } &&
                TitleView.FindChild("ContinueButton", owned: false) is null,
                "TitleView offers Start and the save list when usable saves exist")) return false;

        // Single-press F9 on TitleView directly loads quick save (Day 5, Cash 512)
        _ctx.PushKeyPress(Key.F9);
        await _ctx.WaitUntil(() => !TitleView.Visible);
        if (!_ctx.AssertCheck(
                ShopView.Visible && !TitleView.Visible && Session.State.Day == 5 && Session.State.Cash == 512,
                "TitleView single-press F9 loads quick save immediately")) return false;

        // TitleView StartButton ALWAYS starts a fresh Day 1 game without loading or clobbering existing saves
        _ctx.ShowTitle();
        await _ctx.WaitFrames(1);
        titleStartBtn.EmitSignal(BaseButton.SignalName.Pressed);
        if (!_ctx.AssertCheck(TitleView.IsStarting && TitleView.Visible, "StartButton triggers book flip animation")) return false;
        await _ctx.Host.ToSignal(_ctx.Host.GetTree().CreateTimer(1.5), SceneTreeTimer.SignalName.Timeout);
        var savedSlot1 = await SaveService.LoadSlotAsync("slot_1");
        if (!_ctx.AssertCheck(
                ShopView.Visible && !TitleView.Visible &&
                Session.State.Day == 1 &&
                Session.State.Cash == Session.Data.Config.StartingCash &&
                SaveService.ActiveManualSlotId is null &&
                savedSlot1 is { Day: 3, Cash: 222 },
                $"StartButton starts fresh Day 1 run without loading or overwriting slot_1 (Day={Session.State.Day}, Cash={Session.State.Cash})")) return false;

        // TitleView bookmarks: in-place 3-page flip (Page 1: 1-3, Page 2: 4-6, Page 3: Quick/Auto)
        _ctx.ShowTitle();
        await _ctx.WaitFrames(1);
        titleLoadBtn.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.Host.ToSignal(_ctx.Host.GetTree().CreateTimer(0.45), SceneTreeTimer.SignalName.Timeout);

        var prevPageBtn = (Button)TitleView.FindChild("BookmarkPrevPageButton", owned: false);
        var nextPageBtn = (Button)TitleView.FindChild("BookmarkNextPageButton", owned: false);
        var pageLabel = (Label)TitleView.FindChild("BookmarkPageLabel", owned: false);
        var slot1Detail = (Label)TitleView.FindChild("BookmarkDetails_1", owned: false);
        var slot1Bookmark = (Button)TitleView.FindChild("BookmarkButton_1", owned: false);
        var slot2Bookmark = (Button)TitleView.FindChild("BookmarkButton_2", owned: false);
        var slot3Bookmark = (Button)TitleView.FindChild("BookmarkButton_3", owned: false);
        var deleteBookmarkBtn = (Button)TitleView.FindChild("BookmarkDeleteButton", owned: false);
        var loadBookmarkBtn = (Button)TitleView.FindChild("BookmarkConfirmButton", owned: false);
        if (!_ctx.AssertCheck(
                prevPageBtn.IsVisibleInTree() &&
                nextPageBtn.IsVisibleInTree() &&
                pageLabel.IsVisibleInTree() &&
                deleteBookmarkBtn.IsVisibleInTree(),
                "TitleView bookmark closeup exposes in-place paging controls")) return false;

        // Ensure we visit Page 1 (slot_4), Page 2 (quick/auto with 3rd bookmark hidden), and Page 0 (slot_1..3)
        int pageGuard = 0;
        while (TitleView.CurrentBookmarkPage != 1 && pageGuard++ < 4)
        {
            nextPageBtn.EmitSignal(BaseButton.SignalName.Pressed);
            await _ctx.WaitFrames(1);
        }
        slot1Bookmark.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(
                TitleView.CurrentBookmarkPage == 1 &&
                pageLabel.Text == "2 / 3" &&
                slot1Detail.Text.Contains("存档 4") &&
                slot1Detail.Text.Contains("第 8 日 夜晚"),
                $"TitleView Page 2 shows slot_4 in place (page='{pageLabel.Text}', detail='{slot1Detail.Text}')")) return false;

        nextPageBtn.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(1);
        slot1Bookmark.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(
                TitleView.CurrentBookmarkPage == 2 &&
                pageLabel.Text == "3 / 3" &&
                slot1Detail.Text.Contains("快速存档") &&
                slot1Detail.Text.Contains("第 5 日 下午") &&
                !slot3Bookmark.Visible,
                $"TitleView Page 3 shows Quick + Auto and hides 3rd ribbon (page='{pageLabel.Text}', detail='{slot1Detail.Text}')")) return false;

        // Delete quick from Page 3 and verify F9 becomes strict no-op again on TitleView
        deleteBookmarkBtn.EmitSignal(BaseButton.SignalName.Pressed);
        if (!_ctx.AssertCheck(deleteBookmarkBtn.Text == "确认删除", "First bookmark delete click arms '确认删除' on quick")) return false;
        deleteBookmarkBtn.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(SaveService.GetQuickLoadTarget() is null, "Second click deletes quick slot from TitleView Page 3")) return false;

        Sfx.ClearRecentPlayed();
        _ctx.PushKeyPress(Key.F9);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(TitleView.Visible && !ShopView.Visible && Sfx.RecentPlayed.Count == 0,
                "F9 on TitleView does nothing after quick slot is deleted")) return false;

        // Flip to Page 0 (1 / 3): verify slot_1 label, delete slot_2, and load slot_1 directly via '读取'
        nextPageBtn.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(1);
        slot1Bookmark.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(
                TitleView.CurrentBookmarkPage == 0 &&
                pageLabel.Text == "1 / 3" &&
                slot3Bookmark.Visible &&
                slot1Detail.Text.Contains("第 3 日 下午") &&
                !slot1Detail.Text.Contains('·'),
                $"TitleView Page 1 shows slot_1 time-matrix summary (detail='{slot1Detail.Text}')")) return false;

        slot2Bookmark.EmitSignal(BaseButton.SignalName.Pressed);
        deleteBookmarkBtn.EmitSignal(BaseButton.SignalName.Pressed);
        if (!_ctx.AssertCheck(deleteBookmarkBtn.Text == "确认删除", "First bookmark delete click arms '确认删除'")) return false;
        deleteBookmarkBtn.EmitSignal(BaseButton.SignalName.Pressed);
        if (!_ctx.AssertCheck(await SaveService.LoadSlotAsync("slot_2") is null, "Second bookmark delete click deletes slot_2")) return false;

        slot1Bookmark.EmitSignal(BaseButton.SignalName.Pressed);
        if (!_ctx.AssertCheck(loadBookmarkBtn.Text == "读取" && !loadBookmarkBtn.Disabled, $"Bookmark primary button reads '读取' (got '{loadBookmarkBtn.Text}')")) return false;
        loadBookmarkBtn.EmitSignal(BaseButton.SignalName.Pressed);
        if (!_ctx.AssertCheck(TitleView.IsStarting && TitleView.Visible, "Bookmark '读取' directly triggers book flip animation")) return false;
        await _ctx.WaitUntil(() => !TitleView.Visible);
        return _ctx.AssertCheck(
            ShopView.Visible && !TitleView.Visible && SaveService.ActiveManualSlotId == "slot_1" &&
            Session.State.Day == 3 && Session.State.Cash == 222,
            $"Bookmark '读取' enters selected save slot_1 (Day={Session.State.Day}, Cash={Session.State.Cash})");
    }

    private async System.Threading.Tasks.Task<bool> VerifyDialogueWrappingAndSafetyValveAsync()
    {
        // Ensure ShopView is visible in an active StoryDialogue so DialogueLabel has live layout width
        OverlaysView.ForceClose();
        SettingsView.Close();
        SaveLoadView.Close();
        TitleView.Visible = false;
        EndingView.Visible = false;
        ShopView.Visible = true;
        ShopView.InstantTextMode = true;

        Session.StartNewGame(1995);
        Session.OpenShopForToday();
        await _ctx.WaitFrames(2);

        var realDialogues = Session.Data.Dialogues.Values
            .Where(d => !string.Equals(d.Id, "smoke_deadlock_guard", StringComparison.Ordinal))
            .OrderBy(d => d.Id, StringComparer.Ordinal)
            .ToList();
        if (!_ctx.AssertCheck(realDialogues.Count == 32, $"Expected 32 real dialogue scripts (got {realDialogues.Count})")) return false;

        var longestItemName = Session.Data.Items.Values
            .Select(i => i.Name)
            .OrderByDescending(n => n.Length)
            .FirstOrDefault() ?? "坏掉的半导体收音机";

        var allLines = new List<(string Key, string Rendered)>();
        foreach (var dlg in realDialogues)
        {
            foreach (var node in dlg.Nodes.Values.OrderBy(n => n.Id, StringComparer.Ordinal))
            {
                bool isNarration = ShopTheme.TryUnwrapPureNarration(node.Text, out var unwrapped);
                allLines.Add(($"{dlg.Id}::{node.Id}", isNarration ? unwrapped : node.Text));
            }
        }
        int dialogueNodeCount = allLines.Count;

        foreach (var cust in Session.Data.Customers.Values.OrderBy(c => c.Id, StringComparer.Ordinal))
        {
            int idx = 0;
            foreach (var tmpl in cust.SellGreetingTemplates.Concat(cust.BuyGreetingTemplates))
            {
                var expanded = tmpl
                    .Replace("{item}", longestItemName, StringComparison.Ordinal)
                    .Replace("{price}", "999", StringComparison.Ordinal);
                allLines.Add(($"cust:{cust.Id}#greet{idx++}", ShopTheme.QuoteSpeech(expanded)));
            }
            foreach (var seq in cust.SellAcceptedLines
                         .Concat(cust.BuyAcceptedLines)
                         .Concat(cust.SellDeclinedLines)
                         .Concat(cust.BuyDeclinedLines))
            {
                foreach (var line in seq)
                {
                    var expanded = line
                        .Replace("{item}", longestItemName, StringComparison.Ordinal)
                        .Replace("{price}", "999", StringComparison.Ordinal);
                    allLines.Add(($"cust:{cust.Id}#post{idx++}", ShopTheme.QuoteSpeech(expanded)));
                }
            }
        }

        var nt = Session.Data.NarrativeTexts;
        int ntIdx = 0;
        foreach (var tmpl in new[] { nt.DefaultBuyGreetingTemplate, nt.DefaultSellGreetingTemplate }
                     .Where(s => !string.IsNullOrWhiteSpace(s)))
        {
            var expanded = tmpl
                .Replace("{item}", longestItemName, StringComparison.Ordinal)
                .Replace("{price}", "999", StringComparison.Ordinal);
            allLines.Add(($"narrative#greet{ntIdx++}", ShopTheme.QuoteSpeech(expanded)));
        }
        foreach (var seq in nt.DefaultSellAcceptedLines
                     .Concat(nt.DefaultBuyAcceptedLines)
                     .Concat(nt.DefaultSellDeclinedLines)
                     .Concat(nt.DefaultBuyDeclinedLines))
        {
            foreach (var line in seq)
            {
                allLines.Add(($"narrative#post{ntIdx++}", ShopTheme.QuoteSpeech(line)));
            }
        }

        if (!_ctx.AssertCheck(
                dialogueNodeCount >= 590 && allLines.Count >= 780,
                $"Collected full dialogue & template corpus (nodes={dialogueNodeCount}, total={allLines.Count})")) return false;

        var lbl = ShopView.DialogueLabel;
        var vp = ShopView.GetViewportRect().Size;
        var counterNode = ShopView.FindChild("WoodenCounter", owned: false) as Control;

        foreach (var (preset, expectedPx) in new[]
                 {
                     (DialogueFontSizePreset.Normal, 20),
                     (DialogueFontSizePreset.Large, 23)
                 })
        {
            SettingsService.Update(s => s.DialogueFontSize = preset);
            await _ctx.WaitFrames(2);

            if (!_ctx.AssertCheck(
                    ShopView.CurrentDialogueFontSizePx == expectedPx && lbl.Size.X > 600f,
                    $"DialogueLabel active at {preset} ({expectedPx}px, width={lbl.Size.X:F1}px)")) return false;

            var fixedSize = ShopView.DialogueWindowGlobalRect.Size;
            var violations = new List<string>();
            foreach (var (key, rendered) in allLines)
            {
                ShopView.SetDialoguePreviewTextForCapture(rendered);
                int lineCount = lbl.GetLineCount();
                int visibleLines = lbl.GetVisibleLineCount();
                int maxLines = lbl.MaxLinesVisible;
                if (lineCount < 1 || lineCount > maxLines || visibleLines != lineCount)
                {
                    violations.Add($"{key} ({lineCount}L, vis={visibleLines}, max={maxLines})");
                }
            }

            if (!_ctx.AssertCheck(
                    violations.Count == 0,
                    $"Zero silent clipping across {allLines.Count} lines @ {expectedPx}px (violations={violations.Count}: {string.Join("; ", violations.Take(8))})"))
            {
                return false;
            }

            if (!_ctx.AssertCheck(
                    (ShopView.DialogueWindowGlobalRect.Size - fixedSize).Length() < 1f &&
                    IsRectInViewport(ShopView.DialogueWindowGlobalRect, vp) &&
                    (counterNode is null || !RectsOverlap(ShopView.DialogueWindowGlobalRect, GetScreenRect(counterNode))),
                    $"Dialogue window size and non-overlap hold steady @ {expectedPx}px"))
            {
                return false;
            }
        }

        // Positive + negative control for FitDialogueLabelToBox() safety valve at Large (23px)
        SettingsService.Update(s => s.DialogueFontSize = DialogueFontSizePreset.Large);
        await _ctx.WaitFrames(2);
        var fixedLargeSize = ShopView.DialogueWindowGlobalRect.Size;

        const string stress110 =
            "老爷子让我给你捎句话，知道你在城里做过酒店前台，讲究照章办事，可在这老街上还是照他定下的明码实价来，街坊们才敢常来常往。他说这十五天不图你挣大钱，只要水电不断档、把铺子照应稳当就算立功，顺便再多加十几个字测四行截断。";
        int raw23Lines;
        using (var tp = new TextParagraph
               {
                   Width = lbl.Size.X,
                   BreakFlags = TextServer.LineBreakFlag.Mandatory | TextServer.LineBreakFlag.WordBound | TextServer.LineBreakFlag.Adaptive
               })
        {
            tp.AddString(stress110, ShopTheme.FontNarrative, 23);
            raw23Lines = tp.GetLineCount();
        }
        if (!_ctx.AssertCheck(raw23Lines > 3, $"Positive control: 104-char stress line wraps to >3 lines at raw 23px (got {raw23Lines}L)")) return false;

        ShopView.SetDialoguePreviewTextForCapture(stress110);
        int fittedLines = lbl.GetLineCount();
        int fittedVis = lbl.GetVisibleLineCount();
        int fittedMax = lbl.MaxLinesVisible;
        int fittedFontPx = lbl.GetThemeFontSize("font_size");
        if (!_ctx.AssertCheck(
                fittedLines <= fittedMax &&
                fittedVis == fittedLines &&
                (fittedFontPx < 23 || fittedMax == 4) &&
                (ShopView.DialogueWindowGlobalRect.Size - fixedLargeSize).Length() < 1f,
                $"FitDialogueLabelToBox prevents clipping on 104-char stress line without resizing window (lines={fittedLines}, vis={fittedVis}, max={fittedMax}, fontPx={fittedFontPx})"))
        {
            return false;
        }

        SettingsService.Update(s => s.DialogueFontSize = DialogueFontSizePreset.Normal);
        await _ctx.WaitFrames(2);
        return true;
    }

    private async System.Threading.Tasks.Task<bool> VerifyStorageOverflowRecoveryAsync()
    {
        OverlaysView.ForceClose();
        SettingsView.Close();
        SaveLoadView.Close();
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
        Session.State.MemorialItems.Clear();

        // Deterministically pack 6x5 cabinet (30/30 cells: 6x working_radio 2x2 in rows 0..3 + 6x enamel_mug 1x1 in row 4)
        // and 3x3 counter (9/9 cells: stamp_album 2x2 + thermos 1x2 + comic_book 2x1 + milk_candy 1x1) with zero gaps
        foreach (var (gx, gy) in new[] { (0, 0), (2, 0), (4, 0), (0, 2), (2, 2), (4, 2) })
        {
            Session.Economy.TryAddItemToWarehouse(Session.State, Session.Data, "working_radio", out var radio);
            Session.State.StoragePlacements[radio!.InstanceId] = new StoragePlacement { Area = "cabinet", X = gx, Y = gy };
        }
        for (int gx = 0; gx < 6; gx++)
        {
            Session.Economy.TryAddItemToWarehouse(Session.State, Session.Data, "enamel_mug", out var mug);
            Session.State.StoragePlacements[mug!.InstanceId] = new StoragePlacement { Area = "cabinet", X = gx, Y = 4 };
        }
        Session.State.PendingDeliveryItemIds.Add("stamp_album");
        Session.State.StoragePlacements["pending:stamp_album#0"] = new StoragePlacement { Area = "counter", X = 0, Y = 0 };
        Session.State.PendingDeliveryItemIds.Add("thermos");
        Session.State.StoragePlacements["pending:thermos#0"] = new StoragePlacement { Area = "counter", X = 2, Y = 0 };
        Session.State.PendingDeliveryItemIds.Add("comic_book");
        Session.State.StoragePlacements["pending:comic_book#0"] = new StoragePlacement { Area = "counter", X = 0, Y = 2 };
        Session.State.PendingDeliveryItemIds.Add("milk_candy");
        Session.State.StoragePlacements["pending:milk_candy#0"] = new StoragePlacement { Area = "counter", X = 2, Y = 2 };

        // Append 2 genuine unplaced overflow items into PendingDeliveryItemIds
        Session.State.PendingDeliveryItemIds.Add("cloth_shoes"); // 2x1 overflow
        Session.State.PendingDeliveryItemIds.Add("vegetables");  // 1x1 overflow

        Session.State.Phase = GamePhase.CustomerServe;
        Session.State.Period = DayPeriod.Forenoon;
        Session.State.Moment = PhaseMoment.During;
        Session.State.DayQuota = 4;
        Session.State.CurrentVisit = new CustomerVisit
        {
            VisitId = "smoke_overflow_visit",
            QueueSlot = 1,
            CustomerId = "npc_male_001",
            Kind = VisitKind.TradeSellToShop,
            OfferItemId = "flashlight"
        };
        Session.LoadState(Session.State);
        await _ctx.WaitFrames(2);

        var overflowBtn = ShopView.OverflowButton;
        if (!_ctx.AssertCheck(
                overflowBtn is { Visible: true } &&
                overflowBtn.Name == "StorageOverflowButton" &&
                overflowBtn.Text == "待整理 2" &&
                !ShopView.CabinetBoard.Interaction.Layout.CanReceive("flashlight"),
                $"Full 6x5 + 3x3 storage displays '待整理 2' and blocks receiving (visible={overflowBtn?.Visible}, text='{overflowBtn?.Text}')"))
        {
            return false;
        }

        // Verify drag trash zone is hidden when idle and enforces keepsake/offer discard rules
        var trashZone = ShopView.FindChild("CabinetDragTrashZone", owned: false) as Control;
        if (!_ctx.AssertCheck(
                trashZone is { Visible: false } &&
                !trashZone._CanDropData(Vector2.Zero, Variant.From("memorial:memorial_snow_globe")) &&
                !trashZone._CanDropData(Vector2.Zero, Variant.From("offer:smoke_overflow_visit")),
                "CabinetDragTrashZone stays hidden when idle and rejects keepsakes and customer offers"))
        {
            return false;
        }

        // Path 1: StorageOverflowButton stays passive (Inventory overlay removed) and exposes pending names in tooltip
        overflowBtn!.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(2);
        if (!_ctx.AssertCheck(
                !OverlaysView.IsOpen &&
                overflowBtn.TooltipText.Contains("千层底手工布鞋", StringComparison.Ordinal) &&
                overflowBtn.TooltipText.Contains("新鲜蔬菜", StringComparison.Ordinal),
                $"StorageOverflowButton stays passive without opening deleted Inventory overlay (tooltip='{overflowBtn.TooltipText}')"))
        {
            return false;
        }

        // Path 2: ItemDetailCard 2-click discard on cabinet working_radio (2x2) frees 4 cells and auto-drains BOTH overflow items
        var cab = ShopView.CabinetBoard;
        var radioEntry = cab.Interaction.Layout.Entries.FirstOrDefault(e =>
            !e.IsOffer &&
            e.ItemId == "working_radio" &&
            Session.State.StoragePlacements.TryGetValue(e.Key, out var sp) &&
            sp.Area == "cabinet");
        if (!_ctx.AssertCheck(radioEntry is not null, "Cabinet contains working_radio for ItemDetailCard discard")) return false;

        if (!_ctx.AssertCheck(trashZone!._CanDropData(Vector2.Zero, Variant.From(radioEntry!.Key)), "CabinetDragTrashZone accepts owned warehouse item key")) return false;

        var radioCenter = cab.GetGlobalRect().Position + cab.ItemRect(radioEntry.Key).GetCenter();
        _ctx.PushMouseClick(radioCenter, MouseButton.Left);
        await _ctx.WaitFrames(2);
        var detailDiscardBtn = ShopView.ItemDetailCard.FindChild("ItemDetailDiscardButton", owned: false) as Button;
        if (!_ctx.AssertCheck(
                ShopView.IsItemDetailOpen &&
                detailDiscardBtn is not null &&
                detailDiscardBtn.IsVisibleInTree() &&
                detailDiscardBtn.Text == "丢弃",
                $"ItemDetailCard displays '丢弃' button for owned tradable item (text='{detailDiscardBtn?.Text}')"))
        {
            return false;
        }

        int radiosBeforeDetail = Session.Economy.GetItemCount(Session.State, "working_radio");
        Sfx.ClearRecentPlayed();
        detailDiscardBtn!.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(1);
        if (!_ctx.AssertCheck(
                detailDiscardBtn.Text == "确认丢弃" &&
                Sfx.RecentPlayed.Contains(SfxId.UiArm) &&
                Session.Economy.GetItemCount(Session.State, "working_radio") == radiosBeforeDetail,
                "First ItemDetailCard discard click arms '确认丢弃'"))
        {
            return false;
        }

        Sfx.ClearRecentPlayed();
        detailDiscardBtn.EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(2);
        if (!_ctx.AssertCheck(
                Sfx.RecentPlayed.Contains(SfxId.TradeDecline) &&
                !ShopView.IsItemDetailOpen &&
                Session.Economy.GetItemCount(Session.State, "working_radio") == radiosBeforeDetail - 1 &&
                Session.Economy.GetItemCount(Session.State, "cloth_shoes") == 1 &&
                Session.Economy.GetItemCount(Session.State, "vegetables") == 1 &&
                !ShopView.CabinetBoard.Interaction.Layout.UnplacedEntries.Any(e => !e.IsOffer) &&
                !overflowBtn.Visible &&
                ShopView.CabinetBoard.Interaction.Layout.CanReceive("enamel_mug") &&
                History.Entries.Any(e => e.Kind == LogEntryKind.Trade && e.Text.Contains("已丢弃", StringComparison.Ordinal)),
                $"Second ItemDetailCard discard frees 2x2 cells, auto-drains overflow onto cabinet, and clears overflow indicator (visible={overflowBtn.Visible})"))
        {
            return false;
        }

        // Path 3: Keepsake memorial placed onto freed cell hides discard action in ItemDetailCard
        Session.Economy.AddMemorial(Session.State, "memorial_snow_globe");
        ShopView.Refresh();
        await _ctx.WaitFrames(2);
        var snowEntry = cab.Interaction.Layout.Entries.FirstOrDefault(e => e.ItemId == "memorial_snow_globe");
        if (!_ctx.AssertCheck(snowEntry is not null, "Memorial snow globe placed onto freed cabinet cell")) return false;
        var snowCenter = cab.GetGlobalRect().Position + cab.ItemRect(snowEntry!.Key).GetCenter();
        _ctx.PushMouseClick(snowCenter, MouseButton.Left);
        await _ctx.WaitFrames(2);
        var keepsakeDiscardBtn = ShopView.ItemDetailCard.FindChild("ItemDetailDiscardButton", owned: false) as Button;
        bool keepsakeSafe = _ctx.AssertCheck(
            ShopView.IsItemDetailOpen &&
            (keepsakeDiscardBtn is null || !keepsakeDiscardBtn.IsVisibleInTree()) &&
            Session.Economy.HasMemorial(Session.State, "memorial_snow_globe"),
            "ItemDetailCard hides discard action for non-sellable keepsakes");
        ShopView.DismissItemDetail(playSfx: false);
        return keepsakeSafe;
    }

    private async System.Threading.Tasks.Task<bool> VerifyBgmPlayerTransitionsAsync()
    {
        // 1. Mood resolution matrix across all phases, periods, and somber dialogues
        if (!_ctx.AssertCheck(
                BgmPlayer.ResolveMood(GamePhase.Title, DayPeriod.Morning) == BgmMood.Title &&
                BgmPlayer.ResolveMood(GamePhase.MorningBriefing, DayPeriod.Morning) == BgmMood.Day &&
                BgmPlayer.ResolveMood(GamePhase.CustomerServe, DayPeriod.Forenoon) == BgmMood.Day &&
                BgmPlayer.ResolveMood(GamePhase.CustomerServe, DayPeriod.Afternoon) == BgmMood.Day &&
                BgmPlayer.ResolveMood(GamePhase.CustomerServe, DayPeriod.Closing) == BgmMood.Night &&
                BgmPlayer.ResolveMood(GamePhase.ClosingSettlement, DayPeriod.Closing) == BgmMood.Night &&
                BgmPlayer.ResolveMood(GamePhase.AfterHours, DayPeriod.Night) == BgmMood.Night &&
                BgmPlayer.ResolveMood(GamePhase.GoodEnding, DayPeriod.Night) == BgmMood.GoodEnding &&
                BgmPlayer.ResolveMood(GamePhase.Bankruptcy, DayPeriod.Closing) == BgmMood.QuietNight &&
                BgmPlayer.ResolveMood(GamePhase.CustomerServe, DayPeriod.Forenoon, "sq1_day6", "somber") == BgmMood.Somber &&
                BgmPlayer.ResolveMood(GamePhase.CustomerServe, DayPeriod.Afternoon, "sq2_du_day3", "somber") == BgmMood.Somber,
                "BgmPlayer.ResolveMood maps all phases, periods, and somber dialogues accurately"))
        {
            return false;
        }

        BgmPlayer.FadeDurationOverride = 0.24f;
        try
        {
            // 2. Establish steady Day state
            BgmPlayer.SetDialogueDucking(false);
            BgmPlayer.SetMood(BgmMood.Day);
            await _ctx.WaitUntil(() => !BgmPlayer.IsFading);
            await _ctx.WaitFrames(2);

            var daySteady = BgmPlayer.GetDebugSnapshot();
            int dayBgmCount = (daySteady.BgmAPlaying ? 1 : 0) + (daySteady.BgmBPlaying ? 1 : 0);
            int dayAmbCount = (daySteady.AmbAPlaying ? 1 : 0) + (daySteady.AmbBPlaying ? 1 : 0);
            if (!_ctx.AssertCheck(
                    daySteady.Mood == BgmMood.Day &&
                    !daySteady.FadeRunning &&
                    dayBgmCount == 1 &&
                    dayAmbCount == 1,
                    $"Day steady state has exactly 1 BGM + 1 Ambience playing (bgm={dayBgmCount}, amb={dayAmbCount})"))
            {
                return false;
            }

            bool dayWasBgmA = daySteady.BgmAPlaying;
            bool dayWasAmbA = daySteady.AmbAPlaying;
            float oldBgmStartDb = dayWasBgmA ? daySteady.BgmADb : daySteady.BgmBDb;
            float oldAmbStartDb = dayWasAmbA ? daySteady.AmbADb : daySteady.AmbBDb;

            // 3. Crossfade Day -> Night: verify BOTH old BGM and old Ambience fade out IN PARALLEL (regression for .Chain() bug)
            BgmPlayer.SetMood(BgmMood.Night);
            await _ctx.Host.ToSignal(_ctx.Host.GetTree().CreateTimer(0.11), SceneTreeTimer.SignalName.Timeout);

            var mid = BgmPlayer.GetDebugSnapshot();
            float oldBgmMidDb = dayWasBgmA ? mid.BgmADb : mid.BgmBDb;
            float oldAmbMidDb = dayWasAmbA ? mid.AmbADb : mid.AmbBDb;
            bool newBgmMidPlaying = dayWasBgmA ? mid.BgmBPlaying : mid.BgmAPlaying;
            bool newAmbMidPlaying = dayWasAmbA ? mid.AmbBPlaying : mid.AmbAPlaying;
            if (!_ctx.AssertCheck(
                    mid.Mood == BgmMood.Night &&
                    newBgmMidPlaying &&
                    newAmbMidPlaying &&
                    oldBgmMidDb < oldBgmStartDb - 2.0f &&
                    oldAmbMidDb < oldAmbStartDb - 2.0f,
                    $"Day->Night midpoint fades BOTH old BGM ({oldBgmStartDb:F1}->{oldBgmMidDb:F1}dB) and old Ambience ({oldAmbStartDb:F1}->{oldAmbMidDb:F1}dB) in parallel"))
            {
                return false;
            }

            // Wait for crossfade completion: BOTH old tracks must stop cleanly
            await _ctx.WaitUntil(() => !BgmPlayer.IsFading);
            await _ctx.WaitFrames(2);
            var nightDone = BgmPlayer.GetDebugSnapshot();
            bool oldBgmStillPlaying = dayWasBgmA ? nightDone.BgmAPlaying : nightDone.BgmBPlaying;
            bool oldAmbStillPlaying = dayWasAmbA ? nightDone.AmbAPlaying : nightDone.AmbBPlaying;
            int nightBgmCount = (nightDone.BgmAPlaying ? 1 : 0) + (nightDone.BgmBPlaying ? 1 : 0);
            int nightAmbCount = (nightDone.AmbAPlaying ? 1 : 0) + (nightDone.AmbBPlaying ? 1 : 0);
            if (!_ctx.AssertCheck(
                    !nightDone.FadeRunning &&
                    !oldBgmStillPlaying &&
                    !oldAmbStillPlaying &&
                    nightBgmCount == 1 &&
                    nightAmbCount == 1,
                    $"Day->Night completion stops both old BGM and old Ambience cleanly (bgm={nightBgmCount}, amb={nightAmbCount})"))
            {
                return false;
            }

            // 4. Rapid mood thrashing (anti-ghost track race test)
            BgmPlayer.SetMood(BgmMood.Day);
            await _ctx.Host.ToSignal(_ctx.Host.GetTree().CreateTimer(0.06), SceneTreeTimer.SignalName.Timeout);
            BgmPlayer.SetMood(BgmMood.Night);
            await _ctx.Host.ToSignal(_ctx.Host.GetTree().CreateTimer(0.06), SceneTreeTimer.SignalName.Timeout);
            BgmPlayer.SetMood(BgmMood.QuietNight);
            await _ctx.Host.ToSignal(_ctx.Host.GetTree().CreateTimer(0.06), SceneTreeTimer.SignalName.Timeout);
            BgmPlayer.SetMood(BgmMood.Day);
            await _ctx.WaitUntil(() => !BgmPlayer.IsFading);
            await _ctx.WaitFrames(2);

            var thrashDone = BgmPlayer.GetDebugSnapshot();
            int thrashBgmCount = (thrashDone.BgmAPlaying ? 1 : 0) + (thrashDone.BgmBPlaying ? 1 : 0);
            int thrashAmbCount = (thrashDone.AmbAPlaying ? 1 : 0) + (thrashDone.AmbBPlaying ? 1 : 0);
            if (!_ctx.AssertCheck(
                    thrashDone.Mood == BgmMood.Day &&
                    !thrashDone.FadeRunning &&
                    thrashBgmCount == 1 &&
                    thrashAmbCount == 1,
                    $"Rapid mood switching leaves zero ghost tracks (bgm={thrashBgmCount}, amb={thrashAmbCount})"))
            {
                return false;
            }

            // 5. GameRoot integration: story dialogue ducking + sq1_day6 / sq2_du_day3 Somber mood
            Session.StartNewGame(1995);
            Session.OpenShopForToday(); // Day 1 opening story dialogue (warm)
            await _ctx.WaitFrames(2);
            if (!_ctx.AssertCheck(
                    BgmPlayer.CurrentMood == BgmMood.Day && BgmPlayer.IsDialogueDucked,
                    $"Regular daytime story dialogue keeps Day mood with dialogue ducking active (mood={BgmPlayer.CurrentMood}, ducked={BgmPlayer.IsDialogueDucked})"))
            {
                return false;
            }

            foreach (var (dlgId, custId) in new[] { ("sq1_day6", "customer_oldman_son"), ("sq2_du_day3", "customer_du_ziyin") })
            {
                Session.State.Phase = GamePhase.CustomerServe;
                Session.State.Period = DayPeriod.Forenoon;
                Session.State.Moment = PhaseMoment.During;
                Session.State.CurrentVisit = new CustomerVisit
                {
                    VisitId = $"smoke_bgm_{dlgId}",
                    QueueSlot = 1,
                    CustomerId = custId,
                    Kind = VisitKind.StoryDialogue,
                    DialogueId = dlgId
                };
                Session.State.ActiveDialogueNodeId = null;
                Session.LoadState(Session.State);
                await _ctx.WaitFrames(2);
                if (!_ctx.AssertCheck(
                        BgmPlayer.CurrentMood == BgmMood.Somber && !BgmPlayer.IsDialogueDucked,
                        $"Dialogue '{dlgId}' switches BGM to Somber without double-ducking (mood={BgmPlayer.CurrentMood}, ducked={BgmPlayer.IsDialogueDucked})"))
                {
                    return false;
                }
            }

            // Return to ordinary trade visit -> restores Day mood & clears dialogue ducking
            Session.State.CurrentVisit = new CustomerVisit
            {
                VisitId = "smoke_bgm_trade_restore",
                QueueSlot = 2,
                CustomerId = "npc_male_001",
                Kind = VisitKind.TradeSellToShop,
                OfferItemId = "enamel_mug"
            };
            Session.State.ActiveDialogueNodeId = null;
            Session.LoadState(Session.State);
            await _ctx.WaitFrames(2);
            return _ctx.AssertCheck(
                BgmPlayer.CurrentMood == BgmMood.Day && !BgmPlayer.IsDialogueDucked,
                $"Leaving story dialogue restores Day mood and clears ducking (mood={BgmPlayer.CurrentMood}, ducked={BgmPlayer.IsDialogueDucked})");
        }
        finally
        {
            BgmPlayer.FadeDurationOverride = null;
        }
    }

    private async System.Threading.Tasks.Task<bool> VerifyViewportBoundsAndUiComplianceAsync()
    {
        var vp = _ctx.Host.GetViewportRect().Size;
        if (!_ctx.AssertCheck(MathF.Abs(vp.X - 1280f) <= 2f && MathF.Abs(vp.Y - 720f) <= 2f, $"Expected 1280x720 viewport (got {vp})")) return false;

        // 1. ShopView main layout + ChoiceOverlay + TradeFeed + 4-corner ItemDetailCard bounds & zero overlap
        OverlaysView.ForceClose();
        SettingsView.Close();
        SaveLoadView.Close();
        TitleView.Visible = false;
        EndingView.Visible = false;
        ShopView.Visible = true;
        ShopView.InstantTextMode = true;

        Session.StartNewGame(1995);
        Session.OpenShopForToday();
        await _ctx.WaitFrames(2);
        // Advance to choice node 'father_words' so ChoiceOverlay is visible, and emit a toast so TradeFeed is populated
        Session.AdvanceDialogue();
        ShopView.ShowQuickStatusToast("流水核验", SessionNotificationKind.Info);
        await _ctx.WaitFrames(2);

        var cashRect = GetScreenRect((Control)ShopView.FindChild("FloatingCash", owned: false));
        var feedRect = ShopView.TradeFeedGlobalRect;
        var cabHeaderRect = ShopView.CabinetHeaderGlobalRect;
        var clockRect = GetScreenRect((Control)ShopView.FindChild("CarvedShopClock", owned: false));
        var wallRackRect = ShopView.WallRackGlobalRect;
        var counterRect = GetScreenRect((Control)ShopView.FindChild("WoodenCounter", owned: false));
        var tradeBtnRect = GetScreenRect((Control)ShopView.FindChild("CounterTradeButton", owned: false));
        var declineBtnRect = GetScreenRect((Control)ShopView.FindChild("CounterDeclineButton", owned: false));
        var footerRect = ShopView.FooterGlobalRect;
        var avgRect = ShopView.DialogueWindowGlobalRect;
        var nameplateRect = GetScreenRect((Control)ShopView.FindChild("SpeakerNameplate", owned: false));
        var choiceRect = ShopView.ChoiceOverlayGlobalRect;

        var shopNamedRects = new (string Name, Rect2 Rect)[]
        {
            ("FloatingCash", cashRect),
            ("TradeFeed", feedRect),
            ("CabinetHeader", cabHeaderRect),
            ("CarvedShopClock", clockRect),
            ("WallRack", wallRackRect),
            ("WoodenCounter", counterRect),
            ("CounterTradeButton", tradeBtnRect),
            ("CounterDeclineButton", declineBtnRect),
            ("Footer", footerRect),
            ("AvgDialogueWindow", avgRect),
            ("SpeakerNameplate", nameplateRect),
            ("ChoiceOverlay", choiceRect)
        };
        foreach (var (name, rect) in shopNamedRects)
        {
            if (!_ctx.AssertCheck(IsRectInViewport(rect, vp), $"ShopView.{name} inside 1280x720 viewport (rect={rect})")) return false;
        }

        var shopNonOverlapPairs = new (string AName, Rect2 A, string BName, Rect2 B)[]
        {
            ("FloatingCash", cashRect, "TradeFeed", feedRect),
            ("FloatingCash", cashRect, "CabinetHeader", cabHeaderRect),
            ("FloatingCash", cashRect, "WallRack", wallRackRect),
            ("FloatingCash", cashRect, "WoodenCounter", counterRect),
            ("FloatingCash", cashRect, "AvgDialogueWindow", avgRect),
            ("CabinetHeader", cabHeaderRect, "TradeFeed", feedRect),
            ("CabinetHeader", cabHeaderRect, "ChoiceOverlay", choiceRect),
            ("CabinetHeader", cabHeaderRect, "WallRack", wallRackRect),
            ("CabinetHeader", cabHeaderRect, "Footer", footerRect),
            ("WallRack", wallRackRect, "WoodenCounter", counterRect),
            ("WallRack", wallRackRect, "Footer", footerRect),
            ("WallRack", wallRackRect, "AvgDialogueWindow", avgRect),
            ("WallRack", wallRackRect, "ChoiceOverlay", choiceRect),
            ("WoodenCounter", counterRect, "Footer", footerRect),
            ("WoodenCounter", counterRect, "AvgDialogueWindow", avgRect),
            ("CounterTradeButton", tradeBtnRect, "CounterDeclineButton", declineBtnRect),
            ("ChoiceOverlay", choiceRect, "AvgDialogueWindow", avgRect),
            ("ChoiceOverlay", choiceRect, "SpeakerNameplate", nameplateRect),
            ("ChoiceOverlay", choiceRect, "TradeFeed", feedRect)
        };
        foreach (var (aName, aRect, bName, bRect) in shopNonOverlapPairs)
        {
            if (!_ctx.AssertCheck(!RectsOverlap(aRect, bRect), $"ShopView zero overlap: {aName} ({aRect}) vs {bName} ({bRect})")) return false;
        }

        if (!AssertNoExplanatoryUiCopy(ShopView, "ShopView", skipDialogueBody: true)) return false;

        // 2. ItemDetailCard 4-corner cabinet + counter bounds & zero overlap with clicked item
        Session.State.WarehouseItems.Clear();
        Session.State.CounterItem = null;
        Session.State.PendingDeliveryItemIds.Clear();
        Session.State.StoragePlacements.Clear();
        var cornerSpecs = new (string Area, int X, int Y)[]
        {
            ("cabinet", 0, 0),
            ("cabinet", StorageLayout.CabinetColumns - 1, 0),
            ("cabinet", 0, StorageLayout.CabinetRowCount - 1),
            ("cabinet", StorageLayout.CabinetColumns - 1, StorageLayout.CabinetRowCount - 1),
            ("counter", 0, 0),
            ("counter", StorageLayout.CounterColumns - 1, StorageLayout.CounterRows - 1)
        };
        var cornerKeys = new List<(string Label, StorageBoard Board, string Key)>();
        foreach (var (area, gx, gy) in cornerSpecs)
        {
            Session.Economy.TryAddItemToWarehouse(Session.State, Session.Data, "enamel_mug", out var placed);
            Session.State.StoragePlacements[placed!.InstanceId] = new StoragePlacement { Area = area, X = gx, Y = gy };
            cornerKeys.Add(($"{area}({gx},{gy})", area == "cabinet" ? ShopView.CabinetBoard : ShopView.CounterBoard, placed.InstanceId));
        }
        ShopView.Refresh();
        await _ctx.WaitFrames(2);

        foreach (var (label, board, key) in cornerKeys)
        {
            var localRect = board.ItemRect(key);
            var itemGlobal = new Rect2(board.GetGlobalRect().Position + localRect.Position, localRect.Size);
            _ctx.PushMouseClick(itemGlobal.GetCenter(), MouseButton.Left);
            await _ctx.WaitFrames(2);
            var cardRect = ShopView.ItemDetailGlobalRect;
            if (!_ctx.AssertCheck(
                    ShopView.IsItemDetailOpen &&
                    IsRectInViewport(cardRect, vp) &&
                    !RectsOverlap(cardRect, itemGlobal),
                    $"ItemDetailCard at {label} stays inside 1280x720 without overlapping item (card={cardRect}, item={itemGlobal})"))
            {
                return false;
            }
            ShopView.DismissItemDetail(playSfx: false);
            await _ctx.WaitFrames(1);
        }

        // 3. OverlaysView remaining 3 modes (viewport bounds, unified torn-paper Backlog, frameless Close icon, zero nested boxes)
        Rect2? commissionsSize = null;
        Rect2? commissionsCloseRect = null;
        Rect2? commissionsRuleRect = null;
        foreach (var mode in new[] { OverlayMode.Commissions, OverlayMode.Backlog, OverlayMode.Settlement })
        {
            if (mode == OverlayMode.Settlement)
            {
                Session.State.Phase = GamePhase.ClosingSettlement;
                Session.State.TodaySettlementApplied = true;
            }
            OverlaysView.Open(mode);
            await _ctx.WaitFrames(2);
            var modalRect = OverlaysView.ModalCardGlobalRect;
            if (!_ctx.AssertCheck(IsRectInViewport(modalRect, vp), $"OverlaysView.{mode} inside 1280x720 viewport (rect={modalRect})")) return false;
            if (mode == OverlayMode.Commissions)
            {
                commissionsSize = modalRect;
                commissionsCloseRect = (OverlaysView.FindChild("OverlayCloseButton", owned: false) as Control)?.GetGlobalRect();
                commissionsRuleRect = (OverlaysView.FindChild("OverlayHeaderRule", owned: false) as Control)?.GetGlobalRect();
                // Verify per-recipe daily limit ('今日已派') and total daily limit ('今日已满' + '今日 3/3') render in UI
                int savedDay = Session.State.Day;
                var savedPhase = Session.State.Phase;
                var savedActive = new List<ActiveCommission>(Session.State.ActiveCommissions);
                Session.State.Phase = GamePhase.MorningBriefing;
                Session.State.ActiveCommissions.Clear();
                Session.State.ActiveCommissions.Add(new ActiveCommission { InstanceId = "ui_lim_1", RecipeId = "comm_cloth_shoes", StartDay = savedDay, DueDay = savedDay + 1 });
                OverlaysView.Refresh();
                await _ctx.WaitFrames(1);
                var q1 = OverlaysView.FindChild("CommissionQuotaLabel", owned: false) as Label;
                var shoesBtn1 = OverlaysView.FindChild("CommissionDispatchButton_comm_cloth_shoes", owned: false) as Button;
                if (!_ctx.AssertCheck(
                        q1?.Text == "今日 1/3" &&
                        shoesBtn1 is { Disabled: true, Text: "今日已派" },
                        $"Commissions UI shows '今日 1/3' and disables dispatched recipe as '今日已派' (q='{q1?.Text}', btn='{shoesBtn1?.Text}')"))
                {
                    return false;
                }

                Session.State.ActiveCommissions.Add(new ActiveCommission { InstanceId = "ui_lim_2", RecipeId = "comm_fix_radio", StartDay = savedDay, DueDay = savedDay + 2 });
                Session.State.ActiveCommissions.Add(new ActiveCommission { InstanceId = "ui_lim_3", RecipeId = "comm_baijiu_restock", StartDay = savedDay, DueDay = savedDay + 1 });
                OverlaysView.Refresh();
                await _ctx.WaitFrames(1);
                var q3 = OverlaysView.FindChild("CommissionQuotaLabel", owned: false) as Label;
                var lampBtn3 = OverlaysView.FindChild("CommissionDispatchButton_comm_refurb_lamp", owned: false) as Button;
                if (!_ctx.AssertCheck(
                        q3?.Text == "今日 3/3" &&
                        lampBtn3 is { Disabled: true, Text: "今日已满" },
                        $"Commissions UI shows '今日 3/3' and disables remaining recipes as '今日已满' (q='{q3?.Text}', btn='{lampBtn3?.Text}')"))
                {
                    return false;
                }

                Session.State.ActiveCommissions.Clear();
                Session.State.ActiveCommissions.AddRange(savedActive);
                Session.State.Phase = savedPhase;
                OverlaysView.Refresh();
                await _ctx.WaitFrames(1);
            }
            if (mode == OverlayMode.Backlog && commissionsSize is { } commRect)
            {
                var backlogCloseRect = (OverlaysView.FindChild("OverlayCloseButton", owned: false) as Control)?.GetGlobalRect();
                var backlogRuleRect = (OverlaysView.FindChild("OverlayHeaderRule", owned: false) as Control)?.GetGlobalRect();
                if (!_ctx.AssertCheck(
                        MathF.Abs(modalRect.Position.X - commRect.Position.X) <= 1f &&
                        MathF.Abs(modalRect.Position.Y - commRect.Position.Y) <= 1f &&
                        MathF.Abs(modalRect.Size.X - commRect.Size.X) <= 1f &&
                        MathF.Abs(modalRect.Size.Y - commRect.Size.Y) <= 1f &&
                        commissionsCloseRect is { } cClose && backlogCloseRect is { } bClose &&
                        (cClose.Position - bClose.Position).Length() <= 1f &&
                        (cClose.Size - bClose.Size).Length() <= 1f &&
                        commissionsRuleRect is { } cRule && backlogRuleRect is { } bRule &&
                        MathF.Abs(cRule.Position.Y - bRule.Position.Y) <= 1f &&
                        MathF.Abs(cRule.Size.X - bRule.Size.X) <= 1f,
                        $"Backlog shares identical frame, header rule, and close icon geometry with Commissions (backlog={modalRect}, comm={commRect})"))
                {
                    return false;
                }
                var backlogCard = OverlaysView.GetChildren()
                    .OfType<CenterContainer>()
                    .SelectMany(c => c.GetChildren().OfType<PanelContainer>())
                    .FirstOrDefault();
                if (!_ctx.AssertCheck(
                        backlogCard?.GetThemeStylebox("panel") is StyleBoxTexture,
                        $"Backlog uses unified torn-paper StyleBoxTexture (got {backlogCard?.GetThemeStylebox("panel")?.GetType().Name ?? "null"})"))
                {
                    return false;
                }
            }
            if (!AssertIconActionButtonsMargin(OverlaysView, $"OverlaysView.{mode}")) return false;
            if (mode != OverlayMode.Backlog && mode != OverlayMode.Settlement &&
                !AssertNoExplanatoryUiCopy(OverlaysView, $"OverlaysView.{mode}")) return false;
            OverlaysView.ForceClose();
            ShopView.SetActiveOverlay(OverlayMode.None);
            await _ctx.WaitFrames(1);
        }

        // 4. SettingsView across all 3 contexts (Title, InGame, Ending)
        foreach (var ctxKind in new[] { SettingsContext.Title, SettingsContext.InGame, SettingsContext.Ending })
        {
            SettingsView.Open(ctxKind, canSave: ctxKind == SettingsContext.InGame, canLoad: true, quickLoadDigest: "第 5 日 下午");
            await _ctx.WaitFrames(2);
            var settingsCard = (Control)SettingsView.FindChild("SettingsCard", owned: false);
            var settingsRect = GetScreenRect(settingsCard);
            if (!_ctx.AssertCheck(IsRectInViewport(settingsRect, vp), $"SettingsView.{ctxKind} fits inside 1280x720 viewport (rect={settingsRect})")) return false;
            if (!AssertIconActionButtonsMargin(SettingsView, $"SettingsView.{ctxKind}")) return false;
            if (!AssertNoExplanatoryUiCopy(SettingsView, $"SettingsView.{ctxKind}")) return false;
            SettingsView.Close();
            await _ctx.WaitFrames(1);
        }

        // 5. SaveLoadView in Save & Load modes with populated Quick + Auto + Manual slots
        SaveService.SaveQuick(new GameState { Day = 5, Cash = 240, Phase = GamePhase.CustomerServe, Period = DayPeriod.Afternoon });
        SaveService.SaveAuto(new GameState { Day = 4, Cash = 210, Phase = GamePhase.MorningBriefing, Period = DayPeriod.Morning });
        await _ctx.WaitFrames(1);
        foreach (var slMode in new[] { SaveLoadMode.Save, SaveLoadMode.Load })
        {
            SaveLoadView.Open(SaveLoadContext.InGame, slMode, canSave: true);
            await _ctx.WaitFrames(2);
            var slCard = (Control)SaveLoadView.FindChild("SaveLoadCard", owned: false);
            var slRect = GetScreenRect(slCard);
            if (!_ctx.AssertCheck(IsRectInViewport(slRect, vp), $"SaveLoadView.{slMode} fits inside 1280x720 viewport (rect={slRect})")) return false;
            if (!AssertIconActionButtonsMargin(SaveLoadView, $"SaveLoadView.{slMode}")) return false;
            if (!AssertNoExplanatoryUiCopy(SaveLoadView, $"SaveLoadView.{slMode}")) return false;
            SaveLoadView.Close();
            await _ctx.WaitFrames(1);
        }

        // 6. EndingView: localized _lampGlow (not fullscreen!), GoodEnding collapsed & expanded bounds, Bankruptcy lamp off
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

        var lampRect = EndingView.LampGlowGlobalRect;
        if (!_ctx.AssertCheck(
                lampRect.Size.X > 100f &&
                lampRect.Size.Y > 100f &&
                lampRect.Size.X < vp.X * 0.75f &&
                lampRect.Size.Y < vp.Y * 0.90f &&
                MathF.Abs(lampRect.GetCenter().X - vp.X * 0.5f) <= 60f &&
                EndingView.LampGlowAlpha > 0.5f,
                $"GoodEnding _lampGlow keeps localized pendant-lamp rect instead of fullscreen (rect={lampRect}, alpha={EndingView.LampGlowAlpha:F2})"))
        {
            return false;
        }
        if (!_ctx.AssertCheck(IsRectInViewport(EndingView.CardGlobalRect, vp), $"GoodEnding collapsed card inside 1280x720 (rect={EndingView.CardGlobalRect})")) return false;
        if (!AssertIconActionButtonsMargin(EndingView, "EndingView.GoodCollapsed")) return false;

        ((Button)EndingView.FindChild("EndingEpilogueToggle", owned: false)).EmitSignal(BaseButton.SignalName.Pressed);
        ((Button)EndingView.FindChild("EndingMemorialToggle", owned: false)).EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.WaitFrames(2);
        if (!_ctx.AssertCheck(IsRectInViewport(EndingView.CardGlobalRect, vp), $"GoodEnding expanded drawers card inside 1280x720 (rect={EndingView.CardGlobalRect})")) return false;
        EndingView.TryCollapseDrawers();

        Session.State.Day = 8;
        Session.State.Cash = -12;
        Session.State.Phase = GamePhase.Bankruptcy;
        EndingView.ShowEnding(Session);
        await _ctx.WaitFrames(2);
        if (!_ctx.AssertCheck(
                EndingView.LampGlowAlpha <= 0.01f &&
                IsRectInViewport(EndingView.CardGlobalRect, vp),
                $"Bankruptcy turns off _lampGlow (alpha={EndingView.LampGlowAlpha:F2}) and keeps card in 1280x720 (rect={EndingView.CardGlobalRect})"))
        {
            return false;
        }

        // 7. TitleView cover & 3 bookmark pages bounds & zero overlap
        _ctx.ShowTitle();
        await _ctx.WaitFrames(2);
        var coverNames = new[] { "StartButton", "LoadSlotsButton", "SettingsButton", "QuitButton" };
        var coverRects = coverNames
            .Select(n => (Name: n, Rect: GetScreenRect((Control)TitleView.FindChild(n, owned: false))))
            .ToList();
        foreach (var (name, rect) in coverRects)
        {
            if (!_ctx.AssertCheck(IsRectInViewport(rect, vp), $"TitleView cover {name} inside 1280x720 (rect={rect})")) return false;
        }
        for (int i = 0; i < coverRects.Count; i++)
        {
            for (int j = i + 1; j < coverRects.Count; j++)
            {
                if (!_ctx.AssertCheck(!RectsOverlap(coverRects[i].Rect, coverRects[j].Rect),
                        $"TitleView cover zero overlap: {coverRects[i].Name} vs {coverRects[j].Name}")) return false;
            }
        }
        if (!AssertNoExplanatoryUiCopy(TitleView, "TitleView.Cover")) return false;

        ((Button)TitleView.FindChild("LoadSlotsButton", owned: false)).EmitSignal(BaseButton.SignalName.Pressed);
        await _ctx.Host.ToSignal(_ctx.Host.GetTree().CreateTimer(0.45), SceneTreeTimer.SignalName.Timeout);
        var nextBtn = (Button)TitleView.FindChild("BookmarkNextPageButton", owned: false);
        var bmNames = new[]
        {
            "BookmarkPrevPageButton", "BookmarkPageLabel", "BookmarkNextPageButton",
            "BookmarkButton_1", "BookmarkButton_2", "BookmarkButton_3",
            "BookmarkConfirmButton", "BookmarkDeleteButton", "BackButton"
        };
        for (int p = 0; p < 3; p++)
        {
            var visibleControls = bmNames
                .Select(n => (Name: n, Ctrl: TitleView.FindChild(n, owned: false) as Control))
                .Where(x => x.Ctrl is not null && x.Ctrl.IsVisibleInTree())
                .Select(x => (x.Name, Rect: GetScreenRect(x.Ctrl!)))
                .ToList();
            foreach (var (name, rect) in visibleControls)
            {
                if (!_ctx.AssertCheck(IsRectInViewport(rect, vp), $"TitleView bookmark page {TitleView.CurrentBookmarkPage + 1} {name} inside 1280x720 (rect={rect})")) return false;
            }
            for (int i = 0; i < visibleControls.Count; i++)
            {
                for (int j = i + 1; j < visibleControls.Count; j++)
                {
                    if (!_ctx.AssertCheck(!RectsOverlap(visibleControls[i].Rect, visibleControls[j].Rect),
                            $"TitleView bookmark page {TitleView.CurrentBookmarkPage + 1} zero overlap: {visibleControls[i].Name} ({visibleControls[i].Rect}) vs {visibleControls[j].Name} ({visibleControls[j].Rect})"))
                    {
                        return false;
                    }
                }
            }
            nextBtn.EmitSignal(BaseButton.SignalName.Pressed);
            await _ctx.WaitFrames(2);
        }
        TitleView.TryCloseBookmarks();
        await _ctx.WaitFrames(1);

        // Restore Day 3 / Cash 222 summary state cleanly
        Session.State.Day = 3;
        Session.State.Cash = 222;
        Session.State.DayQuota = 5;
        return true;
    }

    private static Rect2 GetScreenRect(Control control)
    {
        var xform = control.GetGlobalTransformWithCanvas();
        var size = control.Size;
        var p0 = xform * Vector2.Zero;
        var p1 = xform * new Vector2(size.X, 0f);
        var p2 = xform * new Vector2(0f, size.Y);
        var p3 = xform * size;
        float minX = MathF.Min(MathF.Min(p0.X, p1.X), MathF.Min(p2.X, p3.X));
        float minY = MathF.Min(MathF.Min(p0.Y, p1.Y), MathF.Min(p2.Y, p3.Y));
        float maxX = MathF.Max(MathF.Max(p0.X, p1.X), MathF.Max(p2.X, p3.X));
        float maxY = MathF.Max(MathF.Max(p0.Y, p1.Y), MathF.Max(p2.Y, p3.Y));
        return new Rect2(minX, minY, maxX - minX, maxY - minY);
    }

    private static bool IsRectInViewport(Rect2 rect, Vector2 viewport, float tol = 1.5f) =>
        rect.Size.X > 0.5f &&
        rect.Size.Y > 0.5f &&
        rect.Position.X >= -tol &&
        rect.Position.Y >= -tol &&
        rect.End.X <= viewport.X + tol &&
        rect.End.Y <= viewport.Y + tol;

    private static bool RectsOverlap(Rect2 a, Rect2 b, float tol = 1.5f)
    {
        float left = MathF.Max(a.Position.X, b.Position.X);
        float right = MathF.Min(a.End.X, b.End.X);
        float top = MathF.Max(a.Position.Y, b.Position.Y);
        float bottom = MathF.Min(a.End.Y, b.End.Y);
        return (right - left) > tol && (bottom - top) > tol;
    }

    private bool AssertIconActionButtonsMargin(Node root, string scope)
    {
        var violations = new List<string>();
        void Walk(Node node)
        {
            if (node is ShopIcons.IconActionButton iconBtn && iconBtn.IsVisibleInTree() && iconBtn.IconVisible)
            {
                float left = iconBtn.GetThemeStylebox("normal")?.ContentMarginLeft ?? 0f;
                if (left < 30f)
                {
                    violations.Add($"{iconBtn.Name}('{iconBtn.Text}', left={left:F1})");
                }
            }
            else if (node is Button btn && btn.IsVisibleInTree() && btn.Icon is not null)
            {
                float left = btn.GetThemeStylebox("normal")?.ContentMarginLeft ?? 0f;
                if (left < 30f)
                {
                    violations.Add($"{btn.Name}('{btn.Text}', left={left:F1})");
                }
            }
            for (int i = 0; i < node.GetChildCount(); i++)
            {
                Walk(node.GetChild(i));
            }
        }
        Walk(root);
        return _ctx.AssertCheck(
            violations.Count == 0,
            $"{scope}: all visible IconActionButtons preserve ContentMarginLeft >= 30 (violations: {string.Join(", ", violations)})");
    }

    private static readonly string[] ForbiddenUiExplanationPatterns =
    {
        "开启后", "启用后", "点击即可", "按下", "快捷键", "推荐使用", "建议开启", "操作说明", "提示：", "说明："
    };

    private bool AssertNoExplanatoryUiCopy(Node root, string scope, bool skipDialogueBody = false)
    {
        var violations = new List<string>();
        void Walk(Node node)
        {
            if (skipDialogueBody && node.Name == "AvgDialogueWindow") return;
            if (node is Control ctrl && !ctrl.IsVisibleInTree()) return;
            string? text = node switch
            {
                Button b => b.Text,
                Label l => l.Text,
                _ => null
            };
            if (!string.IsNullOrWhiteSpace(text))
            {
                foreach (var pat in ForbiddenUiExplanationPatterns)
                {
                    if (text.Contains(pat, StringComparison.Ordinal))
                    {
                        violations.Add($"{node.Name}:'{text}' (matched '{pat}')");
                    }
                }
            }
            for (int i = 0; i < node.GetChildCount(); i++)
            {
                Walk(node.GetChild(i));
            }
        }
        Walk(root);
        return _ctx.AssertCheck(
            violations.Count == 0,
            $"{scope}: AGENTS.md zero-explanation UI copy check (violations: {string.Join("; ", violations)})");
    }

    private static List<string> CollectDescendantLabelTexts(Node? root)
    {
        var texts = new List<string>();
        if (root is null) return texts;
        void Walk(Node node)
        {
            if (node is Label lbl && !string.IsNullOrEmpty(lbl.Text))
            {
                texts.Add(lbl.Text);
            }
            for (int i = 0; i < node.GetChildCount(); i++)
            {
                Walk(node.GetChild(i));
            }
        }
        Walk(root);
        return texts;
    }
}
#endif
