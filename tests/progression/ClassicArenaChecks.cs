using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;

// Classic Arena (2014): its own rules table (150g, 12/3, 30 picks, 9 classes, rarity 79/15/5/1 with legendaries rolling
// their own weight, no packages, no nudge), an independent run beside Regular, Arena-mode settlement that pays Classic
// packs only, and the Classic NPC draft catalog (npc-arena-classic-*).
internal static class ClassicArenaChecks
{
    private const string Npc = "npc.g.0001", NpcDeck = "npc-arena-classic-0001";
    private const string OldSchool = "arena-classic-old-school", Wind = "arena-classic-like-the-wind", Flawless = "arena-classic-flawless";
    internal const string SweepSave = "classic-run.xml";
    private static void Check(bool ok, string message) { if (!ok) throw new Exception("ClassicArena: " + message); }
    private static void Ok(ArenaView view) => Check(view.Error == null, view.Error ?? "");
    private static void Fund(LocalProfile profile, int gold = 100000) => profile.CommitChange(next => { next.GoldBalance = gold; return true; });
    private static int Packs(LocalProfile profile, string type) => profile.FeatsSnapshot().UnopenedPacks.Where(row => row.PackType == type).Sum(row => row.Count);

    private static void Table()
    {
        var rules = DraftRules.For(ArenaMode.Classic);
        Check(ReferenceEquals(rules, DraftRules.For(ArenaMode.Classic, 1)) && ReferenceEquals(rules, DraftRules.For(ArenaMode.Classic, DraftRules.CurrentVersion)),
            "one Classic table serves every saved rules version");
        Check(rules.EntryGold == 150 && rules.DeckSize == 30 && rules.OfferSize == 3 && rules.MaxWins == 12 && rules.MaxLosses == 3
            && rules.MaxSlot == 30 && rules.ClassWeight == 2 && rules.LegendaryPackageSize == 0
            && rules.SynergyEarlyChance == 0 && rules.SynergyLateChance == 0, "Classic 2014 entry, limits and weights");
        Check(rules.Heroes.SequenceEqual(LocalDecks.ClassicHeroes) && rules.Heroes.Count == 9, "Classic heroes are the Classic nine");
        Check(rules.RewardTable(GrindTiers.Find(null).Id, rules.ModePreviewPackType).Count == 13
            && rules.ModePreviewPackType == FairPackRules.Classic, "13 reward rows preview Classic packs");
        var reward = rules.Reward("classic-reward", 12, GrindTiers.Find(null).Id, FairPackRules.Classic);
        Check(reward.PackTypes.Count == 5 && reward.PackTypes.All(pack => pack == FairPackRules.Classic) && reward.Gold > 0, "a 12-win Classic run pays five Classic packs");
        // Legendary rolls its own 1-in-100 weight: no first-pick guarantee, none excluded either.
        Check(rules.IsLegendary(null) == false && rules.IsLegendary("no-such-card") == false, "unknown cards are never legendary");
        var known = Cards.All.FirstOrDefault(card => card.Collectible && card.Rarity == Rarity.LEGENDARY);
        Check(known == null || rules.IsLegendary(known.Id), "IsLegendary reads the card's rarity");
        var ledger = LocalDecks.ClassicLedger.Value;
        if (ledger.Count > 0) {
            var fixedPool = DraftRules.WithPool(ledger.Values, DraftRules.CurrentVersion, mode: ArenaMode.Classic);
            int legendary = 0;
            for (int seed = 0; seed < 512; seed++) {
                string hero = fixedPool.HeroOffers(seed)[0];
                var first = fixedPool.Offers(seed, 1, hero, Array.Empty<string>());
                Check(first.Distinct().Count() == 3 && first.All(ledger.ContainsKey)
                    && first.SequenceEqual(fixedPool.Offers(seed, 1, hero, Array.Empty<string>())), "stable Classic opening offer");
                if (first.All(id => ledger[id].Rarity == Rarity.LEGENDARY)) legendary++;
            }
            Check(legendary > 0 && legendary < 30, "Classic can open with legendaries but usually does not");
        }
        if (LocalDecks.ClassicCards.Value.Length == 0) return;   // vendor engine without VAN_ definitions: table only
        Check(rules.Pool.Count > 0 && rules.Pool.All(card => card.Id.StartsWith("VAN_", StringComparison.Ordinal)) && rules.Pool.All(card => LocalDecks.IsLegalClassicCard(card.Id)),
            "the Classic pool is the installed VAN_ collectible set");
        Check(rules.Pool.Any(card => card.Rarity == Rarity.LEGENDARY), "Classic legendaries are draftable at their own weight");
    }

