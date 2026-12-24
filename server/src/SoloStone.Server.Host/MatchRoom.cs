using System.Security.Cryptography;
using SoloStone.Server.Core;
using SoloStone.Practice;
using SoloStone.Server.Protocol;
using SoloStone.Server.Rules;

namespace SoloStone.Server.Host;

internal sealed partial class MatchRoom
{
    private sealed class Seat(PlayerSeatSetup player)
    {
        internal readonly PlayerSeatSetup Player = player;
        internal readonly string Token = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        internal Peer? Peer;
        internal DateTimeOffset? Deadline;
    }

    private readonly object gate = new();
    private readonly RulesetCatalog catalog;
    private readonly MatchMode mode;
    private readonly IMatchLog? log;
    private readonly int reconnect;
    private readonly Seat?[] seats = new Seat?[2];
    private readonly RoomInfoDto info;
    private readonly Dictionary<string, PresetDto> presets = new(StringComparer.Ordinal);
    private readonly DeckDraft? draft;
    private readonly long seed = BitConverter.ToInt64(RandomNumberGenerator.GetBytes(sizeof(long)));
    private GameSession? game;
    private bool closed;
    private DateTimeOffset nextPractice;
    private int practiceSequence;
    private DateTimeOffset expires = DateTimeOffset.UtcNow.AddMinutes(15);

    internal Guid Id { get; } = Guid.NewGuid();
    internal string RulesetId => info.RulesetId;
    private long Version => game?.Version ?? 0;

    public MatchRoom(CreateMatchRequestDto create, RulesetCatalog catalog, RoomRulesDto platform, int reconnect, IMatchLog? log, IBoardFactory? projection)
    {
        this.catalog = catalog;
        this.log = log;
        this.projection = projection;
        this.reconnect = reconnect;
        if (create.ListedTitle != null)
        {
            if (string.IsNullOrWhiteSpace(create.ListedTitle) || create.ListedTitle.Length > 48
                || create.ListedTitle.Any(char.IsControl)) throw new MatchException("invalid_room_title");
            title = create.ListedTitle.Trim();
        }
        mode = MatchModeCodec.Parse(create.Mode);
        var identity = catalog.Identity(mode);
        if (create.RulesetId != identity.RulesetId) throw new MatchException("ruleset_mismatch");
        var policy = EffectivePolicy(mode, create.Rules, platform, catalog);
        if (create.Practice && (mode is not (MatchMode.StandardCasual or MatchMode.ClassicCasual)
            || title != null || policy.NeedsDraft())) throw new MatchException("practice_requires_casual");
        info = new(Id.ToString(), create.Mode, create.RulesetId, policy, identity.EngineBuild, identity.CardDataVersion, create.Practice, projection != null);
        var creator = new PlayerSeatSetup(create.PlayerId, create.DisplayName, create.HeroId, create.DeckCardIds, create.Sideboards);
        ValidatePlayer(creator);
        seats[0] = new Seat(creator);
        if (policy.HeroBanPick)
        {
            draft = new DeckDraft(RulesetCatalog.Heroes(mode).Except(policy.BannedHeroes!));
        }
        else if (policy.BanPick)
        {
            presets = catalog.Eligible(mode, policy).ToDictionary(p => p.Id, StringComparer.Ordinal);
            draft = new DeckDraft(presets.Keys);
        }
        else
        {
            game = new GameSession(Id, mode, RulesetId, seed, creator, catalog, log, policy);
            if (info.Practice)
            {
                var available = catalog.Eligible(mode, policy);
                if (available.Count == 0) throw new MatchException("no_practice_deck");
                var selected = available[RandomNumberGenerator.GetInt32(available.Count)];
                var bot = new PlayerSeatSetup("practice-" + Id.ToString("N"), "平台陪练",
                    selected.HeroId, selected.Cards, selected.Sideboards);
                game.Join(bot);
                seats[1] = new Seat(bot);
                nextPractice = DateTimeOffset.UtcNow.AddSeconds(1);
            }
        }
    }

