using NativeArenaBoundary;
using NativeArenaBoundary.PegasusShared;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using System.Xml.Linq;

internal static class UndergroundArenaChecks
{
    private const string SecondWind = "arena-underground-second-wind";
    private const string Deep = "arena-underground-into-the-deep";
    private const string Perfect = "arena-underground-out-of-reach";
    private static void Check(bool ok, string why) { if (!ok) throw new Exception("Underground: " + why); }
    private static ArenaView Ok(ArenaView view) { Check(view.Error == null, view.Error); return view; }
    private static void Draft(ArenaService service, string request)
    {
        var entry = Ok(service.Begin(request));
        Ok(service.Choose(0, 0));
        for (int i = 1; i <= entry.MaxSlot; i++) Ok(service.Choose(i, 0));
        Check(service.View().Phase == ArenaPhase.Ready, "draft did not finish");
    }

    private static LocalMatchRecord Play(LocalProfile profile, ArenaService service, string result, bool acknowledge = true)
    {
        var view = service.View();
        string key = ArenaRules.DeckKey(view.RunId);
        const string npc = "npc.g.0001", id = "npc-arena-0001";
        var deck = LocalDecks.ArenaDeckFor(key, view.HeroCardId, view.Deck);
        var context = profile.AchievementContextFor(deck, true, npc, 1300, "Gold",
            ArenaService.PremiumEntries(profile.FindArenaRun(view.RunId)), null, true);
        var match = profile.BeginLaunch(key, id, 11, npc, id, 1300, context, ArenaRules.Mode, _ => { });
        var done = profile.Settle(match.Id, result, 9, false);
        if (acknowledge) profile.AcknowledgeRewardPresentation(match.Id);
        return done;
    }

