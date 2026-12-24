using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Identity;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;

// #707: a modern (!pool.Legacy) Discover weighs class and neutral candidates the same (one flat bucket,
// 1x), while a legacy (UnversionedRandomPoolReplay) pool keeps its frozen 2-bucket draw with 4x class
// weighting. The ratio proofs are deterministic: fixed seeds, fixed buckets, counted outcomes.
internal static class DiscoverFlatWeightProof
{
    private static int _cases;

    private static void Check(bool value, string message)
    {
        if (!value) throw new Exception("discover flat weight: " + message);
        _cases++;
    }

    private static Game NewGame(bool legacy, CardClass cls, int seed)
    {
        var game = new Game(new GameConfig {
            RandomSeed = seed, StartPlayer = 1, Shuffle = false, SkipMulligan = true,
            Logging = false, History = true, FormatType = FormatType.FT_WILD,
            UnversionedRandomPoolReplay = legacy,
            Player1HeroClass = cls, Player2HeroClass = CardClass.WARRIOR,
            Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_179"), 30).ToList(),
            Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_179"), 30).ToList()
        });
        game.StartGame();
        game.Player1.BaseMana = 10;
        return game;
    }

    private static Card[] Offer(Game game, ISimpleTask task)
    {
        var player = game.Player1;
        player.Choice = null;
        task.Process(game, player, player.Hero, null, new TaskStack());
        return player.Choice?.Choices.Select(id => game.IdEntityDic[id].Card).ToArray() ?? Array.Empty<Card>();
    }

    private static string Ids(IEnumerable<Card> cards) => string.Join(",", cards.Select(c => c.Id));

    internal static void Run()
    {
        RollRatio();
        Peddler();
        Curator();
        Console.WriteLine($"PASS discover flat weight: {_cases} checks; modern Discover offers class and neutral candidates at flat 1x " +
            "(Dark Peddler, Museum Curator, flat 2-bucket roll) while legacy pools keep the 4x class weighting");
    }

    // Direct GetChoices ratio proof on a synthetic 2-bucket split: 16 neutral + 16 class cards, 4000
    // seeded offers. Flat 1x draws ~half class cards; the legacy 4x weighting draws ~4/5.
    private static void RollRatio()
    {
        var pool = Cards.RandomPool(NewGame(legacy: false, CardClass.MAGE, 1), PoolDestination.Hand);
        Card[] neutral = pool.All.Where(p => p.Class == CardClass.NEUTRAL && p.Type == CardType.MINION
            && p.Collectible && p.Implemented).Take(16).ToArray();
        Card[] classCards = pool.All.Where(p => p.Class == CardClass.MAGE && p.Type == CardType.MINION
            && p.Collectible && p.Implemented).Take(16).ToArray();
        Check(neutral.Length == 16 && classCards.Length == 16, "premise: buckets of sixteen distinct cards each");
        Check(neutral.Concat(classCards).Select(c => c.Identity).Distinct().Count() == 32, "premise: no card in both buckets");

        double ClassShare(bool byIdentity)
        {
            int classPicks = 0, total = 0;
            foreach (int seed in Enumerable.Range(1, 4000))
            {
                var offers = DiscoverTask.GetChoices(new[] { neutral, classCards }, 3,
                    new Util.DeepCloneableRandom(seed), byIdentity);
                classPicks += offers.Count(classCards.Contains);
                total += offers.Length;
            }
            return (double)classPicks / total;
        }
        double flat = ClassShare(byIdentity: true);
        double legacy = ClassShare(byIdentity: false);
        Check(flat > 0.42 && flat < 0.58, $"flat 1x class share near one half, got {flat:F3}");
        Check(legacy > 0.70 && legacy < 0.90, $"legacy 4x class share near four fifths, got {legacy:F3}");
        Check(legacy - flat > 0.15, $"legacy weighting visibly heavier than flat, gap {legacy - flat:F3}");
    }

