using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;

namespace SabberStoneCore.CardSets.Client.Sets.Wild
{
    /// <summary>
    /// Wave 10 Wild Quick Wins fixes: TRL_345 shares CORE_TRL_345's Krag'wa recipe, and the Witchwood
    /// odd/even Battlecry cards check the live remaining deck (with proper conditional targeting for GIL_530).
    /// </summary>
    internal static class WildQuickWinsCards
    {
        private static bool OnlyEvenCostInDeck(Controller c) =>
            c != null && c.DeckZone.All(e => (e.Cost & 1) == 0);

        private static bool OnlyEvenCostInDeck(IPlayable p) =>
            p != null && OnlyEvenCostInDeck(p.Controller);

        private static bool OnlyOddCostInDeck(Controller c) =>
            c != null && c.DeckZone.All(e => (e.Cost & 1) == 1);

        private static bool OnlyOddCostInDeck(IPlayable p) =>
            p != null && OnlyOddCostInDeck(p.Controller);

        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            // Krag'wa, the Frog (TRL_345): share the exact working implementation of CORE_TRL_345.
            register(50369, "TRL_345", KragwatheFrog.Configure);

            // Murkspark Eel (GIL_530): Battlecry checks live remaining deck for even-only Costs and targets if available.
            // Preserve legacy pool membership (do not set ExcludeFromLegacyRandomPools).
            register(46996, "GIL_530", card =>
            {
                card.Implemented = true;
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { [PlayReq.REQ_TARGET_IF_AVAILABLE] = 0 });
                card.TargetingAvailabilityPredicate = (c, _) => OnlyEvenCostInDeck(c);
                card.PoweredUpWhen(OnlyEvenCostInDeck);
                card.Power = new Power
                {
                    PowerTask = ComplexTask.Create(
                        new ConditionTask(EntityType.SOURCE, new SelfCondition(OnlyEvenCostInDeck)),
                        new FlagTask(true, new DamageTask(2, EntityType.TARGET)))
                };
            });

            // Glitter Moth (GIL_837): Battlecry checks live remaining deck for odd-only Costs.
            register(48444, "GIL_837", card =>
            {
                card.Implemented = true;
                card.PoweredUpWhen(OnlyOddCostInDeck);
                card.Power = new Power
                {
                    PowerTask = ComplexTask.Create(
                        new ConditionTask(EntityType.SOURCE, new SelfCondition(OnlyOddCostInDeck)),
                        new FlagTask(true, new CustomTask((game, controller, source, target, stack) =>
                        {
                            var dust = Cards.FromId("GIL_837e");
                            foreach (var ally in controller.BoardZone.Interactable)
                                if (ally != source && !ally.IsDead)
                                    Generic.AddEnchantmentBlock(game, dust, (IPlayable)source, ally, ally.Health);
                        })))
                };
            });

            // Black Cat (GIL_838): Spell Damage +1; Battlecry checks live remaining deck for odd-only Costs.
            register(48445, "GIL_838", card =>
            {
                card.Implemented = true;
                card.PoweredUpWhen(OnlyOddCostInDeck);
                card.Power = new Power
                {
                    PowerTask = ComplexTask.Create(
                        new ConditionTask(EntityType.SOURCE, new SelfCondition(OnlyOddCostInDeck)),
                        new FlagTask(true, new DrawTask()))
                };
            });
        }
    }
}
