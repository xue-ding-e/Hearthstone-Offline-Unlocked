using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.EffectSystem;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.SimpleTasks;

namespace SabberStoneCore.CardSets.Client.Sets
{
    internal static class MemoriamManifest
    {
        internal const int DbfId = 120209;
        internal static void Configure(Card card)
        {
            card.Implemented = true;
            card.ExcludeFromLegacyRandomPools = true;
            card.ConsumesHistory = true;
            card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) => {
                if (c.BoardZone.IsFull) return;
                var ctx = new EffectContext(g, c.Id, s.Id, stack: stack);
                // #192: a dead Herald Soldier ranks by printed Cost scaled to its death tier.
                var ranked = ctx.History.Deaths()
                    .Where(f => f.ControllerId == c.Id && (f.Races.Contains(Race.UNDEAD) || f.Races.Contains(Race.ALL)))
                    .Select(f => (death: f, cost: HeraldRules.TierCost(f))).ToArray();
                if (ranked.Length == 0) return;
                int cost = ranked.Max(x => x.cost);
                var chosen = ctx.SampleDistinct(ranked.Where(x => x.cost == cost).Select(x => x.death).ToArray(), 1)[0];
                var minion = (Minion)Entity.FromCard(c, chosen.Definition.Materialize());
                minion[GameTag.DISPLAYED_CREATOR] = s.Id;
                HeraldRules.PreserveTier(chosen, minion);
                Generic.SummonBlock(g, minion, -1, s);
            }) };
        }
    }
}
