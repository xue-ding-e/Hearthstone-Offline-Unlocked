using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Tasks.PlayerTasks;

// One worker plays its assigned games sequentially. Engine and inference caches are process-local.
internal static class ClassicBench
{
    private static void AuditPass(Game game, DeckStyle style, string key, StreamWriter trace)
    {
        var seat = game.CurrentPlayer;
        var fair = FairBotState.Create(game, seat.PlayerId, 17, style,
            new FairOptions { TrackOwnDeck = true, RemoveOpponentSecrets = true, MaterializeOwnDeckTriggers = true });
        var result = LethalSolver.Find(fair, 12000);
        if (result.Outcome != LethalOutcome.Found || result.Line.Count == 0 || result.Line[0].Type == PlayerTaskType.END_TURN) return;
        var pass = game.CloneExact();
        if (pass.Process(EndTurnTask.Any(pass.CurrentPlayer)) && pass.ControllerById(seat.Id).PlayState == PlayState.WON) return;
        var replay = game.CloneExact();
        foreach (var action in result.Line) {
            var task = replay.CurrentPlayer.Options().FirstOrDefault(t => action.Equals(BotAction.From(t)));
            if (task == null || !replay.Process(task)) return;
            if (replay.State == State.COMPLETE) break;
        }
        if (replay.ControllerById(seat.Id).PlayState == PlayState.WON)
            trace.WriteLine(key + "\tconfirmed-pass-lethal\t" + game.Turn + "\t" + seat.PlayerId + "\t" + string.Join(" ", result.Line));
    }

    internal static void Run(string schedule, string recipes, string log, bool audit)
    {
        if (LocalDecks.ClassicCards.Value.Length == 0)
            throw new InvalidOperationException("Set SOLOSTONE_CLASSIC_MATCH_CACHE to the installed Classic catalog before benchmarking.");
        var library = NpcDeckLibrary.Parse(Program.Data("classic-decks-v1.json"));
        var decks = library.Decks.ToDictionary(d => d.Id);
        foreach (var line in File.ReadLines(recipes)) {
            var fields = line.Split('\t');
            var adapted = NpcDeckLibrary.BudgetRecipe(decks[fields[0]], fields[1].Split(' '));
            decks.Add(adapted.Id, adapted);
        }
        var population = decks.Values.Select(d => new PopulationDeck(d.Id, LocalDecks.HeroClass(d.Hero), d.ExpandedCardIds()))
            .Concat(LocalDecks.ClassicStarters.Select(d => new PopulationDeck(d.Id, LocalDecks.HeroClass(d.Hero), d.CardIds))).ToArray();
        NpcWorldHooks.ClassicPopulation = () => population;
        var tiers = SkillCatalog.Parse(Program.Data("skills-v1.json")).Tiers.ToDictionary(s => s.Id);
        using (var trace = new StreamWriter(log + ".actions"))
        using (var output = new StreamWriter(log)) {
            output.AutoFlush = true;
            foreach (var line in File.ReadLines(schedule)) {
                var fields = line.Split('\t');
                int turn = 0, moves = 0, fallbacks = 0;
                var diagnostics = new List<string>();
                string result;
                try {
                    var pair = new[] { decks[fields[1]], decks[fields[2]] };
                    int seed = int.Parse(fields[3]);
                    var skill = tiers[fields[4]];
                    var lists = pair.Select(d => NpcDeckLibrary.ToLocalDeck(d, d.Name).Build()).ToArray();
                    var game = new Game(new GameConfig { FormatType = FormatType.FT_CLASSIC, PoolFormat = GenerationFormat.Classic,
                        Player1HeroClass = LocalDecks.HeroClass(pair[0].Hero), Player2HeroClass = LocalDecks.HeroClass(pair[1].Hero),
                        Player1Deck = lists[0], Player2Deck = lists[1], StartPlayer = 1, Shuffle = true, RandomSeed = seed,
                        SkipMulligan = false, History = true, Logging = false, EnableCorpses = false });
                    var plans = pair.Select(AutoDeckPlan.Derive).ToArray();
                    var profiles = pair.Select(d => new NpcProfile(d.Id, 1, d.Name, d.Id, null, 0,
                        NpcCatalog.All[0].Personality, skill.Budget, d.EffectivePlanId, fixes: new AiFixes().ForSoftmax(skill.Temperature))).ToArray();
                    var pilots = profiles.Select((p, i) => SkilledPilot.Wrap(p, skill, seed, plans[i])).ToArray();
                    var indices = new int[2];
                    game.StartGame();
                    var seats = new[] { game.Player1, game.Player2 };
                    for (int i = 0; i < seats.Length; i++) {
                        var seat = seats[i];
                        var view = new MulliganView(seat.Choice.Choices.Select(id => new MulliganCard(id,
                            game.IdEntityDic[id].Card.Id, game.IdEntityDic[id].Card.Cost)), seat != game.FirstPlayer,
                            pair[i].ExpandedCardIds(), seat.Opponent.Hero.Card.Class);
                        var policy = new SkilledMulligan(plans[i], skill, StableSeed.Derive(seed, SkilledPilot.StableHash(profiles[i].Id), 0x4D554C));
                        if (!game.Process(ChooseTask.Mulligan(seat, BotDriver.Mulligan(view, policy).ToList())))
                            throw new InvalidOperationException("mulligan rejected");
                    }
                    if (game.Step == Step.BEGIN_MULLIGAN) game.MainBegin();
                    while (game.State != State.COMPLETE && game.Turn <= 100 && moves < 1500) {
                        var seat = game.CurrentPlayer;
                        int i = seat == seats[0] ? 0 : 1;
                        turn = game.Turn;
                        var pilot = pilots[i];
                        var decision = BotDriver.Decide(game, seat.PlayerId, NpcDeckLibrary.StyleFor(pair[i].Tags.Archetype),
                            v => pilot.DecidePilot(v, new GoldenContext(turn, indices[i], unchecked(997 * turn + indices[i] * 31), profiles[i])),
                            ref indices[i], pilot.Options);
                        if (decision.Trace.FallbackReason != null) {
                            fallbacks++;
                            if (diagnostics.Count < 8) diagnostics.Add(turn + "/" + i + " " + decision.Trace.FallbackReason);
                        }
                        trace.WriteLine(string.Join("\t", fields[0], turn, i + 1, seat.BaseMana - seat.UsedMana,
                            seat.Hero.Health, seat.Opponent.Hero.Health, decision.Task.PlayerTaskType,
                            decision.Task.Source?.Card.Id, decision.Task.Target?.Card.Id, decision.Trace.Kind));
                        if (audit && decision.Task.PlayerTaskType == PlayerTaskType.END_TURN)
                            AuditPass(game, NpcDeckLibrary.StyleFor(pair[i].Tags.Archetype), fields[0], trace);
                        if (!game.Process(decision.Task)) throw new InvalidOperationException("rejected " + decision.Task);
                        moves++;
                    }
                    result = game.State != State.COMPLETE ? "unfinished" : seats[0].PlayState == PlayState.WON ? "P1"
                        : seats[1].PlayState == PlayState.WON ? "P2" : "tie";
                } catch (Exception ex) { result = "error"; diagnostics.Add(ex.ToString()); }
                output.WriteLine(line + "\t" + result + "\t" + turn + "\t" + moves + "\t" + fallbacks + "\t" +
                    string.Join("; ", diagnostics).Replace('\n', ' ').Replace('\r', ' ').Replace('\t', ' '));
                trace.Flush();
            }
        }
    }
}
