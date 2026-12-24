using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

// Shared native Solo Adventures chooser & run-screen shell for restored solo Tavern Brawls (issue #5: League of Explorers:
// Revived! #3, Blackrock Crash #1, Road to Northrend #2, Doom in the Tomb #4).
//
// In the 37.2.0 client, those four adventures retain their ADVENTURE, ADVENTURE_DATA and WING rows (mode 5 = DUNGEON_CRAWL)
// but have empty AdventureDefPrefab / AdventureSubDefPrefab strings, so AdventureDefCache filters them out before
// ShouldDisplayAdventure runs. This helper hydrates the in-memory DBF records using Dungeon Run's installed prefabs as
// templates, strips inherited Dungeon Run banners/quotes from the separate cloned instances, synthesizes missing Scenario
// records (so WingDbfRecord.DungeonCrawlBosses and GameMgr's mission switch work natively), populates fixed-hero pre-run
// trays (SkipHeroSelect), and applies runtime portrait fallbacks from installed card defs (e.g. Terraviss -> ULDA_BOSS_10h).
internal static class NativeAdventureShell
{
    private const int TemplateAdventureId = 414; // Dungeon Run (LOOT)
    private const int TemplateModeId = 5;        // DUNGEON_CRAWL

    private static ManualLogSource log;
    private static readonly HashSet<int> hydratedAdventures = new HashSet<int>();
    private static readonly Dictionary<string, string> portraitFallbacks = new Dictionary<string, string>(StringComparer.Ordinal);
    private static readonly Dictionary<string, Texture> cachedFallbackTextures = new Dictionary<string, Texture>(StringComparer.Ordinal);
    private static readonly List<DefLoader.DisposableCardDef> pinnedFallbackDefs = new List<DefLoader.DisposableCardDef>();
    private static readonly HashSet<string> failedFallbacks = new HashSet<string>(StringComparer.Ordinal);

    private static FieldInfo fieldIsRunActive, fieldPlayerHeroData, fieldHeroHealth, fieldBossKillCounter, fieldNotCompleteHeader;
    private static MethodInfo methodShouldShowRunCompleted, methodSetUpHeroPortrait, methodSetHeroPower, methodSetUpDeckList, methodSetUpBossKillCounter;

    internal static void Install(Harmony harmony, ManualLogSource logger)
    {
        log = logger;
        RebuildPortraitFallbackTable();

        harmony.Patch(AccessTools.Method(typeof(AdventureScene), "Awake"),
            prefix: new HarmonyMethod(typeof(NativeAdventureShell), nameof(BeforeAdventureSceneAwake)));
        harmony.Patch(AccessTools.Method(typeof(AdventureDef), nameof(AdventureDef.Init)),
            postfix: new HarmonyMethod(typeof(NativeAdventureShell), nameof(AfterAdventureDefInit)));
        harmony.Patch(AccessTools.Method(typeof(AdventureSubDef), nameof(AdventureSubDef.Init)),
            postfix: new HarmonyMethod(typeof(NativeAdventureShell), nameof(AfterAdventureSubDefInit)));

        try
        {
            var initSave = AccessTools.Method(typeof(AdventureDungeonCrawlDisplay), "InitializeFromGameSaveData");
            fieldIsRunActive = AccessTools.Field(typeof(AdventureDungeonCrawlDisplay), "m_isRunActive");
            fieldPlayerHeroData = AccessTools.Field(typeof(AdventureDungeonCrawlDisplay), "m_playerHeroData");
            fieldHeroHealth = AccessTools.Field(typeof(AdventureDungeonCrawlDisplay), "m_heroHealth");
            methodShouldShowRunCompleted = AccessTools.Method(typeof(AdventureDungeonCrawlDisplay), "ShouldShowRunCompletedScreen");
            methodSetUpHeroPortrait = AccessTools.Method(typeof(AdventureDungeonCrawlDisplay), "SetUpHeroPortrait");
            methodSetHeroPower = AccessTools.Method(typeof(AdventureDungeonCrawlDisplay), "SetHeroPower");
            methodSetUpDeckList = AccessTools.Method(typeof(AdventureDungeonCrawlDisplay), "SetUpDeckList");
            methodSetUpBossKillCounter = AccessTools.Method(typeof(AdventureDungeonCrawlDisplay), "SetUpBossKillCounter", new[] { typeof(int) });
            fieldBossKillCounter = AccessTools.Field(typeof(AdventureDungeonCrawlDisplay), "m_bossKillCounter");
            fieldNotCompleteHeader = AccessTools.Field(typeof(DungeonCrawlBossKillCounter), "m_runNotCompleteBossWinsHeader");
            if (initSave != null)
            {
                harmony.Patch(initSave, postfix: new HarmonyMethod(typeof(NativeAdventureShell), nameof(AfterDungeonCrawlInitSaveData)));
                ClientChecks.NoteSelfAdapting(initSave);
            }
        }
        catch (Exception error) { log?.LogWarning("RUNMODE shell fixed-hero tray hook unavailable: " + error.Message); }

        try
        {
            var updatePortrait = AccessTools.Method(typeof(Actor), "UpdatePortraitTexture");
            if (updatePortrait != null)
            {
                harmony.Patch(updatePortrait, postfix: new HarmonyMethod(typeof(NativeAdventureShell), nameof(ApplyBossPortraitFallback)));
                ClientChecks.NoteSelfAdapting(updatePortrait);
            }
        }
        catch (Exception error) { log?.LogWarning("RUNMODE shell portrait fallback hook unavailable: " + error.Message); }
    }

