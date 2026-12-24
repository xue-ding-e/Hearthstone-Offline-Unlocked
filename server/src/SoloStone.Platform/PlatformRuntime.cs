using System.Diagnostics;
using SoloStone.Server.Core;

namespace SoloStone.Platform;

public static class PlatformRuntime
{
    public static async Task<int> RunAsync(string[] args, IBoardFactory? board = null)
    {
        try
        {
            if (args is ["--help"])
            {
                Console.WriteLine("""
                    SoloStone.Platform [--data DIRECTORY] [--admin-port 17889] [--open] [--bind IP] [--port 17890]
                    The default operator console is loopback only. --bind and --port initialize the first realm only.
                    SOLOSTONE_LAN_CONFIG enables a separate player site and HTTPS management listener.
                    Services may set SOLOSTONE_OPERATOR_KEY_FILE to a private file containing 64 hexadecimal characters.
                    Ctrl+C stops the platform. Use one private data directory per installation.
                    """);
                return 0;
            }
            SoloStone.Server.Rules.RulesetCatalog.UseLocalClassicCache();
            var config = PlatformSettings.Parse(args);
            string? keyFile = Environment.GetEnvironmentVariable("SOLOSTONE_OPERATOR_KEY_FILE");
            string? lanFile = Environment.GetEnvironmentVariable("SOLOSTONE_LAN_CONFIG");
            if (lanFile != null && keyFile == null) throw new InvalidDataException("lan_requires_operator_key_file");
            using var lan = lanFile == null ? null : LanAccess.Load(lanFile);
            var web = keyFile == null ? new OperatorWeb() : OperatorWeb.FromKeyFile(keyFile);
            using var platform = new PlatformService(config, board);
            await using var app = web.Build(platform, config.AdminPort, lan);
            await app.StartAsync();
            var address = app.Urls.Single(url => url.StartsWith("http://127.0.0.1:", StringComparison.Ordinal));
            Console.WriteLine("SoloStone Platform    " + address);
            if (lan != null)
            {
                Console.WriteLine($"Player downloads     http://{lan.Address}:{lan.Settings.PublicPort}");
                Console.WriteLine($"Operator (TLS)       https://{lan.Address}:{lan.Settings.AdminHttpsPort}");
            }
            foreach (var realm in platform.Snapshot().Realms)
                Console.WriteLine($"  {realm.Settings.Id}  {realm.Endpoint ?? realm.Problem ?? "stopped"}");
            if (keyFile == null && !Console.IsOutputRedirected)
            {
                Console.WriteLine("Local operator key (keep private, changes on restart)");
                Console.WriteLine(web.LocalKey);
            }
            if (config.Open)
            {
                try { Process.Start(new ProcessStartInfo(address + "/#launch=" + web.OneTimeTicket) { UseShellExecute = true }); }
                catch { Console.Error.WriteLine("Open the local address in a browser and enter the operator key."); }
            }
            Console.WriteLine("Ctrl+C to stop.");
            await app.WaitForShutdownAsync();
            return 0;
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Console.Error.WriteLine("Platform start failed: " + e.Message);
            return 1;
        }
    }
}
