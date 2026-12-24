using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Tasks.PlayerTasks;

internal static class MulliganOrderProof
{
    // 14 singletons and 16 copies of one card: the singletons let the proof check card ids as well as entities.
    private static readonly string[] Singletons =
    {
        "CS2_231", "CS2_029", "CS2_024", "CS2_023", "CS2_171", "CS2_189", "CS2_120",
        "CS2_118", "CS2_168", "CS2_172", "CS2_119", "CS2_200", "CS2_186", "CS2_213"
    };

    /// <summary>
    /// Retail mulligan: every replacement is dealt from a deck without the replaced cards, which go back only afterwards,
    /// so a replaced card is never its own replacement. Replacing every card makes the old interleaved order redraw an
    /// already replaced card in roughly one game in ten per player.
    /// </summary>
    [GroupProof("mulligan-order")]
    internal static void MulliganOrder()
    {
        var deck = Singletons.Concat(Enumerable.Repeat("CS2_182", 16)).Select(Cards.FromId).ToList();
        int replaced = 0, singletons = 0;
        for (int seed = 0; seed < 300; seed++)
        {
            var game = new Game(new GameConfig { StartPlayer = 1, RandomSeed = 9001 + seed, Shuffle = true,
                SkipMulligan = false, History = true, Logging = false, Player1HeroClass = CardClass.MAGE,
                Player2HeroClass = CardClass.MAGE, Player1Deck = deck.ToList(), Player2Deck = deck.ToList() });
            game.StartGame();
            Core2026Proof.Check(game.Step == Step.BEGIN_MULLIGAN, $"mulligan order seed {seed}: waits for the mulligan");
            foreach (var owner in new[] { game.Player1, game.Player2 })
            {
                string phase = $"mulligan order seed {seed} player {owner.PlayerId}";
                var tossed = owner.HandZone.Where(card => card.Card.Id != "GAME_005").ToArray();
                var tossedIds = tossed.Select(card => card.Id).ToHashSet();
                var singleTossed = tossed.Select(card => card.Card.Id).Where(Singletons.Contains).ToHashSet();
                int hand = owner.HandZone.Count, deckCount = owner.DeckZone.Count;
                Core2026Proof.Check(game.Process(ChooseTask.Mulligan(owner, new List<int>())), phase + " accepted");
                var dealt = owner.HandZone.Where(card => !tossedIds.Contains(card.Id) && card.Card.Id != "GAME_005").ToArray();
                Core2026Proof.Check(owner.HandZone.Count == hand && owner.DeckZone.Count == deckCount, phase + " keeps hand and deck sizes");
                Core2026Proof.Check(dealt.Length == tossed.Length, phase + " replaces every card");
                Core2026Proof.Check(tossed.All(card => card.Zone == owner.DeckZone), phase + " shuffles the replaced cards back");
                Core2026Proof.Check(dealt.All(card => !singleTossed.Contains(card.Card.Id)), phase + " never deals a replaced singleton back");
                replaced += tossed.Length;
                singletons += singleTossed.Count;
            }
            game.MainBegin();
            Core2026Proof.Check(game.Step == Step.MAIN_ACTION, $"mulligan order seed {seed}: reaches the first turn");
        }
        Console.WriteLine($"PASS mulligan deals {replaced} replacements before shuffling back ({singletons} singletons)");
    }
}
