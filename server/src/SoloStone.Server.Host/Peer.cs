using System.Net.Sockets;
using System.Threading.Channels;
using SoloStone.Server.Protocol;

namespace SoloStone.Server.Host;

// State changes enqueue complete messages under the room lock. One slow reader cannot block the other seat.
internal sealed class Peer(TcpClient client)
{
    private readonly Channel<ProtocolEnvelope> output = Channel.CreateBounded<ProtocolEnvelope>(
        new BoundedChannelOptions(48) { SingleReader = true, FullMode = BoundedChannelFullMode.Wait });

    // Accessed under MatchRegistry.admission.
    internal PlayerCardDto? Identity { get; set; }
    internal bool SupportsAssignments { get; set; }
    internal string? Nonce { get; set; }
    internal DateTimeOffset IdentityDeadline { get; set; }
    internal DateTimeOffset InviteAfter { get; set; }
    public MatchRoom? Room { get; set; }
    public int Seat { get; set; }
    public HashSet<string>? Negotiated { get; set; }

    public void Send<T>(string type, T payload, string? request = null, long version = 0)
    {
        var message = ProtocolJson.Message(type, payload, request, Room?.Id.ToString(), version);
        if (!output.Writer.TryWrite(message)) client.Dispose();
    }

    public void Error(string code, string? request, StateSnapshotDto? snapshot = null) =>
        Send(ProtocolMessageTypes.Error, new ErrorDto(code, snapshot), request, snapshot?.Version ?? 0);

    public void Finish() => output.Writer.TryComplete();

    public async Task FlushAsync(JsonLineConnection connection, CancellationToken token)
    {
        try
        {
            await foreach (var item in output.Reader.ReadAllAsync(token))
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                timeout.CancelAfter(TimeSpan.FromSeconds(10));
                await connection.SendAsync(item, timeout.Token);
            }
        }
        finally { client.Dispose(); }
    }
}
