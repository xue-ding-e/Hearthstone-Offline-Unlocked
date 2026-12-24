#nullable enable
using System;
using System.IO;
using System.Linq;

namespace SoloStone.MatchLink;

// Local presentation only. The companion verifies the operator signature before enqueueing a frame.
// The game writes a receipt or a single gesture. Neither file can contain an address, token or seed.
public sealed record BoardStamp(Guid Binding, Guid Match, int Seat, long Sequence, long Version);
public sealed record DisplayPacket(int Kind, byte[] Bytes);
public sealed record BoardDisplay(BoardStamp Stamp, int Format, bool Finished, DisplayPacket[] Packets);
public sealed record BoardGesture(BoardStamp Stamp, string Kind, int Id, int Index, int Target, int Sub,
    int Position, int[] Picks);

public static partial class SeatChannel
{
    public const string BoardFile = "board.view";
    public const string BoardReceipt = "board.ack";
    public const string BoardAction = "board.move";
    private const int BoardSchema = 0x53425601, AckSchema = 0x53424101, GestureSchema = 0x53424701;
    private const int BoardLimit = 384 * 1024;

    private static BoardStamp Checked(BoardStamp stamp)
    {
        if (stamp.Binding == Guid.Empty || stamp.Match == Guid.Empty || stamp.Seat is not (1 or 2) ||
            stamp.Sequence < 1 || stamp.Version < 0) throw new InvalidDataException("bad_board_stamp");
        return stamp;
    }

    private static void Stamp(BinaryWriter writer, BoardStamp stamp)
    {
        Checked(stamp);
        writer.Write(stamp.Binding.ToByteArray());
        writer.Write(stamp.Match.ToByteArray());
        writer.Write(stamp.Seat);
        writer.Write(stamp.Sequence);
        writer.Write(stamp.Version);
    }

    private static BoardStamp Stamp(BinaryReader reader) => Checked(new BoardStamp(new Guid(reader.ReadBytes(16)),
        new Guid(reader.ReadBytes(16)), reader.ReadInt32(), reader.ReadInt64(), reader.ReadInt64()));

    private static void Packet(int kind, int count, ref int left)
    {
        if (kind is not (13 or 14 or 17 or 19) || count <= 0 || count > left)
            throw new InvalidDataException("bad_board_packet");
        left -= count;
    }

    public static void PublishBoard(string directory, BoardDisplay frame)
    {
        if (frame.Format is < 0 or > 2 || frame.Packets.Length > 80)
            throw new InvalidDataException("bad_board_view");
        Write(directory, BoardFile, writer =>
        {
            writer.Write(BoardSchema);
            Stamp(writer, frame.Stamp);
            writer.Write(frame.Format);
            writer.Write(frame.Finished);
            writer.Write(frame.Packets.Length);
            int left = BoardLimit;
            foreach (var packet in frame.Packets)
            {
                Packet(packet.Kind, packet.Bytes.Length, ref left);
                writer.Write(packet.Kind);
                writer.Write(packet.Bytes.Length);
                writer.Write(packet.Bytes);
            }
        });
    }

    public static BoardDisplay ReadBoard(string directory) => Read(directory, BoardFile, BoardSchema, reader =>
    {
        var stamp = Stamp(reader);
        int format = reader.ReadInt32();
        if (format is < 0 or > 2) throw new InvalidDataException("bad_board_format");
        bool finished = reader.ReadBoolean();
        int left = BoardLimit;
        var packets = ArrayOf(reader, 80, () =>
        {
            int kind = reader.ReadInt32(), size = reader.ReadInt32();
            Packet(kind, size, ref left);
            byte[] bytes = reader.ReadBytes(size);
            if (bytes.Length != size) throw new EndOfStreamException();
            return new DisplayPacket(kind, bytes);
        });
        return new BoardDisplay(stamp, format, finished, packets);
    });

    public static void Acknowledge(string directory, BoardStamp stamp) =>
        Write(directory, BoardReceipt, writer => { writer.Write(AckSchema); Stamp(writer, stamp); });

    public static BoardStamp ReadAcknowledgment(string directory) => Read(directory, BoardReceipt, AckSchema, Stamp);

    private static BoardGesture Gesture(BoardGesture gesture)
    {
        if (gesture.Kind is not ("option" or "choice" or "concede") || gesture.Picks.Length > 10 ||
            gesture.Kind != "choice" && gesture.Picks.Length > 0 ||
            gesture.Picks.Any(pick => pick <= 0) || gesture.Picks.Distinct().Count() != gesture.Picks.Length ||
            gesture.Position is < 0 or > 7 || gesture.Index is < 0 or > 4096 || gesture.Sub is < -1 or > 4096)
            throw new InvalidDataException("bad_board_input");
        return gesture;
    }

    public static void SubmitBoard(string directory, BoardGesture input)
    {
        Gesture(input);
        Write(directory, BoardAction, writer =>
        {
            writer.Write(GestureSchema);
            Stamp(writer, input.Stamp);
            Text(writer, input.Kind);
            writer.Write(input.Id);
            writer.Write(input.Index);
            writer.Write(input.Target);
            writer.Write(input.Sub);
            writer.Write(input.Position);
            writer.Write(input.Picks.Length);
            foreach (int pick in input.Picks) writer.Write(pick);
        });
    }

    public static BoardGesture ReadGesture(string directory) => Read(directory, BoardAction, GestureSchema,
        reader => Gesture(new BoardGesture(Stamp(reader), Text(reader), reader.ReadInt32(),
            reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(),
            ArrayOf(reader, 10, reader.ReadInt32))));
}
