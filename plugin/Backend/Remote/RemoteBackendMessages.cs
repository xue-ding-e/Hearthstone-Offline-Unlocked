#nullable disable
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

public enum RemoteBackendMessageType
{
    MatchReady,
    StateSnapshot,
    EventBatch,
    Error,
    Disconnected
}

public sealed class RemoteBackendMessage
{
    public RemoteBackendMessageType Type { get; set; }
    public string RequestId { get; set; }
    public string MatchId { get; set; }
    public long Version { get; set; }
    public BackendMatchInfo Match { get; set; }
    public BackendState State { get; set; }
    public IReadOnlyList<BackendEvent> Events { get; set; } = Array.Empty<BackendEvent>();
    public string ErrorCode { get; set; }
}

public interface IRemoteBackendConnection : IDisposable
{
    Task ConnectAsync(CancellationToken cancellationToken);
    Task SendHelloAsync(string clientBuild, IReadOnlyList<string> rulesetIds, CancellationToken cancellationToken);
    Task SendCreateMatchAsync(BackendMatchSetup setup, CancellationToken cancellationToken);
    Task SendJoinMatchAsync(BackendMatchSetup setup, CancellationToken cancellationToken);
    Task SendActionAsync(string matchId, long version, string requestId, BackendAction action,
        CancellationToken cancellationToken);
    bool TryReceive(out RemoteBackendMessage message);
}