    private static void RebuildPortraitFallbackTable()
    {
        portraitFallbacks.Clear();
        foreach (RunDefinition def in RunCatalog.All)
            foreach (RunBoss boss in def.Bosses)
            {
                string fallback = !string.IsNullOrEmpty(boss.PortraitFallback) ? boss.PortraitFallback : boss.HeroSkin;
                if (!string.IsNullOrEmpty(fallback) && !string.Equals(fallback, boss.Hero, StringComparison.Ordinal))
                    portraitFallbacks[boss.Hero] = fallback;
            }
    }

    private static void BeforeAdventureSceneAwake() => EnsureRegistered();

    // Idempotent: populates missing AdventureDefPrefab, AdventureSubDefPrefab, SortOrder, localized strings, and Scenario
    // rows for shipped solo-brawl RunDefinitions before AdventureDefCache reads GameDbf.
    internal static void EnsureRegistered()
    {
        if (!GameDbf.IsLoaded || GameDbf.Adventure == null || GameDbf.AdventureData == null || GameDbf.Scenario == null) return;

        foreach (RunDefinition definition in RunCatalog.All)
        {
            if (definition.Client.Adventure == TemplateAdventureId || definition.Client.ScenarioWings) continue;
            AdventureDbfRecord adv = GameDbf.Adventure.GetRecord(definition.Client.Adventure);
            AdventureDataDbfRecord data = GameDbf.AdventureData.GetRecord(
                r => r.AdventureId == definition.Client.Adventure && r.ModeId == definition.Client.Mode);
            if (adv == null || data == null) continue;

            int tplAdvId = definition.Client.ChooserTemplateAdventure > 0 ? definition.Client.ChooserTemplateAdventure : TemplateAdventureId;
            int tplModeId = definition.Client.ChooserTemplateMode > 0 ? definition.Client.ChooserTemplateMode : TemplateModeId;
            AdventureDbfRecord templateAdv = GameDbf.Adventure.GetRecord(tplAdvId) ?? GameDbf.Adventure.GetRecord(TemplateAdventureId);
            AdventureDataDbfRecord templateData = GameDbf.AdventureData.GetRecord(r => r.AdventureId == tplAdvId && r.ModeId == tplModeId)
                ?? GameDbf.AdventureData.GetRecord(r => r.AdventureId == TemplateAdventureId && r.ModeId == TemplateModeId);
            if (templateAdv == null || templateData == null
                || string.IsNullOrEmpty(templateAdv.AdventureDefPrefab)
                || string.IsNullOrEmpty(templateData.AdventureSubDefPrefab))
                continue;

            bool needsShell = string.IsNullOrEmpty(adv.AdventureDefPrefab)
                || string.IsNullOrEmpty(data.AdventureSubDefPrefab)
                || definition.Client.ChooserSortOrder > 0
                || definition.Client.SkipHeroSelect;
            if (!needsShell) continue;

            if (string.IsNullOrEmpty(adv.AdventureDefPrefab))
                adv.SetVar("ADVENTURE_DEF_PREFAB", templateAdv.AdventureDefPrefab);
            if (definition.Client.ChooserSortOrder > 0)
                adv.SetVar("SORT_ORDER", definition.Client.ChooserSortOrder);
            if (!string.IsNullOrEmpty(definition.Client.ChooserTitle))
                SetLocText(adv, "NAME", definition.Client.ChooserTitle);

            if (string.IsNullOrEmpty(data.AdventureSubDefPrefab))
                data.SetVar("ADVENTURE_SUB_DEF_PREFAB", templateData.AdventureSubDefPrefab);
            if (data.StartingSubscene == Assets.AdventureData.Adventuresubscene.CHOOSER
                || data.StartingSubscene == Assets.AdventureData.Adventuresubscene.INVALID)
                data.SetVar("STARTING_SUBSCENE", Assets.AdventureData.Adventuresubscene.DUNGEON_CRAWL);
            if (definition.Client.SkipHeroSelect)
                data.SetVar("DUNGEON_CRAWL_SKIP_HERO_SELECT", true);
            if (definition.Classes.Any(c => c.Hero != null))
                data.SetVar("DUNGEON_CRAWL_SAVE_HERO_USING_HERO_DB_ID", true);
            if (!string.IsNullOrEmpty(definition.Client.ChooserDescription))
            {
                SetLocText(data, "DESCRIPTION", definition.Client.ChooserDescription);
                SetLocText(data, "SHORT_DESCRIPTION", definition.Client.ChooserDescription);
            }
            else if (data.Description != null && !string.IsNullOrEmpty(data.Description.GetString())
                && (data.ShortDescription == null || data.ShortDescription.GetString().Length < 20))
            {
                data.SetVar("SHORT_DESCRIPTION", data.Description);
            }
            if (!string.IsNullOrEmpty(definition.Client.CompleteBanner))
                SetLocText(data, "COMPLETE_BANNER_TEXT", definition.Client.CompleteBanner);

            EnsureScenarioRecord(definition);
            if (hydratedAdventures.Add(definition.Client.Adventure))
                log?.LogInfo("RUNMODE shell registered adventure=" + definition.Client.Adventure + " (" + definition.Id
                    + ") scenario=" + definition.Client.Scenario + " wing=" + definition.Client.Wing
                    + " skipHeroSelect=" + definition.Client.SkipHeroSelect);
        }
    }

