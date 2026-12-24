using SoloStone.Server.Core;
using SoloStone.Server.Protocol;

namespace SoloStone.Server.Host;

public sealed record OperatorRoom(Guid Id, DateTimeOffset Created, string Mode, string Ruleset, string Phase,
    string A, string? B, bool AOnline, bool BOnline, long Version, int Turn, int? Winner, bool Listed, RoomRulesDto Rules, bool Practice);

internal sealed partial class MatchRoom
{
    private readonly DateTimeOffset created = DateTimeOffset.UtcNow;
    private readonly string? title;
    internal OperatorRoom Summary()
    {
        lock (gate)
        {
            var state = game?.BuildSnapshot(1);
            return new(Id, created, info.Mode, RulesetId, seats[1] == null ? "waiting_for_players" :
                state?.Phase ?? DraftFor(1).Phase, seats[0]!.Player.DisplayName, seats[1]?.Player.DisplayName,
                seats[0]!.Peer != null, info.Practice || seats[1]?.Peer != null, state?.Version ?? 0, state?.Turn ?? 0, state?.WinnerSeat,
                title != null, game?.RoomRules ?? info.Rules, info.Practice);
        }
    }

    internal LobbyEntryDto? Listing()
    {
        lock (gate) return !closed && title != null && seats[0]?.Peer != null && seats[1] == null
            ? new(Id.ToString(), title, info.Mode, info.RulesetId, info.Rules.BanPick, info.Rules.HeroBanPick) : null;
    }

    internal OperatorView? Inspect(bool reveal, int? revision)
    {
        lock (gate) return game?.Inspect(reveal, revision);
    }
}
