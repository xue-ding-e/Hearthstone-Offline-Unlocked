using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Logging;
using HarmonyLib;
using MiniJSON;
using UnityEngine;

// Run modes in the client's own adventure screen (Dungeon Run first: adventure 414, mode DUNGEON_CRAWL; plugin/Runs holds the
// rules, RunCatalog the shipped definitions). It is an entry of the Modes screen (NativeModesMenu) while run modes are
// enabled. The client's Dungeon Crawl display reads the run from the save data served here.
internal static class NativeRunModes
{
    private static ManualLogSource log;

    // The public build shows run modes once complete against this engine and this client (a boss for every round, loot
    // for every class, both treasure pools); developer and test-hook builds show every shipped run mode. Decided per mode
    // once the client's cards have loaded.
    internal static bool Enabled => VisibleDefinitions().Count > 0;
    // The chooser opens whenever there is more than one way in: two adventures, or one with a bonus challenge.
    private static bool UseChooser => RunCatalog.UsesChooser(VisibleDefinitions());

    internal static bool IsVisible(RunDefinition definition)
    {
        if (definition?.Enabled != true) return false;
        // A normal crawl has no chapter picker. Check the client row before offering a book, even in test builds.
        if (definition.Chapters.Count != 0 && (GameDbf.AdventureData == null
            || AdventureConfig.GetAdventureDataRecord((AdventureDbId)definition.Client.Adventure,
                (AdventureModeDbId)definition.Client.Mode)?.DungeonCrawlSelectChapter != true)) return false;
#if !ENGINE_SOURCE
        return false;
#elif SOLOSTONE_RELEASE
        if (readyById.TryGetValue(definition.Id, out bool cached)) return cached;
        if (!(DefLoader.Get()?.GetAllEntityDefs()?.Count > 0)) return false;
        RunAdmission admission = EngineFor(definition).Admission;
        readyById[definition.Id] = admission.IsReady;
        if (!admission.IsReady) log?.LogWarning("RUNMODE " + definition.Id + " hidden, not complete: " + string.Join("; ", admission.Problems()));
        return admission.IsReady;
#else
        return true;
#endif
    }

    internal static IReadOnlyList<RunDefinition> VisibleDefinitions() => RunCatalog.All.Where(IsVisible).ToList();

    private static bool IsBonusPlayable(RunDefinition definition)
    {
        if (definition?.BonusChallenge == null || !IsVisible(definition)) return false;
        if (LocalLadder.Profile?.BonusChallengeUnlocked(definition) != true) return false;
#if SOLOSTONE_RELEASE
        return EngineFor(definition).Admission.BonusChallengeAdmitted;
#else
        return true;
#endif
    }
#if ENGINE_SOURCE && SOLOSTONE_RELEASE
    private static readonly Dictionary<string, bool> readyById = new Dictionary<string, bool>(StringComparer.Ordinal);
#endif

    // The default run mode opened directly when only one run mode is visible, or selected first in the adventure chooser.
    internal static RunDefinition Current
    {
        get
        {
            IReadOnlyList<RunDefinition> visible = VisibleDefinitions();
            return visible.FirstOrDefault(d => d.Id == "loot") ?? visible.FirstOrDefault();
        }
    }

    internal static void Install(Harmony harmony, ManualLogSource logger)
    {
        log = logger;
        // The entry is named for the adventures it holds: one ready mode by its own name ("Dungeon Run"), several as "Solo
        // Adventures". Whether it opens the chooser or the mode's screen is UseChooser's (a lone mode's bonus challenge
        // needs the chooser too).
        NativeModesMenu.Add(new NativeModesMenu.Entry("ADVENTURE",
            () => VisibleDefinitions().Count > 1 ? "Solo Adventures" : (VisibleDefinitions().FirstOrDefault()?.Name ?? "Dungeon Run"),
            () => VisibleDefinitions().Count > 1
                ? "Play Dungeon Run, Monster Hunt, and more offline solo adventures."
                : "Pick a class and defeat eight bosses in a row. Grow your deck with loot and treasures after every win.",
            () => Enabled, Open));
        harmony.Patch(AccessTools.Method(typeof(GameMgr), "FindGameWithHero"), prefix: new HarmonyMethod(typeof(NativeRunModes), nameof(FindGameWithHero)));
        harmony.Patch(AccessTools.Method(typeof(GameMgr), "FindGame"), prefix: new HarmonyMethod(typeof(NativeRunModes), nameof(FindGame)));
        harmony.Patch(AccessTools.Method(typeof(AbsDeckPickerTrayDisplay), "OnPlayGameButtonReleased"),
            prefix: new HarmonyMethod(typeof(NativeRunModes), nameof(PickerPlayReleased)));
        harmony.Patch(AccessTools.Method(typeof(EndGameScreen), "Show"), prefix: new HarmonyMethod(typeof(NativeRunModes), nameof(EndScreenShowing)),
            postfix: new HarmonyMethod(typeof(NativeRunModes), nameof(EndScreenShown)));
        // The screen's own continue handler calls ContinueEvents, and so does every reward it shows; both leave the game.
        harmony.Patch(AccessTools.Method(typeof(EndGameScreen), "ContinueEvents"), prefix: new HarmonyMethod(typeof(NativeRunModes), nameof(EndScreenContinueEvents)));
        foreach (string handler in new[] { "ContinueButtonPress_PrevMode", "ContinueButtonPress_Common" })
            harmony.Patch(AccessTools.Method(typeof(EndGameScreen), handler), prefix: new HarmonyMethod(typeof(NativeRunModes), nameof(EndScreenContinue)));
        harmony.Patch(AccessTools.Method(typeof(GameState), nameof(GameState.HasPetEndgame)), prefix: new HarmonyMethod(typeof(NativeRunModes), nameof(NoPetEndgame)));
        harmony.Patch(AccessTools.Method(typeof(AdventureConfig), "OnAdventureSceneAwake"), postfix: new HarmonyMethod(typeof(NativeRunModes), nameof(AdventureSceneAwake)));
        harmony.Patch(AccessTools.Method(typeof(AdventureConfig), "ChangeSubSceneToSelectedAdventure"), prefix: new HarmonyMethod(typeof(NativeRunModes), nameof(ChooseSelectedAdventure)));
        harmony.Patch(AccessTools.Method(typeof(AdventureConfig), "ShouldDisplayAdventure"), prefix: new HarmonyMethod(typeof(NativeRunModes), nameof(ShouldDisplayAdventure)));
        harmony.Patch(AccessTools.Method(typeof(AdventureConfig), "CanPlayMode"), prefix: new HarmonyMethod(typeof(NativeRunModes), nameof(CanPlayMode)));
        harmony.Patch(AccessTools.Method(typeof(AdventureConfig), "GetAdventurePlayerShouldSee", Type.EmptyTypes),
            prefix: new HarmonyMethod(typeof(NativeRunModes), nameof(AdventurePlayerShouldSee)));
        harmony.Patch(AccessTools.Method(typeof(AdventureChooserTray), "BackToGameModes"), prefix: new HarmonyMethod(typeof(NativeRunModes), nameof(ChooserBackToModes)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(GuestHeroPickerTrayDisplay), "OnDestroy"),
            prefix: new HarmonyMethod(typeof(NativeRunModes), nameof(ForgetGuestPickerNavigation)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(AdventureDungeonCrawlDisplay), "OnDestroy"),
            prefix: new HarmonyMethod(typeof(NativeRunModes), nameof(ForgetDisplayNavigation)));
        harmony.Patch(AccessTools.Method(typeof(AdventureProgressMgr), "OwnsWing"), prefix: new HarmonyMethod(typeof(NativeRunModes), nameof(OwnsWing)));
        harmony.Patch(AccessTools.Method(typeof(AdventureProgressMgr), "OwnsOneOrMoreAdventureWings"),
            prefix: new HarmonyMethod(typeof(NativeRunModes), nameof(OwnsOneOrMoreWings)));
        harmony.Patch(AccessTools.Method(typeof(AdventureProgressMgr), "IsWingEventActive"), prefix: new HarmonyMethod(typeof(NativeRunModes), nameof(WingEventActive)));
        harmony.Patch(AccessTools.Method(typeof(AdventureProgressMgr), "CanPlayScenario"), prefix: new HarmonyMethod(typeof(NativeRunModes), nameof(CanPlayScenario)));
        harmony.Patch(AccessTools.Method(typeof(AdventureProgressMgr), "HasDefeatedScenario", new[] { typeof(int), typeof(bool).MakeByRefType() }),
            prefix: new HarmonyMethod(typeof(NativeRunModes), nameof(HasDefeatedScenario)));
        harmony.Patch(AccessTools.Method(typeof(AdventureProgressMgr), "GetRewardsForDefeatingScenario"),
            prefix: new HarmonyMethod(typeof(NativeRunModes), nameof(RewardsForDefeatingScenario)));
        harmony.Patch(AccessTools.Method(typeof(AdventureDungeonCrawlDisplay), "OnBackButtonPress"), prefix: new HarmonyMethod(typeof(NativeRunModes), nameof(DisplayBack)));
        harmony.Patch(AccessTools.Method(typeof(AdventureDungeonCrawlDisplay), "OnNavigateBack"), prefix: new HarmonyMethod(typeof(NativeRunModes), nameof(NavigateBack)));
        harmony.Patch(AccessTools.PropertyGetter(typeof(AdventureDataDbfRecord), nameof(AdventureDataDbfRecord.DungeonCrawlIsRetireSupported)),
            postfix: new HarmonyMethod(typeof(NativeRunModes), nameof(RetireSupported)));
        harmony.Patch(AccessTools.Method(typeof(AdventureDungeonCrawlDisplay), "OnRetirePopupResponse"), prefix: new HarmonyMethod(typeof(NativeRunModes), nameof(RetireAnswered)));
        harmony.Patch(AccessTools.Method(typeof(RewardPopups), "ShowRewardsForAdventureUnlocks"), prefix: new HarmonyMethod(typeof(NativeRunModes), nameof(AdventureUnlocks)));
        harmony.Patch(AccessTools.Method(typeof(RewardUtils), nameof(RewardUtils.ShowReward), new[] {
            typeof(UserAttentionBlocker), typeof(Reward), typeof(bool), typeof(Vector3), typeof(Vector3),
            typeof(AnimationUtil.DelOnShownWithPunch), typeof(object)
        }), prefix: new HarmonyMethod(typeof(NativeRunModes), nameof(ScaleRunReward)));
        harmony.Patch(AccessTools.Method(typeof(AdventureDungeonCrawlDisplay), "OnRewardOptionSelected"), postfix: new HarmonyMethod(typeof(NativeRunModes), nameof(RewardChosen)));
        harmony.Patch(AccessTools.Method(typeof(AdventureConfig), "SetSelectedAdventureMode", new[] { typeof(AdventureDbId), typeof(AdventureModeDbId) }),
            postfix: new HarmonyMethod(typeof(NativeRunModes), nameof(DropStaleMission)));
        harmony.Patch(AccessTools.Method(typeof(AdventureLocationSelectBook), "PlayButtonRelease", new[] { typeof(UIEvent) }),
            prefix: new HarmonyMethod(typeof(NativeRunModes), nameof(BookPlayMission)));
        harmony.Patch(AccessTools.Method(typeof(AdventureUtils), "IsAnomalyModeAvailable", new[] { typeof(AdventureDbId), typeof(AdventureModeDbId), typeof(WingDbId) }),
            postfix: new HarmonyMethod(typeof(NativeRunModes), nameof(AnomalyAvailable)));
        harmony.Patch(AccessTools.Method(typeof(EndGameScreen), "ShouldMakeUtilRequests", Type.EmptyTypes),
            prefix: new HarmonyMethod(typeof(NativeRunModes), nameof(NoUtilRequests)));
        harmony.Patch(AccessTools.Method(typeof(AdventureUtils), "DisplayFirstChapterFreePopup",
                new[] { typeof(ChapterPageData), typeof(AdventureUtils.FirstChapterFreePopupCompleteCallback) }),
            prefix: new HarmonyMethod(typeof(NativeRunModes), nameof(SuppressFreeChapterPopup)));
        NativeAdventureShell.Install(harmony, log);
    }

    private static readonly System.Reflection.FieldInfo SelectedMission = AccessTools.Field(typeof(AdventureConfig), "m_SelectedMission");
    private static readonly System.Reflection.MethodInfo WingProgressMethod = AccessTools.Method(typeof(AdventureProgressMgr), "CreateOrUpdateProgress");
    private static readonly System.Reflection.MethodInfo WingFlagsMethod = AccessTools.Method(typeof(AdventureProgressMgr), "CreateOrUpdateWingFlags");
    private static readonly System.Reflection.MethodInfo WingAckMethod = AccessTools.Method(typeof(AdventureProgressMgr), "CreateOrUpdateWingAck");
    private static (int Adventure, int Mode) lastSelection;
    private static RunSelection selection = new RunSelection();

