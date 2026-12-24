using System;
using SabberStoneCore.Enchants;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.SimpleTasks;

namespace SabberStoneCore.CardSets.Client.Sets
{
    internal static class DarkTerraforming
    {
        [StandardCard("BE_EVENT_102", 132673)]
        internal static void Configure(Card card)
        {
            card.Implemented = true;
            card.ExcludeFromLegacyRandomPools = true;
            card.SetPlayRequirements(new System.Collections.Generic.Dictionary<PlayReq, int> {
                { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
            card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) => {
                if (!(t is Minion target) || target.Zone != target.Controller.BoardZone) return;
                // A Location is not a minion and ends that side's path: adjacency walks never cross a non-minion slot (#520, same rule as GetAdjacentMinions).
                // untouchable-ok: positional spread over physical slots: an Untouchable minion keeps its slot and its distance counts, but the hit skips it (Permanent page).
                var slots = System.Linq.Enumerable.ToArray(target.Controller.BoardZone.Slots);
                int center = Array.IndexOf(slots, target);
                int damage = SpellDamageRules.Amount((IPlayable)s, 5);
                // Freeze physical distances before any lethal hit; ordinary DamageTask defers deaths.
                var left = Path(-1);
                var right = Path(1);
                Hit(center, damage);
                for (int distance = 0; distance < Math.Max(left.Count, right.Count); distance++)
                {
                    if (distance < left.Count) Hit(left[distance].position, left[distance].amount);
                    if (distance < right.Count) Hit(right[distance].position, right[distance].amount);
                }
                System.Collections.Generic.List<(int position, int amount)> Path(int step)
                {
                    var hits = new System.Collections.Generic.List<(int position, int amount)>();
                    for (int position = center + step, amount = damage - 1;
                        position >= 0 && position < slots.Length && amount > 0; position += step, amount--)
                    {
                        if (!(slots[position] is Minion)) break;
                        hits.Add((position, amount));
                    }
                    return hits;
                }
                void Hit(int position, int amount)
                {
                    if (position < 0 || position >= slots.Length || !(slots[position] is Minion victim)
                        || victim.Untouchable || victim.Zone != target.Controller.BoardZone) return;
                    new DamageTask(amount, EntityType.TARGET).Process(g, c, s, victim, stack);
                }
            }) };
        }
    }
}
