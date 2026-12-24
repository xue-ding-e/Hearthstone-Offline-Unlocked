using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.IO;
using System.Linq;
using SoloStone.DeckProofs;
using SoloStone.MatchLink;

static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

var connection = new FakeRemoteBackendConnection();
var backend = new RemoteGameBackend(connection);
var changed = 0;
var events = 0;
var errors = new List<string>();
backend.StateChanged += _ => changed++;
backend.EventsReceived += _ => events++;
backend.BackendError += errors.Add;

var setup = new BackendMatchSetup
{
    PlayerId = "p1",
    DisplayName = "Alice",
    DeckCardIds = new[] { "A", "B" }
};
await backend.InitializeAsync(setup, CancellationToken.None);
Check(connection.ConnectCalls == 1 && connection.HelloCalls == 1 && connection.CreateCalls == 1,
    "remote initialization must connect, hello and create exactly once");

connection.Deliver(new RemoteBackendMessage
{
    Type = RemoteBackendMessageType.MatchReady,
    Match = new BackendMatchInfo
    {
        MatchId = "match-1", Seat = 1, Mode = "standard_casual", RulesetId = setup.RulesetId, Version = 0
    }
});
connection.Deliver(Snapshot("match-1", 0, "mulligan"));
backend.Pump();
Check(backend.MatchInfo.MatchId == "match-1" && backend.State.Phase == "mulligan" && changed == 1,
    "remote match ready and snapshot must update on the pump thread");

var actionTask = backend.SubmitActionAsync(new BackendAction { Kind = BackendActionKind.Mulligan }, CancellationToken.None);
Check(connection.Actions.Count == 1 && connection.Actions[0].Version == 0
    && connection.Actions[0].Action.Kind == BackendActionKind.Mulligan,
    "remote action must use the current version and serialized intent");
string requestId = connection.Actions[0].RequestId;
connection.Deliver(new RemoteBackendMessage
{
    Type = RemoteBackendMessageType.EventBatch,
    RequestId = requestId,
    Events = new[] { new BackendEvent { Sequence = 1, Kind = "mulligan_complete" } }
});
connection.Deliver(Snapshot("match-1", 1, "main_turn", requestId));
backend.Pump();
var accepted = await actionTask;
Check(accepted.Accepted && accepted.State!.Version == 1 && accepted.Events.Count == 1 && events == 1,
    "remote action must complete from the snapshot and preserve public events");

var staleTask = backend.SubmitActionAsync(new BackendAction { Kind = BackendActionKind.EndTurn }, CancellationToken.None);
string staleRequest = connection.Actions[1].RequestId;
connection.Deliver(new RemoteBackendMessage
{
    Type = RemoteBackendMessageType.Error,
    RequestId = staleRequest,
    ErrorCode = "stale_version",
    State = SnapshotState("match-1", 2, "main_turn")
});
backend.Pump();
var rejected = await staleTask;
Check(!rejected.Accepted && rejected.RejectionCode == "stale_version" && backend.State.Version == 2,
    "remote rejection must return the latest snapshot without applying the action");
Check(errors.Contains("stale_version"), "remote errors must be observable by the host");

var localState = SnapshotState("local", 4, "main_turn");
var local = new LocalGameBackend(() => localState, () => Array.Empty<BackendLegalAction>(),
    action => new BackendActionResult { Accepted = action.Kind == BackendActionKind.EndTurn, State = localState });
await local.InitializeAsync(new BackendMatchSetup(), CancellationToken.None);
var localResult = await local.SubmitActionAsync(new BackendAction { Kind = BackendActionKind.EndTurn }, CancellationToken.None);
Check(local.Mode == BackendMode.Local && localResult.Accepted, "local adapter must preserve local backend behavior");

