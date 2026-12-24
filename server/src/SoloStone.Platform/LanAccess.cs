using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using SoloStone.Server.Protocol;
using Network = System.Net.IPNetwork;

namespace SoloStone.Platform;

// Optional listeners. The default installation keeps just the existing loopback console.
// Only the explicitly listed player downloads can be sent. No directory is served as static content.
public sealed record EarlierRelease(string Version, string Directory);

public sealed record LanSettings(string Address, string Subnet, int PublicPort, int AdminHttpsPort,
    string Certificate, string CertificateKey, string PlayerDirectory, string Version, string Realm = "primary",
    string[]? AdminAddresses = null, EarlierRelease[]? History = null);

public sealed class LanAccess : IDisposable
{
    internal sealed record Download(string Name, string Path, string Sha256, long Bytes, DateTime Written);
    internal static readonly string[] Packages =
        ["SoloStone-Play.exe", "SoloStone-Player-Setup.exe", "SoloStone-Sandbox-Setup.exe", "SoloStone-Players-win-x64.zip",
         "SoloStone-Start.exe"];
    private readonly Network network;
    private readonly HashSet<IPAddress> admins;
    private readonly Dictionary<string, Download> downloads;
    internal LanSettings Settings { get; }
    internal IPAddress Address { get; }
    internal X509Certificate2 Tls { get; }
    private readonly Dictionary<string, Dictionary<string, Download>> versions = new(StringComparer.Ordinal);
    internal static bool ValidVersion(string version) => version is { Length: > 0 and <= 80 } &&
        Regex.IsMatch(version, @"\Aplatform-v[0-9]+\.[0-9]+\.[0-9]+(?:-[0-9A-Za-z]+(?:[.-][A-Za-z0-9]+)*)?\z");

    public static LanAccess Load(string path)
    {
        if (!Path.IsPathFullyQualified(path) || new FileInfo(path) is not { Exists: true, LinkTarget: null, Length: <= 65536 })
            throw new InvalidDataException("invalid_lan_config");
        var s = JsonSerializer.Deserialize<LanSettings>(File.ReadAllText(path), ProtocolJson.Options);
        return new LanAccess(s ?? throw new InvalidDataException("invalid_lan_config"));
    }

    public LanAccess(LanSettings settings)
    {
        Settings = settings;
        if (!IPAddress.TryParse(settings.Address, out var ip) || ip.AddressFamily != AddressFamily.InterNetwork ||
            !NetworkScope.IsPrivate(ip) || IPAddress.IsLoopback(ip) || ip.ToString() != settings.Address ||
            !Network.TryParse(settings.Subnet, out network) || !network.Contains(ip) ||
            network.PrefixLength < 8 || !NetworkScope.IsPrivate(network.BaseAddress) ||
            !NetworkScope.IsPrivate(Last(network)) || settings.PublicPort is < 1024 or > 65535 ||
            settings.AdminHttpsPort is < 1024 or > 65535 || settings.AdminHttpsPort == settings.PublicPort ||
            !ValidVersion(settings.Version))
            throw new InvalidDataException("invalid_lan_listener");
        Address = ip;
        admins = (settings.AdminAddresses ?? []).Select(IPAddress.Parse).ToHashSet();
        if (admins.Any(a => !network.Contains(a))) throw new InvalidDataException("invalid_admin_allowlist");
        if (settings.AdminAddresses != null && admins.Count == 0) throw new InvalidDataException("empty_admin_allowlist");
        downloads = ReadDownloads(settings.PlayerDirectory);
        versions.Add(settings.Version, downloads);
        foreach (var archived in settings.History ?? [])
        {
            if (versions.Count >= 64 || !ValidVersion(archived.Version) || versions.ContainsKey(archived.Version))
                throw new InvalidDataException("invalid_version_history");
            versions.Add(archived.Version, ReadDownloads(archived.Directory, current: false));
        }
        if (!Path.IsPathFullyQualified(settings.Certificate) || !Path.IsPathFullyQualified(settings.CertificateKey) ||
            new FileInfo(settings.CertificateKey).LinkTarget != null || (!OperatingSystem.IsWindows() &&
            ((int)File.GetUnixFileMode(settings.CertificateKey) & 0x3f) != 0))
            throw new InvalidDataException("invalid_lan_key_permissions");
        Tls = X509Certificate2.CreateFromPemFile(settings.Certificate, settings.CertificateKey);
        if (!Tls.HasPrivateKey || DateTime.UtcNow < Tls.NotBefore.ToUniversalTime() ||
            DateTime.UtcNow >= Tls.NotAfter.ToUniversalTime() ||
            !Tls.MatchesHostname(ip.ToString(), allowWildcards: false, allowCommonName: false))
        {
            Tls.Dispose();
            throw new InvalidDataException("invalid_lan_certificate");
        }
    }

