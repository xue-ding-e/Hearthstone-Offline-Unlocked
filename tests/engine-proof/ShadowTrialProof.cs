using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Tasks;
using static Core2026Proof;

// Moved from tests/transport-invariants/TransportDebtProof.cs: pure engine, no client.
// Regression for a strict-corpus crash: a Shadow of Demise that turns into a Kazakus trial copied the card but not
// its two chosen components, and the next objective tick dereferenced the missing component. The transformed card
// must keep both components, in order. The full game that found it is replays/transport-debt/runtime.json.
internal static class ShadowTrialProof
{
    internal static void Run()
    {
        foreach (string length in new[] { "CAP_405tb1", "CAP_405tb2", "CAP_405tb3" })
        {
            var game = OfflinePoolTestRecipes.NewGame();
            var p = game.Player1;
            var shadow = SabberStoneCore.Actions.Generic.DrawCard(p, SabberStoneCore.Model.Cards.FromId("CORE_RLK_567"));
            var trial = SabberStoneCore.Actions.Generic.DrawCard(p, SabberStoneCore.Model.Cards.FromId(length));
            var tags = new[] { SabberStoneCore.Enums.GameTag.MODULAR_ENTITY_PART_1, SabberStoneCore.Enums.GameTag.MODULAR_ENTITY_PART_2 };
            trial[tags[0]] = SabberStoneCore.Model.Cards.FromId("CAP_405t5").AssetId;
            trial[tags[1]] = SabberStoneCore.Model.Cards.FromId("CAP_405t8").AssetId;
            Core2026Proof.Check(game.Process(SabberStoneCore.Tasks.PlayerTasks.PlayCardTask.Any(p, trial)), "play trial " + length);
            var transformed = game.IdEntityDic[shadow.Id];
            Core2026Proof.Check(transformed.Card.Id == length && tags.All(tag => transformed[tag] == trial[tag]),
                "Shadow of Demise retains ordered trial components: " + length);
        }
        Console.WriteLine("PASS Shadow of Demise copies all three trial recipes");
        RepeatedTrials();
    }

    private static void RepeatedTrials()
    {
        foreach (string id in new[] { "CAP_405tb1", "CAP_405tb2", "CAP_405tb3" })
        {
            var initial = HeroDivineShieldProof.NewGame(true);
            var owner = initial.Player1;
            var vargoth = Summon(owner, "DAL_558");
            var trial = B16ObjectivesTrialProof.Trial(owner, id, "CAP_405t5", "CAP_405t8");
            PlayEntity(initial, owner, trial);
            foreach (var game in new[] { initial.CloneExact(true), Game.LoadSnapshot(initial.SaveSnapshot()), initial })
            {
                End(game);
                var cast = game.HistoryFacts.Query.Casts().Single(f => f.Outcome == HistoryCastOutcome.Completed &&
                    f.CasterKind == HistoryCastKind.Repeat && f.DbfId == trial.Card.AssetId);
                var copy = game.IdEntityDic[cast.EntityId];
                Core2026Proof.Check(copy.Id != trial.Id && copy[GameTag.MODULAR_ENTITY_PART_1] == Cards.FromId("CAP_405t5").AssetId &&
                    copy[GameTag.MODULAR_ENTITY_PART_2] == Cards.FromId("CAP_405t8").AssetId,
                    "Vargoth preserves both ordered trial effects after a decision boundary " + id);
                if (id == "CAP_405tb1")
                    Core2026Proof.Check(game.IdEntityDic[vargoth.Id][GameTag.ATK] == vargoth.Card.ATK + 6,
                        "the original and repeated immediate trial both resolve");
                else
                    Core2026Proof.Check(ObjectiveRules.IsActive(copy) && ObjectiveRules.IsActive(game.IdEntityDic[trial.Id]),
                        "delayed trial and repeated trial have independent objective actors");
            }
        }

        // Two copies with the same printed id must not borrow the other copy's recipe.
        var pair = HeroDivineShieldProof.NewGame(true);
        var player = pair.Player1;
        var left = B16ObjectivesTrialProof.Trial(player, "CAP_405tb1", "CAP_405t5", "CAP_405t8");
        var right = B16ObjectivesTrialProof.Trial(player, "CAP_405tb1", "CAP_405t8", "CAP_405t5");
        PlayEntity(pair, player, left);
        PlayEntity(pair, player, right);
        var snapshot = pair.CloneExact(true);
        var p = snapshot.Player1;
        SpecificTask.Zuljin.Process(snapshot, p, p.Hero, null);
        var repeated = snapshot.HistoryFacts.Query.Casts().Where(c => c.CasterKind == HistoryCastKind.Repeat &&
            c.Outcome == HistoryCastOutcome.Completed).Select(c => snapshot.IdEntityDic[c.EntityId]).ToArray();
        Core2026Proof.Check(repeated.Length == 2 && repeated[0][GameTag.MODULAR_ENTITY_PART_1] == left[GameTag.MODULAR_ENTITY_PART_1] &&
            repeated[1][GameTag.MODULAR_ENTITY_PART_1] == right[GameTag.MODULAR_ENTITY_PART_1],
            "history replays copy the chosen instance, not the first matching definition");
        Console.WriteLine("PASS trial repeats across snapshots, clones, all durations and distinct same-id recipes");
    }
}
