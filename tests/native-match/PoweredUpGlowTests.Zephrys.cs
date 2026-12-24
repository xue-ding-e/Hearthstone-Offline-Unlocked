using System.Linq;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using EngineEntity = SabberStoneCore.Model.Entities.Entity;

internal static partial class PoweredUpGlowTests
{
    [GroupProof("powered-up-zephrys", ProofKind.PoweredUp)]
    private static void ZephrysDeckCondition()
    {
        Scenario("ULD_003", (f, card, met) => {
            foreach (var held in f.Player.DeckZone.ToArray())
                f.Player.SetasideZone.Add(f.Player.DeckZone.Remove(held));
            var yeti = Cards.FromId("CS2_182");
            EngineEntity.FromCard(f.Player, yeti, zone: f.Player.DeckZone);
            if (!met) EngineEntity.FromCard(f.Player, yeti, zone: f.Player.DeckZone);
        }, (f, card) => PlayCardTask.Minion(f.Player, (Minion)card), (f, card) => {
            if (f.Player.Choice == null) return false;
            Check(f.Player.Choice.Choices.Count == 3, "Zephrys offers three cards");
            int picked = f.Player.Choice.Choices[0];
            f.Process(ChooseTask.Pick(f.Player, picked));
            Check(f.Player.HandZone.Any(c => c.Id == picked), "the wish adds the chosen card to hand");
            return true;
        });
    }
}
