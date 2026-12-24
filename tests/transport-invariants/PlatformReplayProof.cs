using System.Reflection;
using System.Text.Json;
using SabberStoneCore.Enums;
using SabberStoneCore.Model.Decisions;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using SoloStone.Server.Core;
using SoloStone.Server.Protocol;
using SoloStone.Server.Rules;
using EngineGame = SabberStoneCore.Model.Game;
using Controller = SabberStoneCore.Model.Entities.Controller;
using EngineZone = SabberStoneCore.Enums.Zone;

namespace TransportInvariants;

// Operator-side only. A private journal never leaves this machine. Each native view has an independent
// engine and sends through the installed client's serializer and the ordinary ClientModel observer.
internal static class PlatformReplayProof
{
    private static void Require(bool test, string message)
    {
        if (!test) throw new InvalidDataException(message);
    }

    internal static int Run(string input, bool prefix = false)
    {
        string[] files = Directory.Exists(input) ? Directory.GetFiles(input, "*.jsonl").Order().ToArray() : [input];
        Require(files.Length > 0, "No platform journals");
        var catalog = new RulesetCatalog();
        int packets = 0, steps = 0, failures = 0;
        var kinds = new HashSet<ClientActionKind>();
        var cards = new HashSet<string>();
        foreach (string path in files)
        {
            var replay = MatchJournal.Verify(path, catalog, requireResult: !prefix);
            string[] lines = File.ReadAllLines(path);
            var head = JsonSerializer.Deserialize<MatchHeader>(lines[0], ProtocolJson.Options);
            var rows = lines.Skip(1).Select(line => JsonSerializer.Deserialize<ReplayRecord>(line, ProtocolJson.Options)).ToArray();
            int both = 0;
            bool passed = true;
            foreach (int local in new[] { 1, 2 })
            {
                try
                {
                    var native = new Viewer(head, local);
                    native.CheckView(0);
                    ReplayRecord pending = null;
                    long revision = head.OpeningProofs[^1].Revision;
                    foreach (var row in rows)
                    {
                        kinds.Add(row.Action.Kind);
                        if (row.Action.Kind == ClientActionKind.Mulligan)
                        {
                            if (pending == null) { pending = row; continue; }
                            // The authoritative barrier processes both confirmations in absolute seat order.
                            foreach (var pick in new[] { pending, row }.OrderBy(record => record.Seat)) native.Play(pick, cards);
                            pending = null;
                        }
                        else native.Play(row, cards);
                        native.CheckView(row.Seq);
                        if (row.NewProof != null) revision = row.NewProof.Revision;
                        var committed = replay.Inspect(true, checked((int)revision)).Receipt;
                        Require(committed.Version <= row.VersionAfter &&
                            SoloStone.DeckProofs.EngineDeckOrder.Read(native.Game).SameAs(committed.Order),
                            $"deck order differs at step {row.Seq}");
                    }
                    var final = replay.BuildSnapshot(local);
                    Require((prefix ? (native.Game.State == State.COMPLETE) == (final.Phase == "finished") : native.Game.State == State.COMPLETE) &&
                        native.Game.Turn == final.Turn &&
                        native.Winner == final.WinnerSeat, "terminal state differs");
                    if (prefix)
                    {
                        int aliases = native.Game.IdEntityDic.Select(pair => pair.Key).Count(id => native.Session.Client.WireId(id) != id);
                        int publicAliases = new[] { native.Game.Player1, native.Game.Player2 }
                            .SelectMany(p => p.BoardZone.Slots).Count(card => native.Session.Client.WireId(card.Id) != card.Id);
                        Console.WriteLine($"Verified prefix seat={local} phase={final.Phase} aliases={aliases} boardAliases={publicAliases}");
                    }
                    both += native.Session.Packets.Count;
                }
                catch (Exception error)
                {
                    Console.Error.WriteLine($"FAIL {head.MatchId} seat {local}: {error.Message}");
                    failures++;
                    passed = false;
                }
            }
            if (!passed) continue;
            packets += both;
            steps += rows.Length;
            Console.WriteLine($"PASS native platform {(prefix ? "prefix" : "complete")} {head.Mode} decisions={rows.Length} seats=2 packets={both}");
        }
        Require(failures == 0, $"{failures} native views failed");
        Console.WriteLine($"NATIVE PLATFORM {(prefix ? "PREFIX " : "")}PASS games={files.Length} decisions={steps} packets={packets} " +
            $"cards={cards.Count} actions={string.Join(",", kinds)}");
        return 0;
    }