    internal static void Run(string root)
    {
        var path = Path.Combine(root, "underground.xml");
        string[] offers;
        string id;
        using (var profile = new LocalProfile(path)) {
            var regular = new ArenaService(profile, () => true);
            var service = new ArenaService(profile, () => true, ArenaMode.Underground);
            Check(profile.UndergroundUnlocked && service.View().UndergroundUnlocked && profile.RegularArenaLifetimeWins == 0,
                "fresh profile starts with Underground unlocked");
            NativeArena.CheckUnlockedToggle(profile, regular);
            profile.CommitChange(next => { next.GoldBalance = 299; return true; });
            Check(service.Begin("underground").Error?.Contains("300 gold") == true && profile.Gold == 299
                && service.View().Phase == ArenaPhase.None, "299 gold cannot start an Underground run");
            profile.CommitChange(next => { next.GoldBalance = 5000; return true; });
            int balance = profile.Gold;
            Draft(service, "underground");
            id = service.View().RunId;
            Check(profile.Gold == balance - 300 && service.View().MaxWins == 12 && service.View().MaxLosses == 3,
                "Underground entry costs 300 gold at zero Regular wins");
            for (int round = 0; round < 2; round++) {
                Draft(regular, "regular-" + round);
                for (int i = 0; i < (round == 0 ? 4 : 3); i++) Play(profile, regular, "Won");
                if (round == 0) {
                    Ok(regular.AcknowledgeReward(Ok(regular.Retire()).RunId));
                    Check(profile.RegularArenaLifetimeWins == 4, "lifetime wins survive retirement");
                }
            }
            Check(profile.RegularArenaLifetimeWins == 7, "lifetime wins accumulate across Regular runs");
            var rating = profile.RegularArenaRating;
            Play(profile, service, "Lost", acknowledge: false);
            Check(profile.RegularArenaRating == rating && profile.UndergroundArenaRating < 1250
                && service.View().Phase == ArenaPhase.RedraftPending && !service.StartMatch(out _), "loss requires redraft");
        }
        using (var profile = new LocalProfile(path)) {
            var service = new ArenaService(profile, () => true, profile.ArenaModeOnStartup);
            Check(service.Mode == ArenaMode.Underground && service.View().RunId == id && profile.ArenaRun.Wins == 3,
                "recovered results must return to the Underground run with Regular still in progress");
            profile.AcknowledgeRewardPresentation(profile.PendingRewardPresentation.Id);
            Check(profile.ArenaModeOnStartup == ArenaMode.Regular && service.View().Phase == ArenaPhase.RedraftPending,
                "acknowledging the recovered result keeps the selected redraft");
            var session = NativeArena.BuildSession(service.View());
            Check(session.UndergroundSession.State == ArenaSessionState.MIDRUN_REDRAFT_PENDING && !session.Session.IsActive
                && session.CurrentSeason.UndergroundRewards.Count == 13, "native redraft session");
            Ok(service.BeginRedraft());
            Ok(service.Redraft(1, 0));
            Check(service.Redraft(1, 1).Error != null, "stale choice");
            offers = Ok(service.Redraft(2, 1)).Offers.ToArray();
        }
        using (var profile = new LocalProfile(path)) {
            var service = new ArenaService(profile, () => true, ArenaMode.Underground);
            var view = service.View();
            Check(view.RunId == id && view.RedraftSlot == 3 && view.Offers.SequenceEqual(offers)
                && view.Reserve.Count == 2 && view.Deck.Count == 30 && view.DeckPremiums.All(premium => premium == 0)
                && view.ReservePremiums.All(premium => premium == 0), "reload pending choice and legacy all-Normal copies");
            var contents = NativeArena.BuildContents(view);
            Check(contents.IsUnderground && contents.RedraftSlot + 1 == 3 && contents.MaxRedraftSlot + 1 == 5
                && contents.Choices.Count == 3 && contents.DeckInfo.Cards.Sum(card => card.Count) == 30
                && contents.RedraftDeckId != contents.DeckInfo.Deck && contents.RedraftDeckInfo.Cards.Sum(card => card.Count) == 2,
                "native redraft restores the next choice and a separate reserve");
            var unchanged = profile.GetArenaRun(ArenaMode.Underground);
            unchanged.RedraftPicks[0].Offers[unchanged.RedraftPicks[0].Index] = unchanged.Deck[0];
            unchanged.Deck.Reverse();
            Check(unchanged.PlayableRedraftCard() == null, "duplicate reserve cards and reordering alone do not earn Second Wind");
            for (int loss = 1; loss <= 2; loss++) {
                if (loss == 2) {
                    Play(profile, service, "Lost");
                    Ok(service.BeginRedraft());
                }
                var picks = new List<string>(loss == 1 ? view.Reserve : Array.Empty<string>());
                for (int slot = loss == 1 ? 3 : 1; slot <= 5; slot++) {
                    var partial = service.View();
                    Check(NativeArena.BuildContents(partial).RedraftDeckInfo.Cards.Sum(card => card.Count) == slot - 1,
                        "resuming a redraft must not replay earlier discards");
                    picks.Add(partial.Offers[0]);
                    Ok(service.Redraft(slot, 0));
                }
                view = service.View();
                Check(view.Phase == ArenaPhase.Editing && view.Reserve.Count == loss * 5 && view.Deck.Count == 30,
                    "thirty plus five reserve cards per non-final loss");
                var editor = NativeArena.BuildContents(view);
                var additions = editor.RedraftDeckInfo.Cards.SelectMany(card => Enumerable.Repeat(card.DbId, card.Count));
                Check(editor.DeckInfo.Cards.Sum(card => card.Count) == 30
                    && additions.OrderBy(x => x).SequenceEqual(picks.Select(GameUtils.TranslateCardIdToDbId).OrderBy(x => x)),
                    "the native editor must open with exactly the current five picks and the last playable deck");
                var before = File.ReadAllBytes(path);
                Check(service.SaveDeck(view.Deck.Skip(1).ToList()).Error != null
                    && service.SaveDeck(Enumerable.Repeat(view.Deck[0], 30).ToList()).Error != null
                    && service.SaveDeck(view.Deck.Skip(1).Append("FORGED").ToList()).Error != null
                    && File.ReadAllBytes(path).SequenceEqual(before), "invalid edits changed the save");
                var revised = view.Deck.Skip(1).Append(picks.Last()).ToList();
                Ok(service.SaveDeck(revised));
                Check(service.View().Deck.SequenceEqual(revised) && service.View().Phase == ArenaPhase.Ready, "edited deck ready");
                var won = Play(profile, service, "Won");
                Check(won.AchievementGrants.Count == (loss == 1 ? 1 : 0), "Second Wind paid once");
                if (loss == 1)
                    Check(won.AchievementGrants.Single().AchievementId == SecondWind
                        && profile.FeatsSnapshot().Achievements.Unlocks.Single(row => row.Id == SecondWind).Witness.Identity == picks.Last(),
                        "Second Wind freezes the drafted card ID, even for an unowned print");
            }
            Play(profile, service, "Lost");
            Check(service.View().Phase == ArenaPhase.RewardPending && service.BeginRedraft().Error != null
                && profile.RegularArenaLifetimeWins == 7 && profile.ArenaRun.Wins == 3, "no third redraft or Regular change");
            Ok(service.AcknowledgeReward(id));
            Draft(service, "underground-sweep");
            for (int win = 0; win < 11; win++) Play(profile, service, "Won");
            var sweep = Play(profile, service, "Won");
            Check(sweep.AchievementGrants.Select(row => row.AchievementId).SequenceEqual(new[] { Deep, Perfect })
                && profile.OwnedHeroSkins.Contains("HERO_10cb")
                && service.View().Reward.PackTypes.Count > 1, "perfect run rewards");
        }
        using (var profile = new LocalProfile(path)) {
            Check(profile.OwnedHeroSkins.Contains("HERO_10cb") && profile.GetArenaRun(ArenaMode.Underground).Wins == 12
                && profile.ArenaRun.Wins == 3 && profile.RegularArenaLifetimeWins == 7, "independent records and rewards after restart");
            var service = new ArenaService(profile, () => true, ArenaMode.Underground);
            Ok(service.AcknowledgeReward(service.View().RunId));
        }
        using (var profile = new LocalProfile(path))
            Check(profile.FeatsSnapshot().Achievements.Unlocks.Any(row => row.Id == SecondWind) && profile.GetArenaRun(ArenaMode.Underground) == null,
                "Second Wind and finish feats survive both chest acknowledgements and reload");
        RejectTamper(path, "match wins above cap", xml =>
            xml.Descendants("LocalMatchRecord").Last().Element("ArenaWins").Value = "13");
        RejectTamper(path, "match losses above cap", xml =>
            xml.Descendants("LocalMatchRecord").Last().Element("ArenaLosses").Value = "4");
        RejectTamper(path, "Underground rating forged", xml => xml.Root.Element("UndergroundArenaRating").Value = "1700");
        RejectTamper(path, "Regular lifetime wins inconsistent with history", xml => xml.Root.Element("RegularArenaLifetimeWins").Value = "6");
        RejectTamper(path, "Second Wind witness forged after chest", xml =>
            Witness(xml, SecondWind).Element("Identity").Value = "CS2_231");
        RejectTamper(path, "Into the Deep witness value forged", xml => Witness(xml, Deep).Element("Value").Value = "11");
        RejectTamper(path, "Out of Reach witness value forged", xml => Witness(xml, Perfect).Element("Value").Value = "11");
        string transportPath = Path.Combine(root, "underground-transport.xml");
        using (var profile = new LocalProfile(transportPath)) {
            profile.CommitChange(next => { next.GoldBalance = 300; return true; });
            var early = new ArenaService(profile, () => true, ArenaMode.Underground);
            NativeArena.DraftUnderground(profile, early);
            Check(profile.Gold == 0, "native entry accepts exactly 300 gold");
        }
        using (var profile = new LocalProfile(transportPath)) {
            Check(profile.UndergroundUnlocked && profile.RegularArenaLifetimeWins == 0, "Underground run reloads at zero Regular wins");
            var early = new ArenaService(profile, () => true, ArenaMode.Underground);
            Play(profile, early, "Lost");
            NativeArena.CheckUndergroundTransport(profile, early);
        }
        CheckPremiumRedrafts(root);
        CheckRedraftNudge();
        CheckCosmeticFinish(root);
        Console.WriteLine("PASS Underground: immediate access, entry fee, lifetime wins, mode switching, restart, redrafts, edits, terminal losses and feats");
    }

