using SoloStone.Server.Protocol;

namespace SoloStone.Server.Core;

public static class RoomPolicy
{
    public static RoomRulesDto Normalize(RoomRulesDto? room, RoomRulesDto? platform = null)
    {
        IReadOnlyList<string> Merge(IReadOnlyList<string>? local, IReadOnlyList<string>? global)
        {
            if (local?.Count > 256 || global?.Count > 256) throw new MatchException("too_many_bans");
            var ids = (local ?? []).Concat(global ?? []).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
            if (ids.Any(id => !GameSession.ValidId(id)) || ids.Length > 256) throw new MatchException("invalid_ban");
            return Array.AsReadOnly(ids);
        }
        bool deckDraft = room?.BanPick == true || platform?.BanPick == true;
        bool heroDraft = room?.HeroBanPick == true || platform?.HeroBanPick == true;
        if (deckDraft && heroDraft) throw new MatchException("conflicting_draft");
        return new(Merge(room?.BannedCards, platform?.BannedCards), Merge(room?.BannedHeroes, platform?.BannedHeroes),
            Merge(room?.BannedDecks, platform?.BannedDecks), deckDraft, heroDraft);
    }
}

// A bans, B bans, B picks, A picks. A disconnect does not advance the draft or reveal a new hand.
public sealed class DeckDraft
{
    private static readonly int[] Actors = [1, 2, 2, 1];
    private readonly List<string> pool;
    private readonly List<string> bans = [];
    private readonly List<string> picks = [];

    public DeckDraft(IEnumerable<string> eligible)
    {
        pool = eligible.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        if (pool.Count < 4) throw new MatchException("not_enough_decks");
    }

    public DraftStateDto State
    {
        get
        {
            int revision = bans.Count + picks.Count;
            return new(revision, revision < 2 ? "ban" : revision < 4 ? "pick" : "ready",
                revision == 4 ? 0 : Actors[revision], pool.ToArray(), bans.ToArray(), picks.ToArray());
        }
    }

    public void Apply(int seat, DraftMoveDto move)
    {
        var state = State;
        if (state.Revision != move.Revision) throw new MatchException("stale_draft");
        if (seat is not (1 or 2) || seat != state.ActiveSeat) throw new MatchException("not_draft_seat");
        if (!pool.Remove(move.DeckId)) throw new MatchException("unavailable_deck");
        (state.Phase == "ban" ? bans : picks).Add(move.DeckId);
    }

    public string PickFor(int seat) => picks.Count != 2 || seat is not (1 or 2)
        ? throw new MatchException("draft_incomplete") : picks[2 - seat];
}
