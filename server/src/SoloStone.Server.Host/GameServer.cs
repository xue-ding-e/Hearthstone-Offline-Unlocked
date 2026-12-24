using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using SoloStone.Server.Core;
using SoloStone.Server.Protocol;
using SoloStone.Server.Rules;

namespace SoloStone.Server.Host;

public sealed class GameServer : IDisposable
{
    private readonly TcpListener listener;
    private readonly MatchRegistry rooms;
    private readonly CancellationTokenSource stop = new();
    private readonly ConcurrentDictionary<Task, byte> clients = new();
    private bool started, disposed;
    private int running;

    public GameServer(ServerOptions options, IBoardFactory? projection = null)
    {
        if (!ServerOptions.PrivateNetwork(options.BindAddress)) throw new ArgumentException("Private address required.");
        rooms = new MatchRegistry(options, new RulesetCatalog(), projection);
        listener = new TcpListener(options.BindAddress, options.Port);
    }

    public int RoomCount => rooms.Count;
    public int OnlineCount => rooms.OnlineCount;
    public int ChallengeCount => rooms.ChallengeCount;
    public PairingDesk Pairings() => rooms.Desk();
    public PairingView Schedule(PairPlayersRequest request) => rooms.Schedule(request);
    public PairingView CancelPairing(string id) => rooms.CancelPairing(id);
    public bool Accepting => rooms.Accepting;
    public RoomRulesDto Policy => rooms.Platform;
    public int ConnectionCount => clients.Count;
    public IReadOnlyList<OperatorRoom> ActiveRooms => rooms.Rooms;
    public OperatorView? Inspect(Guid id, bool reveal = false, int? revision = null) => rooms.Inspect(id, reveal, revision);
    public void Configure(RoomRulesDto policy, bool accepting) => rooms.Configure(policy, accepting);
    public IReadOnlyList<string> Rulesets => rooms.Supported;
    public IPEndPoint LocalEndpoint => started ? (IPEndPoint)listener.LocalEndpoint
        : throw new InvalidOperationException("server_not_started");

    public IPEndPoint Start()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (!started)
        {
            listener.Start();
            started = true;
        }
        return LocalEndpoint;
    }

    public async Task RunAsync(CancellationToken cancellationToken = default)
    {
        if (Interlocked.Exchange(ref running, 1) != 0) throw new InvalidOperationException("already_started");
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(stop.Token, cancellationToken);
        Start();
        var cleanup = SweepAsync(linked.Token);
        try
        {
            while (!linked.IsCancellationRequested)
            {
                var client = await listener.AcceptTcpClientAsync(linked.Token);
                if (clients.Count >= 512) { client.Dispose(); continue; }
                var task = ServeAsync(client, linked.Token);
                clients.TryAdd(task, 0);
                _ = task.ContinueWith(done =>
                {
                    clients.TryRemove(done, out _);
                    if (done.IsFaulted) Console.Error.WriteLine("Connection failed: " + done.Exception!.GetBaseException().GetType().Name);
                }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            }
        }
        catch (Exception e) when (linked.IsCancellationRequested && e is OperationCanceledException or SocketException or ObjectDisposedException) { }
        finally
        {
            linked.Cancel();
            listener.Stop();
            await cleanup;
            await Task.WhenAll(clients.Keys);
            started = false;
        }
    }

    private async Task SweepAsync(CancellationToken token)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(500));
        try
        {
            while (await timer.WaitForNextTickAsync(token)) rooms.Sweep(DateTimeOffset.UtcNow);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    private async Task ServeAsync(TcpClient client, CancellationToken token)
    {
        await using var transport = new JsonLineConnection(client);
        var peer = new Peer(client);
        var writer = peer.FlushAsync(transport, token);
        try
        {
            while (!token.IsCancellationRequested)
            {
                using var readTimeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                readTimeout.CancelAfter(peer.Room == null ? TimeSpan.FromSeconds(90) : TimeSpan.FromMinutes(65));
                var message = await transport.ReceiveAsync(readTimeout.Token);
                if (message == null) break;
                string? id = GameSession.ValidId(message.RequestId) ? message.RequestId : null;
                try { rooms.Dispatch(peer, message); }
                catch (MatchException error) { peer.Error(error.Code, id); }
                catch (JsonException) { peer.Error("invalid_payload", id); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { peer.Error("storage_unavailable", id); }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    Console.Error.WriteLine("Match operation failed: " + ex.GetType().Name);
                    peer.Error("match_error", id);
                }
            }
        }
        catch (InvalidDataException) { peer.Error("invalid_frame", null); }
        catch (Exception e) when (e is OperationCanceledException or IOException or SocketException or ObjectDisposedException) { }
        finally
        {
            rooms.Disconnect(peer);
            if (!token.IsCancellationRequested) peer.Room?.Leave(peer);
            peer.Finish();
            try { await writer; }
            catch (Exception e) when (e is OperationCanceledException or IOException or SocketException or ObjectDisposedException) { }
        }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        stop.Cancel();
        listener.Stop();
        stop.Dispose();
    }
}
