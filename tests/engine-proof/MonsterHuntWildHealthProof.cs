using SabberStoneCore.Enums;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class MonsterHuntHeroesProof
{
    [GroupProof("monster-hunt-wild-health")]
    internal static void VerifyWildHealth()
    {
        var failures = new List<string>();
        foreach (Action proof in new Action[] { HealingListeners, HealingBattlecries, CalculatedArmor, ArmorSummons, DivineShieldConsumption })
        {
            try { proof(); }
            catch (Exception error) { failures.Add(proof.Method.Name + ": " + error.Message); }
        }
        Check(failures.Count == 0, string.Join("\n", failures));
    }

    private static void HealingListeners()
    {
        var game = HeroFight("GILA_900h", p1Hand: new[] { "EX1_621", "EX1_011", "CS2_117", "EX1_015" },
            startingBoard: new[] { "CS2_235", "EX1_001", "CS2_182", "GILA_601" }, p2Board: new[] { "CS2_200", "GILA_601" });
        var player = game.Player1;
        var enemy = player.Opponent;
        var lightwarden = player.BoardZone[1];
        var ally = player.BoardZone[2];
        var foe = enemy.BoardZone.First();
        ally.Damage = 2;
        foe.Damage = 5;
        player.Hero.Damage = 5;
        int deck = player.DeckZone.Count;
        PlayCard(game, player, player.HandZone.Single(c => c.Card.Id == "EX1_621"));
        Check(ally.Damage == 0 && foe.Damage == 1 && player.Hero.Damage == 5 && player.DeckZone.Count == deck - 2 &&
            lightwarden.AttackDamage == lightwarden.Card.ATK + 4 && HasAttachment(lightwarden, "EX1_001e"),
            "Circle heals both sides' wounded minions and gives each observer two genuine heal events");
        PlayCard(game, player, player.HandZone.Single(c => c.Card.Id == "EX1_011"), foe);
        Check(foe.Damage == 0 && player.DeckZone.Count == deck - 3 && lightwarden.AttackDamage == lightwarden.Card.ATK + 6,
            "Voodoo Doctor can heal an enemy minion and the observers see one heal even if less than two damage was restored");
        PlayCard(game, player, player.HandZone.Single(c => c.Card.Id == "CS2_117"), player.Hero);
        Check(player.Hero.Damage == 2 && player.DeckZone.Count == deck - 3 && lightwarden.AttackDamage == lightwarden.Card.ATK + 8,
            "Earthen Ring Farseer healing the hero triggers Lightwarden alone");
        PlayCard(game, player, player.HandZone.Single(c => c.Card.Id == "EX1_015"));
        Check(player.DeckZone.Count == deck - 4, "Novice Engineer draws a card independently of healing observers");
        Console.WriteLine("PASS M7 mechanic CS2_235 EX1_001 EX1_001e EX1_621 EX1_011 CS2_117 EX1_015: genuine bilateral minion healing, separate hero trigger and ordinary draw");
    }

    private static void HealingBattlecries()
    {
        var game = HeroFight("GILA_400h", p1Hand: new[] { "GIL_622", "GIL_835", "LOOT_291" },
            startingBoard: new[] { "GILA_601", "CS2_182" }, p2Board: new[] { "GILA_601", "CS2_200" });
        var player = game.Player1;
        var enemy = player.Opponent;
        player.Hero.Damage = 9;
        enemy.Hero.Armor = 2;
        var foe = enemy.BoardZone.Last();
        var ally = player.BoardZone.Last();
        foe.Damage = 5;
        ally.Damage = 4;
        PlayCard(game, player, player.HandZone.Single(c => c.Card.Id == "GIL_622"));
        Check(player.Hero.Damage == 6 && enemy.Hero.Armor == 0 && enemy.Hero.Damage == 1,
            "Lifedrinker heals for three during its Battlecry even when Armor absorbs most of its damage");
        PlayCard(game, player, player.HandZone.Single(c => c.Card.Id == "GIL_835"), ally);
        var echo = player.HandZone.Single(c => c.Card.Id == "GIL_835");
        Check(ally.Damage == 2 && echo[GameTag.GHOSTLY] == 1, "Squashling heals two and creates a ghostly copy");
        PlayCard(game, player, echo, player.Hero);
        Check(player.Hero.Damage == 4, "Squashling's Echo can heal a different actor");
        PlayCard(game, player, player.HandZone.Single(c => c.Card.Id == "LOOT_291"), foe);
        Check(foe.Damage == 1 && enemy.BoardZone.First().Damage == 0, "Shroom Brewer restores four Health to its eligible target");
        Console.WriteLine("PASS M7 mechanic GIL_622 GIL_835 LOOT_291: Armor absorbs damage without reducing healing, an Echo can change targets, and Brewer can heal the enemy");
    }

    private static void CalculatedArmor()
    {
        var game = HeroFight("GILA_600h", p1Hand: new[] { "UNG_108", "UNG_923", "EX1_606", "KAR_091", "OG_337" },
            startingBoard: new[] { "CS2_182", "GILA_601" }, p2Board: new[] { "GILA_601", "CS2_200", "CS2_182" }, wildPool: true);
        var player = game.Player1;
        var yeti = player.BoardZone.First();
        int deck = player.DeckZone.Count;
        PlayCard(game, player, player.HandZone.Single(c => c.Card.Id == "UNG_108"), yeti);
        Check(yeti.AttackDamage == 5 && yeti.Health == 6 && player.Hero.Armor == 5 && HasAttachment(yeti, "UNG_108e"),
            "Earthen Scales uses the minion's new Attack for Armor");
        PlayCard(game, player, player.HandZone.Single(c => c.Card.Id == "UNG_923"));
        Check(player.Hero.Armor == 10 && player.DeckZone.Count == deck, "Iron Hide grants five Armor and draws nothing");
        PlayCard(game, player, player.HandZone.Single(c => c.Card.Id == "EX1_606"));
        Check(player.Hero.Armor == 15 && player.DeckZone.Count == deck - 1, "Shield Block grants five Armor and draws one");
        PlayCard(game, player, player.HandZone.Single(c => c.Card.Id == "KAR_091"));
        Check(player.Hero.Armor == 19 && player.BoardZone.Last().Card.Cost == 4, "Ironforge Portal grants four Armor and summons a four-cost minion");
        var horror = (Minion)player.HandZone.Single(c => c.Card.Id == "OG_337");
        PlayCard(game, player, horror);
        Check(horror.Health == horror.Card.Health + 2 && horror.HasTaunt && HasAttachment(horror, "OG_337e"),
            "Cyclopian Horror's health counts opposing minions and ignores the Cannon");
        Console.WriteLine("PASS M7 mechanic UNG_108 UNG_108e UNG_923 EX1_606 KAR_091 OG_337 OG_337e: Armor arithmetic, a real draw, eligible summon, and opposing board counts");
    }

    private static void ArmorSummons()
    {
        foreach (var (armor, expected, full) in new[] { (0, 0, false), (4, 4, false), (14, 10, false), (9, 9, true) })
        {
            var game = HeroFight("GILA_600h", startingBoard: full ? new[] { "LOOT_519" }.Concat(Enumerable.Repeat("GILA_601", 6)).ToArray()
                : new[] { "LOOT_519" }, wildPool: true);
            var player = game.Player1;
            player.Hero.Armor = armor;
            int before = player.BoardZone.Count;
            Check(game.Process(EndTurnTask.Any(player)) && (full ? player.BoardZone.Count == before
                : player.BoardZone.Count == before + 1 && player.BoardZone.Last().Card.Cost == expected),
                $"Geosculptor Yip uses Armor {armor}, capped at {expected}, while respecting capacity");
        }
        Console.WriteLine("PASS M7 mechanic LOOT_519: exact Armor costs including zero, ten-cost cap, and full-board control");
    }

    private static void DivineShieldConsumption()
    {
        var game = HeroFight("GILA_600h", p1Hand: new[] { "EX1_590" }, startingBoard: new[] { "ICC_913", "GILA_601" },
            p2Board: new[] { "EX1_020", "GILA_601" });
        var player = game.Player1;
        var zealot = player.BoardZone.First();
        var crusader = player.Opponent.BoardZone.First();
        var knight = (Minion)player.HandZone.Single(c => c.Card.Id == "EX1_590");
        Check(player.CurrentSpellPower == 1 && zealot.HasDivineShield && crusader.HasDivineShield, "both sides start shielded and Tainted Zealot grants one Spell Damage");
        PlayCard(game, player, knight);
        Check(!zealot.HasDivineShield && !crusader.HasDivineShield && player.CurrentSpellPower == 1 && knight.AttackDamage == 9 && knight.Health == 9 &&
            HasAttachment(knight, "EX1_590e"), "Blood Knight takes exactly two shields and Tainted Zealot keeps its Spell Damage");
        Console.WriteLine("PASS M7 mechanic EX1_590 EX1_590e ICC_913: Blood Knight consumes both shields and Tainted Zealot retains Spell Damage");
    }
}
