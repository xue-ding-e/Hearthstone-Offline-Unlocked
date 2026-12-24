using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using SabberStoneCore.Tasks.SimpleTasks;

internal static partial class MonsterHuntHeroesProof
{
    [GroupProof("monster-hunt-wild-combat-edges")]
    internal static void VerifyWildCombatEdges()
    {
        var failures = new List<string>();
        foreach (Action proof in new Action[] { TemporaryAttack, RushAndTurnAura, ImmuneHeroes, ElusiveMinions, DamageAndHealth, BoardSizeEffects, ForgetfulOgres })
        {
            try { proof(); }
            catch (Exception error) { failures.Add(proof.Method.Name + ": " + error.Message); }
        }
        Check(failures.Count == 0, string.Join("\n", failures));
    }

    private static void TemporaryAttack()
    {
        foreach (var (id, attachment, heroBonus, minionBonus, armor) in new[] {
            ("CS2_005", "CS2_005o", 2, 0, 2), ("EX1_570", "EX1_570e", 4, 0, 4),
            ("CS2_011", "CS2_011o", 2, 2, 0), ("CS2_046", "CS2_046e", 0, 3, 0) })
        {
            var game = HeroFight("GILA_600h", p1Hand: new[] { id }, startingBoard: new[] { "CS2_182", "GILA_601" },
                p2Board: new[] { "CS2_182" });
            var player = game.Player1;
            var yeti = player.BoardZone.First();
            var cannon = player.BoardZone.Last();
            PlayCard(game, player, player.HandZone.Single(c => c.Card.Id == id));
            Check(player.Hero.AttackDamage == heroBonus && player.Hero.Armor == armor && yeti.AttackDamage == 4 + minionBonus &&
                cannon.AttackDamage == 0 && player.Opponent.BoardZone.Single().AttackDamage == 4, id + " gives the authored temporary attack and Armor");
            Check((heroBonus == 0 || HasAttachment(player.Hero, attachment)) && (minionBonus == 0 || HasAttachment(yeti, attachment)),
                id + " applies the exact attachment on eligible actors");
            Check(game.Process(EndTurnTask.Any(player)) && player.Hero.AttackDamage == 0 && player.Hero.Armor == armor && yeti.AttackDamage == 4,
                id + " loses Attack at end of turn and keeps Armor");
        }
        Console.WriteLine("PASS M7 mechanic CS2_005 CS2_005o EX1_570 EX1_570e CS2_011 CS2_011o CS2_046 CS2_046e: exact hero and minion buffs, expiry, Armor and Cannon exclusion");
    }

    private static void RushAndTurnAura()
    {
        var game = HeroFight("GILA_600h", p1Hand: new[] { "GIL_803", "GVG_011" }, startingBoard: new[] { "UNG_928" },
            p2Board: new[] { "GILA_601", "CS2_200" });
        var player = game.Player1;
        var creeper = player.BoardZone.Single();
        var ogre = player.Opponent.BoardZone.Last();
        var commander = (Minion)player.HandZone.Single(c => c.Card.Id == "GIL_803");
        var shrinkmeister = player.HandZone.Single(c => c.Card.Id == "GVG_011");
        Check(creeper.AttackDamage == 1, "Tar Creeper starts at one attack on its owner's turn");
        PlayCard(game, player, shrinkmeister, ogre);
        Check(ogre.AttackDamage == 4 && HasAttachment(ogre, "GVG_011a"), "Shrinkmeister reduces the chosen minion by two");
        PlayCard(game, player, commander);
        Check(commander.AttackDamage == 5 && HasAttachment(commander, "GIL_803e") && AttackTargets(commander).SequenceEqual(new[] { ogre.Id }),
            "Militia Commander gains three attack for its Rush and can attack only the opposing Ogre");
        Check(game.Process(EndTurnTask.Any(player)) && ogre.AttackDamage == 6 && commander.AttackDamage == 2 && creeper.AttackDamage == 3,
            "both temporary changes expire and Tar Creeper gains two attack on the opposing turn");
        Check(game.Process(EndTurnTask.Any(player.Opponent)) && creeper.AttackDamage == 1 && AttackTargets(commander).Contains(ogre.Id),
            "Tar Creeper loses the opposing turn bonus when its turn starts");
        Console.WriteLine("PASS M7 mechanic GIL_803 GIL_803e GVG_011 GVG_011a UNG_928: Rush targets, temporary Attack changes, and turn-bound Tar Creeper aura");
    }

