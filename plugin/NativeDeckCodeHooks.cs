using System;
using System.Collections.Generic;
using System.Linq;
using Hearthstone.Core;
using PegasusShared;

// Deck-code import (#140), native side. The client's own flow stays: the clipboard prompt, the class pick and the new deck
// opening in the editor. SoloStone plans the code before the client creates the deck, fills the profile draft in one commit
// (CreateLocalDraft), then projects it onto the client's deck objects before the editor opens. Nothing is ever granted.
internal static partial class NativeUIProbe
{
    private const string DefaultImportName = "Imported deck";
    private const double PlanLifetimeSeconds = 10;

    private sealed class PendingImport { internal DeckCodePlan Plan; internal DateTime Created = DateTime.UtcNow; }
    private static PendingImport pendingImport;
    // The client fills a new deck from its cached code through the edit-mode paste right after it opens: skip that one call.
    private static readonly NativeDeckCodeImport.NativeFillSkip nativeFillSkip = new NativeDeckCodeImport.NativeFillSkip();
    // A planned import is in flight until CreateLocalDraft reports whether it made a deck (the postfix then tidies a refusal).
    private static bool importInFlight, importCreated;
    private static readonly Dictionary<long, DeckCodePlan> importProjections = new Dictionary<long, DeckCodePlan>();

    // What the last import did, for the status file and test control.
    internal static string LastImportHero, LastImportName, LastImportError = "", LastImportMessage = "";
    internal static long LastImportDeckId;
    internal static int LastImportCards, LastImportMissing, LastImportDropped, LastImportCodeCards;
    internal static string LastImportStage = "none";

    // Postfix of CollectionManagerDisplay.CanPasteShareableDeck(ShareableDeck, out string): retail rejects FT_CLASSIC codes
    // with GLUE_COLLECTION_DECK_CLASSIC_INVALID before CreateDeckFromClipboard runs. Allow them in Collection when Classic is supported.
    internal static void AllowClassicClipboardPaste(ShareableDeck __0, ref string __1, ref bool __result)
    {
        if (!active || __result || __0 == null || __0.FormatType != FormatType.FT_CLASSIC) return;
        try
        {
            if (CollectionManager.Get()?.IsInEditMode() == true) return;
            bool classicSupported = ClassicCompatibility.Enabled && LocalDecks.ClassicStarters.Count != 0;
            bool isCollection = SceneMgr.IsInitialized() && SceneMgr.Get().GetMode() == SceneMgr.Mode.COLLECTIONMANAGER;
            var heroClasses = new List<TAG_CLASS>();
            DefLoader.Get()?.GetEntityDef(__0.HeroCardDbId, true)?.GetClasses(heroClasses);
            bool heroUnlocked = heroClasses.Count > 0 && heroClasses.All(GameUtils.HasUnlockedClass);
            if (!NativeDeckCodeImport.AllowClassicClipboardGate(classicSupported, isCollection, __0.FormatType == FormatType.FT_CLASSIC, __1,
                GameStrings.Get("GLUE_COLLECTION_DECK_CLASSIC_INVALID"), heroUnlocked, false)) return;
            __1 = string.Empty;
            __result = true;
        }
        catch (Exception error)
        {
            log?.LogWarning("NATIVE_DECK_CODE classic clipboard gate failed: " + error.GetBaseException().Message);
            __result = false;
        }
    }

    // Prefix of CollectionManagerDisplay.CreateDeckFromClipboard: decode the pasted code and plan it. A code that cannot be
    // imported is refused here, before the client creates anything.
    private static bool PlanDeckCodeImport(ShareableDeck __0)
    {
        if (!active) return true;
        // The client's edit confirmation runs before the local edit-mode projection.
        if (CollectionManager.Get()?.IsInEditMode() == true) return true;
        pendingImport = null;
        nativeFillSkip.Reset();
        importInFlight = false; importCreated = false;
        try
        {
            var plan = DecodeShareable(__0);
            pendingImport = new PendingImport { Plan = plan };
            importInFlight = true;
            LastImportStage = "planned";
            LastImportError = "";
            log.LogInfo("NATIVE_DECK import planned hero=" + plan.Hero + " cards=" + plan.Cards.Count + " sideboards=" + plan.Sideboards.Count
                + " dropped=" + plan.Dropped + " code=" + plan.CodeCards);
            return true;
        }
        catch (DeckCodeRefusal refusal)
        {
            ReportImportRefused(refusal.Message, "refused:" + refusal.Reason);
            return false;
        }
        catch (Exception error)
        {
            log.LogError("NATIVE_DECK import decode failed: " + error);
            ReportImportRefused("This deck code could not be read.", "decode-failed");
            return false;
        }
    }

