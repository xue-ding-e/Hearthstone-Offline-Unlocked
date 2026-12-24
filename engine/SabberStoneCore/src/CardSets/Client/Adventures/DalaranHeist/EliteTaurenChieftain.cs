using SabberStoneCore.Enchants;
using SabberStoneCore.Model;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;

namespace SabberStoneCore.CardSets.Client.Adventures.DalaranHeist
{
    internal static class EliteTaurenChieftain
    {
        private static readonly SummonTask[] Murlocs =
        {
            new SummonTask("PRO_001at", 3, SummonSide.SPELL),
            new SummonTask("PRO_001at", 4, SummonSide.SPELL),
            new SummonTask("PRO_001at", 5, SummonSide.SPELL)
        };

        // [PRO_001] Elite Tauren Chieftain - Battlecry: Give both players the power to ROCK! (with a Power Chord card)
        // Each player gets one random Power Chord card of the entourage (I Am Murloc, Rogues Do It..., Power of the
        // Horde), rolled for each player on its own. A full hand gets none.
        internal static void Configure(Card card)
        {
            card.Implemented = true;
            card.Power = new Power
            {
                PowerTask = ComplexTask.Create(
                    new RandomEntourageTask(),
                    new AddStackTo(EntityType.HAND),
                    new RandomEntourageTask(1, true),
                    new AddStackTo(EntityType.OP_HAND))
            };
        }

        // [PRO_001a] I Am Murloc - Summon three, four, or five 1/1 Murlocs.
        internal static void ConfigureIAmMurloc(Card card)
        {
            card.Implemented = true;
            card.Power = new Power
            {
                PowerTask = new CustomTask((game, controller, source, target, stack) =>
                {
                    SummonTask summon = Murlocs[game.Random.Next(Murlocs.Length)];
                    game.OnRandomHappened(true);
                    summon.Process(in game, in controller, source, target, stack ?? new TaskStack());
                })
            };
        }

        // [PRO_001b] Rogues Do It... - Deal $4 damage. Draw a card.
        internal static void ConfigureRoguesDoIt(Card card)
        {
            card.Implemented = true;
            card.Power = new Power
            {
                PowerTask = ComplexTask.Create(
                    new DamageTask(4, EntityType.TARGET, true),
                    new DrawTask())
            };
        }

        // [PRO_001c] Power of the Horde - Summon a random Horde Warrior.
        // One of the six minions of the entourage: Frostwolf Grunt, Thrallmar Farseer, Silvermoon Guardian,
        // Cairne Bloodhoof, Tauren Warrior, Sen'jin Shieldmasta.
        internal static void ConfigurePowerOfTheHorde(Card card)
        {
            card.Implemented = true;
            card.Power = new Power
            {
                PowerTask = ComplexTask.Create(
                    new RandomEntourageTask(),
                    new SummonTask(SummonSide.SPELL))
            };
        }
    }
}
