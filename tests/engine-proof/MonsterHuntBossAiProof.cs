using System.Text.Json;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Tasks.PlayerTasks;

internal static class MonsterHuntBossAiProof
{
    private static readonly int[] PairingsByRound = { 12, 32, 16, 60, 4, 36, 8, 4 };

    internal static void Run(string[] args)
    {
        int first = args.Length == 0 ? 1 : int.Parse(args[0]);
        int last = args.Length < 2 ? 9 : int.Parse(args[1]);
        if (args.Length > 2 || first < 1 || last < first || last > 9)
            throw new ArgumentException("Expected a round range from 1 to 9, with 9 for Hagatha.");

        if (NpcWorldJson.Parser == null) NpcWorldJson.Parser = text => MiniJSON.Json.Deserialize(text);
        for (int round = first; round <= Math.Min(last, 8); round++)
            MonsterHuntRound1Proof.VerifyBossPairings(round, round, PairingsByRound[round - 1], auditFairView: true);
        if (last == 9) VerifyHagatha();
    }

    private static void VerifyHagatha()
    {
        using var content = JsonDocument.Parse(File.ReadAllText("data/runs/gil-v1.json"));
        var finale = content.RootElement.GetProperty("bonusChallenge");
        var playerDeck = Deck(finale.GetProperty("playerDeck"));
        var bossDeck = Deck(finale.GetProperty("bossDeck"));
        string playerHero = finale.GetProperty("hero").GetString();
        string bossHero = finale.GetProperty("bossHero").GetString();
        string[] swaps = finale.GetProperty("playerHand").EnumerateArray().Select(card => card.GetString()).ToArray();
        var huntersSeen = new HashSet<string>(StringComparer.Ordinal);
        foreach (int seed in new[] { 171, 172, 173, 174 })
        {
            var game = new Game(new GameConfig {
                Player1HeroCard = Cards.FromId(playerHero), Player2HeroCard = Cards.FromId(bossHero),
                Player1Deck = playerDeck.Select(Cards.FromId).ToList(), Player2Deck = bossDeck.Select(Cards.FromId).ToList(),
                Player1StartingHand = swaps,
                Player1StartingHealth = finale.GetProperty("playerHealth").GetInt32(),
                Player2StartingHealth = finale.GetProperty("bossHealth").GetInt32(),
                Player2StartingMana = finale.GetProperty("bossStartingMana").GetInt32(),
                StartPlayer = 1, SkipCoin = true, Shuffle = true, RandomSeed = seed,
                FormatType = FormatType.FT_WILD, PoolFormat = GenerationFormat.Wild, EnableCorpses = true,
                History = false, Logging = false
            });
            var encounter = new EncounterSpec { PlayerHero = playerHero, PlayerDeck = playerDeck,
                NpcHero = bossHero, NpcDeck = bossDeck };
            MonsterHuntRound1Proof.PlayFight(game, encounter, "Hagatha seed " + seed, auditFairView: true,
                hunterAction: (hunter, action) =>
                {
                    huntersSeen.Add(hunter.Hero.Card.Id);
                    // The hunter bot can swap to Toki, undo the swap, then play Toki again indefinitely.
                    // Pass the turn when it wants to rewind. The separate Hagatha proof exercises live resets.
                    return action is HeroPowerTask && (action.Source?.Card.Id ?? hunter.Hero.HeroPower.Card.Id) == "GILA_900p"
                        ? EndTurnTask.Any(hunter) : action;
                });
            Console.WriteLine($"PASS Hagatha seed {seed}: {game.Player1.PlayState} ({game.Turn} turns)");
        }
        if (!huntersSeen.IsSupersetOf(swaps.Append(playerHero)))
            throw new InvalidOperationException("The Hagatha sweep did not reach every hunter phase.");
    }

    private static List<string> Deck(JsonElement entries) => entries.EnumerateArray()
        .SelectMany(card => Enumerable.Repeat(card.GetProperty("id").GetString(), card.GetProperty("count").GetInt32())).ToList();
}
