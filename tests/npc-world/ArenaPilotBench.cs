using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Decisions;
using SabberStoneCore.Tasks.PlayerTasks;

// One process per shard. The second encounter is the fixed control in both seat orders.
internal static class ArenaPilotBench
{
    internal static void Run(int start, int count, string prefix, string mode)
    {
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
        Program.Require(start >= 0 && count > 0 && start <= int.MaxValue - count - 90000, "pilot seed range");
        Program.Require(new[] { "base", "pair", "play", "both" }.Contains(mode), "pilot mode");
        var arena = ArenaDeckCatalog.Parse(Program.Data("arena-decks-v1.json")).Keep(_ => true);
        var ranked = NpcDeckLibrary.Parse(Program.Data("decks-v1.json"));
        var world = NpcWorld.Generate(new NpcWorldCatalogs(arena.MergeInto(ranked),
            SkillCatalog.Parse(Program.Data("skills-v1.json")), PersonalityCatalog.Parse(Program.Data("personalities-v1.json")),
            NpcNotables.Parse(Program.Data("notables-v1.json")), NpcNameTables.Parse(Program.Data("names-v1.json")),
            NpcCosmeticPool.Parse(Program.Data("cosmetics-v1.json"))));
        var population = arena.Library.ArenaPopulation();
        NpcWorldHooks.ArenaPopulation = () => population;
        var queue = new ArenaMatchmaker(world, arena);
        var levels = new[] { NpcDifficulties.Easy, NpcDifficulties.Medium, NpcDifficulties.Hard };
        using (var games = new StreamWriter(prefix + ".games") { AutoFlush = true })
        using (var trace = new StreamWriter(prefix + ".moves"))
        {
            games.WriteLine("seed\tseat\tlevel\twins\tnpc\tskill\tdeck\tcontrol\tresult\tturn\tmoves\tfallbacks\topeningChanged\tqueue\tlosses\trating");
            trace.WriteLine("seed\tseat\tturn\tplayer\tms\ttask\tsource\ttarget\tkind\tfallback\tbest\tclose\tspread\tstyle\tchanged\tloss\tguard\topportunity\tacted\toriginal\tpreferred\tsearchFallback");
            for (int seed = start; seed < start + count; seed++)
            {
                var level = levels[seed % 3];
                bool underground = seed / 3 % 2 != 0;
                int record = seed / 6;
                int cap = underground ? 12 : 5;
                int wins = record % cap, losses = record / cap % (underground ? 3 : 2);
                int rating = 1050 + 200 * ((record + record / cap) % 3);
                ArenaRequest Request(int offset) => new ArenaRequest(offset + seed, wins + losses, wins, losses,
                    null, null, level, rating, underground);
                var a = queue.Choose(Request(70000), mode == "pair" || mode == "both", mode == "play" || mode == "both");
                var b = queue.Choose(Request(90000), false, false);
                for (int swap = 0; swap < 2; swap++)
                {
                    var pair = swap == 0 ? new[] { a, b } : new[] { b, a };
                    Play(pair, seed, swap, level.Id, Request(70000), games, trace);
                    trace.Flush();
                }
            }
        }
    }

