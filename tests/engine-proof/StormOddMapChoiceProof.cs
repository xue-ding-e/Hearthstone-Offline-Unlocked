using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using static Core2026Proof;

internal static class StormOddMapChoiceProof
{
    [GroupProof("storm-odd-map-choice")]
    internal static void Run()
    {
        var game = GiftedDiscoverProof.New(19, CardClass.HUNTER);
        var p = game.Player1;
        B15PoolTest.WithMembers(game, new[] { "EDR_849", "CORE_EX1_028", "CORE_UNG_912" }, () =>
        {
            var quest = (Spell)Play(game, p, "TLC_EVENT_400");
            Play(game, p, "CS2_172");
            Play(game, p, "CS2_172");
            var map = Play(game, p, "TLC_824");
            var offers = p.Choice.Choices.Select(id => game.IdEntityDic[id]).ToArray();
            var chosen = offers.Single(e => e.Card.Id == "CORE_EX1_028");
            var rejected = offers.Where(e => e.Id != chosen.Id).Select(e => e.Card.Id).ToArray();
            PlayerDecisionProof.Answer(game, chosen.Id);
            PlayEntity(game, p, chosen);

            var storm = p.Choice;
            Core2026Proof.Check(quest.QuestProgress == 3 && storm?.SourceId == quest.Id
                && storm.NextChoice?.SourceId == quest.Id && storm.NextChoice.NextChoice?.SourceId == map.Id
                && rejected.Length > 0, "one Beast play queues both Storm picks followed by Odd Map");

            foreach (var next in new[] { game, game.CloneExact(history: true), Game.LoadSnapshotWithPools(game.SaveSnapshot(), game.OfflinePools) })
            {
                var owner = next.Player1;
                int first = owner.Choice.Choices.Single(id => next.IdEntityDic[id].Card.Id == "EDR_849");
                PlayerDecisionProof.Answer(next, first);
                Core2026Proof.Check(owner.HandZone.IsEmpty && owner.Choice.SourceId == quest.Id, "first Storm pick advances crafting");
                int second = owner.Choice.Choices.Single(id => next.IdEntityDic[id].Card.Id == "CORE_EX1_028");
                PlayerDecisionProof.Answer(next, second);

                var beast = owner.HandZone.OfType<Minion>().SingleOrDefault();
                Core2026Proof.Check(beast?.Card.Id == "ICC_828t" && beast[GameTag.MODULAR_ENTITY_PART_1] == next.IdEntityDic[first].Card.AssetId
                    && beast[GameTag.MODULAR_ENTITY_PART_2] == next.IdEntityDic[second].Card.AssetId
                    && beast[GameTag.DISPLAYED_CREATOR] == quest.Id && beast.Cost == Math.Max(0, beast.Card.Cost - 3),
                    "second Storm pick delivers a single discounted Zombeast with both selected parts");

                Core2026Proof.Check(owner.Choice?.SourceId == map.Id && owner.Choice.Choices.Select(id => next.IdEntityDic[id].Card.Id)
                    .SequenceEqual(rejected), "Odd Map still offers the original rejected Beasts");
                int followup = owner.Choice.Choices[0];
                PlayerDecisionProof.Answer(next, followup);
                Core2026Proof.Check(owner.Choice == null && owner.HandZone.Count == 2 && owner.HandZone.Contains(beast)
                    && next.IdEntityDic[followup].Zone == owner.HandZone, "both rewards reach hand and the queue drains");
            }
        });
        Console.WriteLine("PASS #479 Storm the Gates and Odd Map both deliver rewards across live, clone and snapshot choices");
    }
}
