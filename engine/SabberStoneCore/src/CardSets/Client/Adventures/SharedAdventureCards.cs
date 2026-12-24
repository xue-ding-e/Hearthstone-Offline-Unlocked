using System;
using SabberStoneCore.Model;

namespace SabberStoneCore.CardSets.Client.Adventures
{
    /// <summary>Adventure cards with permanent identities shared by multiple campaigns.</summary>
    public static class SharedAdventureCards
    {
        internal static void Apply(Action<string, Action<Card>> register) => SharedAdventure.ReturningCards.Apply(register);
    }
}
