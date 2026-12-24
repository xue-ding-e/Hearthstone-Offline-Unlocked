using System.Text.Json;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Decisions;
using SabberStoneCore.Tasks.PlayerTasks;
using EngineGame = SabberStoneCore.Model.Game;

// Regression test for an opponent AI bug from a live playtest (fixed 2026-10-27): on turn 10 the AI ended its turn
// early, never playing Nozdormu and skipping three free attacks on the enemy hero. The turn planner's beam kept only
// near-copies of one plan, so the line that plays the card and then attacks was cut before it was scored. The fix (the
// frontier selection in plugin/Npc/TurnPlanner.cs) keeps one line per distinct set of hand cards played. The test
// replays tests/fixtures/playtest/ai-frontier-turn10.jsonl from a pinned post-mulligan deck order and RNG state.
// It searches within a fixed 30,502-node budget and requires Nozdormu, all three attacks, an end turn and a score
// above the early end the playtest recorded.
internal static class AiFrontierProof
{
    internal static void Run()
    {
        var rows = File.ReadLines("tests/fixtures/playtest/ai-frontier-turn10.jsonl")
            .Select(line => JsonDocument.Parse(line).RootElement.Clone()).ToArray();
        var header = rows[0];
        LocalDeck Deck(string name)
        {
            var row = header.GetProperty(name);
            var boards = row.GetProperty("sideboards").EnumerateObject().Select(p => new LocalSideboard {
                Source = p.Name, Cards = p.Value.EnumerateArray().Select(c => c.GetString()).ToList() });
            return new LocalDeck(name, row.GetProperty("hero").GetString(),
                row.GetProperty("cards").EnumerateArray().Select(c => c.GetString()).ToArray()).WithSideboards(boards);
        }
        var human = Deck("humanDeck"); var npc = Deck("npcDeck");
        var h1 = Cards.FromId(human.Hero); var h2 = Cards.FromId(npc.Hero);
        var game = new EngineGame(new GameConfig { Player1Name = "Player", Player2Name = "fixture",
            Player1HeroClass = h1.Class, Player1HeroCard = h1, Player1Deck = human.Build(),
            Player2HeroClass = h2.Class, Player2HeroCard = h2, Player2Deck = npc.Build(),
            Player1Sideboards = human.Sideboards, Player2Sideboards = npc.Sideboards,
            RandomSeed = header.GetProperty("engineSeed").GetInt32(), FormatType = FormatType.FT_WILD,
            StartPlayer = 1, Shuffle = true, SkipMulligan = false, History = true, EnableCorpses = true, Logging = false,
            ReplayPools = HsSim.PoolSnapshots.ForReplay(header.GetProperty("poolHash").GetString()) });
        game.StartGame();
        foreach (var row in rows.Skip(1))
        {
            string kind = row.GetProperty("type").GetString();
            if (kind == "post-mulligan")
            {
                RestoreMulliganCheckpoint(game, row);
                continue;
            }
            if (kind == "main-begin") { if (game.Step == Step.BEGIN_MULLIGAN) game.MainBegin(); continue; }
            if (game.Step == Step.BEGIN_MULLIGAN && game.Player1.MulliganState == Mulligan.DONE && game.Player2.MulliganState == Mulligan.DONE)
                game.MainBegin();
            var owner = row.GetProperty("seat").GetInt32() == 1 ? game.Player1 : game.Player2;
            string action = row.TryGetProperty("action", out var a) ? a.GetString() : null;
            var pending = game.GetPendingDecisions().SingleOrDefault(d => d.ControllerId == owner.Id);
            if (pending != null && (kind == "mulligan" || action.StartsWith("CHOOSE:", StringComparison.Ordinal)))
            {
                int[] picks = row.GetProperty(kind == "mulligan" ? "keeps" : "choices").EnumerateArray().Select(p => p.GetInt32()).ToArray();
                Core2026Proof.Check(game.TryAnswer(new DecisionAnswer(pending.Id, pending.ControllerId, picks), out string error),
                    "recorded fixture choice succeeds: " + error);
            }
            else
            {
                PlayerTask task = owner.Options().Single(t => BotAction.From(t).ToString() == action);
                Core2026Proof.Check(game.Process(task), "recorded fixture action succeeds: " + action);
            }
        }
        int[] attackers = { 74, 99, 100 };
        var options = game.Player2.Options();
        Core2026Proof.Check(game.Turn == 10 && game.CurrentPlayer == game.Player2 &&
            game.Player2.BoardZone.Select(m => m.Id).SequenceEqual(attackers) &&
            options.Where(t => t.PlayerTaskType == PlayerTaskType.MINION_ATTACK && t.ActionTarget?.Id == 4)
                .Select(t => t.Source.Id).OrderBy(id => id).SequenceEqual(attackers) &&
            options.Any(t => t.PlayerTaskType == PlayerTaskType.PLAY_CARD && t.Source.Id == 65 && t.Source.Card.Id == "CATA_473"),
            "recorded turn has Nozdormu and the three legal face attacks");
        var budget = new Budget(280000, 70000, 4000, 14, 9, 160, 25, false, 45, 55);
        var personality = new Personality(0, 0, 0, 0, null, .5, 0, 0);
        var profile = new NpcProfile("fixture", 1, "fixture", "npc-pure-paladin", null, 21, personality, budget, "pure-paladin.v1");
        var plan = DeckPlans.ForId(profile.PlanId);
        var pilot = new GoldenPilot(profile, plan);
        var view = pilot.Options.FairViewFactory(game, 2, 10435, DeckStyle.Value);
        var job = TurnPlanner.Job(view, profile, plan, 10435, 30502, pilot.PublicInputs.OpponentPlayed, pilot.PublicInputs);
        while (!job.IsDone) job.StepNode();
        var line = job.Result.Line;
        Core2026Proof.Check(job.Result.Nodes <= 30502 && line.Any(a => a.Type == PlayerTaskType.PLAY_CARD && a.Source == 65)
            && attackers.All(id => line.Any(a => a.Type == PlayerTaskType.MINION_ATTACK && a.Source == id && a.Target == 4)),
            "bounded planner retains free attacks: " + string.Join(";", line));
        Core2026Proof.Check(line.Last().Type == PlayerTaskType.END_TURN && job.Result.Value > 132.797411067087,
            "complete improved plan scores above observed early end");
        Console.WriteLine("PASS AiFrontier: bounded live fixture retains Nozdormu and all three legal attacks");
    }

