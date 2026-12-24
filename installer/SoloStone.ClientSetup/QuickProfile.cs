using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace SoloStone.ClientSetup;

// The site may select a private endpoint at packaging time. This resource contains no credentials.
internal static class QuickProfile
{
    internal const string PracticeResource = "SoloStone.Practice.zip";
    internal const string PlayerResource = "SoloStone.Player.zip";
    internal const string SandboxResource = "SoloStone.Client.zip";
    internal const string EndpointResource = "SoloStone.Endpoint.txt";

    internal static IPEndPoint Parse(string value)
    {
        string[] parts = value.Trim().Split(':');
        if (parts.Length != 2 || !IPAddress.TryParse(parts[0], out var ip) ||
            ip.AddressFamily != AddressFamily.InterNetwork || ip.ToString() != parts[0] ||
            !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var port) ||
            port < 1 || port > 65535)
            throw new InvalidDataException("请使用 IPv4 地址和对战端口，用半角冒号隔开。");
        var bytes = ip.GetAddressBytes();
        if (!(ip.Equals(IPAddress.Loopback) || bytes[0] == 10 ||
              bytes[0] == 192 && bytes[1] == 168 || bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31))
            throw new InvalidDataException("只能连接本机或可信局域网内的对战区。");
        return new IPEndPoint(ip, port);
    }

    internal static IPEndPoint Read(Stream input)
    {
        if (input.Length > 100) throw new InvalidDataException("平台地址异常。");
        using var reader = new StreamReader(input, Encoding.UTF8);
        return Parse(reader.ReadToEnd());
    }

    internal static string Arguments(string role, IPEndPoint endpoint)
    {
        if (role != "--connect" && role != "--create" && role != "--pair" && role != "--linked")
            throw new InvalidDataException("未知的对战方式。");
        var valid = Parse(endpoint.ToString());
        return role + " " + valid.Address + " " + valid.Port.ToString(CultureInfo.InvariantCulture);
    }

    internal static string TargetArguments(string role, IPEndPoint endpoint, string? testerHost)
    {
        var standard = Arguments(role, endpoint);
        if (string.IsNullOrEmpty(testerHost)) return standard;
        if (testerHost!.Length > 253 || !testerHost.Contains(".") || Uri.CheckHostName(testerHost) != UriHostNameType.Dns ||
            !System.Text.RegularExpressions.Regex.IsMatch(testerHost, @"\A[a-z0-9.-]+\z"))
            throw new InvalidDataException("无效的测试服地址。");
        return role + " --secure-site " + testerHost;
    }

    // A matching private backup is detected but always requires an explicit selection before import.
    internal static string? Nearby(string directory)
    {
        if (File.Exists(Path.Combine(directory, "Hearthstone.exe"))) return directory;
        string game = Path.Combine(directory, "Hearthstone");
        if (File.Exists(Path.Combine(game, "Hearthstone.exe"))) return game;
        string? only = null;
        foreach (string file in Directory.EnumerateFiles(directory, "*.ssclient", SearchOption.TopDirectoryOnly))
        {
            if (!File.Exists(file + ".sha256")) continue;
            if (only != null) return null;
            only = file;
        }
        return only;
    }
}
