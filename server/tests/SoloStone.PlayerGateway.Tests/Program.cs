using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SoloStone.Server.Host;
using SoloStone.Server.Protocol;

static void Check(bool ok, string task)
{
    if (!ok) throw new InvalidOperationException(task);
}

var dir = Directory.CreateTempSubdirectory("hou-test-");
using var stop = new CancellationTokenSource(TimeSpan.FromMinutes(2));
var ct = stop.Token;
using var host = new GameServer(new(IPAddress.Loopback, 0, null));
var realm = host.Start();
var runner = host.RunAsync(ct);
try
{
    foreach (var invalid in new[] { "localhost", "127.0.0.1", "https://games.example", "site.example/test", "user@example.org", "127.0.0.1:42", "x.example?x", "x.example#f" })
    {
        try { WebSocketMatchTransport.Site(invalid); throw new Exception("accepted invalid endpoint"); }
        catch (InvalidDataException) { }
    }
    Check(WebSocketMatchTransport.Site("players.example.org").AbsoluteUri == "wss://players.example.org/hs/play", "origin");
    var ticket = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(12));
    var secret = Path.Combine(dir.FullName, "ticket");
    var program = Path.Combine(dir.FullName, "SoloStone-Play.exe");
    var config = Path.Combine(dir.FullName, "config.json");
    File.WriteAllText(secret, ticket);
    if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(secret, UnixFileMode.UserRead | UnixFileMode.UserWrite);
    var payload = Encoding.ASCII.GetBytes("MZ" + new string('a', 131070));
    File.WriteAllBytes(program, payload);
    int port;
    using (var bind = new TcpListener(IPAddress.Loopback, 0))
    {
        bind.Start();
        port = ((IPEndPoint)bind.LocalEndpoint).Port;
    }
    var settings = new { host = "players.example.org", port, realm_address = realm.Address.ToString(),
        realm_port = realm.Port, player_file = program, ticket_file = secret, download_kib_per_second = 256,
        player_digest = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(program))) };
    File.WriteAllText(config, JsonSerializer.Serialize(settings));
    await using var gateway = PlayerGateway.Create(config);
    await gateway.StartAsync(ct);
    try
    {
        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false, UseProxy = false })
            { BaseAddress = new($"http://127.0.0.1:{port}") };
        async Task<HttpResponseMessage> Get(string path, int status)
        {
            var response = await http.GetAsync(path, ct);
            Check((int)response.StatusCode == status, "unexpected status " + path + " " + response.StatusCode);
            string body = await response.Content.ReadAsStringAsync(ct);
            Check(!body.Contains(ticket) && !body.Contains(secret), "secret was disclosed");
            return response;
        }
        await Get("/hs/health", 403);
        http.DefaultRequestHeaders.Host = settings.host;
        http.DefaultRequestHeaders.Add("X-Forwarded-Proto", "https");
        http.DefaultRequestHeaders.Add("X-Hou-Client", "127.0.0.1");
        await Get("/hs/health", 200);
        await Get("/hs/", 200);
        await Get("/hs/play", 401);
        await Get("/hs/download", 401);
        await Get("/hs/download?token=dummy", 403);
        foreach (string forbidden in new[] { "/api/status", "/hs/api/status", "/hs/operator.key", "/hs/game/Hearthstone.exe", "/hs/SoloStone-Private.exe" })
            await Get(forbidden, 404);
        http.DefaultRequestHeaders.Add("Origin", "https://untrusted.example.org");
        await Get("/hs/", 403);
        http.DefaultRequestHeaders.Remove("Origin");
        async Task<HttpResponseMessage> Login(string value) => await http.PostAsync("/hs/access",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["code"] = value }), ct);
        using (var failed = await Login("wrong")) Check((int)failed.StatusCode == 401, "wrong code");
        using var signed = await Login(ticket);
        Check((int)signed.StatusCode == 302, "login");
        string cookie = signed.Headers.GetValues("Set-Cookie").Single();
        Check(new[] { "httponly", "secure", "samesite=strict", "path=/hs/" }.All(x => cookie.Contains(x, StringComparison.OrdinalIgnoreCase)),
            "unsafe download session");
        http.DefaultRequestHeaders.Add("X-Hou-Session", cookie.Split(';')[0].Split('=')[1]);
        using var page = await Get("/hs/", 200);
        Check((await page.Content.ReadAsStringAsync(ct)).Contains(settings.player_digest), "installer receipt");
        http.DefaultRequestHeaders.Range = new(0, 1);
        using var file = await Get("/hs/download", 206);
        Check((await file.Content.ReadAsStringAsync(ct)) == "MZ", "download range");
        http.DefaultRequestHeaders.Range = null;
        var timer = System.Diagnostics.Stopwatch.StartNew();
        var copies = await Task.WhenAll(http.GetByteArrayAsync("/hs/download", ct), http.GetByteArrayAsync("/hs/download", ct));
        Check(copies.All(copy => copy.SequenceEqual(payload)), "download differs");
        Check(timer.ElapsedMilliseconds >= 800, "simultaneous downloads did not share one budget");
        using var partial = new HttpRequestMessage(HttpMethod.Get, "/hs/download");
        partial.Headers.Range = new(payload.Length - 8111, null);
        using var tail = await http.SendAsync(partial, ct);
        Check(tail.StatusCode == HttpStatusCode.PartialContent &&
            (await tail.Content.ReadAsByteArrayAsync(ct)).SequenceEqual(payload.TakeLast(8111)), "resumed bytes");
        Console.WriteLine("PASS shared download budget and resumed range");
        File.AppendAllText(program, "changed");
        await Get("/hs/download", 503);
        using var ws = new ClientWebSocket();
        ws.Options.Proxy = null;
        ws.Options.SetRequestHeader("Host", settings.host);
        ws.Options.SetRequestHeader("X-Forwarded-Proto", "https");
        ws.Options.SetRequestHeader("X-Hou-Client", "127.0.0.1");
        ws.Options.SetRequestHeader(WebSocketMatchTransport.TicketHeader, ticket);
        ws.Options.AddSubProtocol(WebSocketMatchTransport.Subprotocol);
        await ws.ConnectAsync(new($"ws://127.0.0.1:{port}/hs/play"), ct);
        await using var match = await MatchClient.NegotiateAsync(WebSocketMatchTransport.FromAcceptedSocket(ws),
            "test-app", host.Rulesets, ct);
        await match.SendAsync(ProtocolMessageTypes.Ping, new { }, ct);
        Check((await match.ReadAsync(ct)).Type == ProtocolMessageTypes.Pong, "gateway match protocol");
        Console.WriteLine("PASS isolated player gateway, code, session, range, changed file, private paths and WebSocket negotiation");
    }
    finally { await gateway.StopAsync(); }
}
finally
{
    stop.Cancel();
    await runner;
    dir.Delete(true);
}
