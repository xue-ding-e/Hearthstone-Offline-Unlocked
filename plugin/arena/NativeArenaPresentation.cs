using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Hearthstone.DataModels;
using UnityEngine;

internal static partial class NativeArena
{
    private static float nextPresentation;
    private static void UpdatePresentation()
    {
        if (!InDraft || reloadingDraft || Time.realtimeSinceStartup < nextPresentation) return;
        nextPresentation = Time.realtimeSinceStartup + .5f;
        var landing = ArenaLandingPageManager.Get();
        var page = landing?.GetArenaLandingPage();
        if (page == null) return;
        var view = Read();
        var root = AccessTools.Field(typeof(ArenaLandingPage), "m_playButtonNoActiveRun").GetValue(page) as GameObject;
        var button = root?.GetComponentInChildren<PlayButton>(true);
        if (button != null)
        {
            button.SetText(view.Mode + " Arena");
            button.SetSecondaryText(GoldCostText(view.EntryCost));
            button.SetTertiaryText(view.GoldBalance + " gold available");
        }
        // Ticket UI has no offline meaning. Hide only leaf visuals of its own: never an object that holds the Arena screen itself.
        // Never during loading either: SceneMgr waits for the first states to settle (DraftDisplay.NotifySceneLoadedWhenReady).
        if (SceneMgr.Get().IsSceneLoaded() && !SceneMgr.Get().IsTransitioning())
        {
            var screen = new List<Component> { landing, page, DraftDisplay.Get() };
            var activeRun = AccessTools.Field(typeof(ArenaLandingPage), "m_playButtonActiveRun").GetValue(page) as GameObject;
            foreach (var play in new[] { root, activeRun }) if (play != null) screen.Add(play.transform);
            HideCrowdsFavor(landing, screen);
            var tickets = AccessTools.Field(typeof(ArenaLandingPageManager), "m_tavernTicketDisplay").GetValue(landing) as TavernTicketDisplay;
            HideOwnPart(tickets == null ? null : tickets.m_widget != null ? tickets.m_widget as Component : tickets, "tickets", screen);
            HideOwnPart(AccessTools.Field(typeof(ArenaLandingPage), "m_getMoreTicketsButtonWidget").GetValue(page) as Component, "moreTickets", screen);
            SweepTicketTexts(landing, root, activeRun, view);
            RewriteLandingHeadlines(landing, root, activeRun, view);
        }
        LandingRatings(landing);
    }
    private static readonly HashSet<string> partsLogged = new HashSet<string>();
    private static readonly HashSet<int> hiddenOnce = new HashSet<int>();
    // True when target is, or is an ancestor of, a part of the screen: SetActive(false) on it stops DraftDisplay's coroutines
    // (the DRAFT load never finishes) and blanks the scene. A part the screen sits inside (target inside a play button) counts too.
    private static bool HoldsScreen(Transform target, List<Component> screen) =>
        screen.Any(part => part != null && (part.transform == target || part.transform.IsChildOf(target) || target.IsChildOf(part.transform) && part is Transform));
    private static void HideOwnPart(Component part, string name, List<Component> screen)
    {
        if (part == null || !part.gameObject.activeSelf) return;
        var target = part.gameObject.transform;
        bool shared = HoldsScreen(target, screen);
        if (partsLogged.Add(name))
            log.LogInfo("NATIVE_ARENA_PRESENTATION " + name + " path=" + PathOf(target, null, 12) + " children=" + target.childCount
                + (shared ? " holds the Arena screen: hiding leaf visuals only" : " hidden"));
        if (!shared) { part.gameObject.SetActive(false); return; }
        // The part contains the screen: blank only its own leaf visuals (text and renderers of objects named for tickets).
        foreach (var text in Texts(target))
            if (!HoldsScreen(text.transform, screen) && Mentions(TextOf(text), "ticket")) SetTextOf(text, "");
        foreach (var renderer in target.GetComponentsInChildren<Renderer>(false))
            if (renderer.enabled && NamedFor(renderer.transform, target, "ticket") && !HoldsScreen(renderer.transform, screen)) renderer.enabled = false;
    }
    // UberText lives in a client assembly the plugin does not reference: reached by name, like the other native text.
    private static readonly Type UberTextType = GameTypes.ByName("UberText");
    private static Component[] Texts(Transform root, bool inactive = false) =>
        UberTextType == null ? new Component[0] : root.GetComponentsInChildren(UberTextType, inactive);
    private static string TextOf(Component text) => AccessTools.Property(UberTextType, "Text")?.GetValue(text, null) as string;
    private static void SetTextOf(Component text, string value) => AccessTools.Property(UberTextType, "Text")?.SetValue(text, value, null);
    private static bool Mentions(string text, string word) => !string.IsNullOrEmpty(text) && text.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0;
    private static bool Inside(Transform node, GameObject root) => root != null && node.IsChildOf(root.transform);

