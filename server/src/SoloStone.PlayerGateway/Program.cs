using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.RateLimiting;
using SoloStone.Server.Protocol;

// A private-network service, only reachable through the two loopback ends of an administrator-managed tunnel.
// It serves exactly one verified player executable and talks to one configured private match endpoint.
// No management, key, game, personal save or replay directory is exposed.
if (args.Length != 0) throw new ArgumentException("This service is configured through HOU_GATEWAY_CONFIG.");
var configFile = Environment.GetEnvironmentVariable("HOU_GATEWAY_CONFIG");
await using var application = PlayerGateway.Create(configFile);
await application.RunAsync();

public static class PlayerGateway
{
    public static WebApplication Create(string? configFile)
    {
        if (!Path.IsPathFullyQualified(configFile ?? "") || new FileInfo(configFile!).LinkTarget != null)
            throw new InvalidDataException("gateway_configuration_required");
        var cfg = JsonSerializer.Deserialize<Settings>(File.ReadAllBytes(configFile!), ProtocolJson.Options)
            ?? throw new InvalidDataException("invalid_gateway");
        var gateway = WebSocketMatchTransport.Site(cfg.Host);
        if (gateway.Host != cfg.Host || cfg.Port is < 1024 or > 65535 ||
            cfg.DownloadKibPerSecond is < 0 or > 102400 or (> 0 and < 64) ||
            !IPAddress.TryParse(cfg.RealmAddress, out var host) || !NetworkScope.IsPrivate(host) ||
            cfg.RealmPort is < 1024 or > 65535 or 17889 or 17891 or 17892 || cfg.RealmPort == cfg.Port ||
            !Path.IsPathFullyQualified(cfg.TicketFile) || !Path.IsPathFullyQualified(cfg.PlayerFile) ||
            Path.GetFileName(cfg.PlayerFile) != "SoloStone-Play.exe" || cfg.PlayerDigest?.Length != 64)
            throw new InvalidDataException("invalid_gateway");
        var realm = new IPEndPoint(host, cfg.RealmPort);
        var secret = new FileInfo(cfg.TicketFile);
        if (!secret.Exists || secret.Length is < 24 or > 28 || secret.LinkTarget != null ||
            (!OperatingSystem.IsWindows() && ((int)File.GetUnixFileMode(secret.FullName) & 0x3f) != 0))
            throw new InvalidDataException("invalid_ticket_file");
        var ticket = File.ReadAllText(secret.FullName, Encoding.ASCII).Trim();
        if (!WebSocketMatchTransport.ValidTicket(ticket)) throw new InvalidDataException("invalid_ticket");
        var hash = SHA256.HashData(Encoding.ASCII.GetBytes(ticket.ToLowerInvariant()));
        ticket = "";
        var release = new FileInfo(cfg.PlayerFile);
        if (!release.Exists || release.Length is < 1 or > 200_000_000 || release.LinkTarget != null)
            throw new InvalidDataException("invalid_player_file");
        var stamp = release.LastWriteTimeUtc;
        long length = release.Length;
        using (var input = release.OpenRead())
            if (Convert.ToHexStringLower(SHA256.HashData(input)) != cfg.PlayerDigest)
                throw new InvalidDataException("invalid_player_hash");
        var sessions = new Sessions();
        var players = new SemaphoreSlim(64, 64);
        var downloads = new SemaphoreSlim(6, 6);
        var budget = new DownloadBudget(cfg.DownloadKibPerSecond);
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(k =>
        {
            k.AddServerHeader = false;
            k.Limits.MaxRequestBodySize = 2048;
            k.Limits.MaxConcurrentConnections = 196;
            k.Limits.MaxConcurrentUpgradedConnections = 64;
            k.Limits.RequestHeadersTimeout = TimeSpan.FromSeconds(10);
            k.Listen(IPAddress.Loopback, cfg.Port);
        });
        builder.Services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = 429;
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(c =>
                RateLimitPartition.GetFixedWindowLimiter(c.Request.Headers["X-Hou-Client"].ToString(), _ =>
                    new FixedWindowRateLimiterOptions { PermitLimit = 80, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
        });
        var app = builder.Build();
        app.Lifetime.ApplicationStopped.Register(() => { players.Dispose(); downloads.Dispose(); });
        app.Use(async (ctx, next) =>
        {
            var req = ctx.Request;
            var headers = ctx.Response.Headers;
            headers.CacheControl = "no-store";
            headers.ContentSecurityPolicy = "default-src 'none'; style-src 'unsafe-inline'; base-uri 'none'; frame-ancestors 'none'; form-action 'self'";
            headers["Referrer-Policy"] = "no-referrer";
            headers.XContentTypeOptions = "nosniff";
            if (ctx.Connection.RemoteIpAddress == null || !IPAddress.IsLoopback(ctx.Connection.RemoteIpAddress) ||
                req.Host.Value != cfg.Host || req.Headers["X-Forwarded-Proto"] != "https" ||
                !IPAddress.TryParse(req.Headers["X-Hou-Client"], out _) || req.QueryString.HasValue ||
                req.Headers.Origin.Count > 0 && req.Headers.Origin.ToString() != "https://" + cfg.Host)
            { ctx.Response.StatusCode = 403; return; }
            try { await next(); }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                if (ex is not (BadHttpRequestException or InvalidDataException or OperationCanceledException))
                    Console.Error.WriteLine("Player gateway request failed " + ex.GetType().Name + " at " + ex.TargetSite?.Name);
                if (!ctx.Response.HasStarted) ctx.Response.StatusCode = ex is BadHttpRequestException or InvalidDataException ? 400 : 503;
                else ctx.Abort();
            }
        });
        app.UseRateLimiter();
        app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(18) });

        bool Accepts(string? value) => WebSocketMatchTransport.ValidTicket(value) &&
            CryptographicOperations.FixedTimeEquals(hash, SHA256.HashData(Encoding.ASCII.GetBytes(value!.ToLowerInvariant())));

        static string Page(string name)
        {
            using var input = typeof(Settings).Assembly.GetManifestResourceStream("Pages." + name + ".html")
                ?? throw new InvalidOperationException("missing_page");
            using var reader = new StreamReader(input, Encoding.UTF8);
            return reader.ReadToEnd();
        }

        bool Authorized(HttpContext c) => sessions.Contains(c.Request.Headers["X-Hou-Session"].ToString());
        var login = Page("login");
        var home = Page("player").Replace("{SHA256}", cfg.PlayerDigest)
            .Replace("{MIB}", (length / 1048576.0).ToString("F1", System.Globalization.CultureInfo.InvariantCulture));
        app.MapGet("/hs/health", () => Results.Text("ok\n", "text/plain"));
        app.MapGet("/hs/", (HttpContext c) => Results.Content(Authorized(c) ? home : login.Replace("{NOTICE}", ""), "text/html; charset=utf-8"));
        app.MapPost("/hs/access", async (HttpContext c) =>
        {
            if (!c.Request.HasFormContentType) return Results.BadRequest();
            var form = await c.Request.ReadFormAsync(c.RequestAborted);
            if (!Accepts(form["code"].ToString().Trim()))
                return Results.Content(login.Replace("{NOTICE}", "测试码不正确，请重新粘贴。"), "text/html; charset=utf-8", statusCode: 401);
            c.Response.Cookies.Append("housession", sessions.Open(), new CookieOptions {
                Path = "/hs/", HttpOnly = true, Secure = true, SameSite = SameSiteMode.Strict, MaxAge = TimeSpan.FromHours(8) });
            return Results.Redirect("/hs/");
        });
        app.MapMethods("/hs/download", ["GET", "HEAD"], async (HttpContext c) =>
        {
            if (!Authorized(c)) { c.Response.StatusCode = 401; return; }
            if (!downloads.Wait(0)) { c.Response.StatusCode = 429; c.Response.Headers.RetryAfter = "15"; return; }
            try
            {
                var file = new FileInfo(release.FullName);
                if (!file.Exists || file.LinkTarget != null || file.Length != length || file.LastWriteTimeUtc != stamp)
                { Console.Error.WriteLine("Player installation file changed."); c.Response.StatusCode = 503; return; }
                await using var stream = budget.Apply(file.Open(new FileStreamOptions {
                    Mode = FileMode.Open, Access = FileAccess.Read, Share = FileShare.Read,
                    Options = FileOptions.Asynchronous | FileOptions.SequentialScan }));
                await Results.File(stream, "application/octet-stream", release.Name, lastModified: stamp,
                    entityTag: new Microsoft.Net.Http.Headers.EntityTagHeaderValue("\"" + cfg.PlayerDigest + "\""),
                    enableRangeProcessing: true).ExecuteAsync(c);
            }
            finally { downloads.Release(); }
        });

        app.MapGet("/hs/play", async (HttpContext c) =>
        {
            if (!Accepts(c.Request.Headers[WebSocketMatchTransport.TicketHeader].ToString())) { c.Response.StatusCode = 401; return; }
            if (!c.WebSockets.IsWebSocketRequest || c.Request.Headers.Origin.Count > 0 ||
                !c.WebSockets.WebSocketRequestedProtocols.Contains(WebSocketMatchTransport.Subprotocol))
            { c.Response.StatusCode = 400; return; }
            if (!players.Wait(0)) { c.Response.StatusCode = 429; return; }
            try
            {
                using var stop = CancellationTokenSource.CreateLinkedTokenSource(c.RequestAborted, app.Lifetime.ApplicationStopping);
                using var backend = new TcpClient(realm.AddressFamily);
                using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop.Token))
                {
                    timeout.CancelAfter(TimeSpan.FromSeconds(6));
                    await backend.ConnectAsync(realm.Address, realm.Port, timeout.Token);
                }
                using var ws = await c.WebSockets.AcceptWebSocketAsync(WebSocketMatchTransport.Subprotocol);
                await using var player = WebSocketMatchTransport.FromAcceptedSocket(ws);
                await using var game = new JsonLineConnection(backend);
                var inbound = Forward(player, game, true, stop.Token);
                var outbound = Forward(game, player, false, stop.Token);
                await Task.WhenAny(inbound, outbound);
                stop.Cancel();
                await Task.WhenAll(inbound, outbound);
            }
            finally { players.Release(); }
        });

        return app;
    }

    private static async Task Forward(IMatchTransport source, IMatchTransport destination, bool incoming, CancellationToken cancel)
    {
        long since = Environment.TickCount64;
        int count = 0;
        bool hello = false;
        try
        {
            while (!cancel.IsCancellationRequested)
            {
                using var timer = CancellationTokenSource.CreateLinkedTokenSource(cancel);
                timer.CancelAfter(TimeSpan.FromSeconds(incoming ? hello ? 85 : 15 : 105));
                var msg = await source.ReceiveAsync(timer.Token);
                if (msg == null) return;
                if (incoming)
                {
                    if (!hello && msg.Type != ProtocolMessageTypes.Hello) return;
                    if (msg.ProtocolVersion != ProtocolConstants.CurrentVersion || msg.RequestId is not { Length: > 0 and <= 96 } ||
                        msg.Type is not { Length: > 0 and <= 40 }) return;
                    hello = true;
                    if (Environment.TickCount64 - since >= 1000) { count = 0; since = Environment.TickCount64; }
                    if (++count > 48) return;
                }
                timer.CancelAfter(TimeSpan.FromSeconds(15));
                await destination.SendAsync(msg, timer.Token);
            }
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException or SocketException or InvalidDataException) { }
    }

}

internal sealed record Settings(string Host, int Port, string RealmAddress, int RealmPort, string TicketFile, string PlayerFile, string PlayerDigest,
    int DownloadKibPerSecond = 0);

internal sealed class Sessions
{
    private readonly Dictionary<string, DateTimeOffset> active = new(StringComparer.Ordinal);
    public string Open()
    {
        lock (active)
        {
            var now = DateTimeOffset.UtcNow;
            foreach (var key in active.Where(kv => kv.Value <= now).Select(kv => kv.Key).ToArray()) active.Remove(key);
            if (active.Count >= 512) active.Remove(active.MinBy(x => x.Value).Key);
            var id = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
            active.Add(id, now.AddHours(8));
            return id;
        }
    }
    public bool Contains(string id)
    {
        lock (active) return id.Length == 64 && active.TryGetValue(id, out var end) && end > DateTimeOffset.UtcNow;
    }
}
