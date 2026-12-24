using System.Net;

namespace SoloStone.Server.Host;

// One offline session per desktop player. No journals, permanent ports, login or remote service are needed.
public sealed class LocalPractice : IDisposable
{
    private readonly GameServer server = new(new ServerOptions(IPAddress.Loopback, 0) { PracticeOnly = true });
    private readonly CancellationTokenSource stop = new();
    private readonly Task worker;
    public IPEndPoint Endpoint { get; }

    public LocalPractice()
    {
        Endpoint = server.Start();
        worker = Task.Run(() => server.RunAsync(stop.Token));
    }

    public void Dispose()
    {
        stop.Cancel();
        try { worker.GetAwaiter().GetResult(); }
        finally { server.Dispose(); stop.Dispose(); }
    }
}