    private static void EnsureScenarioRecord(RunDefinition definition)
    {
        if (GameDbf.Scenario.HasRecord(definition.Client.Scenario)) return;
        var scenario = new ScenarioDbfRecord();
        scenario.SetID(definition.Client.Scenario);
        scenario.SetVar("ADVENTURE_ID", definition.Client.Adventure);
        scenario.SetVar("MODE_ID", definition.Client.Mode);
        scenario.SetVar("WING_ID", definition.Client.Wing);
        scenario.SetVar("PLAYERS", 2);
        scenario.SetVar("SORT_ORDER", 1);
        GameDbf.Scenario.AddRecord(scenario);
    }

    private static void SetLocText(DbfRecord record, string column, string text)
    {
        var loc = new DbfLocValue();
        loc.SetString(text);
        record.SetVar(column, loc);
    }

    // Separate cloned AdventureDef per adventure: strip Dungeon Run banners/quotes/VO and apply this brawl's card art.
    private static void AfterAdventureDefInit(AdventureDef __instance, AdventureDbfRecord advRecord)
    {
        if (__instance == null || advRecord == null || !hydratedAdventures.Contains(advRecord.ID)) return;
        __instance.m_AdventureIntroBannerPrefab = string.Empty;
        __instance.m_AdventureDeckSelectionTutorialBannerPrefab = string.Empty;
        __instance.m_AdventureEntryQuotePrefab = string.Empty;
        __instance.m_AdventureEntryQuoteVOLine = string.Empty;
        __instance.m_AdventureCompleteQuotePrefab = string.Empty;
        __instance.m_AdventureCompleteQuoteVOLine = string.Empty;
        __instance.m_DefaultQuotePrefab = string.Empty;
        __instance.m_BannerRewardPrefab = string.Empty;
        __instance.m_IntroConversationLines?.Clear();

        RunDefinition def = RunCatalog.ForAdventure(advRecord.ID);
        string portraitPath = CardPortraitAssetPath(def?.Client.ChooserArtCard);
        if (!string.IsNullOrEmpty(portraitPath))
        {
            __instance.m_Texture = portraitPath;
            __instance.m_TextureTiling = Vector2.one;
            __instance.m_TextureOffset = Vector2.zero;
        }
    }

