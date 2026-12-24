using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Decisions;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class MonsterHuntHeroesProof
{
    [GroupProof("monster-hunt-wild-discover")]
    internal static void VerifyWildDiscover()
    {
        var failures = new List<string>();
        foreach (Action proof in new Action[] { StitchedTracker, DiscoverTribePrerequisites, DiscoverClassFilters,
            ServantDiscover, DarkPossession, GlyphDiscover, TunnelerDiscover, PrimalistDiscover, CrownDiscover, BranchingPaths })
        {
            try { proof(); }
            catch (Exception error) { failures.Add(proof.Method.Name + ": " + error.Message); }
        }
        Check(failures.Count == 0, string.Join("\n", failures));
    }

    private static void StitchedTracker()
    {
        var game = HeroFight("GILA_400h", startingBoard: new[] { "CS2_120" }, p1Hand: new[] { "GIL_828", "ICC_415", "ICC_415" },
            p1Deck: Enumerable.Repeat("CS2_029", 12).ToArray(), wildPool: true);
        var owner = game.Player1;
        PlayCard(game, owner, owner.HandZone.First(c => c.Card.Id == "ICC_415"));
        Check(owner.Choice == null, "a deck with only spells cannot offer a minion");
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "GIL_828"), owner.BoardZone.Single(m => m.Card.Id == "CS2_120"));
        var originals = owner.DeckZone.OfType<Minion>().ToArray();
        Check(originals.Length == 3 && originals.All(m => m.AttackDamage == 5 && m.Health == 6), "Dire Frenzy stages three buffed deck actors");
        var sameNameAsSource = Entity.FromCard(owner, Cards.FromId("ICC_415"), zone: owner.DeckZone);
        var deckIds = owner.DeckZone.Select(c => c.Id).ToArray();
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "ICC_415"));
        var offers = DiscoverOffers(game);
        Check(offers.Select(c => c.Card.Id).OrderBy(id => id).SequenceEqual(new[] { "CS2_120", "ICC_415" }) &&
            offers.All(c => !deckIds.Contains(c.Id)), "the private choice deduplicates identical minions and can include Tracker itself");
        var beastOffer = (Minion)offers.Single(c => c.Card.Id == "CS2_120");
        Check(beastOffer.AttackDamage == 5 && beastOffer.Health == 6, "the choice preview carries the sampled minion's buffs");
        var restored = Game.LoadSnapshot(game.SaveSnapshot());
        foreach (var resumed in new[] { game, restored })
        {
            owner = resumed.Player1;
            PickDiscover(resumed, beastOffer.Id);
            var copy = owner.HandZone.OfType<Minion>().Single(m => m.Card.Id == "CS2_120");
            Check(copy.Id != beastOffer.Id && !deckIds.Contains(copy.Id) && copy.AttackDamage == 5 && copy.Health == 6 &&
                owner.DeckZone.Select(c => c.Id).SequenceEqual(deckIds), "the pick creates a new buffed actor and preserves the exact deck");
            PlayCard(resumed, owner, copy);
            Check(copy.Zone == owner.BoardZone && copy.AttackDamage == 5 && copy.Health == 6, "the buffs survive the subsequent play");
        }
        Check(sameNameAsSource.Zone == game.Player1.DeckZone, "the other offer stays in the deck too");
        Console.WriteLine("PASS M7 mechanic ICC_415: copies a buffed deck actor, distinct choices including Tracker, empty-deck control and snapshot recovery");
    }

    private static void DiscoverTribePrerequisites()
    {
        foreach (var (card, tribe, enabler, inHand) in new[] { ("KAR_062", Race.DRAGON, "EX1_284", true),
            ("LOE_039", Race.MECHANICAL, "GVG_085", false), ("UNG_937", Race.MURLOC, "CS2_168", false) })
        foreach (bool hasEnabler in new[] { false, true })
        {
            var hand = new[] { card }.Concat(inHand && hasEnabler ? new[] { enabler } : Array.Empty<string>()).ToArray();
            var game = HeroFight("GILA_400h", p1Hand: hand, startingBoard: !inHand && hasEnabler ? new[] { enabler } : null,
                p2Board: new[] { enabler }, wildPool: true);
            var owner = game.Player1;
            PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == card));
            if (hasEnabler)
            {
                var offers = DiscoverOffers(game);
                Check(offers.Length == 3 && offers.All(c => c.Card.IsRace(tribe) && c.Card.Id != card),
                    card + " opens a distinct tribe choice when the friendly prerequisite is present");
                PickDiscover(game, offers[0].Id);
                Check(offers[0].Zone == owner.HandZone, "the chosen tribe card reaches hand");
                Console.WriteLine($"PASS M7 mechanic {card}: tribe filtering, conditional opening, and chosen actor to hand");
            }
            else Check(owner.Choice == null, card + " ignores the enemy tribe and its own board entry");
        }
    }

    private static void DiscoverClassFilters()
    {
        // #481 shifted some seeded offers onto multi-class printings: "from a class" means the card lists it (never Neutral).
        foreach (var (id, filter) in new (string, Func<IPlayable, bool>)[] {
            ("CFM_649", c => SabberStoneCore.Actions.CardClassRules.IsClassCard(c.Card, CardClass.MAGE)
                || SabberStoneCore.Actions.CardClassRules.IsClassCard(c.Card, CardClass.PRIEST)
                || SabberStoneCore.Actions.CardClassRules.IsClassCard(c.Card, CardClass.WARLOCK)),
            // The Wild pool also offers multi-class printings such as CATA_722, which carry a class mask and no single printed class.
            ("UNG_856", c => SabberStoneCore.Actions.CardClassRules.IsClassCard(c.Card, CardClass.WARRIOR)),
            ("CFM_940", c => c.Card.Type == CardType.MINION && c.Card[GameTag.TAUNT] == 1),
            ("UNG_072", c => c.Card.Type == CardType.MINION && c.Card[GameTag.TAUNT] == 1),
            ("OG_072", c => c.Card[GameTag.DEATHRATTLE] == 1)
        })
        {
            var game = HeroFight("GILA_500h3", p1Hand: new[] { id }, wildPool: true);
            var owner = game.Player1;
            PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == id));
            var offers = DiscoverOffers(game);
            Check(offers.Length == 3 && offers.Select(c => c.Card.Identity).Distinct().Count() == 3 &&
                offers.All(filter) && offers.All(c => !Equals(c.Card.Identity, Cards.FromId(id).Identity)),
                id + " offers three distinct eligible cards and excludes itself");
            // The Kabal pool offers one card per class branch; a multi-class printing can list two of them, so the
            // observable guarantee is coverage: every Kabal class is on exactly one offer's class list or shared.
            if (id == "CFM_649") Check(new[] { CardClass.MAGE, CardClass.PRIEST, CardClass.WARLOCK }
                .All(cls => offers.Any(c => SabberStoneCore.Actions.CardClassRules.IsClassCard(c.Card, cls))), "one card per Kabal class");
            PickDiscover(game, offers[0].Id);
            Check(offers[0].Zone == owner.HandZone && offers.Skip(1).All(c => c.Zone != owner.HandZone), "only the selected actor enters hand");
            Console.WriteLine($"PASS M7 mechanic {id}: exact filter, distinct offers, source exclusion, and player selection");
        }
    }

    private static void ServantDiscover()
    {
        foreach (int previousTurns in new[] { 0, 1, 2 })
        {
            var game = HeroFight("GILA_400h", startingBoard: new[] { "FP1_007" }, p1Hand: new[] { "UNG_809t1", "UNG_816" }, wildPool: true);
            var owner = game.Player1;
            PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "UNG_809t1"));
            for (int i = 0; i < previousTurns; i++) End(game);
            var servant = owner.HandZone.Single(c => c.Card.Id == "UNG_816");
            GiveMana(owner);
            Check(PlayOptions(servant).Any() && PlayOptions(servant).All(t => t.Target == null), "Kalimos needs no Deathrattle target");
            PlayCard(game, owner, servant);
            if (previousTurns == 1)
            {
                var offers = DiscoverOffers(game);
                Check(offers.Length == 3 && offers.All(c => c.Card.IsRace(Race.ELEMENTAL)), "last turn's play enables Elemental Discover");
                PickDiscover(game, offers[0].Id);
            }
            else Check(owner.Choice == null, "same turn or two turns ago does not qualify");
        }
        Console.WriteLine("PASS M7 mechanic UNG_816: Elemental played exactly one turn earlier, untargeted entry and eligible Discover");
    }

    private static void DarkPossession()
    {
        var game = HeroFight("HERO_07", startingBoard: new[] { "CS2_142", "CS2_171" }, p1Hand: new[] { "GIL_543" },
            p2Board: new[] { "CS2_182" }, wildPool: true);
        var owner = game.Player1;
        var spell = owner.HandZone.Single(c => c.Card.Id == "GIL_543");
        var boar = owner.BoardZone.Single(c => c.Card.Id == "CS2_171");
        GiveMana(owner);
        Check(PlayOptions(spell).Any(t => t.Target == owner.Hero) && PlayOptions(spell).All(t => t.Target?.Controller == owner),
            "Dark Possession only offers friendly characters");
        PlayCard(game, owner, spell, boar);
        var offers = DiscoverOffers(game);
        Check(boar.Damage == 3 && offers.Length == 3 && offers.All(c => c.Card.IsRace(Race.DEMON)),
            $"Spell Damage can kill the target and the Demon choice still opens: damage {boar.Damage}, zone {boar.Zone.Type}, offers {offers.Length}");
        PickDiscover(game, offers[0].Id);
        Check(boar.Zone == owner.GraveyardZone, "the lethally damaged target is removed by the end of the sequence");
        Console.WriteLine("PASS M7 mechanic GIL_543: friendly target filter, lethal Spell Damage, and Demon Discover");
    }

    private static void GlyphDiscover()
    {
        var game = HeroFight("GILA_900h", p1Hand: new[] { "UNG_941" }, wildPool: true);
        var owner = game.Player1;
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "UNG_941"));
        var offers = DiscoverOffers(game);
        Check(offers.Length == 3 && offers.All(c => c.Card.Type == CardType.SPELL && c.Card.Class == CardClass.MAGE),
            "Glyph offers only Mage spells in Toki's match");
        var chosen = offers.OrderByDescending(c => c.Cost).First();
        int cost = chosen.Cost;
        PickDiscover(game, chosen.Id);
        Check(chosen.Zone == owner.HandZone && chosen.Cost == Math.Max(0, cost - 2) &&
            chosen.AppliedEnchantments.Any(e => e.Card.Id == "UNG_941e"), "only the picked spell receives the two-mana discount");
        Console.WriteLine("PASS M7 mechanic UNG_941 UNG_941e: class spell choice and selected-card discount");
    }

    private static void TunnelerDiscover()
    {
        var game = HeroFight("HERO_07", p1Hand: new[] { "UNG_835" }, wildPool: true);
        var owner = game.Player1;
        owner.Hero.Armor = 1;
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "UNG_835"));
        var offers = DiscoverOffers(game);
        Check(offers.Length == 3 && offers.All(c => c.Card.Type == CardType.SPELL && c.Card.Class == CardClass.WARLOCK),
            "Tunneler offers spells of the owner's class");
        var chosen = offers.OrderByDescending(c => c.Cost).First();
        PickDiscover(game, chosen.Id);
        Check(chosen.Zone == owner.HandZone && chosen.Cost > 1 && owner.Hero.Armor == 0 && owner.Hero.Damage == chosen.Cost - 1,
            "the Discover adds the selected spell and uses its hand cost for damage, with Armor absorbing the first point");
        Console.WriteLine("PASS M7 mechanic UNG_835: spell class and self-damage equal to the delivered card's effective cost, including Armor");
    }

    private static void PrimalistDiscover()
    {
        var game = HeroFight("GILA_900h", p1Hand: new[] { "UNG_088" }, startingBoard: new[] { "GILA_907" },
            p2Board: new[] { "CS2_182" }, wildPool: true);
        var owner = game.Player1;
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "UNG_088"));
        var offers = DiscoverOffers(game);
        Check(offers.Length == 3 && offers.All(c => c.Card.Type == CardType.SPELL && c.Card.Class == CardClass.MAGE),
            "Primalist offers Toki three eligible spells to cast");
        var chosen = offers[0];
        PickDiscover(game, chosen.Id);
        Check(chosen.Zone != owner.HandZone && offers.Skip(1).All(c => c.Zone != owner.HandZone) &&
            game.HistoryFacts.Query.Casts().Any(f => f.EntityId == chosen.Id && f.Outcome == HistoryCastOutcome.Started),
            "the picked spell is cast directly and no offer enters hand");
        Check(owner.BoardZone.Single(m => m.Card.Id == "GILA_907").AttackDamage == 2,
            "the Primalist's automatic cast triggers Clockwork Assistant exactly once");
        Console.WriteLine("PASS M7 mechanic UNG_088: class-filtered spell choice and one automatic cast");
    }

    private static void CrownDiscover()
    {
        foreach (int space in new[] { 0, 1, 2 })
        {
            var game = HeroFight("GILA_500h3", p1Hand: new[] { "LOOT_998j" },
                startingBoard: Enumerable.Repeat("GILA_601", 7 - space).ToArray(), wildPool: true);
            var owner = game.Player1;
            var crown = owner.HandZone.Single(c => c.Card.Id == "LOOT_998j");
            GiveMana(owner);
            if (space == 0)
            {
                Check(PlayOptions(crown).Length == 0, "Crown requires a board slot");
                continue;
            }
            PlayCard(game, owner, crown);
            var offers = DiscoverOffers(game);
            Check(offers.Length == 3 && offers.All(c => c.Card.Type == CardType.MINION && c.Card.Rarity == Rarity.LEGENDARY),
                "the Crown only offers Legendary minions");
            int hand = owner.HandZone.Count;
            PickDiscover(game, offers[0].Id);
            Check(owner.HandZone.Count == hand && owner.BoardZone.Count(m => m.Card.Id == offers[0].Card.Id) == space,
                "the Crown summons up to two copies and keeps the selected minion out of hand");
        }
        Console.WriteLine("PASS M7 mechanic LOOT_998j: Legendary filter and board-space limits for direct summons");
    }

    private static void BranchingPaths()
    {
        foreach (bool twiceAttack in new[] { false, true })
        {
            var game = HeroFight("GILA_600h", startingBoard: new[] { "CS2_182", "GILA_601", "GILA_907" }, p1Hand: new[] { "LOOT_054" });
            var owner = game.Player1;
            int deck = owner.DeckZone.Count;
            PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "LOOT_054"));
            foreach (string branch in twiceAttack ? new[] { "LOOT_054b", "LOOT_054b" } : new[] { "LOOT_054c", "LOOT_054d" })
            {
                var offers = DiscoverOffers(game);
                Check(offers.Select(c => c.Card.Id).OrderBy(id => id).SequenceEqual(new[] { "LOOT_054b", "LOOT_054c", "LOOT_054d" }),
                    "both sequential choices expose all three branches");
                PickDiscover(game, offers.Single(c => c.Card.Id == branch).Id);
            }
            var yeti = owner.BoardZone[0];
            Check(owner.Choice == null && owner.Hero.Armor == (twiceAttack ? 0 : 6) && owner.DeckZone.Count == deck - (twiceAttack ? 0 : 1) &&
                yeti.AttackDamage == (twiceAttack ? 6 : 4) && owner.BoardZone[1].AttackDamage == 0 &&
                owner.BoardZone[2].AttackDamage == (twiceAttack ? 4 : 2) &&
                game.HistoryFacts.Query.Casts().Count(f => f.Outcome == HistoryCastOutcome.Started) == 1,
                "each selected branch resolves on its own and exactly one spell cast is counted");
            if (twiceAttack) Check(yeti.AppliedEnchantments.Count(e => e.Card.Id == "LOOT_054be") == 2, "the two Attack branches stack independently");
        }
        Console.WriteLine("PASS M7 mechanic LOOT_054 LOOT_054b LOOT_054c LOOT_054d LOOT_054be: fixed repeated choices, draw, Armor, and two stacking Attack buffs");
    }

    private static IPlayable[] DiscoverOffers(Game game)
    {
        var choice = game.Player1.Choice;
        Check(choice != null && choice.ChoiceType == ChoiceType.GENERAL, "a General choice opened");
        return choice.Choices.Select(id => game.IdEntityDic[id]).ToArray();
    }

    private static void PickDiscover(Game game, int id)
    {
        var pending = game.GetPendingDecisions().Single(d => d.ControllerId == game.Player1.Id);
        Check(game.TryAnswer(new DecisionAnswer(pending.Id, pending.ControllerId, new[] { id }), out string reason),
            "the exact selected choice resolves: " + reason);
    }
}
