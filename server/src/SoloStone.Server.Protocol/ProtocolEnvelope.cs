using System.Text.Json;
using System.Text.Json.Serialization;

namespace SoloStone.Server.Protocol;

public sealed class ProtocolEnvelope
{
    [JsonRequired] public int ProtocolVersion { get; set; }
    [JsonRequired] public string Type { get; set; } = "";
    public string? RequestId { get; set; }
    public string? MatchId { get; set; }
    [JsonRequired] public long Version { get; set; }
    [JsonRequired] public JsonElement Payload { get; set; } = JsonSerializer.SerializeToElement(new { });
}
