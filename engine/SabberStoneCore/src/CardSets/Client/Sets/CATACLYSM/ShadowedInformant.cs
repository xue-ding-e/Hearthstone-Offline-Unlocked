using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.CardSets.Client.Sets
{
    internal static class ShadowedInformant
    {
        internal const int DbfId = 123385;
        internal static CardClass[] Classes => PoolRequirement.PlayableClasses.Select(PoolRequirement.HeroClass).ToArray();
        internal static OfflinePoolFilter Filter(CardClass cls) => new OfflinePoolFilter(classMode: PoolClassMode.Exact,
            exactClass: cls, type: CardType.SPELL);
        [OfflinePool("CATA_614", DbfId)]
        internal static PoolRequirement[] Pools() => Classes.Select(cls => new PoolRequirement(
            "selected-class-" + cls, Filter(cls), new[] { "NEUTRAL" })).ToArray();

        [StandardCard("CATA_614", DbfId)]
        internal static void Configure(Card card)
        {
            card.Implemented = true; card.ExcludeFromLegacyRandomPools = true;
            card.Power = new Power {
                // #520: no roll on entry. A fresh instance is "a spell from your class" (printed base text) until its
                // holder's next turn start swaps it. This task stays as a marker: the in-hand transform callers
                // (Generic.ChangeEntity, HandProgressRules.TransformHeld) reset the script tags to the new printed
                // values only while it exists, and a copy entering hand must keep the class it inherited.
                HandEntryTask = new CustomTask((g, c, s, t, stack) => { }),
                Trigger = new Trigger(TriggerType.TURN_START) { TriggerActivation = TriggerActivation.HAND,
                    SingleTask = new CustomTask((g, c, s, t, stack) => {
                        if (s.Zone == c.HandZone) Reroll(g, c.HeroClass, s);
                    }) },
                PowerTask = new DecisionBattlecryTask("client/CATA_614/v1",
                    new DiscoverThenContinueTask((g, c, s, stack) => OfflineCardPools.SampleDistinct(g,
                        Filter(SelectedClass(s, c.HeroClass)), c.HeroClass, DbfId, controller: c), DiscoverRealRules.PrepareDiscover),
                    new AddStackTo(EntityType.HAND))
            };
        }

        /// <summary>An unset script tag is the printed "your class" state: the turn the card entered hand
        /// (or became this card) it Discovers the holder's own class; the first turn start then swaps it.</summary>
        private static CardClass SelectedClass(SabberStoneCore.Model.Entities.IEntity card, CardClass heroClass)
        {
            var selected = (CardClass)card[GameTag.TAG_SCRIPT_DATA_NUM_1];
            return selected == CardClass.INVALID ? heroClass : selected;
        }

        private static void Reroll(Game game, CardClass heroClass, SabberStoneCore.Model.Entities.IEntity card)
        {
            var current = SelectedClass(card, heroClass);
            var candidates = Classes.Where(cls => cls != current).ToArray();
            card[GameTag.TAG_SCRIPT_DATA_NUM_1] = (int)candidates[game.Random.Next(candidates.Length)];
        }
    }
}