    // Seed chapter progress, owned flags and ack=1 so the native chapter book shows unlocked chapters without replaying
    // "Chapter Unlocked!" banners on every entry or return.
    private static void SeedWings(RunDefinition definition)
    {
        var manager = AdventureProgressMgr.Get();
        var profile = LocalLadder.Profile;
        if (manager == null || profile == null || definition?.Enabled != true || definition.Chapters.Count == 0) return;
        foreach (var chapter in definition.Chapters)
        {
            int wing = ChapterWing(definition, chapter);
            if (wing <= 0) continue;
            bool playable = profile.CanPlayRunScenario(definition, chapter.Mission(RunDifficulty.Normal), RunDifficulty.Normal)
                || profile.CanPlayRunScenario(definition, chapter.Mission(RunDifficulty.Heroic), RunDifficulty.Heroic);
            if (!playable) continue;
            int wingProgress = profile.ChapterCleared(definition, chapter.Id, RunDifficulty.Heroic) ? 3
                : profile.ChapterCleared(definition, chapter.Id, RunDifficulty.Normal) ? 2 : 1;
            try
            {
                WingProgressMethod?.Invoke(manager, new object[] { true, wing, wingProgress });
                WingFlagsMethod?.Invoke(manager, new object[] { true, wing, 1UL });
                WingAckMethod?.Invoke(manager, new object[] { wing, 1 });
            }
            catch (Exception error) { log?.LogWarning("RUNMODE wing " + wing + " not seeded: " + (error.InnerException ?? error).Message); }
        }
    }

    private static void DropStaleMission(AdventureConfig __instance, AdventureDbId __0, AdventureModeDbId __1)
    {
        var next = ((int)__0, (int)__1);
        var definition = RunCatalog.ForAdventure(next.Item1);
        if (definition?.Chapters.Count > 0) SeedWings(definition);
        if (next != lastSelection)
        {
            bool localSwitch = definition != null || RunCatalog.ForAdventure(lastSelection.Adventure) != null;
            bool sameBook = next.Item1 == lastSelection.Adventure
                && __instance.CurrentSubScene == Assets.AdventureData.Adventuresubscene.LOCATION_SELECT;
            lastSelection = next;
            selection = new RunSelection();
            if (localSwitch && SceneMgr.IsInitialized() && SceneMgr.Get().GetMode() == SceneMgr.Mode.ADVENTURE
                && __instance.CurrentSubScene != Assets.AdventureData.Adventuresubscene.CHOOSER && !sameBook)
                __instance.ResetSubScene();
        }
        int mission = (int)(ScenarioDbId)SelectedMission.GetValue(__instance);
        if (mission <= 0) return;
        var owner = RunCatalog.ForScenario(mission) ?? RunCatalog.ForBonusScenario(mission);
        if (definition == null && owner == null) return;
        int mode = owner == null ? 0 : owner.BonusChallenge?.Scenario == mission
            ? (int)AdventureModeDbId.BONUS_CHALLENGE : owner.ModeFor(RunCatalog.DifficultyForScenario(owner, mission));
        int kept = AdventureMissionRules.Kept(mission, owner?.Client.Adventure ?? 0, mode, next.Item1, next.Item2);
        if (kept != mission) SelectedMission.SetValue(__instance, (ScenarioDbId)kept);
    }

    private static bool BookPlayMission()
    {
        var config = AdventureConfig.Get();
        var definition = Shown;
        if (!InRunMode || definition.Chapters.Count == 0) return true;
        var difficulty = ShownDifficulty;
        int selected = (int)(ScenarioDbId)SelectedMission.GetValue(config);
        if (definition.ChapterFor(selected)?.Mission(difficulty) != selected) selected = 0;
        int fallback = (int)config.GetMission();
        if (definition.ChapterFor(fallback)?.Mission(difficulty) != fallback) fallback = definition.FirstScenario(difficulty);
        int play = AdventureMissionRules.ForPlay(selected, fallback);
        if (LocalLadder.Profile?.CanPlayRunScenario(definition, play, difficulty) != true) return false;
        SelectedMission.SetValue(config, (ScenarioDbId)play);
        return true;
    }

    private static void AnomalyAvailable(AdventureDbId __0, AdventureModeDbId __1, WingDbId __2, ref bool __result)
    {
        var definition = RunCatalog.ForSelection((int)__0, (int)__1);
        if (definition?.Enabled != true) return;
        int mission = AdventureConfig.Get() is { } config ? (int)(ScenarioDbId)SelectedMission.GetValue(config) : 0;
        var chapter = definition.ChapterFor(mission);
        if (chapter != null && ChapterWing(definition, chapter) == (int)__2)
        {
            if (chapter.FixedTwist) __result = false;
        }
        else
        {
            var wing = definition.Chapters.Where(c => ChapterWing(definition, c) == (int)__2).ToList();
            if (wing.Count > 0 && wing.All(c => c.FixedTwist)) __result = false;
        }
    }

    private static bool SuppressFreeChapterPopup(ChapterPageData __0, AdventureUtils.FirstChapterFreePopupCompleteCallback __1)
    {
        var definition = Shown;
        if (!InRunMode || definition.Chapters.Count == 0 || __0?.ScenarioRecords == null
            || !__0.ScenarioRecords.Any(row => definition.ChapterFor(row.ID)?.Mission(ShownDifficulty) == row.ID))
            return true;
        __1?.Invoke();
        return false;
    }

    private static bool NoUtilRequests(ref bool __result)
    {
        if (!OwnsMatch) return true;
        __result = false;
        return false;
    }

    private static bool ShouldDisplayAdventure(AdventureDbId adventureId, ref bool __result)
    {
        RunDefinition definition = RunCatalog.ForAdventure((int)adventureId);
        if (!Enabled && definition?.Enabled != false) return true;
        __result = IsVisible(definition);
        return false;
    }

    private static bool CanPlayMode(AdventureDbId adventureId, AdventureModeDbId modeId, ref bool __result)
    {
        RunDefinition definition = RunCatalog.ForAdventure((int)adventureId);
        if (definition == null || (!Enabled && definition.Enabled)) return true;
        if (RunCatalog.ForSelection((int)adventureId, (int)modeId) != null) __result = IsVisible(definition);
        else if (definition.BonusChallenge != null && modeId == AdventureModeDbId.BONUS_CHALLENGE) __result = IsBonusPlayable(definition);
        else return true;
        return false;
    }

    private static bool AdventurePlayerShouldSee(ref AdventureDbId __result)
    {
        if (!Enabled) return true;
        if (Shown is { } shown && IsVisible(shown)) { __result = (AdventureDbId)shown.Client.Adventure; return false; }
        if (Current is { } def) { __result = (AdventureDbId)def.Client.Adventure; return false; }
        return true;
    }

    private static bool ChooserBackToModes()
    {
        if (!Enabled) return true;
        Trace("chooser back: modes");
        NativeModesMenu.Open();
        return false;
    }

    private static void ForgetGuestPickerNavigation(GuestHeroPickerTrayDisplay __instance)
    {
        // Starting a fight can destroy the picker without going through its normal Back path.
        // The static handler belongs to the current picker if a replacement already exists.
        var picker = GuestHeroPickerTrayDisplay.Get();
        if (picker == null || ReferenceEquals(picker, __instance))
            Navigation.RemoveHandler(GuestHeroPickerTrayDisplay.OnNavigateBack);
    }

    private static readonly Navigation.NavigateBackHandler LoadoutBackHandler =
        (Navigation.NavigateBackHandler)Delegate.CreateDelegate(typeof(Navigation.NavigateBackHandler),
            AccessTools.DeclaredMethod(typeof(AdventureDungeonCrawlDisplay), "OnNavigateBackFromCurrentLoadoutState"));

    // DisplayBack can leave the crawl directly. Remove both callbacks before the display clears its singleton,
    // so the chapter book and chooser can use their own handlers and the next crawl can register fresh ones.
    private static void ForgetDisplayNavigation()
    {
        Navigation.RemoveHandler(LoadoutBackHandler);
        Navigation.RemoveHandler(AdventureDungeonCrawlDisplay.OnNavigateBack);
    }

    private static int ChapterWing(RunDefinition definition, RunChapter chapter) => definition.Client.ScenarioWings
        ? GameDbf.Scenario?.GetRecord(chapter.Scenario)?.WingId ?? 0 : chapter.Wing;

    private static bool OwnsRunWing(RunDefinition definition, int wing) => definition.AllWings().Contains(wing)
        || wing > 0 && definition.Client.ScenarioWings && definition.Chapters.Any(chapter => ChapterWing(definition, chapter) == wing);

    private static bool OwnsWing(int wing, ref bool __result)
    {
        if (!Enabled || !RunCatalog.All.Any(d => IsVisible(d) && OwnsRunWing(d, wing))) return true;
        __result = true;
        return false;
    }

    private static bool OwnsOneOrMoreWings(AdventureDbId adventureID, ref bool __result)
    {
        if (!Enabled || !(RunCatalog.ForAdventure((int)adventureID) is { } definition) || !IsVisible(definition)) return true;
        __result = true;
        return false;
    }

    private static bool WingEventActive(int wing, ref bool __result)
    {
        if (!Enabled || !RunCatalog.All.Any(d => IsVisible(d) && OwnsRunWing(d, wing))) return true;
        __result = true;
        return false;
    }

    private static bool CanPlayScenario(int scenarioID, ref bool __result)
    {
        if (RunCatalog.ForScenario(scenarioID) is { } runDef)
        {
            __result = IsVisible(runDef) && (LocalLadder.Profile?.CanPlayRunScenario(runDef, scenarioID, RunCatalog.DifficultyForScenario(runDef, scenarioID)) ?? runDef.Chapters.Count == 0);
            return false;
        }
        if (!(RunCatalog.ForBonusScenario(scenarioID) is { } bonusDef)) return true;
        __result = IsBonusPlayable(bonusDef);
        return false;
    }

    private static bool HasDefeatedScenario(int scenarioID, ref bool hasUnackedProgress, ref bool __result)
    {
        var definition = RunCatalog.ForScenario(scenarioID);
        var chapter = definition?.ChapterFor(scenarioID);
        if (chapter != null)
        {
            hasUnackedProgress = false;
            __result = LocalLadder.Profile?.ChapterCleared(definition, chapter.Id, RunCatalog.DifficultyForScenario(definition, scenarioID)) == true;
            return false;
        }
        if (!(RunCatalog.ForBonusScenario(scenarioID) is { } bonusDef)) return true;
        hasUnackedProgress = false;
        __result = LocalLadder.Profile?.BonusChallengeDefeated(bonusDef) == true;
        return false;
    }

    private static bool RewardsForDefeatingScenario(int scenarioID, ref List<RewardData> __result)
    {
        if (RunCatalog.ForScenario(scenarioID)?.Chapters.Count > 0)
        {
            // LocalProfile owns the grants. A chapter must not advertise a retail reward.
            __result = new List<RewardData>();
            return false;
        }
        if (!(RunCatalog.ForBonusScenario(scenarioID) is { } bonusDef)) return true;
        __result = bonusDef.CardBackRewards
            .Where(r => IsVisible(bonusDef) && r.When == "bonusChallenge" && GameDbf.CardBack?.GetRecord(r.CardBack) != null)
            .Select(r => (RewardData)new CardBackRewardData(r.CardBack))
            .ToList();
        return false;
    }

    // A resumed crawl has only the chooser beneath it. Rebuild the same stack after retirement or
    // dismissal as on a fresh book entry. An active run or unseen banner still owns its crawl.
    private static bool ReturnToChapterBook()
    {
        RunDefinition definition = Shown;
        if (definition == null || definition.Chapters.Count == 0) return false;
        var config = AdventureConfig.Get();
        if (config.CurrentSubScene != Assets.AdventureData.Adventuresubscene.DUNGEON_CRAWL
            || (int)config.GetSelectedMode() != definition.ModeFor(ShownDifficulty)
            || definition.Entry(LocalLadder.Profile?.RunOf(definition, ShownDifficulty), difficulty: ShownDifficulty) != RunTarget.ChapterBook) return false;
        config.ResetSubScene();
        SeedWings(definition);
        config.ChangeSubScene(Assets.AdventureData.Adventuresubscene.LOCATION_SELECT);
        return true;
    }

    // Ordinary crawls return to the chooser or, for a single mode, to Modes.
    private static bool DisplayBack()
    {
        if (!InRunMode) return true;
        if (ReturnToChapterBook()) return false;
        if (UseChooser) { Trace("display back: chooser"); AdventureConfig.Get().SubSceneGoBack(); return false; }
        Trace("display back: modes");
        NativeModesMenu.Open();
        return false;
    }

