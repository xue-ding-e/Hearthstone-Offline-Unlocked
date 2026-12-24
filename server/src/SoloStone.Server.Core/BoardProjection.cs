using SoloStone.Server.Protocol;
using SoloStone.DeckProofs;

namespace SoloStone.Server.Core;

// Only an explicitly configured operator process instantiates a renderer. The player application
// cannot select a library or submit serialized packets. The renderer never receives the receipt key.
public interface IBoardFactory
{
    IBoardProjection Create(MatchMode mode, long seed, PlayerSeatSetup one, PlayerSeatSetup two, int local);
    SignedBoardDto Sign(BoardFrameDto frame);
}

public interface IBoardProjection
{
    void Apply(int seat, ClientActionDto action, BoardInputDto? localInput = null);
    ClientActionDto Resolve(BoardInputDto input);
    BoardPacketDto[] TakePackets();
    DeckOrder Order { get; }
    int? Winner { get; }
    int Turn { get; }
    (MatchPhase Phase, int ActiveSeat) Decision { get; }
}

public sealed partial class GameSession
{
    public IBoardProjection OpenBoard(IBoardFactory factory, int seat)
    {
        lock (gate)
        {
            if (engine == null || header == null || seat is not (1 or 2) || frame.Phase != MatchPhase.Mulligan ||
                history.Any(r => r.Seat == seat)) throw new MatchException("board_requires_opening");
            var board = factory.Create(Mode, seed, header.First, header.Second, seat);
            foreach (var row in history) board.Apply(row.Seat, row.Action);
            CheckBoard(board);
            return board;
        }
    }

    public void CheckBoard(IBoardProjection board)
    {
        lock (gate)
        {
            if (engine == null || engine.Turn != board.Turn || board.Winner != engine.WinnerSeat ||
                !engine.Order.SameAs(board.Order) || board.Decision != (engine.Phase, engine.ActiveSeat))
                throw new MatchException("board_out_of_sync");
        }
    }
}