    private static void ValidatePlayer(PlayerSeatSetup player)
    {
        if (!GameSession.ValidId(player.PlayerId)) throw new MatchException("invalid_player_id");
        if (string.IsNullOrWhiteSpace(player.DisplayName) || player.DisplayName.Length > 32
            || player.DisplayName.Any(char.IsControl)) throw new MatchException("invalid_display_name");
        if (player.DeckCardIds == null || player.DeckCardIds.Count > 40 || player.Sideboards?.Count > 4) throw new MatchException("invalid_deck");
    }

    internal static RoomRulesDto EffectivePolicy(MatchMode mode, RoomRulesDto? requested,
        RoomRulesDto platform, RulesetCatalog catalog)
    {
        var policy = RoomPolicy.Normalize(requested, platform);
        catalog.ValidateBans(mode, policy);
        if ((requested?.BannedDecks ?? []).Except(catalog.Presets(mode).Select(d => d.Id)).Any())
            throw new MatchException("unknown_banned_deck");
        return policy;
    }

    internal RoomRulesDto Policy => info.Rules;

    public DeckListDto Preview()
    {
        lock (gate)
        {
            if (closed || seats[0]!.Peer == null) throw new MatchException("room_unavailable");
            if (seats[1] != null) throw new MatchException("match_full");
            return new(info.Mode, catalog.Eligible(mode, info.Rules), info, info.EngineBuild, info.CardDataVersion);
        }
    }

    public void AttachCreator(Peer peer, string request)
    {
        lock (gate)
        {
            Bind(peer, 1, request);
            Publish(peer, request);
        }
    }

    internal void StartChallenge(Peer sender, Peer recipient, JoinMatchRequestDto join, string request, bool senderLast)
    {
        lock (gate)
        {
            // Validate both decks before publishing either seat. Rejected decks leave the offer editable.
            if (closed || sender.Room != null || recipient.Room != null || seats[0]!.Peer != null || seats[1] != null)
                throw new MatchException("player_busy");
            AdmitGuest(join);
            Bind(sender, 1, senderLast ? request : Guid.NewGuid().ToString("N"));
            Bind(recipient, 2, senderLast ? Guid.NewGuid().ToString("N") : request);
            expires = DateTimeOffset.UtcNow.AddMinutes(60);
            Publish(sender, senderLast ? request : null);
            Publish(recipient, senderLast ? null : request);
        }
    }

    private void AdmitGuest(JoinMatchRequestDto join)
    {
        if (join.Mode != null && join.Mode != info.Mode) throw new MatchException("room_mode_mismatch");
        var player = new PlayerSeatSetup(join.PlayerId, join.DisplayName, join.HeroId, join.DeckCardIds, join.Sideboards);
        ValidatePlayer(player);
        if (player.PlayerId == seats[0]!.Player.PlayerId) throw new MatchException("player_already_joined");
        game?.Join(player);
        seats[1] = new Seat(player);
    }

    public void Join(Peer peer, JoinMatchRequestDto join, string request)
    {
        lock (gate)
        {
            if (closed || seats[0]!.Peer == null) throw new MatchException("room_unavailable");
            if (seats[1] != null) throw new MatchException("match_full");
            AdmitGuest(join);
            Bind(peer, 2, request);
            expires = DateTimeOffset.UtcNow.AddMinutes(60);
            Publish(peer, request);
            Publish(seats[0]!.Peer!, null);
        }
    }

    private void Bind(Peer peer, int number, string request)
    {
        var seat = seats[number - 1]!;
        peer.Room = this;
        peer.Seat = number;
        seat.Peer = peer;
        seat.Deadline = null;
        peer.Send(ProtocolMessageTypes.MatchReady, new MatchReadyDto(Id.ToString(), number, info.Mode, RulesetId,
            Version, seat.Token), request, Version);
        peer.Send(ProtocolMessageTypes.RoomInfo, info, request, Version);
    }

