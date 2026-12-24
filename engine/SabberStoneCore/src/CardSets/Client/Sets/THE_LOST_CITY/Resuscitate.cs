using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Enchants;
using SabberStoneCore.Model;

namespace SabberStoneCore.CardSets.Client.Sets
{
    internal static class Resuscitate
    {
        internal const int DbfId = 117557;
        internal static void Configure(Card card)
        {
            card.Implemented = true;
            card.ExcludeFromLegacyRandomPools = true;
            card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) => {
                // Soldier deaths carry their tier even if Cheat Death returned the original to hand.
                var soldierDeaths = g.HistoryFacts.Query.FriendlyDeaths(c.Id).Where(d => d.HeraldFactor > 0).ToArray();
                var recordedSoldiers = soldierDeaths.Select(d => d.EntityId).ToHashSet();
                var dead = c.GraveyardZone.OfType<Minion>().Where(m => m.ToBeDestroyed)
                    .Where(m => !HeraldRules.IsSoldier(m.Card) || !recordedSoldiers.Contains(m.Id))
                    .Select(m => (Minion: m, Death: (MinionDiedFact)null))
                    .Concat(soldierDeaths.Select(d => (Minion: (Minion)null, Death: d)))
                    .ToLookup(entry => entry.Death != null ? HeraldRules.TierCost(entry.Death) : HeraldRules.TierCost(entry.Minion));
                var resurrected = new List<Minion>();
                for (int cost = 1; cost <= 3 && !c.BoardZone.IsFull; cost++)
                {
                    var pool = dead[cost].ToArray();
                    if (pool.Length == 0) continue;
                    if (pool.Length > 1) g.OnRandomHappened(true);
                    var chosen = pool[pool.Length == 1 ? 0 : g.Random.Next(pool.Length)];
                    var raised = (Minion)Entity.FromCard(c, chosen.Death?.Definition.ReadDefinition() ?? chosen.Minion.Card);
                    if (chosen.Death != null) HeraldRules.PreserveTier(chosen.Death, raised);
                    else HeraldRules.PreserveTier(chosen.Minion, raised);
                    Generic.SummonBlock(g, raised, -1, s);
                    resurrected.Add(raised);
                }
                foreach (var raised in resurrected) raised[GameTag.REBORN] = 1;
            }) };
        }
    }
}
