using SoloStone.Server.Protocol;

namespace SoloStone.Server.Core;

// Operator records stay out of SoloStone.Server.Protocol. Never send a journal header or a reconnect token.
public sealed record OperatorReceipt(long Revision, long Version, string Stage, IReadOnlyList<OperatorDigest> Digests,
    DeckOrder? Order);
public sealed record OperatorView(Guid MatchId, MatchMode Mode, RulesetIdentity Ruleset, RoomRulesDto Rules,
    long Version, int Turn, string Phase, int ActiveSeat, int? Winner, string? EndReason, string PublicHash,
    bool Revealed, int ReceiptCount, OperatorReceipt? Receipt, PlayerViewDto? A, PlayerViewDto? B,
    IReadOnlyList<GameEventDto> RecentEvents);

public sealed partial class GameSession
{
    // Read a single revision at the same boundary as the board. The hidden view omits hands and draw order entirely.
    public OperatorView Inspect(bool reveal, int? revision = null)
    {
        lock (gate)
        {
            OperatorReceipt? selected = null;
            if (openings.Count > 0)
            {
                int index = revision ?? openings.Count - 1;
                if (index < 0 || index >= openings.Count) throw new MatchException("receipt_not_found");
                var item = openings[index];
                var proof = item.Proof;
                selected = new(proof.Revision, proof.Version, proof.Stage,
                    reveal ? item.OperatorDigests : proof.Digests.Select(d =>
                        new OperatorDigest(d.Scope, d.Sha256, d.Md5, d.SaltPreview)).ToArray(),
                    reveal ? item.Order : null);
            }
            var state = frame.First;
            return new(MatchId, Mode, Ruleset, RoomRules, state.Version, state.Turn, state.Phase, state.ActiveSeat,
                state.WinnerSeat, state.EndReason, state.PublicHash, reveal, openings.Count, selected,
                reveal ? state.PlayerView : null, reveal ? frame.Second?.PlayerView : null, events.TakeLast(24).ToArray());
        }
    }
}