    private static LocalMatchRecord Start(LocalProfile profile, int seed = 11)
    {
        var run = profile.GetArenaRun(ArenaMode.Classic);
        string key = ArenaRules.DeckKey(run.RunId);
        var deck = LocalDecks.ArenaDeckFor(key, run.Hero, run.Deck, classic: true);
        var context = profile.AchievementContextFor(deck, true, Npc, 1300, "Gold", ArenaService.PremiumEntries(run), null, true);
        return profile.BeginLaunch(key, NpcDeck, seed, Npc, NpcDeck, 1300, context, ArenaRules.Mode, _ => { });
    }

    internal static void StageInterruptedResult(LocalProfile profile)
    {
        Fund(profile);
        Ok(new ArenaService(profile, () => true).Begin("keep-regular"));
        var classic = new ArenaService(profile, () => true, ArenaMode.Classic);
        Ok(classic.Begin("recover-classic"));
        Ok(classic.Choose(0, 0));
        for (int slot = 1; slot <= 30; slot++) Ok(classic.Choose(slot, 0));
        Play(profile, "Lost");
        Play(profile, "Lost");
        Play(profile, "Lost", acknowledge: false);
        Check(profile.ArenaModeOnStartup == ArenaMode.Classic && classic.View().Phase == ArenaPhase.RewardPending,
            "a terminal result should resume its Classic chest when supported");
    }

    private static ArenaView DraftWithoutLegendary(LocalProfile profile, ArenaService service, bool goldenOpening = false)
    {
        var rules = DraftRules.For(ArenaMode.Classic);
        // Find a reproducible draft that offers a non-Legendary at every pick.
        int seed = Enumerable.Range(0, 100).First(candidate => {
            string hero = rules.HeroOffers(candidate)[0];
            var picks = new System.Collections.Generic.List<string>();
            for (int slot = 1; slot <= rules.MaxSlot; slot++) {
                string pick = rules.Offers(candidate, slot, hero, picks).FirstOrDefault(id => !rules.IsLegendary(id));
                if (pick == null) return false;
                picks.Add(pick);
            }
            return true;
        });
        profile.CommitChange(next => {
            var run = next.ClassicArenaRun;
            run.Seed = seed;
            run.HeroOffers = rules.HeroOffers(run.Seed).ToList();
            return true;
        });
        Ok(service.Choose(0, 0));
        for (int slot = 1; slot <= rules.MaxSlot; slot++) {
            int choice = service.View().Offers.FindIndex(id => !rules.IsLegendary(id));
            Check(choice >= 0, "non-Legendary offer at slot " + slot);
            if (slot == 1 && goldenOpening) {
                string id = service.View().Offers[choice];
                profile.CommitChange(next => {
                    next.PremiumCollection.Add(new LocalCardCount { Id = id, Count = 1, Acquired = 1, Premium = 1 });
                    return true;
                });
                Check(service.View().OfferPremiums[choice] == 1, "Classic offer uses owned Golden printing");
            }
            Ok(service.Choose(slot, choice));
        }
        return service.View();
    }

    private static LocalMatchRecord Play(LocalProfile profile, string result, bool acknowledge = true)
    {
        var pending = Start(profile);
        var match = profile.Settle(pending.Id, result, 8, false);
        if (acknowledge) Check(profile.AcknowledgeRewardPresentation(match.Id), "match acknowledged");
        return match;
    }

