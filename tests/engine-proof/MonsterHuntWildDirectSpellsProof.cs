using SabberStoneCore.Enums;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class MonsterHuntHeroesProof
{
    [GroupProof("monster-hunt-wild-direct-spells")]
    internal static void VerifyWildDirectSpells()
    {
        var failures = new List<string>();
        foreach (Action proof in new Action[] { QuickShotHand, DamageTargetRules, DestroyAndFollowUp, DrawDamageAndArmor })
        {
            try { proof(); }
            catch (Exception error) { failures.Add(proof.Method.Name + ": " + error.Message); }
        }
        Check(failures.Count == 0, string.Join("\n", failures));
    }

    private static void QuickShotHand()
    {
        foreach (bool otherCard in new[] { false, true })
        {
            var game = HeroFight("GILA_400h", p1Hand: new[] { "BRM_013" },
                startingBoard: new[] { "CS2_142" }, wildPool: true);
            var player = game.Player1;
            var shot = player.HandZone.Single(card => card.Card.Id == "BRM_013");
            foreach (var card in player.HandZone.Where(card => card.Id != shot.Id).ToArray())
                player.SetasideZone.Add(player.HandZone.Remove(card));
            if (otherCard) PlayToHand(player, "GAME_005");
            var top = player.DeckZone.TopCard;
            PlayCard(game, player, shot, player.Opponent.Hero);
            Check(player.Opponent.Hero.Damage == 4 &&
                (otherCard ? top.Zone == player.DeckZone && player.HandZone.Single().Card.Id == "GAME_005"
                    : top.Zone == player.HandZone && player.HandZone.Single().Id == top.Id),
                "Quick Shot applies Spell Damage and draws only when it leaves no other card in hand");
        }
        Console.WriteLine("PASS M7 mechanic BRM_013: last-card draw, carried Coin control, and Spell Damage");
    }

    private static void DamageTargetRules()
    {
        foreach (var (id, damage) in new[] { ("DS1_233", 6), ("EX1_279", 11), ("OG_176", 6), ("GIL_600", 3), ("OG_061", 2) })
        {
            var game = HeroFight("GILA_400h", p1Hand: new[] { id }, startingBoard: new[] { "CS2_142", "GILA_601" },
                p2Board: new[] { "CS2_182", "CS2_200", "GILA_601" }, wildPool: true);
            var player = game.Player1;
            var enemy = player.Opponent;
            var source = player.HandZone.Single(card => card.Card.Id == id);
            var yeti = enemy.BoardZone.First();
            var ogre = enemy.BoardZone[1];
            ogre.Damage = 1;
            GiveMana(player);
            var options = PlayOptions(source).Select(option => option.Target?.Id ?? 0).ToHashSet();
            var expect = id switch {
                "DS1_233" => new[] { 0 },
                "GIL_600" => new[] { player.BoardZone.First().Id, yeti.Id, ogre.Id },
                "OG_176" => new[] { player.Hero.Id, enemy.Hero.Id, player.BoardZone.First().Id, yeti.Id },
                _ => new[] { player.Hero.Id, enemy.Hero.Id, player.BoardZone.First().Id, yeti.Id, ogre.Id }
            };
            Check(options.SetEquals(expect), id + " offers its exact legal character targets");
            PlayCard(game, player, source, id == "DS1_233" ? null : id == "GIL_600" ? yeti : enemy.Hero);
            Check(id == "GIL_600" ? yeti.Damage == damage && player.OverloadOwed == 1
                : enemy.Hero.Damage == damage && yeti.Damage == 0, id + " applies exactly its Spell Damage-enhanced hit");
            switch (id)
            {
                case "GIL_600":
                    Check(game.Process(EndTurnTask.Any(player)) && game.Process(EndTurnTask.Any(enemy)) &&
                        player.OverloadOwed == 0 && player.OverloadLocked == 1,
                        "Zap makes the Overload lock one crystal only on the next friendly turn");
                    break;
                case "OG_061":
                    var mastiff = player.BoardZone.Single(card => card.Card.Id == "OG_061t");
                    Check(mastiff.AttackDamage == 1 && mastiff.Health == 1 && mastiff.Card.IsRace(Race.BEAST),
                        "On the Hunt summons its exact 1/1 Mastiff");
                    break;
            }
            Console.WriteLine($"PASS M7 mechanic {id}{(id == "OG_061" ? " OG_061t" : "")}: exact targets and damage with the spell-specific follow-up");
        }
    }

    private static void DestroyAndFollowUp()
    {
        foreach (string id in new[] { "EX1_161", "EX1_309" })
        foreach (bool friendly in new[] { false, true })
        {
            var game = HeroFight("GILA_400h", p1Hand: new[] { id }, startingBoard: new[] { "CS2_182", "GILA_601" },
                p2Board: new[] { "CS2_182", "GILA_601" }, wildPool: true);
            var player = game.Player1;
            var enemy = player.Opponent;
            var source = player.HandZone.Single(card => card.Card.Id == id);
            player.Hero.Damage = 5;
            int playerDeck = player.DeckZone.Count;
            var nextDraws = enemy.DeckZone.Reverse().Take(2).ToArray();
            GiveMana(player);
            Check(PlayOptions(source).Select(option => option.Target.Id).ToHashSet()
                .SetEquals(new[] { player.BoardZone.First().Id, enemy.BoardZone.First().Id }),
                id + " may destroy either ordinary minion");
            var target = friendly ? player.BoardZone.First() : enemy.BoardZone.First();
            PlayCard(game, player, source, target);
            Check(target.Zone == target.Controller.GraveyardZone && player.DeckZone.Count == playerDeck,
                id + " destroys the chosen actor directly");
            Check(id == "EX1_161"
                ? nextDraws.All(card => card.Zone == enemy.HandZone) && player.Hero.Damage == 5
                : nextDraws.All(card => card.Zone == enemy.DeckZone) && player.Hero.Damage == 2,
                id + " draws only for the opponent or heals only the caster, regardless of the victim's side");
        }
        Console.WriteLine("PASS M7 mechanic EX1_161 EX1_309: both legal sides, exact death, enemy draws or friendly healing, and Cannon exclusion");
    }

    private static void DrawDamageAndArmor()
    {
        var game = HeroFight("GILA_400h", p1Hand: new[] { "LOOT_014", "ICC_079" },
            startingBoard: new[] { "CS2_142" }, wildPool: true);
        var player = game.Player1;
        var enemy = player.Opponent;
        var gnash = player.HandZone.Single(card => card.Card.Id == "ICC_079");
        GiveMana(player);
        Check(PlayOptions(gnash).All(option => option.Target == null), "Gnash requires no character target");
        PlayCard(game, player, gnash);
        Check(player.Hero.Armor == 3 && player.Hero.AttackDamage == 3 && HasAttachment(player.Hero, "ICC_079e") &&
            game.Process(HeroAttackTask.Any(player, enemy.Hero)) && enemy.Hero.Damage == 3,
            "Gnash grants three Armor and a usable three Attack for this turn");
        var draw = player.DeckZone.TopCard;
        PlayCard(game, player, player.HandZone.Single(card => card.Card.Id == "LOOT_014"));
        Check(draw.Zone == player.HandZone && player.Hero.Damage == 0 && player.Hero.Armor == 1,
            "Librarian draws one card and takes its two self-damage from Armor even with a Spell Damage minion");
        Check(game.Process(EndTurnTask.Any(player)) && player.Hero.AttackDamage == 0 &&
            !HasAttachment(player.Hero, "ICC_079e") && player.Hero.Armor == 1, "Gnash's Attack expires and Armor remains");
        Console.WriteLine("PASS M7 mechanic LOOT_014 ICC_079 ICC_079e: one real draw, unscaled self-damage, usable temporary Attack and retained Armor");
    }
}
