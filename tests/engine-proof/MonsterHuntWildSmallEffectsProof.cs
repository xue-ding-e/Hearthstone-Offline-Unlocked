using SabberStoneCore.Enums;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class MonsterHuntHeroesProof
{
    [GroupProof("monster-hunt-wild-small-effects")]
    internal static void VerifyWildSmallEffects()
    {
        var failures = new List<string>();
        foreach (Action proof in new Action[] { DrawUntilEven, OwnerTurnDamage, ImpSummons, BananaDelivery, ElvenArcherTargets })
        {
            try { proof(); }
            catch (Exception error) { failures.Add(proof.Method.Name + ": " + error.Message); }
        }
        Check(failures.Count == 0, string.Join("\n", failures));
    }

    private static void DrawUntilEven()
    {
        foreach (int missing in new[] { -1, 0, 3 })
        {
            var game = HeroFight("GILA_400h", p1Hand: new[] { "EX1_349" }, startingBoard: new[] { "CFM_851" }, wildPool: true);
            var player = game.Player1;
            var enemy = player.Opponent;
            if (missing > 0) while (enemy.HandZone.Count < player.HandZone.Count - 1 + missing) PlayToHand(enemy, "CS2_231");
            else while (player.HandZone.Count - 1 + missing < enemy.HandZone.Count) PlayToHand(player, "CS2_231");
            var reporter = player.BoardZone.Single();
            int attack = reporter.AttackDamage;
            int health = reporter.Health;
            int hand = player.HandZone.Count;
            int enemyHand = enemy.HandZone.Count;
            int deck = player.DeckZone.Count;
            PlayCard(game, player, player.HandZone.Single(c => c.Card.Id == "EX1_349"));
            int draws = Math.Max(0, enemyHand - (hand - 1));
            Check(draws == Math.Max(0, missing) && player.HandZone.Count == hand - 1 + draws &&
                player.DeckZone.Count == deck - draws && enemy.HandZone.Count == enemyHand &&
                reporter.AttackDamage == attack && reporter.Health == health, "Divine Favor draws only the caster up to the opponent's count");
            Check(game.Process(EndTurnTask.Any(player)) && reporter.AttackDamage == attack + 1 &&
                reporter.Health == health + 1 && HasAttachment(reporter, "CFM_851e"),
                "Daring Reporter grows exactly once on the opposing turn-start draw");
        }
        Console.WriteLine("PASS M7 mechanic EX1_349 CFM_851 CFM_851e: below, equal and above hand counts plus opposing draw ownership");
    }

    private static void OwnerTurnDamage()
    {
        var game = HeroFight("GILA_400h", p1Hand: new[] { "GIL_693", "LOE_007t" },
            startingBoard: new[] { "CS2_142" }, wildPool: true);
        var player = game.Player1;
        var enemy = player.Opponent;
        var witch = (Minion)player.HandZone.Single(c => c.Card.Id == "GIL_693");
        var curse = player.HandZone.Single(c => c.Card.Id == "LOE_007t");
        PlayCard(game, player, witch);
        int openingDamage = player.Hero.Damage;
        Check(game.Process(EndTurnTask.Any(player)) && player.Hero.Damage == openingDamage && enemy.Hero.Damage == 0,
            "Blood Witch and the held Curse ignore the opposing turn start");
        Check(game.Process(EndTurnTask.Any(enemy)) && player.Hero.Damage == openingDamage + 3 && enemy.Hero.Damage == 0,
            "the holder's turn starts with one Blood Witch damage plus two from the Curse, independent of Spell Damage");
        PlayCard(game, player, curse);
        Check(curse.Zone == player.GraveyardZone && player.Hero.Damage == openingDamage + 3,
            "casting Cursed removes its listener without dealing damage");
        Check(game.Process(EndTurnTask.Any(player)) && game.Process(EndTurnTask.Any(enemy)) && player.Hero.Damage == openingDamage + 4,
            "only Blood Witch remains on the next friendly turn");
        Console.WriteLine("PASS M7 mechanic LOE_007t GIL_693: friendly turn-start damage, spell bonus exclusion, and paid Curse removal");
    }

    private static void ImpSummons()
    {
        foreach (int free in new[] { 1, 4 })
        {
            var game = HeroFight("GILA_400h", p1Hand: new[] { "GIL_191" },
                startingBoard: Enumerable.Repeat("CS2_182", 7 - free).ToArray(), wildPool: true);
            var owner = game.Player1;
            PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "GIL_191"));
            var imps = owner.BoardZone.Where(c => c.Card.Id == "GIL_191t").ToArray();
            Check(imps.Length == free && imps.All(c => c.AttackDamage == 1 && c.Health == 1 && c.Card.IsRace(Race.DEMON)),
                "Fiendish Circle creates only the number of printed Imps that fit");
        }
        var jellyGame = HeroFight("GILA_400h", p1Hand: new[] { "LOOT_131" }, wildPool: true);
        var player = jellyGame.Player1;
        PlayCard(jellyGame, player, player.HandZone.Single(c => c.Card.Id == "LOOT_131"));
        Check(player.BoardZone.Count == 1 && jellyGame.Process(EndTurnTask.Any(player)),
            "Green Jelly waits for its owner's end step");
        var ooze = player.BoardZone.Single(c => c.Card.Id == "LOOT_131t1");
        Check(ooze.AttackDamage == 1 && ooze.Health == 2 && ooze.HasTaunt &&
            jellyGame.Process(EndTurnTask.Any(player.Opponent)) && player.BoardZone.Count == 2,
            "Jelly summons the 1/2 Taunt on its own turn only");
        Console.WriteLine("PASS M7 mechanic GIL_191 GIL_191t LOOT_131 LOOT_131t1: exact summon stats, full-board capacity, and owner end-step timing");
    }

    private static void BananaDelivery()
    {
        var game = HeroFight("GILA_400h", p1Hand: new[] { "EX1_014" }, p2Board: new[] { "CS2_182", "GILA_601" }, wildPool: true);
        var player = game.Player1;
        var enemy = player.Opponent;
        while (enemy.HandZone.FreeSpace > 1) PlayToHand(enemy, "CS2_231");
        PlayCard(game, player, player.HandZone.Single(c => c.Card.Id == "EX1_014"));
        Check(enemy.HandZone.IsFull && enemy.HandZone.Count(c => c.Card.Id == "EX1_014t") == 1 &&
            !player.HandZone.Any(c => c.Card.Id == "EX1_014t"), "Mukla gives only the opponent Bananas and respects hand capacity");
        Check(game.Process(EndTurnTask.Any(player)), "let the opponent play the Banana");
        var fruit = enemy.HandZone.Single(c => c.Card.Id == "EX1_014t");
        var yeti = enemy.BoardZone.Single(c => c.Card.Id == "CS2_182");
        PlayCard(game, enemy, fruit, yeti);
        Check(yeti.AttackDamage == 5 && yeti.Health == 6 && HasAttachment(yeti, "EX1_014te"),
            "the exact handed-over Banana adds +1/+1 to the chosen minion");
        Console.WriteLine("PASS M7 mechanic EX1_014 EX1_014t EX1_014te: recipient, hand cap, and actual Banana play");
    }

    private static void ElvenArcherTargets()
    {
        var game = HeroFight("GILA_400h", p1Hand: new[] { "CS2_189" }, startingBoard: new[] { "CS2_197", "GILA_601" },
            p2Board: new[] { "CS2_182", "GILA_601" }, wildPool: true);
        var player = game.Player1;
        var enemy = player.Opponent;
        var archer = player.HandZone.Single(c => c.Card.Id == "CS2_189");
        var magi = player.BoardZone.First();
        GiveMana(player);
        Check(PlayOptions(archer).Select(option => option.Target.Id).ToHashSet()
            .SetEquals(new[] { player.Hero.Id, enemy.Hero.Id, magi.Id, enemy.BoardZone.First().Id }),
            "Archer can target either side without offering either Cannon");
        PlayCard(game, player, archer, enemy.Hero);
        Check(enemy.Hero.Damage == 1 && player.CurrentSpellPower == 1 && magi.AttackDamage == 4 && magi.Health == 4,
            "Ogre Magi carries Spell Damage but does not amplify a Battlecry");
        Console.WriteLine("PASS M7 mechanic CS2_189 CS2_197: exact target list, Spell Damage stats and unamplified Battlecry");
    }
}
