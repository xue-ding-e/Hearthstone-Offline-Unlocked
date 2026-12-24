using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;

internal static partial class MonsterHuntHeroesProof
{
    [GroupProof("monster-hunt-wild-deck-copies")]
    internal static void VerifyWildDeckCopies()
    {
        var failures = new List<string>();
        foreach (Action proof in new Action[] { BalefulBanker, DireFrenzy, DeadMansHand, ArchbishopBenedictus, Malorne, DirehornHatchling, EliseTrailblazer })
        {
            try { proof(); }
            catch (Exception error) { failures.Add(proof.Method.Name + ": " + error); }
        }
        Check(failures.Count == 0, string.Join("\n", failures));
    }

    private static void BalefulBanker()
    {
        var game = HeroFight("GILA_600h", p1Hand: new[] { "GIL_815" }, startingBoard: new[] { "GILA_601", "CS2_182" },
            p2Board: new[] { "CS2_182" });
        var owner = game.Player1;
        var target = owner.BoardZone.Last();
        target.AttackDamage = 8;
        target.Damage = 2;
        var deck = owner.DeckZone.ToArray();
        var banker = owner.HandZone.Single(c => c.Card.Id == "GIL_815");
        GiveMana(owner);
        Check(PlayOptions(banker).Select(o => o.Target?.Id).Distinct().SequenceEqual(new int?[] { target.Id }),
            "Banker can target only the interactable friendly minion");
        PlayCard(game, owner, banker, target);
        var copy = (Minion)owner.DeckZone.Except(deck).Single();
        Check(copy.Card.Id == target.Card.Id && copy.Id != target.Id && copy.AttackDamage == 4 && copy.Health == 5 &&
            target.AttackDamage == 8 && target.Health == 3 && target.Zone == owner.BoardZone,
            "Banker shuffles a fresh copy without changing the played actor");
        Console.WriteLine("PASS M7 mechanic GIL_815: friendly target restriction, fresh deck copy and unchanged source");
    }

