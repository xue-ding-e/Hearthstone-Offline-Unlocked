using System.Security.Cryptography;
using System.Text.Json;

namespace SoloStone.Server.Protocol;

// Experimental opt-in presentation. The only upstream messages are a subscription and a bounded gesture.
public sealed record BoardAttachDto(string Challenge);
public sealed record BoardInputDto(string Kind, int OptionsId = 0, int Index = 0, int Target = 0, int Sub = 0,
    int Position = 0, int[]? Picks = null);
public sealed record BoardPacketDto(int Kind, byte[] Bytes);
public sealed record BoardFrameDto(string Challenge, string Match, int Seat, long Sequence, long Version,
    bool Finished, BoardPacketDto[] Packets);
public sealed record SignedBoardDto(BoardFrameDto Frame, byte[] Signature);

public static class BoardContract
{
    public const int MaxBytes = 384 * 1024;
    public static bool Valid(BoardFrameDto? view) => view is { Seat: 1 or 2, Version: >= 0, Sequence: >= 1,
        Challenge.Length: 32, Packets.Length: <= 80 } && Guid.TryParseExact(view.Challenge, "N", out _)
        && Guid.TryParse(view.Match, out _) && view.Packets.All(p => p is { Kind: 13 or 14 or 17 or 19, Bytes.Length: > 0 and <= MaxBytes })
        && view.Packets.Sum(p => p.Bytes.Length) <= MaxBytes;

    public static byte[] Encode(BoardFrameDto frame) =>
        JsonSerializer.SerializeToUtf8Bytes(frame, ProtocolJson.Options);

    public static bool Verify(SignedBoardDto value, ReadOnlySpan<byte> publicKey)
    {
        if (!Valid(value?.Frame) || value!.Signature is not { Length: 64 }) return false;
        try
        {
            using var key = ECDsa.Create();
            key.ImportSubjectPublicKeyInfo(publicKey, out int read);
            return read == publicKey.Length && key.KeySize == 256 &&
                key.ExportParameters(false).Curve.Oid.Value == ECCurve.NamedCurves.nistP256.Oid.Value &&
                key.VerifyData(Encode(value.Frame), value.Signature, HashAlgorithmName.SHA256);
        }
        catch (CryptographicException) { return false; }
    }
}
