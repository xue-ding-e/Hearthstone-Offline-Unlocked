// Isolated client boundaries for the production Arena transport (plugin/arena/NativeArena.cs, extracted by extract_arena.py).
// Shared by native-bindings-logic (stub service) and progression (real ArenaService over a temp LocalProfile).
namespace NativeArenaBoundary
{
using PegasusShared;
using PegasusUtil;

internal static partial class NativeArena
{
    private static void UpdatePresentation() { }
    private static void ResetDraftLoadWatch() { }
#if !ENGINE_SOURCE
    // The stub-service suite supplies presentation inputs. Progression compiles the profile-backed partial instead.
    private static readonly string[] BaseHeroes = { "HERO_01", "HERO_06", "HERO_08" };
    internal static bool ArenaMatchOwned;
    private static bool OwnsArenaMatch() => ArenaMatchOwned;
    internal static Func<string, string> ResolveDisplayHero;
    private static string DisplayHero(string hero) => string.IsNullOrEmpty(hero) ? string.Empty : ResolveDisplayHero?.Invoke(hero) ?? hero;
    internal static Func<string, string, TAG_PREMIUM> ResolveDisplayHeroPremium;
    private static TAG_PREMIUM DisplayHeroPremium(string baseHero, string displayHero) =>
        ResolveDisplayHeroPremium?.Invoke(baseHero, displayHero) ?? TAG_PREMIUM.NORMAL;
    internal static Func<TAG_CLASS, TAG_PREMIUM> ResolveClassHeroPremium;
    private static TAG_PREMIUM ClassHeroPremium(TAG_CLASS heroClass) =>
        ResolveClassHeroPremium?.Invoke(heroClass) ?? TAG_PREMIUM.NORMAL;
#endif
    private static void Check(bool ok, string message) { if (!ok) throw new Exception("Arena: " + message); }
}

#if !ENGINE_SOURCE
internal sealed class LocalProfile { }
#endif
internal static class LocalLadder { internal static LocalProfile Profile; }
internal static class NativeArenaMenu
{
    internal static LocalProfile OpenedProfile;
    internal static int Opens;
    internal static bool IsOpen => OpenedProfile != null;
    internal static void Open(LocalProfile profile) { OpenedProfile = profile; Opens++; }
    internal static void Close() => OpenedProfile = null;
    internal static IArenaService ServiceFor(LocalProfile profile, ArenaMode mode) =>
#if ENGINE_SOURCE
        new ArenaService(profile, () => true, mode == ArenaMode.Legacy ? ArenaMode.Regular : mode);
#else
        throw new NotSupportedException();
#endif
}
internal static class AccessTools
{
    internal static System.Reflection.FieldInfo Field(Type owner, string name) =>
        owner.GetField(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
#if ENGINE_SOURCE
    internal static System.Reflection.PropertyInfo Property(Type owner, string name) => owner.GetProperty(name);
#endif
}
#if ENGINE_SOURCE
internal sealed class ArenaLandingPageDataModel { internal bool isUndergroundUnlocked; internal string rating, undergroundRating; }
internal sealed class ArenaLandingPageModeDataModel { internal string rating; }
internal static class GameTypes { internal static Type ByName(string name) => name == "UberText" ? typeof(UberText) : null; }
internal class Component(Transform node)
{
    internal Transform transform => node ?? (Transform)this;
    internal GameObject gameObject => transform.Object;
}
internal sealed class UberText(Transform node, string value) : Component(node) { public string Text { get; set; } = value; }
internal sealed class Renderer(Transform node) : Component(node) { internal bool enabled = true; }
internal sealed class GameObject
{
    internal readonly Transform transform;
    internal bool activeSelf = true;
    internal bool activeInHierarchy => activeSelf && (transform.parent?.gameObject.activeInHierarchy ?? true);
    internal GameObject(Transform transform) => this.transform = transform;
    internal void SetActive(bool active) => activeSelf = active;
}
internal sealed class Transform : Component
{
    internal readonly string name;
    internal readonly Transform parent;
    internal readonly GameObject Object;
    private readonly List<Component> components = new();
    private readonly List<Transform> children = new();

