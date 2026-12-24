using System.Net;
using PegasusGame;
using SabberStoneCore.Enums;
using SoloStone.Server.Protocol;
using SoloStone.Practice;
using SoloStone.MatchLab;
using SoloStone.MatchLink;
using static SoloStone.Server.Protocol.ProtocolMessageTypes;
using NativeHistory = PegasusGame.PowerHistory;
using EngineZone = SabberStoneCore.Enums.Zone;

namespace TransportInvariants;

// Real loopback sockets to an independent private operator process. Only the public verification key and
// the two player connections are available here. No seed, server state or private journal is used.
internal static class BoardLiveProof
{
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }

    private sealed class View(MatchClient client) : IDisposable
    {
        private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("solostone-view-");
        private BoardLink link;
        private BoardStamp stamp;

        public void Dispose() => directory.Delete(true);

        internal async Task SendGesture(BoardInputDto input, CancellationToken ct)
        {
            var gesture = new BoardGesture(stamp, input.Kind, input.OptionsId, input.Index, input.Target,
                input.Sub, input.Position, input.Picks ?? []);
            SeatChannel.SubmitBoard(directory.FullName, gesture);
            var move = link.PollBoard(Client.State, true) ?? throw new InvalidDataException("gesture rejected locally");
            await Client.SendAsync(BoardInput, move, ct);
        }
        internal readonly MatchClient Client = client;
        private readonly ClientModel model = new();
        private readonly Dictionary<int, int> boardActors = [];
        private EntityChoices choice;
        private AllOptions options;
        internal int Frames, Packets;

        internal async Task<ProtocolEnvelope> Until(string kind, CancellationToken ct)
        {
            while (true)
            {
                var msg = await Client.ReadAsync(ct);
                if (msg.Type == ProtocolMessageTypes.Error) throw new InvalidDataException($"seat={Client.Ready?.Seat} version={Client.State?.Version} {msg.Read<ErrorDto>().Code}");
                if (msg.Type == kind) return msg;
                Require(msg.Type is MatchReady or RoomInfo or EventBatch or PeerStatus or StateSnapshot, "unexpected message " + msg.Type);
            }
        }

        internal async Task ReadBoard(CancellationToken ct)
        {
            var frame = (await Until(BoardFrame, ct)).Read<SignedBoardDto>().Frame;
            model.ViewerSeat = Client.Ready.Seat;
            Require(frame.Sequence == ++Frames && frame.Seat == Client.Ready.Seat, "bad board sequence");
            link ??= new BoardLink(directory.FullName);
            link.Enqueue(frame, Client.Room.Mode);
            var local = SeatChannel.ReadBoard(directory.FullName);
            stamp = local.Stamp;
            Require(stamp.Match.ToString() == Client.Ready.MatchId && stamp.Seat == Client.Ready.Seat &&
                stamp.Sequence == frame.Sequence && stamp.Version == Client.State.Version, "wrong local board frame");
            var decoded = BoardPacketReader.Decode(local);
            SeatChannel.Acknowledge(directory.FullName, stamp);
            link.PollBoard(Client.State, true);
            foreach (var (_, packet) in decoded)
            {
                Packets++;
                switch (packet)
                {
                    case NativeHistory history:
                        model.Apply(history);
                        var faults = BoardActorInvariant.Inspect(model).ToArray();
                        Require(faults.Length == 0, $"board actors at {frame.Version} seat {frame.Seat}: {string.Join("; ", faults)}");
                        break;
                    case EntitiesChosen answer:
                        model.Apply(answer);
                        if (answer.PlayerId == frame.Seat) choice = null;
                        break;
                    case EntityChoices prompt:
                        if (prompt.PlayerId == frame.Seat) { choice = prompt; options = null; }
                        break;
                    case AllOptions actions:
                        options = actions; choice = null;
                        break;
                }
            }
            var state = Client.State;
            var view = state.PlayerView;
            if (Frames == 1)
            {
                Require(choice != null && choice.PlayerId == frame.Seat, "no opening choice");
                foreach (var e in model.Entities.Values)
                    if (e.Get(GameTag.ZONE) == (int)EngineZone.DECK || e.Get(GameTag.ZONE) == (int)EngineZone.HAND &&
                        e.Get(GameTag.CONTROLLER) != frame.Seat)
                        Require(string.IsNullOrEmpty(e.CardId), "opening privacy");
            }
            if (frame.Finished) return;
            foreach (var card in view.Hand)
                Require(model.Entities.TryGetValue(card.EntityId, out var e) &&
                    e.Get(GameTag.ZONE) == (int)EngineZone.HAND &&
                    e.Get(GameTag.CONTROLLER) == frame.Seat && !string.IsNullOrEmpty(e.CardId),
                    $"friendly hand mismatch at {frame.Version} entity {card.EntityId}");
            boardActors.Clear();
            foreach (var side in new[] { view.Own, view.Opponent })
            for (int slot = 0; slot < side.Board.Count; slot++)
            {
                var unit = side.Board[slot];
                // Returned burns keep the old actor private. The live observer has no access to the
                // operator's alias map. Match a fresh actor by its now-public printing, owner and slot.
                bool Live(ClientEntity e) => e.Get(GameTag.ZONE) == (int)EngineZone.PLAY &&
                    e.Get(GameTag.CONTROLLER) == unit.ControllerSeat && !string.IsNullOrEmpty(e.CardId);
                if (!(model.Entities.TryGetValue(unit.EntityId, out var entity) && Live(entity)))
                {
                    entity = model.Entities.Values.SingleOrDefault(e => e.Id > int.MaxValue - 100000 &&
                        Live(e) && e.Get(GameTag.ZONE_POSITION) == slot + 1 && e.CardId == unit.CardId);
                }
                Require(entity != null && !boardActors.ContainsValue(entity.Id),
                    $"board mismatch at {frame.Version} seat {frame.Seat} entity {unit.EntityId} slot {slot}");
                boardActors.Add(unit.EntityId, entity.Id);
            }
        }

        internal BoardInputDto Gesture(LegalActionDto move, int swaps)
        {
            if (move.Kind == ClientActionKind.Mulligan)
                return new("choice", choice.Id, Picks: choice.Entities.Skip(swaps).ToArray());
            if (move.Kind == ClientActionKind.Choose)
            {
                Require(choice?.PlayerId == Client.Ready.Seat && choice.Entities.Count != 0, "missing choice");
                int id = choice.Entities.Contains(move.ChoiceEntityId) ? move.ChoiceEntityId : choice.Entities[0];
                return new("choice", choice.Id, Picks: [id]);
            }
            Require(options != null, "missing native options");
            int keyword = move.Kind switch { ClientActionKind.Trade => 1720, ClientActionKind.Prepare => 4354, _ => 0 };
            int index = options.Options.FindIndex(o => move.Kind == ClientActionKind.EndTurn
                ? (int)o.Type_ == (int)OptionType.END_TURN
                : o.MainOption?.Id == move.SourceEntityId && o.MainOption.PowerKeyword == keyword);
            if (index < 0) return null;
            var option = options.Options[index];
            int sub = option.SubOptions.Count > 0 ? move.ChoiceEntityId - 1 : -1;
            if (option.SubOptions.Count > 0 && (sub < 0 || sub >= option.SubOptions.Count)) return null;
            int pos = 0;
            if (move.Kind == ClientActionKind.PlayCard && model.Entities.TryGetValue(move.SourceEntityId, out var source))
            {
                var type = (CardType)source.Get(GameTag.CARDTYPE);
                if (type is CardType.MINION or CardType.LOCATION) pos = move.Position + 1;
            }
            return new("option", options.Id, index, boardActors.GetValueOrDefault(move.TargetEntityId, move.TargetEntityId), sub, pos);
        }
    }

    internal static async Task<int> Run(string address, string trusted, int games)
    {
        var endpoint = IPEndPoint.Parse(address);
        Require(IPAddress.IsLoopback(endpoint.Address) && games is >= 1 and <= 200, "use a disposable loopback realm");
        var key = Convert.FromBase64String(File.ReadAllText(trusted).Trim());
        int packets = 0, frames = 0, inputs = 0, ordinary = 0;
        var kinds = new HashSet<ClientActionKind>();
        for (int game = 0; game < games; game++)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            var ct = timeout.Token;
            string[] rules = [PlayerFormats.Standard, PlayerFormats.Wild, PlayerFormats.Classic];
            await using var a = await MatchClient.ConnectAsync(endpoint, rules, ct, "native-observer-A");
            await using var b = await MatchClient.ConnectAsync(endpoint, rules, ct, "native-observer-B");
            using var firstView = new View(a);
            using var secondView = new View(b);
            View[] pair = [firstView, secondView];
            string[] modes = ["standard_casual", "wild_ranked", "standard_ranked", "classic_casual"];
            var available = modes.Where(m => a.Hello.RulesetIds.Contains(PlayerFormats.RulesetFor(m))).ToArray();
            string mode = available[game % available.Length];
            await a.SendAsync(Decks, new DeckListRequestDto(mode), ct);
            var decks = (await pair[0].Until(Decks, ct)).Read<DeckListDto>().Decks;
            var one = decks[(game * 5) % decks.Count];
            var two = decks[(game * 7 + 1) % decks.Count];
            Console.WriteLine($"START {game + 1} {mode} {one.Id} vs {two.Id}");
            await a.SendAsync(CreateMatch, new CreateMatchRequestDto(mode, "seat-a", "A", one.HeroId,
                one.Cards, PlayerFormats.RulesetFor(mode), Sideboards: one.Sideboards), ct);
            await pair[0].Until(StateSnapshot, ct);
            await b.SendAsync(JoinMatch, new JoinMatchRequestDto(a.Ready.MatchId, "seat-b", "B", two.HeroId,
                two.Cards, two.Sideboards, mode), ct);
            foreach (var view in pair)
            {
                await view.Until(StateSnapshot, ct);
                Require(view.Client.Room.BoardAvailable, "no native operator");
                await view.Client.AttachBoardAsync(key, ct);
                await view.ReadBoard(ct);
            }
            int step = 0;
            while (a.State.Phase != "finished")
            {
                Require(++step <= 700, "too many moves");
                int index = a.State.Phase == "mulligan" ? ((game + step) % 2) : a.State.ActiveSeat - 1;
                var actor = pair[index];
                var move = PracticePilot.Choose(actor.Client.State) ?? throw new InvalidDataException("missing legal move");
                var gesture = actor.Gesture(move, (game + index) % 3);
                if (gesture != null)
                {
                    kinds.Add(move.Kind);
                    await actor.SendGesture(gesture, ct);
                    inputs++;
                }
                else
                {
                    await actor.Client.SendAsync(ProtocolMessageTypes.Action, move.Intent(), ct);
                    ordinary++;
                }
                try
                {
                    await actor.ReadBoard(ct);
                    await pair[1 - index].ReadBoard(ct);
                    Require(a.State.Version == b.State.Version && a.State.PublicHash == b.State.PublicHash &&
                        a.State.WinnerSeat == b.State.WinnerSeat, "seats diverged");
                }
                catch (Exception error)
                {
                    throw new InvalidDataException($"step {step} seat {index + 1} kind={move.Kind} source={move.SourceEntityId} " +
                        $"target={move.TargetEntityId} pos={gesture?.Position} sub={gesture?.Sub}: {error.Message}", error);
                }
            }
            Require(a.State.EndReason == "game_over", "unexpected end reason");
            frames += pair.Sum(p => p.Frames);
            packets += pair.Sum(p => p.Packets);
            Console.WriteLine($"PASS live seat projections moves={step} packets={pair.Sum(p => p.Packets)}");
        }
        Require(kinds.Contains(ClientActionKind.Mulligan) && kinds.Contains(ClientActionKind.PlayCard) &&
            kinds.Contains(ClientActionKind.EndTurn), "native inputs not covered");
        Console.WriteLine($"LIVE BOARD PASS games={games} frames={frames} packets={packets} native={inputs} " +
            $"desktop={ordinary} kinds={string.Join(",", kinds)}");
        return 0;
    }
}
