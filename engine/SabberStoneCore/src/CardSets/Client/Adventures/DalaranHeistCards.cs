using System;
using SabberStoneCore.CardSets.Client.Adventures.DalaranHeist;
using SabberStoneCore.Model;

namespace SabberStoneCore.CardSets.Client.Adventures
{
    /// <summary>The Dalaran Heist card modules. Registration is independent of campaign availability.</summary>
    public static class DalaranHeistCards
    {
        internal static void Apply(Action<string, Action<Card>> register) => HeistCardScripts.Apply(register);
    }
}