    // Knowledge is scoped to one public actor and one stay outside the deck. A new actor with
    // the same id after a reset, a copy of the card, and a redraw are not evidence of a return.
    private sealed record PublicActor(string Definition, ClientEntity Actor, int DeckEntries)
    {
        internal bool Matches(string definition, ClientEntity actor) =>
            Definition == definition && ReferenceEquals(Actor, actor) && DeckEntries == actor.DeckEntries;
    }

    internal static void CheckReturnPrivacy()
    {
        var first = new ClientEntity { Id = 70, DeckEntries = 1 };
        var known = new PublicActor("END_025", first, first.DeckEntries);
        Require(known.Matches("END_025", first), "known return rejected");
        Require(!known.Matches("CS2_182", first), "a new printing inherited a public identity");
        Require(!known.Matches("END_025", new ClientEntity { Id = 70, DeckEntries = 1 }),
            "a recreated actor inherited a public identity");
        first.DeckEntries++;
        Require(!known.Matches("END_025", first), "a shuffled card inherited a public identity");
    }

    private sealed class Viewer
    {
        private readonly NativeMatch match;
        private readonly Dictionary<int, PublicActor> known = [];
        internal readonly NativeSession Session;
        internal EngineGame Game => match.Game;
        internal int? Winner => Game.Player1.PlayState == PlayState.WON ? 1 : Game.Player2.PlayState == PlayState.WON ? 2 : null;

        internal Viewer(MatchHeader setup, int seat)
        {
            var game = SabberStoneRuleEngine.Start(RulesetCatalog.Format(setup.Mode), setup.Seed, setup.First, setup.Second).Game;
            match = new NativeMatch((id, packet) => Session.Receive(id, packet));
            // Use the same native local-seat identity mapping as the existing handover mode. There is no seat swap.
            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
            typeof(NativeMatch).GetField("localSeat", flags).SetValue(match, seat);
            typeof(NativeMatch).GetField("hotSeat", flags).SetValue(match, true);
            typeof(NativeMatch).GetProperty(nameof(NativeMatch.Game)).SetValue(match, game);
            Session = new NativeSession(match);
            Session.History.RequireCorrelation = true;
            Session.Flush();
        }

        internal void Play(ReplayRecord row, HashSet<string> cards)
        {
            var who = row.Seat == 1 ? Game.Player1 : Game.Player2;
            var input = row.Action;
            try
            {
                PlayerTask task;
                if (input.Kind == ClientActionKind.Concede) task = ConcedeTask.Any(who);
                else if (input.Kind == ClientActionKind.Mulligan)
                    task = ChooseTask.Mulligan(who, who.Choice.Choices.Except(input.MulliganEntityIds).ToList());
                else if (input.Kind == ClientActionKind.Choose) task = ChooseTask.Pick(who, input.ChoiceEntityId);
                else
                {
                    var choice = Game.GetPendingDecisions().Single(d => d.ControllerId == who.Id);
                    var branch = choice.Options.First(o => input.Matches(SabberStoneRuleEngine.Map(o)));
                    task = who.Options()[branch.OptionId];
                }
                if (input.Kind != ClientActionKind.Concede) Session.PublishDecision(who);
                if (input.Kind == ClientActionKind.PlayCard)
                {
                    cards.Add(task.Source.Card.Id);
                    if (!task.Source.Card.IsSecret &&
                        Session.Client.Entities.TryGetValue(match.WireReturnId(task.Source.Id), out var actor))
                        known[task.Source.Id] = new(task.Source.Card.Id, actor, actor.DeckEntries);
                }
                Session.History.Step = checked((int)row.Seq);
                Session.Process(task);
            }
            catch (Exception error)
            {
                throw new InvalidOperationException($"decision {row.Seq}, {input.Kind}: {error.Message}", error);
            }
        }

