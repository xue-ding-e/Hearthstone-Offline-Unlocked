using System.Security.Cryptography;
using SoloStone.Server.Core;
using SoloStone.Server.Protocol;
using SoloStone.Server.Rules;

namespace SoloStone.NativePlatform;

// One ephemeral process key shared across this operator's realms. Only the public value leaves the host.
internal sealed class NativeBoardFactory : IBoardFactory, IDisposable
{
    private readonly ECDsa signing = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly object gate = new();
    internal byte[] PublicKey => signing.ExportSubjectPublicKeyInfo();

    public IBoardProjection Create(MatchMode mode, long seed, PlayerSeatSetup one, PlayerSeatSetup two, int local)
    {
        if (local is not (1 or 2)) throw new MatchException("invalid_seat");
        var game = SabberStoneRuleEngine.Start(RulesetCatalog.Format(mode), seed, one, two).Game;
        return new NativeMatch.PlatformView(game, local);
    }

    public SignedBoardDto Sign(BoardFrameDto frame)
    {
        if (!BoardContract.Valid(frame)) throw new InvalidDataException("invalid_board_frame");
        lock (gate) return new(frame, signing.SignData(BoardContract.Encode(frame), HashAlgorithmName.SHA256));
    }

    public void Dispose() => signing.Dispose();
}
