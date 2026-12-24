using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class MonsterHuntHeroesProof
{
    [GroupProof("monster-hunt-wild-interactions")]
    internal static void VerifyWildInteractions()
    {
        var failures = new List<string>();
        foreach (Action proof in new Action[] { RatTrap, EaglehornBow, WeaponRoundTrip, LurkerSummon, CubeResummon, RatPack, SpiderAmbush })
        {
            try { proof(); }
            catch (Exception error) { failures.Add(proof.Method.Name + ": " + error.Message); }
        }
        Check(failures.Count == 0, string.Join("\n", failures));
    }

    private static void RatTrap()
    {
        foreach (bool full in new[] { false, true })
        {
            var game = HeroFight("GILA_400h", p1Hand: new[] { "GIL_577", "GAME_005", "GAME_005" },
                startingBoard: full ? Enumerable.Repeat("CS2_231", 7).ToArray() : new[] { "GILA_601" });
            var owner = game.Player1;
            var enemy = game.Player2;
            PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "GIL_577"));
            for (int i = 0; i < 2; i++) PlayCard(game, owner, owner.HandZone.First(c => c.Card.Id == "GAME_005"));
            Check(owner.SecretZone.Count == 1, "the hunter's own third card does not reveal Rat Trap");
            Check(game.Process(EndTurnTask.Any(owner)), "the opponent starts its turn");
            for (int i = 0; i < 3; i++)
            {
                PlayCard(game, enemy, PlayToHand(enemy, "GAME_005"));
                if (i < 2) Check(owner.SecretZone.Count == 1, "Rat Trap waits through the first two enemy cards");
            }
            Check(full ? owner.SecretZone.Count == 1 : owner.SecretZone.Count == 0 &&
                owner.BoardZone.Any(m => m.Card.Id == "GIL_577t" && m.AttackDamage == 6 && m.Health == 6),
                "Rat Trap reveals on the enemy's third card if the hunter has room");
        }
        var countered = HeroFight("GILA_400h", p1Hand: new[] { "GIL_577", "EX1_287" });
        var hunter = countered.Player1;
        PlayCard(countered, hunter, hunter.HandZone.Single(c => c.Card.Id == "GIL_577"));
        PlayCard(countered, hunter, hunter.HandZone.Single(c => c.Card.Id == "EX1_287"));
        Check(countered.Process(EndTurnTask.Any(hunter)), "the opponent starts with Counterspell and Rat Trap set");
        for (int i = 0; i < 4; i++)
        {
            PlayCard(countered, hunter.Opponent, PlayToHand(hunter.Opponent, "GAME_005"));
            if (i < 3) Check(hunter.BoardZone.IsEmpty, "a countered first Coin does not advance Rat Trap");
        }
        Check(hunter.BoardZone.Single().Card.Id == "GIL_577t", "Rat Trap reveals after three uncountered plays");
        Console.WriteLine("PASS M7 mechanic GIL_577 GIL_577t: opponent's third card, full board and countered spells");
    }

    private static void EaglehornBow()
    {
        var game = HeroFight("GILA_400h", p1Hand: new[] { "EX1_536", "GIL_577" });
        var hunter = game.Player1;
        var enemy = hunter.Opponent;
        PlayCard(game, hunter, hunter.HandZone.Single(c => c.Card.Id == "EX1_536"));
        PlayCard(game, hunter, hunter.HandZone.Single(c => c.Card.Id == "GIL_577"));
        var bow = hunter.Hero.Weapon;
        Check(bow.Durability == 2, "setting Rat Trap does not increase durability");
        Check(game.Process(EndTurnTask.Any(hunter)), "the opponent starts its turn");
        GiveMana(enemy);
        PlayCard(game, enemy, PlayToHand(enemy, "EX1_287"));
        Check(game.Process(EndTurnTask.Any(enemy)), "the hunter can trigger the opposing Secret");
        PlayCard(game, hunter, PlayToHand(hunter, "GAME_005"));
        Check(enemy.SecretZone.IsEmpty && bow.Durability == 2, "an opposing Secret does not upgrade the bow");
        Check(game.Process(HeroAttackTask.Any(hunter, enemy.Hero)) && bow.Durability == 1,
            "the hunter starts the next opposing turn with a worn bow");
        Check(game.Process(EndTurnTask.Any(hunter)), "the opponent can trigger Rat Trap on its next turn");
        for (int i = 0; i < 3; i++) PlayCard(game, enemy, PlayToHand(enemy, "GAME_005"));
        Check(hunter.SecretZone.IsEmpty && bow.Durability == 2 && bow.Damage == 1,
            "the friendly reveal adds one durability without undoing damage to the bow");
        Console.WriteLine("PASS M7 mechanic EX1_536 EX1_536e: friendly Secret reveal upgrades a worn weapon; setup and enemy reveal do not");
    }

    private static void WeaponRoundTrip()
    {
        foreach (string id in new[] { "CS2_106", "LOOT_542" })
        {
            bool kingsbane = id == "LOOT_542";
            var game = HeroFight("GILA_500h3", p1Hand: new[] { id, "CS2_074", "ICC_233" },
                p2Board: new[] { "CS2_200" });
            var owner = game.Player1;
            var enemy = game.Player2;
            PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == id));
            PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "CS2_074"));
            if (kingsbane) PlayCard(game, owner, PlayToHand(owner, "NEW1_024"));
            var weapon = owner.Hero.Weapon;
            int hit = weapon.AttackDamage;
            Check(game.Process(HeroAttackTask.Any(owner, enemy.Hero)), "the equipped weapon uses a durability point");
            int deck = owner.DeckZone.Count;
            var victim = enemy.BoardZone.Single();
            PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "ICC_233"), victim);
            Check(weapon.Zone == owner.HandZone && owner.Hero.Weapon == null && victim.Damage == hit &&
                owner.DeckZone.Count == deck, "Doomerang uses weapon damage and returns the weapon without destroying it");
            Check(weapon.Durability == weapon.Card[GameTag.DURABILITY] + (kingsbane ? 1 : 0) &&
                weapon.AttackDamage == weapon.Card.ATK + (kingsbane ? 3 : 0),
                $"Doomerang restores durability and only Kingsbane retains the permanent buff ({id}: {weapon.AttackDamage}/{weapon.Durability}, printed {weapon.Card.ATK}/{weapon.Card[GameTag.DURABILITY]}, keep={weapon[GameTag.KEEP_ENCHANTMENTS]})");
            if (!kingsbane) continue;
            PlayCard(game, owner, weapon);
            PlayCard(game, owner, PlayToHand(owner, "ICC_221"));
            PlayCard(game, owner, PlayToHand(owner, "CS2_106"));
            var shuffled = (Weapon)owner.DeckZone.Single(c => c.Card.Id == id);
            Check(shuffled.Durability == 4 && shuffled.AttackDamage == 4 && shuffled.HasLifeSteal,
                $"Kingsbane shuffles at full durability and retains both buffs exactly once ({shuffled.AttackDamage}/{shuffled.Durability})");
            Check(game.Process(EndTurnTask.Any(owner)) && !shuffled.HasLifeSteal,
                "Leeching Poison expires while Kingsbane is in the deck");
            Check(game.Process(EndTurnTask.Any(enemy)), "the weapon owner starts a new turn");
            if (shuffled.Zone == owner.DeckZone) Generic.Draw(owner, shuffled);
            PlayCard(game, owner, shuffled);
            Check(owner.Hero.Weapon.AttackDamage == 4 && owner.Hero.Weapon.Durability == 4,
                "the shuffled Kingsbane retains both buffs after being equipped");
        }
        Console.WriteLine("PASS M7 mechanic ICC_233 LOOT_542 NEW1_024 ICC_221: attack and durability across bounce and shuffle, timed Lifesteal expires in deck");
    }

    private static void LurkerSummon()
    {
        var game = HeroFight("GILA_500h3", p1Hand: new[] { "KAR_041", "CS2_029" }, p2Board: new[] { "NEW1_019", "CS2_182" });
        var owner = game.Player1;
        var enemy = game.Player2;
        var yeti = enemy.BoardZone.Last();
        yeti.Damage = 2;
        yeti.AttackDamage = 8;
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "KAR_041"), yeti);
        Check(yeti.Zone == enemy.GraveyardZone && enemy.BoardZone.Count == 1, "Lurker destroys the chosen opposing minion");
        var lurker = owner.BoardZone.Single();
        int health = owner.Hero.Health;
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "CS2_029"), lurker);
        var returned = enemy.BoardZone.Last();
        Check(returned.Card.Id == "CS2_182" && returned.Id != yeti.Id && returned.AttackDamage == 4 && returned.Health == 5 &&
            owner.BoardZone.IsEmpty && owner.Hero.Health == health - 1,
            "Lurker summons a fresh minion on the original side and fires that side's summon triggers");
        Console.WriteLine("PASS M7 mechanic KAR_041 NEW1_019: side, stats, summon timing and Knife Juggler interaction");
    }

    private static void CubeResummon()
    {
        var game = HeroFight("GILA_400h", p1Hand: new[] { "LOOT_161", "CS2_029", "CS2_029" },
            startingBoard: new[] { "CS2_182" }, p2Board: new[] { "CS2_231" });
        var owner = game.Player1;
        var yeti = owner.BoardZone.Single();
        yeti.Damage = 1;
        PlayCard(game, owner, PlayToHand(owner, "CS2_009"), yeti);
        var firstCube = owner.HandZone.Single(c => c.Card.Id == "LOOT_161");
        GiveMana(owner);
        Check(PlayOptions(firstCube).All(t => t.Target?.Controller == owner), "Cube cannot eat an opposing minion");
        PlayCard(game, owner, firstCube, yeti);
        PlayCard(game, owner, PlayToHand(owner, "LOOT_161"), (Minion)firstCube);
        Check(owner.BoardZone.Count(m => m.Card.Id == "CS2_182" && m.AttackDamage == 4 && m.Health == 5) == 2,
            "the first Cube summons two fresh copies of the buffed and damaged Yeti");
        var cube = owner.BoardZone.Single(m => m.Card.Id == "LOOT_161");
        PlayCard(game, owner, owner.HandZone.First(c => c.Card.Id == "CS2_029"), cube);
        var emptyCubes = owner.BoardZone.Where(m => m.Card.Id == "LOOT_161").ToArray();
        Check(emptyCubes.Length == 2, "the outer Cube summons two empty Cubes");
        foreach (var emptyCube in emptyCubes) emptyCube.Destroy();
        game.DeathProcessingAndAuraUpdate();
        Check(owner.BoardZone.Count == 2, "the empty Cubes do not retain the swallowed payload (" +
            string.Join(", ", owner.BoardZone.Select(m => m.Card.Id + "#" + m.Id)) + ")");
        Console.WriteLine("PASS M7 mechanic LOOT_161 LOOT_161e: fresh stats, nested Cubes and friendly target restriction");
    }

    private static void RatPack()
    {
        foreach (int attack in new[] { 0, 3, 10 })
        {
            var game = HeroFight("GILA_600h", startingBoard: new[] { "GILA_601", "CFM_316", "CS2_231" });
            var owner = game.Player1;
            var pack = owner.BoardZone.Single(m => m.Card.Id == "CFM_316");
            pack.AttackDamage = attack;
            pack.Destroy();
            game.DeathProcessingAndAuraUpdate();
            Check(owner.BoardZone.Count(m => m.Card.Id == "CFM_316t" && m.AttackDamage == 1 && m.Health == 1)
                == Math.Min(5, attack), "Rat Pack uses its current Attack across zero and scarce board slots");
        }
        Console.WriteLine("PASS M7 mechanic CFM_316 CFM_316t: current attack, zero and board capacity");
    }

    private static void SpiderAmbush()
    {
        foreach (bool full in new[] { false, true })
        {
            var game = HeroFight("GILA_500h3", p1Hand: new[] { "LOOT_026" },
                startingBoard: Enumerable.Repeat("CS2_231", full ? 6 : 0).ToArray());
            var owner = game.Player1;
            var strider = owner.HandZone.Single(c => c.Card.Id == "LOOT_026");
            PlayCard(game, owner, strider);
            var ambushes = owner.DeckZone.Where(c => c.Card.Id == "LOOT_026e").ToArray();
            Check(ambushes.Length == 3 && ambushes.All(c => c[GameTag.DISPLAYED_CREATOR] == strider.Id),
                "Strider shuffles exactly three linked traps");
            int hand = owner.HandZone.Count;
            Generic.Draw(owner, ambushes[0]);
            int remaining = owner.DeckZone.Count(c => c.Card.Id == "LOOT_026e");
            Check(owner.HandZone.Count == hand + 1 && owner.HandZone.All(c => c.Card.Id != "LOOT_026e") &&
                owner.BoardZone.Count(c => c.Card.Id == "LOOT_026t") == (full ? 0 : 3 - remaining),
                "a drawn Ambush summons only with space and replaces its draw");
        }
        Console.WriteLine("PASS M7 mechanic LOOT_026 LOOT_026e LOOT_026t: topdeck effect, replacement draw and full board");
    }
}
