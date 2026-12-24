using System.Collections.Generic;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;

namespace SabberStoneCore.Actions
{
    internal static class ManathirstRules
    {
        private const GameTag Threshold = (GameTag)2498;
        private static readonly Dictionary<int, ISimpleTask> Standalone = new Dictionary<int, ISimpleTask>();

        internal static bool Active(Controller controller, Card card) => controller.BaseMana >= card[Threshold];
        internal static bool Active(IPlayable source) => Active(source.Controller, source.Card);

        // A modifier to a Battlecry stays in its repeatable power. Only separate effects register here.
        internal static void Declare(Card card, ISimpleTask effect) => Standalone.Add(card.AssetId, effect);

        internal static void Enqueue(Minion minion, IPlayable target)
        {
            if (Standalone.TryGetValue(minion.Card.AssetId, out var task) && Active(minion))
                minion.Game.TaskQueue.Enqueue(task, minion.Controller, minion, target);
        }
    }
}