    private static void RewriteLandingHeadlines(ArenaLandingPageManager landing, GameObject playNoRun, GameObject playActive, ArenaView view)
    {
        if (view.Mode == ArenaMode.Underground) return;
        var toggle = AccessTools.Field(typeof(ArenaLandingPageManager), "m_modeToggleButtonWidget").GetValue(landing) as Component;
        string title = view.Mode + " Arena";
        string welcome = "Welcome to " + title + "!";
        foreach (var text in Texts(landing.transform))
        {
            if (Inside(text.transform, playNoRun) || Inside(text.transform, playActive) || Inside(text.transform, toggle?.gameObject)) continue;
            string value = TextOf(text);
            switch (value?.Trim())
            {
                case "The Arena":
                case "Regular Arena":
                case "Classic Arena":
                case "Legacy Arena":
                    if (value != title) SetTextOf(text, title);
                    break;
                case "Welcome to The Arena!":
                case "Welcome to Regular Arena!":
                case "Welcome to Classic Arena!":
                case "Welcome to Legacy Arena!":
                    if (value != welcome) SetTextOf(text, welcome);
                    break;
            }
        }
    }

    private static bool NamedFor(Transform node, Transform root, string word)
    {
        for (var at = node; at != null && at != root.parent; at = at.parent) if (Mentions(at.name, word)) return true;
        return false;
    }
    private static void SweepTicketTexts(ArenaLandingPageManager landing, GameObject playNoRun, GameObject playActive, ArenaView view)
    {
        foreach (var text in Texts(landing.transform))
        {
            string value = TextOf(text);
            if (string.IsNullOrEmpty(value)) continue;
            bool inPlay = Inside(text.transform, playNoRun) || Inside(text.transform, playActive);
            if (Mentions(value, "ticket"))
            {
                // On the play button the label becomes the gold cost; anywhere else the ticket count is blanked.
                string replacement = inPlay ? GoldCostText(view.EntryCost) : "";
                if (value != replacement)
                {
                    if (hiddenOnce.Add(text.GetInstanceID()))
                        log.LogInfo("NATIVE_ARENA_PRESENTATION text path=" + PathOf(text.transform, null, 12) + " '" + value + "' -> '" + replacement + "'");
                    SetTextOf(text, replacement);
                }
            }
        }
    }
    // Retail's first-visit slides ("How to Play Arena", five wins, other players) do not describe this Arena. Mark them seen the way
    // the client does and run nothing; the "?" button shows our own rules (Disclaimer).
    private static bool NoFtue(ArenaLandingPageManager __instance, ref System.Collections.IEnumerator __result)
    {
        if (!Offline) return true;
        __result = SkipFtue(__instance);
        return false;
    }
    private static System.Collections.IEnumerator SkipFtue(ArenaLandingPageManager landing)
    {
        var options = Options.Get();
        options.SetBool(Option.HAS_SEEN_FORGE, true);
        options.SetBool(Option.HAS_SEEN_FORGE_REVAMP, true);
        options.SetBool(Option.HAS_SEEN_FORGE_REVAMP_UNDERGROUND, true);
        yield return null;
        AccessTools.Field(typeof(ArenaLandingPageManager), "m_FTUECoroutine").SetValue(landing, null);
    }
    // Set the landing models as Awake builds them, before any widget binds: no data change while the first states settle.
    private static void LandingModels(ArenaLandingPageManager __instance)
    {
        if (!Offline || __instance == null) return;
        LandingRatings(__instance);
    }
    private static bool LandingRatings(ArenaLandingPageManager __instance)
    {
        if (!Offline) return true;
        var profile = LocalLadder.Profile;
        string regular = profile != null && Read().Mode == ArenaMode.Regular ? Math.Round(profile.RegularArenaRating).ToString() : "";
        string underground = profile == null ? "" : Math.Round(profile.UndergroundArenaRating).ToString();
        if (AccessTools.Field(typeof(ArenaLandingPageManager), "m_arenaLandingPageDataModel").GetValue(__instance) is ArenaLandingPageDataModel model) {
            model.isUndergroundUnlocked = profile?.UndergroundUnlocked == true;
            model.rating = regular;
            model.undergroundRating = underground;
        }
        if (AccessTools.Field(typeof(ArenaLandingPageManager), "m_arenaNormalLandingPageDataModel").GetValue(__instance) is ArenaLandingPageModeDataModel normal)
            normal.rating = regular;
        if (AccessTools.Field(typeof(ArenaLandingPageManager), "m_arenaUndergroundLandingPageDataModel").GetValue(__instance) is ArenaLandingPageModeDataModel deep)
            deep.rating = underground;
        return false;
    }