    private static DeckCodePlan DecodeShareable(ShareableDeck __0)
    {
        var contents = __0?.DeckContents;
        if (__0 == null || contents == null) throw new DeckCodeRefusal(DeckCodeRefusalReason.Malformed, "This deck code is damaged.");
        string heroCard = CardIdOrNull(__0.HeroCardDbId);
        string hero = heroCard == null ? null : NativeUIProjection.CreateRequestHero(heroCard, LocalShop.Default.HeroSkinClass);
        var main = (contents.Cards ?? new List<DeckCardData>()).Select(card => (CardIdOrNull(card.Def.Asset), card.Qty)).ToList();
        var side = (contents.SideboardCards ?? new List<SideBoardCardData>())
            .Select(card => (CardIdOrNull(card.LinkedCardDbId), CardIdOrNull(card.Def.Asset), card.Qty)).ToList();
        return NativeDeckCodeImport.Plan(hero, __0.DeckName, null, main, side, __0.FormatType == FormatType.FT_CLASSIC, __0.FormatType == FormatType.FT_WILD);
    }

    private static string CardIdOrNull(int dbId)
    {
        try { return dbId > 0 ? GameUtils.TranslateDbIdToCardId(dbId, false) : null; }
        catch (Exception) { return null; }
    }

    private static void ReportImportRefused(string message, string stage)
    {
        LastImportStage = stage; LastImportError = message; LastImportMessage = "";
        lastDeckOperation = "import-" + stage; lastDeckError = message;
        log.LogWarning("NATIVE_DECK import refused: " + message);
        try
        {
            DialogManager.Get()?.ShowPopup(new AlertPopup.PopupInfo {
                m_headerText = "Deck not imported", m_text = message + "\n\nNothing was added to your decks.",
                m_showAlertIcon = true, m_responseDisplay = AlertPopup.ResponseDisplay.OK
            });
        }
        catch (Exception popupError) { log.LogError("NATIVE_DECK popup failed: " + popupError); }
    }

    // The planned import this creation request belongs to, once: the plan lives only for the synchronous create the client
    // starts from CreateDeckFromClipboard, never for a later request.
    private static DeckCodePlan TakePendingImport()
    {
        var pending = pendingImport;
        pendingImport = null;
        return pending != null && (DateTime.UtcNow - pending.Created).TotalSeconds <= PlanLifetimeSeconds ? pending.Plan : null;
    }


    // The client swaps its deck-created callback to the clipboard one after SendCreateDeck returns, even when no deck was made.
    // Put the ordinary one back (the recipe page, no paste on the next New Deck).
    private static void RestoreDeckCreatedCallbacks(CollectionManagerDisplay display)
    {
        var manager = CollectionManager.Get();
        manager.RemoveDeckCreatedListener((CollectionManager.DelOnDeckCreated)Delegate.CreateDelegate(
            typeof(CollectionManager.DelOnDeckCreated), display, Required(typeof(CollectionManagerDisplay), "OnDeckCreatedFromClipboard")));
        manager.RegisterDeckCreatedListener((CollectionManager.DelOnDeckCreated)Delegate.CreateDelegate(
            typeof(CollectionManager.DelOnDeckCreated), display, Required(typeof(CollectionManagerDisplay), "OnDeckCreatedByPlayer")));
    }

    // Postfix of CreateDeckFromClipboard: a planned import that made no deck (gate refusal, failed commit) restores the callbacks
    // and clears the cached code, as No on the prompt does.
    private static void TidyRefusedImport(CollectionManagerDisplay __instance)
    {
        if (!active || !importInFlight) return;
        importInFlight = false;
        if (importCreated) return;
        NativeRecipeSafety.OrDefault(() => { RestoreDeckCreatedCallbacks(__instance); Invoke(__instance, "RejectDeckFromClipboard"); return true; }, false, LogRecipeFailure);
    }

    // Prefix of CollectionManagerDisplay.Exit: nothing armed outlives the Collection.
    private static void LeaveCollectionImportState() { nativeFillSkip.Reset(); }

    private static string ImportRefusalText(int personalCount) =>
        NativeUIProjection.PersonalDeckBlocker(personalCount, SessionLoanerKeys().Count()) ?? "This deck code cannot be imported here.";

    private static string ImportDeckName(string requested, string hero, DeckCodePlan plan) =>
        plan.Name ?? NativeDeckCodeImport.Name(hero, requested, DefaultImportName);

    private static void RecordImport(LocalCustomDeck saved, DeckCodePlan plan)
    {
        LastImportDeckId = saved.Id; LastImportHero = saved.Hero; LastImportName = saved.Name;
        LastImportCards = saved.Cards.Count; LastImportCodeCards = plan.CodeCards; LastImportDropped = plan.Dropped;
        LastImportMissing = Profile.MissingDeckSlotCount(saved.Id);
        LastImportStage = "committed"; LastImportError = ""; LastImportMessage = NativeDeckCodeImport.StatusMessage(plan, LastImportMissing) ?? "";
        log.LogInfo("NATIVE_DECK import deck=" + saved.Id + " cards=" + saved.Cards.Count + " missing=" + LastImportMissing
            + " dropped=" + plan.Dropped + " sideboards=" + saved.Sideboards.Count);
    }

