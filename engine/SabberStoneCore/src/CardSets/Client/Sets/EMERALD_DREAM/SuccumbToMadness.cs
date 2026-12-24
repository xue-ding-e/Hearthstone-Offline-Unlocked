using SabberStoneCore.Identity;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Conditions;
using SabberStoneCore.EffectSystem;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.CardSets.Client.Sets
{
    internal static class SuccumbToMadness
    {
        internal const int DbfId = 114217;
        [StandardCard("EDR_455", DbfId)]
        internal static void Configure(Card card)
        {
            card.Implemented = true;
            card.ExcludeFromLegacyRandomPools = true;
            card.ConsumesHistory = true;
            card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) => {
                var ctx = new EffectContext(g, c.Id, s.Id);
                var dead = ctx.History.Deaths().Where(f => f.ControllerId == c.Id
                    && (f.Races.Contains(Race.DRAGON) || f.Races.Contains(Race.ALL))).ToArray();
                var dragons = dead.GroupBy(f => CardIdentity.OfDbf(f.DbfId))
                    .Select(group => (fact: group.First(), card: group.First().Definition.Materialize())).ToArray();
                if (!ctx.Discover(ctx.SampleDistinct(dragons.Select(x => x.card).ToArray(), 3), ChoiceAction.SUMMON)) return;
                var tail = c.Choice;
                while (tail.NextChoice != null) tail = tail.NextChoice;
                foreach (int offer in tail.Choices)
                {
                    var offered = g.IdEntityDic[offer];
                    offered[Generic.PrivateDecisionOfferTag] = c.PlayerId;
                    // #192: the picked offer is summoned as-is, so preserve the Soldier's tier on the offer.
                    var picked = dragons.Single(x => x.card.IsSameCardAs(offered.Card));
                    HeraldRules.PreserveTier(picked.fact, offered);
                }
            }) };
        }
    }
}