    private static bool IsCrowdsFavor(string value)
    {
        string normalized = value?.Replace(" ", "").Replace("_", "").Replace("'", "").Replace("’", "");
        return Mentions(normalized, "crowdsfavor") || Mentions(normalized, "crowdfavor");
    }

    private static bool HasOtherBannerText(Transform target) => Texts(target).Any(text =>
    {
        string value = TextOf(text);
        return !string.IsNullOrWhiteSpace(value) && !IsCrowdsFavor(value);
    });

    private static void HideCrowdsFavor(ArenaLandingPageManager landing, List<Component> screen)
    {
        if (!Offline || !IsUnderground || landing == null) return;
        var root = landing.transform;
        var nodes = root.GetComponentsInChildren<Transform>(true);
        // The rewards preview chest has no label of its own.
        var chests = nodes.Where(node => node.name == "rewardsChest").ToArray();
        bool CanHide(Transform target) => !HoldsScreen(target, screen)
            && !chests.Any(chest => chest.IsChildOf(target)) && !HasOtherBannerText(target);

        Transform sharedLabel = null;
        // Phone can put the label inside a generically named ribbon. Start there so its art goes with it.
        foreach (var text in Texts(root))
        {
            if (text == null || !text.gameObject.activeInHierarchy || !IsCrowdsFavor(TextOf(text))) continue;
            Transform banner = null;
            for (var target = text.transform; target != root && CanHide(target); target = target.parent)
                banner = target;
            if (banner != null)
            {
                banner.gameObject.SetActive(false);
                LogCrowdsFavorHidden(banner);
            }
            else
            {
                sharedLabel = text.transform;
                SetTextOf(text, "");
                var parent = text.transform.parent;
                if (parent != null && parent != root && IsCrowdsFavor(parent.name) && !HoldsScreen(parent, screen)
                    && !chests.Any(chest => chest.IsChildOf(parent)))
                    foreach (var renderer in parent.GetComponents<Renderer>()) renderer.enabled = false;
            }
        }
        foreach (var child in nodes)
        {
            if (child == null || child == root || !child.gameObject.activeInHierarchy || !IsCrowdsFavor(child.name) || !CanHide(child)) continue;
            child.gameObject.SetActive(false);
            LogCrowdsFavorHidden(child);
        }
        if (sharedLabel != null && partsLogged.Add("crowdsFavor"))
            log.LogInfo("NATIVE_ARENA_PRESENTATION crowdsFavor path=" + PathOf(sharedLabel, null, 12) + " shared container: label hidden");
    }

