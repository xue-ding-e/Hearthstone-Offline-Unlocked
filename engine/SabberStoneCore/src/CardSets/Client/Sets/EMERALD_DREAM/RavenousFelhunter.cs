using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.EffectSystem;
using SabberStoneCore.Enums;
using SabberStoneCore.Enchants;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.SimpleTasks;

namespace SabberStoneCore.CardSets.Client.Sets
{
    internal static class RavenousFelhunter
    {
        internal const int DbfId = 114497;
        internal static void Configure(Card card)
        {
            card.Implemented = true;
            card.ExcludeFromLegacyRandomPools = true;
            card.Power = new Power { DeathrattleTask = new CustomTask((g, c, s, t, stack) => {
                if (c.BoardZone.IsFull) return;
                // Game.GraveYard retains destroyed entities; discard and burn are not deaths.
                var pool = c.GraveyardZone.OfType<Minion>()
                    .Where(m => m.ToBeDestroyed && m.Card.Deathrattle && m.Card.Cost <= 4).ToArray();
                if (pool.Length == 0) return;
                var selected = pool.Length == 1 ? pool[0] : pool[g.Random.Next(pool.Length)];
                if (pool.Length > 1) g.OnRandomHappened(true);
                int position = EffectContext.DeathrattlePosition(c, s);
                Minion raised;
                if (HeraldRules.IsSoldier(selected.Card))
                {
                    // #192: a resummoned Herald Soldier keeps the tier it died at, never the controller's current
                    // one. SummonTask's exact shape (ZONE/DISPLAYED_CREATOR tags, board check, NUMBER position),
                    // inline only for Soldiers so PreserveTier runs on the fresh body before the summon.
                    if (c.BoardZone.IsFull) return;
                    raised = (Minion)Entity.FromCard(c, Cards.FromId(selected.Card.Id), new EntityData {
                        [GameTag.ZONE] = (int)Zone.PLAY, [GameTag.DISPLAYED_CREATOR] = s.Id });
                    HeraldRules.PreserveTier(selected, raised);
                    Generic.SummonBlock(g, raised, position, s);
                }
                else
                {
                    // Every other dead minion keeps the plain ctx.Summon path byte-for-byte (GreenwingJournalReplay):
                    // no MarkCopy/CopyState tags and SummonTask's own entity creation and position resolution.
                    var ctx = new EffectContext(g, c.Id, s.Id, stack: stack);
                    int id = ctx.Summon(selected.Card.Id, position);
                    if (id == 0) return;
                    raised = (Minion)g.IdEntityDic[id];
                }
                if (raised.Zone == c.BoardZone)
                    new SummonCopyTask(EntityType.TARGET, side: SummonSide.NUMBER)
                        .Process(g, c, s, raised, new TaskStack { Number = position + 2 });
            }) };
        }
    }
}
