using System.Text.Json;
using Shopkeeper.Core;
using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;
using Shopkeeper.Core.Systems;
using Xunit;

namespace Shopkeeper.Core.Tests;

public sealed class NarrativeDataAndMarkdownTests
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

    [Fact]
    public void RepositoryData_PassesAllStaticIntegrityValidation()
    {
        var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        var errors = GameDataValidator.Validate(repo);

        Assert.Empty(errors);
    }

    [Fact]
    public void GameDataValidator_DetectsBrokenNodeLinksAndUnknownItemReferences()
    {
        var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        repo.Dialogues["broken_dlg"] = new DialogueGraphDef
        {
            Id = "broken_dlg",
            EntryNodeId = "missing_entry",
            Nodes = new Dictionary<string, DialogueNodeDef>
            {
                ["start"] = new DialogueNodeDef
                {
                    Id = "start",
                    Text = "测试断链",
                    NextNodeId = "ghost_node",
                    Choices = new List<DialogueChoiceDef>
                    {
                        new DialogueChoiceDef
                        {
                            Text = "选我",
                            RequireItemId = "non_existent_item",
                            Actions = new List<DialogueActionDef>
                            {
                                new DialogueActionDef { Type = DialogueActionType.GiveMemorial, Target = "milk_candy", Amount = 1 }
                            }
                        }
                    }
                }
            }
        };

        var errors = GameDataValidator.Validate(repo);
        Assert.Contains(errors, e => e.Contains("missing_entry"));
        Assert.Contains(errors, e => e.Contains("ghost_node"));
        Assert.Contains(errors, e => e.Contains("non_existent_item"));
        Assert.Contains(errors, e => e.Contains("GiveMemorial") && e.Contains("milk_candy"));
    }

    [Fact]
    public void GameDataValidator_DetectsInvalidItemGridSizesWarehouseDimensionsAndStartingOverflow()
    {
        var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        repo.Config.WarehouseWidth = 1;
        repo.Config.NormalNpcBuyProbability = 1.5;
        repo.Config.NormalNpcInStockBuyWeight = 0.0;
        repo.Config.NormalNpcOutOfStockBuyWeight = -1.0;
        repo.Config.NormalNpcPreferredItemMultiplier = 0.0;
        repo.Items["bad_3x1"] = new ItemDef { Id = "bad_3x1", Name = "过宽物件", GridWidth = 3, GridHeight = 1 };
        repo.Items["bad_1x3"] = new ItemDef { Id = "bad_1x3", Name = "过高物件", GridWidth = 1, GridHeight = 3 };
        repo.Items["bad_0x1"] = new ItemDef { Id = "bad_0x1", Name = "零宽物件", GridWidth = 0, GridHeight = 1 };
        repo.Items["bad_2x3"] = new ItemDef { Id = "bad_2x3", Name = "超大物件", GridWidth = 2, GridHeight = 3 };

        var errors = GameDataValidator.Validate(repo);
        Assert.Contains(errors, e => e.Contains("warehouse size"));
        Assert.Contains(errors, e => e.Contains("normalNpcBuyProbability"));
        Assert.Contains(errors, e => e.Contains("normalNpcInStockBuyWeight"));
        Assert.Contains(errors, e => e.Contains("normalNpcOutOfStockBuyWeight"));
        Assert.Contains(errors, e => e.Contains("normalNpcPreferredItemMultiplier"));
        Assert.Contains(errors, e => e.Contains("bad_3x1") && e.Contains("3x1"));
        Assert.Contains(errors, e => e.Contains("bad_1x3") && e.Contains("1x3"));
        Assert.Contains(errors, e => e.Contains("bad_0x1") && e.Contains("0x1"));
        Assert.Contains(errors, e => e.Contains("bad_2x3") && e.Contains("2x3"));

        // Separate repo verifying startingInventory overflow on a valid 2x2 warehouse
        var overflowRepo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        overflowRepo.Config.WarehouseWidth = 2;
        overflowRepo.Config.WarehouseHeight = 2;
        overflowRepo.Config.StartingInventory = new Dictionary<string, int>
        {
            ["broken_radio"] = 2 // 2 x (2x2) = 8 cells > 4 cells
        };
        var overflowErrors = GameDataValidator.Validate(overflowRepo);
        Assert.Contains(overflowErrors, e => e.Contains("startingInventory does not fit"));

        // Keepsake/memorial items in startingInventory bypass the grid and must NOT trigger warehouse overflow
        var keepsakeStartRepo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        keepsakeStartRepo.Config.WarehouseWidth = 2;
        keepsakeStartRepo.Config.WarehouseHeight = 2;
        keepsakeStartRepo.Config.StartingInventory = new Dictionary<string, int>
        {
            ["broken_radio"] = 1,          // fills all 4 cells of 2x2 grid
            ["memorial_snow_globe"] = 1,   // separate memorial vault (0 cells)
            ["simin_essay"] = 1            // separate memorial vault (0 cells)
        };
        Assert.Empty(GameDataValidator.Validate(keepsakeStartRepo));
    }

    [Fact]
    public void PortraitRulesAndValidator_ValidatePortraitKeysAndExpressions()
    {
        // Candidate fallback chain: exact variant+expression -> variant base -> variant neutral -> customer base+expression -> customer base -> customer neutral
        var candidates = DialoguePortraitRules.GetCandidatePortraitKeys("t2_sober", "Warm", "t2");
        Assert.Equal(
            new[]
            {
                "t2_sober_warm",
                "t2_sober",
                "t2_sober_neutral",
                "t2_warm",
                "t2",
                "t2_neutral"
            },
            candidates);

        var sameBase = DialoguePortraitRules.GetCandidatePortraitKeys("t1_son", "somber", "t1_son");
        Assert.Equal(new[] { "t1_son_somber", "t1_son", "t1_son_neutral" }, sameBase);

        // t4 supports neutral/empty -> t4_neutral fallback, all 5 expressions, and missing expression fallback
        Assert.Equal(new[] { "t4", "t4_neutral" }, DialoguePortraitRules.GetCandidatePortraitKeys("t4", null, null));
        Assert.Equal(new[] { "t4_neutral", "t4" }, DialoguePortraitRules.GetCandidatePortraitKeys("t4", "neutral", "t4"));
        Assert.Equal(new[] { "t4_somber", "t4", "t4_neutral" }, DialoguePortraitRules.GetCandidatePortraitKeys("t4", "somber", "t4"));
        foreach (var expr in new[] { "smile", "nervous", "neutral", "serious", "surprised" })
        {
            Assert.True(DialoguePortraitRules.IsAllowedExpression(expr), $"Expression '{expr}' should be allowed.");
            var expected = expr == "neutral"
                ? new[] { "t4_neutral", "t4" }
                : new[] { $"t4_{expr}", "t4", "t4_neutral" };
            Assert.Equal(expected, DialoguePortraitRules.GetCandidatePortraitKeys("t4", expr, "t4"));
        }

        foreach (var expr in new[] { "neutral", "smile", "nervous", "somber", "serious", "surprised" })
        {
            var siminCandidates = DialoguePortraitRules.GetCandidatePortraitKeys("t3", expr, "t3");
            Assert.Equal($"t3_{expr}", siminCandidates[0]);
            Assert.Contains("t3_neutral", siminCandidates);

            var linanCandidates = DialoguePortraitRules.GetCandidatePortraitKeys("t5", expr, "t5");
            Assert.Equal($"t5_{expr}", linanCandidates[0]);
            Assert.Contains("t5_neutral", linanCandidates);
        }

        // Unknown node metadata key & invalid portrait/expression syntax fail loudly during Markdown parsing
        const string badMetaKeyMd = """
            ---
            id: bad_meta
            ---

            ## start
            - speaker: 周老伯
            - expr: smile

            正文
            """;
        Assert.Throws<FormatException>(() => DialogueMarkdown.Parse(badMetaKeyMd));

        const string badExprMd = """
            ---
            id: bad_expr
            ---

            ## start
            - speaker: 纪叔
            - portrait: t1_older
            - expression: 微笑

            正文
            """;
        Assert.Throws<FormatException>(() => DialogueMarkdown.Parse(badExprMd));

        const string badPortraitMd = """
            ---
            id: bad_portrait
            ---

            ## start
            - speaker: 纪叔
            - portrait: ../t1_older

            正文
            """;
        Assert.Throws<FormatException>(() => DialogueMarkdown.Parse(badPortraitMd));

        // GameDataValidator catches unknown portraitKey and unknown expression, while allowing customer variants
        var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        repo.Dialogues["portrait_check"] = new DialogueGraphDef
        {
            Id = "portrait_check",
            EntryNodeId = "start",
            Nodes = new Dictionary<string, DialogueNodeDef>
            {
                ["start"] = new DialogueNodeDef
                {
                    Id = "start",
                    Speaker = "测试",
                    PortraitKey = "ghost_npc",
                    Expression = "smiel",
                    Text = "拼写错误测试",
                    NextNodeId = "variant_ok"
                },
                ["variant_ok"] = new DialogueNodeDef
                {
                    Id = "variant_ok",
                    Speaker = "杜子隐",
                    PortraitKey = "t2_sober",
                    Expression = "warm",
                    Text = "合法形态变体测试"
                }
            }
        };

        var errors = GameDataValidator.Validate(repo);
        Assert.Contains(errors, e => e.Contains("ghost_npc"));
        Assert.Contains(errors, e => e.Contains("smiel"));
        Assert.DoesNotContain(errors, e => e.Contains("t2_sober"));
    }

    [Fact]
    public void AllMarkdownDialogues_MatchJsonDialoguesAndRoundTripLosslessly()
    {
        var dataDir = LocateDataDir();
        var repo = GameDataRepository.LoadFromDirectory(dataDir);
        var mdDir = Path.Combine(dataDir, "dialogues_md");
        Assert.True(Directory.Exists(mdDir), "Expected data/dialogues_md directory to exist.");

        var mdFiles = Directory.GetFiles(mdDir, "*.md").OrderBy(f => f, StringComparer.Ordinal).ToArray();
        Assert.Equal(repo.Dialogues.Count, mdFiles.Length);

        foreach (var mdFile in mdFiles)
        {
            var rawMd = File.ReadAllText(mdFile);
            var parsed = DialogueMarkdown.Parse(rawMd, Path.GetFileNameWithoutExtension(mdFile));
            Assert.True(repo.Dialogues.TryGetValue(parsed.Id, out var jsonGraph), $"Missing JSON dialogue '{parsed.Id}'.");

            AssertGraphsEqual(jsonGraph!, parsed);

            // Verify Format -> Parse round-trip produces identical graph and text
            var formatted = DialogueMarkdown.Format(parsed);
            var reparsed = DialogueMarkdown.Parse(formatted);
            AssertGraphsEqual(parsed, reparsed);
        }
    }

    [Fact]
    public void DialogueMarkdown_SupportsAllConditionsActionsCommentsAndMultilineText()
    {
        const string md = """
            <!-- 策划备注：完整语法特性测试 -->
            ---
            id: test_full_spec
            entry: intro
            ---

            ## intro
            - speaker: 林望洋
            - portrait: t5
            - expression: curious
            - enter: SetFlag met_linan 1, AddFlagCounter sq4_toy_sales 1
            - next: branch

            第一段台词。
            第二段换行台词。

            ## branch
            - speaker: 林望洋
            - portrait: t5

            今天带了什么好物件？

            ### Choices
            - [拿出收藏品并解锁新委托] -> done
              - requireItem: comic_book
              - requireMinCash: 15
              - do: TakePlayerItem comic_book 1, AdjustCash +30, UnlockCommission comm_fix_radio, GiveMemorial memorial_snow_globe, ClearFlag temp_flag, SetSonPerspective 2, RecordNeighborHelp 1
            - [改天再聊]

            ## done
            - speaker: 林望洋
            - expression: smile

            太好了！
            """;

        var graph = DialogueMarkdown.Parse(md);
        Assert.Equal("test_full_spec", graph.Id);
        Assert.Equal("intro", graph.EntryNodeId);
        Assert.Equal("第一段台词。\n第二段换行台词。", graph.Nodes["intro"].Text);
        Assert.Equal("branch", graph.Nodes["intro"].NextNodeId);

        var c0 = graph.Nodes["branch"].Choices[0];
        Assert.Equal("done", c0.NextNodeId);
        Assert.Equal("comic_book", c0.RequireItemId);
        Assert.Equal(15, c0.RequireMinCash);
        Assert.Equal(7, c0.Actions.Count);

        var c1 = graph.Nodes["branch"].Choices[1];
        Assert.Null(c1.NextNodeId);

        var roundTrip = DialogueMarkdown.Parse(DialogueMarkdown.Format(graph));
        AssertGraphsEqual(graph, roundTrip);
    }

    [Fact]
    public void EndingsAndReflections_ResolveFromExternalizedDataAndPlaceholders()
    {
        var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        var session = new GameSession(repo);
        session.StartNewGame(1995);

        Assert.Contains("酒店前台", session.GetSonEveningReflection());
        session.State.Story.SonPerspective = 2;
        Assert.Contains("不肯关店", session.GetSonEveningReflection());

        // Bankruptcy presentation
        session.State.Day = 8;
        session.State.Cash = -12;
        session.State.Phase = GamePhase.Bankruptcy;
        var bankruptEnding = session.BuildEndingPresentation();
        Assert.Equal("周转中断 · 暂停营业", bankruptEnding.Title);
        Assert.Contains("第 8 日", bankruptEnding.LeadParagraph);
        Assert.Contains("-¥12", bankruptEnding.LeadParagraph);
        Assert.Single(bankruptEnding.Notes);

        // Good ending presentation with mixed met/unmet sidequest flags & counter placeholders
        session.State.Day = 15;
        session.State.Cash = 260;
        session.State.Phase = GamePhase.GoodEnding;
        session.State.Story.SetFlag("sq1_completed", 1);
        session.State.Story.SetFlag("sq4_toy_sales", 4);

        var goodEnding = session.BuildEndingPresentation();
        Assert.Equal("十五日期满 · 灯火照常", goodEnding.Title);
        Assert.Equal(5, goodEnding.Notes.Count);
        Assert.Contains("雪景球", goodEnding.Notes[0]);              // sq1 met
        Assert.Contains("素不相识的镇民", goodEnding.Notes[1]);        // sq2 fallback
        Assert.Contains("给孩子们留几根棒棒糖", goodEnding.Notes[2]);   // sq3 fallback
        Assert.Contains("4 件木头玩具", goodEnding.Notes[3]);          // sq4 placeholder
        Assert.Contains("还没出过青山镇", goodEnding.Notes[4]);         // sq5 fallback

        session.State.Story.SetFlag("sq1_stage_7", 1);
        session.State.Story.SetFlag("sq1_veg_bought", 5);
        Assert.Contains("5 份", session.BuildEndingPresentation().Notes[0]);

        session.State.Story.SetFlag("sq2_stage_1", 1);
        Assert.Contains("神情冷淡的中年男子", session.BuildEndingPresentation().Notes[1]);
        session.State.Story.SetFlag("sq2_stage_3", 1);
        Assert.Contains("红果子树", session.BuildEndingPresentation().Notes[1]);
        session.State.Story.SetFlag("sq2_stage_4", 1);
        Assert.Contains("从城里带来的旧书", session.BuildEndingPresentation().Notes[1]);
        session.State.Story.SetFlag("sq2_completed", 1);
        Assert.Contains("改喝起了清茶", session.BuildEndingPresentation().Notes[1]);

        session.State.Story.SetFlag("sq3_simin_ended", 1);
        Assert.Contains("去别处看看", session.BuildEndingPresentation().Notes[2]);
        session.State.Story.SetFlag("sq3_candy_gift", 1);
        Assert.Contains("把钱放回了家", session.BuildEndingPresentation().Notes[2]);
        session.State.Story.ClearFlag("sq3_simin_ended");
        Assert.Contains("妈妈的钱盒", session.BuildEndingPresentation().Notes[2]);
        session.State.Story.SetFlag("sq3_candy_sale", 1);
        Assert.Contains("买到了棒棒糖", session.BuildEndingPresentation().Notes[2]);
        session.State.Story.SetFlag("sq3_essay_received", 1);
        Assert.Contains("作文比赛", session.BuildEndingPresentation().Notes[2]);

        session.State.Story.SetFlag("sq5_ended", 1);
        Assert.Contains("体谅地道别", session.BuildEndingPresentation().Notes[4]);
        session.State.Story.SetFlag("sq5_city_2", 1);
        Assert.Contains("彩色魔方", session.BuildEndingPresentation().Notes[4]);
        session.State.Story.SetFlag("sq5_completed", 1);
        Assert.Contains("考去城里读大学", session.BuildEndingPresentation().Notes[4]);

        // Good ending with zero toy sales uses natural fallbackText (no "0 件")
        var zeroSession = new GameSession(repo);
        zeroSession.StartNewGame(1995);
        zeroSession.State.Day = 15;
        zeroSession.State.Cash = 260;
        zeroSession.State.Phase = GamePhase.GoodEnding;

        var zeroEnding = zeroSession.BuildEndingPresentation();
        Assert.Equal(5, zeroEnding.Notes.Count);
        Assert.DoesNotContain(zeroEnding.Notes, n => n.Contains("0 件"));
        Assert.Contains("年轻面孔", zeroEnding.Notes[3]);

        // Explicitly setting flags to 0 still resolves to fallbackText; setting to 1 switches to counter text
        zeroSession.State.Story.SetFlag("sq4_toy_sales", 0);
        var explicitZeroEnding = zeroSession.BuildEndingPresentation();
        Assert.DoesNotContain(explicitZeroEnding.Notes, n => n.Contains("0 件"));

        zeroSession.State.Story.SetFlag("sq4_toy_sales", 1);
        var singleEnding = zeroSession.BuildEndingPresentation();
        Assert.Contains("1 件木头玩具", singleEnding.Notes[3]);

        // Completed SQ4 + toy sales resolves to completed Qin Xiangshou epilogue
        zeroSession.State.Story.SetFlag("sq4_completed", 1);
        var completedEnding = zeroSession.BuildEndingPresentation();
        Assert.Contains("1 件木头玩具", completedEnding.Notes[3]);
        Assert.Contains("木雕", completedEnding.Notes[3]);
    }

    [Fact]
    public void OrdinaryCustomers_UseConfiguredGreetingTemplatesAndDirectoryHotOverrideWorks()
    {
        var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        var tempOverrideDir = Path.Combine(Path.GetTempPath(), $"shopkeeper_override_{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(tempOverrideDir, "dialogues"));

        try
        {
            File.WriteAllText(
                Path.Combine(tempOverrideDir, "endings.json"),
                """
                {
                  "bankruptcy": {
                    "title": "外部热更破产标题",
                    "leadParagraph": "第 {day} 日结余 {cash}",
                    "notes": []
                  },
                  "goodEnding": {
                    "title": "外部热更圆满标题",
                    "leadParagraph": "热更主段落",
                    "epilogues": []
                  }
                }
                """);

            File.WriteAllText(
                Path.Combine(tempOverrideDir, "dialogues", "main_day1_opening.md"),
                """
                ---
                id: main_day1_opening
                entry: start
                ---

                ## start
                - speaker: 王婶
                - portrait: town_aunt
                - expression: warm

                热更后的开场问候！
                """);

            repo.ApplyDirectoryOverlay(tempOverrideDir);

            // Partial override replaces only targeted files while keeping other 19 dialogues & items intact
            Assert.Equal("外部热更圆满标题", repo.Endings.GoodEnding.Title);
            Assert.Equal("热更后的开场问候！", repo.Dialogues["main_day1_opening"].Nodes["start"].Text);
            Assert.True(repo.Dialogues.ContainsKey("sq3_simin_first"));
            Assert.True(repo.Items.ContainsKey("working_radio"));

            var session = new GameSession(repo);
            session.StartNewGame(1995);

            CustomerVisit? buyVisit = null;
            CustomerVisit? sellVisit = null;
            for (int day = 1; day <= 4 && (buyVisit is null || sellVisit is null); day++)
            {
                session.OpenShopForToday();
                while (session.State.Phase == GamePhase.CustomerServe)
                {
                    if (session.IsAwaitingCloseShop)
                    {
                        session.CloseShopForToday();
                        break;
                    }
                    if (session.IsInPostTradeDialogue)
                    {
                        session.AdvancePostTradeDialogue();
                        continue;
                    }
                    var visit = session.State.CurrentVisit;
                    if (visit is not null)
                    {
                        if (buyVisit is null && visit.Kind == VisitKind.TradeBuyFromShop)
                        {
                            buyVisit = visit;
                        }
                        if (sellVisit is null && visit.Kind == VisitKind.TradeSellToShop)
                        {
                            sellVisit = visit;
                        }
                    }

                    if (visit?.Kind == VisitKind.StoryDialogue && session.ActiveDialogue is not null)
                    {
                        if (session.ActiveDialogue.Choices.Count > 0)
                        {
                            session.SelectDialogueChoice(session.ActiveDialogue.Choices.Last(c => c.IsAvailable).Index);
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
                if (session.State.Phase == GamePhase.ClosingSettlement)
                {
                    session.ProceedFromSettlement();
                }
                while (session.State.Phase == GamePhase.AfterHours && session.ActiveDialogue is not null)
                {
                    if (session.ActiveDialogue.Choices.Count > 0)
                    {
                        session.SelectDialogueChoice(session.ActiveDialogue.Choices.Last(c => c.IsAvailable).Index);
                    }
                    else
                    {
                        session.AdvanceDialogue();
                    }
                }
                if (session.IsAwaitingEndDay)
                {
                    session.EndDay();
                }
            }

            Assert.NotNull(buyVisit);
            var reqItem = repo.Items[buyVisit!.RequestItemId!];
            Assert.Contains($"「{reqItem.Name}」", buyVisit.Greeting);
            Assert.Contains($"¥{reqItem.SellPrice}", buyVisit.Greeting);

            Assert.NotNull(sellVisit);
            var cust = repo.Customers[sellVisit!.CustomerId];
            Assert.Contains(sellVisit.Greeting, cust.SellGreetingTemplates);
        }
        finally
        {
            if (Directory.Exists(tempOverrideDir))
            {
                Directory.Delete(tempOverrideDir, recursive: true);
            }
        }
    }

    [Theory]
    [InlineData("story_rules.json")]
    [InlineData("endings.json")]
    [InlineData("narrative_texts.json")]
    public void LoadFromDirectory_FailsFastWhenRequiredJsonFileIsMissing(string missingFile)
    {
        var sourceDir = LocateDataDir();
        var tempDir = Path.Combine(Path.GetTempPath(), $"shopkeeper_missing_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            foreach (var file in GameDataRepository.TableFileNames)
            {
                if (string.Equals(file, missingFile, StringComparison.OrdinalIgnoreCase)) continue;
                var src = Path.Combine(sourceDir, file);
                if (File.Exists(src))
                {
                    File.Copy(src, Path.Combine(tempDir, file));
                }
            }

            var ex = Assert.Throws<FileNotFoundException>(() => GameDataRepository.LoadFromDirectory(tempDir));
            Assert.Contains(missingFile, ex.Message);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public void OrdinaryCustomers_HaveAllFourPostTradeFarewellPools_AndSupportMidFarewellSaveLoad()
    {
        var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        var ordinaryCustomers = repo.Customers.Values.Where(c => !c.IsStoryCharacter).ToList();
        Assert.Equal(5, ordinaryCustomers.Count);

        foreach (var cust in ordinaryCustomers)
        {
            Assert.True(cust.BuyGreetingTemplates.Count >= 3, $"{cust.Id} buy greetings");
            Assert.True(cust.SellGreetingTemplates.Count >= 3, $"{cust.Id} sell greetings");
            Assert.DoesNotContain(cust.BuyGreetingTemplates, t => t.Contains("一件"));
            Assert.True(cust.BuyAcceptedLines.Count >= 6, $"{cust.Id} buyAcceptedLines");
            Assert.True(cust.SellAcceptedLines.Count >= 6, $"{cust.Id} sellAcceptedLines");
            Assert.True(cust.BuyDeclinedLines.Count >= 6, $"{cust.Id} buyDeclinedLines");
            Assert.True(cust.SellDeclinedLines.Count >= 6, $"{cust.Id} sellDeclinedLines");

            var allFarewellLines = cust.BuyAcceptedLines
                .Concat(cust.SellAcceptedLines)
                .Concat(cust.BuyDeclinedLines)
                .Concat(cust.SellDeclinedLines)
                .SelectMany(seq => seq);
            Assert.DoesNotContain(allFarewellLines, line => line.Contains('¥') || line.Contains('「'));
        }

        Assert.NotEmpty(repo.NarrativeTexts.DefaultBuyAcceptedLines);
        Assert.NotEmpty(repo.NarrativeTexts.DefaultSellAcceptedLines);
        Assert.NotEmpty(repo.NarrativeTexts.DefaultBuyDeclinedLines);
        Assert.NotEmpty(repo.NarrativeTexts.DefaultSellDeclinedLines);

        // Verify mid-farewell save/load restores exact line and prevents double trade
        var session = new GameSession(repo);
        session.StartNewGame(1995);
        session.State.Phase = GamePhase.CustomerServe;
        session.State.Period = DayPeriod.Forenoon;
        session.State.Moment = PhaseMoment.During;
        session.State.DayQuota = 2;
        session.State.ForenoonQuota = 2;
        session.State.AfternoonQuota = 0;
        session.State.CurrentVisit = new CustomerVisit
        {
            VisitId = "farewell_save_test",
            QueueSlot = 1,
            CustomerId = "npc_child_001",
            Kind = VisitKind.TradeSellToShop,
            OfferItemId = "comic_book"
        };
        session.State.CurrentVisit.Hydrate(repo, session.State.Day);

        int cashBefore = session.State.Cash;
        var buy = session.BuyFromCurrentCustomer();
        Assert.True(buy.Success);
        Assert.True(session.IsInPostTradeDialogue);
        Assert.Equal(TradeVisitOutcome.AcceptedSellToShop, session.State.CurrentVisit.TradeOutcome);
        var line0 = session.State.CurrentVisit.CurrentPostTradeLine;
        Assert.False(string.IsNullOrWhiteSpace(line0));

        // StorageLayout drops the customer offer ghost once accepted
        var layout = new StorageLayout(session.State, repo.GetItem);
        layout.Sync();
        Assert.DoesNotContain(layout.Entries, e => e.IsOffer);

        // Save & reload mid-farewell
        var loaded = SaveManager.Deserialize(SaveManager.Serialize(session.State), repo)!;
        var restored = new GameSession(repo);
        restored.LoadState(loaded);
        Assert.True(restored.IsInPostTradeDialogue);
        Assert.Equal(line0, restored.State.CurrentVisit!.CurrentPostTradeLine);
        Assert.Equal(cashBefore - repo.Items["comic_book"].BuyPrice, restored.State.Cash);
        Assert.Equal(ActionErrorCode.InvalidVisitKind, restored.BuyFromCurrentCustomer().ErrorCode);

        // Unified AdvanceDialogue advances through all farewell lines and completes the visit
        int guard = 0;
        while (restored.IsInPostTradeDialogue && guard++ < 5)
        {
            restored.AdvanceDialogue();
        }
        Assert.False(restored.IsInPostTradeDialogue);
        Assert.Equal(1, restored.State.TodayLedger.CustomersServed);
    }

    private static void AssertGraphsEqual(DialogueGraphDef expected, DialogueGraphDef actual)
    {
        var opts = new JsonSerializerOptions { WriteIndented = false };
        Assert.Equal(expected.Id, actual.Id);
        Assert.Equal(expected.EntryNodeId, actual.EntryNodeId);
        Assert.Equal(expected.Nodes.Keys.OrderBy(k => k), actual.Nodes.Keys.OrderBy(k => k));
        foreach (var key in expected.Nodes.Keys)
        {
            Assert.Equal(
                JsonSerializer.Serialize(expected.Nodes[key], opts),
                JsonSerializer.Serialize(actual.Nodes[key], opts));
        }
    }
}
