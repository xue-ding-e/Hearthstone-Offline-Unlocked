using SoloStone.Server.Protocol;

namespace SoloStone.Practice;

// A deterministic sparring partner for connectivity checks. It only receives the second seat's player snapshot.
public static class PracticePilot
{
    public static LegalActionDto? Choose(StateSnapshotDto state)
    {
        if (state.PlayerView is not { } view) return null;
        return state.LegalActions.Where(o => o.Kind != ClientActionKind.Concede)
            .OrderBy(o => o.Kind switch
            {
                ClientActionKind.Choose or ClientActionKind.Mulligan => 0,
                ClientActionKind.Attack => 1,
                ClientActionKind.PlayCard => 2,
                ClientActionKind.HeroPower => 3,
                ClientActionKind.EndTurn => 9,
                _ => 5
            }).ThenBy(o => o.TargetEntityId == view.Opponent.Hero.EntityId ? 0 : o.TargetEntityId == view.Own.Hero.EntityId ? 2 : 1)
            .FirstOrDefault();
    }
}