    private static void AfterAdventureSubDefInit(AdventureSubDef __instance, AdventureDataDbfRecord advDataRecord)
    {
        if (__instance == null || advDataRecord == null || !hydratedAdventures.Contains(advDataRecord.AdventureId)) return;
        // Strip any DungeonCrawlSubDef_VOLines inherited from a template SubDef (e.g. Dungeon Run's King Togwaggle) so the
        // adventure's own native AdventureWingDef_* VO lines play cleanly instead.
        DungeonCrawlSubDef_VOLines inheritedVo = __instance.GetComponent<DungeonCrawlSubDef_VOLines>();
        if (inheritedVo != null) UnityEngine.Object.DestroyImmediate(inheritedVo);

        RunDefinition def = RunCatalog.ForAdventure(advDataRecord.AdventureId);
        string portraitPath = CardPortraitAssetPath(def?.Client.ChooserArtCard);
        if (!string.IsNullOrEmpty(portraitPath))
        {
            __instance.m_Texture = portraitPath;
            __instance.m_TextureTiling = Vector2.one;
            __instance.m_TextureOffset = Vector2.zero;
        }
    }

    private static string CardPortraitAssetPath(string cardId)
    {
        if (string.IsNullOrEmpty(cardId)) return null;
        try
        {
            using (DefLoader.DisposableCardDef cardDef = DefLoader.Get()?.GetCardDef(NativeMatch.TransportCardId(cardId)))
                return cardDef?.CardDef?.m_PortraitTexturePath;
        }
        catch (Exception error)
        {
            log?.LogWarning("RUNMODE shell chooser art lookup failed for " + cardId + ": " + error.Message);
            return null;
        }
    }

    // For fixed-hero brawls (SkipHeroSelect = true, e.g. Elise in League of Explorers: Revived!), populate the idle pre-run
    // mat with Elise's portrait, starting Health, Hero Power, and starting deck so Play starts Round 1 immediately.
    private static void AfterDungeonCrawlInitSaveData(AdventureDungeonCrawlDisplay __instance)
    {
        try
        {
            if (__instance == null || fieldIsRunActive == null || fieldPlayerHeroData == null) return;
            var config = AdventureConfig.Get();
            if (config == null) return;
            RunDefinition def = RunCatalog.ForAdventure((int)config.GetSelectedAdventure());
            if (def == null || !def.Client.SkipHeroSelect || def.Classes.Count != 1 || def.Classes[0].Hero == null) return;
            RunClassStart start = def.Classes[0];
            int heroDbId = GameUtils.TranslateCardIdToDbId(start.Hero);
            if (heroDbId <= 0) return;

            bool isActive = (bool)fieldIsRunActive.GetValue(__instance);
            if (!isActive && !(methodShouldShowRunCompleted != null && (bool)methodShouldShowRunCompleted.Invoke(__instance, null)))
            {
                // m_playerHeroData is the display's nested public PlayerHeroData; the typed call keeps the member
                // verifiable in the bindings manifest instead of a name-only run-time lookup.
                var heroData = fieldPlayerHeroData.GetValue(__instance) as AdventureDungeonCrawlDisplay.PlayerHeroData
                    ?? throw new InvalidOperationException("Idle tray hero data is missing.");
                heroData.UpdateHeroDataFromHeroCardDbId(heroDbId);

                int startHealth = def.Rounds[0].PlayerHealth > 0 ? def.Rounds[0].PlayerHealth : def.BaseHealth;
                fieldHeroHealth?.SetValue(__instance, (long)startHealth);

                methodSetUpHeroPortrait?.Invoke(__instance, new[] { heroData });
                string powerId = GameUtils.GetHeroPowerCardIdFromHero(start.Hero);
                if (!string.IsNullOrEmpty(powerId)) methodSetHeroPower?.Invoke(__instance, new object[] { powerId });

                if (methodSetUpDeckList != null)
                {
                    var cardDbIds = start.Deck.Concat(start.StartingPassives ?? Array.Empty<string>())
                        .Select(id => (long)GameUtils.TranslateCardIdToDbId(NativeMatch.TransportCardId(id)))
                        .Where(id => id > 0)
                        .ToList();
                    var deckList = CardWithPremiumStatus.ConvertList(cardDbIds);
                    methodSetUpDeckList.Invoke(__instance, new object[] { deckList, false, false, null, null, null, null });
                }
            }
            methodSetUpBossKillCounter?.Invoke(__instance, new object[] { heroDbId });
            RefreshFixedHeroKillCounter(__instance, def, start);
        }
        catch (Exception error) { log?.LogWarning("RUNMODE shell fixed-hero idle tray setup failed: " + error.Message); }
    }

