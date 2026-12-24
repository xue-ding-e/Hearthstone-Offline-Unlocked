using System.Linq;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class PoweredUpGlowTests
{
    [GroupProof("powered-up-wild-wave10", ProofKind.PoweredUp)]
    private static void WildWave10Glows()
    {
        void SetDeckParity(Fixture fixture, bool even)
        {
            LostTimeClearDeck(fixture.Player);
            LostTimeDeck(fixture.Player, even ? "CS2_182" : "CS2_189");
        }

        Scenario("GIL_530", (f, card, met) => SetDeckParity(f, even: met),
            (f, card) => card.ValidPlayTargets.Contains(f.Game.Player2.Hero)
                ? PlayCardTask.MinionTarget(f.Player, (Minion)card, f.Game.Player2.Hero)
                : PlayCardTask.Minion(f.Player, (Minion)card),
            (f, card) => f.Game.Player2.Hero.Damage == 2);

        Scenario("GIL_837", (f, card, met) => {
            SetDeckParity(f, even: !met);
            f.Summon("CS2_182", f.Player);
        }, (f, card) => PlayCardTask.Minion(f.Player, (Minion)card),
            (f, card) => f.Player.BoardZone.Single(m => m.Card.Id == "CS2_182").Health == 10);

        Scenario("GIL_838", (f, card, met) => SetDeckParity(f, even: !met),
            (f, card) => PlayCardTask.Minion(f.Player, (Minion)card),
            (f, card) => f.Player.HandZone.Count == 1 && f.Player.HandZone[0].Card.Id == "CS2_189");
    }
}
