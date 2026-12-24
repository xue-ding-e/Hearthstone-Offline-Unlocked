#if ENGINE_SOURCE
using System.Collections.Generic;
using System.IO;
using SoloStone.MatchLink;

// Kept independent from Unity so the same decoder can be exercised by the dual-seat client tests.
internal static class BoardPacketReader
{
    internal static List<(int Id, IProtoBuf Packet)> Decode(BoardDisplay frame)
    {
        // Do not pass a partial frame to the game's dispatcher on a decoder error.
        var decoded = new List<(int Id, IProtoBuf Packet)>();
        foreach (var row in frame.Packets)
        {
            IProtoBuf packet = row.Kind switch
            {
                13 => new PegasusGame.EntitiesChosen(),
                14 => new PegasusGame.AllOptions(),
                17 => new PegasusGame.EntityChoices(),
                19 => new PegasusGame.PowerHistory(),
                _ => throw new InvalidDataException("invalid_packet")
            };
            using var source = new MemoryStream(row.Bytes, false);
            packet.Deserialize(source);
            if (source.Position != source.Length) throw new InvalidDataException("trailing_packet_bytes");
            decoded.Add((row.Kind, packet));
        }
        return decoded;
    }
}
#endif