// Same file codec as the modded Unity process and the desktop companion. Also run under net48.
var bridge = Path.Combine(Path.GetTempPath(), "match-link-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(bridge);
try
{
    string sha = DeckDigest.Mask(new string('a', 64));
    string md5 = DeckDigest.Mask(new string('c', 32));
    string salt = DeckDigest.Mask(new string('d', 64));
    var proof = new DeckProof(4, 1, "changed", new[] { "A", "B", "AB", "BA" }
        .Select(name => new DeckDigest(name, sha, md5, salt)).ToArray());
    var view = new SeatFrame(Guid.NewGuid(), Guid.NewGuid(), 2, 1, "回合 1", new[] { "手牌" },
        new[] { "左", "右" }, new[] { new SeatOption("提交", "", true, false), new SeatOption("认输", "", false, true) }, proof);
    SeatChannel.Publish(bridge, view);
    SeatChannel.Publish(bridge, view);
    var decoded = SeatChannel.ReadView(bridge);
    Check(decoded.Caption == view.Caption && decoded.Nonce == view.Nonce && decoded.Proof.IsPlayerSafe(), "seat frame");
    SeatChannel.Submit(bridge, decoded, 0, 2);
    var returned = SeatChannel.ReadInput(bridge);
    Check(SeatChannel.Accepts(view, returned) && !SeatChannel.Accepts(view, returned with { Match = Guid.NewGuid() }) &&
        !SeatChannel.Accepts(view, returned with { Nonce = Guid.NewGuid() }) &&
        !SeatChannel.Accepts(view, returned with { Version = 0 }) && !SeatChannel.Accepts(view, returned with { Option = 1 }) &&
        !SeatChannel.Accepts(view, returned with { ReplaceBits = 4 }) && !SeatChannel.Accepts(view, returned with { Option = -1 }),
        "stale or invalid seat input");
    void Refuse(Action action)
    {
        try { action(); throw new InvalidOperationException("Bad seat frame was not rejected"); }
        catch (InvalidDataException) { }
    }
    Refuse(() => SeatChannel.Publish(bridge, view with { Proof = proof with
        { Digests = proof.Digests.Select(d => d with { Sha256 = new string('a', 64) }).ToArray() } }));
    Refuse(() => SeatChannel.Submit(bridge, view, 2, 0));
    var stamp = new BoardStamp(Guid.NewGuid(), view.Match, view.Seat, 1, view.Version);
    var display = new BoardDisplay(stamp, 0, false, new[] { new DisplayPacket(19, new byte[] { 1, 2, 3 }) });
    SeatChannel.PublishBoard(bridge, display);
    var board = SeatChannel.ReadBoard(bridge);
    Check(board.Stamp == stamp && board.Packets.Single().Bytes.SequenceEqual(new byte[] { 1, 2, 3 }), "board frame");
    SeatChannel.Acknowledge(bridge, board.Stamp);
    Check(SeatChannel.ReadAcknowledgment(bridge) == stamp, "board receipt");
    var gesture = new BoardGesture(stamp, "choice", 5, 0, 0, -1, 0, new[] { 3, 7 });
    SeatChannel.SubmitBoard(bridge, gesture);
    var move = SeatChannel.ReadGesture(bridge);
    Check(move.Stamp == stamp && move.Picks.SequenceEqual(gesture.Picks) && move.Kind == gesture.Kind, "board input");
    Refuse(() => SeatChannel.SubmitBoard(bridge, gesture with { Kind = "packet" }));
    Refuse(() => SeatChannel.SubmitBoard(bridge, gesture with { Picks = new[] { 2, 2 } }));
    Refuse(() => SeatChannel.PublishBoard(bridge, display with { Stamp = stamp with { Sequence = 0 } }));
    Refuse(() => SeatChannel.PublishBoard(bridge, display with { Packets = new[] { new DisplayPacket(16, new byte[1]) } }));
    Refuse(() => SeatChannel.PublishBoard(bridge, display with { Packets = new[] { new DisplayPacket(19, new byte[384 * 1024 + 1]) } }));
    File.AppendAllText(Path.Combine(bridge, SeatChannel.BoardFile), "x");
    Refuse(() => SeatChannel.ReadBoard(bridge));
    File.AppendAllText(Path.Combine(bridge, SeatChannel.Display), "x");
    Refuse(() => SeatChannel.ReadView(bridge));
}
finally { Directory.Delete(bridge, true); }
Console.WriteLine("REMOTE_BACKEND_LOGIC_TESTS PASS");

static RemoteBackendMessage Snapshot(string matchId, long version, string phase, string? requestId = null) => new()
{
    Type = RemoteBackendMessageType.StateSnapshot,
    RequestId = requestId,
    State = SnapshotState(matchId, version, phase)
};

static BackendState SnapshotState(string matchId, long version, string phase) => new()
{
    MatchId = matchId,
    Version = version,
    Phase = phase,
    PublicHash = "sha256:test",
    PlayerView = new BackendPlayerView { Seat = 1, PlayerId = "p1" },
    LegalActions = Array.Empty<BackendLegalAction>()
};

sealed class FakeRemoteBackendConnection : IRemoteBackendConnection
{
    private readonly ConcurrentQueue<RemoteBackendMessage> incoming = new();
    public int ConnectCalls { get; private set; }
    public int HelloCalls { get; private set; }
    public int CreateCalls { get; private set; }
    public List<(string MatchId, long Version, string RequestId, BackendAction Action)> Actions { get; } = new();

    public Task ConnectAsync(CancellationToken cancellationToken)
    {
        ConnectCalls++;
        return Task.CompletedTask;
    }

    public Task SendHelloAsync(string clientBuild, IReadOnlyList<string> rulesetIds, CancellationToken cancellationToken)
    {
        HelloCalls++;
        return Task.CompletedTask;
    }

    public Task SendCreateMatchAsync(BackendMatchSetup setup, CancellationToken cancellationToken)
    {
        CreateCalls++;
        return Task.CompletedTask;
    }

    public Task SendJoinMatchAsync(BackendMatchSetup setup, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task SendActionAsync(string matchId, long version, string requestId, BackendAction action,
        CancellationToken cancellationToken)
    {
        Actions.Add((matchId, version, requestId, action));
        return Task.CompletedTask;
    }

    public void Deliver(RemoteBackendMessage message) => incoming.Enqueue(message);

    public bool TryReceive(out RemoteBackendMessage message) => incoming.TryDequeue(out message!);
    public void Dispose() { }
}
