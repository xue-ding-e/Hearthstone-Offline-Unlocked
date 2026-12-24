using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using EngineZone = SabberStoneCore.Enums.Zone;
using EngineEntity = SabberStoneCore.Model.Entities.Entity;

namespace TransportInvariants;

internal static partial class HistoryShapeProof
{
    // Exercise a real activation with a real transport observer, independent of random Discover offers.
    // Two charges is the negative control. The final charge must show exactly one separate damage block.
    internal static void LocationExhaustion()
    {
        foreach (int charges in new[] { 2, 1 })
        {
            var fixture = new Fixture();
            var owner = fixture.Player;
            var card = CompositeLocationRules.Compose(Cards.FromId("TLC_100t3"),
                Cards.FromId("TLC_100t31"), Cards.FromId("TLC_100t32"));
            var location = (BoardObject)EngineEntity.FromCard(owner, card, zone: owner.BoardZone);
            location[GameTag.DAMAGE] = location[GameTag.HEALTH] - charges;
            LocationRules.Reopen(location);
            fixture.Ready("composite-location-charge-" + charges);
            int before = owner.Opponent.Hero.Health;
            var action = owner.Options().OfType<ActivateLocationTask>().Single(t => t.Source.Id == location.Id);
            fixture.Act(action);
            var history = fixture.Session.History;
            history.Finish();
            bool final = charges == 1;
            Check(location.Zone.Type == (final ? EngineZone.GRAVEYARD : EngineZone.PLAY),
                "composite location moves to the graveyard only on exhaustion");
            Check(before - owner.Opponent.Hero.Health == (final ? 5 : 0),
                "composite location deals five to the opposing hero only on exhaustion");
            Check(history.Findings.Count == (final ? 1 : 0) && (!final || MetaPreBeProof.Witnessed(history)),
                "composite location emits its separate damage Deathrattle only on the final charge");
        }
    }
}