    public void Resume(Peer peer, ResumeMatchRequestDto attempt, string request)
    {
        lock (gate)
        {
            var now = DateTimeOffset.UtcNow;
            int index = Array.FindIndex(seats, seat => seat != null && seat.Token == attempt.ResumeToken);
            if (closed || index < 0 || seats[index]!.Peer != null || seats[index]!.Deadline is not DateTimeOffset until || until <= now)
                throw new MatchException("resume_refused");
            var missing = game?.PublicReceiptsAfter(attempt.LastReceipt);
            Bind(peer, index + 1, request);
            Publish(peer, request, game == null ? null : game.BuildSnapshot(index + 1) with { RestoredProofs = missing });
            seats[1 - index]?.Peer?.Send(ProtocolMessageTypes.PeerStatus, new PeerStatusDto(true, reconnect), version: Version);
            if (!info.Practice && seats[1 - index] is { Peer: null })
                peer.Send(ProtocolMessageTypes.PeerStatus, new PeerStatusDto(false, reconnect), version: Version);
        }
    }

    private void Publish(Peer peer, string? request, StateSnapshotDto? view = null)
    {
        if (game == null)
        {
            var current = DraftFor(peer.Seat);
            if (seats[1] == null) current = current with { Phase = "waiting_for_players", ActiveSeat = 0 };
            peer.Send(ProtocolMessageTypes.DraftState, current, request);
            return;
        }
        var snapshot = view ?? game.BuildSnapshot(peer.Seat);
        peer.Send(ProtocolMessageTypes.StateSnapshot, snapshot, request, snapshot.Version);
    }

    public void Receive(Peer peer, ProtocolEnvelope msg)
    {
        lock (gate)
        {
            if (closed || !ReferenceEquals(seats[peer.Seat - 1]?.Peer, peer)) throw new MatchException("match_closed");
            if (msg.Type == ProtocolMessageTypes.AttachBoard) { AttachBoard(peer, msg); return; }
            if (msg.Type == ProtocolMessageTypes.GetSnapshot) { Publish(peer, msg.RequestId); return; }
            if (seats[1] == null) throw new MatchException("waiting_for_players");
            if (msg.Type == ProtocolMessageTypes.LockDeck)
            {
                LockDeck(peer, msg);
                return;
            }
            if (msg.Type == ProtocolMessageTypes.DraftMove)
            {
                if (game != null || draft == null) throw new MatchException("not_drafting");
                if (seats[2 - peer.Seat]!.Peer == null) throw new MatchException("peer_disconnected");
                var move = msg.Read<DraftMoveDto>();
                if (!GameSession.ValidId(move.DeckId)) throw new MatchException("invalid_deck_id");
                draft.Apply(peer.Seat, move);
                if (draft.State.Phase == "ready" && !info.Rules.HeroBanPick)
                {
                    try { StartDraftGame(draft); }
                    catch { Close("draft_setup_failed"); throw; }
                }
                foreach (var player in seats)
                {
                    var recipient = player!.Peer!;
                    var id = recipient == peer ? msg.RequestId : null;
                    recipient.Send(ProtocolMessageTypes.DraftState, DraftFor(recipient.Seat), id);
                    if (game != null) Publish(recipient, id);
                }
                return;
            }
            if (game == null) throw new MatchException("draft_required");
            BoardInputDto? gesture = null;
            var action = msg.Type == ProtocolMessageTypes.BoardInput ? ResolveGesture(peer, msg, out gesture)
                : msg.Read<ClientActionDto>();
            if (!info.Practice && seats[2 - peer.Seat]!.Peer == null && action.Kind != ClientActionKind.Concede && game.Phase != MatchPhase.Finished)
                throw new MatchException("peer_disconnected");
            var result = game.ApplyAction(peer.Seat, msg.RequestId, msg.Version, action);
            if (!result.Accepted)
            {
                peer.Error(result.RejectionCode!, msg.RequestId, result.Snapshot);
                return;
            }
            if (result.Duplicate) { Publish(peer, msg.RequestId, result.Snapshot); return; }
            Broadcast(peer, msg.RequestId, result);
            Present(peer.Seat, action, gesture);
        }
    }