    private static void LogCrowdsFavorHidden(Transform banner)
    {
        if (partsLogged.Add("crowdsFavor"))
            log.LogInfo("NATIVE_ARENA_PRESENTATION crowdsFavor path=" + PathOf(banner, null, 12) + " hidden");
    }

    private static bool RemoveEditingPremiums(DraftManager __instance, ref CollectionDeck ___m_baseUndergroundRedraftDeck)
    {
        if (!Offline || delivering?.Id != PremiumsId || Read().Phase != ArenaPhase.Editing) return true;
        // The retail reply rebuilds the playable deck from saved contents. The editor also has live swaps and revert copies.
        var deck = __instance.GetDraftDeck();
        NormalizeDeckPremiums(deck);
        NormalizeDeckPremiums(__instance.GetRedraftDeck());
        NormalizeDeckPremiums(__instance.GetBaseDraftDeck());
        NormalizeDeckPremiums(___m_baseUndergroundRedraftDeck);
        var display = DraftDisplay.Get();
        if (display.m_redraftCardSlotWidgets != null)
            foreach (var widget in display.m_redraftCardSlotWidgets)
                if (widget != null && widget.GetDataModel<CardDataModel>() is CardDataModel card)
                    card.Premium = TAG_PREMIUM.NORMAL;
        if (display.m_draftDeckTrays != null)
            foreach (var tray in display.m_draftDeckTrays)
                if (tray != null) tray.GetCardsContent().UpdateCardList(string.Empty, deck);
        delivering.Consumed = true;
        return false;
    }

    private static void NormalizeDeckPremiums(CollectionDeck deck)
    {
        if (deck == null) return;
        foreach (var slot in deck.GetSlotsIncludingSideboards())
        {
            if (slot.SlotCount(TAG_PREMIUM.NORMAL) == slot.Count) continue;
            slot.SetSlotCount(slot.Count, TAG_PREMIUM.NORMAL);
            slot.SetSlotCount(0, TAG_PREMIUM.GOLDEN);
            slot.SetSlotCount(0, TAG_PREMIUM.DIAMOND);
            slot.SetSlotCount(0, TAG_PREMIUM.SIGNATURE);
        }
    }
}

// Choose an Arena slot from Home or from the landing page.
internal sealed class NativeArenaMenu : ButtonListMenu
{
    private static NativeArenaMenu active;
    private const float PlankWidthScale = 1.4f; // Fit the full "Classic · Unavailable" label on the same plank as the other rows.
    private readonly List<UIBButton> rows = new List<UIBButton>();
    private readonly Dictionary<PegUIElement, string> controls = new Dictionary<PegUIElement, string>();
    private bool shown;
    internal static bool IsOpen => active != null && active.shown;

    internal static IEnumerable<KeyValuePair<PegUIElement, string>> Controls
    {
        get { if (IsOpen) foreach (var item in active.controls) yield return item; }
    }

    protected override void Awake() { m_showAnimation = false; base.Awake(); Hide(); }
    protected override List<UIBButton> GetButtons() => rows;
    protected override void OnBlockerRelease(UIEvent e) => Close();

    internal static void Open(LocalProfile profile)
    {
        if (active != null) return;
        active = new GameObject("SoloStoneArenaModes").AddComponent<NativeArenaMenu>();
        try {
            var header = AccessTools.Field(typeof(ButtonListMenuDef), "m_headerText").GetValue(active.m_menu) as Component;
            ProfileFormKit.SetText(header, "Arena");
            active.ModeRow(profile, ArenaMode.Regular, true);
            active.ModeRow(profile, ArenaMode.Classic, ArenaService.ClassicArenaAvailable
                && (NpcWorldRuntime.ClassicArena != null || profile.GetArenaRun(ArenaMode.Classic) != null));
            active.ModeRow(profile, ArenaMode.Underground, true);
            active.Row("arena.mode.back", NativeStrings.Get("GLOBAL_BUTTON_BACK", "Back"), Close, true);
            active.Show();
        } catch { Close(); throw; }
    }

