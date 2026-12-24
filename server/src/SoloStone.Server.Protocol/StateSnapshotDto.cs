namespace SoloStone.Server.Protocol;

public sealed record EntityViewDto(int EntityId, string CardId, string Name, string Zone, int ControllerSeat,
    int Attack, int Health, int MaxHealth, int Cost, bool Exhausted = false, bool Taunt = false,
    bool DivineShield = false, int Armor = 0, string? Text = null);

public sealed record SideDto(int Seat, string DisplayName, EntityViewDto Hero, EntityViewDto Power,
    EntityViewDto? Weapon, int HandCount, int DeckCount, int SecretCount, int Mana, int MaxMana,
    IReadOnlyList<EntityViewDto> Board);

// Only this record contains private fields. SideDto and public events are shared across both views.
public sealed record PlayerViewDto(int Seat, string PlayerId, SideDto Own, SideDto Opponent,
    IReadOnlyList<EntityViewDto> Hand, IReadOnlyList<int> MulliganOffer,
    IReadOnlyList<EntityViewDto> Choices, IReadOnlyList<EntityViewDto> Secrets);

public sealed record StateSnapshotDto(string MatchId, long Version, string Phase, int ActiveSeat,
    int Turn, PlayerViewDto? PlayerView, IReadOnlyList<LegalActionDto> LegalActions, string PublicHash,
    int? WinnerSeat, long EventSequence, string? EndReason = null, bool Duplicate = false,
    DeckProof? DeckProof = null, IReadOnlyList<DeckProof>? OpeningProofs = null,
    IReadOnlyList<DeckProof>? RestoredProofs = null);
