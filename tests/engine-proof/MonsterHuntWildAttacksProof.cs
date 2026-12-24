using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class MonsterHuntHeroesProof
{
    [GroupProof("monster-hunt-wild-attacks")]
    internal static void VerifyWildAttacks()
    {
        var failures = new List<string>();
        foreach (Action proof in new Action[] { AttackListeners, FinjaAttacks, DevilsaurAttacks, DredAttacks,
            WeaponAttacks, ImmuneWhileAttacking, GolemArmorRequirement })
        {
            try { proof(); }
            catch (Exception error) { failures.Add(proof.Method.Name + ": " + error.Message); }
        }
        Check(failures.Count == 0, string.Join("\n", failures));
    }

    private static void AttackListeners()
    {
        var game = HeroFight("GILA_400h", startingBoard: new[] { "CFM_333", "ICC_468", "CFM_781", "UNG_079" },
            p2Board: new[] { "CS2_182", "CS2_171" }, wildPool: true);
        var owner = game.Player1;
        var enemy = game.Player2;
        var knuckles = owner.BoardZone[0];
        var tiller = owner.BoardZone[1];
        var shaku = owner.BoardZone[2];
        var crusher = owner.BoardZone[3];
        var yeti = enemy.BoardZone[0];
        var boar = enemy.BoardZone[1];
        var hand = owner.HandZone.Select(c => c.Id).ToHashSet();
        foreach (var minion in owner.BoardZone) minion.IsExhausted = false;
        Check(game.Process(MinionAttackTask.Any(owner, knuckles, yeti)) && yeti.Damage == knuckles.AttackDamage &&
            enemy.Hero.Damage == knuckles.AttackDamage && owner.HandZone.Count == hand.Count,
            "Knuckles hits the defending minion and the enemy hero without triggering another friendly attacker");
        Console.WriteLine("PASS M7 mechanic CFM_333: a minion attack also damages the enemy hero by Knuckles' Attack");

        int prior = enemy.Hero.Damage;
        Check(game.Process(MinionAttackTask.Any(owner, tiller, boar)) && tiller.Zone == owner.GraveyardZone &&
            boar.Zone == enemy.GraveyardZone && enemy.Hero.Damage == prior + 2,
            "Tiller triggers before taking lethal retaliation");
        Console.WriteLine("PASS M7 mechanic ICC_468: simultaneous lethal combat preserves the pre-attack hero damage");

        Check(shaku.HasStealth && game.Process(MinionAttackTask.Any(owner, shaku, enemy.Hero)), "Shaku attacked from Stealth");
        var generated = owner.HandZone.Single(c => !hand.Contains(c.Id));
        // #481 shifted the seeded pick onto a multi-class card: "from the class" means the card lists it (never Neutral),
        // so a multi-class printing whose primary class differs still satisfies Shaku's rule.
        Check(!shaku.HasStealth && CardClassRules.IsClassCard(generated.Card, enemy.Hero.Card.Class),
            "Shaku adds one card from the opposing hero's class");
        Console.WriteLine("PASS M7 mechanic CFM_781: opposing-class generation, prior friendly attacks, and Stealth loss");

        Check(game.Process(MinionAttackTask.Any(owner, crusher, yeti)) && crusher[GameTag.FROZEN] == 1 &&
            game.Process(EndTurnTask.Any(owner)) && game.Process(EndTurnTask.Any(enemy)) && !crusher.CanAttack,
            "Frozen Crusher misses its next attack after freezing itself");
        Check(game.Process(EndTurnTask.Any(owner)) && game.Process(EndTurnTask.Any(enemy)) && crusher.CanAttack,
            "Frozen Crusher thaws after the missed attack");
        Console.WriteLine("PASS M7 mechanic UNG_079: self-freeze spans the next attack opportunity and then clears");
    }

    private static void FinjaAttacks()
    {
        foreach (int spaces in new[] { 0, 1, 2 })
        {
            var game = HeroFight("GILA_400h", startingBoard: new[] { "CFM_344" }.Concat(
                Enumerable.Repeat("GILA_601", 6 - spaces)).ToArray(), p2Board: new[] { "CS2_171" });
            var hunter = game.Player1;
            var finja = hunter.BoardZone[0];
            var recruits = new[] { "EX1_508", "EX1_507" }.Select(id => Entity.FromCard(hunter,
                Cards.FromId(id), zone: hunter.DeckZone)).ToArray();
            finja.IsExhausted = false;
            Check(game.Process(MinionAttackTask.Any(hunter, finja, game.Player2.BoardZone.Single())) &&
                game.Player2.BoardZone.IsEmpty && !finja.HasStealth, "Finja attacks and kills the minion");
            Check(recruits.Count(r => r.Zone == hunter.BoardZone) == spaces &&
                recruits.Count(r => r.Zone == hunter.DeckZone) == 2 - spaces &&
                hunter.BoardZone.Count == Game.MAX_MINIONS_ON_BOARD,
                "Finja recruits only the original Murloc actors that fit");
        }
        var control = HeroFight("GILA_400h", startingBoard: new[] { "CFM_344" }, p2Board: new[] { "CS2_182" });
        var source = control.Player1.BoardZone.Single();
        source.IsExhausted = false;
        var murloc = Entity.FromCard(control.Player1, Cards.FromId("EX1_508"), zone: control.Player1.DeckZone);
        Check(control.Process(MinionAttackTask.Any(control.Player1, source, control.Player2.BoardZone.Single())) &&
            murloc.Zone == control.Player1.DeckZone, "an attack that fails to kill does not recruit");
        Console.WriteLine("PASS M7 mechanic CFM_344: lethal and nonlethal attacks, exact deck actors, and three board capacities");
    }

    private static void DevilsaurAttacks()
    {
        var game = HeroFight("GILA_600h", p1Hand: new[] { "UNG_099" }, p2Board: new[] { "CS2_182" });
        var owner = game.Player1;
        var enemy = game.Player2;
        var devilsaur = (Minion)owner.HandZone.Single(c => c.Card.Id == "UNG_099");
        PlayCard(game, owner, devilsaur);
        Check(devilsaur.CanAttack && devilsaur.IsValidAttackTarget(enemy.BoardZone.Single()) &&
            !devilsaur.IsValidAttackTarget(enemy.Hero) && !game.Process(MinionAttackTask.Any(owner, devilsaur, enemy.Hero)),
            "played Devilsaur can attack a minion immediately but has no hero attack");
        Check(game.Process(EndTurnTask.Any(owner)) && game.Process(EndTurnTask.Any(enemy)) &&
            game.Process(MinionAttackTask.Any(owner, devilsaur, enemy.Hero)) && enemy.Hero.Damage == 7,
            "played Devilsaur can hit the enemy hero on its second turn");
        var recruited = PutOnBoard(owner, "UNG_099");
        Check(recruited.CanAttack && recruited.IsValidAttackTarget(enemy.Hero) &&
            game.Process(MinionAttackTask.Any(owner, recruited, enemy.Hero)) && enemy.Hero.Damage == 14,
            "summoned without playing, Devilsaur's Charge allows an immediate hero attack");
        Console.WriteLine("PASS M7 mechanic UNG_099: Battlecry target restriction, expiry, and immediate hero attack after a summon");
    }

    private static void DredAttacks()
    {
        var game = HeroFight("GILA_400h", startingBoard: new[] { "UNG_919" });
        var hunter = game.Player1;
        var enemy = game.Player2;
        var dred = hunter.BoardZone.Single();
        Check(game.Process(EndTurnTask.Any(hunter)), "begin the opponent's turn for Dred");
        dred[GameTag.FROZEN] = 1;
        var summon = PutOnBoard(enemy, "CS2_120");
        Check(summon.Zone == enemy.BoardZone && dred.Damage == 0, "an opposing summon does not trigger Dred");
        var yeti = (Minion)PlayToHand(enemy, "CS2_182");
        PlayCard(game, enemy, yeti);
        Check(yeti.Zone == enemy.GraveyardZone && dred.Damage == 4 && dred.NumAttacksThisTurn == 0 && dred[GameTag.FROZEN] == 1,
            "Dred's forced attack hits the played minion without spending its normal attack");
        var infiltrator = (Minion)PlayToHand(enemy, "EX1_010");
        PlayCard(game, enemy, infiltrator);
        Check(infiltrator.Zone == enemy.GraveyardZone && dred.Damage == 6,
            "Dred's forced attack hits a newly played Stealth minion through the normal targeting restriction");
        Console.WriteLine("PASS M7 mechanic UNG_919: forced combat through Freeze and Stealth, no attack spent, summon control");
    }

    private static void WeaponAttacks()
    {
        var game = HeroFight("GILA_600h", startingBoard: new[] { "CS2_171" }, p1Hand: new[] { "LOOT_380" },
            p1Deck: Enumerable.Repeat("CS2_029", 12).ToArray());
        var warrior = game.Player1;
        var enemy = game.Player2;
        var recruit = Entity.FromCard(warrior, Cards.FromId("UNG_099"), zone: warrior.DeckZone);
        var spell = Entity.FromCard(warrior, Cards.FromId("CS2_029"), zone: warrior.DeckZone);
        PlayCard(game, warrior, warrior.HandZone.Single(c => c.Card.Id == "LOOT_380"));
        var weapon = warrior.Hero.Weapon;
        weapon.Damage = weapon.Durability - 1;
        warrior.BoardZone.Single().IsExhausted = false;
        Check(game.Process(MinionAttackTask.Any(warrior, warrior.BoardZone.Single(), enemy.Hero)) &&
            recruit.Zone == warrior.DeckZone && weapon.Durability == 1, "a minion attack neither recruits nor spends durability");
        Check(game.Process(HeroAttackTask.Any(warrior, enemy.Hero)) && enemy.Hero.Damage == 4 &&
            weapon.Zone == warrior.GraveyardZone && spell.Zone == warrior.DeckZone && recruit.Zone == warrior.BoardZone &&
            recruit is Minion recruited && recruited.CanAttack && recruited.IsValidAttackTarget(enemy.Hero),
            "Woecleaver's final hero attack recruits a minion and allows a Charge minion to attack the hero");
        Console.WriteLine("PASS M7 mechanic LOOT_380: hero-only Recruit, surviving spell, Charge, and final weapon durability");

        game = HeroFight("GILA_600h", p1Hand: new[] { "KAR_028" }, p2Board: new[] { "EX1_572" });
        warrior = game.Player1;
        enemy = game.Player2;
        PlayCard(game, warrior, warrior.HandZone.Single(c => c.Card.Id == "KAR_028"));
        var yeti = enemy.BoardZone.Single();
        Check(!warrior.Hero.IsValidAttackTarget(enemy.Hero) && !game.Process(HeroAttackTask.Any(warrior, enemy.Hero)) &&
            warrior.Hero.Weapon.Durability == 4, "Fool's Bane offers no hero attack and spends no durability on rejection");
        for (int i = 1; i <= 3; i++)
            Check(game.Process(HeroAttackTask.Any(warrior, yeti)) && yeti.Damage == i * 3 &&
                warrior.Hero.Weapon.Durability == 4 - i, "Fool's Bane allows consecutive minion attacks");
        Console.WriteLine("PASS M7 mechanic KAR_028: consecutive minion attacks with hero targeting blocked");
    }

    private static void ImmuneWhileAttacking()
    {
        foreach (string id in new[] { "LOOT_222", "DS1_188" })
        {
            var game = HeroFight("GILA_400h", p1Hand: new[] { id }, p2Board: new[] { "CS2_182", "CS2_182" });
            var owner = game.Player1;
            var enemy = game.Player2;
            PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == id));
            int attack = owner.Hero.AttackDamage;
            var victim = enemy.BoardZone[0];
            var counter = enemy.BoardZone[1];
            Check(!owner.Hero.IsImmune && game.Process(HeroAttackTask.Any(owner, victim)) &&
                victim.Damage == attack && owner.Hero.Damage == 0 && !owner.Hero.IsImmune,
                "the attack protects the hero from retaliation only during combat");
            Check(game.PowerHistory.Full.OfType<PowerHistoryShowEntity>().Any(p => p.Entity.Name == "DS1_188e" &&
                p.Entity.Tags.TryGetValue(GameTag.ATTACHED, out int attached) && attached == owner.Hero.Id),
                "the temporary immunity attachment was published for the attacking hero");
            Check(game.Process(EndTurnTask.Any(owner)) && game.Process(MinionAttackTask.Any(enemy, counter, owner.Hero)) &&
                owner.Hero.Damage == counter.AttackDamage, "the opponent damages the hero normally on its own turn");
            Console.WriteLine($"PASS M7 mechanic {id} DS1_188e: damage protection and published attachment during hero attacks and no passive Immunity");
        }
    }

    private static void GolemArmorRequirement()
    {
        var game = HeroFight("GILA_600h", startingBoard: new[] { "LOOT_365" });
        var owner = game.Player1;
        var golem = owner.BoardZone.Single();
        golem.IsExhausted = false;
        foreach (int armor in new[] { 4, 5, 4 })
        {
            owner.Hero.Armor = armor;
            game.AuraUpdate();
            Check(golem.CanAttack == (armor >= 5) && golem[GameTag.CANT_ATTACK] == (armor < 5 ? 1 : 0),
                "Gemstudded Golem's attack requirement follows the live Armor threshold in both directions");
        }
        Console.WriteLine("PASS M7 mechanic LOOT_365: attack readiness updates at exactly five Armor and after losing Armor");
    }
}
