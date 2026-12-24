using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;

namespace SoloStone.Server.Protocol;

// Optional v3 extension. Old clients do not receive these messages unless they opt in.
public sealed record PlayerCardDto(string Id, string Name, bool Busy = false);
public sealed record IdentityNonceDto(string Nonce);
public sealed record IdentifyPlayerDto(string Name, string PublicKey, string Signature);
public sealed record RosterQueryDto(string? Id = null);
public sealed record RosterDto(PlayerCardDto Self, IReadOnlyList<PlayerCardDto> Players);
public sealed record ChallengeDto(string Target, string Mode, string RulesetId, string HeroId,
    IReadOnlyList<string> Cards, IReadOnlyDictionary<string, string[]>? Sideboards = null, RoomRulesDto? Rules = null);
public sealed record ChallengeNoticeDto(string Id, PlayerCardDto From, PlayerCardDto To, string Mode,
    string RulesetId, RoomRulesDto Rules, DateTimeOffset Expires,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Assigned = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool SelfReady = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool OtherReady = false);
public sealed record ChallengeAnswerDto(string Id, bool Accept, string? HeroId = null, IReadOnlyList<string>? Cards = null,
    IReadOnlyDictionary<string, string[]>? Sideboards = null);
public sealed record ChallengeEndDto(string Id, string Reason);

// Portable P-256 identity. A new random challenge belongs only to its connection. Never transmit a private key.
// The signed identity identifies a device for invitations on a trusted network. It does not encrypt match traffic.
public static class PlayerIdentity
{
    public const string AssignmentClient = "hou-player-assignments1";
    public const string Prefix = "hou-";
    public static string Id(ECDsa key) =>
        Prefix + Convert.ToHexStringLower(SHA256.HashData(key.ExportSubjectPublicKeyInfo()).AsSpan(0, 16));

    public static bool IsId(string? id) => id is { Length: 36 } && id.StartsWith(Prefix, StringComparison.Ordinal)
        && id.AsSpan(Prefix.Length).IndexOfAnyExcept("0123456789abcdef") < 0;

    private static byte[] Statement(string nonce, string name) =>
        Encoding.UTF8.GetBytes("Hearthstone-Offline-Unlocked/identity/v1\n" + nonce + "\n" + name);

    public static IdentifyPlayerDto Sign(ECDsa key, IdentityNonceDto challenge, string name)
    {
        if (challenge.Nonce is not { Length: 64 } || !challenge.Nonce.All(char.IsAsciiHexDigit) || !ValidName(name))
            throw new InvalidDataException("invalid_identity");
        name = name.Trim();
        return new(name, Convert.ToBase64String(key.ExportSubjectPublicKeyInfo()),
            Convert.ToBase64String(key.SignData(Statement(challenge.Nonce, name), HashAlgorithmName.SHA256)));
    }

    private static bool ValidName(string? name) => !string.IsNullOrWhiteSpace(name) && name.Length <= 32
        && !name.Any(c => char.IsControl(c) || char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.Format);

    public static PlayerCardDto? Verify(string nonce, IdentifyPlayerDto request)
    {
        if (!ValidName(request.Name) || request.Name != request.Name.Trim() ||
            request.PublicKey is not { Length: 124 } || request.Signature is not { Length: 88 }) return null;
        try
        {
            byte[] encoded = Convert.FromBase64String(request.PublicKey);
            using var key = ECDsa.Create();
            key.ImportSubjectPublicKeyInfo(encoded, out int read);
            if (read != encoded.Length || key.ExportParameters(false).Curve.Oid.Value != ECCurve.NamedCurves.nistP256.Oid.Value ||
                !key.VerifyData(Statement(nonce, request.Name), Convert.FromBase64String(request.Signature), HashAlgorithmName.SHA256))
                return null;
            return new(Id(key), request.Name);
        }
        catch (Exception e) when (e is FormatException or CryptographicException or ArgumentException or NotSupportedException)
        { return null; }
    }
}