    // The client's own back (Escape, the controller's back button) goes through the client's navigation, whose handler here
    // stepped back to the chooser on the subscene stack. In single-mode it goes to the Modes screen; in multi-mode it pops
    // to the chooser, answering true as the client's handler does once it has gone back.
    private static bool NavigateBack(ref bool __result)
    {
        if (!InRunMode || AdventureDungeonCrawlDisplay.Get() == null
            || AdventureConfig.Get().CurrentSubScene != Assets.AdventureData.Adventuresubscene.DUNGEON_CRAWL) return true;
        var playMat = AdventureDungeonCrawlDisplay.Get().m_playMat;
        if (playMat != null && playMat.GetPlayMatState() == AdventureDungeonCrawlPlayMat.PlayMatState.TRANSITIONING_FROM_PREV_STATE) return true;
        if (ReturnToChapterBook()) { __result = true; return false; }
        if (UseChooser) { Trace("navigation back: chooser"); AdventureConfig.Get().SubSceneGoBack(); __result = true; return false; }
        Trace("navigation back: modes");
        NativeModesMenu.Open();
        __result = true;
        return false;
    }

    // The client always loads the Retire widget and shows it only on the active run screen.
    private static void RetireSupported(AdventureDataDbfRecord __instance, ref bool __result)
    {
        if (__result || !Enabled) return;
        RunDefinition definition = RunCatalog.ForAdventure(__instance.AdventureId);
        if (definition == null || !IsVisible(definition)) return;
        __result = RunCatalog.ForSelection(__instance.AdventureId, __instance.ModeId) != null;
    }

    // The screen's Retire, confirmed. The client's own answer leaves the screen first (its Back) and saves after, so a save
    // that is refused would leave the player on the Modes screen with the run still on. A run mode saves first, with the
    // client's own request (answered by Write below), and leaves only once it is in the save. Refused,
    // the client's own handling shows its failure popup and brings the Retire button back: nothing moved, and Retire can be
    // chosen again. Cancel stays the client's: the button returns.
    private static readonly System.Reflection.MethodInfo RetireRefused = AccessTools.Method(typeof(AdventureDungeonCrawlDisplay), "HandleRetireSuccessOrFail");

    private static bool RetireAnswered(AdventureDungeonCrawlDisplay __instance, AlertPopup.Response response)
    {
        if (!InRunMode || response == AlertPopup.Response.CANCEL) return true;
        bool handled = false;
        void Answered(bool saved)
        {
            if (handled) return;
            handled = true;
            try
            {
                if (saved)
                {
                    if (ReturnToChapterBook()) return;
                    if (UseChooser) { Trace("retire saved: chooser"); AdventureConfig.Get().SubSceneGoBack(); }
                    else { Trace("retire saved: modes"); NativeModesMenu.Open(); }
                }
                // The client's answer to a refused save, unless the screen was left meanwhile.
                else if (__instance != null) RetireRefused.Invoke(__instance, new object[] { false });
            }
            catch (Exception error) { log?.LogError("RUNMODE retire answer not handled: " + error.Message); }
        }
        // The client's own request. False from it: the save was not even taken (a request for the key is pending).
        if (!GameSaveDataManager.Get().SaveSubkey(new GameSaveDataManager.SubkeySaveRequest((GameSaveKeyId)Shown.ServerKeyFor(ShownDifficulty),
                GameSaveKeySubkeyId.DUNGEON_CRAWL_IS_RUN_RETIRED, 1L), Answered)) Answered(false);
        return false;
    }

    // Retail unlock lists can include entries the offline profile has never granted.
    // Present progress from the committed clear before completing the native run-end sequence.
    private static bool AdventureUnlocks(List<AdventureHeroPowerDbfRecord> unlockedHeroPowers, List<AdventureDeckDbfRecord> unlockedDecks,
        List<AdventureLoadoutTreasuresDbfRecord> unlockedLoadoutTreasures, List<AdventureLoadoutTreasuresDbfRecord> upgradedLoadoutTreasures, Action callback)
    {
        if (!InRunMode) return true;
        RunState run = LocalLadder.Profile?.RunOf(Shown, ShownDifficulty);
        bool hasEntries = unlockedHeroPowers?.Count > 0 || unlockedDecks?.Count > 0
            || unlockedLoadoutTreasures?.Count > 0 || upgradedLoadoutTreasures?.Count > 0;
        if (hasEntries && run?.Status == RunStatus.Won && run.ChapterId != null && callback != null && DialogManager.Get() != null
            && LocalLadder.Profile.ChapterCleared(Shown, run.ChapterId, ShownDifficulty))
        {
            bool completed = false;
            void Complete()
            {
                if (completed) return;
                completed = true;
                callback();
            }
            try { Notice("Chapter cleared. Available loadouts are shown in the adventure book.", Complete); }
            catch (Exception error)
            {
                log?.LogWarning("RUNMODE unlock popup: " + error.Message);
                Complete();
            }
        }
        else callback?.Invoke();
        return false;
    }

    // A chosen bundle or treasure goes into the deck tray card by card (BasePhoneDeckTray.AddCard), which leaves the tray's
    // card count as it was; the client sets the count only when it loads a whole deck. The choice is already saved by now
    // (the client's save request is answered in place), so the count is set from the run: its cards and passive treasures.
    private static readonly System.Reflection.FieldInfo TrayDeck = AccessTools.Field(typeof(AdventureDungeonCrawlDeckTray), "m_deck");
    private static readonly System.Reflection.MethodInfo TrayCountUpdated = AccessTools.Method(typeof(BasePhoneDeckTray), "OnCardCountUpdated");

    private static void RewardChosen(AdventureDungeonCrawlDisplay __instance)
    {
        if (!InRunMode || Shown == null) return;
        try
        {
            RunState run = LocalLadder.Profile?.RunOf(Shown, ShownDifficulty);
            var tray = __instance.m_dungeonCrawlDeckTray;
            if (run == null || run.Status != RunStatus.Active || tray == null) return;
            int count = run.DeckSlots.Count;
            var deck = (CollectionDeck)TrayDeck.GetValue(tray);
            TrayCountUpdated.Invoke(tray, new object[] { count, deck?.GetMaxCardCount() ?? count });
            Trace("deck tray count " + count);
        }
        catch (Exception error) { log?.LogWarning("RUNMODE deck tray count not updated: " + error.Message); }
    }

    // A run fight ends on the client's own victory or defeat screen: its banner, then "Click to continue". A click goes back to
    // the run mode's adventure screen, which shows the run as it now stands.
    // Before the screen shows anything, it waits for its rewards, achievements and cache to be ready. None of them load for a
    // run fight (UpdateRewards is skipped), so they are marked ready here; without that
    // the screen waited for good, and only the hitbox listener below answered a click. The player's pet does not frame the
    // screen either: HasPetEndgame turns the end screen towards the pet. We start the pet XP bar after this screen.
    private static void EndScreenShowing(EndGameScreen __instance)
    {
        if (!OwnsMatch) return;
        foreach (string ready in new[] { "m_netCacheReady", "m_achievesReady", "m_rewardsLoaded" })
            AccessTools.Field(typeof(EndGameScreen), ready).SetValue(__instance, true);
        foreach (string none in new[] { "m_shouldShowRankChange", "m_shouldShowRankedCardBackProgress", "m_shouldShowRewardXpGains" })
            AccessTools.Field(typeof(EndGameScreen), none).SetValue(__instance, false);
    }

    private static bool NoPetEndgame(ref bool __result)
    {
        if (!OwnsMatch) return true;
        __result = false;
        return false;
    }

    internal static string FightXpHero => phase == FightPhase.Ended && fightXp is { } xp
        && xp.ClassXpAfter > xp.ClassXpBefore ? xp.Hero : null;

    // The scoop may show before the frame observer settles. Publish only the XP returned by a successful commit.
    internal static bool PresentFightXp()
    {
        if (!TrySettleFight() || !(fightXp is { } xp)) return false;
        try { return NativeUIProbe.PublishHeroXp(xp.Hero, xp.ClassXpBefore, xp.ClassXpAfter); }
        catch (Exception error) { log?.LogWarning("RUNMODE hero XP display: " + error.Message); return false; }
    }

    // A way out even if the client's flow stalls before it registers its own continue handler.
    private static void EndScreenShown(EndGameScreen __instance)
    {
        if (!OwnsMatch || __instance?.m_hitbox == null) return;
        string shownFight = fightId;
        __instance.m_hitbox.AddEventListener(UIEventType.RELEASE, _ => {
            if (fightId == shownFight) EndScreenContinue();
        });
        Trace("fight " + fightId + " end screen shown");
    }

    private static bool EndScreenContinueEvents(ref bool __result)
    {
        if (!OwnsMatch) return true;
        __result = false;
        return EndScreenContinue();
    }

    // The client's continue chain shows what it has to show (the pet's XP among it) and ends by leaving for the client's own
    // previous mode: a run fight answers every way into it here. The hitbox listener above and the screen's own handler both
    // answer one click.
    private static bool EndScreenContinue()
    {
        if (!OwnsMatch) return true;
        if (!SceneMgr.IsInitialized() || !InPetScene(SceneMgr.Get())) return false;
        if (continued == Time.frameCount) return false;
        continued = Time.frameCount;
        if (PetMomentActive)
        {
            NativePetMoment.ContinueRunFight();
            return false;
        }
        if (phase == FightPhase.Staged && fightMatch.Game?.State != SabberStoneCore.Enums.State.COMPLETE) return false;
        if (!TrySettleFight())
        {
            if (++saveRefusals < SaveAttempts) Notice("The fight result could not be saved. Select Continue again to retry.");
            else
            {
                GiveUpFight();
                Notice("The fight result could not be saved, so this fight does not count. Select Continue to go back.");
            }
            return false;
        }
        if (phase != FightPhase.Ended || leaving) return false;
        if (!petMomentAttempted && fightXp is { } xp)
        {
            string presentingFight = fightId;
            petMomentAttempted = true;
            PetMomentActive = true;
            petLastProgress = Time.realtimeSinceStartup;
            if (NativePetMoment.PresentRunFight(fightId, xp, () => {
                if (!PetMomentActive || fightId != presentingFight) return;
                PetMomentActive = false;
                if (SceneMgr.IsInitialized() && InPetScene(SceneMgr.Get())) LeaveEndScreen();
            })) return false;
            PetMomentActive = false;
        }
        LeaveEndScreen();
        return false;
    }

    private static void LeaveEndScreen()
    {
        leaving = true;
        Trace("fight " + fightId + " end screen continued: back to the adventure screen");
        OpenRun(fightEngine?.Definition ?? Current, fightIsBonus, fightEngine?.Difficulty ?? RunDifficulty.Normal);
    }

    private static bool leaving, petMomentAttempted;
    internal static bool PetMomentActive { get; private set; }
    private static float petLastProgress;
    private static int continued = -1, saveRefusals;
    // How often the end screen's continue may find the result unsaved before the fight is given up. The first refusals only
    // ask to try again (a save file can be busy for a moment): a save that refuses the result every time would otherwise hold
    // the player in the finished game for good.
    private const int SaveAttempts = 3;

    // In a run mode's hero picker, Play skips the client's Battle.net login check (offline it opens a reconnect dialog and
    // stops) and does the rest of its own handler: lock the buttons and play.
    private static bool PickerPlayReleased(AbsDeckPickerTrayDisplay __instance)
    {
        if (!InRunMode) return true;
        SetPickerEnabled(__instance, false);
        pickerStarting = __instance;
        try { AccessTools.Method(typeof(AbsDeckPickerTrayDisplay), "PlayGame").Invoke(__instance, null); }
        catch (Exception error) { ReportStartFailure(error); }
        finally { pickerStarting = null; }
        return false;
    }

    private static AbsDeckPickerTrayDisplay pickerStarting;

    private static void SetPickerEnabled(AbsDeckPickerTrayDisplay picker, bool enabled)
    {
        AccessTools.Method(typeof(AbsDeckPickerTrayDisplay), "SetPlayButtonEnabled").Invoke(picker, new object[] { enabled });
        AccessTools.Method(typeof(AbsDeckPickerTrayDisplay), "SetHeroButtonsEnabled").Invoke(picker, new object[] { enabled });
    }

    // Both screens Play was pressed on get their buttons back, as they do after the client's own failed game search. The hero
    // picker's handler locked its buttons here. The Dungeon Crawl screen's Play (every round after the first) disables itself
    // before it asks for the game and waits for the client's find-game event to enable it again; a start refused here raises
    // no such event, so the screen's own re-enable is called for it (its HandleGameStartupFailure).
    private static void ReportStartFailure(Exception error)
    {
        log?.LogError("RUNMODE fight not started: " + error);
        if (pickerStarting != null) SetPickerEnabled(pickerStarting, true);
        var display = AdventureDungeonCrawlDisplay.Get();
        if (display != null) display.EnablePlayButton();
        var bonus = UnityEngine.Object.FindFirstObjectByType<AdventureBonusChallengeDisplay>();
        if (bonus != null) bonus.m_playButton?.Enable();
        Notice("The fight could not start. Select Play to try again.");
    }