    // Dark Peddler (LOE_023): criteria Discover of 1-Cost cards. A modern pool offers from one flat
    // identity-deduplicated bucket; a legacy pool keeps [neutral, class] and the 4x weighted roll.
    private static void Peddler()
    {
        var task = new DiscoverTask(tagValueCriteria: (GameTag.COST, RelaSign.EQ, 1));
        foreach (var legacy in new[] { false, true })
        foreach (int seed in new[] { 1, 17, 91, 307, 1009 })
        {
            var game = NewGame(legacy, CardClass.MAGE, seed);
            var rng = game.Random.Clone();
            string expected = Ids(DiscoverTask.GetChoices(PeddlerSets(game, legacy), 3, rng, !legacy));
            string actual = Ids(Offer(game, task));
            Check(actual == expected, $"Dark Peddler {(legacy ? "legacy" : "modern")} seed={seed}: {actual} != {expected}");
        }
        // Ratio: a modern Peddler offers class cards near their pool share; a legacy one near 4x it.
        Check(ShareOfLegacyStyleClass(legacy: false) < ShareOfLegacyStyleClass(legacy: true),
            "Dark Peddler: modern offers fewer class cards than legacy 4x weighting");
    }

    private static Card[][] PeddlerSets(Game game, bool legacy)
    {
        var pool = Cards.RandomPool(game, PoolDestination.Hand);
        var cards = pool.ClassAndNeutral(CardClass.MAGE).Where(p => p.Cost == 1).ToArray();
        if (!legacy)
            return new[] { CardIdentity.Distinct(cards) };
        return new[] { cards.Where(p => p.Class != CardClass.MAGE).ToArray(), cards.Where(p => p.Class == CardClass.MAGE).ToArray() };
    }

    private static double ShareOfLegacyStyleClass(bool legacy)
    {
        int classPicks = 0, offers = 0;
        foreach (int seed in Enumerable.Range(1, 400))
        {
            var offered = Offer(NewGame(legacy, CardClass.MAGE, seed), new DiscoverTask(tagValueCriteria: (GameTag.COST, RelaSign.EQ, 1)));
            classPicks += offered.Count(c => c.Class == CardClass.MAGE);
            offers += offered.Length;
        }
        return (double)classPicks / offers;
    }

    // Museum Curator (LOE_006): typed Discover (DEATHRATTLE) through GetFilter. Modern pools offer one
    // flat bucket; legacy pools keep [non-class, class] with the 4x weighted roll.
    private static void Curator()
    {
        var task = new DiscoverTask(DiscoverType.DEATHRATTLE);
        foreach (var legacy in new[] { false, true })
        foreach (int seed in new[] { 1, 17, 91, 307, 1009 })
        {
            var game = NewGame(legacy, CardClass.MAGE, seed);
            var rng = game.Random.Clone();
            string expected = Ids(DiscoverTask.GetChoices(CuratorSets(game, legacy), 3, rng, !legacy));
            string actual = Ids(Offer(game, task));
            Check(actual == expected, $"Museum Curator {(legacy ? "legacy" : "modern")} seed={seed}: {actual} != {expected}");
        }
    }

    private static Card[][] CuratorSets(Game game, bool legacy)
    {
        var pool = Cards.RandomPool(game, PoolDestination.Hand);
        Func<Card, bool> deathrattle = p => p[GameTag.DEATHRATTLE] == 1;
        if (!legacy)
            return new[] { CardIdentity.Distinct(pool.NonClass(CardClass.MAGE).Where(deathrattle)
                .Concat(pool.ClassOnly(CardClass.MAGE).Where(deathrattle)).ToArray()) };
        var cards = pool.ClassAndNeutral(CardClass.MAGE);
        return new[] { cards.Where(p => p.Class != CardClass.MAGE && deathrattle(p)).ToArray(),
            cards.Where(p => p.Class == CardClass.MAGE && !p.IsQuest && deathrattle(p)).ToArray() };
    }
}
