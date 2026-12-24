using SoloStone.Server.Protocol;

namespace SoloStone.Server.Core;

public enum MatchMode { StandardCasual, StandardRanked, WildRanked, ClassicCasual }
public enum MatchPhase { WaitingForPlayers, Mulligan, MainTurn, Choice, Finished }

public sealed record RulesetIdentity(string RulesetId, string CardDataVersion, string EngineBuild, int ProtocolVersion)
{
    public const string Standard = PlayerFormats.Standard;
    public const string Wild = PlayerFormats.Wild;
    public const string Classic = PlayerFormats.Classic;

    public static string IdFor(MatchMode mode) => mode switch
    {
        MatchMode.StandardCasual or MatchMode.StandardRanked => Standard,
        MatchMode.WildRanked => Wild,
        MatchMode.ClassicCasual => Classic,
        _ => throw new MatchException("unsupported_mode")
    };
}

public sealed record PlayerSeatSetup(string PlayerId, string DisplayName, string HeroId, IReadOnlyList<string> DeckCardIds,
    IReadOnlyDictionary<string, string[]>? Sideboards = null);

public sealed class MatchException(string code) : Exception(code)
{
    public string Code { get; } = code;
}

public sealed record RuleView(PlayerViewDto Player, IReadOnlyList<LegalActionDto> Actions);
public sealed record RuleStep(IRuleEngine Next, IReadOnlyList<GameEventDto> Events);

// Try each intent on an independent state (including the RNG). Publishing the result is the session's job.
public interface IRuleEngine
{
    MatchPhase Phase { get; }
    int ActiveSeat { get; }
    int Turn { get; }
    int? WinnerSeat { get; }
    DeckOrder Order { get; }
    DeckOrder? InitialShuffle { get; }
    RuleView View(int seat);
    RuleStep Advance(int seat, ClientActionDto action);
}

public interface IRuleFactory
{
    RulesetIdentity Identity(MatchMode mode);
    void ValidateDeck(MatchMode mode, PlayerSeatSetup player);
    void CheckBans(MatchMode mode, RoomRulesDto policy, PlayerSeatSetup player);
    IRuleEngine Create(MatchMode mode, long seed, PlayerSeatSetup first, PlayerSeatSetup second);
}

public sealed record ActionResult(bool Accepted, bool Duplicate, string? RejectionCode,
    StateSnapshotDto? Snapshot, IReadOnlyList<GameEventDto> Events);

// The setup and exact action log stay local to the authority. They never travel as a player view.
public sealed record MatchHeader(Guid MatchId, MatchMode Mode, RulesetIdentity Ruleset, long Seed,
    PlayerSeatSetup First, PlayerSeatSetup Second, string PrivateProofKey, IReadOnlyList<DeckProof> OpeningProofs,
    RoomRulesDto RoomRules);
public sealed record ReplayRecord(long Seq, int Seat, string RequestId, long VersionBefore, long VersionAfter,
    ClientActionDto Action, string PublicHash, string? EndReason, int? WinnerSeat, DeckProof? NewProof);
public interface IMatchLog
{
    void Begin(MatchHeader setup);
    void Append(MatchHeader setup, ReplayRecord row);
}