    private static void RestoreMulliganCheckpoint(EngineGame game, JsonElement row)
    {
        // Captured at e5728cd7. Full snapshots are tied to the engine build's module ID.
        // Preserve the live game's entities and history, but restore the order and RNG used by the remaining actions.
        var npc = game.Player2;
        var deck = npc.DeckZone.ToDictionary(card => card.Id);
        int[] order = row.GetProperty("deck").EnumerateArray().Select(id => id.GetInt32()).ToArray();
        Core2026Proof.Check(game.Step == Step.BEGIN_MULLIGAN && npc.MulliganState == Mulligan.DONE &&
            npc.HandZone.Select(card => card.Id).SequenceEqual(row.GetProperty("hand").EnumerateArray().Select(id => id.GetInt32())) &&
            order.Length == deck.Count && deck.Keys.ToHashSet().SetEquals(order),
            "recorded post-mulligan hand and deck membership");
        for (int i = 0; i < order.Length; i++)
            npc.DeckZone.SetEntity(i, deck[order[i]]);
        var rng = row.GetProperty("rng");
        game.Random.RestoreState(new RngState(rng.GetProperty("state0").GetInt64(), rng.GetProperty("state1").GetInt64(),
            rng.GetProperty("drawCount").GetInt64()));
    }
}
