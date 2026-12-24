using SabberStoneCore.Enums;

internal static partial class MonsterHuntHeroesProof
{
    [GroupProof("monster-hunt-wild-legacy-rewards")]
    internal static void VerifyLegacyRewards()
    {
        var failures = new List<string>();
        foreach (Action proof in new Action[] { RinSeals, MarinChest, GoldenKoboldReplacement, WondrousWand })
        {
            try { proof(); }
            catch (Exception error) { failures.Add(proof.Method.Name + ": " + error.Message); }
        }
        Check(failures.Count == 0, string.Join("\n", failures));
    }

    private static void RinSeals()
    {
        var game = HeroFight("GILA_900h", startingBoard: new[] { "LOOT_415" }, wildPool: true);
        var player = game.Player1;
        var enemy = player.Opponent;
        var rin = player.BoardZone.Single();
        Check(rin.HasTaunt, "Rin has Taunt while alive");
        rin.Destroy();
        game.DeathProcessingAndAuraUpdate();
        Check(player.HandZone.Any(card => card.Card.Id == "LOOT_415t1"), "Rin's Deathrattle gives its owner the First Seal");
        for (int ring = 1; ring <= 5; ring++)
        {
            string seal = $"LOOT_415t{ring}";
            var source = player.HandZone.Single(card => card.Card.Id == seal);
            PlayCard(game, player, source);
            var demon = player.BoardZone.Last();
            Check(demon.Card.Id == seal + "t" && demon.AttackDamage == ring + 1 && demon.Health == ring + 1 &&
                demon.Card.IsRace(Race.DEMON) && player.HandZone.Any(card => card.Card.Id == $"LOOT_415t{ring + 1}"),
                seal + " summons that seal's exact Demon and advances the chain");
        }
        var opposingCards = enemy.DeckZone.Select(card => card.Id).ToHashSet();
        var ownCards = player.DeckZone.Select(card => card.Id).ToArray();
        int opposingHand = enemy.HandZone.Count;
        int opposingHealth = enemy.Hero.Health;
        var azari = player.HandZone.Single(card => card.Card.Id == "LOOT_415t6");
        PlayCard(game, player, azari);
        Check(enemy.DeckZone.IsEmpty && enemy.GraveyardZone.Count(card => opposingCards.Contains(card.Id)) == opposingCards.Count &&
            player.DeckZone.Select(card => card.Id).SequenceEqual(ownCards) && enemy.HandZone.Count == opposingHand &&
            enemy.Hero.Health == opposingHealth, "Azari removes only the opposing deck with no draw or fatigue");

        var crowded = HeroFight("GILA_900h", p1Hand: new[] { "LOOT_415t1" },
            startingBoard: Enumerable.Repeat("CS2_182", 7).ToArray(), wildPool: true);
        var originalBoard = crowded.Player1.BoardZone.Select(card => card.Id).ToArray();
        for (int ring = 1; ring <= 5; ring++)
        {
            PlayCard(crowded, crowded.Player1, crowded.Player1.HandZone.Single(card => card.Card.Id == $"LOOT_415t{ring}"));
            Check(crowded.Player1.HandZone.Any(card => card.Card.Id == $"LOOT_415t{ring + 1}") &&
                crowded.Player1.BoardZone.Select(card => card.Id).SequenceEqual(originalBoard),
                "each Seal advances the chain even when the board is full");
        }
        Console.WriteLine("PASS M7 mechanic LOOT_415 LOOT_415t1 LOOT_415t1t LOOT_415t2 LOOT_415t2t LOOT_415t3 LOOT_415t3t LOOT_415t4 LOOT_415t4t LOOT_415t5 LOOT_415t5t LOOT_415t6: complete Rin chain, exact Demons, no premature fatigue, and full-board control");
    }

