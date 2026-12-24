using System.Net;
using System.Security.Cryptography;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using SoloStone.Server.Protocol;

static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

var envelopeJson = JsonSerializer.Serialize(new ProtocolEnvelope
{
    ProtocolVersion = ProtocolConstants.CurrentVersion,
    Type = ProtocolMessageTypes.Hello,
    RequestId = "request-1",
    Payload = JsonSerializer.SerializeToElement(new HelloRequestDto("client", ["ruleset"]), ProtocolJson.Options)
}, ProtocolJson.Options);
Check(envelopeJson.Contains("protocol_version", StringComparison.Ordinal), "envelope must use snake_case");
Check(envelopeJson.Contains("request_id", StringComparison.Ordinal), "request id must use snake_case");
Check(envelopeJson.Contains("client_build", StringComparison.Ordinal), "payload must use snake_case");

var masked = new[] { "A", "B", "AB", "BA" }.Select(scope =>
    new DeckDigest(scope, DeckDigest.Mask(new string('a', 64)), DeckDigest.Mask(new string('b', 32)),
        DeckDigest.Mask(new string('c', 64)))).ToArray();
var proof = new DeckProof(2, 0, "dealt", masked);
var line = ProtocolJson.PlayerReceiptLine(proof);
Check(line.EndsWith('\n') && line.Count(c => c == '\n') == 1 && !line.Contains('\r') &&
    !line.StartsWith('\uFEFF') && JsonSerializer.Deserialize<DeckProof>(line, ProtocolJson.Options)!.Digests.SequenceEqual(masked),
    "receipts must round trip as UTF-8 with a single LF");
try
{
    ProtocolJson.PlayerReceiptLine(proof with { Digests = masked.Select(d => d with { Md5 = new string('b', 32) }).ToArray() });
    throw new InvalidOperationException("full receipt exported");
}
catch (InvalidDataException) { }

var listener = new TcpListener(IPAddress.Loopback, 0);
listener.Start();
using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
var endpoint = (IPEndPoint)listener.LocalEndpoint;
using var client = new TcpClient();
await client.ConnectAsync(endpoint.Address, endpoint.Port, cancellation.Token);
using var accepted = await listener.AcceptTcpClientAsync(cancellation.Token);
await using var sender = new JsonLineConnection(client);
await using var receiver = new JsonLineConnection(accepted);

await sender.SendAsync(new ProtocolEnvelope
{
    ProtocolVersion = ProtocolConstants.CurrentVersion,
    Type = ProtocolMessageTypes.Ping,
    RequestId = "ping-1",
    Payload = JsonSerializer.SerializeToElement(new { value = 7 }, ProtocolJson.Options)
}, cancellation.Token);
var received = await receiver.ReceiveAsync(cancellation.Token);
Check(received?.Type == ProtocolMessageTypes.Ping && received.RequestId == "ping-1", "JSONL round trip failed");

var sends = Enumerable.Range(0, 50).Select(i => sender.SendAsync(new ProtocolEnvelope
{
    ProtocolVersion = ProtocolConstants.CurrentVersion,
    Type = ProtocolMessageTypes.Pong,
    RequestId = "parallel-" + i,
    Payload = JsonSerializer.SerializeToElement(new { i }, ProtocolJson.Options)
}, cancellation.Token));
await Task.WhenAll(sends);
var ids = new HashSet<string>();
for (var i = 0; i < 50; i++)
{
    var row = await receiver.ReceiveAsync(cancellation.Token);
    Check(row is not null && row.Type == ProtocolMessageTypes.Pong, "concurrent send corrupted a line");
    Check(ids.Add(row!.RequestId!), "concurrent send duplicated a request id");
}
Check(ids.Count == 50, "not all concurrent lines arrived");

var rawListener = new TcpListener(IPAddress.Loopback, 0);
rawListener.Start();
using var rawClient = new TcpClient();
var rawEndpoint = (IPEndPoint)rawListener.LocalEndpoint;
await rawClient.ConnectAsync(rawEndpoint.Address, rawEndpoint.Port, cancellation.Token);
using var rawAccepted = await rawListener.AcceptTcpClientAsync(cancellation.Token);
await using var rawConnection = new JsonLineConnection(rawAccepted);
await rawClient.GetStream().WriteAsync(Encoding.UTF8.GetBytes("{bad json}\n"), cancellation.Token);
try
{
    await rawConnection.ReceiveAsync(cancellation.Token);
    throw new InvalidOperationException("invalid JSON was accepted");
}
catch (InvalidDataException) { }