    private static IPAddress Last(Network subnet)
    {
        var bytes = subnet.BaseAddress.GetAddressBytes();
        for (int bit = subnet.PrefixLength; bit < 32; bit++) bytes[bit / 8] |= (byte)(128 >> (bit % 8));
        return new IPAddress(bytes);
    }

    internal static Dictionary<string, Download> ReadDownloads(string folder, bool current = true)
    {
        if (!Path.IsPathFullyQualified(folder) || new DirectoryInfo(folder).LinkTarget != null)
            throw new InvalidDataException("invalid_download_directory");
        var sums = new FileInfo(Path.Combine(folder, "SHA256SUMS.txt"));
        if (!sums.Exists || sums.LinkTarget != null || sums.Length > 16384)
            throw new InvalidDataException("invalid_download_manifest");
        var result = new Dictionary<string, Download>(StringComparer.Ordinal);
        foreach (string line in File.ReadLines(sums.FullName))
        {
            if (line.Length < 67 || line[64..66] != "  " || !Packages.Contains(line[66..], StringComparer.Ordinal)) continue;
            var name = line[66..];
            var info = new FileInfo(Path.Combine(folder, name));
            if (!info.Exists || info.LinkTarget != null || info.Length is < 1 or > 536870912)
                throw new InvalidDataException("invalid_player_file");
            using var input = info.OpenRead();
            string hash = Convert.ToHexStringLower(SHA256.HashData(input));
            if (!string.Equals(hash, line[..64], StringComparison.OrdinalIgnoreCase) ||
                !result.TryAdd(name, new(name, info.FullName, hash, info.Length, info.LastWriteTimeUtc)))
                throw new InvalidDataException("invalid_player_checksum");
        }
        if (result.Count == 0 || current && !result.ContainsKey(Packages[0]) ||
            result.ContainsKey("SoloStone-Start.exe") && !result.ContainsKey(Packages[0]))
            throw new InvalidDataException("missing_quick_start");
        return result;
    }

    internal bool Allowed(HttpContext context, bool admin)
    {
        var request = context.Request;
        string origin = (admin ? "https" : "http") + "://" + request.Host;
        int port = admin ? Settings.AdminHttpsPort : Settings.PublicPort;
        return context.Connection.RemoteIpAddress is { } peer && network.Contains(peer) &&
            (!admin || admins.Count == 0 || admins.Contains(peer)) &&
            context.Connection.LocalIpAddress?.Equals(Address) == true && context.Connection.LocalPort == port &&
            request.IsHttps == admin && request.Host.Host == Settings.Address && request.Host.Port == port &&
            (!request.Headers.TryGetValue("Origin", out var from) || from.Count == 1 && from == origin);
    }

