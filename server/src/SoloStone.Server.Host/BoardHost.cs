using SoloStone.Server.Core;
using SoloStone.Server.Protocol;

namespace SoloStone.Server.Host;

internal sealed partial class MatchRoom
{
    private sealed class Link(string challenge, IBoardProjection renderer)
    {
        public readonly string Challenge = challenge;
        public readonly IBoardProjection Renderer = renderer;
        public long Sequence;
    }

    private readonly IBoardFactory? projection;
    private readonly Link?[] visual = new Link?[2];

    private void AttachBoard(Peer peer, ProtocolEnvelope message)
    {
        if (projection == null) throw new MatchException("board_unavailable");
        if (game == null || seats[1] == null) throw new MatchException("board_requires_opening");
        if (visual[peer.Seat - 1] != null) throw new MatchException("board_already_attached");
        var request = message.Read<BoardAttachDto>();
        if (!Guid.TryParseExact(request.Challenge, "N", out _)) throw new MatchException("invalid_challenge");
        var link = new Link(request.Challenge, game.OpenBoard(projection, peer.Seat));
        SendBoard(peer, link, message.RequestId);
        visual[peer.Seat - 1] = link;
    }

    private void SendBoard(Peer peer, Link link, string? requestId = null)
    {
        var frame = new BoardFrameDto(link.Challenge, Id.ToString(), peer.Seat, ++link.Sequence,
            Version, game!.Phase == MatchPhase.Finished, link.Renderer.TakePackets());
        if (!BoardContract.Valid(frame)) throw new MatchException("board_unavailable");
        peer.Send(ProtocolMessageTypes.BoardFrame, projection!.Sign(frame), requestId, Version);
    }

    private ClientActionDto ResolveGesture(Peer peer, ProtocolEnvelope msg, out BoardInputDto input)
    {
        if (visual[peer.Seat - 1] is not Link link) throw new MatchException("board_not_attached");
        if (msg.Version != Version) throw new MatchException("stale_version");
        input = msg.Read<BoardInputDto>();
        if (input.Kind is not ("option" or "choice" or "concede") || input.Picks?.Length > 10)
            throw new MatchException("illegal_board_input");
        try { return link.Renderer.Resolve(input); }
        catch (Exception e) when (e is not OutOfMemoryException) { throw new MatchException("illegal_board_input"); }
    }

    private void Present(int seat, ClientActionDto action, BoardInputDto? input = null)
    {
        if (projection == null) return;
        for (int i = 0; i < visual.Length; i++)
        {
            if (visual[i] is not Link link || seats[i]?.Peer is not Peer peer) continue;
            try
            {
                link.Renderer.Apply(seat, action, i == seat - 1 ? input : null);
                game!.CheckBoard(link.Renderer);
                SendBoard(peer, link);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                // A broken viewer is never allowed to reapply, cancel or replace an accepted move.
                visual[i] = null;
                Console.Error.WriteLine($"Board viewer {i + 1} stopped at version {Version}: {ex.GetType().Name}");
                peer.Error("board_out_of_sync", null);
            }
        }
    }
}
