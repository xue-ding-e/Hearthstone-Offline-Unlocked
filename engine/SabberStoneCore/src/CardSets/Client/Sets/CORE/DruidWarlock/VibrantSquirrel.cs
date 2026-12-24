using SabberStoneCore.Enchants;
using SabberStoneCore.Model;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;

namespace SabberStoneCore.CardSets.Client.Sets
{
    internal static class VibrantSquirrel
    {
        internal const int DbfId = 120393;
        internal static void Configure(Card card)
        {
            card.Implemented = true;
            card.ExcludeFromLegacyRandomPools = true;
            card.Power = new Power { DeathrattleTask = new AddCardTo("SW_439t", EntityType.DECK, 4) };
        }

        internal static void ConfigureAcorn(Card card)
        {
            card.Implemented = true;
            card.Power = new Power {
                PowerTask = new SummonTask("SW_439t2"),
                TopdeckTask = ComplexTask.DrawAfter(new SummonTask("SW_439t2"))
            };
        }
    }
}
