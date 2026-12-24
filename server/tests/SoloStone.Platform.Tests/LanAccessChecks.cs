using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using SoloStone.Platform;

internal static class LanAccessChecks
{
    internal static async Task Run(string root, PlatformService service)
    {
        // Synthetic subnet used only in DefaultHttpContext. No interface is bound in these checks.
        static string Address(byte host, byte subnet = 20) =>
            new IPAddress(new byte[] { 192, 168, subnet, host }).ToString();
        string ip = Address(10);
        string peer = Address(28);
        static void Check(bool condition, string what)
        {
            if (!condition) throw new InvalidOperationException(what);
        }
        static void Reject(LanSettings bad)
        {
            try { using var blocked = new LanAccess(bad); }
            catch (InvalidDataException) { return; }
            throw new InvalidOperationException("Unexpected LAN config accepted");
        }
        string folder = Directory.CreateDirectory(Path.Combine(root, "distribution")).FullName;
        string history = Directory.CreateDirectory(Path.Combine(root, "earlier")).FullName;
        string cert = Path.Combine(root, "test-cert.pem"), key = Path.Combine(root, "test-key.pem");
        using var rsa = RSA.Create(2048);
        var req = new CertificateRequest("CN=SoloStoneTest", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var san = new SubjectAlternativeNameBuilder();
        san.AddIpAddress(IPAddress.Parse(ip));
        req.CertificateExtensions.Add(san.Build());
        using var self = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddHours(-1), DateTimeOffset.UtcNow.AddDays(1));
        File.WriteAllText(cert, self.ExportCertificatePem());
        File.WriteAllText(key, rsa.ExportPkcs8PrivateKeyPem());
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(key, UnixFileMode.UserRead | UnixFileMode.UserWrite);

        static void FileFor(string dir, string name, string value)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(value);
            File.WriteAllBytes(Path.Combine(dir, name), bytes);
            File.AppendAllText(Path.Combine(dir, "SHA256SUMS.txt"),
                Convert.ToHexStringLower(SHA256.HashData(bytes)) + "  " + name + "\n");
        }
        FileFor(folder, "SoloStone-Play.exe", "combined");
        FileFor(folder, "SoloStone-Start.exe", "bootstrap");
        FileFor(folder, "operator.key", "do-not-serve");
        FileFor(folder, "SoloStone-Platform-win-x64.zip", "operator only");
        FileFor(history, "SoloStone-Player-Setup.exe", "legacy");
        var config = new LanSettings(ip, Address(0) + "/24", 17891, 17892, cert, key, folder,
            "platform-v2.0.0-preview.2", AdminAddresses: [peer], History: [new("platform-v1.0.0", history)]);
        Reject(config with { Address = "0.0.0.0" });
        Reject(config with { Address = Address(1, 40) });
        Reject(config with { Subnet = "0.0.0.0/0" });
        Reject(config with { Version = "platform-v1.2.3/../../" });
        Reject(config with { AdminHttpsPort = 17891 });
        Reject(config with { AdminAddresses = [] });
        Reject(config with { History = [new(config.Version, history)] });
        using var lan = new LanAccess(config);
        using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        DefaultHttpContext Context(string path, bool admin = false, string? from = null)
        {
            var http = new DefaultHttpContext { RequestServices = services };
            http.Connection.LocalIpAddress = IPAddress.Parse(ip);
            http.Connection.RemoteIpAddress = IPAddress.Parse(from ?? peer);
            http.Connection.LocalPort = admin ? config.AdminHttpsPort : config.PublicPort;
            http.Request.Host = new HostString(ip, http.Connection.LocalPort);
            http.Request.Scheme = admin ? "https" : "http";
            http.Request.Method = "GET";
            http.Request.Path = path;
            http.Response.Body = new MemoryStream();
            return http;
        }
        Check(lan.Allowed(Context("/", true), true), "allowed operator refused");
        Check(!lan.Allowed(Context("/", false), true) && !lan.Allowed(Context("/", true), false), "listener mix-up");
        Check(!lan.Allowed(Context("/", true, Address(29)), true), "operator allowlist ignored");
        Check(!lan.Allowed(Context("/", false, Address(28, 21)), false), "out-of-subnet client admitted");
        var forged = Context("/", true);
        forged.Request.Headers.Origin = "http://" + ip + ":17891";
        Check(!lan.Allowed(forged, true), "cross-origin operator request");
        var badHost = Context("/");
        badHost.Request.Host = new HostString("localhost", config.PublicPort);
        Check(!lan.Allowed(badHost, false), "incorrect Host");
        async Task<string> Read(string path, int code = 200)
        {
            var ctx = Context(path);
            await lan.Players(ctx, service);
            Check(ctx.Response.StatusCode == code, "Unexpected HTTP status for " + path);
            return Encoding.UTF8.GetString(((MemoryStream)ctx.Response.Body).ToArray());
        }
        foreach (string path in new[] { "/api/status", "/operator.key", "/download/operator.key",
                 "/download/SoloStone-Platform-win-x64.zip", "/versions/../operator.key", "/app.js",
                 "/versions/platform-v1.0.0/SoloStone-Play.exe" }) await Read(path, 404);
        string index = await Read("/versions.json");
        Check(index.Contains("platform-v1.0.0") && !index.Contains("operator.key") && !index.Contains("Host.dll") &&
            !index.Contains("Platform-win") && !index.Contains("private"), "unexpected version listing");
        Check((await Read("/")).Contains("下载完整懒人包"), "missing web client");
        Check((await Read("/versions/platform-v1.0.0/SoloStone-Player-Setup.exe")) == "legacy", "historical package");
        Check((await Read("/download/SoloStone-Practice.exe")) == "bootstrap", "direct launch alias");
        Check(!(await Read("/status.json")).Contains("rooms"), "private roster surfaced");
        File.WriteAllText(Path.Combine(folder, "SoloStone-Play.exe"), "different bytes");
        await Read("/download/SoloStone-Play.exe", 503);
        Reject(config);
        Console.WriteLine("PASS LAN audience isolation, historical downloads, source origins, roles and checksum drift");
    }
}
