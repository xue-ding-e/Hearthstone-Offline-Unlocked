using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class MonsterHuntHeroesProof
{
    [GroupProof("monster-hunt-wild-deck-combat")]
    internal static void VerifyWildDeckCombat()
    {
        var failures = new List<string>();
        foreach (Action proof in new Action[] { SeaGiant, CorpseWidow, SplitDamage, ArmyOfTheFrozenThrone, DeathGrip, DeathrattleTools, CorneredSentry })
        {
            try { proof(); }
            catch (Exception error) { failures.Add(proof.Method.Name + ": " + error.Message); }
        }
        Check(failures.Count == 0, string.Join("\n", failures));
    }

    private static void SeaGiant()
    {
        var game = HeroFight("GILA_600h", p1Hand: new[] { "EX1_586", "CS2_008" }, startingBoard: new[] { "GILA_601", "CS2_182" },
            p2Board: new[] { "GILA_601", "CS2_231" });
        var player = game.Player1;
        var giant = player.HandZone.Single(c => c.Card.Id == "EX1_586");
        Check(giant.Cost == giant.Card.Cost - 2, $"Sea Giant counts the two ordinary minions with Cannons present, got {giant.Cost}");
        PlayCard(game, player, player.HandZone.Single(c => c.Card.Id == "CS2_008"), player.Opponent.BoardZone.Last());
        Check(giant.Cost == giant.Card.Cost - 1, "Sea Giant reprices as a counted minion leaves the board");
        PlayCard(game, player, giant);
        Check(player.BoardZone.Contains(giant) && player.BoardZone.Count == 3, "Sea Giant admits its displayed price through an ordinary play");
        Console.WriteLine("PASS M7 mechanic EX1_586: only ordinary minions on both sides discount the Giant; a dying minion changes the price");
    }

    private static void CorpseWidow()
    {
        var game = HeroFight("GILA_400h", p1Hand: new[] { "ICC_243", "LOOT_542", "FP1_002", "CS2_106", "CS2_120", "EX1_312" });
        var player = game.Player1;
        var widow = (Minion)player.HandZone.Single(c => c.Card.Id == "ICC_243");
        PlayCard(game, player, widow);
        foreach (string id in new[] { "LOOT_542", "FP1_002", "CS2_106", "CS2_120", "EX1_312" })
        {
            var card = player.HandZone.Single(c => c.Card.Id == id);
            int expected = id is "LOOT_542" or "FP1_002" ? Math.Max(0, card.Card.Cost - 2) : card.Card.Cost;
            Check(card.Cost == expected, $"Corpse Widow gives {id} the expected cost {expected}, got {card.Cost}");
        }
        widow.Silence();
        game.AuraUpdate();
        Check(player.HandZone.All(c => c.Cost == c.Card.Cost), "silencing Corpse Widow restores the printed hand costs");
        Console.WriteLine("PASS M7 mechanic ICC_243: discounts Deathrattle minions and weapons, leaves ordinary cards alone, and ends on Silence");
    }

    private static void SplitDamage()
    {
        foreach (var (id, amount) in new[] { ("OG_116", 28), ("LOOT_347", 3), ("CFM_623", 24), ("CS2_114", 12) })
        {
            var game = HeroFight("GILA_900h", p1Hand: new[] { id }, startingBoard: new[] { "CS2_142", "EX1_350", "GILA_601" },
                p2Board: new[] { "CS2_200", "CS2_182", "GILA_601" }, playerHealth: 45);
            var player = game.Player1;
            var enemy = player.Opponent;
            var allies = player.BoardZone.Where(m => m.Card.Id != "GILA_601").ToArray();
            var foes = enemy.BoardZone.Where(m => m.Card.Id != "GILA_601").ToArray();
            foreach (var minion in allies.Concat(foes)) minion[GameTag.HEALTH] = 50;
            PlayCard(game, player, player.HandZone.Single(c => c.Card.Id == id));
            int friendly = player.Hero.Damage + allies.Sum(m => m.Damage);
            int hostile = enemy.Hero.Damage + foes.Sum(m => m.Damage);
            bool splitsAmongAll = id == "OG_116";
            int total = friendly + hostile;
            Check(total == amount && (splitsAmongAll ? friendly > 0 && hostile > 0 : friendly == 0) &&
                player.BoardZone.Concat(enemy.BoardZone).Where(m => m.Card.Id == "GILA_601").All(m => m.Damage == 0),
                $"{id} deals {amount} total damage to eligible actors, did {total} ({friendly} friendly, {hostile} opposing)");
        }
        Console.WriteLine("PASS M7 mechanic OG_116 LOOT_347 CFM_623 CS2_114: split damage amount, Spell Damage and multipliers, and Cannon exclusion");
    }

    private static void ArmyOfTheFrozenThrone()
    {
        foreach (int slots in new[] { 0, 1, 3 })
        {
            var game = HeroFight("GILA_600h", p1Hand: new[] { "ICC_314t2" }, startingBoard: Enumerable.Repeat("GILA_601", 7 - slots).ToArray());
            var player = game.Player1;
            foreach (var card in player.DeckZone.ToArray()) player.SetasideZone.Add(player.DeckZone.Remove(card));
            foreach (string id in new[] { "CS2_029", "CS2_200", "CS2_008", "CS2_182", "EX1_029" })
                Entity.FromCard(player, Cards.FromId(id), zone: player.DeckZone);
            var top = player.DeckZone.Reverse().ToArray();
            int hand = player.HandZone.Count;
            PlayCard(game, player, player.HandZone.Single(c => c.Card.Id == "ICC_314t2"));
            var candidates = top.OfType<Minion>().ToArray();
            Check(player.DeckZone.IsEmpty && player.HandZone.Count == hand - 1 && player.Hero.Damage == 0 &&
                player.BoardZone.Where(m => m.Card.Id != "GILA_601").Select(m => m.Id).SequenceEqual(candidates.Take(slots).Select(m => m.Id)) &&
                top.All(c => c.Zone == player.BoardZone || c.Zone == player.GraveyardZone),
                "Army removes all five without draws or fatigue, deploys the original minions in order, and parks cards that do not enter play");
        }
        Console.WriteLine("PASS M7 mechanic ICC_314t2: removes five actual actors, summons eligible minions in deck order, and handles full boards without fatigue");
    }

    private static void DeathGrip()
    {
        var game = HeroFight("GILA_900h", p1Hand: new[] { "ICC_314t4" }, p2Deck: Enumerable.Repeat("CS2_029", 10).ToArray());
        var player = game.Player1;
        var enemy = player.Opponent;
        var stolen = Entity.FromCard(enemy, Cards.FromId("CS2_182"), zone: enemy.DeckZone);
        Generic.AddEnchantmentBlock(game, Cards.FromId("AT_045e"), enemy.Hero, stolen);
        int deck = enemy.DeckZone.Count;
        int draws = player.NumCardsDrawnThisTurn;
        PlayCard(game, player, player.HandZone.Single(c => c.Card.Id == "ICC_314t4"));
        Check(enemy.DeckZone.Count == deck - 1 && player.NumCardsDrawnThisTurn == draws && stolen.Zone == player.HandZone &&
            stolen.Controller == player && stolen.AppliedEnchantments.Single(e => e.Card.Id == "AT_045e").Controller == player,
            "Death Grip transfers the actual minion and its deck buff without counting the transfer as a draw");
        PlayCard(game, player, stolen);
        Check(((Minion)stolen).AttackDamage == 5 && ((Minion)stolen).Health == 6, "the stolen card uses the retained buff when played");
        var second = PlayToHand(player, "ICC_314t4");
        PlayCard(game, player, second);
        Check(enemy.DeckZone.Count == deck - 1, "a spell-only opposing deck gives no target and loses no cards");
        Console.WriteLine("PASS M7 mechanic ICC_314t4 AT_045e: steals the actual buffed minion, rebinds its attachment, and leaves spell-only decks unchanged");
    }

    private static void DeathrattleTools()
    {
        var game = HeroFight("GILA_600h", p1Hand: new[] { "OG_045", "GIL_653", "OG_267" },
            startingBoard: new[] { "GIL_545", "CS2_231", "GILA_601" }, p2Board: new[] { "CS2_231" }, wildPool: true);
        var player = game.Player1;
        var enemy = player.Opponent;
        var charger = player.BoardZone.First();
        var wisp = player.BoardZone[1];
        var cannon = player.BoardZone.Last();
        PlayCard(game, player, player.HandZone.Single(c => c.Card.Id == "OG_045"));
        Check(HasAttachment(charger, "OG_045a") && HasAttachment(wisp, "OG_045a") && !HasAttachment(cannon, "OG_045a"),
            "Infest attaches its deathrattle to ordinary friendly minions only");
        var oldHand = player.HandZone.Select(c => c.Id).ToHashSet();
        wisp.Destroy();
        enemy.BoardZone.Single().Destroy();
        game.DeathProcessingAndAuraUpdate();
        Check(player.HandZone.Single(c => !oldHand.Contains(c.Id)).Card.IsRace(Race.BEAST), "only the infested ally generates a Beast");
        PlayCard(game, player, player.HandZone.Single(c => c.Card.Id == "GIL_653"));
        var weapon = player.Hero.Weapon;
        var squidface = (Minion)player.HandZone.Single(c => c.Card.Id == "OG_267");
        PlayCard(game, player, squidface);
        squidface.Destroy();
        game.DeathProcessingAndAuraUpdate();
        Check(weapon.AttackDamage == weapon.Card.ATK + 2 && HasAttachment(weapon, "OG_267e"), "Squidface strengthens the equipped weapon at death");
        weapon.Destroy();
        game.DeathProcessingAndAuraUpdate();
        Check(player.Hero.Weapon == null && charger.AttackDamage == charger.Card.ATK + 2 && charger.Health == charger.Card.Health + 1 &&
            HasAttachment(charger, "GIL_653e"), "the Axe's deathrattle gives its exact buff to the only eligible Rush minion");
        Console.WriteLine("PASS M7 mechanic OG_045 OG_045a OG_267 OG_267e GIL_653 GIL_653e: friendly death, Beast generation, equipped weapon buff, and Rush-only weapon deathrattle");
    }

    private static void CorneredSentry()
    {
        foreach (int slots in new[] { 0, 1, 3 })
        {
            var game = HeroFight("GILA_600h", p1Hand: new[] { "UNG_926" }, p2Board: Enumerable.Repeat("GILA_601", 7 - slots).ToArray());
            var player = game.Player1;
            PlayCard(game, player, player.HandZone.Single(c => c.Card.Id == "UNG_926"));
            var raptors = player.Opponent.BoardZone.Where(m => m.Card.Id != "GILA_601").ToArray();
            Check(player.BoardZone.Single().HasTaunt && raptors.Length == slots &&
                raptors.All(m => m.Card.Id == "UNG_076t1" && m.AttackDamage == 1 && m.Health == 1),
                "Cornered Sentry remains a friendly Taunt while the opposing board gains one Raptor per available slot up to three");
        }
        Console.WriteLine("PASS M7 mechanic UNG_926 UNG_076t1: correct controller and fixed counts for the Raptors at board capacity");
    }
}