    private static void MarinChest()
    {
        var rewards = new HashSet<string>();
        for (int seed = 1; seed <= 32 && rewards.Count < 4; seed++)
        {
            var game = HeroFight("GILA_900h", p1Hand: new[] { "LOOT_357" }, p2Board: new[] { "GILA_601" },
                seed: seed, wildPool: true);
            var player = game.Player1;
            var enemy = player.Opponent;
            PlayCard(game, player, player.HandZone.Single(card => card.Card.Id == "LOOT_357"));
            var chest = enemy.BoardZone.Single(card => card.Card.Id == "LOOT_357l");
            Check(chest.AttackDamage == 0 && chest.Health == 8 && chest.HasDeathrattle, "Marin places the authored 0/8 Chest with the opponent");
            var before = player.HandZone.Select(card => card.Id).ToHashSet();
            int opposingCount = enemy.HandZone.Count;
            chest.Destroy();
            game.DeathProcessingAndAuraUpdate();
            rewards.Add(player.HandZone.Single(card => !before.Contains(card.Id)).Card.Id);
            Check(enemy.HandZone.Count == opposingCount, "the reward goes to the opponent of the Chest's controller");
        }
        Check(rewards.SetEquals(new[] { "LOOT_998h", "LOOT_998j", "LOOT_998k", "LOOT_998l" }), "Chest reaches every authored treasure");
        var crowded = HeroFight("GILA_900h", p1Hand: new[] { "LOOT_357" },
            p2Board: Enumerable.Repeat("CS2_182", 7).ToArray(), wildPool: true);
        PlayCard(crowded, crowded.Player1, crowded.Player1.HandZone.Single(card => card.Card.Id == "LOOT_357"));
        Check(crowded.Player2.BoardZone.All(card => card.Card.Id == "CS2_182"), "Marin leaves a full opposing board alone");
        Console.WriteLine("PASS M7 mechanic LOOT_357 LOOT_357l: opposing 0/8 Chest, all four reward IDs, correct recipient and full-board control");
    }

    private static void GoldenKoboldReplacement()
    {
        var game = HeroFight("GILA_900h", p1Hand: new[] { "LOOT_998k" }, wildPool: true);
        var player = game.Player1;
        var source = player.HandZone.Single(card => card.Card.Id == "LOOT_998k");
        var old = player.HandZone.Where(card => card.Id != source.Id).ToArray();
        int deckCount = player.DeckZone.Count;
        Check(old.Length > 0 && old.All(card => game.HistoryFacts.Query.StartedInDeck(card.Id, player.Id)),
            "the Golden Kobold starts alongside actual starting-deck hand actors");
        PlayCard(game, player, source);
        var rewards = player.HandZone.ToArray();
        Check(rewards.Length == old.Length && rewards.All(card => card.Card.Type == CardType.MINION &&
            card.Card.Rarity == Rarity.LEGENDARY && old.All(original => original.Id != card.Id) &&
            !game.HistoryFacts.Query.StartedInDeck(card.Id, player.Id)) && player.DeckZone.Count == deckCount &&
            old.All(card => card.Zone == player.SetasideZone),
            "Golden Kobold removes the old hand and creates the same count of new Legendary actors");
        var originalCosts = rewards.ToDictionary(card => card.Id, card => card.Cost);
        PlayCard(game, player, PlayToHand(player, "LOOT_537"));
        Check(rewards.All(card => card.Cost == Math.Max(0, originalCosts[card.Id] - 2)),
            "Leyline discounts every newly created Golden Kobold Legendary");
        Console.WriteLine("PASS M7 mechanic LOOT_998k: fresh Legendary hand replacement and Leyline interaction");
    }

    private static void WondrousWand()
    {
        foreach (int filled in new[] { 0, 9 })
        {
            var game = HeroFight("GILA_900h", p1Hand: new[] { "LOOT_998l" }, wildPool: true);
            var player = game.Player1;
            var wand = player.HandZone.Single(card => card.Card.Id == "LOOT_998l");
            while (filled > 0 && player.HandZone.Count <= filled) PlayToHand(player, "CS2_182");
            var original = player.HandZone.ToArray();
            var draws = player.DeckZone.Reverse().Take(3).ToArray();
            PlayCard(game, player, wand);
            Check(player.HandZone.Where(card => !original.Contains(card)).SequenceEqual(draws.Take(filled == 0 ? 3 : 1)) &&
                player.HandZone.Where(card => draws.Contains(card)).All(card => card.Cost == 0 && HasAttachment(card, "LOOT_998le")) &&
                original.Where(card => card != wand).All(card => card.Cost == 4) &&
                (filled == 0 || draws.Skip(1).All(card => card.Zone == player.GraveyardZone)),
                "Wand draws from the real deck, reduces the delivered cards to zero, and respects hand capacity");
        }
        Console.WriteLine("PASS M7 mechanic LOOT_998l LOOT_998le: three real draws, zero-cost attachment, existing hand exclusion, and overflow");
    }
}