    private static XElement Witness(XDocument xml, string id) => xml.Descendants("LocalAchievementUnlock")
        .Single(row => (string)row.Element("Id") == id).Element("Witness");

    private static void RejectTamper(string path, string reason, Action<XDocument> tamper)
    {
        var xml = XDocument.Load(path);
        tamper(xml);
        string copy = Path.Combine(Path.GetDirectoryName(path), Guid.NewGuid() + ".xml");
        xml.Save(copy);
        try { using var invalid = new LocalProfile(copy); }
        catch (InvalidOperationException) { return; }
        throw new Exception("Underground: loaded tampered save (" + reason + ")");
    }

    private static void CheckPremiumRedrafts(string root)
    {
        string path = Path.Combine(root, "underground-premiums.xml");
        var rules = DraftRules.For(ArenaMode.Underground);
        var packageIds = rules.LegendaryGroups.SelectMany(group => group.Cards).ToHashSet();
        var cards = rules.Pool.Where(card => card.Class == CardClass.NEUTRAL && card.Rarity == Rarity.COMMON && !packageIds.Contains(card.Id))
            .Select(card => card.Id).Take(20).ToArray();
        string gold = cards[0], signature = cards[1], diamond = cards[2], filler = cards[3];
        using (var profile = new LocalProfile(path)) {
            var service = new ArenaService(profile, () => true, ArenaMode.Underground);
            profile.CommitChange(next => {
                next.GoldBalance = 5000;
                next.PremiumCollection.AddRange(new[] { (gold, 1), (signature, 3), (diamond, 2) }
                    .Select(copy => new LocalCardCount { Id = copy.Item1, Premium = copy.Item2, Count = 1, Acquired = 1 }));
                return true;
            });
            Ok(service.Begin("premium-underground"));
            Ok(service.Choose(0, 0));
            Ok(service.Choose(1, 0));
            for (int slot = 2; slot <= rules.MaxSlot; slot++) {
                Offer(profile, slot <= 3 ? gold : filler, cards);
                Ok(service.Choose(slot, 0));
            }
            Check(service.View().DeckPremiums.Skip(4).Take(2).SequenceEqual(new[] { 1, 0 }), "same ID drafted Golden then Normal");
            Play(profile, service, "Lost");
            Ok(service.BeginRedraft());
            foreach (var (card, index) in new[] { signature, diamond, cards[4], cards[5], cards[6] }.Select((id, i) => (id, i))) {
                Offer(profile, card, cards);
                Check(service.View().OfferPremiums[0] == new[] { 3, 2, 0, 0, 0 }[index], "first redraft offer shows its frozen tier");
                Ok(service.Redraft(index + 1, 0));
            }
            var ready = service.View();
            var edited = ready.Deck.Zip(ready.DeckPremiums).ToList();
            edited[5] = (cards[4], 0);
            SaveExact(service, edited);
            Check(service.View().Reserve.Zip(service.View().ReservePremiums).Contains((gold, 0)), "discard exact Normal copy");
            edited[4] = (gold, 0);
            SaveExact(service, edited);
            Check(service.View().Reserve.Zip(service.View().ReservePremiums).Contains((gold, 1))
                && !service.View().Deck.Zip(service.View().DeckPremiums).Contains((gold, 1)), "discard exact Golden copy");
            Check(service.SaveDeck(edited.Select(copy => copy.First).ToArray(), edited.Select(copy => copy.First == gold ? 3 : copy.Second).ToArray())
                .Error != null, "reject a submitted premium the run never drafted");
            Play(profile, service, "Lost");
        }
        using (var profile = new LocalProfile(path)) {
            var service = new ArenaService(profile, () => true, ArenaMode.Underground);
            Check(service.View().Reserve.Zip(service.View().ReservePremiums).Contains((gold, 1))
                && service.View().Deck.Zip(service.View().DeckPremiums).Contains((gold, 0)), "XML preserves separate copies");
            Ok(service.BeginRedraft());
            foreach (var (card, index) in new[] { gold, signature, diamond, cards[7], cards[8] }.Select((id, i) => (id, i))) {
                Offer(profile, card, cards);
                Check(service.View().OfferPremiums[0] == 0, "discarded picks still spend their premium budget");
                Ok(service.Redraft(index + 1, 0));
            }
        }
        RejectTamper(path, "entry fee forged", xml => xml.Root.Element("UndergroundArenaRun").Element("EntryGold").Value = "150");
        RejectTamper(path, "active wins forged", xml => xml.Root.Element("UndergroundArenaRun").Element("Wins").Value = "1");
        RejectTamper(path, "active losses forged", xml => xml.Root.Element("UndergroundArenaRun").Element("Losses").Value = "1");
        RejectTamper(path, "completed redraft forged", xml => {
            var run = xml.Root.Element("UndergroundArenaRun");
            run.Element("RedraftPicks").Elements().Last().Remove();
            run.Element("DraftedPremiums").Elements().Last().Remove();
        });
        RejectTamper(path, "active premium forged", xml => {
            var run = xml.Root.Element("UndergroundArenaRun");
            run.SetElementValue("DeckPremiums", null);
            run.Add(new XElement("DeckPremiums", Enumerable.Range(0, 30).Select(i => new XElement("int", i == 0 ? 1 : 0))));
        });
        using (var profile = new LocalProfile(path)) {
            var service = new ArenaService(profile, () => true, ArenaMode.Underground);
            var view = service.View();
            var edited = view.Deck.Zip(view.DeckPremiums).ToList();
            edited[4] = (gold, 1);
            edited[5] = (signature, 3);
            edited[6] = (diamond, 2);
            SaveExact(service, edited);
            Check(service.View().Deck.Zip(service.View().DeckPremiums).SequenceEqual(edited), "second edit restores earlier discarded copies");
            Ok(service.SaveDeck(edited.Select(copy => copy.First).ToArray()));
            Check(service.View().Deck.Zip(service.View().DeckPremiums).SequenceEqual(edited), "ID-only edit selects Diamond, Signature and Golden");
        }
    }

