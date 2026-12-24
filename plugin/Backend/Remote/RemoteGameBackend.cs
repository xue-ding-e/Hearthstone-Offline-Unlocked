#nullable disable
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

public sealed class RemoteGameBackend : IGameBackend
{
    private readonly IRemoteBackendConnection connection;
    private readonly ConcurrentDictionary<string, TaskCompletionSource<BackendActionResult>> pending =
        new ConcurrentDictionary<string, TaskCompletionSource<BackendActionResult>>(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, List<BackendEvent>> pendingEvents =
        new ConcurrentDictionary<string, List<BackendEvent>>(StringComparer.Ordinal);
    private long requestSequence;
    private BackendMatchInfo matchInfo = new BackendMatchInfo();
    private BackendState state = new BackendState();
    private bool initialized;
    private bool disposed;

    public RemoteGameBackend(IRemoteBackendConnection connection)
    {
        this.connection = connection ?? throw new ArgumentNullException(nameof(connection));
    }

    public BackendMode Mode => BackendMode.Remote;
    public BackendMatchInfo MatchInfo => matchInfo;
    public BackendState State => state;
    public IReadOnlyList<BackendLegalAction> LegalActions => state.LegalActions;
    public event Action<BackendStateChanged> StateChanged;
    public event Action<BackendEventBatch> EventsReceived;
    public event Action<string> BackendError;

    public async Task InitializeAsync(BackendMatchSetup setup, CancellationToken cancellationToken)
    {
        ThrowIfDisposed();
        if (setup == null) throw new ArgumentNullException(nameof(setup));
        if (initialized) throw new InvalidOperationException("Remote backend is already initialized.");
        await connection.ConnectAsync(cancellationToken).ConfigureAwait(false);
        await connection.SendHelloAsync("solostone-plugin-backend-m1",
            new[] { setup.RulesetId }, cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(setup.MatchId))
            await connection.SendCreateMatchAsync(setup, cancellationToken).ConfigureAwait(false);
        else
            await connection.SendJoinMatchAsync(setup, cancellationToken).ConfigureAwait(false);
        initialized = true;
    }

    public async Task<BackendActionResult> SubmitActionAsync(BackendAction action, CancellationToken cancellationToken)
    {
        ThrowIfDisposed();
        if (!initialized) throw new InvalidOperationException("Remote backend is not initialized.");
        if (action == null) throw new ArgumentNullException(nameof(action));
        if (string.IsNullOrWhiteSpace(matchInfo.MatchId))
            throw new InvalidOperationException("Remote match is not ready.");

        string requestId = "remote-" + Interlocked.Increment(ref requestSequence).ToString("x");
        var completion = new TaskCompletionSource<BackendActionResult>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        if (!pending.TryAdd(requestId, completion)) throw new InvalidOperationException("Duplicate request id.");
        try
        {
            await connection.SendActionAsync(matchInfo.MatchId, state.Version, requestId, action, cancellationToken)
                .ConfigureAwait(false);
            using (cancellationToken.Register(() => completion.TrySetCanceled()))
                return await completion.Task.ConfigureAwait(false);
        }
        finally { pending.TryRemove(requestId, out _); }
    }

    public void Pump()
    {
        ThrowIfDisposed();
        while (connection.TryReceive(out var message)) ApplyMessage(message);
    }

    private void ApplyMessage(RemoteBackendMessage message)
    {
        if (message == null) return;
        switch (message.Type)
        {
            case RemoteBackendMessageType.MatchReady:
                if (message.Match == null) { ReportError("match_ready_missing_match"); return; }
                matchInfo = message.Match;
                return;
            case RemoteBackendMessageType.EventBatch:
                EventsReceived?.Invoke(new BackendEventBatch(message.Events, true));
                if (!string.IsNullOrWhiteSpace(message.RequestId))
                    pendingEvents[message.RequestId] = message.Events.ToList();
                return;
            case RemoteBackendMessageType.StateSnapshot:
                if (message.State == null) { ReportError("state_snapshot_missing_state"); return; }
                state = message.State;
                if (string.IsNullOrWhiteSpace(matchInfo.MatchId))
                    matchInfo.MatchId = state.MatchId;
                StateChanged?.Invoke(new BackendStateChanged(state, true));
                CompleteActionIfPresent(message, state,
                    events: message.RequestId != null && pendingEvents.TryRemove(message.RequestId, out var actionEvents)
                        ? actionEvents : message.Events);
                return;
            case RemoteBackendMessageType.Error:
                ReportError(message.ErrorCode ?? "remote_error");
                if (message.State != null)
                {
                    state = message.State;
                    StateChanged?.Invoke(new BackendStateChanged(state, true));
                }
                CompleteActionIfPresent(message, message.State,
                    accepted: false, rejectionCode: message.ErrorCode ?? "remote_error", events: Array.Empty<BackendEvent>());
                return;
            case RemoteBackendMessageType.Disconnected:
                ReportError("remote_disconnected");
                foreach (var item in pending.ToArray())
                    item.Value.TrySetResult(new BackendActionResult
                    {
                        Accepted = false,
                        RequestId = item.Key,
                        RejectionCode = "remote_disconnected",
                        State = state
                    });
                return;
            default:
                ReportError("unknown_remote_message");
                return;
        }
    }

    private void CompleteActionIfPresent(RemoteBackendMessage message, BackendState snapshot,
        bool accepted = true, string rejectionCode = null, IReadOnlyList<BackendEvent> events = null)
    {
        if (string.IsNullOrWhiteSpace(message.RequestId)
            || !pending.TryGetValue(message.RequestId, out var completion)) return;
        completion.TrySetResult(new BackendActionResult
        {
            Accepted = accepted,
            RequestId = message.RequestId,
            RejectionCode = rejectionCode,
            State = snapshot,
            Events = events ?? message.Events
        });
    }

    private void ReportError(string error) => BackendError?.Invoke(error);

    private void ThrowIfDisposed()
    {
        if (disposed) throw new ObjectDisposedException(nameof(RemoteGameBackend));
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        connection.Dispose();
        foreach (var item in pending.ToArray()) item.Value.TrySetCanceled();
        pending.Clear();
        pendingEvents.Clear();
    }
}
