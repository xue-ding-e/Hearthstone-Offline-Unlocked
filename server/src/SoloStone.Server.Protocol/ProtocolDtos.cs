using System.Text.Json.Serialization;

namespace SoloStone.Server.Protocol;

public sealed record HelloRequestDto(string ClientBuild, IReadOnlyList<string> RulesetIds);
public sealed record HelloAckDto(int ProtocolVersion, string ServerBuild, IReadOnlyList<string> RulesetIds,
    RoomRulesDto PlatformRules);
public sealed record CreateMatchRequestDto(string Mode, string PlayerId, string DisplayName, string HeroId,
    IReadOnlyList<string> DeckCardIds, string RulesetId, RoomRulesDto? Rules = null,
    IReadOnlyDictionary<string, string[]>? Sideboards = null, string? ListedTitle = null, bool Practice = false);
public sealed record JoinMatchRequestDto(string MatchId, string PlayerId, string DisplayName, string HeroId,
    IReadOnlyList<string> DeckCardIds, IReadOnlyDictionary<string, string[]>? Sideboards = null, string? Mode = null);
public sealed record ResumeMatchRequestDto(string ResumeToken, long LastReceipt = -1);
public sealed record MatchReadyDto(string MatchId, int Seat, string Mode, string RulesetId, long Version,
    string ResumeToken);
public sealed record PongDto(DateTimeOffset ServerTime);
public sealed record ErrorDto(string Code, StateSnapshotDto? Snapshot = null);

public enum ClientActionKind
{
    Mulligan, Choose, PlayCard, Attack, HeroPower, EndTurn, Concede, Trade, Forge, Prepare,
    ActivateLocation, ActivateOldGod
}

// Zero denotes no entity. Positions are zero-based. Mulligan ids are the cards to replace.
public sealed record ClientActionDto
{
    [JsonRequired]
    public ClientActionKind Kind { get; init; }
    public int SourceEntityId { get; init; }
    public int TargetEntityId { get; init; }
    public int Position { get; init; }
    public int ChoiceEntityId { get; init; }
    public IReadOnlyList<int> MulliganEntityIds { get; init; } = [];

    public bool Matches(LegalActionDto legal) => Kind == legal.Kind
        && SourceEntityId == legal.SourceEntityId && TargetEntityId == legal.TargetEntityId
        && Position == legal.Position && ChoiceEntityId == legal.ChoiceEntityId;
}

// Each row is one atomic option. Never combine targets from one branch with another one.
public sealed record LegalActionDto(ClientActionKind Kind, int SourceEntityId = 0, int TargetEntityId = 0,
    int Position = 0, int ChoiceEntityId = 0)
{
    public ClientActionDto Intent() => new()
    {
        Kind = Kind, SourceEntityId = SourceEntityId, TargetEntityId = TargetEntityId,
        Position = Position, ChoiceEntityId = ChoiceEntityId
    };
}

public sealed record GameEventDto(long Sequence, string Kind, int Seat, int SourceEntityId = 0,
    int TargetEntityId = 0, string? CardId = null, int Amount = 0);
public sealed record EventBatchDto(long Version, IReadOnlyList<GameEventDto> Events);