        internal void CheckView(long step)
        {
            var owner = match.LocalSeatController;
            var other = match.OtherSeatController;
            foreach (var card in owner.HandZone)
            {
                int wire = match.WireReturnId(card.Id);
                Require(Session.Client.Entities.TryGetValue(wire, out var seen)
                    && seen.Get(GameTag.ZONE) == (int)EngineZone.HAND && seen.Get(GameTag.CONTROLLER) == owner.PlayerId
                    && seen.CardId == match.TransportCardId(card.Id, Invariants.PrintedIdentity(card.Card)), $"hand mismatch #{card.Id} at {step}");
            }
            foreach (var (id, prior) in known.ToArray())
                if (!Game.IdEntityDic.TryGetValue(id, out var entry) || entry.Zone?.Type == EngineZone.DECK ||
                    !Session.Client.Entities.TryGetValue(match.WireReturnId(id), out var current) ||
                    !prior.Matches(entry.Card.Id, current)) known.Remove(id);
            foreach (var card in other.HandZone)
            {
                Require(Session.Client.Entities.TryGetValue(match.WireReturnId(card.Id), out var item)
                    && item.Get(GameTag.ZONE) == (int)EngineZone.HAND && item.Get(GameTag.CONTROLLER) == other.PlayerId
                    && (string.IsNullOrEmpty(item.CardId) || known.ContainsKey(card.Id) &&
                        item.CardId == match.TransportCardId(card.Id, Invariants.PrintedIdentity(card.Card))), $"opposing hand mismatch #{card.Id} at {step} zone={item?.Get(GameTag.ZONE)} controller={item?.Get(GameTag.CONTROLLER)} visible={item?.CardId ?? "(missing)"} engine={card.Card.Id}");
            }
            foreach (var side in new[] { owner, other })
            foreach (var unit in side.BoardZone.Slots)
            {
                Require(Session.Client.Entities.TryGetValue(match.WireReturnId(unit.Id), out var item)
                    && item.Get(GameTag.ZONE) == (int)EngineZone.PLAY && item.Get(GameTag.CONTROLLER) == side.PlayerId
                    && item.CardId == match.TransportCardId(unit.Id, Invariants.PrintedIdentity(unit.Card)), $"board mismatch #{unit.Id} at {step}");
                // A summoned token that is bounced was public too, even without a PlayCard action.
                known[unit.Id] = new(unit.Card.Id, item, item.DeckEntries);
            }
            // A replayed or auto-cast spell can be public before returning on a later turn.
            // Require both a completed engine cast and an independently named graveyard actor.
            foreach (var cast in Game.HistoryFacts.Query.Casts())
            {
                if (cast.Outcome != SabberStoneCore.Model.HistoryCastOutcome.Completed || !cast.DefinitionKnown ||
                    !Game.IdEntityDic.TryGetValue(cast.EntityId, out var spell) ||
                    spell.Zone?.Type != EngineZone.GRAVEYARD || spell.Card.IsSecret || spell.Card.AssetId != cast.DbfId ||
                    !Session.Client.Entities.TryGetValue(match.WireReturnId(spell.Id), out var seen) ||
                    seen.Get(GameTag.ZONE) != (int)EngineZone.GRAVEYARD ||
                    seen.CardId != match.TransportCardId(spell.Id, Invariants.PrintedIdentity(spell.Card))) continue;
                known[spell.Id] = new(spell.Card.Id, seen, seen.DeckEntries);
            }
            if (step == 0)
                foreach (var card in owner.DeckZone.Concat(other.DeckZone))
                    Require(!Session.Client.Entities.TryGetValue(match.WireReturnId(card.Id), out var item)
                        || string.IsNullOrEmpty(item.CardId), "opening deck identity exposed");
        }
    }
}
