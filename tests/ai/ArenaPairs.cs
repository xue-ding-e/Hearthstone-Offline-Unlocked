using System.Text.Json;
using SabberStoneCore.Model.Decisions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

// Diagnostic only. Hold the inexpensive fallback pilot fixed on both sides.
internal static class ArenaPairs
{
    private record Entry(string Id, string Leader, CardClass Hero, Card[] Cards);

    private static Entry[] Read(string path)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        return doc.RootElement.GetProperty("decks").EnumerateArray().Select(d => new Entry(
            d.GetProperty("id").GetString(), d.GetProperty("legendaryGroup").GetString(), Enum.Parse<CardClass>(d.GetProperty("class").GetString()),
            d.GetProperty("cards").EnumerateArray().SelectMany(c => Enumerable.Repeat(
                Cards.FromId(c.GetProperty("id").GetString()), c.GetProperty("count").GetInt32())).ToArray())).ToArray();
    }

    internal static void Run(string candidate, string reference, string file, int pairs, int start)
    {
        if (start < 0 || pairs < 1 || start > int.MaxValue - pairs) throw new ArgumentOutOfRangeException(nameof(pairs));
        var a = Read(candidate);
        var b = Read(reference);
        using var output = new StreamWriter(file) { AutoFlush = true };
        output.WriteLine("pair,deck,reference,candidateSeat,first,result,turn,leader,played,questRewarded,forcedEnds,eshoReady");
        int failed = 0;
        for (int i = start; i < start + pairs; i++)
        {
            var left = a[i % a.Length];
            var right = b[(i * 73 + 31 + i / a.Length) % b.Length];
            foreach (int candidateSeat in new[] { 1, 2 })
            {
                var one = candidateSeat == 1 ? left : right;
                var two = candidateSeat == 1 ? right : left;
                int turn = 0, actions = 0, forcedEnds = 0;
                int? first = null;
                bool played = false, eshoReady = false;
                Spell quest = null;
                string result;
                try
                {
                    var game = new Game(new GameConfig {
                        Player1HeroClass = one.Hero, Player2HeroClass = two.Hero,
                        Player1Deck = one.Cards.ToList(), Player2Deck = two.Cards.ToList(),
                        StartPlayer = 1, Shuffle = true, SkipMulligan = true, RandomSeed = 7139 + i,
                        History = true, Logging = false });
                    game.StartGame();
                    first = game.FirstPlayer.PlayerId;
                    var candidatePlayer = candidateSeat == 1 ? game.Player1 : game.Player2;
                    for (int step = 0; step < 1000 && game.State != State.COMPLETE; step++)
                    {
                        if (turn != game.Turn) actions = 0;
                        turn = game.Turn;
                        if (game.Player1.Choice != null || game.Player2.Choice != null || game.Resolution.HasSuspendedEffect)
                        {
                            var pending = game.GetPendingDecisions().First();
                            var ids = pending.Options.Take(pending.MinSelections).Select(o => o.OptionId);
                            if (!game.TryAnswer(new DecisionAnswer(pending.Id, pending.ControllerId, ids), out var error))
                                throw new InvalidOperationException("Rejected choice " + error);
                            continue;
                        }
                        var options = game.CurrentPlayer.Options();
                        // Mirror NativeMatch.MaxBotActions and report every intervention separately.
                        var action = actions++ >= 128 ? options.FirstOrDefault(t => t.PlayerTaskType == PlayerTaskType.END_TURN) : null;
                        if (action != null) forcedEnds++;
                        else action = LocalBot.Choose(options);
                        if (action.Controller == candidatePlayer
                            && action.PlayerTaskType == PlayerTaskType.PLAY_CARD && action.Source?.Card.Id == left.Leader)
                        {
                            played = true;
                            if (left.Leader == "TLC_110")
                                eshoReady |= Card.MinionsShareRace(action.Controller.DeckZone.Select(c => c.Card));
                            quest = action.Source as Spell;
                        }
                        if (!game.Process(action))
                            throw new InvalidOperationException("Rejected " + action.PlayerTaskType);
                    }
                    result = game.State == State.COMPLETE ? candidatePlayer.PlayState.ToString() : "LIMIT";
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine($"pair {i} candidateSeat={candidateSeat} first={first} {ex}");
                    result = "ERROR";
                }
                if (result == "LIMIT" || result == "ERROR") failed++;
                output.WriteLine($"{i},{left.Id},{right.Id},{candidateSeat},{first},{result},{turn},{left.Leader},{played},{quest?.QuestState?.RewardedGeneration >= 0},{forcedEnds},{eshoReady}");
            }
        }
        if (failed > 0) throw new InvalidOperationException($"{failed} incomplete games");
    }
}