    internal async Task Players(HttpContext ctx, PlatformService platform)
    {
        var request = ctx.Request;
        if (!Allowed(ctx, false)) { ctx.Response.StatusCode = 403; return; }
        if (!HttpMethods.IsGet(request.Method) && !HttpMethods.IsHead(request.Method))
        { ctx.Response.StatusCode = 405; return; }
        string path = request.Path.Value ?? "/";
        if (path is "/" or "/versions" or "/versions/") { await FileAsset(ctx, "play.html", "text/html"); return; }
        if (path == "/favicon.ico") { ctx.Response.StatusCode = 204; return; }
        if (path == "/play.css") { await FileAsset(ctx, "play.css", "text/css"); return; }
        if (path == "/play.js") { await FileAsset(ctx, "play.js", "text/javascript"); return; }
        if (path == "/status.json")
        {
            var state = platform.Snapshot();
            var realm = state.Realms.SingleOrDefault(r => r.Settings.Id == Settings.Realm);
            var endpoint = realm?.Settings.Bind == Settings.Address ? realm.Endpoint : null;
            await Results.Json(new
            {
                version = Settings.Version, protocol = state.Protocol, endpoint,
                online = realm?.Running == true && endpoint != null,
                accepting = realm?.Running == true && realm.Settings.Accepting && endpoint != null,
                files = downloads.Values.Select(d => new { name = d.Name, bytes = d.Bytes, sha256 = d.Sha256 })
            }).ExecuteAsync(ctx);
            return;
        }
        if (path == "/versions.json")
        {
            await Results.Json(new { current = Settings.Version,
                versions = versions.Select(v => new { version = v.Key, files = v.Value.Values.Select(d =>
                    new { name = d.Name, bytes = d.Bytes, sha256 = d.Sha256, url = $"/versions/{v.Key}/{d.Name}" }) }) })
                .ExecuteAsync(ctx);
            return;
        }
        // Resolve by an in-memory allowlist. Requests are never combined with filesystem paths.
        string[] pieces = path.Split('/');
        var files = downloads;
        string name;
        if (pieces is ["", "versions", var version, var versioned])
        {
            if (!versions.TryGetValue(version, out files)) { ctx.Response.StatusCode = 404; return; }
            name = versioned;
        }
        else if (pieces is ["", "download", var unversioned]) name = unversioned;
        else if (path == "/SHA256SUMS.txt") name = "SHA256SUMS.txt";
        else { ctx.Response.StatusCode = 404; return; }
        if (name == "SHA256SUMS.txt")
        {
            var bytes = Encoding.ASCII.GetBytes(string.Concat(files.Values.OrderBy(d => d.Name)
                .Select(d => $"{d.Sha256}  {d.Name}\n")));
            await Results.File(bytes, "text/plain", "SHA256SUMS.txt").ExecuteAsync(ctx);
            return;
        }
        // These three download names select a fixed launch mode. The starter binary and digest are identical.
        var lookup = name is "SoloStone-Join.exe" or "SoloStone-Create.exe" or "SoloStone-Practice.exe"
            ? "SoloStone-Start.exe" : name;
        if (!files.TryGetValue(lookup, out var row))
        { ctx.Response.StatusCode = 404; return; }
        var info = new FileInfo(row.Path);
        if (!info.Exists || info.LinkTarget != null || info.Length != row.Bytes || info.LastWriteTimeUtc != row.Written)
        { ctx.Response.StatusCode = 503; return; }
        await Results.File(row.Path, "application/octet-stream", name, enableRangeProcessing: true,
            lastModified: info.LastWriteTimeUtc, entityTag: new Microsoft.Net.Http.Headers.EntityTagHeaderValue("\"" + row.Sha256 + "\""))
            .ExecuteAsync(ctx);
    }

    private static Task FileAsset(HttpContext ctx, string name, string type)
    {
        var stream = typeof(LanAccess).Assembly.GetManifestResourceStream("Console." + name) ??
            throw new InvalidOperationException("missing_lan_page");
        return Results.Stream(stream, type + "; charset=utf-8").ExecuteAsync(ctx);
    }

    public void Dispose() => Tls.Dispose();
}
