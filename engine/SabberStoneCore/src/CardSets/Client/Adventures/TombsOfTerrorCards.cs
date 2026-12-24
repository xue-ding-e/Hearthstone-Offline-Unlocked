// SPDX-License-Identifier: AGPL-3.0-only
using System;
using SabberStoneCore.Model;

namespace SabberStoneCore.CardSets.Client.Adventures
{
    /// <summary>The Tombs of Terror card modules. Registration is independent of campaign availability.</summary>
    public static class TombsOfTerrorCards
    {
        internal static void Apply(Action<string, Action<Card>> register) => TombsOfTerror.TombsCardScripts.Apply(register);
    }
}