    private static void RefreshFixedHeroKillCounter(AdventureDungeonCrawlDisplay display, RunDefinition def, RunClassStart start)
    {
        if (fieldBossKillCounter == null) return;
        object counter = fieldBossKillCounter.GetValue(display);
        if (counter == null) return;

        // With DUNGEON_CRAWL_SAVE_HERO_USING_HERO_DB_ID enabled (so the portrait stays Elise instead of default Druid),
        // SetUpBossKillCounter queries guest-hero subkeys that solo brawls do not define; project the class win subkeys instead.
        if (RunSaveData.ClassWinSubkeys.TryGetValue(start.Class, out int[] keys))
        {
            GameSaveDataManager gsd = GameSaveDataManager.Get();
            long bossWins = 0, runWins = 0;
            if (gsd != null)
            {
                gsd.GetSubkeyValue((GameSaveKeyId)def.Client.ServerKey, (GameSaveKeySubkeyId)keys[0], out bossWins);
                gsd.GetSubkeyValue((GameSaveKeyId)def.Client.ServerKey, (GameSaveKeySubkeyId)keys[1], out runWins);
            }
            AccessTools.Method(typeof(DungeonCrawlBossKillCounter), "SetBossWins", new[] { typeof(long) })?.Invoke(counter, new object[] { bossWins });
            AccessTools.Method(typeof(DungeonCrawlBossKillCounter), "SetRunWins", new[] { typeof(long) })?.Invoke(counter, new object[] { runWins });
            AccessTools.Method(typeof(DungeonCrawlBossKillCounter), "UpdateLayout", Type.EmptyTypes)?.Invoke(counter, null);
        }

        if (fieldNotCompleteHeader == null) return;
        object header = fieldNotCompleteHeader.GetValue(counter);
        if (header == null) return;
        string heroName = ClientBridge.ClientKnowsCard(start.Hero)
            ? DefLoader.Get()?.GetEntityDef(NativeMatch.TransportCardId(start.Hero))?.GetName() : null;
        if (string.IsNullOrEmpty(heroName)) return;
        int space = heroName.IndexOf(' ');
        string shortName = space > 0 ? heroName.Substring(0, space) : heroName;
        AccessTools.PropertySetter(header.GetType(), "Text")?.Invoke(header, new object[] { "Bosses Defeated\nas " + shortName });
    }

    // Runtime portrait fallback when an event boss card's portrait asset ref did not resolve in the installed client
    // (e.g. TB_LEAGUE_REVIVAL_Terraviss -> ULDA_BOSS_10h, using only assets installed in the player's own client).
    private static void ApplyBossPortraitFallback(Actor __instance)
    {
        try
        {
            if (__instance == null || portraitFallbacks.Count == 0) return;
            string cardId = __instance.GetEntityDef()?.GetCardId() ?? __instance.GetEntity()?.GetCardId();
            if (string.IsNullOrEmpty(cardId) || !portraitFallbacks.TryGetValue(cardId, out string fallbackId)) return;
            if (__instance.GetPortraitTexture() != null) return;
            Texture texture = FallbackTexture(fallbackId);
            if (texture != null)
            {
                __instance.SetPortraitTextureOverride(texture);
                __instance.SetPortraitTexture(texture);
            }
        }
        catch (Exception error) { log?.LogWarning("RUNMODE boss portrait fallback failed: " + error.Message); }
    }

    private static Texture FallbackTexture(string fallbackCardId)
    {
        if (cachedFallbackTextures.TryGetValue(fallbackCardId, out Texture cached)) return cached;
        if (failedFallbacks.Contains(fallbackCardId)) return null;
        try
        {
            DefLoader.DisposableCardDef def = DefLoader.Get()?.GetCardDef(NativeMatch.TransportCardId(fallbackCardId));
            CardDef cardDef = def != null ? AccessTools.PropertyGetter(typeof(DefLoader.DisposableCardDef), "CardDef")?.Invoke(def, null) as CardDef : null;
            object rawTexture = cardDef?.PortraitTexture(TAG_PREMIUM.NORMAL);
            Texture texture = rawTexture as Texture ?? (rawTexture != null ? AccessTools.PropertyGetter(rawTexture.GetType(), "Asset")?.Invoke(rawTexture, null) as Texture : null);
            if (texture == null)
            {
                def?.Dispose();
                failedFallbacks.Add(fallbackCardId);
                return null;
            }
            pinnedFallbackDefs.Add(def);
            cachedFallbackTextures[fallbackCardId] = texture;
            return texture;
        }
        catch
        {
            failedFallbacks.Add(fallbackCardId);
            return null;
        }
    }
}
