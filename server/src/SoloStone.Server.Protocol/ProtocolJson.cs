using System.Text.Json;
using System.Text.Json.Serialization;

namespace SoloStone.Server.Protocol;

public static class ProtocolJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        MaxDepth = 24,
        Converters = { new JsonStringEnumConverter<ClientActionKind>(JsonNamingPolicy.SnakeCaseLower, allowIntegerValues: false) }
    };

    public static ProtocolEnvelope Message<T>(string type, T payload, string? requestId = null,
        string? matchId = null, long version = 0) => new()
    {
        ProtocolVersion = ProtocolConstants.CurrentVersion, Type = type,
        RequestId = requestId, MatchId = matchId, Version = version,
        Payload = JsonSerializer.SerializeToElement(payload, Options)
    };

    // Every public receipt is exactly one UTF-8 JSON line with LF, independent of the player's OS.
    public static string PlayerReceiptLine(DeckProof proof)
    {
        if (proof?.IsPlayerSafe() != true) throw new InvalidDataException("invalid_player_receipt");
        return JsonSerializer.Serialize(proof, Options) + "\n";
    }

    public static T Read<T>(this ProtocolEnvelope message) where T : class =>
        message.Payload.ValueKind == JsonValueKind.Object
            ? message.Payload.Deserialize<T>(Options) ?? throw new JsonException("missing payload")
            : throw new JsonException("object payload required");
}
