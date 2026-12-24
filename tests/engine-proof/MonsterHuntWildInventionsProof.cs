using SabberStoneCore.Enums;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class MonsterHuntHeroesProof
{
    [GroupProof("monster-hunt-wild-inventions")]
    internal static void VerifyWildInventions()
    {
        var inventions = new HashSet<string>();
        for (int seed = 1; seed <= 32 && inventions.Count < 4; seed++)
        {
            var game = HeroFight("GILA_400h", p1Hand: new[] { "EX1_112" }, startingBoard: new[] { "CS2_182" },
                seed: seed, wildPool: true);
            var player = game.Player1;
            PlayCard(game, player, player.HandZone.Single(card => card.Card.Id == "EX1_112"), position: 0);
            Check(player.BoardZone.Count == 3 && player.BoardZone[0].Card.Id == "EX1_112" &&
                player.BoardZone[2].Card.Id == "CS2_182", "Gelbin puts its chosen invention immediately to its right");
            inventions.Add(player.BoardZone[1].Card.Id);
        }
        Check(inventions.SetEquals(new[] { "Mekka1", "Mekka2", "Mekka3", "Mekka4" }), "Gelbin reaches all four authored inventions");
        var full = HeroFight("GILA_400h", p1Hand: new[] { "EX1_112" },
            startingBoard: Enumerable.Repeat("CS2_182", 6).ToArray(), wildPool: true);
        PlayCard(full, full.Player1, full.Player1.HandZone.Single(card => card.Card.Id == "EX1_112"));
        Check(full.Player1.BoardZone.All(minion => !inventions.Contains(minion.Card.Id)), "Gelbin can take the last slot and skips its summon");
        Console.WriteLine("PASS M7 mechanic EX1_112: all four fixed inventions, placement immediately on the right, and last-slot control");

        var chickenGame = HeroFight("GILA_400h", wildPool: true);
        var chickenOwner = chickenGame.Player1;
        var homing = PutOnBoard(chickenOwner, "Mekka1");
        int deck = chickenOwner.DeckZone.Count;
        Check(chickenGame.Process(EndTurnTask.Any(chickenOwner)) && homing.Zone == chickenOwner.BoardZone &&
            chickenOwner.DeckZone.Count == deck, "Homing Chicken waits across the opposing turn start");
        Check(chickenGame.Process(EndTurnTask.Any(chickenOwner.Opponent)) && homing.Zone == chickenOwner.GraveyardZone &&
            chickenOwner.DeckZone.Count == deck - 4, "Homing Chicken destroys itself and draws three in addition to the natural draw");
        Console.WriteLine("PASS M7 mechanic Mekka1: turn ownership, self-destruction, and three bonus draws");

        var repairGame = HeroFight("GILA_400h", startingBoard: new[] { "Mekka2" }, wildPool: true);
        var repairOwner = repairGame.Player1;
        repairOwner.Opponent.Hero.Damage = 8;
        Check(repairGame.Process(EndTurnTask.Any(repairOwner)) && repairOwner.Opponent.Hero.Damage == 2,
            "Repair Bot restores six to the only wounded character even on the opposite side");
        Check(repairGame.Process(EndTurnTask.Any(repairOwner.Opponent)) && repairOwner.Opponent.Hero.Damage == 2,
            "Repair Bot waits across the opponent's end turn");
        Console.WriteLine("PASS M7 mechanic Mekka2: six healing on the only damaged enemy character and opposing turn control");

        var boostGame = HeroFight("GILA_400h", startingBoard: new[] { "Mekka3", "GILA_601" },
            p2Board: new[] { "GILA_601" }, wildPool: true);
        var boostOwner = boostGame.Player1;
        var boost = boostOwner.BoardZone.First();
        int attack = boost.AttackDamage;
        int health = boost.Health;
        Check(boostGame.Process(EndTurnTask.Any(boostOwner)) && boost.AttackDamage == attack + 1 && boost.Health == health + 1 &&
            HasAttachment(boost, "Mekka3e") && boostOwner.BoardZone.Last().Health == 3 &&
            boostOwner.Opponent.BoardZone.Single().Health == 3, "Emboldener can choose itself and excludes the Cannons");
        Console.WriteLine("PASS M7 mechanic Mekka3 Mekka3e: self-eligible target, exact +1/+1 attachment, and Cannon exclusion");

        var poultryGame = HeroFight("GILA_400h", p2Board: new[] { "GILA_601" }, wildPool: true);
        var poultryOwner = poultryGame.Player1;
        var poultryizer = PutOnBoard(poultryOwner, "Mekka4");
        Check(poultryGame.Process(EndTurnTask.Any(poultryOwner)) && poultryizer.Card.Id == "Mekka4",
            "Poultryizer ignores the next turn if it belongs to its opponent");
        Check(poultryGame.Process(EndTurnTask.Any(poultryOwner.Opponent)), "finish the opposing turn");
        var chicken = poultryOwner.BoardZone.Single();
        Check(chicken.Id == poultryizer.Id && chicken.Card.Id == "Mekka4t" && chicken.AttackDamage == 1 && chicken.Health == 1 &&
            poultryOwner.Opponent.BoardZone.Single().Card.Id == "GILA_601",
            "Poultryizer transforms its own actor into the exact Chicken and excludes the opposing Cannon");
        Console.WriteLine("PASS M7 mechanic Mekka4 Mekka4t: owner's turn only, exact 1/1 Chicken transformation, and Cannon exclusion");
    }
}