    private static void Notice(string text, Action dismissed = null)
    {
        var info = new AlertPopup.PopupInfo {
            m_id = "solostone.run.notice", m_headerText = Shown?.Name ?? fightEngine?.Definition.Name ?? "Solo Adventures",
            m_text = text, m_responseDisplay = AlertPopup.ResponseDisplay.OK };
        if (dismissed != null) info.m_responseCallback = (response, data) => dismissed();
        DialogManager.Get()?.ShowPopup(info);
    }

    // The run mode the adventure scene has selected, or null.
    private static RunDefinition Shown
    {
        get
        {
            var config = AdventureConfig.Get();
            return config == null ? null : RunCatalog.ForAdventure((int)config.GetSelectedAdventure());
        }
    }

    private static RunDifficulty ShownDifficulty =>
        RunCatalog.DifficultyForMode(Shown, (int)(AdventureConfig.Get()?.GetSelectedMode() ?? default));

    // The adventure screen is showing a visible shipped run mode.
    private static bool InRunMode => Enabled && SceneMgr.IsInitialized() && SceneMgr.Get().GetMode() == SceneMgr.Mode.ADVENTURE && IsVisible(Shown);

    // ---- Boss fights ----
    // Staged: the fight is under way. Settling: its game is over and its result is not in the run yet. Ended: nothing waits on
    // the fight any more (its result is saved, or the fight is given up) until the player leaves its game scene.
    private enum FightPhase { None, Staged, Settling, Ended }
    private static FightPhase phase;
    private static string fightId;
    private static RunEngine fightEngine;
    private static NativeMatch fightMatch;
    private static bool fightIsBonus;
    private static RunFightXp? fightXp;
    // The marker of a fight that did not settle, still on the save because its rollback was refused. Null once it is saved.
    private static (RunDefinition Definition, string Id, bool IsBonus, RunDifficulty Difficulty)? failedStart;

    // A run fight owns the current match from staging until the player has left its game scene.
    internal static bool OwnsMatch => phase != FightPhase.None;
    internal static bool OwnsMonsterHuntFight => phase == FightPhase.Staged && fightEngine?.Definition.Id == MonsterHuntAchievements.Mode;

    internal static bool IsStarting(NativeMatch match) =>
        phase == FightPhase.Staged && match != null && ReferenceEquals(match, fightMatch);

    private static bool showStartFailure;

    internal static void RecoverStartFailure(NativeMatch match, Exception error)
    {
        if (!IsStarting(match)) return;
        var engine = fightEngine;
        bool bonus = fightIsBonus;
        failedStart = (engine.Definition, fightId, bonus, engine.Difficulty);
        ResetFight();
        FlushFailedStart();
        log?.LogError("RUNMODE staged fight could not start: " + error);
        if (SceneMgr.Get()?.GetMode() == SceneMgr.Mode.ADVENTURE && SceneMgr.Get()?.IsTransitionNowOrPending() == false)
            ReportStartFailure(error);
        else
        {
            showStartFailure = true;
            OpenRun(engine.Definition, bonus, engine.Difficulty);
        }
    }

    // Rolls back the marker of a fight that did not settle, as soon as the save takes it. On the save, that marker refuses
    // every ladder, Arena and run start, as a fight still under way would, until a relaunch clears it: so every match start
    // and every scene change asks here first. True when no marker waits.
    internal static bool FlushFailedStart()
    {
        if (failedStart is { } failed && ClearMarker(failed.Definition, failed.Id, failed.IsBonus, failed.Difficulty)) failedStart = null;
        return failedStart == null;
    }

    // Content is admitted against the engine and the client together: a card plays only if both know it.
    private static RunEngine EngineFor(RunDefinition definition, RunDifficulty difficulty = RunDifficulty.Normal)
    {
        bool Labelled(string id) => ClientBridge.ClientKnowsCard(id);
        bool Playable(string id)
        {
            try { return SabberStoneCore.Model.Cards.FromId(id).Implemented && Labelled(id); }
            catch (KeyNotFoundException) { return false; }
        }
#if SOLOSTONE_RELEASE
        const bool developer = false;
#else
        const bool developer = true;
#endif
        return new RunEngine(RunAdmission.Evaluate(definition, Playable, Labelled, RunClassCards.ClassCards), allowIncomplete: developer, report: message => log?.LogWarning(message), difficulty: difficulty);
    }

    // The client's Dungeon Run play button (and every later adventure's) asks the server for a game with the chosen hero on
    // the adventure's mission. A run mode's mission is played here: the run starts (or continues), its fight is marked
    // under way and staged as an encounter. Any other game goes on to the client's own code.
    private static bool FindGameWithHero(int missionId, int heroCardDbId)
    {
        RunDefinition definition = RunCatalog.ForScenario(missionId);
        if (definition == null) return true;
        try
        {
            if (!IsVisible(definition)) throw new InvalidOperationException(definition.Id + " is unavailable.");
            var difficulty = RunCatalog.DifficultyForScenario(definition, missionId);
            if (Shown != definition || ShownDifficulty != difficulty)
                throw new InvalidOperationException("The selected adventure or difficulty has changed.");
            StartFight(definition, heroCardDbId, missionId, difficulty);
        }
        catch (Exception error) { ReportStartFailure(error); }
        return false;
    }

    private static bool FindGame(int missionId)
    {
        if (RunCatalog.ForScenario(missionId)?.ChapterFor(missionId)?.FixedHeroId is string fixedHero)
            return FindGameWithHero(missionId, Dbf(fixedHero));
        RunDefinition definition = RunCatalog.ForBonusScenario(missionId);
        if (definition == null) return true;
        try
        {
            if (!IsVisible(definition)) throw new InvalidOperationException(definition.Id + " is unavailable.");
            StartBonusFight(definition);
        }
        catch (Exception error) { ReportStartFailure(error); }
        return false;
    }

    // The seed reserved for the next new run of each mode, so the Round 1 boss previewed on the "Choose" screen is the exact
    // opponent faced once a class is picked and Play is pressed.
    private static readonly Dictionary<(string, RunDifficulty), long> pendingSeeds = new Dictionary<(string, RunDifficulty), long>();

    private static long PendingSeed(RunDefinition definition, RunDifficulty difficulty = RunDifficulty.Normal)
    {
        if (!pendingSeeds.TryGetValue((definition.Id, difficulty), out long seed))
        {
            seed = BitConverter.ToInt32(Guid.NewGuid().ToByteArray(), 0) & 0x7fffffff;
            pendingSeeds[(definition.Id, difficulty)] = seed;
        }
        return seed;
    }

#if ENGINE_SOURCE
    private static RunLoadout ResolveClientLoadout(RunEngine engine, RunChapter chapter, string hero, TAG_CLASS cls, long seed)
    {
        RunDefinition definition = engine.Definition;
        var adventure = (AdventureDbId)definition.Client.Adventure;
        var key = (GameSaveKeyId)definition.ServerKeyFor(engine.Difficulty);
        if (chapter == null || selection.Mission != 0 && selection.Mission != chapter.Mission(engine.Difficulty)
            || selection.Class != 0 && selection.Class != (int)cls)
            throw new InvalidOperationException("Run selection belongs to another chapter or class.");

        var powers = AdventureUtils.GetHeroPowersForAdventureAndClass(adventure, cls)
            .Where(record => selection.HeroPower == 0 || record.CardId == selection.HeroPower);
        var power = powers.FirstOrDefault(record => AdventureUtils.AdventureHeroPowerIsUnlocked(key, record, out _, out _));
        var decks = AdventureUtils.GetDecksForAdventureAndClass(adventure, cls)
            .Where(record => selection.StarterDeck == 0 || record.DeckId == selection.StarterDeck);
        var deck = decks.FirstOrDefault(record => AdventureUtils.AdventureDeckIsUnlocked(key, record, out _, out _));
        if (power == null || deck == null) throw new InvalidOperationException("Choose an unlocked Hero Power and starter deck.");

        var rows = GameDbf.DeckCard?.GetRecords(row => row.DeckId == deck.DeckId);
        var cards = rows?.Select(row => SabberStoneCore.Model.Cards.FromAssetId(row.CardId)).ToArray() ?? Array.Empty<SabberStoneCore.Model.Card>();
        if (cards.Length == 0 || cards.Any(card => card == null))
            throw new InvalidOperationException("The selected starter deck is unavailable.");
        string cardClass = cls.ToString();
        IReadOnlyList<string> ids = cards.Select(card => card.Id).ToArray();
        if (ids.Count == 1 && cards[0].Class.ToString() == cardClass && ids[0].Length == 8
            && ids[0].StartsWith("DALA_80", StringComparison.Ordinal) && ids[0][7] >= '0' && ids[0][7] <= '8')
            ids = HeistCatalog.RandomStart(cardClass, new System.Random(StableSeed.Derive(seed, 0x53544152)), engine.Admission.CanPlay);
        var selectedPower = SabberStoneCore.Model.Cards.FromAssetId(power.CardId);
        if (selectedPower?.Type != SabberStoneCore.Enums.CardType.HERO_POWER)
            throw new InvalidOperationException("The selected Hero Power is unavailable.");
        if (ids.Count != 10)
            throw new InvalidOperationException("The selected starter deck must contain ten playable cards.");
        return new RunLoadout {
            HeroId = hero, HeroPowerId = selectedPower.Id,
            StarterDeckId = deck.DeckId.ToString(System.Globalization.CultureInfo.InvariantCulture), Deck = ids,
        };
    }

#endif

