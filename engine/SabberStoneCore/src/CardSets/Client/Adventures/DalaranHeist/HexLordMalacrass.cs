using SabberStoneCore.Actions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.SimpleTasks;

namespace SabberStoneCore.CardSets.Client.Adventures.DalaranHeist
{
    internal static class HexLordMalacrass
    {
        internal static void Configure(Card card)
        {
            card.Implemented = true;
            card.Power = new Power
            {
                PowerTask = new CustomTask((game, owner, source, target, stack) =>
                {
                    foreach (var opening in owner.OpeningHand)
                    {
                        if (owner.HandZone.IsFull) break;
                        if (opening.IsSameCardAs(source.Card)) continue;
                        var copy = Entity.FromCard(owner, opening, new EntityData { [GameTag.DISPLAYED_CREATOR] = source.Id });
                        Generic.AddHandPhase(owner, copy);
                    }
                })
            };
        }
    }
}