    private static void DireFrenzy()
    {
        var game = HeroFight("GILA_400h", p1Hand: new[] { "GIL_828", "CS2_009" },
            startingBoard: new[] { "CS2_171", "CS2_182" }, p2Board: new[] { "CS2_171" });
        var owner = game.Player1;
        var boar = owner.BoardZone.First();
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "CS2_009"), boar);
        boar.Damage = 1;
        var frenzy = owner.HandZone.Single(c => c.Card.Id == "GIL_828");
        Check(PlayOptions(frenzy).Select(t => t.Target.Id).ToHashSet().SetEquals(new[] { boar.Id, owner.Opponent.BoardZone.Single().Id }),
            "Frenzy can target a Beast on either side and excludes the Yeti");
        PlayCard(game, owner, frenzy, boar);
        var copies = owner.DeckZone.OfType<Minion>().Where(m => m.Card.Id == "CS2_171").ToArray();
        Check(boar.AttackDamage == 6 && boar.Health == 5 && copies.Length == 3 && copies.All(m => m.AttackDamage == 4 && m.Health == 4 &&
            m.AppliedEnchantments.Single().Card.Id == "GIL_828e"), "only Frenzy's +3/+3 is applied to the three fresh copies");
        var drawn = (Minion)Generic.Draw(owner, copies[0]);
        Check(drawn.Zone == owner.HandZone && drawn.AttackDamage == 4 && drawn.Health == 4, "the Frenzy buff persists through a draw");
        Console.WriteLine("PASS M7 mechanic GIL_828 GIL_828e: Beast targeting, exactly three fresh buffed copies, modifier survives draw");
    }

    private static void DeadMansHand()
    {
        var game = HeroFight("GILA_600h", p1Hand: new[] { "ICC_091", "ICC_091", "CS2_029", "CS2_106" });
        var owner = game.Player1;
        var played = owner.HandZone.First(c => c.Card.Id == "ICC_091");
        var remaining = owner.HandZone.Where(c => c != played).ToArray();
        var originalDeck = owner.DeckZone.ToArray();
        PlayCard(game, owner, played);
        var copies = owner.DeckZone.Except(originalDeck).ToArray();
        Check(owner.HandZone.SequenceEqual(remaining) && copies.Select(c => c.Card.Id).Order().SequenceEqual(remaining.Select(c => c.Card.Id).Order()) &&
            copies.All(c => !remaining.Contains(c) && c.Id != played.Id) && copies.Count(c => c.Card.Id == "ICC_091") == 1,
            "Dead Man's Hand copies each remaining card, including a second copy of itself that is still in hand");
        Console.WriteLine("PASS M7 mechanic ICC_091: copies the remaining hand, preserves its actors, excludes the resolving spell");
    }

    private static void ArchbishopBenedictus()
    {
        var game = HeroFight("GILA_500h3", p1Hand: new[] { "ICC_215" },
            p2Deck: Enumerable.Repeat(new[] { "CS2_106", "EX1_029", "CS2_075" }, 5).SelectMany(ids => ids).ToArray());
        var owner = game.Player1;
        var original = owner.Opponent.DeckZone.ToArray();
        var ownDeck = owner.DeckZone.ToArray();
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "ICC_215"));
        var copies = owner.DeckZone.Except(ownDeck).ToArray();
        Check(owner.Opponent.DeckZone.SequenceEqual(original) && copies.Length == original.Length &&
            copies.Select(c => c.Card.Id).Order().SequenceEqual(original.Select(c => c.Card.Id).Order()) &&
            copies.All(c => c.Controller == owner && !original.Contains(c)), "Benedictus copies every opposing deck printing with new ownership and leaves that deck intact");
        Console.WriteLine("PASS M7 mechanic ICC_215: complete opposing deck copies across minion, weapon and spell identities");
    }

    private static void Malorne()
    {
        foreach (bool silenced in new[] { false, true })
        {
            var game = HeroFight("GILA_500h3", p1Hand: new[] { "GVG_035" });
            var owner = game.Player1;
            var malorne = (Minion)owner.HandZone.Single(c => c.Card.Id == "GVG_035");
            PlayCard(game, owner, malorne);
            Check(owner.DeckZone.All(c => c.Card.Id != "GVG_035"), "Malorne does not shuffle on play");
            malorne.AttackDamage = 12;
            if (silenced) malorne.Silence();
            malorne.Destroy();
            game.DeathProcessingAndAuraUpdate();
            var copy = owner.BoardZone.SingleOrDefault();
            Check(silenced ? copy == null : copy != null && copy.IsDormant && copy.Untouchable && copy.Health == 7,
                "the Deathrattle leaves Malorne Dormant, and Silence prevents it");
            if (silenced) continue;
            game = Game.LoadSnapshotWithPools(game.SaveSnapshot(), game.OfflinePools);
            owner = game.Player1;
            copy = owner.BoardZone.Single();
            Check(copy.IsDormant, "snapshot restore preserves Dormant and the death checkpoint");
            foreach (var (card, wakes) in new[] { ("CS2_231", false), ("CS2_171", false), ("CS2_120", true) })
            {
                var victim = PutOnBoard(owner, card);
                victim.Destroy();
                game.DeathProcessingAndAuraUpdate();
                Check(copy.IsDormant != wakes, "only the second friendly Beast death awakens Malorne");
            }
            Check(!copy.Untouchable && copy.AttackDamage == 9 && copy.Health == 7,
                "the awakened Malorne returns with its printed stats");
        }
        Console.WriteLine("PASS M7 mechanic GVG_035: death leaves a Dormant body, non-Beast control, two Beast deaths, and Silence");
    }

    private static void DirehornHatchling()
    {
        var game = HeroFight("GILA_600h", p1Hand: new[] { "UNG_957" });
        var owner = game.Player1;
        var hatchling = (Minion)owner.HandZone.Single(c => c.Card.Id == "UNG_957");
        PlayCard(game, owner, hatchling);
        Check(hatchling.HasTaunt && owner.DeckZone.All(c => c.Card.Id != "UNG_957t1"), "playing the Hatchling does not shuffle its child");
        hatchling.Destroy();
        game.DeathProcessingAndAuraUpdate();
        var child = (Minion)Generic.Draw(owner, owner.DeckZone.Single(c => c.Card.Id == "UNG_957t1"));
        PlayCard(game, owner, child);
        Check(child.Zone == owner.BoardZone && child.HasTaunt && child.AttackDamage == 6 && child.Health == 9 && child.Card.IsRace(Race.BEAST),
            "the exact 6/9 Taunt Beast survives shuffle, draw and play");
        Console.WriteLine("PASS M7 mechanic UNG_957 UNG_957t1: Deathrattle shuffle and playable 6/9 Taunt Beast");
    }

    private static void EliseTrailblazer()
    {
        var game = HeroFight("GILA_500h3", p1Hand: new[] { "UNG_851" });
        var owner = game.Player1;
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "UNG_851"));
        var pack = owner.DeckZone.Single(c => c.Card.Id == "UNG_851t1");
        Check(owner.Opponent.DeckZone.All(c => c.Card.Id != pack.Card.Id), "Elise adds her pack only to the owner's deck");
        Generic.Draw(owner, pack);
        var seen = owner.HandZone.ToArray();
        PlayCard(game, owner, pack);
        var generated = owner.HandZone.Except(seen).ToArray();
        Check(generated.Length == 5 && generated.All(c => c.Card.Set == CardSet.UNGORO && c.Card.Collectible),
            "the pack opens into five collectible Un'Goro cards");
        Console.WriteLine("PASS M7 mechanic UNG_851 UNG_851t1: friendly deck insertion and five eligible generated cards");
    }
}