    // Prefix of CollectionManagerDisplay.OnDeckCreatedFromClipboard: the client now holds an empty deck for the committed
    // draft; fill it from the profile (missing cards as ghosts, sideboards, versions) before its editor opens.
    private static bool ProjectImportedDeck(CollectionManagerDisplay __instance, long __0)
    {
        if (!active || !importProjections.TryGetValue(__0, out DeckCodePlan plan)) return true;
        importProjections.Remove(__0);
        string stage = "prepare";
        try
        {
            var saved = Profile.GetDraft(__0) ?? throw new InvalidOperationException("Imported deck is not in the profile: " + __0);
            var manager = CollectionManager.Get() ?? throw new InvalidOperationException("Collection manager unavailable.");
            var working = manager.GetDeck(__0) ?? throw new InvalidOperationException("Imported deck is missing natively: " + __0);
            var prior = manager.GetBaseDeck(__0) ?? working;
            var header = DeckHeaders().Decks.Single(row => row.ID == __0);
            stage = "fill-native";
            working.ClearSideboards();
            ProjectMissingDraftCards(working, saved, true);
            ProjectSideboards(working, saved.Sideboards);
            working.SourceType = DeckSourceType.DECK_SOURCE_TYPE_NORMAL;
            stage = "project-header-and-base";
            ProjectSavedDraft(saved, working, prior, header, ExpectedRanks()[__0]);
            stage = "assert-working";
            NativeRecipeSafety.AssertContents(saved, working.Name, NativeBaseHero(working), working.GetCardsWithCardID(), ReadSideboards(working));
            stage = "assert-base";
            NativeRecipeSafety.AssertContents(saved, prior.Name, NativeBaseHero(prior), prior.GetCardsWithCardID(), ReadSideboards(prior));
            stage = "notify";
            working.OnContentChangesComplete();
            working.OnNameChangeComplete();
            lastDeckOperation = "import:" + __0;
            lastDeckError = "";
            LastImportStage = "projected";
            nativeFillSkip.Arm(__0);
            string message = LastImportMessage;
            if (message.Length > 0)
                Processor.ScheduleCallback(0.8f, false, _ => { try { UIStatus.Get()?.AddInfo(message); } catch (Exception) { } });
            return true;
        }
        catch (Exception error)
        {
            LastImportStage = "projection-failed:" + stage; LastImportError = error.GetBaseException().Message;
            log.LogError("NATIVE_DECK import projection failed deck=" + __0 + " stage=" + stage + ": " + error);
            // Clear the cached code and the clipboard, as the client does when the player answers No, so the code is not offered
            // again. The empty native deck left beside the saved one cannot be saved over it: SaveLocalDraft refuses a base deck that differs from the profile draft.
            NativeRecipeSafety.OrDefault(() => { Invoke(__instance, "RejectDeckFromClipboard"); return true; }, false, LogRecipeFailure);
            NativeRecipeSafety.OrDefault(() => { RestoreDeckCreatedCallbacks(__instance); return true; }, false, LogRecipeFailure);
            NativeRecipeSafety.OrDefault(() => {
                NativeRecipeGuide.ShowError("DECK SAVED", "Your deck is saved locally. Restart the game to reload it.");
                return true;
            }, false, LogRecipeFailure);
            return false;
        }
    }

    // Suppress the client's second fill for a new import. For an explicit paste into the current
    // editor, replace only the working copy after a complete, compatible plan. Never edit the baseline.
    private static bool BlockDeckEditPaste(ShareableDeck __0)
    {
        if (!active) return true;
        long edited = CollectionManager.Get()?.GetEditedDeck()?.ID ?? 0;
        if (nativeFillSkip.TryConsume(CurrentCollectionScene(), edited))
        {
            log.LogInfo("NATIVE_DECK import native fill skipped deck=" + edited);
            return false;
        }
        try
        {
            var manager = CollectionManager.Get();
            var working = manager?.GetEditedDeck();
            if (!CurrentCollectionScene() || working == null || !manager.IsInEditMode() ||
                ReferenceEquals(working, manager.GetBaseDeck(edited)) || working is SideboardDeck)
                throw new InvalidOperationException("请先打开可编辑的自组套牌。");
            var planned = Profile.PreviewCodePaste(edited, DecodeShareable(__0));
            var before = Profile.GetDraft(edited);
            before.Name = planned.Name = working.Name;
            before.CardEntries = DeckEntries(working);
            before.Sideboards = ReadSideboards(working).ToList();
            void Fill(LocalCustomDeck d)
            {
                working.ClearSideboards();
                ProjectMissingDraftCards(working, d, true);
                ProjectSideboards(working, d.Sideboards);
                working.SetRuneOrder(NativeDeckRunes.Order(d.Hero, d.Cards));
                NativeRecipeSafety.AssertContents(d, working.Name, NativeBaseHero(working), working.GetCardsWithCardID(), ReadSideboards(working));
                working.OnContentChangesComplete();
            }
            try { Fill(planned); }
            catch { Fill(before); throw; }
            LastImportStage = "edit-preview"; LastImportError = "";
            UIStatus.Get()?.AddInfo("代码已填入当前套牌，确认后保存。");
        }
        catch (Exception error)
        {
            LastImportStage = "edit-refused";
            LastImportError = error.Message;
            try { UIStatus.Get()?.AddInfo(error.Message); } catch (Exception) { }
            log.LogWarning("NATIVE_DECK edit paste refused " + error.GetType().Name);
        }
        return false;
    }