    internal static ArenaService ServiceFor(LocalProfile profile, ArenaMode mode) =>
        new ArenaService(profile, () => mode == ArenaMode.Classic
            ? NpcWorldRuntime.ClassicArena != null : NpcWorldRuntime.Arena != null,
            mode == ArenaMode.Legacy ? ArenaMode.Regular : mode);

    private void ModeRow(LocalProfile profile, ArenaMode mode, bool available)
    {
        var run = profile.GetArenaRun(mode);
        var rules = DraftRules.For(run?.Mode ?? mode, run?.RulesVersion ?? DraftRules.CurrentVersion);
        string label = (run?.Mode ?? mode).ToString();
        string status = !available ? "Unavailable" : run?.Phase == ArenaPhase.RedraftPending || run?.Phase == ArenaPhase.Redrafting ? "Redraft"
            : run?.Phase == ArenaPhase.Editing ? "Edit" : run == null ? rules.MaxWins + " wins"
            : run.Phase == ArenaPhase.RewardPending ? "Rewards" : run.Phase == ArenaPhase.Drafting || run.Phase == ArenaPhase.ChoosingHero
            ? "Draft" : run.Wins + "–" + run.Losses;
        Row("arena.mode." + mode.ToString().ToLowerInvariant(), label + " · " + status, () => {
            if (active != this || !ReferenceEquals(profile, LocalLadder.Profile)) return;
            NativeArena.SelectMode(profile, mode);
        }, available);
    }

    private void Row(string id, string label, Action selected, bool enabled)
    {
        var button = CreateMenuButton(id, label, _ => { if (enabled && active == this) selected(); });
        button.name = id;
        NativeButtonKit.FitOrThrow(button, label, PlankWidthScale, label);
        button.SetEnabled(enabled);
        if (!enabled) NativeButtonTint.Apply(button, NativeButtonTint.Tint.Grey);
        rows.Add(button);
        controls[button] = id;
    }

    protected override void LayoutMenu()
    {
        // Native Show hides each cached plank before layout.
        var container = m_menu.m_buttonContainer;
        container.ClearSlices();
        foreach (var row in rows) {
            row.gameObject.SetActive(true);
            container.AddSlice(row.gameObject, Vector3.zero, Vector3.zero, false, true, false, false);
        }
        container.UpdateSlices();
        LayoutMenuBackground();
        var camera = NativeUiTree.PhoneOrLayerCameraOf(m_menu.gameObject);
        if (camera == null || rows.Count == 0) return;
        var pass = NativeUiTree.PhoneRenderPassOf(m_menu.gameObject);
        var bounds = DeckLayout.ScreenRect(m_menu.gameObject, camera, pass);
        float unit = DeckLayout.ScreenRect(rows[0].gameObject, camera, pass).height;
        if (bounds.width <= 0 || bounds.height <= 0 || unit <= 0) return;
        var fit = ProfileMenuGeometry.Place(Screen.width, Screen.height, unit, bounds.width, bounds.height);
        m_menu.transform.localScale *= fit.Scale;
        bounds = DeckLayout.ScreenRect(m_menu.gameObject, camera, pass);
        NativeUiTree.MoveOnScreen(m_menu.transform, camera, pass, bounds.center, new Vector2(fit.CenterX, fit.CenterY));
    }

    public override void Show(bool playSound = true)
    {
        if (shown) return;
        int before = DeckExperience.GameDialogCount;
        try { base.Show(playSound); shown = true; }
        catch { shown = DeckExperience.GameDialogCount > before; throw; }
    }

    public override void Hide()
    {
        if (!shown) { gameObject.SetActive(false); return; }
        shown = false;
        base.Hide();
    }

    internal static void Close()
    {
        if (active == null) return;
        var menu = active;
        active = null;
        try { menu.Hide(); }
        finally { UnityEngine.Object.Destroy(menu.gameObject); }
    }

    protected override void OnDestroy()
    {
        if (active == this) active = null;
        try { Hide(); } finally { base.OnDestroy(); }
    }
}