    private static void Offer(LocalProfile profile, string wanted, string[] cards) =>
        profile.CommitChange(next => {
            next.UndergroundArenaRun.PendingOffers = new[] { wanted }.Concat(cards.Where(id => id != wanted)).Take(3).ToList();
            return true;
        });

    private static void SaveExact(ArenaService service, List<(string First, int Second)> copies) =>
        Ok(service.SaveDeck(copies.Select(copy => copy.First).ToArray(), copies.Select(copy => copy.Second).ToArray()));

    private static void CheckRedraftNudge()
    {
        var rules = DraftRules.For(ArenaMode.Underground);
        var elemental = rules.Pool.First(card => card.Class == CardClass.NEUTRAL && card.Rarity != Rarity.LEGENDARY && card.IsRace(Race.ELEMENTAL));
        var blocker = rules.Pool.First(card => card.Class == CardClass.NEUTRAL && card.Rarity != Rarity.LEGENDARY
            && !DraftRules.FitsEsho(card) && card.IsRace(Race.BEAST));
        var compatible = Cards.FromId("CORE_CS2_029");
        var testRules = DraftRules.WithPool(new[] { elemental, blocker, compatible }, DraftRules.CurrentVersion, mode: ArenaMode.Underground);
        ArenaPick Pick(string id) => new ArenaPick { Offers = new List<string> { id }, Index = 0 };
        var run = new ArenaRun {
            Mode = ArenaMode.Underground, Phase = ArenaPhase.Redrafting, Hero = "HERO_08", Losses = 2,
            Picks = new[] { Pick("TLC_110") }.Concat(Enumerable.Repeat(Pick(blocker.Id), 29)).ToList(),
            Deck = Enumerable.Repeat(compatible.Id, 29).Append("TLC_110").ToList(),
            RedraftPicks = Enumerable.Repeat(Pick(compatible.Id), 5).ToList()
        };
        int nudged = -1;
        DraftRules.NudgeTrace = slot => nudged = slot;
        try {
            var clean = testRules.RedraftOffers(run);
            Check(nudged >= 0 && DraftRules.FitsEsho(Cards.FromId(clean[nudged])),
                "discarded Beast blockers do not suppress a surviving Esho's nudge after reordering");
            nudged = -1;
            run.Deck[29] = compatible.Id;
            run.RedraftPicks.Add(Pick(blocker.Id));
            testRules.RedraftOffers(run);
            Check(nudged < 0, "discarded Legendary and historical beasts no longer steer offers");
        } finally { DraftRules.NudgeTrace = null; }

        var dkPool = rules.Pool.Where(card => card.Rarity != Rarity.LEGENDARY
            && LocalDecks.IsAllowedInDeck(card, LocalDecks.HeroClass("HERO_11"))).ToArray();
        var tripleRune = Cards.FromId("CORE_RLK_063");
        var conflicting = Cards.FromId("RLK_060");
        Check(LocalDecks.RuneCounts(new[] { tripleRune, conflicting }).Sum() > 3, "rune regression fixture");
        var legal = dkPool.Where(card => LocalDecks.RuneCounts(new[] { card }).Sum() == 0).Take(3).ToArray();
        var runeRules = DraftRules.WithPool(legal.Append(conflicting), DraftRules.CurrentVersion, mode: ArenaMode.Underground);
        run.Hero = "HERO_11";
        run.Picks = Enumerable.Repeat(Pick(legal[0].Id), 30).ToList();
        run.Deck = Enumerable.Repeat(legal[0].Id, 30).ToList();
        run.RedraftPicks = Enumerable.Repeat(Pick(tripleRune.Id), 5).ToList();
        Check(runeRules.RedraftOffers(run).ToHashSet().SetEquals(legal.Select(card => card.Id)),
            "discarded Death Knight cards still constrain redraft rune legality");
    }

