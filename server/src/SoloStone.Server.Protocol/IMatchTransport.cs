namespace SoloStone.Server.Protocol;

// One reader, concurrent writers. The session owns the transport, including on failed negotiation.
// An adapter must preserve message order and enforce the same limits as JsonLineConnection.
public interface IMatchTransport : IAsyncDisposable
{
    Task<ProtocolEnvelope?> ReceiveAsync(CancellationToken cancellationToken = default);
    Task SendAsync(ProtocolEnvelope envelope, CancellationToken cancellationToken = default);
}