    private static void ImmuneHeroes()
    {
        foreach (string id in new[] { "ICC_850", "KAR_712" })
        {
            var game = HeroFight("GILA_500h3", p1Hand: new[] { id, "CS2_106" }, p2Board: new[] { "CS2_182" });
            var player = game.Player1;
            var enemy = player.Opponent;
            var ogre = enemy.BoardZone.Single();
            if (id == "KAR_712") PlayCard(game, player, player.HandZone.Single(c => c.Card.Id == "CS2_106"));
            PlayCard(game, player, player.HandZone.Single(c => c.Card.Id == id));
            int durability = player.Hero.Weapon.Durability;
            Check(player.Hero.IsImmune && !enemy.Hero.IsImmune && (id != "ICC_850" || HasAttachment(player.Hero, "ICC_850e")),
                id + " grants immunity to its own hero during the owner's turn");
            Check(game.Process(HeroAttackTask.Any(player, ogre)) && player.Hero.Damage == 0 && ogre.Damage == 3 &&
                player.Hero.Weapon.Durability == durability - 1, "hero is immune to retaliation and the weapon still spends durability");
            Check(game.Process(EndTurnTask.Any(player)) && !player.Hero.IsImmune &&
                game.Process(MinionAttackTask.Any(enemy, ogre, player.Hero)) && player.Hero.Damage == 4,
                id + " stops protecting the hero on the opponent's turn");
            Check(game.Process(EndTurnTask.Any(enemy)) && player.Hero.IsImmune == (id == "KAR_712"),
                "the Illusionist aura returns next turn and the Shadowblade attachment expires permanently");
        }
        Console.WriteLine("PASS M7 mechanic ICC_850 ICC_850e KAR_712: immune combat, spent Durability, opponent retaliation, and next-turn aura distinction");
    }

    private static void ElusiveMinions()
    {
        var game = HeroFight("GILA_900h", p1Hand: new[] { "ICC_314t7", "CS2_008", "GVG_011", "CS2_009" },
            startingBoard: new[] { "CS2_182", "GILA_601" }, p2Board: new[] { "ICC_419", "CS2_182" });
        var player = game.Player1;
        var own = player.BoardZone.First();
        var cannon = player.BoardZone.Last();
        var enemy = player.Opponent.BoardZone.Last();
        var shark = player.Opponent.BoardZone.First();
        var shell = player.HandZone.Single(c => c.Card.Id == "ICC_314t7");
        var targetedSpell = player.HandZone.Single(c => c.Card.Id == "CS2_008");
        var minionEffect = player.HandZone.Single(c => c.Card.Id == "GVG_011");
        new ReplaceHeroPower(Cards.FromId("CS2_034")).Process(game, player, player.Hero.HeroPower, null);
        PlayCard(game, player, shell);
        Check(own.AttackDamage == 6 && own.Health == 7 && HasAttachment(own, "ICC_314t7e") && !HasAttachment(cannon, "ICC_314t7e") && enemy.Health == 5,
            "Anti-Magic Shell buffs only ordinary friendly minions");
        GiveMana(player);
        var spellTargets = PlayOptions(targetedSpell).Select(option => option.Target.Id).ToHashSet();
        var powerTargets = player.Options().Where(option => option.PlayerTaskType == PlayerTaskType.HERO_POWER).Select(option => option.Target?.Id ?? 0).ToHashSet();
        var minionTargets = PlayOptions(minionEffect).Select(option => option.Target?.Id ?? 0).ToHashSet();
        Check(spellTargets.Contains(enemy.Id) && !spellTargets.Contains(shark.Id) && !spellTargets.Contains(own.Id) &&
            powerTargets.Contains(enemy.Id) && !powerTargets.Contains(shark.Id) && !powerTargets.Contains(own.Id) &&
            minionTargets.Contains(shark.Id) && minionTargets.Contains(own.Id), "Bearshark and Anti-Magic Shell stop spells but allow Battlecries");
        var mark = player.HandZone.Single(c => c.Card.Id == "CS2_009");
        PlayCard(game, player, mark, enemy);
        Check(enemy.HasTaunt && enemy.AttackDamage == 6 && enemy.Health == 7 && HasAttachment(enemy, "CS2_009e"),
            "Mark of the Wild can give an eligible opposing minion Taunt and +2/+2");
        Console.WriteLine("PASS M7 mechanic ICC_419 ICC_314t7 ICC_314t7e CS2_009 CS2_009e: spell-only protection and opposing Taunt/stat buff");
    }

