using SoloStone.MatchLink;
using SoloStone.Server.Protocol;

namespace SoloStone.MatchLab;

internal sealed class BoardLink(string directory)
{
    private readonly Queue<BoardDisplay> queued = new();
    private BoardStamp? latest, delivered;
    private long consumed;

    internal void DetachBoard()
    {
        queued.Clear();
        delivered = latest = null;
        consumed = 0;
        foreach (string name in new[] { SeatChannel.BoardFile, SeatChannel.BoardReceipt, SeatChannel.BoardAction })
            File.Delete(Path.Combine(directory, name));
    }

    // MatchClient authenticates frames before the UI receives them. A slow game must not cause a gap.
    internal void Enqueue(BoardFrameDto frame, string mode)
    {
        var stamp = new BoardStamp(Guid.ParseExact(frame.Challenge, "N"), Guid.Parse(frame.Match),
            frame.Seat, frame.Sequence, frame.Version);
        if (queued.Count >= 48 || stamp.Sequence != (latest?.Sequence ?? 0) + 1 ||
            latest != null && (stamp.Binding != latest.Binding || stamp.Match != latest.Match ||
            stamp.Seat != latest.Seat || stamp.Version < latest.Version))
            throw new InvalidDataException("board_delivery_gap");
        int format = mode switch
        {
            "standard_casual" or "standard_ranked" => 0,
            "wild_ranked" => 1, "classic_casual" => 2,
            _ => throw new InvalidDataException("unsupported_board_format")
        };
        latest = stamp;
        queued.Enqueue(new(stamp, format, frame.Finished,
            frame.Packets.Select(p => new DisplayPacket(p.Kind, p.Bytes)).ToArray()));
        if (queued.Count == 1) SeatChannel.PublishBoard(directory, queued.Peek());
    }

    internal BoardInputDto? PollBoard(StateSnapshotDto? state, bool ready)
    {
        if (latest == null) return null;
        string ackFile = Path.Combine(directory, SeatChannel.BoardReceipt);
        if (File.Exists(ackFile))
        {
            var ack = SeatChannel.ReadAcknowledgment(directory);
            File.Delete(ackFile);
            if (queued.Count != 0 && queued.Peek().Stamp == ack)
            {
                delivered = queued.Dequeue().Stamp;
                if (queued.Count > 0) SeatChannel.PublishBoard(directory, queued.Peek());
                else File.Delete(Path.Combine(directory, SeatChannel.BoardFile));
            }
        }
        string moveFile = Path.Combine(directory, SeatChannel.BoardAction);
        if (!File.Exists(moveFile)) return null;
        var gesture = SeatChannel.ReadGesture(directory);
        var stamp = gesture.Stamp;
        // The game may finish the receipt and the gesture between the two file checks above.
        // Leave it for the next tick if the matching receipt has not been consumed yet.
        if (stamp.Binding == latest.Binding && stamp.Sequence <= latest.Sequence &&
            stamp.Sequence > (delivered?.Sequence ?? 0) && queued.Count > 0) return null;
        File.Delete(moveFile);
        if (!ready || state == null || delivered == null || stamp.Binding != delivered.Binding ||
            stamp.Match != delivered.Match || stamp.Seat != delivered.Seat || stamp.Sequence > delivered.Sequence ||
            stamp.Sequence <= consumed || stamp.Version != state.Version ||
            !Guid.TryParse(state.MatchId, out Guid match) || stamp.Match != match || state.PlayerView?.Seat != stamp.Seat)
            return null;
        consumed = stamp.Sequence;
        return new BoardInputDto(gesture.Kind, gesture.Id, gesture.Index, gesture.Target, gesture.Sub,
            gesture.Position, gesture.Picks);
    }
}
