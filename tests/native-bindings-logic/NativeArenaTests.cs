namespace NativeArenaBoundary
{
using PegasusShared;
using PegasusUtil;

internal static partial class NativeArena
{
    internal static void RunTests()
    {
        log = new ManualLogSource();
        var groups = Enumerable.Range(1, 3).Select(i => ("LEGENDARY_" + i,
            (IReadOnlyList<string>)new[] { "SUPPORT_A" + i, "SUPPORT_B" + i, "SUPPORT_C" + i })).ToArray();
        var stub = new ArenaStubService(_ => new[] { "CARD_A", "CARD_B", "CARD_C" }, _ => groups);
        ArenaServiceRegistry.Current = stub;
        NativeUIProbe.Active = false;
        Check(SessionRequest() && BeginRequest(false) && ContentsRequest(false) && RedraftRequest() && ConfirmDeckEdit(30, 30) && Underground(),
            "inactive sends and deck confirmation keep retail behavior");
        Check(stub.View().Phase == ArenaPhase.None, "inactive transport leaves service unchanged");
        bool undergroundUnlocked = true;
        Check(ToggleStartingState(new ArenaModeToggleButton(), ref undergroundUnlocked) && undergroundUnlocked,
            "inactive transport leaves the native toggle alone");
        NativeUIProbe.Active = true;
        Check(ConfirmDeckEdit(30, 30), "normal draft confirmation keeps its native path");
        var received = new List<(int Id, object Payload)>();
        int clientSlot = 0, undergroundSlot = 0;
        Network.Receive = id => {
            object value = null;
            switch (id)
            {
                case 351: ArenaSessionResponse session = null; Check(!SessionReply(ref session), "session accessor"); value = session; break;
                case 246: Network.BeginDraft begin = null; Check(!BeginReply(ref begin), "begin accessor"); value = begin; break;
                case 248: Network.DraftChoicesAndContents contents = null; Check(!ContentsReply(ref contents), "contents accessor"); value = contents; break;
                case 249:
                    Network.DraftChosen chosen = null; Check(!ChoiceReply(ref chosen), "chosen accessor"); value = chosen;
                    CountPackageAsOnePick(chosen.ChosenCard, ref clientSlot, ref undergroundSlot);
                    clientSlot += 1 + chosen.ChosenCard.PackageCardDefs.Count;
                    break;
                case 247: Network.DraftRetired retired = null; Check(!RetireReply(ref retired), "retire accessor"); value = retired; break;
                case 288: long deck = 0; Check(!AckReply(ref deck), "ack accessor"); value = deck; break;
                case 355: Network.DraftChoicesAndContents premiums = null; Check(!PremiumsReply(ref premiums), "premium accessor"); value = premiums; break;
                case 719: ArenaRatingInfoResponse rating = null; Check(!RatingReply(ref rating), "rating accessor"); value = rating; break;
                case 716:
                    Options.PremiumsDisabled = true; // Retail sets this on every save reply.
                    SaveArenaDeckResponse save = null; Check(!SaveReply(ref save), "save accessor"); value = save; break;
                case 251: DraftError error = null; Check(!ErrorReply(ref error), "error accessor"); value = error; break;
                default: throw new Exception("unexpected reply " + id);
            }
            received.Add((id, value));
        };
        void Tick() { Time.frameCount++; Update(); }
        ContentsRequest(false); Update();
        Check(received.Count == 0, "same-frame replies must wait"); Tick();
        Check(((DraftError)received.Last().Payload).ErrorCode_ == DraftError.ErrorCode.DE_NOT_IN_DRAFT, "empty run opens landing, not active deck");
        SessionRequest(); Tick();
        var sessionReply = (ArenaSessionResponse)received.Last().Payload;
        Check(sessionReply.CurrentSeason.Season.GameContentSeason.EndSecondsFromNow > 0
            && sessionReply.Session.State == ArenaSessionState.NO_RUN && !sessionReply.UndergroundSession.IsActive, "season exists before scene and only one playable mode");
        var levels = sessionReply.CurrentSeason.NormalRewards;
        Check(levels.Count == 13 && levels.Select(level => level.Wins).SequenceEqual(Enumerable.Range(0, 13))
            && levels[12].Losses == 2 && levels[3].Losses == 3
            && levels[12].Rewards.SelectMany(slot => slot.CurrencyRewards).Single(c => c.CurrencyType == ArenaRewardCurrencyType.GOLD).MinAmount == 900
            && levels[12].Rewards.SelectMany(slot => slot.SpecificBoosterRewards).Single().MinBoosterCount == 5
            && levels[0].Rewards.SelectMany(slot => slot.CurrencyRewards).Count() == 0,
            "season carries one reward level per win count from the service table (retail rewards list data)");
        // Queue a session before Begin: its delivery must not release the mutation lock for the pending Begin.
        SessionRequest(); BeginRequest(false);
        Check(stub.View().GoldBalance == 850 && stub.View().HeroOffers.Count == 3 && mutationPending, "Begin pays once through service");
        BeginRequest(false); Check(replies.Count == 2, "double-click cannot begin or enqueue twice");
        DraftDisplay.Current = null; Tick();
        Check(mutationPending && replies.Count == 1, "session reply cannot unlock pending display mutation");
        DraftDisplay.Current = new DraftDisplay(); Tick();
        var beginReply = (Network.BeginDraft)received.Last().Payload;
        Check(beginReply.DeckID == DeckId && beginReply.MaxSlot == 27 && beginReply.Heroes.Select(card => card.Name)
            .SequenceEqual(new[] { "HERO_01", "HERO_08", "HERO_06" }), "native hero offers and deck id");
        var detached = stub.View(); detached.HeroOffers.Clear(); Check(stub.View().HeroOffers.Count == 3, "stub views are detached");
        ChoiceRequest(DeckId, 0, 2, 3, false, false, new List<int>()); Tick();
        var heroReply = (Network.DraftChosen)received.Last().Payload;
        Check(stub.View().HeroCardId == "HERO_08" && stub.View().Slot == 1 && heroReply.ChosenCard.CardDef.Premium == TAG_PREMIUM.NORMAL
            && heroReply.NextChoices.Count == 3 && heroReply.SlotType == DraftSlotType.DRAFT_SLOT_CARD, "one-based native hero index maps to zero-based service and normal premium");
        Check(stub.View().Phase == ArenaPhase.Drafting && BeforePremiumPrompt(), "normal drafting can still prompt to remove premiums");
        ContentsRequest(false); Tick();
        var firstContents = (Network.DraftChoicesAndContents)received.Last().Payload;
        Check(firstContents.MaxSlot == 27 && firstContents.Slot == 1 && firstContents.Choices.Count == 3, "first pick uses 27 native slots");
        for (int i = 0; i < groups.Length; i++)
        {
            var (legendary, supports) = groups[i];
            Check(firstContents.Choices[i].CardDef.Name == legendary
                && firstContents.Choices[i].PackageCardDefs.Select(card => card.Name).SequenceEqual(supports)
                && heroReply.NextChoices[i].PackageCardDefs.Select(card => card.Name).SequenceEqual(supports)
                && firstContents.Choices[i].PackageCardDefs.All(card => card.Premium == TAG_PREMIUM.NORMAL), "package in both offer replies");
        }
        ChoiceRequest(DeckId, 0, 1, 0, false, false, new List<int>()); Tick();
        Check(stub.View().Deck.Count == 0 && lastError != null, "stale slot changes nothing and refreshes current offers");
        for (int i = 0; i < 27; i++)
        {
            Check(clientSlot == stub.View().Slot, "client and service agree on next pick");
            ChoiceRequest(DeckId, clientSlot, 1, 1, false, false, new List<int>());
            ChoiceRequest(DeckId, clientSlot, 1, 1, false, false, new List<int>()); // pending duplicate
            Tick();
            var pick = (Network.DraftChosen)received.Last().Payload;
            if (i == 0)
                Check(pick.ChosenCard.CardDef.Name == groups[0].Item1 && pick.ChosenCard.PackageCardDefs.Select(c => c.Name)
                    .SequenceEqual(groups[0].Item2) && stub.View().Deck.Count == 4, "chosen package adds four cards");
            else Check(pick.ChosenCard.PackageCardDefs.Count == 0, "ordinary pick is a single card");
        }
        Check(stub.View().Phase == ArenaPhase.Ready && stub.View().Slot == 27 && stub.View().Deck.Count == 30 && clientSlot == 28,
            "twenty-seven picks finish the native and service drafts together");
        int unrelatedSlot = 1;
        CountPackageAsOnePick(firstContents.Choices[0], ref unrelatedSlot, ref undergroundSlot);
        Check(unrelatedSlot == 1 && undergroundSlot == 0, "slot correction only runs in the offline chosen reply");
        long firstDeckId = DeckId;
        Check(firstDeckId != DeckIdFor(new ArenaView { RunId = "another-run" }), "deck ids distinguish successive runs");
        ContentsRequest(false); Tick();
        var ready = (Network.DraftChoicesAndContents)received.Last().Payload;
        Check(ready.Slot == 28 && ready.MaxSlot == 27 && ready.MaxWins == 12 && ready.MaxLosses == 3 && ready.Choices.Count == 0
            && ready.DeckInfo.Cards.Sum(card => card.Count) == 30 && ready.DeckInfo.Cards.Max(card => card.Count) == 26
            && ready.DeckInfo.Cards.All(card => card.Premium == TAG_PREMIUM.NORMAL), "ready deck keeps duplicates beyond constructed limits");
        RatingRequest(); Tick();
        var info = ((ArenaRatingInfoResponse)received.Last().Payload).PlayerInfo;
        Check(info.NormalMaxWins == 12 && info.NormalMaxLosses == 3 && info.Rating == 0, "record reply has no rating");
        PremiumsRequest(); Tick(); Check(received.Last().Id == 355, "disable premiums returns authoritative normal deck");
        SaveRequest(DeckId, new List<Network.CardUserData>(), 0, 0, Array.Empty<RuneType>(), false); Tick();
        Check(((SaveArenaDeckResponse)received.Last().Payload).Decks.Cards.Sum(card => card.Qty) == 30 && stub.View().Deck.Count == 30,
            "save cannot replace authoritative drafted deck with editor input");
        Check(Options.PremiumsDisabled == stub.View().PremiumsDisabled, "save reply keeps the active run's premium toggle");
        Check(ArenaDeckChanges(new CollectionDeck { Type = DeckType.NORMAL_DECK }, CollectionDeck.ChangeSource.Arena), "constructed saves retain existing path");
        Check(!ArenaDeckChanges(new CollectionDeck { ID = DeckId, Type = DeckType.DRAFT_DECK }, CollectionDeck.ChangeSource.Arena), "Arena editor save bypasses constructed validation and login gate");
        Tick(); Check(received.Last().Id == 716, "Arena editor save gets authoritative reply");
        RedraftRequest(); Tick(); Check(stub.View().Phase == ArenaPhase.Ready, "redraft refused");
        Check(!Underground() && NativeArenaMenu.OpenedProfile == null, "retail toggle is blocked when no profile is bound");
        var profile = LocalLadder.Profile = new LocalProfile();
        CheckSwitchModes(profile);
        Check(ReferenceEquals(ArenaServiceRegistry.Current, stub) && stub.View().Phase == ArenaPhase.Ready,
            "opening the picker keeps the current run until a choice");
        CheckArenaBack();
        bool underground = true; NormalMode(ref underground); Check(!underground, "retail preference cannot enable Underground");
        int errorsBefore = errorSeq; FindGame();
        Check(lastNotice == "stub" && errorSeq == errorsBefore && !MatchActive, "stub never launches a match; the notice is not an error");
        RetireRequest(DeckId, 28, 1, false); Tick();
        var chest = ((Network.DraftRetired)received.Last().Payload).Chest;
        Check(chest.Rewards.OfType<GoldRewardData>().Single().Amount == 100 && chest.Rewards.OfType<ArcaneDustRewardData>().Single().Amount == 10
            && chest.Rewards.OfType<BoosterPackRewardData>().Single().Count == 1, "native chest uses service reward");
        Check(stub.View().GoldBalance == 950 && stub.Retire().GoldBalance == 950, "stub reward is paid before presentation and repeated retire cannot pay twice");
        AckRequest(DeckId, 28, false); Tick(); Check(stub.View().Phase == ArenaPhase.None && received.Last().Id == 288 && stub.View().GoldBalance == 950,
            "claim acknowledges service reward without paying again");
        // Old-profile replies cannot arrive in a newly bound service, even when the slot numbers happen to match.
        ContentsRequest(false); ArenaServiceRegistry.Current = new ArenaStubService(_ => new[] { "A", "B", "C" });
        int delivered = received.Count; Tick(); Check(received.Count == delivered, "replies are scoped to service identity");
        Network.BeginDraft outside = null; Check(BeginReply(ref outside), "stash is available only during dispatch");
        ArenaMatchOwned = true; var mode = SceneMgr.Mode.TOURNAMENT; ReturnToDraft(ref mode); Check(mode == SceneMgr.Mode.DRAFT, "Arena returns to draft with VS_AI transport");
        Check(NavigationTarget(SceneMgr.Mode.TOURNAMENT) == SceneMgr.Mode.DRAFT && NavigationTarget(SceneMgr.Mode.HUB) == SceneMgr.Mode.HUB,
            "post-reward picker navigation returns to Arena without changing other destinations");
        ArenaMatchOwned = false; mode = SceneMgr.Mode.TOURNAMENT; ReturnToDraft(ref mode); Check(mode == SceneMgr.Mode.TOURNAMENT, "other modes preserve route");
        // Informational notices never touch the error state; failures bump errorSeq.
        errorsBefore = errorSeq; Disclaimer(); NoStore();
        Check(errorSeq == errorsBefore && lastNotice != null, "notices are not errors");
        Disclaimer(); string rules = DialogManager.Last.m_text;
        Check(rules.Contains("12 wins or 3 losses") && rules.Contains("NPC opponents") && rules.Contains("150 gold") && rules.Contains("Rewards grow")
            && rules.Contains("retire at any time") && !rules.Contains("Underground") && GoldCostText(150) == "150 Gold", "rules popup text");
        ChoiceRequest(DeckId, 7, 1, 1, false, false, new List<int>()); Check(errorSeq == errorsBefore + 1, "a refusal bumps errorSeq");
        // A disabled Arena stays armed (a DRAFT scene still open must never reach retail code) and answers with a notice; it leaves DRAFT at once.
        int leftBefore = NativeUIProbe.Left; int queued = replies.Count;
        Disable("test");
        Check(NativeUIProbe.Left == leftBefore + 1, "disabling inside DRAFT leaves the scene");
        Check(Offline && !Live && !SessionRequest() && !BeginRequest(false) && !ContentsRequest(false) && !RedraftRequest() && !FindGame()
            && !ChoiceRequest(DeckId, 0, 1, 1, false, false, new List<int>()) && !RetireRequest(DeckId, 0, 0, false) && !AckRequest(DeckId, 0, false)
            && !PremiumsRequest() && !RatingRequest() && !SaveRequest(DeckId, null, 0, 0, null, false) && !Underground() && !Disclaimer(),
            "disabled Arena refuses every send instead of falling through to retail");
        Check(replies.Count == queued && !mutationPending && NativeArenaMenu.OpenedProfile == null, "disabled Arena queues and changes nothing");
        int tickets = 0; Check(!Tickets(ref tickets) && tickets == 1, "tickets are answered inside the DRAFT scene");
        errorsBefore = errorSeq; Unavailable();
        Check(errorSeq == errorsBefore && DialogManager.Last.m_text.Contains("unavailable"), "unavailable is a notice");
        disabled = false;
        RunFavoriteHeroSkinTests();
        RunHeroPremiumTests();
        ArenaServiceRegistry.Current = null; NativeUIProbe.Active = false; LocalLadder.Profile = null;
        Console.WriteLine("PASS Arena transport: deferred/scoped replies, 27 picks with packages, 30 cards, no copy cap, errors, chest, claim, return, hero skins, hero premium");
    }

    private static void CheckSwitchModes(LocalProfile profile)
    {
        foreach (bool phone in new[] { false, true })
        {
            var landing = ArenaLandingPageManager.Current = new ArenaLandingPageManager(phone);
            var toggle = (phone ? landing.Phone : landing.Desktop).Clickable;
            var other = (phone ? landing.Desktop : landing.Phone).Clickable;
            int opens = NativeArenaMenu.Opens;

            toggle.Press();
            Check(toggle.Visuals.Count == 0 && NativeArenaMenu.Opens == opens, "Switch Modes press has no animation or menu");
            toggle.ReleaseOutside();
            toggle.Release();
            Check(NativeArenaMenu.Opens == opens, "release outside cancels Switch Modes");
            toggle.Press();
            toggle.Release();
            Check(toggle.Visuals.Count == 0 && NativeArenaMenu.Opens == opens + 1
                && NativeArenaMenu.OpenedProfile == profile, "Switch Modes release opens the picker without animation");
            Check(!Underground() && NativeArenaMenu.Opens == opens + 1, "retail fallback cannot reopen the picker");
            bool handled = true;
            Check(!BeforeArenaMenuEscape(ref handled, false) && handled && NativeArenaMenu.IsOpen,
                "Arena picker respects an Escape already consumed by another prefix");
            handled = false;
            Check(!BeforeArenaMenuEscape(ref handled, true) && handled && !NativeArenaMenu.IsOpen,
                "Escape closes the Arena picker and skips BnetBar.HandleEscapeKey");
            handled = false;
            Check(BeforeArenaMenuEscape(ref handled, true) && !handled, "Escape passes through when the Arena picker is closed");
            toggle.Press();
            toggle.Active = false;
            toggle.Release();
            toggle.Active = true;
            toggle.Press();
            toggle.isActiveAndEnabled = false;
            toggle.Release();
            Check(toggle.Visuals.Count == 0 && NativeArenaMenu.Opens == opens + 1, "disabled release cannot open the picker");
            toggle.isActiveAndEnabled = true;
            toggle.Apply(Clickable.VisualState.MouseOver);
            other.Press();
            other.Release();
            Check(toggle.Visuals.SequenceEqual(new[] { Clickable.VisualState.MouseOver })
                && other.Visuals.SequenceEqual(new[] { Clickable.VisualState.Clicked, Clickable.VisualState.Released }),
                "hover and other Clickables keep native states");

            NativeUIProbe.Active = false;
            toggle.Press();
            toggle.Release();
            NativeUIProbe.Active = true;
            SceneMgr.CurrentMode = SceneMgr.Mode.HUB;
            toggle.Press();
            toggle.Release();
            SceneMgr.CurrentMode = SceneMgr.Mode.DRAFT;
            Check(toggle.Visuals.Count == 5 && NativeArenaMenu.Opens == opens + 1,
                "picker intercept is scoped to offline DRAFT");
        }
        ArenaLandingPageManager.Current = null;
    }

    private static void CheckArenaBack()
    {
        var display = DraftDisplay.Current;
        var landing = ArenaLandingPageManager.Current = new ArenaLandingPageManager();
        Navigation.NavigateBackHandler other = () => true;
        Navigation.History.AddRange(new[] { other, ArenaBack(landing), ArenaBack(display), ArenaBack(display), ArenaBack(landing) });
        display.RegisterPreUnload();

        display.HeroZoomed = true;
        NativeUIProbe.Navigated = null;
        Check(!BackFromLandingWidget() && display.HeroCancels == 1 && NativeUIProbe.Navigated == null
            && Navigation.History.Count == 5, "EXIT_ARENA cancels hero zoom without leaving");
        Check(!BackFromDraftWidget(display) && NativeUIProbe.Navigated == SceneMgr.Mode.HUB
            && Navigation.History.SequenceEqual(new[] { other }), "MOVETO_LANDING goes Home and removes both Arena handlers");
        Check(!BackFromLandingWidget() && Navigation.History.SequenceEqual(new[] { other }),
            "a second widget event during exit leaves the underlying history alone");

        Navigation.History.AddRange(new[] { ArenaBack(landing), ArenaBack(display) });
        DetachDraftScene(display);
        Check(SceneMgr.PreUnload.Count == 0 && Navigation.History.SequenceEqual(new[] { other }),
            "unload clears both Arena handlers and the pre-unload callback");
        Navigation.History.Add(ArenaBack(landing));
        DetachLanding(landing);
        Check(Navigation.History.SequenceEqual(new[] { other }), "landing teardown without a display removes its handler");

        DraftDisplay.Current = null;
        NativeUIProbe.Navigated = null;
        Navigation.History.Add(ArenaBack(landing));
        Check(!BackFromLandingWidget() && NativeUIProbe.Navigated == SceneMgr.Mode.HUB
            && Navigation.History.SequenceEqual(new[] { other }), "landing-only Back goes Home in one tap");
        DraftDisplay.Current = display;
        Navigation.History.Clear();
        ArenaLandingPageManager.Current = null;
        NativeUIProbe.Navigated = null;
    }

    private static void RunFavoriteHeroSkinTests()
    {
        var stub = new ArenaStubService(_ => new[] { "CARD_A", "CARD_B", "CARD_C" });
        ArenaServiceRegistry.Current = stub;
        NativeUIProbe.Active = true;
        DraftDisplay.Current = new DraftDisplay();
        var received = new List<(int Id, object Payload)>();
        Network.Receive = id => {
            object value = null;
            switch (id)
            {
                case 246: Network.BeginDraft begin = null; Check(!BeginReply(ref begin), "skin begin accessor"); value = begin; break;
                case 248: Network.DraftChoicesAndContents contents = null; Check(!ContentsReply(ref contents), "skin contents accessor"); value = contents; break;
                case 249: Network.DraftChosen chosen = null; Check(!ChoiceReply(ref chosen), "skin choice accessor"); value = chosen; break;
                default: throw new Exception("unexpected skin reply " + id);
            }
            received.Add((id, value));
        };
        void Tick() { Time.frameCount++; Update(); }
        try
        {
            ResolveDisplayHero = hero => {
                Check(BaseHeroes.Contains(hero), "DisplayHero must only receive base hero ids, got: " + hero);
                return hero == "HERO_08" ? "HERO_08a" : hero;
            };
            ResolveDisplayHeroPremium = (baseHero, displayHero) => baseHero != "HERO_06" && baseHero == displayHero
                ? TAG_PREMIUM.GOLDEN : TAG_PREMIUM.NORMAL;
            var expectedPremiums = new[] { TAG_PREMIUM.GOLDEN, TAG_PREMIUM.NORMAL, TAG_PREMIUM.NORMAL };
            void CheckRendered(NetCache.CardDefinition card, TAG_PREMIUM expected)
            {
                var premium = expected == TAG_PREMIUM.NORMAL ? TAG_PREMIUM.GOLDEN : TAG_PREMIUM.NORMAL;
                Check(card.Premium == expected && !DraftPremium(card.Name, ref premium) && premium == expected,
                    "reply and GetDraftPremium agree for " + card.Name);
            }
            BeginRequest(false); Tick();
            var begin = (Network.BeginDraft)received.Last().Payload;
            string[] portraits = { "HERO_01", "HERO_08a", "HERO_06" };
            Check(begin.Heroes.Select(c => c.Name).SequenceEqual(portraits),
                "BeginDraft shows favorite hero skins while falling back to base hero when unfavorited");
            for (int i = 0; i < portraits.Length; i++) CheckRendered(begin.Heroes[i], expectedPremiums[i]);
            Check(stub.View().HeroOffers.SequenceEqual(new[] { "HERO_01", "HERO_08", "HERO_06" }),
                "service HeroOffers keep base hero ids");

            ContentsRequest(false); Tick();
            var heroOfferContents = (Network.DraftChoicesAndContents)received.Last().Payload;
            Check(heroOfferContents.Choices.Select(c => c.CardDef.Name).SequenceEqual(portraits)
                && heroOfferContents.Hero.Name == "" && heroOfferContents.HeroPower.Name == "",
                "BuildContents hero choices show favorite hero skins");
            for (int i = 0; i < portraits.Length; i++) CheckRendered(heroOfferContents.Choices[i].CardDef, expectedPremiums[i]);
            var basePremium = TAG_PREMIUM.GOLDEN;
            Check(!DraftPremium("HERO_08", ref basePremium) && basePremium == TAG_PREMIUM.NORMAL,
                "the base lookup also follows the equipped alternate portrait");

            ChoiceRequest(DeckId, 0, 2, 3, false, false, new List<int>()); Tick();
            var heroChosen = (Network.DraftChosen)received.Last().Payload;
            Check(heroChosen.ChosenCard.CardDef.Name == "HERO_08a"
                && heroChosen.NextChoices.Select(c => c.CardDef.Name).SequenceEqual(new[] { "CARD_A", "CARD_B", "CARD_C" })
                && stub.View().HeroCardId == "HERO_08",
                "DraftChosen shows favorite skin for hero pick, raw card ids for next choices, and keeps base HeroCardId");
            foreach (var choice in heroChosen.NextChoices) CheckRendered(choice.CardDef, TAG_PREMIUM.NORMAL);

            ChoiceRequest(DeckId, 1, 1, 1, false, false, new List<int>()); Tick();
            var cardChosen = (Network.DraftChosen)received.Last().Payload;
            Check(cardChosen.ChosenCard.CardDef.Name == "CARD_A", "card pick is never mapped through DisplayHero");

            ContentsRequest(false); Tick();
            var draftingContents = (Network.DraftChoicesAndContents)received.Last().Payload;
            Check(draftingContents.Hero.Name == "HERO_08a" && draftingContents.HeroPower.Name == "POWER_HERO_08a"
                && draftingContents.Choices.Select(c => c.CardDef.Name).SequenceEqual(new[] { "CARD_A", "CARD_B", "CARD_C" }),
                "BuildContents shows favorite hero skin and its hero power during drafting");
            foreach (var choice in draftingContents.Choices) CheckRendered(choice.CardDef, TAG_PREMIUM.NORMAL);

            GameUtils.HeroPowerForHero = hero => hero == "HERO_08a" ? null : "POWER_" + hero;
            var fallbackNull = BuildContents(stub.View());
            Check(fallbackNull.Hero.Name == "HERO_08a" && fallbackNull.HeroPower.Name == "POWER_HERO_08",
                "BuildContents falls back to base hero power when skin lookup returns null");

            GameUtils.HeroPowerForHero = hero => hero == "HERO_08a" ? "" : "POWER_" + hero;
            var fallbackEmpty = BuildContents(stub.View());
            Check(fallbackEmpty.Hero.Name == "HERO_08a" && fallbackEmpty.HeroPower.Name == "POWER_HERO_08",
                "BuildContents falls back to base hero power when skin lookup returns empty");
        }
        finally
        {
            ResolveDisplayHero = null;
            ResolveDisplayHeroPremium = null;
            GameUtils.HeroPowerForHero = null;
        }
    }

    private static void RunHeroPremiumTests()
    {
        try
        {
            ResolveDisplayHeroPremium = (baseHero, displayHero) => baseHero == "HERO_08" && displayHero == baseHero
                ? TAG_PREMIUM.GOLDEN : TAG_PREMIUM.NORMAL;
            ResolveClassHeroPremium = heroClass => heroClass == TAG_CLASS.MAGE ? TAG_PREMIUM.GOLDEN : TAG_PREMIUM.NORMAL;

            var premium = TAG_PREMIUM.NORMAL;
            Check(!DraftHeroPremium(TAG_CLASS.MAGE, ref premium) && premium == TAG_PREMIUM.GOLDEN,
                "draft prefix forwards the requested class and sets the result");
            Check(!DraftHeroPremium(TAG_CLASS.WARRIOR, ref premium) && premium == TAG_PREMIUM.NORMAL,
                "draft prefix answers Normal for a different class");
            SceneMgr.CurrentMode = SceneMgr.Mode.HUB;
            Check(DraftHeroPremium(TAG_CLASS.MAGE, ref premium) && premium == TAG_PREMIUM.NORMAL,
                "draft prefix leaves the retail lookup alone outside DRAFT");
            SceneMgr.CurrentMode = SceneMgr.Mode.DRAFT;
            NativeUIProbe.Active = false;
            Check(DraftHeroPremium(TAG_CLASS.MAGE, ref premium) && premium == TAG_PREMIUM.NORMAL,
                "draft prefix leaves the retail lookup alone outside offline mode");
            Check(DraftPremium("HERO_08", ref premium) && premium == TAG_PREMIUM.NORMAL,
                "card premium prefix leaves the retail lookup alone outside offline mode");

            Check(HeroCard("HERO_08").Premium == TAG_PREMIUM.GOLDEN && HeroCard("HERO_01").Premium == TAG_PREMIUM.NORMAL,
                "hero offer and choice builder carries per-portrait premium");
            var view = new ArenaView { Phase = ArenaPhase.Drafting, HeroCardId = "HERO_08", Offers = new List<string> { "CARD_A" } };
            var contents = BuildContents(view);
            Check(contents.Hero.Premium == TAG_PREMIUM.GOLDEN && contents.HeroPower.Premium == TAG_PREMIUM.GOLDEN
                && contents.Choices.Single().CardDef.Premium == TAG_PREMIUM.NORMAL,
                "golden hero and power leave drafted cards Normal");

            GameUtils.HeroPowerForHero = _ => null;
            contents = BuildContents(view);
            Check(contents.Hero.Premium == TAG_PREMIUM.GOLDEN && contents.HeroPower.Name == ""
                && contents.HeroPower.Premium == TAG_PREMIUM.NORMAL, "missing power has no premium");
        }
        finally
        {
            SceneMgr.CurrentMode = SceneMgr.Mode.DRAFT;
            NativeUIProbe.Active = true;
            ResolveDisplayHeroPremium = null;
            ResolveClassHeroPremium = null;
            GameUtils.HeroPowerForHero = null;
        }
    }
}

}
