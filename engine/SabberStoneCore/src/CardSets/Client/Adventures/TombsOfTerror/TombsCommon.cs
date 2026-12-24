// SPDX-License-Identifier: AGPL-3.0-only
// Tombs of Terror (2019 solo adventure, Saviors of Uldum): the bosses' Hero Powers and cards, the Plague Lords, the four explorers'
// Hero Powers and signature treasures, the treasures and passives, the chapter twists, the anomalies and Bazaar Bob's tavern.
// Written for SoloStone from the cards' own text and data (facts/) and the public wiki (hearthstone.wiki.gg, Tombs of Terror and the
// boss pages). Shared adventure helpers supply common card and tavern operations.
using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.CardSets.Client.Adventures.SharedAdventure;
using SabberStoneCore.Enums;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using static SabberStoneCore.CardSets.Client.Adventures.SharedAdventure.AdventureEffects;
using SabberStoneCore.Model;
using SabberStoneCore.src.Loader;

namespace SabberStoneCore.CardSets.Client.Adventures.TombsOfTerror
{
	internal static partial class TombsCardScripts
	{
		internal static void Apply(Action<string, Action<Card>> register)
		{
			var cards = new Dictionary<string, CardDef>(StringComparer.Ordinal);
			TombsBossPowers1(cards);  // bosses ULDA_BOSS_01..27
			TombsBossPowers2(cards);  // bosses ULDA_BOSS_28..54 (not the Plague Lords 37..40)
			TombsBossPowers3(cards);  // bosses ULDA_BOSS_55..79 (not Tekahn 67)
			TombsPlagueLords(cards);  // Vesh, K'zrath, Xatma, Icarax, Tekahn
			TombsSanctum(cards);
			TombsHeroes(cards);       // the explorers' Hero Powers and signature treasures
			TombsTreasures(cards);    // treasures and passives
			TombsTwists(cards);       // chapter twists and anomalies
			TombsTavern(cards);       // Bazaar Bob
			foreach (var entry in cards)
                register(entry.Key, card =>
                {
                    Configure(card, entry.Value);
                    if (card.Type == CardType.HERO_POWER) AdventureHeroPowers.Configure(card);
                    if (Loadout.Contains(card.Id))
                    {
                        StartOfGameRules.DeclareLoadoutPower(card, priority: card.Id.StartsWith("ULDA_80", StringComparison.Ordinal) ? -1 : 0);
                        StartOfGameRules.ExcludeFromOpening(card);
                    }
                    if (card[(GameTag)968] != 0 && card.Type is CardType.SPELL or CardType.MINION or CardType.WEAPON)
                        StartOfGameRules.Declare(card, source => Generic.Draw(source.Controller, source), neverOpening: true);
                    if (card.Id == "ULDA_BOSS_52p2") Generic.DeclareFatigueMultiplier(card, 2);
                    if (card.Id == "ULDA_011") StartOfGameRules.Declare(card, _ => { });
                    if (card.Id == "ULDA_801t") StartOfGameRules.ExcludeFromOpening(card);
                    if (card.Id == "ULDA_205e") DiscoverRealRules.RegisterCompletionListener(card);
                    if (card.Id == "ULDA_BOSS_99h") AdventureTavernRules.DeclareHost(card, 4, candidate => !IsColossal(candidate));
                });
		}
        private static readonly HashSet<string> Loadout = new()
        {
            "ULDA_005", "ULDA_007", "ULDA_009", "ULDA_014", "ULDA_042", "ULDA_045", "ULDA_046",
            "ULDA_101", "ULDA_102", "ULDA_103", "ULDA_116", "ULDA_117", "ULDA_205", "ULDA_208", "ULDA_508",
            "ULDA_801", "ULDA_802", "ULDA_803", "ULDA_804"
        };

        private static ISimpleTask PowerDiscover(string recipe, Func<Controller, IEnumerable<Card>> offers,
            ChoiceAction action, Action<Game, Controller, IEntity, IPlayable> resolve) =>
            DiscoverThen(recipe, offers, action, resolve, heroPower: true);

        private static ISimpleTask DiscoverThen(string recipe, Func<Controller, IEnumerable<Card>> offers,
            ChoiceAction action, Action<Game, Controller, IEntity, IPlayable> resolve, bool heroPower = false)
        {
            var discover = DiscoverOffers((_, owner) => offers(owner));
            var complete = new CustomTask((game, owner, source, target, stack) =>
            {
                var chosen = stack.Playables.FirstOrDefault();
                if (action == ChoiceAction.HAND && chosen?.Zone == owner.SetasideZone)
                    Generic.AddHandPhase(owner, owner.SetasideZone.Remove(chosen));
                resolve(game, owner, source, chosen);
            });
            return heroPower
                ? StateTaskList.Suspendable(recipe, discover, complete)
                : new DecisionSpellTask(recipe, discover, complete);
        }
	}
}
