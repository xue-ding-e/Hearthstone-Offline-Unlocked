#nullable disable
using System;
using System.Collections.Generic;

public enum BackendMode
{
    Local,
    Remote
}

public enum BackendActionKind
{
    Mulligan,
    Choose,
    PlayCard,
    Attack,
    HeroPower,
    EndTurn,
    Concede,
    Trade,
    Forge
}

public sealed class BackendMatchSetup
{
    public string Mode { get; set; } = "standard_casual";
    public string PlayerId { get; set; } = "local-player";
    public string DisplayName { get; set; } = "Player";
    public string HeroId { get; set; } = "HERO_08";
    public IReadOnlyList<string> DeckCardIds { get; set; } = Array.Empty<string>();
    public string RulesetId { get; set; } = "standard-violet-hold-2026-09";
    public string MatchId { get; set; }
}

public sealed class BackendMatchInfo
{
    public string MatchId { get; set; } = "";
    public int Seat { get; set; }
    public string Mode { get; set; } = "";
    public string RulesetId { get; set; } = "";
    public long Version { get; set; }
}

public sealed class BackendAction
{
    public BackendActionKind Kind { get; set; }
    public int SourceEntityId { get; set; }
    public int TargetEntityId { get; set; }
    public int Position { get; set; }
    public int ChoiceEntityId { get; set; }
    public IReadOnlyList<int> MulliganEntityIds { get; set; } = Array.Empty<int>();
}

public sealed class BackendEntityView
{
    public int EntityId { get; set; }
    public string CardId { get; set; }
    public string Zone { get; set; } = "";
    public int ControllerSeat { get; set; }
    public int Attack { get; set; }
    public int Health { get; set; }
    public int MaxHealth { get; set; }
    public int Cost { get; set; }
}

public sealed class BackendPlayerView
{
    public int Seat { get; set; }
    public string PlayerId { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string HeroId { get; set; } = "";
    public int HandCount { get; set; }
    public int DeckCount { get; set; }
    public int OwnHeroHealth { get; set; }
    public int OpponentHandCount { get; set; }
    public int OpponentDeckCount { get; set; }
    public int OpponentHeroHealth { get; set; }
    public IReadOnlyList<BackendEntityView> Hand { get; set; } = Array.Empty<BackendEntityView>();
    public IReadOnlyList<BackendEntityView> OwnBoard { get; set; } = Array.Empty<BackendEntityView>();
    public IReadOnlyList<BackendEntityView> OpponentBoard { get; set; } = Array.Empty<BackendEntityView>();
}

public sealed class BackendLegalAction
{
    public BackendActionKind Kind { get; set; }
    public int SourceEntityId { get; set; }
    public int TargetEntityId { get; set; }
    public int Position { get; set; }
    public IReadOnlyList<int> TargetEntityIds { get; set; } = Array.Empty<int>();
}

public sealed class BackendState
{
    public string MatchId { get; set; } = "";
    public long Version { get; set; }
    public string Phase { get; set; } = "";
    public int ActiveSeat { get; set; }
    public BackendPlayerView PlayerView { get; set; } = new BackendPlayerView();
    public IReadOnlyList<BackendLegalAction> LegalActions { get; set; } = Array.Empty<BackendLegalAction>();
    public string PublicHash { get; set; } = "";
    public int? WinnerSeat { get; set; }
}

public sealed class BackendEvent
{
    public long Sequence { get; set; }
    public string Kind { get; set; } = "";
    public int SourceEntityId { get; set; }
    public int TargetEntityId { get; set; }
    public string CardId { get; set; }
    public int Amount { get; set; }
    public int Seat { get; set; }
}

public sealed class BackendActionResult
{
    public bool Accepted { get; set; }
    public bool Duplicate { get; set; }
    public string RejectionCode { get; set; }
    public string RequestId { get; set; } = "";
    public BackendState State { get; set; }
    public IReadOnlyList<BackendEvent> Events { get; set; } = Array.Empty<BackendEvent>();
}

public sealed class BackendStateChanged
{
    public BackendStateChanged(BackendState state, bool fromRemote)
    {
        State = state;
        FromRemote = fromRemote;
    }

    public BackendState State { get; }
    public bool FromRemote { get; }
}

public sealed class BackendEventBatch
{
    public BackendEventBatch(IReadOnlyList<BackendEvent> events, bool fromRemote)
    {
        Events = events;
        FromRemote = fromRemote;
    }

    public IReadOnlyList<BackendEvent> Events { get; }
    public bool FromRemote { get; }
}