    private static void StartFight(RunDefinition definition, int heroCardDbId, int missionId, RunDifficulty difficulty)
    {
        LocalProfile profile = LocalLadder.Profile ?? throw new InvalidOperationException("No save is loaded.");
        if (OwnsMatch) throw new InvalidOperationException("A run fight is already staged.");
        // The marker of a fight that did not settle goes off the save before another is set on it.
        if (!FlushFailedStart()) throw new InvalidOperationException("The last fight is still marked on the save.");
        if (!profile.CanPlayRunScenario(definition, missionId, difficulty))
            throw new InvalidOperationException(definition.Id + ": this chapter is not available.");
        RunEngine engine = EngineFor(definition, difficulty);
        RunState run = profile.RunOf(definition, difficulty);
        if (run == null || run.Status != RunStatus.Active)
        {
            // A new run with the class of the hero picked in the client (guest-hero runs use RunClassStart.Hero; class runs use
            // the class's base hero while skins stay cosmetic).
            var chapter = definition.ChapterFor(missionId);
            long seed = PendingSeed(definition, difficulty);
            string baseHero, cls;
            RunLoadout loadout;
            IReadOnlyList<string> starterDeck = null;
            if (chapter?.FixedHeroId != null)
            {
                baseHero = chapter.FixedHeroId;
                cls = chapter.FixedClass;
                loadout = null;
            }
            else
            {
                var hero = SabberStoneCore.Model.Cards.FromAssetId(heroCardDbId) ?? SkinClassHero(heroCardDbId)
                    ?? throw new ArgumentException("Unknown hero " + heroCardDbId);
                cls = hero.Class.ToString();
#if ENGINE_SOURCE
                if (definition.BuildDynamicLoadout != null)
                {
                    baseHero = hero.Id;
                    loadout = ResolveDynamicLoadout(definition, chapter, difficulty, hero, out starterDeck);
                }
                else
#endif
                {
                    baseHero = chapter?.Loadouts.Count > 0 ? hero.Id
                        : definition.ClassStart(cls)?.Hero ?? SabberStoneCore.Model.Cards.HeroCard(hero.Class).Id;
                    loadout =
#if ENGINE_SOURCE
                        definition.UsesClientLoadouts ? ResolveClientLoadout(engine, chapter, baseHero, (TAG_CLASS)hero.Class, seed) :
#endif
                        selection.Resolve(chapter, difficulty, baseHero, (int)hero.Class, Dbf, engine.Admission);
                }
            }
            run = profile.StartRun(engine, cls, baseHero, seed, missionId, loadout, starterDeck);
            selection = new RunSelection();
            pendingSeeds.Remove((definition.Id, difficulty));
            Trace("run started " + definition.Id + " class=" + cls + " hero=" + baseHero + " seed=" + run.Seed);
        }
        LocalRunFight fight = profile.BeginRunFight(engine);
        try
        {
            EncounterSpec encounter = fight.Encounter.ToSpec(definition);
            Trace("fight " + fight.Id + " round=" + fight.Encounter.Round + " boss=" + fight.Encounter.Boss.Id + " health=" + fight.Encounter.PlayerHealth
                + " deck=" + encounter.PlayerDeck.Count + " passives=" + (encounter.PlayerLoadout?.Count ?? 0));
            NativeMatch prepared = ClientBridge.PrepareRunMatch(encounter, Environment.TickCount & 0x7fffffff);
            DebugScenario scenario = null;
#if !SOLOSTONE_RELEASE
            scenario = DebugScenario.Read(null, message => log?.LogWarning(message), ClientBridge.ClientKnowsCard, DebugScenario.RunId, NativeTestControl.DiagnosticsEnabled);
#endif
            fightId = fight.Id;
            fightEngine = engine;
            fightMatch = prepared;
            fightIsBonus = false;
            phase = FightPhase.Staged;
            ClientBridge.StartRunMatch(prepared, "run:" + fight.Id, scenario);
        }
        catch
        {
            phase = FightPhase.None;
            fightId = null;
            fightEngine = null;
            fightMatch = null;
            fightIsBonus = false;
            failedStart = (definition, fight.Id, false, difficulty);
            FlushFailedStart();
            throw;
        }
    }

#if ENGINE_SOURCE
    private static RunLoadout ResolveDynamicLoadout(RunDefinition definition, RunChapter chapter, RunDifficulty difficulty,
        SabberStoneCore.Model.Card hero, out IReadOnlyList<string> cards)
    {
        if (selection.Mission != 0 && selection.Mission != chapter.Mission(difficulty)
            || selection.Class != 0 && selection.Class != (int)hero.Class)
            throw new InvalidOperationException("The selected run loadout belongs to another chapter or hero.");
        var adventure = (AdventureDbId)definition.Client.Adventure;
        var key = (GameSaveKeyId)definition.ServerKeyFor(difficulty);
        var cls = (TAG_CLASS)hero.Class;
        var deckRecord = AdventureUtils.GetDecksForAdventureAndClass(adventure, cls)
            .Where(record => selection.StarterDeck == 0 || record.DeckId == selection.StarterDeck)
            .FirstOrDefault(record => AdventureUtils.AdventureDeckIsUnlocked(key, record, out _, out _))
            ?? throw new InvalidOperationException("Choose an unlocked starter deck for this hero.");
        var ids = new List<string>();
        var seen = new HashSet<int>();
        var deck = GameDbf.Deck?.GetRecord(deckRecord.DeckId)
            ?? throw new InvalidOperationException("Choose a starter deck.");
        for (int id = deck.TopCardId; id != 0;)
        {
            if (!seen.Add(id)) throw new InvalidOperationException("Cycle in starter deck.");
            var row = GameDbf.DeckCard.GetRecord(id)
                ?? throw new InvalidOperationException("Missing starter deck card " + id);
            ids.Add(SabberStoneCore.Model.Cards.FromAssetId(row.CardId)?.Id ?? row.CardRecord.NoteMiniGuid);
            id = row.NextCard;
        }
        cards = ids;
        string powerId = selection.HeroPower == 0 ? null : SabberStoneCore.Model.Cards.FromAssetId(selection.HeroPower)?.Id;
        string treasureId = selection.SignatureTreasure == 0 ? null : SabberStoneCore.Model.Cards.FromAssetId(selection.SignatureTreasure)?.Id;
        return definition.BuildDynamicLoadout(hero.Id, difficulty, deckRecord.DeckId, ids, powerId, treasureId);
    }
#endif

    private static void StartBonusFight(RunDefinition definition)
    {
        LocalProfile profile = LocalLadder.Profile ?? throw new InvalidOperationException("No save is loaded.");
        if (OwnsMatch) throw new InvalidOperationException("A run fight is already staged.");
        if (!FlushFailedStart()) throw new InvalidOperationException("The last fight is still marked on the save.");
        RunEngine engine = EngineFor(definition);
        LocalBonusFight fight = profile.BeginBonusFight(engine);
        try
        {
            Trace("bonus fight " + fight.Id + " scenario=" + fight.Spec.MissionId + " boss=" + fight.Spec.NpcHero
                + " player=" + fight.Spec.PlayerHero + " deck=" + fight.Spec.PlayerDeck.Count);
            NativeMatch prepared = ClientBridge.PrepareRunMatch(fight.Spec, Environment.TickCount & 0x7fffffff);
            DebugScenario scenario = null;
#if !SOLOSTONE_RELEASE
            scenario = DebugScenario.Read(null, message => log?.LogWarning(message), ClientBridge.ClientKnowsCard, DebugScenario.RunId, NativeTestControl.DiagnosticsEnabled);
#endif
            fightId = fight.Id;
            fightEngine = engine;
            fightMatch = prepared;
            fightIsBonus = true;
            phase = FightPhase.Staged;
            ClientBridge.StartRunMatch(prepared, "bonus:" + fight.Id, scenario);
        }
        catch
        {
            phase = FightPhase.None;
            fightId = null;
            fightEngine = null;
            fightMatch = null;
            fightIsBonus = false;
            failedStart = (definition, fight.Id, true, RunDifficulty.Normal);
            FlushFailedStart();
            throw;
        }
    }

    // Rolls back the marker of a fight that will not settle. False when the save refused even that: the marker then stays
    // noted (failedStart) until FlushFailedStart saves its rollback.
    private static bool ClearMarker(RunDefinition definition, string id, bool isBonus, RunDifficulty difficulty)
    {
        try
        {
            if (isBonus) LocalLadder.Profile.CancelBonusFight(definition, id);
            else LocalLadder.Profile.CancelRunFight(definition, id, difficulty);
            return true;
        }
        catch (Exception error) { log?.LogError("RUNMODE fight marker not cleared: " + error.Message); return false; }
    }

    // The class hero of a hero skin's card (as a new deck maps it), or null for any other card.
    private static SabberStoneCore.Model.Card SkinClassHero(int heroCardDbId)
    {
        string skin;
        try { skin = heroCardDbId > 0 ? GameUtils.TranslateDbIdToCardId(heroCardDbId, false) : null; }
        catch (Exception) { return null; }
        string classHero = skin == null ? null : NativeUIProjection.CreateRequestHero(skin, LocalShop.Default.HeroSkinClass);
        if (classHero == null) return null;
        Trace("run hero skin " + skin + " plays as " + classHero);
        return SabberStoneCore.Model.Cards.FromId(classHero);
    }

    // ClientBridge.Update, every frame: a finished fight settles into its run once (Won, Lost, or a tie).
    internal static void Observe(NativeMatch match)
    {
        if (phase == FightPhase.Staged && ReferenceEquals(match, fightMatch)) TrySettleFight();
    }

    internal static bool InterruptFight(NativeMatch match, bool leftGameplay, bool disconnected)
    {
        if ((!leftGameplay && !disconnected) || !IsStarting(match)
            || match.Game?.State == SabberStoneCore.Enums.State.COMPLETE) return false;
        GiveUpFight();
        ResetFight();
        return true;
    }

    private static bool TrySettleFight()
    {
        if (phase == FightPhase.Ended) return true;
        var match = fightMatch;
        if (match?.Game?.State != SabberStoneCore.Enums.State.COMPLETE) return false;
        if (phase == FightPhase.Staged)
        {
            phase = FightPhase.Settling;
            saveRefusals = 0;
        }
        LocalProfile profile = LocalLadder.Profile;
        RunFightResult result;
        RunState run = null;
        try
        {
            var outcome = MatchOutcome.From(match.Game, match.HumanConceded);
            result = outcome.Result == "Won" ? RunFightResult.Won : outcome.Result == "Lost" ? RunFightResult.Lost : RunFightResult.Tied;
            bool debugFight = match.DebugScenario != null || match.NpcConcededForTest;
            if (fightIsBonus)
            {
                bool bonusWon = profile.ResolveBonusFight(fightEngine, fightId, result, out RunFightXp bonusXp,
                    conceded: outcome.Conceded, debugFight: debugFight);
                fightXp = bonusXp;
                phase = FightPhase.Ended;
                if (bonusWon && CollectionManager.Get() != null)
                {
                    // Same as the run-clear path: cosmetics refresh now, the pet XP event waits for the pet moment.
                    try { NativeUIProbe.RefreshCosmetics(notifyPetXp: false); }
                    catch (Exception error) { log?.LogWarning("RUNMODE bonus cosmetics refresh: " + error.Message); }
                }
                Trace("bonus fight " + fightId + " " + result + " defeated=" + bonusWon);
                LocalLadder.RewardPresentationComplete();
                return true;
            }
            // Cards the fight added to the run deck ("Add it to your Dungeon Deck"); engine builds only (ENGINE_SOURCE).
            IReadOnlyList<string> additions = null;
            IReadOnlyList<string> removals = null;
            IReadOnlyList<RunDeckEdit> edits = null;
            IReadOnlyDictionary<string, long> counters = null;
            int? bossHealth = match.Game.Player2.Hero.Health;
#if ENGINE_SOURCE
            if (!SabberStoneCore.Actions.RunDeckRules.HasSlots(match.Game.Player1))
                additions = SabberStoneCore.Actions.RunDeckRules.Of(match.Game.Player1);
            removals = SabberStoneCore.Actions.RunDeckRules.RemovedPassives(match.Game.Player1);
            var mutations = SabberStoneCore.Actions.RunDeckRules.MutationsOf(match.Game.Player1);
            if (mutations.Any(edit => edit.Kind == SabberStoneCore.Actions.RunDeckMutationKind.Escape)) result = RunFightResult.Escaped;
            edits = SabberStoneCore.Actions.RunDeckRules.EditsOf(match.Game.Player1)
                .Select(edit => new RunDeckEdit {
                    Kind = edit.Kind switch {
                        SabberStoneCore.Actions.RunDeckRules.EditKind.AddCard => RunDeckEditKind.Add,
                        SabberStoneCore.Actions.RunDeckRules.EditKind.RemoveCard => RunDeckEditKind.Remove,
                        SabberStoneCore.Actions.RunDeckRules.EditKind.AddEnchantment => RunDeckEditKind.Enchant,
                        _ => throw new InvalidOperationException("Unknown run slot edit.")
                    },
                    SlotId = edit.Slot, CardId = edit.Card.Id
                })
                .Concat(mutations.Where(edit => edit.Kind != SabberStoneCore.Actions.RunDeckMutationKind.Escape)
                .Select(edit => new RunDeckEdit { Kind = (RunDeckEditKind)Enum.Parse(typeof(RunDeckEditKind), edit.Kind.ToString()),
                    SlotId = edit.SlotId, CardId = edit.CardId, Amount = edit.Amount, IsPassive = edit.IsPassive })).ToList();
            int healthBonus = SabberStoneCore.CardSets.Client.Adventures.SharedAdventure.AdventureTavernRules.StartingHealthBonus(match.Game.Player1);
            if (healthBonus > 0)
                edits = edits.Concat(new[] { new RunDeckEdit { Kind = RunDeckEditKind.StartingHealth, Amount = healthBonus } }).ToList();
#endif
#if ENGINE_SOURCE
            if (fightEngine.Definition.SettleMatch != null)
            {
                var edited = edits.ToList();
                var encounter = match.ActiveEncounter;
                fightEngine.Definition.SettleMatch(match.Game,
                    encounter.BossPhaseThresholds?.Count > 0 ? encounter.NpcStartingHealth : 0,
                    ref result, ref bossHealth, edited, out counters);
                edits = edited;
            }
#endif
            run = profile.ResolveRunFight(fightEngine, fightId, result, out RunFightXp xp, additions, passiveRemovals: removals,
                conceded: outcome.Conceded, debugFight: debugFight, remainingBossHealth: bossHealth, edits: edits, counterDeltas: counters);
            fightXp = xp;
        }
        catch (Exception error)
        {
            log?.LogError("RUNMODE fight result not saved: " + error);
            return false;
        }
        phase = FightPhase.Ended;
        try
        {
            var definition = fightEngine.Definition;
            if (definition.Chapters.Count > 0) SeedWings(definition);
            var key = (GameSaveKeyId)definition.ServerKeyFor(fightEngine.Difficulty);
            RefreshSaveKey(key);
            var display = AdventureDungeonCrawlDisplay.Get();
            if (display != null) RewardChosen(display);
        }
        catch (Exception error) { log?.LogWarning("RUNMODE saved fight cache update: " + error.Message); }
        if (run != null && run.Status != RunStatus.Active && run.BossesDefeated > 0) NativeCrafting.RefreshProfileDust(profile);
        if (run != null && run.Status == RunStatus.Won && CollectionManager.Get() != null)
        {
            // Hero-skin ownership (e.g. the run's Elise or a Monster Hunt skin) refreshes at once; the pet XP event
            // waits for the end-of-fight pet moment (NativePetMoment.PresentRunFight on Continue), so the refresh stays silent.
            try { NativeUIProbe.RefreshCosmetics(notifyPetXp: false); }
            catch (Exception error) { log?.LogWarning("RUNMODE cosmetics refresh: " + error.Message); }
        }
        Trace("fight " + fightId + " " + result + " -> run " + run.Status + " round=" + run.Round + " next=" + (run.NextBoss ?? "-")
            + " offer=" + (run.Offer?.Kind.ToString() ?? "-"));
        // The ladder's screen state follows every staged match; a run fight releases it here (it has no ladder receipt).
        LocalLadder.RewardPresentationComplete();
        return true;
    }

