using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class MonsterHuntHeroesProof
{
    [GroupProof("monster-hunt-treasure-combat")]
    internal static void VerifyTreasureCombat()
    {
        var failures = new List<string>();
        foreach (Action proof in new Action[] { CannonTreasureVolley, BubbaAttacks, ButchAndShank,
            BlunderbussAndExorcisor, NalaaAndBeastlyBeauty, BandageAndGunner, TrapperAndSpellCounters })
        {
            try { proof(); }
            catch (Exception error) { failures.Add(proof.Method.Name + ": " + error.Message); }
        }
        Check(failures.Count == 0, string.Join("\n", failures));
    }

    private static void CannonTreasureVolley()
    {
        foreach (int filled in new[] { 0, 6 })
        {
            var reinforce = HeroFight("GILA_600h", startingBoard: Enumerable.Repeat("CS2_182", filled).ToArray(),
                p1Hand: new[] { "GILA_610" });
            var crowley = reinforce.Player1;
            PlayCard(reinforce, crowley, crowley.HandZone.Single(c => c.Card.Id == "GILA_610"));
            Check(crowley.BoardZone.Count == Math.Min(7, filled + 2) &&
                crowley.BoardZone.Count(m => m.Card.Id == "GILA_601" && m.Untouchable) == (filled == 0 ? 1 : 0),
                "Grizzled Reinforcement needs a free slot after its own summon");
        }
        Console.WriteLine("PASS M7 mechanic GILA_610: summons an untargetable Cannon if a board slot remains");

        var game = HeroFight("GILA_600h", startingBoard: new[] { "GILA_601", "GILA_601" },
            p1Hand: new[] { "GILA_611", "GILA_612", "GILA_604", "GILA_604" }, p2Board: new[] { "CS2_200" },
            loadout: new[] { "GILA_605" });
        var owner = game.Player1;
        var enemy = owner.Opponent;
        var ogre = enemy.BoardZone.Single();
        var raider = (Minion)owner.HandZone.Single(c => c.Card.Id == "GILA_611");
        var goliath = owner.HandZone.Single(c => c.Card.Id == "GILA_612");
        Check(goliath.Cost == 10 && CannonRules.CannonDamage(owner) == 2, "initial Goliath cost and Dragonfire damage");
        foreach (var powder in owner.HandZone.Where(c => c.Card.Id == "GILA_604").ToArray()) PlayCard(game, owner, powder);
        Check(CannonRules.CannonDamage(owner) == 6, "two Extra Powders stack on Dragonfire Ammo");
        PlayCard(game, owner, raider, position: 1);
        Check(game.Process(MinionAttackTask.Any(owner, raider, ogre)) && ogre.Damage == 3 && raider.Damage == 6 &&
            enemy.Hero.Damage == 12 && owner[CannonRules.FiresThisGame] == 1 && goliath.Cost == 9,
            "Raider fires both flank Cannons once and Goliath counts the volley");
        Check(game.Process(EndTurnTask.Any(owner)), "hand off to the opposing turn");
        Check(CannonRules.CannonDamage(owner) == 2, "all Extra Powder expires at end of turn");
        Check(game.Process(EndTurnTask.Any(enemy)), "begin Crowley's next turn");
        UseHeroPower(game, owner);
        Check(enemy.Hero.Damage == 16 && owner[CannonRules.FiresThisGame] == 2 && goliath.Cost == 8,
            "Fire! uses its normal damage and gives a separate Goliath discount");
        Console.WriteLine("PASS M7 mechanic GILA_604 GILA_604e2 GILA_611 GILA_612: stacking and expiry, flank shots, discount per volley");
    }

    private static void BubbaAttacks()
    {
        foreach (var (friendlySlots, preyId, houndsLeft, preyDamage) in new[] {
            (0, "CS2_200", 0, 6), (4, "CS2_200", 0, 2), (0, "CS2_168", 5, 1)
        })
        {
            var game = HeroFight("GILA_400h", startingBoard: Enumerable.Repeat("GILA_601", friendlySlots).ToArray(),
                p1Hand: new[] { "GILA_410" }, p2Board: new[] { "GILA_601", preyId });
            var owner = game.Player1;
            var enemy = owner.Opponent;
            var prey = enemy.BoardZone.Single(m => m.Card.Id == preyId);
            var bubba = owner.HandZone.Single(c => c.Card.Id == "GILA_410");
            GiveMana(owner);
            Check(PlayOptions(bubba).All(p => p.Target?.Id == prey.Id), "Bubba can select only the enemy minion");
            PlayCard(game, owner, bubba, prey, position: friendlySlots);
            Check(owner.BoardZone.Count(m => m.Card.Id == "GILA_400t") == houndsLeft && prey.Damage == preyDamage &&
                enemy.Hero.Damage == 0 && enemy.BoardZone.Single(m => m.Card.Id == "GILA_601").Damage == 0,
                "Bubba respects board capacity and stops sending hounds once the prey dies");
        }
        Console.WriteLine("PASS M7 mechanic GILA_410: six forced attacks, board cap, Cannon exclusion and early target death");
    }

    private static void ButchAndShank()
    {
        var game = HeroFight("GILA_400h", startingBoard: new[] { "CS2_171", "CS2_182", "GILA_601" },
            p1Hand: new[] { "GILA_403", "GILA_413" }, p2Board: new[] { "CS2_171" });
        var owner = game.Player1;
        KillDeathrattleSubject(game, owner.BoardZone.Single(m => m.Card.Id == "CS2_171"));
        KillDeathrattleSubject(game, owner.BoardZone.Single(m => m.Card.Id == "CS2_182"));
        KillDeathrattleSubject(game, owner.Opponent.BoardZone.Single());
        var butch = (Minion)owner.HandZone.Single(c => c.Card.Id == "GILA_403");
        int baseAttack = butch.Card.ATK, baseHealth = butch.Card.Health;
        PlayCard(game, owner, butch);
        Check(butch.AttackDamage == baseAttack + 1 && butch.Health == baseHealth + 1,
            "Butch counts only friendly Beast deaths");
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "GILA_413"));
        var shank = owner.Hero.Weapon;
        Check(shank.AttackDamage == 2, $"Shank excludes Cannon and includes Butch (weapon {shank.AttackDamage}, hero {owner.Hero.AttackDamage})");
        var boar = PlayToHand(owner, "CS2_171");
        PlayCard(game, owner, boar);
        Check(shank.AttackDamage == 3, "new friendly minion increases Shank Attack immediately");
        KillDeathrattleSubject(game, (Minion)boar);
        Check(shank.AttackDamage == 2 && butch.AttackDamage == baseAttack + 2 && butch.Health == baseHealth + 2,
            "Beast death updates both Butch and Shank");
        foreach (var restored in new[] { game.CloneExact(history: true), Game.LoadSnapshot(game.SaveSnapshot()) })
        {
            var resumed = restored.Player1;
            PlayCard(restored, resumed, PlayToHand(resumed, "CS2_171"));
            Check(resumed.Hero.Weapon.AttackDamage == 3 && resumed.Hero.AttackDamage == 3,
                "Shank applies one bonus per minion after cloning or loading a snapshot");
        }
        Check(game.Process(EndTurnTask.Any(owner)) && shank.AttackDamage == 2 && owner.Hero.AttackDamage == 0,
            "Shank keeps its own Attack on the opposing turn and gives the hero no retaliation");
        Console.WriteLine("PASS M7 mechanic GILA_403 GILA_413: friendly Beast history, dynamic weapon Attack and Cannon exclusion");
    }

    private static void BlunderbussAndExorcisor()
    {
        var cleave = HeroFight("GILA_500h3", startingBoard: new[] { "CS2_182" }, p1Hand: new[] { "GILA_500t3" },
            p2Board: new[] { "CS2_200", "CS2_200", "CS2_200", "CS2_200" });
        var owner = cleave.Player1;
        var defenders = owner.Opponent.BoardZone.ToArray();
        PlayCard(cleave, owner, owner.HandZone.Single(c => c.Card.Id == "GILA_500t3"));
        int damage = owner.Hero.AttackDamage;
        Check(damage > 0 && cleave.Process(HeroAttackTask.Any(owner, defenders[1])) &&
            defenders.Select(m => m.Damage).SequenceEqual(new[] { damage, damage, damage, 0 }) &&
            owner.Opponent.Hero.Damage == 0 && owner.BoardZone.Single().Damage == 0,
            "Blunderbuss cleaves the two immediate neighbors only");
        Console.WriteLine("PASS M7 mechanic GILA_500t3: weapon cleave stays on the defender and immediate neighbors");

        var exorcise = HeroFight("GILA_500h3", p1Hand: new[] { "GILA_508" }, p2Board: new[] { "EX1_020" });
        var hero = exorcise.Player1;
        var crusader = hero.Opponent.BoardZone.Single();
        Check(crusader.HasDivineShield, "Scarlet Crusader starts with Divine Shield");
        PlayCard(exorcise, hero, hero.HandZone.Single(c => c.Card.Id == "GILA_508"));
        Check(exorcise.Process(HeroAttackTask.Any(hero, crusader)) && crusader[GameTag.SILENCED] == 1 &&
            crusader.Zone == hero.Opponent.GraveyardZone, "the Exorcisor silences Divine Shield before combat damage");
        Console.WriteLine("PASS M7 mechanic GILA_508: removes Divine Shield before damage");
    }

    private static void NalaaAndBeastlyBeauty()
    {
        var game = HeroFight("GILA_400h", startingBoard: new[] { "GILA_826" });
        var nalaa = game.Player1.BoardZone.Single();
        Check(game.Process(EndTurnTask.Any(game.Player1)), "hand off to Nalaa's opponent");
        var mage = game.Player2;
        int health = nalaa.Health;
        foreach (var (remaining, shield) in new[] { (health, false), (health - 6, true), (health - 6, false), (0, false) })
        {
            PlayCard(game, mage, PlayToHand(mage, "CS2_029"), nalaa);
            Check(remaining == 0 ? nalaa.Zone == game.Player1.GraveyardZone :
                nalaa.Health == remaining && nalaa.HasDivineShield == shield,
                "Nalaa gains Divine Shield only when it survives actual damage");
        }
        Console.WriteLine("PASS M7 mechanic GILA_826: shield loss, survived damage and lethal damage");

        foreach (var (enemyId, face, expected) in new[] {
            ("CS2_182", false, "GILA_854t"), ("CS2_200", false, "GILA_854"), ("CS2_182", true, "GILA_854")
        })
        {
            var fight = HeroFight("GILA_400h", p1Hand: new[] { "GILA_854" }, p2Board: new[] { enemyId });
            var owner = fight.Player1;
            var beauty = (Minion)owner.HandZone.Single(c => c.Card.Id == "GILA_854");
            PlayCard(fight, owner, beauty);
            if (face)
            {
                End(fight);
            }
            ICharacter defender = face ? owner.Opponent.Hero : owner.Opponent.BoardZone.Single();
            Check(fight.Process(MinionAttackTask.Any(owner, beauty, defender)), "Beastly Beauty attacks");
            var result = (Minion)fight.IdEntityDic[beauty.Id];
            Check(result.Card.Id == expected && (expected == "GILA_854t" ? result.AttackDamage == 8 && result.Health == 8 :
                face ? result.Zone == owner.BoardZone : result.Zone == owner.GraveyardZone),
                "Beastly Beauty transforms on the same actor only after surviving an attack on a minion");
        }
        Console.WriteLine("PASS M7 mechanic GILA_854 GILA_854t: Rush transform, stable actor, lethal and face controls");
    }

    private static void BandageAndGunner()
    {
        var bandage = HeroFight("GILA_400h", startingBoard: new[] { "CS2_182", "CS2_200" },
            p1Hand: new[] { "GILA_506t" }, p2Board: new[] { "CS2_182" });
        var owner = bandage.Player1;
        var ready = owner.BoardZone[0];
        var frozen = owner.BoardZone[1];
        var enemyMinion = owner.Opponent.BoardZone.Single();
        ready.Damage = 2;
        ready.IsExhausted = false;
        ready[GameTag.NUM_TURNS_IN_PLAY] = 1;
        frozen.Damage = 3;
        frozen.IsFrozen = true;
        enemyMinion.Damage = 1;
        Check(bandage.Process(MinionAttackTask.Any(owner, ready, owner.Opponent.Hero)), "first friendly attack");
        PlayCard(bandage, owner, owner.HandZone.Single(c => c.Card.Id == "GILA_506t"));
        Check(ready.Damage == 0 && frozen.Damage == 0 && frozen.IsFrozen && enemyMinion.Damage == 1 &&
            owner.Options().Any(t => t.PlayerTaskType == PlayerTaskType.MINION_ATTACK && t.Source?.Id == ready.Id) &&
            !owner.Options().Any(t => t.PlayerTaskType == PlayerTaskType.MINION_ATTACK && t.Source?.Id == frozen.Id) &&
            bandage.Process(MinionAttackTask.Any(owner, ready, owner.Opponent.Hero)), "Bandage heals allies and restores the spent swing without thawing");
        Console.WriteLine("PASS M7 mechanic GILA_506t: friendly healing, second swing, frozen and enemy controls");

        var game = HeroFight("GILA_400h", startingBoard: new[] { "GILA_801", "CS2_182" },
            p1Hand: new[] { "CS2_182", "GAME_005" }, p2Board: new[] { "GILA_601", "CS2_200" });
        owner = game.Player1;
        var cannon = owner.Opponent.BoardZone.Single(m => m.Card.Id == "GILA_601");
        var victim = owner.Opponent.BoardZone.Single(m => m.Id != cannon.Id);
        var discounted = owner.HandZone.First(c => c.Card.Id == "CS2_182");
        discounted.Cost = 2;
        PlayCard(game, owner, discounted);
        Check(victim.Damage == 2, "Gattling Gunner uses the paid hand cost");
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "GAME_005"));
        Check(game.Process(EndTurnTask.Any(owner)), "hand off to Gunner's opponent");
        PlayCard(game, owner.Opponent, PlayToHand(owner.Opponent, "CS2_106"));
        Check(victim.Damage == 2 && cannon.Damage == 0 && owner.BoardZone.All(m => m.Damage == 0),
            "Gattling Gunner ignores enemy plays and cannot hit Cannons or allies");
        Console.WriteLine("PASS M7 mechanic GILA_801: discounted and zero-cost plays, target and controller exclusions");
    }

    private static void TrapperAndSpellCounters()
    {
        var game = HeroFight("GILA_500h3", startingBoard: new[] { "GILA_507", "GILA_907" },
            p1Hand: new[] { "EX1_610", "GILA_509", "CS2_029" });
        var owner = game.Player1;
        var hunter = owner.BoardZone.Single(m => m.Card.Id == "GILA_507");
        var clockwork = owner.BoardZone.Single(m => m.Card.Id == "GILA_907");
        var original = owner.HandZone.Single(c => c.Card.Id == "EX1_610");
        PlayCard(game, owner, original);
        Check(hunter.SpellPower == 2 && clockwork.AttackDamage == 2 && clockwork.Health == 2,
            $"a played Secret increments both spell counters (Hunter {hunter.SpellPower}, Clockwork {clockwork.AttackDamage}/{clockwork.Health})");
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "GILA_509"));
        Check(original.Zone == owner.SecretZone && owner.SecretZone.Count == 5 &&
            owner.SecretZone.Select(secret => secret.Card.Id).Distinct().Count() == 5 &&
            owner.SecretZone.All(secret => secret.Card.IsSecret && secret.Card.Class == CardClass.HUNTER &&
                secret.ActivatedTrigger != null && secret.IsExhausted),
            "Trapper fills free Secret slots with distinct Wild Hunter Secrets");
        Check(hunter.SpellPower == 2 && clockwork.AttackDamage == 2 && clockwork.Health == 2 &&
            game.HistoryFacts.Query.Casts().Count(f => f.ControllerId == owner.Id && f.Outcome == HistoryCastOutcome.Started) == 1,
            "Trapper puts Secrets on the battlefield without adding casts");
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "CS2_029"), owner.Opponent.Hero);
        Check(owner.Opponent.Hero.Damage == 10 && hunter.SpellPower == 4 &&
            clockwork.AttackDamage == 3 && clockwork.Health == 3, "a real spell still advances both counters");
        Console.WriteLine("PASS M7 mechanic GILA_507 GILA_507e GILA_509 GILA_907: distinct Secrets, no phantom casts, real spell scaling");
    }
}