var oversized = Encoding.UTF8.GetBytes(new string('x', ProtocolConstants.MaxLineBytes + 1) + "\n");
await rawClient.GetStream().WriteAsync(oversized, cancellation.Token);
try
{
    await rawConnection.ReceiveAsync(cancellation.Token);
    throw new InvalidOperationException("oversized JSON line was accepted");
}
catch (InvalidDataException) { }

rawListener.Stop();

// The same session can be embedded over an application-supplied duplex stream.
// The caller supplies the client identity. A realm may only acknowledge an offered subset.
foreach (bool extra in new[] { false, true })
{
    using var mobile = new TcpClient();
    await mobile.ConnectAsync(endpoint, cancellation.Token);
    using var remote = await listener.AcceptTcpClientAsync(cancellation.Token);
    await using var service = new JsonLineConnection(remote);
    var session = MatchClient.NegotiateAsync(new JsonLineConnection(mobile.GetStream()), "sample-portable",
        [PlayerFormats.Standard], cancellation.Token);
    var hello = await service.ReceiveAsync(cancellation.Token);
    Check(hello is { Type: ProtocolMessageTypes.Hello } &&
        hello.Read<HelloRequestDto>().ClientBuild == "sample-portable", "client identity lost");
    await service.SendAsync(ProtocolJson.Message(ProtocolMessageTypes.HelloAck,
        new HelloAckDto(ProtocolConstants.CurrentVersion, "test", extra
            ? [PlayerFormats.Standard, PlayerFormats.Wild] : [PlayerFormats.Standard], new RoomRulesDto()),
        hello!.RequestId), cancellation.Token);
    try
    {
        await using var embedded = await session;
        Check(!extra && embedded.Hello.RulesetIds.Single() == PlayerFormats.Standard, "foreign format negotiated");
    }
    catch (InvalidDataException e) when (extra && e.Message == "invalid_hello_ack") { }
    Check(await service.ReceiveAsync(cancellation.Token) == null, "transport was not closed");
}

listener.Stop();

// A signed presentation is valid only for the negotiated connection, seat, exact version and next frame.
using (var signing = ECDsa.Create(ECCurve.NamedCurves.nistP256))
using (var foreign = ECDsa.Create(ECCurve.NamedCurves.nistP256))
{
    var ready = new MatchReadyDto(Guid.NewGuid().ToString(), 1, "standard_casual", PlayerFormats.Standard, 0, "test");
    var receiverState = new BoardSubscription(ready, signing.ExportSubjectPublicKeyInfo());
    var snapshot = new StateSnapshotDto(ready.MatchId, 0, "mulligan", 0, 0, null, [], "", null, 0);
    var frame = new BoardFrameDto(receiverState.Challenge, ready.MatchId, 1, 1, 0, false, [new(19, [1, 2, 3])]);
    SignedBoardDto Sign(BoardFrameDto value) => new(value, signing.SignData(BoardContract.Encode(value), HashAlgorithmName.SHA256));
    void Reject(SignedBoardDto value)
    {
        try { receiverState.Accept(value, snapshot.Version, snapshot); throw new InvalidOperationException("invalid board accepted"); }
        catch (InvalidDataException) { }
    }
    var signed = Sign(frame);
    Check(!BoardContract.Verify(signed, foreign.ExportSubjectPublicKeyInfo()), "different operator accepted");
    Check(!BoardContract.Verify(signed, [0, 1, 2]), "invalid verifier accepted");
    Reject(signed with { Frame = frame with { Packets = [new(19, [2, 1])] } });
    Reject(Sign(frame with { Seat = 2 }));
    Reject(Sign(frame with { Challenge = Guid.NewGuid().ToString("N") }));
    Reject(Sign(frame with { Match = Guid.NewGuid().ToString() }));
    Reject(Sign(frame with { Version = 1 }));
    Reject(Sign(frame with { Sequence = 2 }));
    Reject(Sign(frame with { Finished = true }));
    Reject(Sign(frame with { Packets = [new(16, [1])] }));
    Reject(Sign(frame with { Packets = [new(19, new byte[BoardContract.MaxBytes]), new(13, [0])] }));
    receiverState.Accept(signed, 0, snapshot);
    Reject(signed);
    receiverState.Accept(Sign(frame with { Sequence = 2, Packets = [] }), 0, snapshot);
}
Console.WriteLine("SERVER_PROTOCOL_TESTS PASS");