    // Keep the run at its pre-fight checkpoint when play was interrupted or the result could not be saved.
    private static void GiveUpFight()
    {
        Trace("fight " + fightId + " given up: replay from the pre-fight save");
        phase = FightPhase.Ended;
        failedStart = (fightEngine.Definition, fightId, fightIsBonus, fightEngine.Difficulty);
        FlushFailedStart();
        // As after a saved result: the ladder's screen state followed the staged fight.
        LocalLadder.RewardPresentationComplete();
    }

    // The adventure scene's subscene, each time the client changes it. The change to the run mode's screen is asked for, not
    // done: a line that logged it when it was asked for read as if the scene had stayed on the chooser.
    private static Assets.AdventureData.Adventuresubscene? subsceneSeen;
    private static void TraceSubscene()
    {
        var config = AdventureConfig.Get();
        if (config == null || config.CurrentSubScene == subsceneSeen) return;
        subsceneSeen = config.CurrentSubScene;
        if (InRunMode) Trace("adventure subscene " + subsceneSeen);
    }

    // NativeUIProbe.Update: once the fight's game scene is gone, the fight no longer owns anything. A scene left while the
    // result is still unsaved saves it one last time; a save that refuses it again does not keep the fight owned, and with it
    // every navigation, for the rest of the session (the fight is given up).
    internal static void Update()
    {
        PresentWaitingRunRewards();
        TraceSubscene();
        if (pendingServes.Count > 0 && NativeUIProbe.SceneSettled && Time.realtimeSinceStartup >= nextServeRetry)
        {
            nextServeRetry = Time.realtimeSinceStartup + 1f;
            foreach (var key in pendingServes.ToArray()) RefreshSaveKey(key);
        }
        var scene = SceneMgr.IsInitialized() ? SceneMgr.Get() : null;
        if (scene == null || scene.GetMode() == SceneMgr.Mode.GAMEPLAY || scene.IsTransitionNowOrPending()) return;
        if (phase == FightPhase.Settling && !TrySettleFight()) GiveUpFight();
        if (phase != FightPhase.Ended) return;
        Trace("fight " + fightId + " left its game scene for " + scene.GetMode());
        ClientBridge.ReleaseMatch(fightMatch);
        var xp = fightXp;
        ResetFight();
        if (!(xp is { } settled)) return;
        bool heroChanged = settled.ClassXpAfter > settled.ClassXpBefore;
        bool petChanged = settled.PetXpAfter > settled.PetXpBefore;
        if (!heroChanged && !petChanged) return;
        try { NativeUIProbe.PublishProfileHeroLevels(); }
        catch (Exception error) { log?.LogWarning("RUNMODE hero levels refresh: " + error.Message); }
        if (petChanged) NativeUIProbe.PendingSilentPets = true;
        try { NativeUIProbe.RefreshCoreProgression(); }
        catch (Exception error) { log?.LogWarning("RUNMODE collection refresh: " + error.Message); }
    }

    private static void ResetFight()
    {
        phase = FightPhase.None; fightId = null; fightEngine = null; fightMatch = null; fightIsBonus = false; leaving = false;
        petMomentAttempted = false;
        fightXp = null;
    }

    private static bool InPetScene(SceneMgr scene) => scene != null
        && scene.GetMode() == SceneMgr.Mode.GAMEPLAY && !scene.IsTransitionNowOrPending();

    internal static void UpdatePetMoment()
    {
        if (!PetMomentActive) return;
        bool inScene = SceneMgr.IsInitialized() && InPetScene(SceneMgr.Get());
        if (inScene && NativePetMoment.RunFightAwaitingPlayer) petLastProgress = Time.realtimeSinceStartup;
        if (inScene && Time.realtimeSinceStartup - petLastProgress < LocalResultsFlow.PetStallSeconds) return;
        PetMomentActive = false;
        NativePetMoment.RetireRunFight();
        if (!inScene) return;
        log?.LogWarning("RUNMODE pet XP presentation stalled; continuing to adventure");
        LeaveEndScreen();
    }

    internal static void Open()
    {
        NativeAdventureShell.EnsureRegistered();
        if (UseChooser)
        {
            openDefinition = null;
            openTarget = RunTarget.Chooser;
            log?.LogInfo("RUNMODE open chooser");
            NativeUIProbe.Navigate(SceneMgr.Mode.ADVENTURE);
            return;
        }
        OpenRun(Current, bonusChallenge: false);
    }

    private static void OpenRun(RunDefinition definition, bool bonusChallenge, RunDifficulty difficulty = RunDifficulty.Normal)
    {
        var target = IsVisible(definition) ? definition.Entry(LocalLadder.Profile?.RunOf(definition, difficulty), bonusChallenge, difficulty) : RunTarget.None;
        if (target == RunTarget.None) { NativeModesMenu.Open(); return; }
        NativeAdventureShell.EnsureRegistered();
        AdventureModeDbId mode = bonusChallenge ? AdventureModeDbId.BONUS_CHALLENGE : (AdventureModeDbId)definition.ModeFor(difficulty);
        AdventureConfig.Get().SetSelectedAdventureMode((AdventureDbId)definition.Client.Adventure, mode);
        log?.LogInfo("RUNMODE open " + definition.Id + " adventure=" + definition.Client.Adventure + " mode=" + mode);
        openDefinition = definition;
        openDifficulty = difficulty;
        openTarget = target;
        NativeUIProbe.Navigate(SceneMgr.Mode.ADVENTURE);
    }

    private static RunTarget openTarget;
    private static RunDefinition openDefinition;
    private static RunDifficulty openDifficulty;

    // The adventure scene, waking up, restores the last adventure from the options and falls back to Practice for one the
    // account does not own; coming back from a run fight it then waits for Practice's save data forever. While a run mode is
    // opened directly (single-mode or returning from a fight), it reaches its subscene by ResetSubScene() then ChangeSubScene(...)
    // so the chooser remains on the subscene back stack.
    private static void AdventureSceneAwake(AdventureConfig __instance)
    {
        if (!Enabled || openTarget == RunTarget.None) return;
        if (openTarget == RunTarget.Chooser)
        {
            if (Current is { } initial) __instance.SetSelectedAdventureMode((AdventureDbId)initial.Client.Adventure, (AdventureModeDbId)initial.Client.Mode);
            __instance.ResetSubScene();
            Trace("adventure scene awake: chooser");
            return;
        }
        RunDefinition target = openDefinition ?? Current;
        if (target == null) return;
        if (openTarget == RunTarget.BonusChallenge)
        {
            __instance.SetSelectedAdventureMode((AdventureDbId)target.Client.Adventure, AdventureModeDbId.BONUS_CHALLENGE);
            __instance.ResetSubScene();
            __instance.ChangeSubScene(Assets.AdventureData.Adventuresubscene.BONUS_CHALLENGE);
            Trace("adventure scene awake: selected " + target.Id + " bonus");
            return;
        }
        __instance.SetSelectedAdventureMode((AdventureDbId)target.Client.Adventure, (AdventureModeDbId)target.ModeFor(openDifficulty));
        __instance.ResetSubScene();
        if (openTarget == RunTarget.ChapterBook) __instance.ChangeSubSceneToSelectedAdventure();
        else __instance.ChangeSubScene(Assets.AdventureData.Adventuresubscene.DUNGEON_CRAWL);
        Trace("adventure scene awake: selected " + target.Id);
    }

    // The Adventure Chooser's Choose (and the chapter book and single-mode fallback here) go through the client's own step into the selected adventure,
    // which never reads the save. Every entry into a run adventure goes where SoloStone's Entry goes instead: a chapter run
    // on display opens on its run (by ChangeSubScene, as AdventureSceneAwake does), and an adventure SoloStone cannot open
    // goes back to the Modes screen. Anything else is the client's own step.
    private static bool choosingAdventure;
    private static bool ChooseSelectedAdventure(AdventureConfig __instance)
    {
        if (!Enabled || choosingAdventure) return true;
        RunDefinition definition = RunCatalog.ForAdventure((int)__instance.GetSelectedAdventure());
        if (definition == null) return true;
        AdventureModeDbId mode = __instance.GetSelectedMode();
        RunTarget? target = IsVisible(definition)
            ? definition.ClientEntryOverride((int)mode, mode == AdventureModeDbId.BONUS_CHALLENGE, LocalLadder.Profile?.RunOf(definition, RunCatalog.DifficultyForMode(definition, (int)mode)))
            : RunTarget.None;
        if (target == null) return true;
        // Only the chooser's own Choose is turned back to Modes. Any other caller (a scene restoring a remembered pick while it
        // loads) keeps the client's step rather than navigating away in the middle of it.
        if (target == RunTarget.None && __instance.CurrentSubScene != Assets.AdventureData.Adventuresubscene.CHOOSER) return true;
        choosingAdventure = true;
        try
        {
            if (target == RunTarget.DungeonCrawl)
            {
                Trace("chosen " + definition.Id + ": run on display");
                __instance.ChangeSubScene(Assets.AdventureData.Adventuresubscene.DUNGEON_CRAWL);
            }
            else
            {
                Trace("chosen " + definition.Id + ": unavailable");
                NativeModesMenu.Open();
            }
        }
        finally { choosingAdventure = false; }
        return false;
    }

    internal static void SceneLoaded()
    {
        if (!Enabled) return;
        foreach (var chapterDef in RunCatalog.All)
            if (chapterDef.Enabled && chapterDef.Chapters.Count > 0) SeedWings(chapterDef);
        var config = AdventureConfig.Get();
        Trace("adventure scene loaded: selected=" + config.GetSelectedAdventure() + "/" + config.GetSelectedMode() + " subscene=" + config.CurrentSubScene);
        // Preserve the single-mode fallback on unsolicited scene loads too, but never force
        // a chapter book or a returning bonus challenge onto the default crawl.
        var target = openTarget;
        openTarget = RunTarget.None;
        openDefinition = null;
        if (!UseChooser && Current is { } single && target == RunTarget.None && single.Chapters.Count == 0)
        {
            if (config.GetSelectedAdventure() != (AdventureDbId)single.Client.Adventure || config.GetSelectedMode() != (AdventureModeDbId)single.Client.Mode)
                config.SetSelectedAdventureMode((AdventureDbId)single.Client.Adventure, (AdventureModeDbId)single.Client.Mode);
            if (config.CurrentSubScene != Assets.AdventureData.Adventuresubscene.DUNGEON_CRAWL) config.ChangeSubSceneToSelectedAdventure();
        }
        foreach (var key in pendingServes.ToArray()) RefreshSaveKey(key);
        QueueSceneRewards(config);
        if (showStartFailure)
        {
            showStartFailure = false;
            Notice("The fight could not start. Select Play to try again.");
        }
    }

    private static void QueueSceneRewards(AdventureConfig config)
    {
        var profile = LocalLadder.Profile;
        if (profile == null) return;
        bool chooser = config.CurrentSubScene == Assets.AdventureData.Adventuresubscene.CHOOSER;
        bool bonus = config.CurrentSubScene == Assets.AdventureData.Adventuresubscene.BONUS_CHALLENGE;
        foreach (var definition in chooser ? VisibleDefinitions() : new[] { Shown })
        {
            if (definition == null) continue;
            foreach (var difficulty in chooser ? definition.Difficulties() : new[] { ShownDifficulty })
            {
                if (profile.NextRunReward(new[] { definition }, definition, chooser, bonus,
                    id => GameDbf.CardBack?.GetRecord(id) != null, difficulty) == null) continue;
                QueueRunRewards(definition, difficulty: difficulty);
                return;
            }
        }
    }

    // ---- Rewards ----
    // A run's end-of-run rewards (#27: gold, dust, packs) and the mode's card backs (Dungeon Run: Candle King) show in the
    // client's own reward display; the grants themselves were committed with the run's end (LocalProfileRuns). They wait
    // until the adventure screen is settled and the run-end banner ("Dungeon cleared with ...") is closed, then show
    // together in one batch: the currencies and packs first, the card backs behind them, so neither can overlap or drop
    // the other. Dismissed, they count as shown — and only then: closing the game with the popup up re-presents the same
    // receipts next launch, never re-granting them. Retire can also show on the Modes screen it returns to.
    private static (RunDefinition Definition, bool AfterRetire, RunDifficulty Difficulty)? rewardsWaiting;
    private static RunRewardPresentation presentingRewards;