    private static void Run(string root)
    {
        string path = Path.Combine(root, SweepSave);
        using (var profile = new LocalProfile(path)) {
            Fund(profile);
            var service = new ArenaService(profile, () => true, ArenaMode.Classic);
            Check(service.View().Mode == ArenaMode.Classic && service.View().Phase == ArenaPhase.None, "Classic view before entry");
            if (!ArenaService.ClassicArenaAvailable) {
                Check(service.Begin("classic-1").Error == ArenaService.ClassicAvailabilityError, "no Classic entry without the VAN_ pool");
                return;
            }
            Check(new ArenaService(profile, () => false, ArenaMode.Classic).Begin("classic-opp").Error == "Arena opponents are unavailable.", "Classic entry needs opponents");
            Ok(service.Begin("classic-1"));
            var view = service.View();
            Check(profile.Gold == 99850 && view.Phase == ArenaPhase.ChoosingHero && view.MaxWins == 12 && view.MaxLosses == 3 && view.MaxSlot == 30
                && view.Mode == ArenaMode.Classic && profile.GetArenaRun(ArenaMode.Classic).RunId == view.RunId && profile.ArenaRun == null,
                "Classic entry pays 150g into its own run slot beside Regular");
            Check(view.HeroOffers.Count == 3 && view.HeroOffers.All(LocalDecks.ClassicHeroes.Contains), "Classic hero offers come from the nine");
            view = DraftWithoutLegendary(profile, service);
            Check(view.Phase == ArenaPhase.Ready && view.Deck.Count == 30 && view.Deck.All(id => id.StartsWith("VAN_", StringComparison.Ordinal)),
                "a drafted Classic deck is 30 VAN_ cards");
            var deck = LocalDecks.ArenaDeckFor(ArenaRules.DeckKey(view.RunId), view.HeroCardId, view.Deck, classic: true);
            Check(deck.IsClassic && deck.Build().Count == 30, "the Classic run's deck builds as a Classic deck");
            var repeats = Enumerable.Repeat(view.Deck[0], 30).ToArray();
            Check(LocalDecks.ArenaDeckFor(deck.Id, view.HeroCardId, repeats, classic: true).Build().Count == 30,
                "drafted Classic decks may exceed constructed copy limits");
            Reject(() => new LocalDeck("constructed", view.HeroCardId, repeats, classic: true).Build(), "constructed copy limits");
            Reject(() => LocalDecks.ArenaDeckFor(ArenaRules.DeckKey(view.RunId), view.HeroCardId, view.Deck).Build(),
                "the same list outside Classic format");
            string owned = view.Deck.First(id => Cards.FromId(id).Rarity == Rarity.FREE || Cards.FromId(id).Rarity == Rarity.COMMON);
            profile.CommitChange(next => {
                next.Collection.Add(new LocalCardCount { Id = owned, Count = 1, Acquired = 1 });
                return true;
            });
            int classicPacks = Packs(profile, FairPackRules.Classic);
            for (int wins = 1; wins <= 12; wins++) {
                var match = Play(profile, "Won");
                Check(match.Mode == ArenaRules.Mode && match.ArenaRunId == view.RunId && match.ArenaMode == ArenaMode.Classic,
                    "a Classic Arena match is tagged Classic");
                var expected = wins == 7 ? new[] { OldSchool } : wins == 12 ? new[] { Wind, Flawless } : Array.Empty<string>();
                Check(match.AchievementGrants.Select(grant => grant.AchievementId).SequenceEqual(expected), "feat grants at win " + wins);
            }
            Check(profile.FeatsSnapshot().MasteryGrants.Any(grant => grant.CardId == owned && grant.Premium == 1),
                "Classic Arena match wins earn Golden mastery for the owned Classic card");
            Check(profile.GetArenaRun(ArenaMode.Classic).Phase == ArenaPhase.RewardPending && profile.GetArenaRun(ArenaMode.Classic).Wins == 12,
                "twelve wins end the Classic run");
            Check(profile.OwnedHeroSkins.Contains("HERO_02bu") && profile.RegularArenaLifetimeWins == 0,
                "Classic earns the Windlord and adds no Regular lifetime wins");
            var reward = profile.GetArenaRun(ArenaMode.Classic).Reward;
            Check(reward.PackTypes.Count >= 1 && reward.PackTypes.All(pack => pack == FairPackRules.Classic)
                && Packs(profile, FairPackRules.Classic) == classicPacks + reward.PackTypes.Count, "the Classic run pays Classic packs only");
            Ok(service.AcknowledgeReward(view.RunId));
            Check(service.View().Phase == ArenaPhase.None && profile.GetArenaRun(ArenaMode.Classic) == null, "acknowledged Classic reward clears the run");
        }
        using (var profile = new LocalProfile(path)) {
            var witness = profile.Achievements.Unlocks.Single(row => row.Id == OldSchool).Witness;
            Check(profile.GetArenaRun(ArenaMode.Classic) == null && witness.Value == 7 && witness.BaseCardIds.Count > 1
                && witness.BaseCardIds.All(id => LocalDecks.StoredClassicCard(id) && !DraftRules.For(ArenaMode.Classic).IsLegendary(id)),
                "full-draft witness survives the chest acknowledgement and reload");
        }
        TamperedFeats(root, path);
        // A retired Classic run pays the same way, and the save reloads with the run intact mid-draft.
        string retire = Path.Combine(root, "classic-retire.xml");
        using (var profile = new LocalProfile(retire)) {
            Fund(profile);
            var service = new ArenaService(profile, () => true, ArenaMode.Classic);
            if (!ArenaService.ClassicArenaAvailable) return;
            Ok(service.Begin("classic-retire")); Ok(service.Choose(0, 1));
            Ok(service.Choose(1, 0));
            string copy = retire + "-copy.xml"; File.Copy(retire, copy, true);
            using (new LocalProfile(copy)) { }
            int classicPacks = Packs(profile, FairPackRules.Classic);
            var view = service.Retire(); Ok(view);
            Check(profile.GetArenaRun(ArenaMode.Classic).Phase == ArenaPhase.RewardPending && profile.GetArenaRun(ArenaMode.Classic).Retired
                && profile.GetArenaRun(ArenaMode.Classic).Reward.PackTypes.All(pack => pack == FairPackRules.Classic)
                && Packs(profile, FairPackRules.Classic) > classicPacks, "a retired Classic run pays Classic packs");
        }
    }

