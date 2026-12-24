using System.Net;
using System.Text.Json;
using SoloStone.Server.Core;
using SoloStone.Server.Protocol;

namespace SoloStone.Server.Host;

public sealed record ServerOptions(IPAddress BindAddress, int Port, string? DataDirectory = null,
    int ReconnectSeconds = 45, RoomRulesDto? PlatformRules = null, IReadOnlyList<string>? EnabledRulesets = null)
{
    internal bool PracticeOnly { get; init; }
    public static string DefaultData => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "SoloStoneMatchLab", "runtime");

    public static ServerOptions Parse(string[] args)
    {
        var address = IPAddress.Loopback;
        int port = 17890, reconnect = 45;
        string path = DefaultData;
        RoomRulesDto? platform = null;
        string[]? rulesets = null;
        for (int i = 0; i < args.Length; i++)
        {
            string option = args[i];
            if (++i >= args.Length) throw new ArgumentException($"Missing value for {option}");
            string value = args[i];
            switch (option)
            {
                case "--bind":
                    if (!IPAddress.TryParse(value, out address!) || !PrivateNetwork(address))
                        throw new ArgumentException("Use loopback or a specific private LAN address.");
                    break;
                case "--port":
                    if (!int.TryParse(value, out port) || port is < 0 or > 65535)
                        throw new ArgumentException("Invalid port.");
                    break;
                case "--data": path = Path.GetFullPath(value); break;
                case "--reconnect":
                    if (!int.TryParse(value, out reconnect) || reconnect is < 0 or > 600)
                        throw new ArgumentException("Reconnect seconds must be between 0 and 600.");
                    break;
                case "--policy":
                    platform = JsonSerializer.Deserialize<RoomRulesDto>(File.ReadAllText(value), ProtocolJson.Options)
                        ?? throw new ArgumentException("Expected a room policy.");
                    break;
                case "--rulesets":
                    rulesets = value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                    break;
                default: throw new ArgumentException("Unknown option " + option);
            }
        }
        return new(address, port, path, reconnect, platform, rulesets);
    }

    public static bool PrivateNetwork(IPAddress address) => NetworkScope.IsPrivate(address);
}
