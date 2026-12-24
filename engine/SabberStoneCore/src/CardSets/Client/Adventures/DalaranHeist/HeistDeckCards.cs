// SPDX-License-Identifier: AGPL-3.0-only
using System.Collections.Generic;
using SabberStoneCore.Actions;
using SabberStoneCore.src.Loader;
using static SabberStoneCore.CardSets.Client.Adventures.SharedAdventure.AdventureEffects;

namespace SabberStoneCore.CardSets.Client.Adventures.DalaranHeist
{
    internal static class HeistDeckCards
    {
        internal static void AddDefinitions(IDictionary<string, CardDef> cards)
        {
            cards.Add("DALA_BOSS_56t", EngineOnly); // Rival Accomplice is a textless 4/4.
            cards.Add("ICCA01_008", EngineOnly); // Terrible Tank is a textless 2/3.
            cards.Add("ICCA01_007", new CardDef { Configure = CombatRules.PreventOutgoingAttackDamage });
            cards.Add("BRMA01_3", new CardDef { Configure = CombatRules.AlwaysWinsBrawl });
        }
    }
}
