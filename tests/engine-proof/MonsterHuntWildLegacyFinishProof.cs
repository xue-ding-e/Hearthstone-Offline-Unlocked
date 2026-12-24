using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class MonsterHuntHeroesProof
{
    [GroupProof("monster-hunt-wild-legacy-finish")]
    internal static void VerifyWildLegacyFinish()
    {
        var failures = new List<string>();
        foreach (Action proof in new Action[] { AttackReduction, SavageryDamage, NatDraws, ImpMasterHealth,
            HungryCrabAndMark, StalkerAndFieryBat, AncientOneMerge, SummonAndEquip, StampedeWindow, YoggSpellCount })
        {
            try { proof(); }
            catch (Exception error) { failures.Add(proof.Method.Name + ": " + error.Message); }
        }
        Check(failures.Count == 0, string.Join("\n", failures));
    }

    private static void AttackReduction()
    {
        var game = HeroFight("GILA_900h", startingBoard: new[] { "CS2_182" }, p2Board: new[] { "CS2_200", "GILA_601" });
        var owner = game.Player1;
        var enemy = owner.Opponent;
        var ally = owner.BoardZone.Single();
        var foe = enemy.BoardZone.Single(m => !m.Untouchable);
        PlayCard(game, owner, PlayToHand(owner, "EX1_360"), ally);
        Check(ally.AttackDamage == 1 && ally.Health == 5 && HasAttachment(ally, "EX1_360e"),
            "Humility can set an ally's Attack without changing Health");
        var aldor = PlayToHand(owner, "EX1_382");
        GiveMana(owner);
        Check(PlayOptions(aldor).Select(p => p.Target?.Id).ToHashSet().SetEquals(new int?[] { foe.Id }),
            "only the enemy Ogre is a valid Peacekeeper target");
        PlayCard(game, owner, aldor, foe);
        Check(foe.AttackDamage == 1 && foe.Health == 7 && HasAttachment(foe, "EX1_382e"),
            "Aldor applies its own one-Attack attachment");
        foe.Silence();
        ally.Silence();
        game.AuraUpdate();
        Check(foe.AttackDamage == 6 && ally.AttackDamage == 4, "Silence restores printed Attack on both sides");
        Console.WriteLine("PASS M7 mechanic EX1_360 EX1_360e EX1_382 EX1_382e: set Attack, eligible sides, exact attachments and Silence");
    }

    private static void SavageryDamage()
    {
        var game = HeroFight("GILA_900h", startingBoard: new[] { "CS2_142" }, p2Board: new[] { "CS2_200", "GILA_601" });
        var owner = game.Player1;
        var victim = owner.Opponent.BoardZone.First();
        var spell = PlayToHand(owner, "EX1_578");
        GiveMana(owner);
        Check(PlayOptions(spell).Select(p => p.Target?.Id).ToHashSet().SetEquals(new int?[] { victim.Id, owner.BoardZone.Single().Id }),
            "Savagery is legal with zero Attack, excluding both heroes and the Cannon");
        PlayCard(game, owner, spell, victim);
        Check(victim.Damage == 1, "Spell Damage alone deals one when the hero has zero Attack");
        PlayCard(game, owner, PlayToHand(owner, "CS2_106"));
        PlayCard(game, owner, PlayToHand(owner, "EX1_578"), victim);
        Check(victim.Damage == 5, "a three-Attack weapon plus Spell Damage deals four");
        Console.WriteLine("PASS M7 mechanic EX1_578: current hero Attack, zero-Attack spell scaling and legal minion targets");
    }

    private static void NatDraws()
    {
        foreach (string id in new[] { "EX1_557", "OG_338" })
        {
            var draws = new HashSet<int>();
            for (int seed = 0; seed < 16; seed++)
            {
                var game = HeroFight("GILA_900h", seed: seed);
                var owner = game.Player1;
                var enemy = owner.Opponent;
                PlayCard(game, owner, PlayToHand(owner, id));
                int theirDeck = enemy.DeckZone.Count;
                int ourDeck = owner.DeckZone.Count;
                Check(game.Process(EndTurnTask.Any(owner)) && game.Process(EndTurnTask.Any(enemy)), "cycle both players' draws");
                int affected = id == "EX1_557" ? ourDeck - owner.DeckZone.Count : theirDeck - enemy.DeckZone.Count;
                int other = id == "EX1_557" ? theirDeck - enemy.DeckZone.Count : ourDeck - owner.DeckZone.Count;
                Check(other == 1 && affected is 1 or 2, id + " adds at most one draw and targets the correct player");
                draws.Add(affected);
            }
            Check(draws.SetEquals(new[] { 1, 2 }), id + " exercises both sides of the chance");
            Console.WriteLine($"PASS M7 mechanic {id}: fixed seeds cover an extra draw or no extra draw for the correct player");
        }
    }

    private static void ImpMasterHealth()
    {
        var game = HeroFight("GILA_900h", startingBoard: Enumerable.Repeat("GILA_601", 5).ToArray());
        var owner = game.Player1;
        var enemy = owner.Opponent;
        var master = (Minion)PlayToHand(owner, "EX1_597");
        PlayCard(game, owner, master, position: 3);
        Check(game.Process(EndTurnTask.Any(owner)) && master.Damage == 1 && owner.BoardZone.IsFull &&
            owner.BoardZone[master.ZonePosition + 1].Card.Id == "EX1_598",
            "the end step wounds Imp Master and summons the Imp immediately right");
        Check(game.Process(EndTurnTask.Any(enemy)) && master.Damage == 1, "the opposing end step does nothing");
        Check(game.Process(EndTurnTask.Any(owner)) && master.Damage == 2 && owner.BoardZone.Count(m => m.Card.Id == "EX1_598") == 1,
            "a full board denies a new Imp while the damage still resolves");
        Console.WriteLine("PASS M7 mechanic EX1_597 EX1_598: end-step damage, positional summon, opposing turn and full board");
    }

    private static void HungryCrabAndMark()
    {
        var game = HeroFight("GILA_400h", startingBoard: new[] { "CS2_182" }, p2Board: new[] { "CS2_120", "GILA_601" });
        var owner = game.Player1;
        var enemy = owner.Opponent;
        var plain = (Minion)PlayToHand(owner, "NEW1_017");
        PlayCard(game, owner, plain);
        Check(!HasAttachment(plain, "NEW1_017e"), "the no-Murloc Battlecry leaves Hungry Crab unbuffed");
        var scout = (Minion)PlayToHand(owner, "CS2_168");
        PlayCard(game, owner, scout);
        var crab = (Minion)PlayToHand(owner, "NEW1_017");
        PlayCard(game, owner, crab, scout);
        Check(scout.Zone == owner.GraveyardZone && crab.AttackDamage == 3 && crab.Health == 4 && HasAttachment(crab, "NEW1_017e"),
            "Hungry Crab can eat a friendly Murloc and receives exactly +2/+2");
        int deck = owner.DeckZone.Count;
        var beast = enemy.BoardZone.First();
        var yeti = owner.BoardZone.First(m => m.Card.Id == "CS2_182");
        PlayCard(game, owner, PlayToHand(owner, "OG_048"), yeti);
        Check(yeti.AttackDamage == 6 && yeti.Health == 7 && owner.DeckZone.Count == deck, "the Mark buffs a non-Beast with no draw");
        PlayCard(game, owner, PlayToHand(owner, "OG_048"), beast);
        Check(beast.AttackDamage == 4 && beast.Health == 5 && HasAttachment(beast, "OG_048e") &&
            owner.DeckZone.Count == deck - 1, "an opposing Beast gives the caster the draw");
        Console.WriteLine("PASS M7 mechanic NEW1_017 NEW1_017e OG_048 OG_048e: friendly sacrifice, no-target control, buff and caster's Beast draw");
    }

    private static void StalkerAndFieryBat()
    {
        var game = HeroFight("GILA_400h", startingBoard: new[] { "OG_179" }, p2Board: new[] { "GILA_601" });
        var owner = game.Player1;
        var enemy = owner.Opponent;
        var old = owner.BoardZone.Single();
        var held = (Minion)PlayToHand(owner, "OG_179");
        var ordinary = (Minion)PlayToHand(owner, "CS2_182");
        PlayCard(game, owner, PlayToHand(owner, "OG_292"));
        Check(held.AttackDamage == 3 && held.Health == 2 && HasAttachment(held, "OG_292e") &&
            ordinary.AttackDamage == ordinary.Card.ATK && old.AttackDamage == old.Card.ATK,
            "Stalker buffs only the Deathrattle minion in hand");
        var health = enemy.Hero.Health;
        PlayCard(game, owner, PlayToHand(owner, "CS2_008"), old);
        Check(old.Zone == owner.GraveyardZone && enemy.Hero.Health == health - 1 && enemy.BoardZone.Single().Damage == 0,
            "Fiery Bat's Deathrattle hits the only eligible enemy, excluding the Cannon");
        Console.WriteLine("PASS M7 mechanic OG_179 OG_292 OG_292e: held Deathrattle-only buff, live board control and random enemy damage with Cannon exclusion");
    }

    private static void AncientOneMerge()
    {
        var game = HeroFight("GILA_900h", startingBoard: new[] { "OG_173", "GILA_601" }, p2Board: new[] { "OG_173" });
        var owner = game.Player1;
        var enemy = owner.Opponent;
        var lone = owner.BoardZone.First();
        Check(game.Process(EndTurnTask.Any(owner)) && game.Process(EndTurnTask.Any(enemy)) &&
            lone.Zone == owner.BoardZone && enemy.BoardZone.Single().Card.Id == "OG_173", "opposing copies cannot merge");
        var second = PlayToHand(owner, "OG_173");
        PlayCard(game, owner, second);
        Check(game.Process(EndTurnTask.Any(owner)), "merge at the owner's end of turn");
        var result = owner.BoardZone.Single(m => m.Card.Id == "OG_173a");
        Check(lone.Zone == owner.GraveyardZone && second.Zone == owner.GraveyardZone &&
            result.AttackDamage == 30 && result.Health == 30 && enemy.BoardZone.Single().Card.Id == "OG_173",
            "the two friendly Bloods merge into the exact 30/30 and leave the opposing Blood in play");
        Console.WriteLine("PASS M7 mechanic OG_173 OG_173a: both-side isolation, parent removal and exact turn-end result");
    }

    private static void SummonAndEquip()
    {
        var game = HeroFight("GILA_900h", startingBoard: Enumerable.Repeat("GILA_601", 4).ToArray(), wildPool: true);
        var owner = game.Player1;
        PlayCard(game, owner, PlayToHand(owner, "CS2_106"));
        var old = owner.Hero.Weapon;
        var malkorok = PlayToHand(owner, "OG_220");
        PlayCard(game, owner, malkorok);
        var weapon = owner.Hero.Weapon;
        // The Battlecry equips Sword of Justice before Malkorok's own after-summon trigger.
        bool justice = weapon.Card.Id == "EX1_366";
        Check(old.Zone == owner.GraveyardZone && weapon.Id != old.Id && weapon.Card.Type == CardType.WEAPON && weapon.Card.Collectible &&
            weapon.Durability == weapon.Card[GameTag.DURABILITY] - (justice ? 1 : 0) && HasAttachment(malkorok, "EX1_366e") == justice,
            "Malkorok replaces the old weapon and Sword of Justice spends one durability buffing him");
        var faceless = PlayToHand(owner, "OG_207");
        PlayCard(game, owner, faceless);
        var result = owner.BoardZone.Interactable.Single(m => m.Id != malkorok.Id && m.Id != faceless.Id);
        Check(owner.BoardZone.IsFull && result.Card.Type == CardType.MINION && result.Card.Collectible && result.Card.Cost == 3 &&
            !game.HistoryFacts.Query.Plays().Any(f => f.EntityId == result.Id), "Faceless fills the last slot with a summon at cost three");
        Console.WriteLine("PASS M7 mechanic OG_207 OG_220: fresh collectible weapon replacing the old actor and a three-cost summon that is not a play");
    }

    private static void StampedeWindow()
    {
        var game = HeroFight("GILA_400h", wildPool: true);
        var owner = game.Player1;
        var enemy = owner.Opponent;
        PlayCard(game, owner, PlayToHand(owner, "UNG_916"));
        var original = owner.HandZone.ToArray();
        UseHeroPower(game, owner);
        PlayCard(game, owner, PlayToHand(owner, "CS2_182"));
        Check(owner.HandZone.SequenceEqual(original), "summoned Beasts and played non-Beasts generate nothing");
        PlayCard(game, owner, PlayToHand(owner, "CS2_120"));
        var result = owner.HandZone.Except(original).Single();
        Check(result.Card.IsRace(Race.BEAST) && result.Card.Collectible &&
            owner.AppliedEnchantments.Any(e => e.Card.Id == "UNG_916e"), "only the friendly played Beast creates a collectible Beast");
        Check(game.Process(EndTurnTask.Any(owner)) && owner.AppliedEnchantments.All(e => e.Card.Id != "UNG_916e"),
            "the Stampede controller attachment expires at end of turn");
        PlayCard(game, enemy, PlayToHand(enemy, "CS2_120"));
        Check(game.Process(EndTurnTask.Any(enemy)), "start the next friendly turn");
        int hand = owner.HandZone.Count;
        PlayCard(game, owner, PlayToHand(owner, "CS2_120"));
        Check(owner.HandZone.Count == hand, "a Beast played on a later turn produces nothing");
        Console.WriteLine("PASS M7 mechanic UNG_916 UNG_916e: legal play and tribe filter, generated Beast and one-turn expiry");
    }

    private static void YoggSpellCount()
    {
        foreach (int previous in new[] { 0, 1, 2 })
        {
            var game = HeroFight("GILA_900h", seed: 13, wildPool: true);
            var owner = game.Player1;
            var enemy = owner.Opponent;
            Check(game.Process(EndTurnTask.Any(owner)), "begin the opposing spell turn");
            PlayCard(game, enemy, PlayToHand(enemy, "GAME_005"));
            Check(game.Process(EndTurnTask.Any(enemy)), "begin Yogg's turn");
            for (int i = 0; i < previous; i++)
                PlayCard(game, owner, PlayToHand(owner, "GAME_005"));
            var yogg = PlayToHand(owner, "OG_134");
            PlayCard(game, owner, yogg);
            var casts = game.HistoryFacts.Query.Casts().Where(f => f.ControllerId == owner.Id &&
                f.CasterKind == HistoryCastKind.Effect && f.Outcome == HistoryCastOutcome.Started).ToArray();
            Check(casts.Length == previous && casts.All(f => f.DefinitionKnown && f.CardType == CardType.SPELL),
                "Yogg counts prior caster spells only and resolves each as a named automatic spell");
        }
        Console.WriteLine("PASS M7 mechanic OG_134: zero, one and two prior friendly spells with opposing-spell control and typed automatic casts");
    }
}