    private void StartDraftGame(DeckDraft draft)
    {
        PlayerSeatSetup Pick(int number)
        {
            var deck = presets[draft.PickFor(number)];
            return seats[number - 1]!.Player with { HeroId = deck.HeroId, DeckCardIds = deck.Cards, Sideboards = deck.Sideboards };
        }
        var policy = RoomPolicy.Normalize(new(BannedDecks: draft.State.Bans), info.Rules);
        var next = new GameSession(Id, mode, RulesetId, seed, Pick(1), catalog, log, policy);
        next.Join(Pick(2));
        game = next;
    }

    private void Broadcast(Peer? actor, string? request, ActionResult result)
    {
        expires = DateTimeOffset.UtcNow.AddMinutes(game!.Phase == MatchPhase.Finished ? 2 : 60);
        foreach (var seat in seats)
        {
            if (seat?.Peer is not Peer recipient) continue;
            // Request ids are scoped to the issuing seat. The other player's feedback is unsolicited.
            string? id = actor == recipient ? request : null;
            if (result.Events.Count != 0)
                recipient.Send(ProtocolMessageTypes.EventBatch, new EventBatchDto(Version, result.Events), id, Version);
            Publish(recipient, id);
        }
    }

    public void Leave(Peer peer)
    {
        lock (gate)
        {
            var seat = seats[peer.Seat - 1]!;
            if (!ReferenceEquals(seat.Peer, peer)) return;
            seat.Peer = null;
            visual[peer.Seat - 1] = null;
            if (closed || game?.Phase == MatchPhase.Finished) return;
            seat.Deadline = DateTimeOffset.UtcNow.AddSeconds(reconnect);
            seats[2 - peer.Seat]?.Peer?.Send(ProtocolMessageTypes.PeerStatus, new PeerStatusDto(false, reconnect), version: Version);
        }
    }

    public bool Expire(DateTimeOffset now)
    {
        lock (gate)
        {
            if (closed) return true;
            if (game?.Phase == MatchPhase.Finished)
                return now >= expires || seats.All(p => p?.Peer == null);
            if (now >= expires) { Close("room_expired"); return true; }
            if (info.Practice && seats[0]!.Peer != null && now >= nextPractice && game != null)
            {
                var view = game.BuildSnapshot(2);
                var option = PracticePilot.Choose(view);
                if (option != null)
                {
                    nextPractice = now.AddMilliseconds(600);
                    var answer = game.ApplyAction(2, "practice-" + ++practiceSequence, view.Version, option.Intent());
                    if (!answer.Accepted) { Close(answer.RejectionCode ?? "practice_failed"); return true; }
                    Broadcast(null, null, answer);
                    Present(2, option.Intent());
                    return false;
                }
            }
            for (int index = 0; index < seats.Length; index++)
            {
                if (seats[index]?.Deadline is not DateTimeOffset deadline || now < deadline) continue;
                if (game == null || seats[1] == null || !info.Practice && seats[1 - index]?.Peer == null)
                {
                    Close("room_cancelled");
                    return true;
                }
                var outcome = game.Disconnect(index + 1);
                if (!outcome.Accepted) { Close("settlement_failed"); return true; }
                Broadcast(null, null, outcome);
                Present(index + 1, new ClientActionDto { Kind = ClientActionKind.Concede });
                break;
            }
            return false;
        }
    }

    private void Close(string reason)
    {
        closed = true;
        foreach (var seat in seats) seat?.Peer?.Error(reason, null);
    }
}
