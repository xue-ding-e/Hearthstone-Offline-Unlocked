using System.Net;
using SoloStone.Server.Host;
using SoloStone.Server.Protocol;
using SoloStone.Server.Rules;

namespace SoloStone.Platform;

public sealed record PlatformSettings(string Directory, int AdminPort, string Bind, int Port, bool Open)
{
    public static PlatformSettings Parse(string[] args)
    {
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SoloStonePlatform");
        int admin = 17889, game = 17890;
        string bind = "127.0.0.1";
        bool open = false;
        for (int i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            if (arg == "--open") { open = true; continue; }
            if (++i == args.Length) throw new ArgumentException("Missing value for " + arg);
            string value = args[i];
            switch (arg)
            {
                case "--data": root = Path.GetFullPath(value); break;
                case "--admin-port": admin = int.Parse(value); break;
                case "--port": game = int.Parse(value); break;
                case "--bind": bind = value; break;
                default: throw new ArgumentException("Unknown option " + arg);
            }
        }
        if (admin is < 0 or > 65535 || game is < 0 or > 65535
            || !IPAddress.TryParse(bind, out var address) || !ServerOptions.PrivateNetwork(address))
            throw new ArgumentException("Expected a loopback or private LAN address and a valid port.");
        return new(root, admin, bind, game, open);
    }
}

public sealed record RealmSettings(string Id, string Name, string Bind, int Port, string[] Rulesets,
    RoomRulesDto Rules, int ReconnectSeconds = 45, bool Accepting = true, bool Enabled = true);

public sealed record RuleUpdate(RoomRulesDto Rules, bool Accepting);

public sealed record RealmView(RealmSettings Settings, bool Running, string? Endpoint, int Connections,
    IReadOnlyList<OperatorRoom> Rooms, string? Problem, int OnlinePlayers = 0, int PendingChallenges = 0);

public sealed record ArchivedMatch(Guid Id, DateTime Updated, string Mode, string Ruleset, string Phase,
    string A, string B, int? Winner, long Version);

public sealed record PlatformView(int Protocol, IReadOnlyList<string> Rulesets, IReadOnlyList<RealmView> Realms,
    string Engine, DateTimeOffset Started);
