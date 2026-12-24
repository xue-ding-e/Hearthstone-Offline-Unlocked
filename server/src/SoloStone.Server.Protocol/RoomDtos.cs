namespace SoloStone.Server.Protocol;

public sealed record RoomRulesDto(IReadOnlyList<string>? BannedCards = null,
    IReadOnlyList<string>? BannedHeroes = null, IReadOnlyList<string>? BannedDecks = null,
    bool BanPick = false,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    bool HeroBanPick = false)
{
    public bool NeedsDraft() => BanPick || HeroBanPick;
}
public sealed record PresetDto(string Id, string Name, string HeroId, IReadOnlyList<string> Cards,
    IReadOnlyDictionary<string, string[]>? Sideboards = null);
public sealed record RoomInfoDto(string MatchId, string Mode, string RulesetId, RoomRulesDto Rules,
    string EngineBuild, string CardDataVersion, bool Practice = false,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    bool BoardAvailable = false);
public sealed record DraftStateDto(int Revision, string Phase, int ActiveSeat, IReadOnlyList<string> Available,
    IReadOnlyList<string> Bans, IReadOnlyList<string> Picks, bool HeroDraft = false,
    bool LockedA = false, bool LockedB = false);
public sealed record LockDeckDto(string HeroId, IReadOnlyList<string> Cards,
    IReadOnlyDictionary<string, string[]>? Sideboards = null);
public sealed record DraftMoveDto(string DeckId, int Revision);
public sealed record PeerStatusDto(bool Connected, int ReconnectSeconds);
public sealed record LobbyEntryDto(string MatchId, string Title, string Mode, string RulesetId, bool BanPick, bool HeroDraft = false);
public sealed record LobbyDto(IReadOnlyList<LobbyEntryDto> Rooms, bool Accepting);
public sealed record DeckListRequestDto(string Mode, string? RoomId = null);
public sealed record DeckListDto(string Mode, IReadOnlyList<PresetDto> Decks, RoomInfoDto? Room = null,
    string? EngineBuild = null, string? CardDataVersion = null, RoomRulesDto? PlatformRules = null);
