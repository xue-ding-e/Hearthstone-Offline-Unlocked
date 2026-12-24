using System.Text.Json;
using System.Text.RegularExpressions;

internal static class LocalUiTextChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var assembly = typeof(LocalUiText).Assembly;
        const string prefix = "SoloStone.Ui.";
        Dictionary<string, string> Read(string resource)
        {
            using var stream = assembly.GetManifestResourceStream(resource);
            using var json = JsonDocument.Parse(stream);
            return json.RootElement.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString());
        }

        var english = Read(prefix + "enUS.json");
        string englishHelp = string.Format(english["help.body"], NativeHelpText.DiscordInvite);
        string[] helpLines = englishHelp.Split('\n');
        check(english["help.body"] == NativeHelpText.BodyFormat && englishHelp == NativeHelpText.Body,
            "English Help resource and native fallback match");
        check(englishHelp.Length <= 720 && helpLines.Length <= 14 && helpLines.All(line => line.Length <= 120),
            "English Help fits the 1280x720 popup budget");
        check(englishHelp.Contains("Requires Hearthstone. Blizzard IP & contributors: see Credits."),
            "English Help states client requirement and points to Credits");
        CheckHelpControls(check);
        CheckCreditsControls(check, english, Read(prefix + "zhCN.json"));
        var files = assembly.GetManifestResourceNames().Where(n => n.StartsWith(prefix, StringComparison.Ordinal)).ToArray();
        check(files.Contains(prefix + "zhCN.json"), "Chinese translations are embedded");
        foreach (string file in files)
        {
            var table = Read(file);
            check(english.Keys.ToHashSet().SetEquals(table.Keys), file + " matches English keys");
            foreach (var (key, value) in table)
            {
                check(!string.IsNullOrWhiteSpace(value) && !value.Contains(@"\n"), file + " valid text " + key);
                static IEnumerable<string> Slots(string text) =>
                    Regex.Matches(text, @"\{\d+\}").Select(m => m.Value).OrderBy(v => v);
                check(Slots(value).SequenceEqual(Slots(english[key])), file + " placeholders " + key);
                _ = string.Format(value, new object[Slots(english[key]).Count()]);
            }
        }

        string locale = "zhCN";
        LocalUiText.LocaleProvider = () => locale;
        try
        {
            check(LocalUiText.Get("menu.change-profile", "") == "切换存档" && LocalUiText.Get("menu.report-issue", "") == "反馈问题",
                "Chinese game menu entries");
            check(LocalUiText.Get("report.include", "").EndsWith("开") && LocalUiText.Get("report.exclude", "").EndsWith("关"),
                "report save opt-in is explicit");
            check(LocalUiText.Format("report.summary", "", 2, "4 KB", LocalUiText.Get("report.excluded", ""), 3)
                == "压缩包内有 2 个文件，共 4 KB。\n未附带存档。\n已替换 3 处个人信息。\n未上传任何内容。", "report preview and privacy notice");
            check(LocalUiText.Get("save.choose", "") == "选择存档" && LocalUiText.Get("save.create", "") == "创建存档", "Chinese save headers");
            check(LocalUiText.Get("save.cosmetics", "") == "解锁全部外观" && LocalUiText.Get("save.cards", "") == "解锁当前环境全部卡牌"
                && LocalUiText.Get("save.hint", "").Contains("F7")
                && LocalUiText.Get("save.play-settings", "") == "畅玩设置"
                && LocalUiText.Get("save.apply", "") == "应用"
                && LocalUiText.Get("save.refresh-hint", "").Contains("保留"), "Chinese sandbox controls and reload guidance");
            check(NpcDifficultyIds.All.Select(SaveMenuText.Level).SequenceEqual(new[] { "简单", "中等", "困难", "极限" })
                && SaveMenuText.Summary(NpcDifficultyIds.Extreme) == "敬请期待", "Chinese difficulty rows");
            check(SaveMenuText.Estimate("2.6", "31").Contains("2.6 小时") && SaveMenuText.PaceTip("relaxed-6x", "").Contains("6 倍"), "Chinese pace");
            const string name = "自定义 {0} Save";
            const string created = "2026-01-02T00:00:00Z";
            foreach (bool readable in new[] { true, false })
            {
                string body = NativeSaveDeleteText.Body(name, created, readable, true, "Bronze 3", 0, true, 4);
                check(body.Split('\n').Length == 4 && !body.Contains(@"\n") && body.Contains(name)
                    && body.Contains("2026年1月2日") && body.Contains("无法在游戏内恢复"), "Chinese confirmation preserves the name and uses real line breaks");
                check(readable ? body.Contains("青铜 3") && body.Contains("无限") && body.Contains("套牌数：4")
                    : body.Contains("无法读取") && !body.Contains("青铜"), "Chinese delete details");
            }
            var current = ProfileMenuRules.ManageRow("slot", name, false, true);
            check(current.Id == "save.current:slot" && current.Locked && current.Label == name + "（当前）"
                && ProfileMenuRules.ManageRow("legacy", name, true, false).Label == name + "（无法删除）", "Chinese labels preserve control ids");
            check(NativeSaveDeleteText.Failure("refused-current").Contains("切换存档")
                && NativeSaveDeleteText.Failure("failed:IO") == "无法删除存档：IO", "delete refusal and diagnostic");
            check(SaveMenuText.Unavailable("save file missing") == "（不可用：存档文件缺失）"
                && SaveMenuText.Unavailable("options unreadable").Contains("无法读取设置文件"), "localized unavailable rows");
            check(SaveMenuText.Notice("save-missing", name, false, "", "").Contains("存档文件缺失")
                && SaveMenuText.Notice("save-missing", name, true, "", "").Contains("移除"), "missing and removed saves are distinct");
            check(LocalUiText.Get("options.solostone", "") == "SoloStone 设置" && LocalUiText.Get("options.tracker", "") == "记牌器设置"
                && LocalUiText.Get("options.deck-inference", "").Contains("\n") && LocalUiText.Get("options.countdown", "").Contains("\n"),
                "Chinese options titles and two-line labels");
            check(LocalUiText.Format("options.pace", "", LocalUiText.Get("pace.name.standard-2x", "")) == "成长速度：标准"
                && LocalUiText.Format("options.difficulty", "", SaveMenuText.Level("hard")) == "对手难度：困难"
                && LocalUiText.Format("options.language", "", LocalUiText.Get("language.name.zhCN", "")) == "语言：简体中文"
                && LocalUiText.Format("options.restart", "", LocalUiText.Format("options.ui-mode", "", LocalUiText.Get("options.ui-mode.Phone", ""))) == "界面模式：手机（重启生效）",
                "Chinese options values, including a pending restart");
            check(LocalUiText.Get("options.tracker.enable-all", "") == "全部开启" && LocalUiText.Get("options.tracker.disable-all", "") == "全部关闭",
                "Chinese tracker master switch");
            string help = LocalUiText.Format("help.body", "", "invite");
            check(LocalUiText.Get("help.discord", "") == "加入 Discord" && help.Contains("Discord：invite\n\n")
                && help.StartsWith("SoloStone 是由社区推动的免费项目（github.com/KeyStarr/SoloStone）")
                && help.Contains("应要求退款。\n\n<b>构筑对战</b>") && help.Contains("暴雪知识产权声明与贡献者见「致谢」"),
                "Chinese Help starts with the refund notice, points to Credits for Blizzard IP, and preserves the supplied invite");
            check(LocalUiText.Get("future.key", "fallback") == "fallback", "unknown key fallback");
            foreach (var id in new[] { "frFR", null, "enUS" })
            {
                locale = id;
                help = LocalUiText.Format("help.body", "", "invite");
                check(LocalUiText.Get("options.tracker", "") == "Tracker Options" && LocalUiText.Format("options.difficulty", "", SaveMenuText.Level("hard")) == "NPC Difficulty: Hard"
                    && help.Contains("Discord: invite") && help.StartsWith("SoloStone is a free, community-driven project (github.com/KeyStarr/SoloStone).")
                    && help.Contains("should ask for a refund.\n\n<b>Constructed</b>"), "English options and Help fallback");
                check(LocalUiText.Get("menu.change-profile", "") == "Change Profile" && LocalUiText.Get("menu.report-issue", "") == "Report Issue",
                    "English game menu fallback");
                check(LocalUiText.Get("save.cosmetics", "") == "All cosmetics" && SaveMenuText.Level("medium") == "Medium"
                    && SaveMenuText.Estimate("2.6", "31") == "one meta deck ~2.6 h · half collection ~31 h", "English fallback");
                check(NativeSaveDeleteText.Body("My Save", created, true, false, "Gold 1", 1234, false, 1) ==
                    "Delete \"My Save\"?\nCreated 2 Jan 2026 · Real save\nRank Gold 1 · 1,234 gold · 1 deck\nIt leaves the save list and cannot be restored from the game.",
                    "English delete wording and singular deck");
            }
        }
        finally { LocalUiText.LocaleProvider = null; }
    }

    private static void CheckHelpControls(Action<bool, string> check)
    {
        check(NativeHelpText.IsDialogButtonId("help.discord") && NativeHelpText.IsDialogButtonId("help.close")
            && !NativeHelpText.IsDialogButtonId("home.help") && !NativeHelpText.IsDialogButtonId("help.close#2"),
            "only Help's exact dialog button ids receive the context exemption");

        var snapshot = new UiSnapshot();
        snapshot.Elements.Add(new UiElement { Id = "help.discord", Type = "Button", Label = NativeHelpText.DiscordLabel, Context = NativeHelpText.Body });
        snapshot.Elements.Add(new UiElement { Id = "help.close", Type = "Button", Label = NativeHelpText.CloseLabel, Context = NativeHelpText.Body });
        snapshot.Elements.Add(new UiElement { Id = "dialog.confirm", Type = "Button", Label = "OK", Context = NativeHelpText.Body });
        UiRules.Finish(snapshot);
        check(snapshot.Find("help.discord").Denied == null && snapshot.Find("help.close").Denied == null,
            "TestControl allows both Help buttons with the anti-scam body as context");
        check(snapshot.Find("dialog.confirm").Denied == "denylist:money", "other dialogs still check their context");

        snapshot.Find("help.discord").Label = "Payment";
        snapshot.Find("help.close").Type = "CheckoutButton";
        UiRules.Finish(snapshot);
        check(snapshot.Find("help.discord").Denied == "denylist:payment" && snapshot.Find("help.close").Denied == "denylist:checkout",
            "Help buttons still check their label and type");
    }

    private static void CheckCreditsControls(Action<bool, string> check, Dictionary<string, string> english, Dictionary<string, string> chinese)
    {
        check(english.GetValueOrDefault("help.button") == "About" && NativeHelpText.ButtonLabel == "About"
            && chinese.GetValueOrDefault("help.button") == "关于",
            "HUB About button label is localized in enUS and zhCN");
        check(english.GetValueOrDefault("credits.button") == "Credits" && chinese.GetValueOrDefault("credits.button") == "致谢",
            "Credits button label is localized in enUS and zhCN");
        check(english.GetValueOrDefault("credits.intro.title") == NativeCreditsText.Pages[0].Role
            && english.GetValueOrDefault("credits.intro.body") == NativeCreditsText.Pages[0].Body,
            "English Credits intro resource matches native fallback");
        string chineseIntro = chinese.GetValueOrDefault("credits.intro.body") ?? "";
        check(chinese.GetValueOrDefault("credits.intro.title") == "致谢"
            && chineseIntro.Contains("暴雪娱乐", StringComparison.Ordinal)
            && chineseIntro.Contains("与暴雪娱乐无关", StringComparison.Ordinal)
            && chineseIntro.Contains("离线", StringComparison.Ordinal),
            "Chinese Credits intro localizes Blizzard ownership, non-affiliation, and offline framing");
        string[] expectedRoles = { "CREDITS", "STONESMITHS", "LOREKEEPERS", "BUGBANES", "HEARTHKEEPERS", "DREAMWEAVERS" };
        check(NativeCreditsText.PageCount == expectedRoles.Length, "Credits has six pages (core credits plus five contributor roles)");
        string intro = NativeCreditsText.PageBody(0);
        foreach (string required in new[] { "Blizzard Entertainment", "belong to Blizzard", "not affiliated", "offline", "community mods" })
            check(intro.Contains(required, StringComparison.Ordinal), "Credits intro page covers: " + required);
        for (int i = 0; i < NativeCreditsText.PageCount; i++)
        {
            var entry = NativeCreditsText.Pages[i];
            check(english.GetValueOrDefault(entry.TitleKey) == entry.Role
                && english.GetValueOrDefault(entry.BodyKey) == entry.Body,
                "English Credits resource matches native fallback on page " + i);
            string header = NativeCreditsText.PageHeader(i);
            string body = NativeCreditsText.PageBody(i);
            string[] lines = body.Split('\n');
            check(header == expectedRoles[i] + " (" + (i + 1) + "/" + expectedRoles.Length + ")", "Credits header matches role and index: " + header);
            check(body.Length <= 900 && lines.Length <= 14 && lines.All(line => line.Length <= 115),
                "Credits page fits popup budget: " + expectedRoles[i]);
            check(!body.Contains("—", StringComparison.Ordinal) && !body.Contains("<@", StringComparison.Ordinal) && !body.Contains("<i>", StringComparison.Ordinal)
                && !body.Any(char.IsSurrogate), "Credits page uses safe plain text without em-dashes, mentions, italics, or surrogate emojis: " + expectedRoles[i]);

            string zhTitle = chinese.GetValueOrDefault(entry.TitleKey) ?? "";
            string zhBody = chinese.GetValueOrDefault(entry.BodyKey) ?? "";
            string[] zhLines = zhBody.Split('\n');
            check(!string.IsNullOrWhiteSpace(zhTitle) && NativeCreditsText.PageHeader(i, zhTitle) == zhTitle + " (" + (i + 1) + "/" + expectedRoles.Length + ")",
                "Chinese Credits title formats cleanly on page " + i);
            check(!string.IsNullOrWhiteSpace(zhBody) && zhBody.Length <= 900 && zhLines.Length <= 14 && zhLines.All(line => line.Length <= 115),
                "Chinese Credits page fits popup budget on page " + i);
            check(!zhBody.Contains("—", StringComparison.Ordinal) && !zhBody.Contains("<@", StringComparison.Ordinal) && !zhBody.Contains("<i>", StringComparison.Ordinal)
                && !zhBody.Any(char.IsSurrogate), "Chinese Credits page uses safe plain text on page " + i);

            bool hasNext = NativeCreditsText.HasNext(i);
            check(hasNext == (i < NativeCreditsText.PageCount - 1), "Credits HasNext matches page position on page " + i);
            string id = NativeCreditsText.PopupId(i);
            check(NativeCreditsText.IsPopupId(id)
                && NativeCreditsText.DialogButtonId(id, "confirm") == (hasNext ? NativeCreditsText.NextId : null)
                && NativeCreditsText.DialogButtonId(id, "cancel") == NativeCreditsText.CloseId
                && NativeCreditsText.DialogButtonId(id, "okay") == null,
                "Credits popup button ids map cleanly: " + id);

            // Each page is checked in its own snapshot for both enUS and zhCN; only pages 0..N-2 have NEXT.
            foreach (string context in new[] { body, zhBody })
            {
                var pageSnap = new UiSnapshot();
                if (hasNext)
                    pageSnap.Elements.Add(new UiElement { Id = NativeCreditsText.NextId, Type = "Button", Label = NativeCreditsText.NextLabel, Context = context });
                pageSnap.Elements.Add(new UiElement { Id = NativeCreditsText.CloseId, Type = "Button", Label = NativeCreditsText.CloseLabel, Context = context });
                UiRules.Finish(pageSnap);
                check(pageSnap.Elements.All(e => e.Denied == null), "TestControl allows Credits dialog buttons without exemption on page " + i);
            }
        }
        check(NativeCreditsText.PageHeader(0, "致谢") == "致谢 (1/6)", "Credits header supports localized role title");
        var hubSnap = new UiSnapshot();
        hubSnap.Elements.Add(new UiElement { Id = NativeCreditsText.HomeId, Type = "UIBButton", Label = NativeCreditsText.ButtonLabel });
        UiRules.Finish(hubSnap);
        check(hubSnap.Elements.All(e => e.Denied == null), "TestControl allows Credits HUB button");

        foreach (string badId in new[] { "LOCAL_SOLOSTONE_CREDITS_", "LOCAL_SOLOSTONE_CREDITS_6", "LOCAL_SOLOSTONE_CREDITS_-1",
            "LOCAL_SOLOSTONE_CREDITS_00", "LOCAL_SOLOSTONE_CREDITS_foo", NativeHelpText.PopupId, null })
            check(!NativeCreditsText.IsPopupId(badId) && NativeCreditsText.DialogButtonId(badId, "confirm") == null
                && NativeCreditsText.DialogButtonId(badId, "cancel") == null,
                "invalid or non-credits popup id rejected: " + (badId ?? "<null>"));

        var checkDenied = new UiSnapshot();
        checkDenied.Elements.Add(new UiElement { Id = NativeCreditsText.NextId, Type = "Button", Label = "Payment", Context = NativeCreditsText.PageBody(0) });
        checkDenied.Elements.Add(new UiElement { Id = NativeCreditsText.CloseId, Type = "CheckoutButton", Label = NativeCreditsText.CloseLabel, Context = NativeCreditsText.PageBody(0) });
        UiRules.Finish(checkDenied);
        check(checkDenied.Find(NativeCreditsText.NextId).Denied == "denylist:payment"
            && checkDenied.Find(NativeCreditsText.CloseId).Denied == "denylist:checkout",
            "Credits buttons still check their label and type");

        var checkContextDenied = new UiSnapshot();
        checkContextDenied.Elements.Add(new UiElement { Id = NativeCreditsText.NextId, Type = "Button", Label = NativeCreditsText.NextLabel, Context = "Send payment now" });
        checkContextDenied.Elements.Add(new UiElement { Id = NativeCreditsText.CloseId, Type = "Button", Label = NativeCreditsText.CloseLabel, Context = "Send payment now" });
        UiRules.Finish(checkContextDenied);
        check(checkContextDenied.Find(NativeCreditsText.NextId).Denied == "denylist:payment"
            && checkContextDenied.Find(NativeCreditsText.CloseId).Denied == "denylist:payment",
            "Credits buttons do not bypass denylist context checks");

        CheckCreditsPagination(check);
    }

    private static void CheckCreditsPagination(Action<bool, string> check)
    {
        var flow = new CreditsPaginationState();
        int token = flow.BeginSession();
        check(!flow.Pending, "new Credits session starts non-pending");

        // Normal step-through 0 -> 5, then final page refuses advance.
        for (int page = 0; page < NativeCreditsText.PageCount - 1; page++)
        {
            check(flow.TryBeginAdvance(token, page, 10f + page, out int nextPage, out int nextToken)
                && nextPage == page + 1 && flow.Pending, "advance starts from page " + page);
            check(!flow.TryBeginAdvance(token, page, 10f + page, out _, out _), "stale generation cannot advance twice");
            check(flow.CanOpenScheduled(nextToken, hubSettled: true, now: 10.05f + page) && !flow.Pending,
                "scheduled callback opens page " + nextPage);
            check(!flow.CanOpenScheduled(nextToken, hubSettled: true, now: 10.06f + page),
                "scheduled callback token cannot fire twice");
            token = nextToken;
        }
        check(!flow.TryBeginAdvance(token, NativeCreditsText.PageCount - 1, 20f, out _, out _) && !flow.Pending,
            "final Credits page refuses further advance");

        // Cancel invalidates a queued callback.
        token = flow.BeginSession();
        check(flow.TryBeginAdvance(token, 0, 30f, out _, out int cancelledToken) && flow.Pending, "advance queued before cancel");
        flow.Cancel();
        check(!flow.Pending && !flow.CanOpenScheduled(cancelledToken, hubSettled: true, now: 30.05f),
            "Cancel clears pending and invalidates queued callback");

        // Timeout or leaving HUB invalidates a queued callback (via Tick or directly on callback path).
        token = flow.BeginSession();
        check(flow.TryBeginAdvance(token, 0, 40f, out _, out int timedOutToken), "advance queued before timeout");
        flow.Tick(atHome: true, now: 41.1f);
        check(!flow.Pending && !flow.CanOpenScheduled(timedOutToken, hubSettled: true, now: 41.15f),
            "timeout clears pending and invalidates queued callback");

        token = flow.BeginSession();
        check(flow.TryBeginAdvance(token, 0, 42f, out _, out int callbackTimeoutToken), "advance queued before callback-first timeout");
        check(!flow.CanOpenScheduled(callbackTimeoutToken, hubSettled: true, now: 43.1f) && !flow.Pending,
            "callback firing after timeout without Tick is rejected and clears pending");
        check(!flow.CanOpenScheduled(callbackTimeoutToken, hubSettled: true, now: 43.2f),
            "callback-timed-out token cannot reopen later");

        token = flow.BeginSession();
        check(flow.TryBeginAdvance(token, 0, 50f, out _, out int leftHubToken), "advance queued before leaving HUB");
        flow.Tick(atHome: false, now: 50.1f);
        check(!flow.Pending && !flow.CanOpenScheduled(leftHubToken, hubSettled: true, now: 50.15f),
            "leaving HUB clears pending and invalidates queued callback");

        // Unsettled HUB or scene transition rejects opening and consumes token permanently.
        token = flow.BeginSession();
        check(flow.TryBeginAdvance(token, 0, 60f, out _, out int transitionToken), "advance queued before transition");
        check(!flow.CanOpenScheduled(transitionToken, hubSettled: false, now: 60.05f) && !flow.Pending,
            "unsettled HUB blocks scheduled Credits page");
        check(!flow.CanOpenScheduled(transitionToken, hubSettled: true, now: 60.1f),
            "rejected transition token cannot reopen later");

        // Rejected scheduler call clears pending immediately.
        token = flow.BeginSession();
        check(flow.TryBeginAdvance(token, 0, 70f, out _, out int rejectedToken) && flow.Pending, "advance queued before rejection");
        flow.OnScheduleRejected(rejectedToken);
        check(!flow.Pending && !flow.CanOpenScheduled(rejectedToken, hubSettled: true, now: 70.05f),
            "rejected scheduling clears pending and invalidates token");

        // CanDisplay gates delayed DialogManager async popup loads.
        token = flow.BeginSession();
        check(flow.CanDisplay(token, hubSettled: true), "CanDisplay allows active token on settled HUB");
        check(flow.TryBeginAdvance(token, 0, 80f, out _, out int displayToken)
            && flow.CanOpenScheduled(displayToken, hubSettled: true, now: 80.05f),
            "CanDisplay on settled HUB keeps token valid for advancing");
        check(!flow.CanDisplay(displayToken, hubSettled: false),
            "CanDisplay blocks delayed popup once HUB is no longer settled");
        check(!flow.CanDisplay(displayToken, hubSettled: true) && !flow.TryBeginAdvance(displayToken, 1, 80.1f, out _, out _),
            "blocked CanDisplay cancels the active token");

        int staleDisplayToken = flow.BeginSession();
        int freshDisplayToken = flow.BeginSession();
        check(!flow.CanDisplay(staleDisplayToken, hubSettled: true) && flow.CanDisplay(freshDisplayToken, hubSettled: true),
            "stale CanDisplay token is rejected without invalidating a newer session");
    }
}

// Deck UI checks don't load the shop's native adapter or use its product ids.
internal static class NativeShopPurchase
{
    internal static bool IsLocalPmtId(long id) => throw new NotSupportedException();
}
