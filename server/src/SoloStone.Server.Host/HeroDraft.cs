using SoloStone.Server.Core;
using SoloStone.Server.Protocol;

namespace SoloStone.Server.Host;

internal sealed partial class MatchRoom
{
    private readonly PlayerSeatSetup?[] locked = new PlayerSeatSetup?[2];

    private DraftStateDto DraftFor(int number)
    {
        var stage = draft!.State;
        if (!info.Rules.HeroBanPick) return stage;
        if (stage.Phase != "ready") return stage with { HeroDraft = true };
        // Only show the requesting seat the eligible presets. A locked deck is never returned to either player.
        return stage with
        {
            HeroDraft = true, Phase = game == null ? "building" : "ready",
            Available = game == null ? catalog.Eligible(mode, info.Rules).Where(d => d.HeroId == draft.PickFor(number))
                .Select(d => d.Id).ToArray() : [],
            LockedA = locked[0] != null, LockedB = locked[1] != null
        };
    }

    private void LockDeck(Peer peer, ProtocolEnvelope msg)
    {
        if (game != null || draft?.State.Phase != "ready" || !info.Rules.HeroBanPick)
            throw new MatchException("not_building");
        int index = peer.Seat - 1;
        if (seats[1 - index]!.Peer == null) throw new MatchException("peer_disconnected");
        if (locked[index] != null) throw new MatchException("deck_locked");
        var submission = msg.Read<LockDeckDto>();
        if (submission.HeroId != draft.PickFor(peer.Seat)) throw new MatchException("unpicked_hero");
        var setup = seats[index]!.Player with
        {
            HeroId = submission.HeroId, DeckCardIds = submission.Cards, Sideboards = submission.Sideboards
        };
        ValidatePlayer(setup);
        var policy = RoomPolicy.Normalize(new(BannedHeroes: draft.State.Bans), info.Rules);
        catalog.ValidateDeck(mode, setup);
        catalog.CheckBans(mode, policy, setup);
        if (locked[1 - index] != null)
        {
            var gameSession = new GameSession(Id, mode, RulesetId, seed, index == 0 ? setup : locked[0]!, catalog, log, policy);
            gameSession.Join(index == 1 ? setup : locked[1]!);
            game = gameSession;
        }
        locked[index] = setup;
        foreach (var side in seats)
        {
            var target = side!.Peer!;
            string? id = target == peer ? msg.RequestId : null;
            target.Send(ProtocolMessageTypes.DraftState, DraftFor(target.Seat), id);
            if (game != null) Publish(target, id);
        }
    }
}