    private static void DamageAndHealth()
    {
        var game = HeroFight("GILA_600h", p1Hand: new[] { "CS2_084", "EX1_603", "CS2_012", "GIL_654" },
            startingBoard: new[] { "CS2_142", "CS2_182", "GILA_601" }, p2Board: new[] { "CS2_182", "CS2_200", "GILA_601" });
        var player = game.Player1;
        var enemy = player.Opponent;
        var yeti = enemy.BoardZone.First();
        var ogre = enemy.BoardZone[1];
        var geomancer = player.BoardZone.First();
        var ally = player.BoardZone[1];
        yeti.Damage = 2;
        PlayCard(game, player, player.HandZone.Single(c => c.Card.Id == "CS2_084"), yeti);
        Check(yeti.Health == 1 && yeti.Damage == 0 && HasAttachment(yeti, "CS2_084e"), "Hunter's Mark sets the wounded minion's health to one without killing it");
        PlayCard(game, player, player.HandZone.Single(c => c.Card.Id == "EX1_603"), ogre);
        Check(ogre.Damage == 1 && ogre.AttackDamage == 8 && HasAttachment(ogre, "EX1_603e"), "Cruel Taskmaster's Battlecry deals one regardless of friendly Spell Damage");
        PlayCard(game, player, player.HandZone.Single(c => c.Card.Id == "CS2_012"), ogre);
        Check(ogre.Damage == 6 && yeti.Zone == enemy.GraveyardZone && enemy.Hero.Damage == 2 && player.Hero.Damage == 0 &&
            player.BoardZone.First().Damage == 0 && enemy.BoardZone.Last().Damage == 0,
            "Swipe applies Spell Damage to its direct and splash hits without hitting the primary target twice or hitting Cannons");
        PlayCard(game, player, player.HandZone.Single(c => c.Card.Id == "GIL_654"));
        Check(ogre.Zone == enemy.GraveyardZone && geomancer.Zone == player.GraveyardZone && ally.Damage == 2 && player.Hero.Damage == 0 && enemy.Hero.Damage == 2 &&
            player.BoardZone.Concat(enemy.BoardZone).Where(m => m.Card.Id == "GILA_601").All(m => m.Damage == 0) &&
            player.HandZone.Any(c => c.Card.Id == "GIL_654" && c[GameTag.GHOSTLY] == 1),
            "Warpath hits both sides' minions and creates an Echo copy without hitting Heroes or Cannons");
        PlayCard(game, player, player.HandZone.Single(c => c.Card.Id == "GIL_654" && c[GameTag.GHOSTLY] == 1));
        Check(ally.Damage == 3, "the next Echo sees that the previous cast killed the Spell Damage source");
        Console.WriteLine("PASS M7 mechanic CS2_084 CS2_084e EX1_603 EX1_603e CS2_012 GIL_654: wounded minion Health, spell and Battlecry damage, splash exclusion, and Echo");
    }

    private static void BoardSizeEffects()
    {
        foreach (int allies in new[] { 1, 2 })
        {
            var game = HeroFight("GILA_600h", p1Hand: new[] { "UNG_801", "LOOT_367" },
                startingBoard: new[] { "GILA_601" }.Concat(Enumerable.Repeat("CS2_182", allies)).ToArray(),
                p2Board: new[] { "GILA_601", "CS2_182", "CS2_200" });
            var player = game.Player1;
            var roc = (Minion)player.HandZone.Single(c => c.Card.Id == "UNG_801");
            PlayCard(game, player, roc);
            Check(roc.HasTaunt == (allies == 2), "Nesting Roc requires two other friendly minions and ignores the Cannon");
            PlayCard(game, player, player.HandZone.Single(c => c.Card.Id == "LOOT_367"));
            Check(player.Hero.Armor == 4, "Drywhisker Armorer counts only the two ordinary enemy minions");
        }
        foreach (var (slots, enemies, expected) in new[] { (1, 7, 1), (2, 6, 2), (5, 0, 1), (6, 4, 4) })
        {
            var game = HeroFight("GILA_600h", p1Hand: new[] { "ICC_054" },
                startingBoard: new[] { "GILA_601" }.Concat(Enumerable.Repeat("CS2_231", 6 - slots)).ToArray(),
                p2Board: Enumerable.Repeat("CS2_182", enemies).ToArray());
            var player = game.Player1;
            PlayCard(game, player, player.HandZone.Single(c => c.Card.Id == "ICC_054"));
            var scarabs = player.BoardZone.Where(m => m.Card.Id == "ICC_832t4").ToArray();
            Check(scarabs.Length == expected && scarabs.All(m => m.AttackDamage == 1 && m.Health == 5 && m.HasTaunt),
                $"Spreading Plague stops at board parity or capacity, expected {expected} Scarabs and got {scarabs.Length}");
        }
        Console.WriteLine("PASS M7 mechanic UNG_801 LOOT_367 ICC_054 ICC_832t4: board counts exclude Cannons and repeated Scarabs stop at equality or capacity");
    }

    private static void ForgetfulOgres()
    {
        foreach (string id in new[] { "GVG_065", "GVG_088" })
        {
            int misses = 0;
            int hits = 0;
            foreach (int seed in Enumerable.Range(1, 16))
            {
                var game = HeroFight("GILA_600h", startingBoard: new[] { id }, p2Board: new[] { "GILA_601", "CS2_200" }, seed: seed, wildPool: true);
                var player = game.Player1;
                var enemy = player.Opponent;
                var ogre = player.BoardZone.Single();
                var cannon = enemy.BoardZone.First();
                var target = enemy.BoardZone.Last();
                Check(ogre.HasStealth == (id == "GVG_088"), id + " enters with the appropriate Stealth state");
                Check(game.Process(MinionAttackTask.Any(player, ogre, target)), id + " attempts the chosen attack");
                Check(!ogre.HasStealth && cannon.Damage == 0, id + " loses Stealth and never hits the Cannon");
                if (enemy.Hero.Damage == ogre.Card.ATK && target.Damage == 0) misses++;
                if (enemy.Hero.Damage == 0 && target.Damage == ogre.Card.ATK) hits++;
            }
            Check(hits > 0 && misses > 0 && hits + misses == 16, id + " can hit the selected defender or redirect to the other eligible enemy");
            Console.WriteLine($"PASS M7 mechanic {id}: its own attack can redirect to a different enemy, never a Cannon, and cancels Stealth");
        }
    }
}