    private static void Play(NpcEncounter[] pair, int seed, int swap, string level, ArenaRequest request, StreamWriter games, StreamWriter trace)
    {
        var lists = pair.Select(e => NpcDeckLibrary.ToLocalDeck(e.Deck, e.Deck.Name).Build()).ToArray();
        var game = new Game(new GameConfig {
            Player1HeroClass = LocalDecks.HeroClass(pair[0].Deck.Hero), Player2HeroClass = LocalDecks.HeroClass(pair[1].Deck.Hero),
            Player1Deck = lists[0], Player2Deck = lists[1], EnableCorpses = true,
            StartPlayer = StableSeed.ApplyFirstPlayerRules(1, lists[0].Select(c => c.Id), lists[1].Select(c => c.Id)),
            Shuffle = true, RandomSeed = 7139 + seed,
            SkipMulligan = false, History = true, Logging = false });
        var plans = pair.Select(e => AutoDeckPlan.Derive(e.Deck)).ToArray();
        var profiles = new NpcProfile[2];
        var pilots = new IGoldenPilot[2];
        var indices = new int[2];
        bool openingChanged = false;
        game.StartGame();
        var seats = new[] { game.Player1, game.Player2 };
        for (int i = 0; i < 2; i++)
        {
            NpcWorldRuntime.Begin(pair[i]);
            var p = profiles[i] = NpcWorldRuntime.Active.Profile;
            Program.Require(p.Budget.Brain.ReplyPrior == ReplyPrior.Arena, "Arena prior");
            pilots[i] = NpcWorldRuntime.DecoratePilot(p, new GoldenPilot(p, plans[i]));
            var policy = NpcWorldRuntime.MulliganFor(p, plans[i]) ?? new DeckPlanMulligan(plans[i]);
            NpcWorldRuntime.End();
            var seat = seats[i];
            var view = new MulliganView(seat.Choice.Choices.Select(id => new MulliganCard(id,
                game.IdEntityDic[id].Card.Id, game.IdEntityDic[id].Card.Cost)), seat != game.FirstPlayer,
                pair[i].Deck.ExpandedCardIds(), seat.Opponent.Hero.Card.Class);
            var kept = BotDriver.Mulligan(view, policy).ToList();
            if (i == swap)
            {
                var control = new SkilledMulligan(plans[i], pair[i].Skill, pair[i].MatchSeed);
                openingChanged = !new HashSet<int>(kept).SetEquals(control.Keep(view));
            }
            Program.Require(game.Process(ChooseTask.Mulligan(seat, kept)), "mulligan");
        }
        if (game.Step == Step.BEGIN_MULLIGAN) game.MainBegin();
        int moves = 0, fallbacks = 0;
        while (game.State != State.COMPLETE && game.Turn <= 100 && moves < 1500)
        {
            var pending = game.GetPendingDecisions().FirstOrDefault();
            var seat = pending == null ? game.CurrentPlayer : seats.Single(s => s.Id == pending.ControllerId);
            int i = seat == seats[0] ? 0 : 1;
            var pilot = pilots[i];
            int close = 0, spread = 0;
            double score = 0;
            bool changed = false;
            double loss = 0;
            bool opportunity = false;
            BotAction before = null, after = null;
            string original = null, preferred = null;
            TurnSearchTrace.Finalists = (best, lines, chosen, comparable, facts) => {
                // A skill mistake can trigger another planner search on the same decision.
                // Keep the first preference change, even if a later search has no alternatives.
                if (changed) return;
                changed = chosen != best;
                close = spread = 0;
                loss = best.Value - chosen.Value;
                score = best.Value;
                if (!ArenaPlay.Eligible(best)) return;
                var near = lines.Where(l => ArenaPlay.Eligible(l) && Math.Abs(l.Value - score) <= 3).ToArray();
                close = near.Select(l => l.Actions[0]).Distinct().Count();
                opportunity |= comparable && close > 1;
                if (changed)
                {
                    before = best.Actions[0];
                    after = chosen.Actions[0];
                    string Describe(BotAction action)
                    {
                        var card = facts.Own.Hand.Concat(facts.Own.Board).FirstOrDefault(c => c.EntityId == action.Source);
                        var target = facts.Opponent.Board.FirstOrDefault(c => c.EntityId == action.Target);
                        return action.Type + "/" + card?.CardId + "/" +
                            (action.Target == facts.Opponent.Hero.EntityId ? "face" : target?.CardId);
                    }
                    original = Describe(before);
                    preferred = Describe(after);
                }
                spread = near.Max(l => l.HandIds.Length) - near.Min(l => l.HandIds.Length);
            };
            var watch = Stopwatch.StartNew();
            (PlayerTask Task, DriverTrace Trace) decision;
            string searchFallback = null;
            try
            {
                decision = BotDriver.Decide(game, seat.PlayerId, NpcDeckLibrary.StyleFor(pair[i].Deck.Tags.Archetype),
                    v => {
                        var result = pilot.Decide(v, new GoldenContext(game.Turn, indices[i], unchecked(997 * game.Turn + indices[i] * 31), profiles[i]));
                        searchFallback = result.SearchInfo?.FallbackWhy ?? result.FallbackReason;
                        return result.ToPilotDecision();
                    },
                    ref indices[i], ((IGoldenPilotHost)pilot).Options);
            }
            finally { TurnSearchTrace.Finalists = null; }
            watch.Stop();
            Program.Require(!changed || loss >= 0 && loss <= 3, "Arena preference score bound");
            if (searchFallback != null || decision.Trace.FallbackReason != null) fallbacks++;
            bool acted = changed && !before.Equals(after) && searchFallback == null && decision.Trace.FallbackReason == null &&
                after.Equals(BotAction.From(decision.Task));
            trace.WriteLine(string.Join("\t", seed, swap, game.Turn, i, watch.Elapsed.TotalMilliseconds,
                decision.Task.PlayerTaskType, decision.Task.Source?.Card.Id ?? BotAction.From(decision.Task).ToString(), decision.Task.Target?.Card.Id,
                decision.Trace.Kind, decision.Trace.FallbackReason, score, close, spread,
                profiles[i].Arena?.Style, changed, loss, (pilot as GuardedSkilledPilot)?.DisabledReason,
                opportunity, acted, original, preferred, searchFallback));
            if (decision.Task is ChooseTask choice && pending != null)
                Program.Require(game.TryAnswer(new DecisionAnswer(pending.Id, pending.ControllerId, choice.Choices), out var error), "choice " + error);
            else Program.Require(game.Process(decision.Task), "action rejected " + decision.Task.PlayerTaskType);
            moves++;
        }
        Program.Require(game.State == State.COMPLETE, "unfinished game");
        var subject = pair[swap];
        games.WriteLine(string.Join("\t", seed, swap, level, request.Wins, subject.Npc.Id, subject.Skill.Id, subject.Deck.Id,
            pair[1 - swap].Deck.Id, seats[swap].PlayState, game.Turn, moves, fallbacks, openingChanged,
            request.RedraftOnLoss ? "Underground" : "Regular", request.Losses, request.PlayerRating));
    }
}
