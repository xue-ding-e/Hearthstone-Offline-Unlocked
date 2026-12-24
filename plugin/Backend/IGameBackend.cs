#nullable disable
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

public interface IGameBackend : IDisposable
{
    BackendMode Mode { get; }
    BackendMatchInfo MatchInfo { get; }
    BackendState State { get; }
    IReadOnlyList<BackendLegalAction> LegalActions { get; }
    event Action<BackendStateChanged> StateChanged;
    event Action<BackendEventBatch> EventsReceived;
    event Action<string> BackendError;
    Task InitializeAsync(BackendMatchSetup setup, CancellationToken cancellationToken);
    Task<BackendActionResult> SubmitActionAsync(BackendAction action, CancellationToken cancellationToken);
    void Pump();
}