    // Adventure and Modes use large scene defaults. Scale both native animation targets for our item
    // so the run reward keeps the same punch, positioning and click flow at a smaller size on any layout.
    private static void ScaleRunReward(Reward __1, ref Vector3 __3, ref Vector3 __4)
    {
        if (presentingRewards?.OwnsDungeonReward(__1) != true) return;
        float runRewardScale = LocalRewardPresentation.RunRewardScale(__4.x, __4.y, __4.z);
        __3 *= runRewardScale;
        __4 *= runRewardScale;
    }

    private static void QueueRunRewards(RunDefinition definition, bool afterRetire = false, RunDifficulty difficulty = RunDifficulty.Normal)
    {
        if (definition != null) rewardsWaiting = (definition, afterRetire, difficulty);
    }

    private static void PresentWaitingRunRewards()
    {
        if (presentingRewards != null)
        {
            presentingRewards.Update();
            return;
        }
        if (!(rewardsWaiting is { } waiting) || !NativeUIProbe.SceneSettled) return;
        var mode = SceneMgr.Get().GetMode();
        if (mode != SceneMgr.Mode.ADVENTURE && !(waiting.AfterRetire && mode == SceneMgr.Mode.GAME_MODE)) return;
        var popups = PopupDisplayManager.Get();
        if (popups?.RewardPopups == null || popups.IsShowing || RewardBoxesDisplay.Get() != null
            || BannerManager.Get()?.IsShowing == true || DialogManager.Get()?.ShowingDialog() == true) return;
        RunDefinition definition = waiting.Definition;
        rewardsWaiting = null;
        LocalProfile profile = LocalLadder.Profile;
        if (profile == null) return;
        var receipts = profile.UnshownRunRewards(definition, waiting.Difficulty);
        var backs = profile.UnshownRunCardBacks(definition, waiting.Difficulty).Where(id => GameDbf.CardBack?.GetRecord(id) != null).ToList();
        var receiptIds = receipts.Select(receipt => receipt.Id).ToList();
        int gold = receipts.Sum(receipt => receipt.Gold), dust = receipts.Sum(receipt => receipt.Dust);
        var items = new List<RewardData>();
        if (gold > 0) items.Add(new GoldRewardData(gold));
        if (dust > 0) items.Add(new ArcaneDustRewardData(dust));
        foreach (var packs in receipts.SelectMany(receipt => receipt.PackTypes).GroupBy(type => type, StringComparer.Ordinal))
            items.Add(new BoosterPackRewardData(BoosterId(packs.Key), packs.Count()));
        items.AddRange(backs.Select(id => (RewardData)new CardBackRewardData(id)));
        if (items.Count == 0)
        {
            // Nothing this client can display (pack art and card back records all missing): keep the receipts' own
            // bookkeeping moving so they are not retried forever, but never clear backs that were not shown.
            if (receipts.Count > 0) try { profile.MarkRunRewardsShown(definition, receiptIds, waiting.Difficulty); }
                catch (Exception error) { log?.LogError("RUNMODE run rewards not marked shown: " + error.Message); }
            return;
        }
        string summary = Summary(gold, dust, receipts.Sum(receipt => receipt.PackTypes.Count), backs);
        presentingRewards = new RunRewardPresentation(waiting, items, receiptIds, backs, summary);
        presentingRewards.LoadNext();
    }

    // LoadAndDisplayRewards gives callers only a final dismissal callback. Use the same native item UI with an explicit
    // load callback so the watchdog runs only while the current prefab is loading, including between items.
    private sealed class RunRewardPresentation
    {
        private const float LoadTimeoutSeconds = 60f;
        private readonly (RunDefinition Definition, bool AfterRetire, RunDifficulty Difficulty) request;
        private readonly List<RewardData> items;
        private readonly List<string> receiptIds;
        private readonly List<int> backs;
        private readonly string summary;
        private readonly PegasusScene scene = SceneMgr.Get().GetScene();
        private Reward reward;
        private int next;
        private float loadStarted;

        internal RunRewardPresentation((RunDefinition Definition, bool AfterRetire, RunDifficulty Difficulty) request, List<RewardData> items,
            List<string> receiptIds, List<int> backs, string summary)
        {
            this.request = request;
            this.items = items;
            this.receiptIds = receiptIds;
            this.backs = backs;
            this.summary = summary;
        }

        private bool InScene => NativeUIProbe.SceneSettled && SceneMgr.Get().GetScene() == scene;

        internal bool OwnsDungeonReward(Reward candidate) =>
            request.Definition != null && candidate != null && ReferenceEquals(reward, candidate);

        internal void Update()
        {
            if (!InScene || (reward is { } && reward == null))
            {
                presentingRewards = null;
                ReleaseReward();
                if (rewardsWaiting == null) rewardsWaiting = request;
            }
            else if (reward is null && Time.realtimeSinceStartup - loadStarted > LoadTimeoutSeconds)
                FallBack("reward asset did not load within " + (int)LoadTimeoutSeconds + " s");
        }

        internal void LoadNext()
        {
            loadStarted = Time.realtimeSinceStartup;
            try { items[next++].LoadRewardObject(Loaded); }
            catch (Exception error) { FallBack(error.ToString()); }
        }

        private void Loaded(Reward loaded, object _)
        {
            if (loaded == null) return;
            if (presentingRewards != this || !InScene)
            {
                UnityEngine.Object.Destroy(loaded.gameObject);
                return;
            }
            reward = loaded;
            try
            {
                if (!PopupDisplayManager.Get().RewardPopups.DisplayRewardObject(reward, OnShown))
                {
                    FallBack("native reward display refused the item");
                    return;
                }
                reward.ScreenEffectsHandle.StartEffect(ScreenEffectParameters.BlurVignetteDesaturatePerspective);
                Trace("run reward shown: " + next + "/" + items.Count + " (" + summary + ")");
            }
            catch (Exception error) { FallBack(error.ToString()); }
        }

        private void OnShown(object _)
        {
            if (presentingRewards != this || reward == null || !InScene) return;
            reward.RegisterClickListener(Dismiss);
            reward.EnableClickCatcher(true);
        }

        private void Dismiss(Reward clicked, object _)
        {
            clicked.RemoveClickListener(Dismiss);
            clicked.EnableClickCatcher(false);
            clicked.RegisterHideListener(OnHidden, null);
            clicked.Hide(animate: true);
        }

        private void OnHidden(object _)
        {
            if (presentingRewards != this || !InScene) return;
            ReleaseReward();
            if (next < items.Count) LoadNext();
            else
            {
                presentingRewards = null;
                Trace("run rewards dismissed");
                RunPresented(request.Definition, request.Difficulty, receiptIds, backs);
            }
        }

        private void ReleaseReward()
        {
            if (reward != null)
            {
                reward.ScreenEffectsHandle.StopEffect();
                UnityEngine.Object.Destroy(reward.gameObject);
            }
            reward = null;
        }

        private void FallBack(string reason)
        {
            presentingRewards = null;
            ReleaseReward();
            log?.LogWarning("RUNMODE run rewards not presented: " + reason + "; falling back to a notice");
            FallbackNotice(request.Definition, request.Difficulty, receiptIds, backs, summary);
        }
    }

    // A finished presentation — the display's own callback, or the dismissal of the notice a stalled or failed one fell
    // back to — acknowledges exactly the receipts and card backs of its batch: one added while a popup was up (another run
    // ended) stays unshown for its own presentation. Presentation bookkeeping only; nothing is granted again.
    private static void RunPresented(RunDefinition definition, RunDifficulty difficulty, List<string> receiptIds, List<int> backs)
    {
        LocalProfile profile = LocalLadder.Profile;
        if (definition == null || profile == null) return;
        try
        {
            if (receiptIds != null && receiptIds.Count > 0) profile.MarkRunRewardsShown(definition, receiptIds, difficulty);
            if (backs != null && backs.Count > 0) profile.MarkRunCardBacksShown(definition, backs, difficulty);
            if (rewardsWaiting == null && SceneMgr.Get()?.GetMode() == SceneMgr.Mode.ADVENTURE)
            {
                var config = AdventureConfig.Get();
                if (config?.CurrentSubScene == Assets.AdventureData.Adventuresubscene.CHOOSER) QueueSceneRewards(config);
            }
        }
        catch (Exception error) { log?.LogError("RUNMODE run rewards not marked shown: " + error.Message); }
    }

    // The fallback for a batch the client's display never showed (a load that stalled, or one that threw): a plain notice
    // says what the run already credited, and the batch counts as shown only when the player closes it — until then it is
    // still owed, exactly like a popup still on screen. If even the notice cannot show, the receipts stay unshown and are
    // re-presented the next time the scene settles.
    private static void FallbackNotice(RunDefinition definition, RunDifficulty difficulty, List<string> receiptIds, List<int> backs, string summary) =>
        Notice("The run's rewards were already added to your profile: " + summary + ".",
            () => RunPresented(definition, difficulty, receiptIds, backs));

    // What the fallback notice says the batch credited.
    private static string Summary(int gold, int dust, int packs, List<int> backs)
    {
        var parts = new List<string>();
        if (gold > 0) parts.Add(gold + " Gold");
        if (dust > 0) parts.Add(dust + " Arcane Dust");
        if (packs > 0) parts.Add(packs + (packs == 1 ? " card pack" : " card packs"));
        if (backs.Count > 0) parts.Add(backs.Count == 1 ? "card back " + backs[0] : "card backs " + string.Join(",", backs));
        return parts.Count == 0 ? "nothing" : string.Join(", ", parts);
    }

    // A pack type's native booster id with the same safety as the match reward boxes (LocalRewardSafety): a booster whose
    // art this client cannot show falls back to the Classic booster rather than breaking the reward display.
    private static int BoosterId(string packType) => LocalRewardSafety.BoosterId(LocalEconomy.RollRewardVersion, packType,
        FairPackRules.NativeBoosterId, NativeRewardUI.BoosterActorAvailable);

    // ---- Save data ----
    // The save keys a shipped run mode owns (Dungeon Run: server 24, client 42).
    // A paused key is still recognized. Otherwise a stale request would invalidate the entire
    // preferences batch. Reads get an empty key and TryWrite reports a refused save.
    internal static bool OwnsKey(GameSaveKeyId key) =>
        DefinitionFor(key) is { } definition && (!definition.Enabled || Enabled);

    // Returning from a run fight, the adventure scene briefly has its default adventure (Practice) selected and asks for that
    // adventure's save key, which is none (0). Answered empty; nothing to serve.
    internal static bool IgnoresKey(GameSaveKeyId key) => Enabled && (int)key == 0;

    private static readonly HashSet<GameSaveKeyId> pendingServes = new HashSet<GameSaveKeyId>();
    private static float nextServeRetry;

    internal static void RefreshSaveKey(GameSaveKeyId key)
    {
        try
        {
            var manager = GameSaveDataManager.Get();
            if (manager == null) { pendingServes.Add(key); return; }
            Serve(key, manager.ApplyGameSaveDataUpdate);
            pendingServes.Remove(key);
        }
        catch (Exception error)
        {
            if (pendingServes.Add(key)) log?.LogWarning("RUNMODE saved state will be served again: " + error.Message);
        }
    }

    private static RunDefinition DefinitionFor(GameSaveKeyId key) => RunCatalog.ForSaveKey((int)key);

    private static int Dbf(string id) => SabberStoneCore.Model.Cards.FromId(id).AssetId;
    private static int ClassId(string cls) => (int)Enum.Parse(typeof(SabberStoneCore.Enums.CardClass), cls);
    private static int Health(string id) => SabberStoneCore.Model.Cards.FromId(id)[SabberStoneCore.Enums.GameTag.HEALTH];