    private static void CheckCosmeticFinish(string root)
    {
        string path = Path.Combine(root, "underground-cosmetic.xml");
        var options = new ProfileOptions { InfiniteGold = true };
        using (var profile = new LocalProfile(path, options)) {
            var service = new ArenaService(profile, () => true, ArenaMode.Underground);
            Draft(service, "portrait");
            Play(profile, service, "Lost");
            Ok(service.BeginRedraft());
            for (int slot = 1; slot <= 5; slot++) Ok(service.Redraft(slot, 0));
            var view = service.View();
            Ok(service.SaveDeck(view.Deck, view.DeckPremiums));
            for (int win = 1; win <= 12; win++) Play(profile, service, "Won", acknowledge: win != 12);
        }
        using var reloaded = new LocalProfile(path, options);
        var match = reloaded.PendingRewardPresentation;
        var grant = reloaded.NextAchievementToast(match.Id);
        var reward = LocalRewardPresentation.Summary(match);
        Check(match.ArenaWins == 12 && match.ArenaLosses == 1 && match.AchievementGrants.Single().AchievementId == Deep
            && reward.Items.Count == 0 && reward.Body.Contains("Il'gynoth")
            && LocalAchievementPresentation.ToastCaption(grant) == "Into the Deep — Il'gynoth",
            "12–1 names Il'gynoth on the cosmetic-only toast and skips boxes");
        Check(reloaded.AcknowledgeAchievementToast(match.Id, Deep), "cosmetic toast acknowledgement");
        var flow = new LocalResultsFlow();
        int token = flow.Begin(LocalResultsReceipt.FromHistory(reloaded.History, match), inHub: true);
        Check(flow.EnterBoxes(match.Id, token, false) && flow.EnterBoxes(match.Id, token, false)
            && flow.Complete(match.Id, token, LocalResultsPhase.Boxes)
            && flow.CanAcknowledge, "zero-box results ready to acknowledge");
        ArenaMode? routed = null;
        Check(LocalRewardRoute.TryAcknowledgeAndRoute(flow, match.Id, () => reloaded.AcknowledgeRewardPresentation(match.Id),
                error => throw error, mode => routed = mode)
            && routed == ArenaMode.Underground && reloaded.GetArenaRun(routed.Value).Phase == ArenaPhase.RewardPending,
            "cosmetic-only results route to the paid Underground chest");
    }
}