    // Sharing a deck (#220) is the client's own Copy in the deck options: it writes the retail text (name, class, format, the
    // card list, the code). What the last copy put on the clipboard, for the log and test control.
    internal static long LastCopyDeckId;
    internal static string LastCopyText = "", LastCopyCode = "", LastCopyError = "";
    internal static int LastCopyCards, LastCopySideboardCards, LastCopyHero, LastCopyFormat;

    // Prefix of ShareableDeck.ParseDataFromDeckString (the pasted-text reader behind every paste). The client takes the first
    // line that does not start with '#'. Text copied from a Discord message loses the '#' of its heading lines, so that line is
    // the deck name; read the code from the line that is one instead. Text the client reads already is left to it.
    private static bool FindPastedDeckCode(string __0, ref string __1, ref string __result)
    {
        if (!active) return true;
        try
        {
            string code = DeckCodeText.FindCode(__0, out string name, out bool rescued);
            if (!rescued) return true;
            __result = code;
            __1 = name.Length > CollectionDeck.DefaultMaxDeckNameCharacters ? name.Substring(0, CollectionDeck.DefaultMaxDeckNameCharacters) : name; // as the client cuts it
            log.LogInfo("NATIVE_DECK paste read the code from a later line (text without its '#' header)");
            return false;
        }
        catch (Exception error)
        {
            log.LogError("NATIVE_DECK paste text check failed: " + error);
            return true;
        }
    }

    // Finalizer of DeckOptionsMenu.OnCopyButtonReleased: log what the client's Copy wrote (deck, counts, the code) or why it failed.
    private static void ObserveDeckCopy(Exception __exception)
    {
        if (!active) return;
        try
        {
            var edited = CollectionManager.Get()?.GetEditedDeck();
            LastCopyDeckId = edited?.ID ?? 0;
            if (__exception != null)
            {
                LastCopyError = __exception.GetBaseException().Message;
                log.LogError("NATIVE_DECK copy failed deck=" + LastCopyDeckId + ": " + __exception);
                return;
            }
            // Only a deck code is ever kept or logged: if the client's write to the clipboard failed, it still holds whatever the
            // player had copied before, which must not reach the log.
            string text = UnityEngine.GUIUtility.systemCopyBuffer ?? "";
            string found = DeckCodeText.FindCode(text, out string name);
            var data = DeckCodeText.TryDecode(found);
            string code = data == null ? "" : found;
            if (data == null) name = "";
#if !SOLOSTONE_RELEASE
            LastCopyText = data == null ? "" : text.Length <= 4096 ? text : text.Substring(0, 4096); // test control only
#endif
            LastCopyCode = code;
            LastCopyCards = data?.CardCount ?? 0; LastCopySideboardCards = data?.Sideboards.Sum(card => card.qty) ?? 0;
            LastCopyHero = data?.Hero ?? 0; LastCopyFormat = data?.Format ?? 0;
            // A clipboard write that failed can leave an older code there: only this deck's own code counts as copied.
            string expected = edited?.GetShareableDeck()?.Serialize(false) ?? "";
            LastCopyError = data == null ? "the clipboard holds no deck code"
                : code != expected ? "the clipboard holds another deck's code" : "";
            if (LastCopyError.Length > 0) { log.LogWarning("NATIVE_DECK copy not confirmed deck=" + LastCopyDeckId + ": " + LastCopyError); return; }
            log.LogInfo("NATIVE_DECK copied deck=" + LastCopyDeckId + " cards=" + LastCopyCards + " sideboardCards=" + LastCopySideboardCards
                + " hero=" + LastCopyHero + " format=" + LastCopyFormat + " nameLength=" + name.Length + " code=" + LastCopyCode);
        }
        catch (Exception error) { log.LogError("NATIVE_DECK copy check failed: " + error); }
    }
}
