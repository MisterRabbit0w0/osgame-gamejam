using Godot;
using Shopkeeper.Core;
using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;
using Shopkeeper.Core.Systems;

namespace Shopkeeper.GodotUI.Views;

public partial class ShopView : Control
{
    public event Action? OpenInventoryRequested;
    public event Action? OpenCommissionsRequested;
    public event Action? OpenPaperMailRequested;
    public event Action? SaveRequested;

    private GameSession _session = null!;

    private Label _dayLabel = null!;
    private Label _progressLabel = null!;
    private Label _cashLabel = null!;
    private Label _utilityLabel = null!;
    private HFlowContainer _memorialShelfBox = null!;

    private ColorRect _portraitBg = null!;
    private TextureRect _portraitTexture = null!;
    private Label _portraitGlyph = null!;
    private Label _characterNameLabel = null!;
    private Label _characterRoleLabel = null!;
    private string _lastPortraitKey = string.Empty;
    private Tween? _portraitTween;

    private VBoxContainer _interactionBox = null!;
    private Label _tickerLabel = null!;

    public void Bind(GameSession session)
    {
        _session = session;
    }

    public override void _Ready()
    {
        ShopTheme.FillParent(this);

        var bgFallback = new ColorRect { Color = ShopTheme.BgCream };
        AddChild(bgFallback);
        ShopTheme.FillParent(bgFallback);

        var shopBgTex = AssetCatalog.GetBackground("shop_bg");
        if (shopBgTex is not null)
        {
            var bgArt = new TextureRect
            {
                Texture = shopBgTex,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                MouseFilter = MouseFilterEnum.Ignore
            };
            AddChild(bgArt);
            ShopTheme.FillParent(bgArt);

            var veil = new ColorRect
            {
                Color = ShopTheme.WarmVeil,
                MouseFilter = MouseFilterEnum.Ignore
            };
            AddChild(veil);
            ShopTheme.FillParent(veil);
        }

        var rootMargin = new MarginContainer();
        rootMargin.AddThemeConstantOverride("margin_left", 18);
        rootMargin.AddThemeConstantOverride("margin_right", 18);
        rootMargin.AddThemeConstantOverride("margin_top", 14);
        rootMargin.AddThemeConstantOverride("margin_bottom", 14);
        AddChild(rootMargin);
        ShopTheme.FillParent(rootMargin);

        var rootVBox = new VBoxContainer();
        rootVBox.AddThemeConstantOverride("separation", 12);
        rootMargin.AddChild(rootVBox);

        BuildTopHud(rootVBox);
        BuildStage(rootVBox);
        BuildFooterTicker(rootVBox);
    }

    private void BuildTopHud(VBoxContainer parent)
    {
        var hudPanel = new PanelContainer();
        hudPanel.AddThemeStyleboxOverride(
            "panel",
            ShopTheme.MakePanel(ShopTheme.HudWoodBg, ShopTheme.WoodDark, 0, 10, 10, withShadow: true));
        parent.AddChild(hudPanel);

        var hbox = new HBoxContainer();
        hbox.AddThemeConstantOverride("separation", 14);
        hudPanel.AddChild(hbox);

        _dayLabel = ShopTheme.MakeTitleLabel("第 1 / 20 天", 21, ShopTheme.BgPaper);
        hbox.AddChild(_dayLabel);

        _progressLabel = ShopTheme.MakeTitleLabel("晨间备货", 17, ShopTheme.WoodLight);
        hbox.AddChild(_progressLabel);

        _cashLabel = ShopTheme.MakeTitleLabel("现金 ¥180", 21, ShopTheme.GoldAccent);
        hbox.AddChild(_cashLabel);

        _utilityLabel = ShopTheme.MakeTitleLabel("今日水电 -¥25", 15, new Color("F0C8B8"));
        hbox.AddChild(_utilityLabel);

        var spacer = new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        hbox.AddChild(spacer);

        var invBtn = new Button { Text = "货架与留念" };
        invBtn.Pressed += () => OpenInventoryRequested?.Invoke();
        hbox.AddChild(invBtn);

        var commBtn = new Button { Text = "对外委托" };
        commBtn.Pressed += () => OpenCommissionsRequested?.Invoke();
        hbox.AddChild(commBtn);

        var paperBtn = new Button { Text = "报纸与信箱" };
        ShopTheme.StylePrimaryButton(paperBtn, ShopTheme.SageGreen, ShopTheme.SageGreenHover);
        paperBtn.Pressed += () => OpenPaperMailRequested?.Invoke();
        hbox.AddChild(paperBtn);

        var saveBtn = new Button { Text = "存档" };
        saveBtn.Pressed += () => SaveRequested?.Invoke();
        hbox.AddChild(saveBtn);
    }

