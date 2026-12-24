using System;
using SabberStoneCore.Model;

namespace SabberStoneCore.CardSets.Client.Adventures
{
    /// <summary>
    /// Monster Hunt (The Witchwood solo adventure, <c>GILA_*</c>) card modules.
    /// None are collectible, and all stay out of legacy random pools.
    /// </summary>
    public static class MonsterHuntCards
    {
        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            MonsterHunt.MonsterHuntHeroes.Apply(register);
            MonsterHunt.MonsterHuntTreasures.Apply(register);
            MonsterHunt.MonsterHuntActiveTreasures.Apply(register);
            MonsterHunt.MonsterHuntRound1.Apply(register);
            MonsterHunt.MonsterHuntRounds2To3.Apply(register);
            MonsterHunt.MonsterHuntRounds4To5.Apply(register);
            MonsterHunt.MonsterHuntRounds6To7.Apply(register);
            MonsterHunt.MonsterHuntFinals.Apply(register);
            MonsterHunt.MonsterHuntHagatha.Apply(register);
        }

        // A random index for a run card's own choice, announced like the engine's random tasks do.
        internal static int Pick(Game game, int count)
        {
            game.OnRandomHappened(true);
            return game.Random.Next(count);
        }

        internal static void Plain(Card card)
        {
            card.Implemented = true;
            card.ExcludeFromLegacyRandomPools = true;
        }
    }
}
