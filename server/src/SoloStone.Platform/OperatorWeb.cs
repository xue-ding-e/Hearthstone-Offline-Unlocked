using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SoloStone.Server.Core;
using SoloStone.Server.Protocol;

namespace SoloStone.Platform;

public sealed class OperatorWeb
{
    // A service manager may provision a private key file. Interactive sessions always default to a fresh key.
    private readonly byte[] key;

    public OperatorWeb() => key = RandomNumberGenerator.GetBytes(32);
    private OperatorWeb(byte[] secret) => key = secret;

    public static OperatorWeb FromKeyFile(string path)
    {
        if (!Path.IsPathFullyQualified(path)) throw new InvalidDataException("operator_key_requires_absolute_path");
        var file = new FileInfo(path);
        if (!file.Exists || file.LinkTarget != null || file.Length is < 64 or > 66)
            throw new InvalidDataException("invalid_operator_key_file");
        if (!OperatingSystem.IsWindows() && (file.UnixFileMode &
            (UnixFileMode.GroupRead | UnixFileMode.OtherRead | UnixFileMode.GroupWrite | UnixFileMode.OtherWrite)) != 0)
            throw new InvalidDataException("operator_key_file_permissions");
        string value = File.ReadAllText(file.FullName, Encoding.ASCII).TrimEnd('\r', '\n');
        var secret = new byte[32];
        if (value.Length != 64 || Convert.FromHexString(value, secret, out int chars, out int bytes) !=
            System.Buffers.OperationStatus.Done || chars != 64 || bytes != secret.Length)
            throw new InvalidDataException("invalid_operator_key_file");
        return new OperatorWeb(secret);
    }
    private string? ticket = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24));
    private readonly DateTimeOffset expires = DateTimeOffset.UtcNow.AddMinutes(1);
    public string LocalKey => Convert.ToHexStringLower(key);
    internal string? OneTimeTicket => ticket;

    private bool Authorized(HttpRequest request)
    {
        string? token = request.Headers["X-Operator-Key"];
        if (token?.Length != 64) return false;
        Span<byte> candidate = stackalloc byte[32];
        return Convert.FromHexString(token, candidate, out int chars, out int bytes) == System.Buffers.OperationStatus.Done
            && chars == 64 && bytes == 32 && CryptographicOperations.FixedTimeEquals(key, candidate);
    }

    private static IResult Asset(string file, string type)
    {
        using var stream = typeof(OperatorWeb).Assembly.GetManifestResourceStream("Console." + file)
            ?? throw new FileNotFoundException("Operator asset missing");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return Results.Text(reader.ReadToEnd(), type, Encoding.UTF8);
    }

    public WebApplication Build(PlatformService control, int port, LanAccess? lan = null)
    {
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { Args = [] });
        builder.Configuration.Sources.Clear();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(options =>
        {
            options.AddServerHeader = false;
            options.Limits.MaxRequestBodySize = 2 * 1024 * 1024;
            options.Listen(IPAddress.Loopback, port);
            if (lan != null)
            {
                options.Listen(lan.Address, lan.Settings.PublicPort);
                options.Listen(lan.Address, lan.Settings.AdminHttpsPort, endpoint => endpoint.UseHttps(lan.Tls));
            }
        });
        builder.Services.ConfigureHttpJsonOptions(json =>
        {
            json.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower;
            json.SerializerOptions.UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow;
            json.SerializerOptions.AllowDuplicateProperties = false;
            json.SerializerOptions.MaxDepth = 24;
        });
        var app = builder.Build();
        app.Use(async (http, next) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            http.Response.Headers["Referrer-Policy"] = "no-referrer";
            http.Response.Headers["X-Content-Type-Options"] = "nosniff";
            http.Response.Headers["Content-Security-Policy"] = "default-src 'self'; base-uri 'none'; frame-ancestors 'none'; object-src 'none'";
            var request = http.Request;
            if (lan != null && http.Connection.LocalIpAddress?.Equals(lan.Address) == true)
            {
                // Dispatch before any management endpoint. The download listener never reaches the control plane.
                if (http.Connection.LocalPort == lan.Settings.PublicPort)
                {
                    await lan.Players(http, control);
                    return;
                }
                if (!lan.Allowed(http, true) || request.Path.StartsWithSegments("/session"))
                { http.Response.StatusCode = 403; return; }
            }
            else if (request.Host.Host != "127.0.0.1" || http.Connection.RemoteIpAddress == null ||
                !IPAddress.IsLoopback(http.Connection.RemoteIpAddress)
                || request.Headers.TryGetValue("Origin", out var origin) && origin != "http://" + request.Host)
            { http.Response.StatusCode = 403; return; }
            if (request.Path.StartsWithSegments("/api") && !Authorized(request))
            { http.Response.StatusCode = 401; return; }
            try { await next(http); }
            catch (Exception e) when (!http.Response.HasStarted && e is not OutOfMemoryException and not OperationCanceledException)
            {
                string error = e switch
                {
                    MatchException m => m.Code,
                    InvalidDataException => "replay_invalid",
                    System.Net.Sockets.SocketException => "bind_failed",
                    IOException or UnauthorizedAccessException => "storage_unavailable",
                    _ => "invalid_request"
                };
                http.Response.StatusCode = 400;
                await http.Response.WriteAsJsonAsync(new { error });
            }
        });
        app.MapGet("/", () => Asset("index.html", "text/html"));
        app.MapGet("/app.js", () => Asset("app.js", "text/javascript"));
        app.MapGet("/app.css", () => Asset("app.css", "text/css"));
        app.MapPost("/session", (HttpRequest request) =>
        {
            string? issued = Volatile.Read(ref ticket);
            if (issued == null || DateTimeOffset.UtcNow > expires || request.Headers["X-Launch-Ticket"] != issued ||
                Interlocked.CompareExchange(ref ticket, null, issued) != issued) return Results.Unauthorized();
            return Results.Ok(new { key = LocalKey });
        });
        app.MapGet("/api/status", control.Snapshot);
        app.MapPost("/api/realms", (RealmSettings row) => { control.Add(row); return Results.Ok(); });
        app.MapPost("/api/realms/{id}/rules", (string id, RuleUpdate update) =>
        { control.ChangeRules(id, update); return Results.Ok(); });
        app.MapPost("/api/realms/{id}/power", (string id, bool enabled) =>
        { control.Power(id, enabled); return Results.Ok(); });
        app.MapGet("/api/realms/{id}/catalog/{kind}", (string id, string kind, string? q) => control.Search(id, kind, q));
        app.MapGet("/api/realms/{id}/pairings", (string id) => control.Pairings(id));
        app.MapPost("/api/realms/{id}/pairings",
            (string id, SoloStone.Server.Host.PairPlayersRequest pair) => control.Pair(id, pair));
        app.MapPost("/api/realms/{id}/pairings/{pair:guid}/cancel",
            (string id, Guid pair) => control.CancelPair(id, pair));
        app.MapGet("/api/realms/{id}/history", (string id) => control.History(id));
        app.MapGet("/api/realms/{id}/standings", (string id) => control.Standings(id));
        app.MapGet("/api/realms/{id}/matches/{match:guid}", (string id, Guid match, bool? reveal, int? revision) =>
            control.Inspect(id, match, reveal == true, revision));
        app.MapPost("/api/realms/{id}/matches/{match:guid}/verify", (string id, Guid match) =>
        {
            var game = control.Replay(id, match);
            return new { version = game.Version, receipts = game.CompletedOpenings().Count,
                hash = game.BuildSnapshot(1).PublicHash };
        });
        app.MapPost("/api/realms/{id}/matches/{match:guid}/compare", async (string id, Guid match, HttpRequest request) =>
        {
            if (request.ContentType != "text/plain") return Results.BadRequest(new { error = "receipt_format" });
            using var input = new StreamReader(request.Body, new UTF8Encoding(false, true));
            string text = await input.ReadToEndAsync(request.HttpContext.RequestAborted);
            var game = control.Replay(id, match);
            try
            {
                int count = ReceiptVerifier.Compare(game, new StringReader(text));
                return Results.Ok(new { count });
            }
            catch (InvalidDataException ex) { return Results.BadRequest(new { error = ex.Message }); }
            catch (JsonException) { return Results.BadRequest(new { error = "receipt_format" }); }
        });
        return app;
    }
}
