using SabberStoneCore.Enums;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class MonsterHuntHeroesProof
{
    [GroupProof("monster-hunt-wild-pirates")]
    internal static void VerifyWildPirates()
    {
        var failures = new List<string>();
        foreach (Action proof in new Action[] { BloodsailCultistCondition, BloodsailBridges, BrewedToxins })
        {
            try { proof(); }
            catch (Exception error) { failures.Add(proof.Method.Name + ": " + error.Message); }
        }
        Check(failures.Count == 0, string.Join("\n", failures));
    }

    private static void BloodsailCultistCondition()
    {
        foreach (bool otherPirate in new[] { false, true })
        foreach (bool hasWeapon in new[] { false, true })
        {
            var game = HeroFight("GILA_600h", p1Hand: new[] { "OG_315", "CS2_106" },
                startingBoard: otherPirate ? new[] { "CS2_146", "GILA_601" } : new[] { "GILA_601" },
                p2Board: new[] { "CS2_146" }, wildPool: true);
            var player = game.Player1;
            if (hasWeapon) PlayCard(game, player, player.HandZone.Single(card => card.Card.Id == "CS2_106"));
            var weapon = player.Hero.Weapon;
            int attack = weapon?.AttackDamage ?? 0;
            int durability = weapon?.Durability ?? 0;
            PlayCard(game, player, player.HandZone.Single(card => card.Card.Id == "OG_315"));
            Check(hasWeapon ? weapon.AttackDamage == attack + (otherPirate ? 1 : 0) &&
                weapon.Durability == durability + (otherPirate ? 1 : 0) && HasAttachment(weapon, "OG_315e") == otherPirate
                : player.Hero.Weapon == null, "Cultist requires both the equipped weapon and another friendly Pirate");
        }
        Console.WriteLine("PASS M7 mechanic OG_315 OG_315e: weapon buff only with another friendly Pirate, opposing Pirate and no-weapon controls");
    }

    private static void BloodsailBridges()
    {
        foreach (bool equipped in new[] { false, true })
        {
            var game = HeroFight("GILA_600h", p1Hand: new[] { "NEW1_018", "NEW1_022", "CS2_106", "CS2_074" }, wildPool: true);
            var player = game.Player1;
            var corsair = (Minion)player.HandZone.Single(card => card.Card.Id == "NEW1_022");
            var raider = (Minion)player.HandZone.Single(card => card.Card.Id == "NEW1_018");
            var poison = player.HandZone.Single(card => card.Card.Id == "CS2_074");
            GiveMana(player);
            Check(PlayOptions(poison).Length == 0 && corsair.Cost == 4, "Poison needs a weapon and Corsair begins undiscounted");
            if (equipped)
            {
                var axe = player.HandZone.Single(card => card.Card.Id == "CS2_106");
                PlayCard(game, player, axe);
                var weapon = player.Hero.Weapon;
                Check(corsair.Cost == 4 - weapon.AttackDamage, "Corsair price reacts to the equipped weapon");
                PlayCard(game, player, poison);
                Check(weapon.AttackDamage == weapon.Card.ATK + 2 && HasAttachment(weapon, "CS2_074e") &&
                    corsair.Cost == Math.Max(0, 4 - weapon.AttackDamage), "Deadly Poison's exact buff also lowers Corsair's price");
            }
            int bonus = player.Hero.Weapon?.AttackDamage ?? 0;
            PlayCard(game, player, raider);
            Check(raider.AttackDamage == raider.Card.ATK + bonus &&
                (bonus == 0 || HasAttachment(raider, "NEW1_018e")), "Raider takes the current weapon Attack exactly once");
            if (equipped)
            {
                player.Hero.Weapon.Destroy();
                game.DeathProcessingAndAuraUpdate();
                Check(corsair.Cost == 4 && raider.AttackDamage == raider.Card.ATK + bonus,
                    "weapon removal restores the dynamic price while Raider keeps its applied Attack");
            }
            PlayCard(game, player, corsair);
            Check(corsair.HasTaunt, "Dread Corsair retains its printed Taunt");
        }
        Console.WriteLine("PASS M7 mechanic NEW1_018 NEW1_018e NEW1_022 CS2_074e: weapon requirement, exact poison enchantment, current Attack, cost restoration and Taunt");
    }

    private static void BrewedToxins()
    {
        var game = HeroFight("GILA_500h3", p1Hand: new[] { "OG_080b", "OG_080d", "OG_080e", "OG_080f" },
            startingBoard: new[] { "CS2_182", "CS2_142", "GILA_601" }, p2Board: new[] { "CS2_182", "GILA_601" }, wildPool: true);
        var player = game.Player1;
        var enemy = player.Opponent;
        var friendly = player.BoardZone.First();
        var opposing = enemy.BoardZone.First();
        var next = player.DeckZone.TopCard;
        PlayCard(game, player, player.HandZone.Single(card => card.Card.Id == "OG_080b"));
        Check(next.Zone == player.HandZone, "Kingsblood draws the exact top actor");
        PlayCard(game, player, player.HandZone.Single(card => card.Card.Id == "OG_080d"), friendly);
        Check(friendly.AttackDamage == 7 && HasAttachment(friendly, "OG_080ee"), "Briarthorn gives three Attack with its exact attachment");
        var fade = player.HandZone.Single(card => card.Card.Id == "OG_080e");
        Check(PlayOptions(fade).Select(option => option.Target.Id).ToHashSet().SetEquals(new[] { friendly.Id, player.BoardZone[1].Id }),
            "Fadeleaf offers the ordinary friendly minions only");
        PlayCard(game, player, fade, friendly);
        Check(friendly[GameTag.STEALTH] == 1 && HasAttachment(friendly, "OG_080de"), "Fadeleaf adds temporary Stealth");
        PlayCard(game, player, player.HandZone.Single(card => card.Card.Id == "OG_080f"), opposing);
        Check(opposing.Damage == 3, "Firebloom deals two damage plus Spell Damage");
        Check(game.Process(EndTurnTask.Any(player)) && friendly[GameTag.STEALTH] == 1 &&
            game.Process(EndTurnTask.Any(enemy)) && friendly[GameTag.STEALTH] == 0 &&
            !HasAttachment(friendly, "OG_080de") && friendly.AttackDamage == 7,
            "Fadeleaf expires on the next friendly turn while Briarthorn persists");
        Console.WriteLine("PASS M7 mechanic OG_080b OG_080d OG_080ee OG_080e OG_080de OG_080f: exact draw, attack attachment, friendly temporary Stealth and Spell Damage");
    }
}