    private void BuildStage(VBoxContainer parent)
    {
        var mainSplit = new HBoxContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        mainSplit.AddThemeConstantOverride("separation", 16);
        parent.AddChild(mainSplit);

        // Left: Wall Memorial Display Shelf + Anime Character Portrait Stage
        var leftPanel = new PanelContainer
        {
            CustomMinimumSize = new Vector2(360, 0),
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        leftPanel.AddThemeStyleboxOverride(
            "panel",
            ShopTheme.MakePanel(ShopTheme.LeftStageBg, ShopTheme.WoodMid, 2, 12, 14, withShadow: true));
        mainSplit.AddChild(leftPanel);

        var leftVBox = new VBoxContainer();
        leftVBox.AddThemeConstantOverride("separation", 10);
        leftPanel.AddChild(leftVBox);

        var wallTitle = ShopTheme.MakeTitleLabel("店墙陈列架", 16, ShopTheme.InkMuted);
        leftVBox.AddChild(wallTitle);

        _memorialShelfBox = new HFlowContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _memorialShelfBox.AddThemeConstantOverride("h_separation", 8);
        _memorialShelfBox.AddThemeConstantOverride("v_separation", 6);
        leftVBox.AddChild(_memorialShelfBox);

        leftVBox.AddChild(new HSeparator());

        var portraitFrame = new PanelContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        portraitFrame.AddThemeStyleboxOverride("panel", ShopTheme.MakePanel(ShopTheme.BgPaper, ShopTheme.WoodMid, 2, 10, 6));
        leftVBox.AddChild(portraitFrame);

        var portraitClip = new Control
        {
            ClipContents = true,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        portraitFrame.AddChild(portraitClip);

        _portraitBg = new ColorRect
        {
            Color = ShopTheme.WoodLight
        };
        portraitClip.AddChild(_portraitBg);
        ShopTheme.FillParent(_portraitBg);

        _portraitTexture = new TextureRect
        {
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false
        };
        portraitClip.AddChild(_portraitTexture);
        ShopTheme.FillParent(_portraitTexture);

        var portraitCenter = new CenterContainer();
        portraitClip.AddChild(portraitCenter);
        ShopTheme.FillParent(portraitCenter);

        _portraitGlyph = ShopTheme.MakeTitleLabel("店", 72, Colors.White);
        portraitCenter.AddChild(_portraitGlyph);

        _characterNameLabel = ShopTheme.MakeTitleLabel("守望小铺柜台", 23, ShopTheme.WoodDark);
        _characterNameLabel.HorizontalAlignment = HorizontalAlignment.Center;
        _characterNameLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        leftVBox.AddChild(_characterNameLabel);

        _characterRoleLabel = new Label
        {
            Text = "等待开门营业",
            HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        _characterRoleLabel.AddThemeFontSizeOverride("font_size", 15);
        _characterRoleLabel.AddThemeColorOverride("font_color", ShopTheme.InkMuted);
        leftVBox.AddChild(_characterRoleLabel);

        // Right: Counter interaction desk
        var rightPanel = new PanelContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        rightPanel.AddThemeStyleboxOverride(
            "panel",
            ShopTheme.MakePanel(ShopTheme.StageCardBg, ShopTheme.WoodMid, 2, 12, 22, withShadow: true));
        mainSplit.AddChild(rightPanel);

        var scroll = new ScrollContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        rightPanel.AddChild(scroll);

        _interactionBox = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _interactionBox.AddThemeConstantOverride("separation", 14);
        scroll.AddChild(_interactionBox);
    }

    private void BuildFooterTicker(VBoxContainer parent)
    {
        var footer = new PanelContainer();
        footer.AddThemeStyleboxOverride("panel", ShopTheme.MakePanel(ShopTheme.FooterBg, ShopTheme.WoodLight, 1, 8, 9));
        parent.AddChild(footer);

        _tickerLabel = new Label
        {
            Text = "欢迎回到青山镇老街小铺。",
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        _tickerLabel.AddThemeFontSizeOverride("font_size", 15);
        _tickerLabel.AddThemeColorOverride("font_color", ShopTheme.InkDark);
        footer.AddChild(_tickerLabel);
    }

    public void Refresh()
    {
        if (_session is null) return;
        var st = _session.State;

        _dayLabel.Text = $"第 {st.Day} / {_session.Data.Config.TotalDays} 天";
        _cashLabel.Text = $"现金 ¥{st.Cash}";
        _utilityLabel.Text = $"今日水电 -¥{_session.Data.Config.DailyUtilityCost}";

        RefreshMemorialShelf(st);

        if (_session.RecentNotifications.Count > 0)
        {
            _tickerLabel.Text = "最新动态：" + _session.RecentNotifications[^1];
        }

        ClearInteractionBox();

        if (st.Phase == GamePhase.MorningBriefing)
        {
            _progressLabel.Text = "晨间备货";
            SetPortrait("__morning__", "晨", "清晨小铺", "看报收信 · 查收委托", ShopTheme.WoodMid);
            RenderMorningBriefing();
        }
        else if (st.Phase == GamePhase.CustomerServe && st.CurrentVisit is not null)
        {
            _progressLabel.Text = $"接待进度 {st.CurrentCustomerIndex + 1} / {st.TodayQueue.Count}";
            var v = st.CurrentVisit;
            var glyph = string.IsNullOrEmpty(v.DisplayName) ? "客" : v.DisplayName[..1];
            SetPortrait(v.PortraitKey, glyph, v.DisplayName, v.RoleTitle, ShopTheme.PortraitColorForKey(v.PortraitKey));

            if (v.Kind == VisitKind.StoryDialogue && _session.ActiveDialogue is not null)
            {
                RenderDialogue(_session.ActiveDialogue);
            }
            else
            {
                RenderTradeVisit(v);
            }
        }
    }

    private void RefreshMemorialShelf(GameState st)
    {
        foreach (var child in _memorialShelfBox.GetChildren())
        {
            child.QueueFree();
        }

        if (st.MemorialIds.Count == 0)
        {
            var emptyLabel = new Label
            {
                Text = "陈列架还空着，留待日后摆上街坊的念想。",
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                SizeFlagsHorizontal = SizeFlags.ExpandFill
            };
            emptyLabel.AddThemeFontSizeOverride("font_size", 14);
            emptyLabel.AddThemeColorOverride("font_color", ShopTheme.InkMuted);
            _memorialShelfBox.AddChild(emptyLabel);
            return;
        }

        foreach (var mid in st.MemorialIds)
        {
            var def = _session.Data.GetItem(mid);
            var itemName = def?.Name ?? mid;

            var plaque = new PanelContainer
            {
                TooltipText = def is not null ? $"{def.Name}：{def.Description}" : itemName
            };
            plaque.AddThemeStyleboxOverride("panel", ShopTheme.MakePanel(ShopTheme.BgPaper, ShopTheme.GoldAccent, 1, 8, 5));

            var hbox = new HBoxContainer();
            hbox.AddThemeConstantOverride("separation", 6);
            plaque.AddChild(hbox);

            hbox.AddChild(ShopTheme.MakeItemIconWidget(mid, itemName, 36, isMemorial: true));

            var lbl = new Label
            {
                Text = itemName,
                VerticalAlignment = VerticalAlignment.Center
            };
            lbl.AddThemeFontSizeOverride("font_size", 14);
            lbl.AddThemeColorOverride("font_color", ShopTheme.WoodDark);
            hbox.AddChild(lbl);

            _memorialShelfBox.AddChild(plaque);
        }
    }

    private void SetPortrait(string portraitKey, string glyph, string name, string role, Color bg)
    {
        _characterNameLabel.Text = name;
        _characterRoleLabel.Text = role;
        _portraitBg.Color = bg;

        bool changed = !string.Equals(_lastPortraitKey, portraitKey, StringComparison.Ordinal);
        _lastPortraitKey = portraitKey;

        Texture2D? tex = portraitKey == "__morning__"
            ? AssetCatalog.GetBackground("shop_bg")
            : AssetCatalog.GetCharacterPortrait(portraitKey);

        if (tex is not null)
        {
            _portraitTexture.Texture = tex;
            _portraitTexture.StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered;
            _portraitTexture.Visible = true;
            _portraitGlyph.Visible = false;

            if (changed)
            {
                if (_portraitTween is not null && GodotObject.IsInstanceValid(_portraitTween))
                {
                    _portraitTween.Kill();
                }

                if (IsInsideTree())
                {
                    _portraitTexture.Modulate = new Color(1f, 1f, 1f, 0f);
                    _portraitTween = CreateTween();
                    _portraitTween
                        .TweenProperty(_portraitTexture, "modulate:a", 1.0f, 0.24f)
                        .SetTrans(Tween.TransitionType.Cubic)
                        .SetEase(Tween.EaseType.Out);
                }
                else
                {
                    _portraitTexture.Modulate = Colors.White;
                }
            }
        }
        else
        {
            _portraitTexture.Visible = false;
            _portraitGlyph.Text = glyph;
            _portraitGlyph.Visible = true;
        }
    }

    private void ClearInteractionBox()
    {
        foreach (var child in _interactionBox.GetChildren())
        {
            child.QueueFree();
        }
    }

    private void RenderMorningBriefing()
    {
        var st = _session.State;
        var paper = _session.PressAndMail.GetTodayPaper(st, _session.Data);
        var mails = _session.PressAndMail.GetAvailableMails(st, _session.Data);
        var unreadMails = mails.Count(m => !st.Story.ReadMailIds.Contains(m.Id));
        var readPaper = st.Story.ReadPaperDays.Contains(st.Day);

        _interactionBox.AddChild(ShopTheme.MakeTitleLabel($"第 {st.Day} 日 · 晨间准备", 28, ShopTheme.WoodDark));

        var infoPanel = new PanelContainer();
        infoPanel.AddThemeStyleboxOverride("panel", ShopTheme.MakePanel(ShopTheme.BgCream, ShopTheme.WoodLight, 1, 10, 14));
        _interactionBox.AddChild(infoPanel);

        var info = new Label
        {
            Text = $"今日预计接待 {_session.Data.Config.GetQuotaForDay(st.Day)} 位街坊顾客。\n" +
                   $"今日报刊头条：「{paper.Headline}」({(readPaper ? "已读" : "未读，读报可解锁当日话题")})\n" +
                   $"信箱状态：共 {mails.Count} 封信件，其中 {unreadMails} 封未读。\n" +
                   $"进行中的对外委托：{st.ActiveCommissions.Count(c => !c.Claimed)} 项。",
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        infoPanel.AddChild(info);

        if (st.TodayLedger.CompletedCommissionOutputs.Count > 0)
        {
            var arrivedPanel = new PanelContainer();
            arrivedPanel.AddThemeStyleboxOverride("panel", ShopTheme.MakePanel(ShopTheme.BgPaper, ShopTheme.SageGreen, 1, 8, 10));
            _interactionBox.AddChild(arrivedPanel);

            var arrived = new Label
            {
                Text = "今晨送达的委托成品：" + string.Join("、", st.TodayLedger.CompletedCommissionOutputs),
                AutowrapMode = TextServer.AutowrapMode.WordSmart
            };
            arrived.AddThemeColorOverride("font_color", ShopTheme.SageGreen);
            arrivedPanel.AddChild(arrived);
        }

        var btnRow = new HFlowContainer();
        btnRow.AddThemeConstantOverride("h_separation", 12);
        btnRow.AddThemeConstantOverride("v_separation", 10);
        _interactionBox.AddChild(btnRow);

        var readPaperBtn = new Button
        {
            Text = readPaper ? "重看今日报纸与信件" : "先看今日报纸与信箱",
            CustomMinimumSize = new Vector2(220, 46)
        };
        ShopTheme.StylePrimaryButton(readPaperBtn, ShopTheme.SageGreen, ShopTheme.SageGreenHover);
        readPaperBtn.Pressed += () => OpenPaperMailRequested?.Invoke();
        btnRow.AddChild(readPaperBtn);

        var openBtn = new Button
        {
            Text = "拉起卷闸门，开门营业",
            CustomMinimumSize = new Vector2(240, 46)
        };
        ShopTheme.StylePrimaryButton(openBtn, ShopTheme.Terracotta, ShopTheme.TerracottaHover);
        openBtn.Pressed += () => _session.OpenShopForToday();
        btnRow.AddChild(openBtn);
    }

    private void RenderTradeVisit(CustomerVisit visit)
    {
        var greeting = new Label
        {
            Text = $"「{visit.Greeting}」",
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        greeting.AddThemeFontSizeOverride("font_size", 20);
        _interactionBox.AddChild(greeting);

        _interactionBox.AddChild(new HSeparator());

        if (visit.Kind == VisitKind.TradeSellToShop && visit.OfferItemId is not null)
        {
            var item = _session.Data.GetItem(visit.OfferItemId);
            if (item is not null)
            {
                AddItemDetailCard(item, $"顾客出让 · 固定收购价 ¥{item.BuyPrice} (店售 ¥{item.SellPrice})");
                var canAfford = _session.State.Cash >= item.BuyPrice;

                var row = new HBoxContainer();
                row.AddThemeConstantOverride("separation", 12);
                _interactionBox.AddChild(row);

                var buyBtn = new Button
                {
                    Text = canAfford ? $"收下此物 (-¥{item.BuyPrice})" : $"现金不足 (需 ¥{item.BuyPrice})",
                    Disabled = !canAfford,
                    CustomMinimumSize = new Vector2(220, 48)
                };
                ShopTheme.StylePrimaryButton(buyBtn, ShopTheme.SageGreen, ShopTheme.SageGreenHover);
                buyBtn.Pressed += () => _session.AcceptCurrentTrade();
                row.AddChild(buyBtn);

                var declineBtn = new Button
                {
                    Text = "婉拒",
                    CustomMinimumSize = new Vector2(130, 48)
                };
                declineBtn.Pressed += () => _session.DeclineCurrentTrade();
                row.AddChild(declineBtn);
            }
        }
        else if (visit.Kind == VisitKind.TradeBuyFromShop && visit.RequestItemId is not null)
        {
            var item = _session.Data.GetItem(visit.RequestItemId);
            if (item is not null)
            {
                var stock = _session.Economy.GetItemCount(_session.State, item.Id);
                AddItemDetailCard(item, $"顾客求购 · 固定售价 ¥{item.SellPrice} (当前库存 {stock})");

                var row = new HBoxContainer();
                row.AddThemeConstantOverride("separation", 12);
                _interactionBox.AddChild(row);

                var sellBtn = new Button
                {
                    Text = stock > 0 ? $"按定价售出 (+¥{item.SellPrice})" : "店里暂时没货",
                    Disabled = stock <= 0,
                    CustomMinimumSize = new Vector2(220, 48)
                };
                ShopTheme.StylePrimaryButton(sellBtn, ShopTheme.Terracotta, ShopTheme.TerracottaHover);
                sellBtn.Pressed += () => _session.AcceptCurrentTrade();
                row.AddChild(sellBtn);

                var declineBtn = new Button
                {
                    Text = "留着不卖 / 告知缺货",
                    CustomMinimumSize = new Vector2(190, 48)
                };
                declineBtn.Pressed += () => _session.DeclineCurrentTrade();
                row.AddChild(declineBtn);
            }
        }
        else if (visit.Kind == VisitKind.TradeBuyCategoryFromShop && visit.RequestCategory.HasValue)
        {
            var cat = visit.RequestCategory.Value;
            var sellable = _session.Economy.GetSellableItemsInCategory(_session.State, _session.Data, cat);

            var hint = new Label
            {
                Text = $"定向求购类别：{CategoryLabel(cat)}。店内可出售的对应物品如下：",
                AutowrapMode = TextServer.AutowrapMode.WordSmart
            };
            hint.AddThemeColorOverride("font_color", ShopTheme.InkMuted);
            _interactionBox.AddChild(hint);

            if (sellable.Count == 0)
            {
                _interactionBox.AddChild(new Label
                {
                    Text = "当前货架上没有这类收藏物品。",
                    AutowrapMode = TextServer.AutowrapMode.WordSmart
                });
            }
            else
            {
                foreach (var item in sellable)
                {
                    var qty = _session.Economy.GetItemCount(_session.State, item.Id);

                    var itemCard = new PanelContainer();
                    itemCard.AddThemeStyleboxOverride("panel", ShopTheme.MakePanel(ShopTheme.BgCream, ShopTheme.WoodLight, 1, 10, 10));
                    _interactionBox.AddChild(itemCard);

                    var row = new HBoxContainer();
                    row.AddThemeConstantOverride("separation", 12);
                    itemCard.AddChild(row);

                    row.AddChild(ShopTheme.MakeItemIconWidget(item.Id, item.Name, 54, item.IsMemorial));

                    var infoCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
                    infoCol.AddThemeConstantOverride("separation", 2);
                    row.AddChild(infoCol);

                    infoCol.AddChild(ShopTheme.MakeTitleLabel($"{item.Name}  (库存 {qty})", 18, ShopTheme.WoodDark));
                    var descLbl = new Label
                    {
                        Text = item.Description,
                        AutowrapMode = TextServer.AutowrapMode.WordSmart
                    };
                    descLbl.AddThemeFontSizeOverride("font_size", 14);
                    descLbl.AddThemeColorOverride("font_color", ShopTheme.InkMuted);
                    infoCol.AddChild(descLbl);

                    var sellBtn = new Button
                    {
                        Text = $"售出 +¥{item.SellPrice}",
                        CustomMinimumSize = new Vector2(130, 44),
                        SizeFlagsVertical = SizeFlags.ShrinkCenter
                    };
                    ShopTheme.StylePrimaryButton(sellBtn, ShopTheme.Terracotta, ShopTheme.TerracottaHover);
                    var itemId = item.Id;
                    sellBtn.Pressed += () => _session.AcceptCurrentTrade(itemId);
                    row.AddChild(sellBtn);
                }
            }

            var passBtn = new Button
            {
                Text = "今天先不卖，明天再来看",
                CustomMinimumSize = new Vector2(220, 44)
            };
            passBtn.Pressed += () => _session.DeclineCurrentTrade();
            _interactionBox.AddChild(passBtn);
        }
    }

    private void RenderDialogue(ActiveDialogueState dlg)
    {
        var speaker = ShopTheme.MakeTitleLabel(dlg.CurrentNode.Speaker, 22, ShopTheme.Terracotta);
        _interactionBox.AddChild(speaker);

        var textPanel = new PanelContainer();
        textPanel.AddThemeStyleboxOverride("panel", ShopTheme.MakePanel(ShopTheme.BgCream, ShopTheme.WoodLight, 1, 10, 16));
        _interactionBox.AddChild(textPanel);

        var body = new Label
        {
            Text = dlg.CurrentNode.Text,
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        body.AddThemeFontSizeOverride("font_size", 20);
        textPanel.AddChild(body);

        if (dlg.Choices.Count > 0)
        {
            foreach (var choice in dlg.Choices)
            {
                var label = choice.IsAvailable
                    ? choice.Definition.Text
                    : $"{choice.Definition.Text} ({choice.UnavailableReason})";

                var btn = new Button
                {
                    Text = label,
                    Disabled = !choice.IsAvailable,
                    CustomMinimumSize = new Vector2(0, 46),
                    Alignment = HorizontalAlignment.Left,
                    AutowrapMode = TextServer.AutowrapMode.WordSmart
                };
                if (choice.IsAvailable)
                {
                    ShopTheme.StylePrimaryButton(btn, ShopTheme.WoodMid, ShopTheme.WoodLight);
                }
                var idx = choice.Index;
                btn.Pressed += () => _session.SelectDialogueChoice(idx);
                _interactionBox.AddChild(btn);
            }
        }
        else
        {
            var nextBtn = new Button
            {
                Text = string.IsNullOrWhiteSpace(dlg.CurrentNode.NextNodeId) ? "送客" : "继续",
                CustomMinimumSize = new Vector2(160, 46)
            };
            ShopTheme.StylePrimaryButton(nextBtn, ShopTheme.Terracotta, ShopTheme.TerracottaHover);
            nextBtn.Pressed += () => _session.AdvanceDialogue();
            _interactionBox.AddChild(nextBtn);
        }
    }

    private void AddItemDetailCard(ItemDef item, string priceSummary)
    {
        var card = new PanelContainer();
        card.AddThemeStyleboxOverride("panel", ShopTheme.MakePanel(ShopTheme.BgCream, ShopTheme.WoodLight, 2, 10, 14));
        _interactionBox.AddChild(card);

        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 16);
        card.AddChild(row);

        row.AddChild(ShopTheme.MakeItemIconWidget(item.Id, item.Name, 88, item.IsMemorial));

        var v = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        v.AddThemeConstantOverride("separation", 6);
        row.AddChild(v);

        var nameLbl = ShopTheme.MakeTitleLabel($"{item.Name}  [{CategoryLabel(item.Category)}]", 22, ShopTheme.WoodDark);
        nameLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        v.AddChild(nameLbl);

        var priceLbl = new Label
        {
            Text = priceSummary,
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        priceLbl.AddThemeColorOverride("font_color", ShopTheme.Terracotta);
        v.AddChild(priceLbl);

        var desc = new Label
        {
            Text = item.Description,
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        desc.AddThemeColorOverride("font_color", ShopTheme.InkMuted);
        v.AddChild(desc);
    }

    public static string CategoryLabel(ItemCategory category) => category switch
    {
        ItemCategory.Daily => "日用百货",
        ItemCategory.Food => "食品副食",
        ItemCategory.Appliance => "家电照明",
        ItemCategory.Collectible => "老物件收藏",
        ItemCategory.Material => "原料配件",
        ItemCategory.Memorial => "街坊留念",
        _ => "杂项"
    };
}
