using System.Net;

namespace SoloStone.Server.Protocol;

// The match transport currently targets a trusted development network.
public static class NetworkScope
{
    public static bool IsPrivate(IPAddress address)
    {
        if (IPAddress.IsLoopback(address)) return true;
        var b = address.GetAddressBytes();
        return b.Length == 4 && (b[0] == 10 || b[0] == 192 && b[1] == 168 ||
            b[0] == 172 && b[1] is >= 16 and <= 31);
    }
}
