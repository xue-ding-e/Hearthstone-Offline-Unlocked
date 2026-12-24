using System;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Model.RandomPools;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class MonsterHuntHeroesProof
{
    [GroupProof("monster-hunt-passive-treasures")]
    internal static void VerifyPassiveTreasures()
    {
        var crowley = HeroFight("GILA_600h", startingBoard: new[] { "GILA_601", "CS2_182" },
            p1Hand: new[] { "GILA_612" }, loadout: new[] { "GILA_602", "GILA_603", "GILA_605", "GILA_805", "GILA_813" });
        var warrior = crowley.Player1;
        var cannon = warrior.BoardZone.First();
        var yeti = warrior.BoardZone.Last();
        int[] costs = warrior.HandZone.Select(card => card.Cost).ToArray();
        Check(cannon[GameTag.TAG_SCRIPT_DATA_NUM_1] == 2 && yeti.Health == 7 &&
            warrior.AppliedEnchantments.Any(e => e.Card.Id == "GILA_805e") &&
            yeti.AppliedEnchantments.Any(e => e.Card.Id == "GILA_805e2"),
            "Dragonfire Ammo and Entrenchment apply to starting board");
        UseHeroPower(crowley, warrior);
        Check(crowley.Player2.Hero.Health == 28 && yeti.AttackDamage == 5 && warrior[CannonRules.FiresThisGame] == 1,
            $"Cannon damage and Victorious Rally are applied on fire (health {crowley.Player2.Hero.Health}, attack {yeti.AttackDamage}, fires {warrior[CannonRules.FiresThisGame]})");
        Check(yeti.AppliedEnchantments.Any(e => e.Card.Id == "GILA_602e3") &&
            warrior.HandZone.Count(c => c.AppliedEnchantments?.Any(e => e.Card.Id == "GILA_603e3") == true) == 1 &&
            warrior.HandZone.Select((card, i) => costs[i] - card.Cost).Sum() == 3,
            "Tactical Reinforcements discounts one card and each fire discounts Seabreaker Goliath");
        End(crowley);
        Check(yeti.AttackDamage == 4, "Victorious Rally expires after the turn");
        Console.WriteLine("PASS M7 mechanic GILA_602e3 GILA_603e3 GILA_805e GILA_805e2: volley enchantments and Entrenchment attachment");
        var noHistory = HeroFight("GILA_600h", startingBoard: new[] { "GILA_601", "CS2_182" },
            loadout: new[] { "GILA_602", "GILA_605" }, history: false);
        UseHeroPower(noHistory, noHistory.Player1);
        Check(noHistory.Player2.Hero.Health == 28 && noHistory.Player1.BoardZone.Last().AttackDamage == 5,
            "Cannon passives still have their rules with presentation history disabled");
        End(noHistory);
        Check(noHistory.Player1.BoardZone.Last().AttackDamage == 4, "temporary attack expires without presentation history");
        var pillage = PinnedPoolFixture.Use(HeroFight("GILA_600h", p1Hand: new[] { "GILA_413" },
            loadout: new[] { "GILA_607" }, wildPool: true, seed: 1));
        PlayCard(pillage, pillage.Player1, pillage.Player1.HandZone.Single(card => card.Card.Id == "GILA_413"));
        var oldWeapon = pillage.Player1.Hero.Weapon;
        oldWeapon.Damage += oldWeapon.Durability;
        pillage.DeathProcessingAndAuraUpdate();
        Check(pillage.Player1.Hero.Weapon != null && pillage.Player1.Hero.Weapon != oldWeapon,
            "Pillage the Fallen replaces a destroyed weapon");
        Check(MatchRandomPool.For(pillage, PoolDestination.Other).All.Any(card => card.Id == pillage.Player1.Hero.Weapon.Card.Id),
            "Pillage the Fallen equips from the pinned weapon pool");

        var shaw = HeroFight("GILA_400h", p1Hand: new[] { "EX1_029" },
            loadout: new[] { "GILA_414", "GILA_415", "GILA_506", "GILA_814" });
        UseHeroPower(shaw, shaw.Player1);
        var hound = shaw.Player1.BoardZone.Single();
        Check(hound.AttackDamage == 3 && hound.AppliedEnchantments.Any(e => e.Card.Id == "GILA_414e2"),
            "Companionship buffs Bloodhounds");
        Console.WriteLine("PASS M7 mechanic GILA_414e2: Bloodhound-specific Attack enchantment");
        PlayCard(shaw, shaw.Player1, shaw.Player1.HandZone.Single(card => card.Card.Id == "EX1_029"));
        Check(shaw.Player2.Hero.Health == 28, "Lunar Signet activates a played minion's Deathrattle");
        shaw.Player1.Hero.Damage = 4;
        Check(shaw.Process(EndTurnTask.Any(shaw.Player1)), "Shaw ends turn");
        Check(shaw.Player1.Hero.Damage == 2, "First Aid Kit heals Shaw at end of turn");
        PlayCard(shaw, shaw.Player2, PlayToHand(shaw.Player2, "CS2_182"));
        Check(shaw.Player2.BoardZone.Single().Health == 4, "Caltrops hits the played enemy minion");

        var tess = HeroFight("GILA_500h3", loadout: new[] { "GILA_511", "GILA_513" });
        Check(tess.Player1.Hero.HeroPower.Cost == 1, "Cult of the Wolf discounts Scavenge");
        UseHeroPower(tess, tess.Player1);
        Check(tess.Player1.HeroPowers.Single().IsExhausted == false, "Cult of the Wolf gives a second use");
        UseHeroPower(tess, tess.Player1);
        Check(tess.Player1.Hero.HeroPower.IsExhausted, "Cult of the Wolf allows only two uses");
        var fromDeck = tess.Player1.HandZone.First(card => card.Card.Id == "CS2_182");
        var generated = Generic.DrawCard(tess.Player1, fromDeck.Card);
        tess.AuraUpdate();
        Check(generated.Cost == generated.Card.Cost - 1 && fromDeck.Cost == fromDeck.Card.Cost,
            $"Sticky Fingers discounts generated cards only (generated {generated.Cost}, deck {fromDeck.Cost})");

        var doubleTime = HeroFight("GILA_900h", p1Hand: new[] { "CS2_075", "EX1_277" }, loadout: new[] { "GILA_913" });
        PlayCard(doubleTime, doubleTime.Player1, doubleTime.Player1.HandZone.Single(card => card.Card.Id == "CS2_075"));
        Check(doubleTime.Player2.Hero.Health == 24, "Double Time copies the first spell once");
        PlayCard(doubleTime, doubleTime.Player1, doubleTime.Player1.HandZone.Single(card => card.Card.Id == "EX1_277"));
        Check(doubleTime.Player2.Hero.Health == 21, "Double Time leaves later spells alone");

        foreach (var (owner, expected) in new[] {
            (warrior, new[] { "GILA_602e2", "GILA_603e2", "GILA_605e2" }),
            (pillage.Player1, new[] { "GILA_607e2" }),
            (shaw.Player1, new[] { "GILA_414e", "GILA_415e", "GILA_506e", "GILA_814e" }),
            (tess.Player1, new[] { "GILA_511e", "GILA_513e" }),
            (doubleTime.Player1, new[] { "GILA_913e" }) })
        {
            Check(expected.All(id => owner.AppliedEnchantments.Count(e => e.Card.Id == id && e.Target == owner) == 1),
                "the verified passive effects come from one player attachment each: " + string.Join(", ", expected));
            Console.WriteLine($"PASS M7 mechanic {string.Join(" ", expected)}: one player attachment per working passive");
        }

        VerifyRewindTreasure();
        Console.WriteLine("PASS Monster Hunt passive treasures");
    }

    private static void VerifyRewindTreasure()
    {
        var game = HeroFight("GILA_900h", p1Hand: new[] { "CS2_029" }, loadout: new[] { "GILA_911", "GILA_813" });
        End(game);
        game.Player1.Hero.Damage = 18;
        PlayCard(game, game.Player1, game.Player1.HandZone.Single(card => card.Card.Id == "CS2_029"), game.Player1.Hero);
        Check(game.State == State.RUNNING && game.Turn == 1 && game.Player1.Hero.Health == 20,
            "Rewind restarts the match at full starting Health");
        Check(game.PowerHistory.Last.OfType<PowerHistoryResetGame>().Any(reset => !reset.SourceIsRewind),
            "Rewind emits an adventure reset");
        Check(RunDeckRules.RemovedPassives(game.Player1).SequenceEqual(new[] { "GILA_911" }) &&
            game.Player1.AppliedEnchantments.All(e => e.Card.Id != "GILA_911e") &&
            game.Player1.AppliedEnchantments.Any(e => e.Card.Id == "GILA_813e"),
            "Rewind removes only itself and records consumption");
        game = Game.LoadSnapshot(game.SaveSnapshot());
        Check(RunDeckRules.RemovedPassives(game.Player1).SequenceEqual(new[] { "GILA_911" }),
            "Rewind consumption survives a snapshot reload");
        game.Player1.Hero.Damage = 18;
        PlayCard(game, game.Player1, game.Player1.HandZone.Single(card => card.Card.Id == "CS2_029"), game.Player1.Hero);
        Check(game.State == State.COMPLETE, "another lethal hit finishes the restarted match");

        var concede = HeroFight("GILA_900h", loadout: new[] { "GILA_911" });
        Check(concede.Process(ConcedeTask.Any(concede.Player1)) && concede.State == State.COMPLETE &&
            RunDeckRules.RemovedPassives(concede.Player1).Count == 0, "conceding leaves Rewind unspent");
    }
}
