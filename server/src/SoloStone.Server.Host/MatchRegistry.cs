using System.Collections.Concurrent;
using System.Text.Json;
using SoloStone.Server.Core;
using SoloStone.Server.Protocol;
using SoloStone.Server.Rules;

namespace SoloStone.Server.Host;

internal sealed partial class MatchRegistry
{
    private readonly ConcurrentDictionary<Guid, MatchRoom> rooms = new();
    private readonly RulesetCatalog catalog;
    private readonly IMatchLog? log;
    private readonly ServerOptions options;
    private readonly IBoardFactory? projection;
    internal readonly string[] Supported;
    private readonly object admission = new();
    private volatile RoomRulesDto platform;
    internal RoomRulesDto Platform => platform;
    internal bool Accepting { get; private set; } = true;
    internal IReadOnlyList<OperatorRoom> Rooms => rooms.Values.Select(room => room.Summary()).OrderByDescending(x => x.Created).ToArray();
    internal OperatorView? Inspect(Guid id, bool reveal, int? revision) =>
        rooms.TryGetValue(id, out var room) ? room.Inspect(reveal, revision) : null;
    internal int Count => rooms.Count;

    public MatchRegistry(ServerOptions options, RulesetCatalog catalog, IBoardFactory? projection)
    {
        this.options = options;
        this.projection = projection;
        this.catalog = catalog;
        Supported = (options.EnabledRulesets ?? catalog.Supported).Distinct(StringComparer.Ordinal).ToArray();
        if (Supported.Length == 0 || Supported.Except(catalog.Supported).Any())
            throw new MatchException("ruleset_unavailable");
        platform = ValidatePolicy(options.PlatformRules);
        log = options.DataDirectory == null ? null : new MatchJournal(options.DataDirectory);
    }

    public void Configure(RoomRulesDto policy, bool accepting)
    {
        var validated = ValidatePolicy(policy);
        lock (admission)
        {
            ExpireOffers(DateTimeOffset.UtcNow, "policy_changed");
            platform = validated;
            Accepting = accepting;
        }
    }

    private RoomRulesDto ValidatePolicy(RoomRulesDto? rules)
    {
        var next = RoomPolicy.Normalize(rules);
        var modes = Enum.GetValues<MatchMode>().Where(m => Supported.Contains(RulesetIdentity.IdFor(m))).ToArray();
        foreach (var mode in modes) catalog.ValidateBans(mode, next);
        if (next.BannedDecks!.Except(modes.SelectMany(catalog.Presets).Select(d => d.Id)).Any())
            throw new MatchException("unknown_banned_deck");
        return next;
    }

    public void Sweep(DateTimeOffset now)
    {
        ExpireOffers(now);
        foreach (var (key, room) in rooms)
            if (room.Expire(now)) rooms.TryRemove(key, out _);
    }