    internal Transform(string name, Transform parent = null) : base(null)
    {
        this.name = name;
        this.parent = parent;
        Object = new GameObject(this);
        components.Add(this);
        parent?.children.Add(this);
    }

    internal UberText AddText(string value)
    {
        var text = new UberText(this, value);
        components.Add(text);
        return text;
    }

    internal Renderer AddRenderer()
    {
        var renderer = new Renderer(this);
        components.Add(renderer);
        return renderer;
    }

    internal bool IsChildOf(Transform ancestor) => this == ancestor || (parent?.IsChildOf(ancestor) ?? false);
    internal Component[] GetComponentsInChildren(Type type, bool includeInactive) =>
        components.Where(type.IsInstanceOfType).Concat(children.Where(child => includeInactive || child.gameObject.activeInHierarchy)
            .SelectMany(child => child.GetComponentsInChildren(type, includeInactive))).ToArray();

    internal T[] GetComponentsInChildren<T>(bool includeInactive) => GetComponentsInChildren(typeof(T), includeInactive).Cast<T>().ToArray();
    internal T[] GetComponents<T>() => components.OfType<T>().ToArray();
}
internal sealed class CardDataModel { internal TAG_PREMIUM Premium; }
internal sealed class DraftPhoneDeckTray
{
    internal CollectionDeck UpdatedDeck;
    internal DraftPhoneDeckTray GetCardsContent() => this;
    internal void UpdateCardList(string _, CollectionDeck deck) => UpdatedDeck = deck;
}
internal sealed class CollectionDeckSlot
{
    internal string Id;
    private readonly int[] counts = new int[4];
    internal int Count => counts.Sum();
    internal int SlotCount(TAG_PREMIUM premium) => counts[(int)premium];
    internal void SetSlotCount(int count, TAG_PREMIUM premium) => counts[(int)premium] = count;
}
internal sealed class DefLoader
{
    internal static string MissingDefinition;
    internal static DefLoader Get() => new DefLoader();
    internal object GetEntityDef(string id) => id == MissingDefinition ? null : id;
}
#endif

internal sealed class ManualLogSource { internal void LogInfo(string value) { } internal void LogWarning(string value) { } internal void LogError(string value) { } }
internal static class Time { internal static int frameCount; internal static float realtimeSinceStartup { get; set; } }
internal static class NativeUIProbe
{
    internal static bool Active;
    internal static bool SceneSettled = true;
    internal static int Left;
    internal static SceneMgr.Mode? Navigated;
    internal static void Navigate(SceneMgr.Mode mode) => Navigated = mode;
    internal static string LeaveStuckScene(SceneMgr.Mode stuck, SceneMgr.Mode destination) { Left++; return null; }
    internal static List<LocalDeckCard> DeckEntries(CollectionDeck deck) => deck.Cards.ToList();
}
internal sealed class SceneMgr
{
    internal delegate void ScenePreUnloadCallback(Mode mode, object scene, object userData);
    internal enum Mode { HUB, TOURNAMENT, DRAFT, GAMEPLAY }
    internal static Mode CurrentMode = Mode.DRAFT;
    internal static int Reloads;
    internal static readonly List<ScenePreUnloadCallback> PreUnload = new();
    internal static SceneMgr Get() => new SceneMgr();
    internal static bool IsInitialized() => true;
    internal Mode GetMode() => CurrentMode;
    internal bool IsModeRequested(Mode mode) => NativeUIProbe.Navigated == mode;
    internal void ReloadMode() => Reloads++;
    internal static bool UnregisterScenePreUnloadEventFromInstance(ScenePreUnloadCallback handler) => PreUnload.Remove(handler);
}
internal static class Navigation
{
    internal delegate bool NavigateBackHandler();
    internal static readonly List<NavigateBackHandler> History = new();
    internal static bool RemoveHandler(NavigateBackHandler handler) => History.RemoveAll(entry => entry == handler) > 0;
    internal static bool GoBack()
    {
        var handler = History.LastOrDefault();
        if (handler == null || !handler()) return false;
        if (History.LastOrDefault() == handler) History.RemoveAt(History.Count - 1);
        return true;
    }
}
internal sealed class DraftDisplay
{
    internal static DraftDisplay Current = new DraftDisplay();
    internal static DraftDisplay Get() => Current;
    internal bool IsRewardsFlowPending;
    internal bool HeroZoomed;
    internal int HeroCancels;
    internal void RegisterPreUnload() => SceneMgr.PreUnload.Add(OnScenePreUnload);
    private void OnScenePreUnload(SceneMgr.Mode mode, object scene, object userData) { }
    private bool OnNavigateBack()
    {
        if (HeroZoomed) { HeroZoomed = false; HeroCancels++; return false; }
        NativeArena.TestExit();
        return true;
    }
#if ENGINE_SOURCE
    internal List<Widget> m_redraftCardSlotWidgets = new();
    internal List<DraftPhoneDeckTray> m_draftDeckTrays = new();
#endif
}
internal sealed class Widget
{
    internal static string LastEvent;
    internal void TriggerEvent(string value) { LastEvent = value; }
#if ENGINE_SOURCE
    internal CardDataModel Card;
    internal T GetDataModel<T>() where T : class => Card as T;
#endif
}
internal sealed class ArenaLandingPageManager
{
    internal static ArenaLandingPageManager Current;
    internal static ArenaLandingPageManager Get() => Current;
    internal readonly WidgetInstance Desktop, Phone;
    private readonly WidgetInstance m_modeToggleButtonWidget;
    internal ArenaLandingPageManager(bool phone = false)
    {
#if ENGINE_SOURCE
        Desktop = new WidgetInstance(new Transform("DesktopToggle", transform));
        Phone = new WidgetInstance(new Transform("PhoneToggle", transform));
#else
        Desktop = new WidgetInstance();
        Phone = new WidgetInstance();
#endif
        m_modeToggleButtonWidget = phone ? Phone : Desktop;
    }
    private bool OnNavigateBack()
    {
        bool result = false;
        if (!NativeArena.TestLandingHandler(ref result)) return result;
        NativeArena.TestExit();
        return true;
    }
    internal Widget GetWidget() => new Widget();
#if ENGINE_SOURCE
    internal readonly Transform transform = new("Landing");
    internal readonly ArenaLandingPageDataModel m_arenaLandingPageDataModel = new();
    internal readonly ArenaLandingPageModeDataModel m_arenaNormalLandingPageDataModel = new();
    internal readonly ArenaLandingPageModeDataModel m_arenaUndergroundLandingPageDataModel = new();
#endif
}
internal sealed class WidgetInstance
#if ENGINE_SOURCE
    (Transform node) : Component(node)
#endif
{
    internal readonly Clickable Clickable = new();
    internal T GetComponentInChildren<T>() where T : class => Clickable as T;
}
internal sealed class Clickable
{
    internal enum VisualState { Clicked, Released, MouseOver }
    internal bool Active = true, isActiveAndEnabled = true;
    internal readonly List<VisualState> Visuals = new();
    private bool clicked;
    internal void Press()
    {
        if (Active && isActiveAndEnabled && !clicked) { clicked = true; Apply(VisualState.Clicked); }
    }
    internal void Release()
    {
        if (clicked) { clicked = false; Apply(VisualState.Released); }
    }
    internal void ReleaseOutside() => clicked = false;
    internal void Apply(VisualState state)
    {
        if (NativeArena.TestVisualState(this, state)) Visuals.Add(state);
    }
}
internal static partial class NativeArena
{
    // Let the boundary model invoke the same prefixes Harmony installs in Unity.
    internal static bool TestVisualState(Clickable clickable, Clickable.VisualState state) => SwitchModeVisualState(clickable, state);
    internal static bool TestLandingHandler(ref bool result) => BackFromLandingHandler(ref result);
    internal static void TestExit() { BeforeExitDraftScene(); NativeUIProbe.Navigate(SceneMgr.Mode.HUB); }
}
internal sealed class ArenaModeToggleButton { internal T GetComponent<T>() where T : new() => new T(); }
internal enum Option { HAS_DISABLED_PREMIUMS_THIS_DRAFT }
internal sealed class Options
{
    internal static bool PremiumsDisabled;
    internal static Options Get() => new Options();
    internal void SetBool(Option option, bool value) { PremiumsDisabled = value; }
}
internal sealed class AlertPopup
{
    internal enum ResponseDisplay { OK }
    internal sealed class PopupInfo { internal string m_id, m_headerText, m_text; internal ResponseDisplay m_responseDisplay; }
}
internal sealed class DialogManager
{
    internal static AlertPopup.PopupInfo Last;
    internal static DialogManager Get() => new DialogManager();
    internal void ShowPopup(AlertPopup.PopupInfo info) { Last = info; }
}
internal static class FairPackRules { internal static int NativeBoosterId(string type) => 1; }
internal static class GameUtils
{
    internal static Func<string, string> HeroPowerForHero = null;
    private static readonly Dictionary<string, int> dbIds = new();
    internal static int TranslateCardIdToDbId(string id)
    {
        if (!dbIds.TryGetValue(id, out int value)) dbIds[id] = value = dbIds.Count + 1;
        return value;
    }
    internal static string GetHeroPowerCardIdFromHero(string hero) => HeroPowerForHero != null ? HeroPowerForHero(hero) : "POWER_" + hero;
}
internal enum DeckType { NORMAL_DECK, DRAFT_DECK }
internal sealed class CollectionDeck
{
    internal enum ChangeSource { Arena }
    internal long ID;
    internal DeckType Type;
    internal List<LocalDeckCard> Cards = new();
#if ENGINE_SOURCE
    internal List<CollectionDeckSlot> Slots = new();
    internal IEnumerable<CollectionDeckSlot> GetSlotsIncludingSideboards() => Slots;
#endif
}
internal sealed class DraftManager
{
    internal static CollectionDeck EditedDeck;
    internal static DraftManager Get() => new DraftManager();
    internal CollectionDeck GetDraftDeck() => EditedDeck;
#if ENGINE_SOURCE
    internal CollectionDeck RedraftDeck, BaseDraftDeck;
    internal CollectionDeck GetRedraftDeck() => RedraftDeck;
    internal CollectionDeck GetBaseDraftDeck() => BaseDraftDeck;
#endif
}
#if !ENGINE_SOURCE
internal sealed class LocalDeckCard { internal string Id; internal int Premium; }
#endif
internal enum TAG_PREMIUM { NORMAL, GOLDEN, DIAMOND, SIGNATURE }
internal enum TAG_CLASS { MAGE = 4, WARRIOR = 10, NEUTRAL = 12 }
internal abstract class RewardData { }
internal sealed class GoldRewardData(int amount) : RewardData { internal int Amount = amount; }
internal sealed class ArcaneDustRewardData(int amount) : RewardData { internal int Amount = amount; }
internal sealed class BoosterPackRewardData(int id, int count) : RewardData { internal int Id = id, Count = count; }
internal static class NetCache { internal sealed class CardDefinition { internal string Name; internal TAG_PREMIUM Premium; } }
internal sealed class Network
{
    internal static Action<int> Receive;
    internal static Network Get() => new Network();
    internal bool FakeHandleType(int id) { Receive(id); return true; }
    internal sealed class CardChoice
    {
        internal NetCache.CardDefinition CardDef;
        internal List<NetCache.CardDefinition> PackageCardDefs = new();
    }
    internal sealed class CardUserData { internal int DbId, Count; internal TAG_PREMIUM Premium; }
    internal sealed class DeckContents { internal long Deck; internal List<CardUserData> Cards = new(); }
    internal sealed class BeginDraft
    {
        internal long DeckID; internal int Wins, MaxSlot; internal DraftSlotType SlotType; internal List<DraftSlotType> UniqueSlotTypesForDraft;
        internal ArenaSession Session; internal List<NetCache.CardDefinition> Heroes = new();
    }
    internal sealed class DraftChoicesAndContents
    {
        internal bool IsUnderground; internal int MaxRedraftSlot; internal long RedraftDeckId; internal DeckContents RedraftDeckInfo = new();
        internal int Slot, RedraftSlot, MaxSlot, MaxWins, MaxLosses, Wins, Losses; internal DraftSlotType SlotType; internal ArenaSession Session;
        internal RewardChest Chest; internal DeckContents DeckInfo = new(); internal NetCache.CardDefinition Hero = new(), HeroPower = new();
        internal List<CardChoice> Choices = new(); internal List<DraftSlotType> UniqueSlotTypesForDraft = new();
    }
    internal sealed class DraftChosen { internal CardChoice ChosenCard; internal DraftSlotType SlotType; internal List<CardChoice> NextChoices; }
    internal sealed class DraftRetired { internal bool IsUnderground; internal long Deck; internal RewardChest Chest; }
    internal sealed class RewardChest { internal List<RewardData> Rewards = new(); }
}
}

namespace NativeArenaBoundary.PegasusShared
{
internal enum ArenaSessionState { NO_RUN, DRAFTING, MIDRUN, REWARDS, MIDRUN_REDRAFT_PENDING, REDRAFTING, EDITING_DECK }
internal enum DraftSlotType { DRAFT_SLOT_HERO, DRAFT_SLOT_CARD }
internal enum RuneType { }
internal enum ErrorCode { ERROR_OK }
internal sealed class GameContentSeasonSpec { internal int SeasonId; internal ulong EndSecondsFromNow; }
internal sealed class ArenaSeasonSpec { internal GameContentSeasonSpec GameContentSeason; }
internal sealed class CardDef { internal int Asset, Premium; }
}
namespace NativeArenaBoundary.PegasusUtil
{
using PegasusShared;
internal sealed class ArenaSeasonInfo { internal int CurrentSeasonDisplayId; internal bool IsDualClass; internal ArenaSeasonSpec Season; internal List<ArenaRewardLevel> NormalRewards = new(), UndergroundRewards = new(); }
internal sealed class ArenaRewardLevel { internal int Wins, Losses; internal List<ArenaRewardSlot> Rewards = new(); }
internal sealed class ArenaRewardSlot { internal List<ArenaRewardCurrencySlot> CurrencyRewards = new(); internal List<ArenaRewardSpecificBoosterSlot> SpecificBoosterRewards = new(); }
internal enum ArenaRewardCurrencyType { GOLD, DUST, TAVERN_TICKET }
internal sealed class ArenaRewardCurrencySlot { internal ArenaRewardCurrencyType CurrencyType; internal int MinAmount, MaxAmount; }
internal sealed class ArenaRewardSpecificBoosterSlot { internal int BoosterType, MinBoosterCount, MaxBoosterCount; }
internal sealed class ArenaSession { internal int Wins, Losses; internal bool IsActive, IsInRewards, IsUnderground; internal ArenaSessionState State; internal ArenaSeasonInfo Info; }
internal sealed class ArenaSessionResponse { internal enum PacketID { ID = 351 } internal ErrorCode ErrorCode; internal ArenaSeasonInfo CurrentSeason; internal ArenaSession Session, UndergroundSession; }
internal sealed class ArenaRatingInfoResponse { internal enum PacketID { ID = 719 } internal ArenaPlayerInfo PlayerInfo; }
internal sealed class ArenaPlayerInfo { internal int Rating, UndergroundRating, UndergroundWins, UndergroundLosses, NormalWins, NormalLosses, NormalMaxWins, NormalMaxLosses, UndergroundMaxWins, UndergroundMaxLosses; }
internal sealed class SaveArenaDeckResponse { internal enum PacketID { ID = 716 } internal DeckContents Decks; }
internal sealed class DeckContents { internal long DeckId; internal List<DeckCardData> Cards = new(); }
internal sealed class DeckCardData { internal CardDef Def; internal int Qty; }
internal sealed class DraftError { internal enum PacketID { ID = 251 } internal enum ErrorCode { DE_UNKNOWN, DE_NOT_IN_DRAFT, DE_NO_LICENSE } internal ErrorCode ErrorCode_; }
internal sealed class DraftBeginning { internal enum PacketID { ID = 246 } }
internal sealed class DraftRetired { internal enum PacketID { ID = 247 } }
internal sealed class DraftChoicesAndContents { internal enum PacketID { ID = 248 } }
internal sealed class DraftChosen { internal enum PacketID { ID = 249 } }
internal sealed class DraftRewardsAcked { internal enum PacketID { ID = 288 } }
internal sealed class DraftRemovePremiumsResponse { internal enum PacketID { ID = 355 } }
}
