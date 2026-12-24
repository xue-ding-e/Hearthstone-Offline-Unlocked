using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
namespace SabberStoneCore.CardSets.Client.Sets
{
    internal static class BashanaRunetotem
    {
        internal const int DbfId = 123493;
        internal static void Configure(Card card)
        {
            card.Implemented = true; card.ExcludeFromLegacyRandomPools = true;
            card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) => {
                int count = Math.Min(3, c.HandZone.FreeSpace);
                if (count == 0) return;
                var pool = OfflineCardPools.Candidates(g, c.BaseClass, CataclysmPools.NatureSpell(), DbfId, controller: c);
                var tuples = new List<Card[]>();
                var carving = new Card[count];
                int best = -1;
                FindCarvings(0, 0);
                if (tuples.Count == 0) return;
                var chosen = tuples[g.Random.Next(tuples.Count)]; g.OnRandomHappened(true);
                foreach (var spell in chosen)
                {
                    var treant = Entity.FromCard(c, Cards.FromId("MEND_046t"),
                        new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                    // The client's text builder reads tag 2 as an ENTITY id (GetEntity(id).GetName()) once, when the
                    // Treant enters the hand, so the owner-visible carved entity must exist before the hand phase.
                    var carved = PayloadRules.StoreCard(treant, 1, spell,
                        PayloadPolicy.Copy | PayloadPolicy.Silence | PayloadPolicy.ShowOwner);
                    treant[GameTag.TAG_SCRIPT_DATA_NUM_1] = carved.Id;
                    Generic.AddHandPhase(c, treant);
                }

                void FindCarvings(int slot, int total)
                {
                    if (slot == count)
                    {
                        if (total < best) return;
                        if (total > best) tuples.Clear();
                        best = total;
                        tuples.Add(carving.ToArray());
                        return;
                    }
                    foreach (var spell in pool)
                        if (total + spell.Cost <= 12)
                        {
                            carving[slot] = spell;
                            FindCarvings(slot + 1, total + spell.Cost);
                        }
                }
            }) };
        }
        internal static void ConfigureTreant(Card card)
        {
            card.Implemented = true; card.HistoryDisplay(GameTag.TAG_SCRIPT_DATA_NUM_1, PayloadRules.FirstReference);
            TaughtSpellRules.ConfigureBattlecry(card, chooseMode: true);
        }
    }
}
