#nullable disable
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

public sealed class LocalGameBackend : IGameBackend
{
    private readonly Func<BackendState> getState;
    private readonly Func<IReadOnlyList<BackendLegalAction>> getLegalActions;
    private readonly Func<BackendAction, BackendActionResult> submitAction;
    private bool disposed;

    public LocalGameBackend(Func<BackendState> getState,
        Func<IReadOnlyList<BackendLegalAction>> getLegalActions,
        Func<BackendAction, BackendActionResult> submitAction)
    {
        this.getState = getState ?? throw new ArgumentNullException(nameof(getState));
        this.getLegalActions = getLegalActions ?? throw new ArgumentNullException(nameof(getLegalActions));
        this.submitAction = submitAction ?? throw new ArgumentNullException(nameof(submitAction));
    }

    public BackendMode Mode => BackendMode.Local;
    public BackendMatchInfo MatchInfo { get; } = new BackendMatchInfo();
    public BackendState State => getState();
    public IReadOnlyList<BackendLegalAction> LegalActions => getLegalActions();
    public event Action<BackendStateChanged> StateChanged;
    public event Action<BackendEventBatch> EventsReceived;
    public event Action<string> BackendError;

    public Task InitializeAsync(BackendMatchSetup setup, CancellationToken cancellationToken)
    {
        if (disposed) throw new ObjectDisposedException(nameof(LocalGameBackend));
        StateChanged?.Invoke(new BackendStateChanged(State, false));
        return Task.CompletedTask;
    }

    public Task<BackendActionResult> SubmitActionAsync(BackendAction action, CancellationToken cancellationToken)
    {
        if (disposed) throw new ObjectDisposedException(nameof(LocalGameBackend));
        try
        {
            var result = submitAction(action);
            if (result.State != null) StateChanged?.Invoke(new BackendStateChanged(result.State, false));
            if (result.Events.Count > 0) EventsReceived?.Invoke(new BackendEventBatch(result.Events, false));
            return Task.FromResult(result);
        }
        catch (Exception error)
        {
            BackendError?.Invoke(error.Message);
            throw;
        }
    }

    public void Pump() { }
    public void Dispose() { disposed = true; }
}
