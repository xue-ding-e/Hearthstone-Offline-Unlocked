using System.Security.Cryptography;

namespace SoloStone.Server.Protocol;

// Scoped to one connection. The operator public key must arrive through a separate trusted channel.
internal sealed class BoardSubscription
{
    private readonly byte[] publicKey;
    private readonly string match;
    private readonly int seat;
    private long sequence;
    public string Challenge { get; } = Guid.NewGuid().ToString("N");

    public BoardSubscription(MatchReadyDto ready, ReadOnlySpan<byte> trustedKey)
    {
        if (trustedKey.Length is < 64 or > 256) throw new InvalidDataException("invalid_board_key");
        try
        {
            using var test = ECDsa.Create();
            test.ImportSubjectPublicKeyInfo(trustedKey, out int read);
            if (trustedKey.Length != read || test.ExportParameters(false).Curve.Oid.Value !=
                ECCurve.NamedCurves.nistP256.Oid.Value) throw new InvalidDataException("invalid_board_key");
        }
        catch (CryptographicException) { throw new InvalidDataException("invalid_board_key"); }
        publicKey = trustedKey.ToArray();
        match = ready.MatchId;
        seat = ready.Seat;
    }

    internal void Accept(SignedBoardDto board, long version, StateSnapshotDto? state)
    {
        if (state == null || state.Version != version || board.Frame is not { } frame ||
            frame.Challenge != Challenge || frame.Match != match || frame.Seat != seat ||
            frame.Sequence != sequence + 1 || frame.Version != version ||
            frame.Finished != (state.Phase == "finished") || !BoardContract.Verify(board, publicKey))
            throw new InvalidDataException("invalid_board_frame");
        sequence++;
    }
}