    private static void TamperedFeats(string root, string path)
    {
        string copy = Path.Combine(root, "classic-feat-tamper.xml");
        foreach (var (id, field, value) in new[] {
            (Flawless, "ArenaLosses", "1"), (Wind, "ArenaWins", "11"),
            (OldSchool, "ArenaWins", "8"), (Wind, "ArenaMode", "Legacy"),
            (Wind, "ArenaWins", "13"), (Flawless, "ArenaLosses", "4"),
            (OldSchool, "Conceded", "true"), (Wind, "DebugScenario", "true")
        }) {
            var xml = XDocument.Load(path);
            xml.Descendants("LocalMatchRecord").Single(row => row.Descendants("AchievementId").Any(grant => grant.Value == id))
                .SetElementValue(field, value);
            xml.Save(copy);
            Reject(() => { using var profile = new LocalProfile(copy); }, id + " with " + field + "=" + value);
        }
        var forged = XDocument.Load(path);
        var cards = forged.Descendants("LocalAchievementUnlock").Single(row => (string)row.Element("Id") == OldSchool)
            .Element("Witness").Element("BaseCardIds");
        cards.ReplaceNodes(new XElement("string", LocalDecks.ClassicLedger.Value.Values.First(card => card.Rarity == Rarity.LEGENDARY).Id));
        forged.Save(copy);
        Reject(() => { using var profile = new LocalProfile(copy); }, "Classic Legendary in Old School witness");
    }

#if SOLOSTONE_PROGRESSION_TESTS
    private static void ResumePortraitReward(string root)
    {
        string path = Path.Combine(root, "classic-portrait-reward.xml");
        string regularId, classicId;
        using (var profile = new LocalProfile(path)) {
            Fund(profile);
            var regular = new ArenaService(profile, () => true);
            var classic = new ArenaService(profile, () => true, ArenaMode.Classic);
            Ok(regular.Begin("classic-resume-regular"));
            Ok(classic.Begin("classic-resume-classic"));
            regularId = regular.View().RunId;
            var draft = DraftWithoutLegendary(profile, classic, goldenOpening: true);
            classicId = draft.RunId;
            string goldenId = draft.Deck[0];
            Check(draft.DeckPremiums[0] == 1, "Classic pick freezes the Golden printing");
            var loss = Play(profile, "Lost");
            Check(loss.AchievementContext.MainDeck.Any(row => row.BaseCardId == goldenId && row.Premium == 1),
                "Classic launch freezes Golden in the match deck entries");
            Ok(classic.DisablePremiums());
            Check(profile.GetArenaRun(ArenaMode.Classic).DeckPremiums[0] == 1 && classic.View().DeckPremiums.All(premium => premium == 0)
                && !profile.ArenaRun.PremiumsDisabled, "Classic opt-out hides Golden while preserving picks and the Regular slot");
            for (int wins = 1; wins <= 12; wins++) {
                var match = Play(profile, "Won", acknowledge: wins < 12);
                Check(match.AchievementContext.MainDeck.All(row => row.Premium == 0), "Classic launch respects the run's premium opt-out");
                if (wins == 7) Check(profile.AcknowledgeAchievementToast(match.Id, OldSchool), "earlier feat toast acknowledged");
            }
        }
        using (var profile = new LocalProfile(path)) {
            var service = new ArenaService(profile, () => true, profile.ArenaModeOnStartup);
            var match = profile.PendingRewardPresentation;
            Check(service.Mode == ArenaMode.Classic && service.View().RunId == classicId && profile.ArenaRun.RunId == regularId,
                "startup binds the Classic reward's run with Regular still occupied");
            var grant = profile.NextAchievementToast(match.Id);
            Check(match.ArenaWins == 12 && match.ArenaLosses == 1 && match.AchievementGrants.Single().AchievementId == Wind
                && grant.AchievementId == Wind && profile.OwnedHeroSkins.Contains("HERO_02bu"),
                "12–1 grants only Like the Wind and owns Al'Akir");
            var summary = LocalRewardPresentation.Summary(match);
            Check(summary.Items.Count == 0 && summary.Body.Contains("Al'Akir")
                && LocalAchievementPresentation.ToastCaption(grant) == "Like the Wind — Al'Akir", "portrait-only toast names Al'Akir with zero boxes");
            Check(profile.AcknowledgeAchievementToast(match.Id, Wind), "portrait toast acknowledged");
            var receipt = LocalResultsReceipt.FromHistory(profile.History, match);
            var flow = new LocalResultsFlow();
            int token = flow.Begin(receipt, inHub: true);
            Check(flow.EnterBoxes(match.Id, token, false) && flow.EnterBoxes(match.Id, token, false)
                && flow.Complete(match.Id, token, LocalResultsPhase.Boxes) && flow.CanAcknowledge, "Al'Akir result ready for acknowledgement");
            int failures = 0, routes = 0;
            bool Acknowledge() => LocalRewardRoute.TryAcknowledgeAndRoute(flow, match.Id, () => profile.AcknowledgeRewardPresentation(match.Id),
                error => { Check(error is IOException, "retry receives the save error"); failures++; }, mode => {
                    Check(mode == ArenaMode.Classic && profile.PendingRewardPresentation == null
                        && profile.GetArenaRun(mode.Value).RunId == classicId, "acknowledged receipt returns to Classic DRAFT");
                    routes++;
                });
            byte[] before = File.ReadAllBytes(path);
            profile.CommitFailure = point => { if (point == "replace") throw new IOException("Classic Arena ack retry"); };
            try {
                Check(Acknowledge() && failures == 1 && routes == 0 && flow.CanAcknowledge
                    && profile.ArenaModeOnStartup == ArenaMode.Classic && before.SequenceEqual(File.ReadAllBytes(path)), "failed ack preserves Classic receipt and skips routing");
            } finally { profile.CommitFailure = null; }
            Check(Acknowledge() && !Acknowledge() && routes == 1 && profile.ArenaModeOnStartup == ArenaMode.Regular
                && profile.ArenaRun.RunId == regularId && service.View().Phase == ArenaPhase.RewardPending, "retry routes once and keeps both runs intact");
        }
    }
#endif

    private static void Reject(Action action, string message)
    {
        try { action(); } catch (Exception error) when (error is InvalidOperationException || error is ArgumentException) { return; }
        throw new Exception("ClassicArena accepted " + message);
    }

    internal static void RunAll(string root)
    {
        Table(); Run(root);
#if SOLOSTONE_PROGRESSION_TESTS
        if (ArenaService.ClassicArenaAvailable) ResumePortraitReward(root);
#endif
        Console.WriteLine("PASS ClassicArena: rules table, independent run, Arena settlement with Classic packs, reload and retirement");
    }
}
