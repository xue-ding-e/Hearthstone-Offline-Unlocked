using System.Linq;
using SabberStoneCore.EffectSystem;
using SabberStoneCore.Enchants;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;

namespace SabberStoneCore.CardSets.Client.Sets
{
    internal static class FerociousFelbat
    {
        internal const int DbfId = 114498;
        internal static void Configure(Card card)
        {
            card.Implemented = true;
            card.ConsumesHistory = true;
            card.ExcludeFromLegacyRandomPools = true;
            card.Power = new Power { DeathrattleTask = new CustomTask((g, c, s, t, stack) => {
                if (c.BoardZone.IsFull) return;
                var pool = g.HistoryFacts.Query.FriendlyDeaths(c.Id).Where(death =>
                {
                    var definition = death.Definition.ReadDefinition();
                    return definition.Deathrattle && definition.Cost >= 5 && !definition.IsSameCardAs(s.Card);
                }).ToArray();
                if (pool.Length == 0) return;
                var selected = pool.Length == 1 ? pool[0] : pool[g.Random.Next(pool.Length)];
                if (pool.Length > 1) g.OnRandomHappened(true);
                int position = EffectContext.DeathrattlePosition(c, s);
                var revived = ComplexTask.SummonRecordedDeath(c, s, selected, position);
                new SummonCopyTask(EntityType.TARGET, side: SummonSide.NUMBER)
                    .Process(g, c, s, revived, new TaskStack { Number = position + 2 });
            }) };
        }
    }
}