    // Puts the run mode's values for this key into the client's save-data cache: the server key gets the run as the Dungeon
    // Crawl display reads it (RunSaveData), the client key the flags the client wrote before (voice lines, tutorials).
    internal static void Serve(GameSaveKeyId key, Action<PegasusShared.GameSaveDataUpdate> apply)
    {
        RunDefinition definition = DefinitionFor(key);
        LocalProfile profile = LocalLadder.Profile;
        if (definition == null || profile == null) return;
        var difficulty = RunCatalog.DifficultyForKey(definition, (int)key);
        IEnumerable<KeyValuePair<int, long[]>> values;
        if (!definition.Enabled) values = Array.Empty<KeyValuePair<int, long[]>>();
        else if ((int)key == definition.ServerKeyFor(difficulty))
        {
            RunEngine engine = EngineFor(definition, difficulty);
            RunState run = profile.RunOf(definition, difficulty);
            bool idle = run?.OnDisplay != true;
            string preview = idle && IsVisible(definition) ? engine.PreviewFirstBoss(PendingSeed(definition, difficulty)) : null;
            int health = run == null ? 0 : engine.FightStartHealth(run);
            var wins = profile.RunWins(definition, difficulty).Select(w => new RunClassWinCount { Class = w.Class, Bosses = w.Bosses, Runs = w.Runs });
            var previews = preview != null && definition.UsesClientLoadouts
                ? definition.Chapters.Select(chapter => engine.PreviewFirstBoss(PendingSeed(definition, difficulty), chapterId: chapter.Id)).ToArray()
                : null;
            values = RunSaveData.Project(definition, run, wins, health, Dbf, ClassId, Health, preview,
                profile.RunChapterProgress(definition, difficulty), difficulty, previews);
#if ENGINE_SOURCE
            if (definition.PopulateClientSaveData != null)
            {
                var saveValues = values.ToDictionary(pair => pair.Key, pair => pair.Value);
                definition.PopulateClientSaveData(
                    saveValues,
                    difficulty,
                    idle && IsVisible(definition),
                    (heroId, counterId) => profile.RunProgress(definition, difficulty, heroId, counterId),
                    _ =>
                    {
                        var cleared = profile.RunChapterProgress(definition, difficulty).Where(row => row.Cleared).Select(row => row.ChapterId).ToArray();
                        return definition.Chapters.Select(chapter =>
                        {
                            string bossId = engine.PreviewFirstBoss(PendingSeed(definition, difficulty), chapterId: chapter.Id, cleared: cleared);
                            return bossId == null ? null : definition.Boss(bossId).Hero;
                        }).ToArray();
                    },
                    Dbf);
                values = saveValues;
            }
#endif
            if (idle && Shown == definition && ShownDifficulty == difficulty && HasLoadoutSelection(definition))
            {
                var picks = new[] {
                    new KeyValuePair<int, long[]>(RunSaveData.SelectMission, new long[] { selection.Mission }),
                    new KeyValuePair<int, long[]>(RunSaveData.SelectClass, new long[] { selection.Class }),
                    new KeyValuePair<int, long[]>(RunSaveData.SelectHeroPower, new long[] { selection.HeroPower }),
                    new KeyValuePair<int, long[]>(RunSaveData.SelectDeck, new long[] { selection.StarterDeck }),
                    new KeyValuePair<int, long[]>(RunSaveData.SelectTreasure, new long[] { selection.SignatureTreasure }),
                };
                values = values.Concat(picks);
            }
            Trace("serve " + key + ": run=" + (run == null ? "none" : run.Status + " round " + run.Round + " next " + (run.NextBoss ?? "-")
                + " offer " + (run.Offer?.Kind.ToString() ?? "-")) + (preview == null ? "" : " preview=" + preview));
        }
        else values = profile.RunClientFlags(definition, difficulty).Select(f => new KeyValuePair<int, long[]>(f.Subkey, f.Values.ToArray()));
        apply(new PegasusShared.GameSaveDataUpdate { Tuple = new List<PegasusShared.GameSaveKey> { new PegasusShared.GameSaveKey { Id = (long)key } } });
        foreach (var value in values)
            apply(new PegasusShared.GameSaveDataUpdate {
                Tuple = new List<PegasusShared.GameSaveKey> { new PegasusShared.GameSaveKey { Id = (long)key }, new PegasusShared.GameSaveKey { Id = value.Key } },
                Value = new PegasusShared.GameSaveDataValue { IntValue = value.Value.ToList() },
            });
    }

    // A value the client wrote to the run mode's keys: a choice, the run-end screen seen, or retire (server key) becomes a run
    // operation; anything on the client key is kept for the next launch. Throws when the save refuses it.
    internal static void Write(GameSaveDataManager.SubkeySaveRequest request)
    {
        RunDefinition definition = DefinitionFor(request.Key);
        LocalProfile profile = LocalLadder.Profile;
        if (definition == null || profile == null) return;
        var difficulty = RunCatalog.DifficultyForKey(definition, (int)request.Key);
        definition.RequireEnabled();
        long[] values = request.Long_Values ?? new long[0];
        if ((int)request.Key == definition.ClientKeyFor(difficulty))
        {
            profile.SetRunClientFlag(definition, (int)request.Subkey, values, difficulty);
            return;
        }
        RunWrite write = RunSaveData.Interpret((int)request.Subkey, values);
        Trace("write " + request.Subkey + "=" + string.Join(",", values) + " -> " + write.Kind + (write.Kind == RunWriteKind.ChooseLoot || write.Kind == RunWriteKind.ChooseTreasure ? " " + write.Index : ""));
        // The marker of a fight that did not settle refuses every change of the run: it goes off first, once the save takes it.
        FlushFailedStart();
        RunEngine engine = EngineFor(definition, difficulty);
        RunState run = profile.RunOf(definition, difficulty);
        switch (write.Kind)
        {
            case RunWriteKind.SelectHeroPower:
            case RunWriteKind.SelectDeck:
            case RunWriteKind.SelectMission:
            case RunWriteKind.SelectClass:
            case RunWriteKind.SelectTreasure:
                UpdateSelection(definition, difficulty, run, engine.Admission, write);
                break;
            case RunWriteKind.ChooseLoot:
            case RunWriteKind.ChooseTreasure:
                bool loot = write.Kind == RunWriteKind.ChooseLoot;
                // A choice for the offer the client showed: loot for a loot offer, a treasure for a treasure offer.
                // The client always shows three slots; with fewer options a slot is an empty crate, and choosing it does nothing.
                if (run?.Offer != null && (run.Offer.Kind == RunRewardKind.Loot) == loot && write.Index >= 0 && write.Index < run.Offer.Options.Count)
                    profile.ChooseRunReward(engine, write.Index);
                break;
            case RunWriteKind.RunEndSeen:
                if (run != null && run.Status != RunStatus.Active && !run.RunEndSeen) profile.MarkRunEndSeen(engine);
                // The client writes this at the end of its run-end sequence (the banner may still be up; the rewards wait).
                QueueRunRewards(definition, difficulty: difficulty);
                break;
            case RunWriteKind.Retire:
                // The client skips its run-end screen for a retired run and never writes RunEndSeen, so the reward cannot
                // wait on that marker: it queues the moment the retire itself is saved.
                if (run != null && run.Status == RunStatus.Active)
                {
                    RunState retired = profile.RetireRun(engine);
                    if (retired.BossesDefeated > 0) NativeCrafting.RefreshProfileDust(profile);
                    QueueRunRewards(definition, afterRetire: true, difficulty: difficulty);
                }
                break;
        }
    }

    private static bool HasDynamicLoadouts(RunDefinition definition) =>
        definition.UsesDynamicLoadouts || definition.UsesClientLoadouts;

    private static bool HasLoadoutSelection(RunDefinition definition) =>
        HasDynamicLoadouts(definition) || definition.Chapters.Any(chapter => chapter.Loadouts.Count > 0);

    private static void UpdateSelection(RunDefinition definition, RunDifficulty difficulty, RunState run, RunAdmission admission, RunWrite write)
    {
        if (!HasLoadoutSelection(definition)) return;
        if (run?.OnDisplay == true && write.Value == 0) return;
        if (Shown != definition || ShownDifficulty != difficulty || run?.OnDisplay == true)
            throw new InvalidOperationException("Run selection belongs to a different adventure or active run.");
        if (write.Kind == RunWriteKind.SelectMission)
        {
            if (write.Value != 0 && (definition.ChapterFor(write.Value)?.Mission(difficulty) != write.Value
                || !LocalLadder.Profile.CanPlayRunScenario(definition, write.Value, difficulty)))
                throw new InvalidOperationException("The selected chapter is unavailable.");
            selection.Mission = write.Value;
            return;
        }
        if (HasDynamicLoadouts(definition))
        {
            // Validate the assembled selection against unlocked client rows and earned progress at StartRun.
            switch (write.Kind)
            {
                case RunWriteKind.SelectHeroPower: selection.HeroPower = write.Value; break;
                case RunWriteKind.SelectDeck: selection.StarterDeck = write.Value; break;
                case RunWriteKind.SelectClass: selection.Class = write.Value; break;
                case RunWriteKind.SelectTreasure when definition.SupportsSignatureTreasure: selection.SignatureTreasure = write.Value; break;
            }
            return;
        }
        var allowed = definition.Chapters.Where(c => selection.Mission == 0 || c.Mission(difficulty) == selection.Mission)
            .SelectMany(c => c.Loadouts).Where(loadout => (loadout.Difficulty == null || loadout.Difficulty == difficulty)
                && admission.CanUse(loadout)).ToList();
        bool Allowed(Func<RunLoadout, long> value) => write.Value == 0 || allowed.Any(loadout => value(loadout) == write.Value);
        switch (write.Kind)
        {
            case RunWriteKind.SelectHeroPower when Allowed(loadout => RunSaveData.CardValue(loadout.HeroPowerId, Dbf)):
                selection.HeroPower = write.Value;
                break;
            case RunWriteKind.SelectDeck when Allowed(loadout => RunSaveData.DeckValue(loadout.StarterDeckId)):
                selection.StarterDeck = write.Value;
                break;
            case RunWriteKind.SelectClass when Allowed(loadout => (long)SabberStoneCore.Model.Cards.FromId(loadout.HeroId).Class):
                selection.Class = write.Value;
                break;
            case RunWriteKind.SelectTreasure when Allowed(loadout => RunSaveData.CardValue(loadout.SignatureTreasureId, Dbf)):
                selection.SignatureTreasure = write.Value;
                break;
            default:
                throw new InvalidOperationException("The selected run loadout is unavailable.");
        }
    }

    // Write for the client's save requests: false when the save refused the write (logged). The client is then told its save
    // failed, as it is of a server's refusal: its screen stays as it was and it can write again. A busy save or a marker that
    // is still on is no gap in what the plugin serves, so it does not block the native UI.
    internal static bool TryWrite(GameSaveDataManager.SubkeySaveRequest request)
    {
        try { Write(request); return true; }
        catch (Exception error) { log?.LogError("RUNMODE write " + request.Subkey + " not saved: " + error.Message); return false; }
    }

    internal static void Trace(string message) => log?.LogInfo("RUNMODE " + message);

    // ---- Test tools ----
    // The run as a tester reads it (test control's state, hook builds): status, Health of the next fight, next boss, the
    // pending offer and the deck, with card names. Null without a run mode or a save.
    private static RunEngine testEngine;
    internal static JsonNode TestView()
    {
        RunDefinition definition = Shown ?? fightEngine?.Definition ?? Current;
        LocalProfile profile = LocalLadder.Profile;
        if (!Enabled || definition == null || profile == null) return null;
        string Name(string id)
        {
            try { return SabberStoneCore.Model.Cards.FromId(id).Name; }
            catch (KeyNotFoundException) { return id; }
        }
        JsonList Names(IEnumerable<string> ids) { var list = new JsonList(); foreach (string id in ids) list.Add(Name(id)); return list; }
        var availableModes = new JsonList();
        foreach (RunDefinition visible in VisibleDefinitions()) availableModes.Add(visible.Id);
        var node = new JsonNode {
            { "mode", definition.Id },
            { "availableModes", availableModes },
            { "bonusUnlocked", profile.BonusChallengeUnlocked(definition) },
            { "bonusDefeated", profile.BonusChallengeDefeated(definition) },
            { "fightIsBonus", fightIsBonus },
            { "unlockedTreasures", Names(profile.UnlockedRunTreasures(definition)) },
        };
        if (SceneMgr.IsInitialized() && SceneMgr.Get().GetMode() == SceneMgr.Mode.ADVENTURE && AdventureConfig.Get() is { } cfg)
            node["subscene"] = cfg.CurrentSubScene.ToString();
        RunState run = profile.RunOf(definition);
        if (run == null) { node["status"] = "none"; return node; }
        if (testEngine == null || testEngine.Definition != definition) testEngine = EngineFor(definition);
        node["status"] = run.Status.ToString();
        node["class"] = run.Class;
        node["round"] = run.Round;
        node["bossesDefeated"] = run.BossesDefeated;
        node["health"] = testEngine.FightStartHealth(run);
        node["nextBoss"] = run.NextBoss == null ? null : Name(definition.Boss(run.NextBoss).Hero) + " (" + run.NextBoss + ")";
        node["lostTo"] = run.LostTo;
        node["runEndSeen"] = run.RunEndSeen;
        node["deckCount"] = run.Deck.Count;
        node["deck"] = Names(run.Deck);
        node["passives"] = Names(run.Passives);
        if (run.Offer != null)
        {
            var options = new JsonList();
            foreach (RunOption option in run.Offer.Options)
                options.Add(new JsonNode { { "title", option.Title == null ? null : Name(option.Title) }, { "cards", Names(option.Cards) } });
            node["offer"] = new JsonNode { { "kind", run.Offer.Kind.ToString() }, { "options", options } };
        }
        return node;
    }
}