    public void Dispatch(Peer peer, ProtocolEnvelope msg)
    {
        if (msg.ProtocolVersion != ProtocolConstants.CurrentVersion) throw new MatchException("protocol_version_mismatch");
        if (!GameSession.ValidId(msg.RequestId)) throw new MatchException("invalid_request_id");
        if (string.IsNullOrWhiteSpace(msg.Type) || msg.Type.Length > 40 || msg.MatchId?.Length > 36)
            throw new MatchException("invalid_envelope");
        if (msg.Type == ProtocolMessageTypes.Hello)
        {
            if (peer.Negotiated != null) throw new MatchException("already_negotiated");
            var hello = msg.Read<HelloRequestDto>();
            if (string.IsNullOrWhiteSpace(hello.ClientBuild) || hello.ClientBuild.Length > 96
                || hello.RulesetIds?.Count is not (>= 1 and <= 16)) throw new MatchException("invalid_hello");
            var common = Supported.Intersect(hello.RulesetIds).ToHashSet(StringComparer.Ordinal);
            if (common.Count == 0) throw new MatchException("ruleset_mismatch");
            peer.Negotiated = common;
            peer.SupportsAssignments = hello.ClientBuild == PlayerIdentity.AssignmentClient;
            peer.Send(ProtocolMessageTypes.HelloAck, new HelloAckDto(ProtocolConstants.CurrentVersion,
                "hou-v3-invites1", common.Order().ToArray(), Platform), msg.RequestId);
            return;
        }
        if (peer.Negotiated == null) throw new MatchException("hello_required");
        if (Social(peer, msg)) return;
        if (msg.Type == ProtocolMessageTypes.Ping)
        {
            peer.Send(ProtocolMessageTypes.Pong, new PongDto(DateTimeOffset.UtcNow), msg.RequestId);
            return;
        }
        if (msg.Type == ProtocolMessageTypes.Lobby)
        {
            if (peer.Room != null) throw new MatchException("connection_already_joined");
            var visible = rooms.Values.Where(r => peer.Negotiated.Contains(r.RulesetId))
                .Select(r => r.Listing()).OfType<LobbyEntryDto>().ToArray();
            peer.Send(ProtocolMessageTypes.Lobby, new LobbyDto(visible, Accepting), msg.RequestId);
            return;
        }
        if (msg.Type == ProtocolMessageTypes.Decks)
        {
            if (peer.Room != null) throw new MatchException("connection_already_joined");
            var request = msg.Read<DeckListRequestDto>();
            if (request.RoomId != null)
            {
                peer.Send(ProtocolMessageTypes.Decks, Find(request.RoomId, peer).Preview(), msg.RequestId);
                return;
            }
            lock (admission)
            {
                if (offers.TryGetValue(peer, out var invite) && invite.Notice.Mode == request.Mode)
                {
                    var requested = MatchModeCodec.Parse(invite.Notice.Mode);
                    var version = catalog.Identity(requested);
                    var rights = invite.Notice.Rules;
                    peer.Send(ProtocolMessageTypes.Decks, new DeckListDto(request.Mode, catalog.Eligible(requested, rights),
                        EngineBuild: version.EngineBuild, CardDataVersion: version.CardDataVersion, PlatformRules: rights), msg.RequestId);
                    return;
                }
            }
            var mode = MatchModeCodec.Parse(request.Mode);
            if (!peer.Negotiated.Contains(RulesetIdentity.IdFor(mode))) throw new MatchException("ruleset_mismatch");
            var identity = catalog.Identity(mode);
            var current = Platform;
            peer.Send(ProtocolMessageTypes.Decks, new DeckListDto(MatchModeCodec.Format(mode), catalog.Eligible(mode, current),
                EngineBuild: identity.EngineBuild, CardDataVersion: identity.CardDataVersion, PlatformRules: current), msg.RequestId);
            return;
        }
        if (msg.Type is ProtocolMessageTypes.Action or ProtocolMessageTypes.GetSnapshot or ProtocolMessageTypes.DraftMove or ProtocolMessageTypes.LockDeck
            or ProtocolMessageTypes.AttachBoard or ProtocolMessageTypes.BoardInput)
        {
            if (peer.Room == null) throw new MatchException("match_required");
            if (!Guid.TryParse(msg.MatchId, out var id) || id != peer.Room.Id) throw new MatchException("match_id_mismatch");
            peer.Room.Receive(peer, msg);
            return;
        }

        if (peer.Room != null) throw new MatchException("connection_already_joined");
        switch (msg.Type)
        {
            case ProtocolMessageTypes.CreateMatch:
                lock (admission)
                {
                    if (!Accepting) throw new MatchException("admissions_paused");
                    if (rooms.Count >= 256) throw new MatchException("server_full");
                    var create = msg.Read<CreateMatchRequestDto>();
                    CheckOrdinaryAdmission(peer, create.PlayerId);
                    if (peer.Identity is { } registered) create = create with { PlayerId = registered.Id, DisplayName = registered.Name };
                    if (options.PracticeOnly && !create.Practice) throw new MatchException("practice_only");
                    if (!peer.Negotiated.Contains(create.RulesetId)) throw new MatchException("ruleset_mismatch");
                    var created = new MatchRoom(create, catalog, Platform, options.ReconnectSeconds, log, projection);
                    if (!rooms.TryAdd(created.Id, created)) throw new MatchException("create_failed");
                    created.AttachCreator(peer, msg.RequestId!);
                }
                break;
            case ProtocolMessageTypes.JoinMatch:
                if (options.PracticeOnly) throw new MatchException("practice_only");
                var join = msg.Read<JoinMatchRequestDto>();
                if (msg.MatchId != null && msg.MatchId != join.MatchId) throw new MatchException("match_id_mismatch");
                lock (admission)
                {
                    CheckOrdinaryAdmission(peer, join.PlayerId);
                    if (peer.Identity is { } registered) join = join with { PlayerId = registered.Id, DisplayName = registered.Name };
                    Find(join.MatchId, peer).Join(peer, join, msg.RequestId!);
                }
                break;
            case ProtocolMessageTypes.ResumeMatch:
                lock (admission)
                {
                    CheckOrdinaryAdmission(peer, null);
                    Find(msg.MatchId, peer).Resume(peer, msg.Read<ResumeMatchRequestDto>(), msg.RequestId!);
                }
                break;
            default: throw new MatchException("unknown_message_type");
        }
    }

    private MatchRoom Find(string? matchId, Peer peer)
    {
        if (!Guid.TryParse(matchId, out var id) || !rooms.TryGetValue(id, out var room))
            throw new MatchException("match_not_found");
        if (!peer.Negotiated!.Contains(room.RulesetId)) throw new MatchException("ruleset_mismatch");
        return room;
    }
}

internal static class MatchModeCodec
{
    public static MatchMode Parse(string? value) => value switch
    {
        "standard_casual" => MatchMode.StandardCasual,
        "standard_ranked" => MatchMode.StandardRanked,
        "wild_ranked" => MatchMode.WildRanked,
        "classic_casual" => MatchMode.ClassicCasual,
        _ => throw new MatchException("unsupported_mode")
    };

    public static string Format(MatchMode mode) => JsonNamingPolicy.SnakeCaseLower.ConvertName(mode.ToString());
}
