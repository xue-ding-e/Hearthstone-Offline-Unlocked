// SPDX-License-Identifier: AGPL-3.0-only
// Card scripts adapted from OpenHS Server (Renovice), DalaranHeistCardsGenHs.cs and DalaranHeistCardsGenHs1-5.cs.
using System;
using System.Collections.Generic;
using SabberStoneCore.Actions;
using SabberStoneCore.CardSets.Client.Adventures.SharedAdventure;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.src.Loader;

namespace SabberStoneCore.CardSets.Client.Adventures.DalaranHeist
{
    internal static partial class HeistCardScripts
    {
        private static readonly HashSet<string> Loadout = new HashSet<string>(StringComparer.Ordinal)
        {
            "DALA_733", "DALA_735", "DALA_736", "DALA_738", "DALA_740", "DALA_741",
            "DALA_743", "DALA_744", "DALA_745", "DALA_748"
        };
        private static readonly HashSet<string> Twists = new HashSet<string>(StringComparer.Ordinal)
        {
            "DALA_829", "DALA_830", "DALA_831", "DALA_832", "DALA_833"
        };

        internal static void Apply(Action<string, Action<Card>> register)
        {
            var definitions = new Dictionary<string, CardDef>(StringComparer.Ordinal);
            HeistBossPowers1(definitions);
            HeistBossPowers2(definitions);
            HeistBossPowers3(definitions);
            HeistTreasures(definitions);
            HeistTavern(definitions);
            HeistDeckCards.AddDefinitions(definitions);

            definitions.Add("DALA_BOSS_30h", new CardDef { Configure = card => BossRules.ReplaceDeath(card, HeistRules.SucceedRatKing) });
            foreach (var id in new[] { "DALA_833t", "DALA_833t2", "DALA_833t3", "DALA_833t4" })
                definitions.Add(id, new CardDef(new Power()));
            foreach (var entry in definitions)
                register(entry.Key, card =>
                {
                    AdventureEffects.Configure(card, entry.Value);
                    bool twist = Twists.Contains(card.Id);
                    if (twist || Loadout.Contains(card.Id))
                    {
                        StartOfGameRules.DeclareLoadoutPower(card, priority: twist ? -1 : 0);
                        StartOfGameRules.ExcludeFromOpening(card);
                    }
                    if (card.Type == CardType.HERO_POWER) AdventureHeroPowers.Configure(card);
                    switch (card.Id)
                    {
                        case "DALA_BOSS_05p":
                        case "DALA_BOSS_09p":
                        case "DALA_BOSS_09px":
                        case "DALA_BOSS_54p":
                        case "DALA_BOSS_68px":
                            card.ConsumesHistory = true;
                            break;
                        case "DALA_735e":
                            CostRules.DeclareCardCostDivisor(card, 2);
                            PlayLockRules.DeclareCardCap(card, 2);
                            break;
                        case "DALA_736e":
                            BasicHeroPowerRules.DeclareExtraUse(card);
                            break;
                        case "DALA_831e":
                            TransformRules.RegisterReapplication(card, ApplyStench);
                            break;
                    }
                });
        }
    }
}
