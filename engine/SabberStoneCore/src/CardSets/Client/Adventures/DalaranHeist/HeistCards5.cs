// SPDX-License-Identifier: AGPL-3.0-only
// Adapted from OpenHS Server (Renovice), Server/src/HsServer.Rules/src/CardSets/HsServer/DalaranHeistCardsGenHs5.cs.
// The Dalaran Heist — chunk 5: Bob's Tavern, the "Friendly Encounter" between bosses 3-4 and 5-6 (Bartender Bob DALA_BOSS_99h, his rare
// stand-in Bartendotron DALA_BOSS_98h, the tavern spells DALA_901..914 and their run enchantments). The run deck itself (slots, the
// edits the game records, the save data) is the adventure service's: SabberStoneCore.Adventure.AdventureRunDeck.
//
// wiki The Dalaran Heist (https://hearthstone.wiki.gg/wiki/The_Dalaran_Heist): "4 minions from the player's deck will be placed on the
// board, and 4 random minions will be placed on Bob's side of the board"; "the player has 2 Gold to spend in the tavern". wiki Bartender
// Bob (https://hearthstone.wiki.gg/wiki/Bartender_Bob): Bartendotron "only offers Mech minions".
using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.src.Loader;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;
using static SabberStoneCore.CardSets.Client.Adventures.SharedAdventure.AdventureEffects;
using static SabberStoneCore.CardSets.Client.Adventures.SharedAdventure.AdventureTavernRules;
using SabberStoneCore.CardSets.Client.Adventures.SharedAdventure;

namespace SabberStoneCore.CardSets.Client.Adventures.DalaranHeist
{
	internal static partial class HeistCardScripts
	{
		/// <summary>The hand Bob deals (27 live games: always 5 different spells): slot 1 one of the "take the enemy minions" cards, slot 2
		/// one of the "remove" cards, slots 3-5 three different others. Weights unknown — even.</summary>
		private static readonly string[] TavernTakeSpells = { "DALA_901", "DALA_906" };
		private static readonly string[] TavernRemoveSpells = { "DALA_902", "DALA_909" };
		private static readonly string[] TavernOtherSpells =
			{ "DALA_903", "DALA_904", "DALA_905", "DALA_907", "DALA_908", "DALA_910", "DALA_911", "DALA_912", "DALA_913", "DALA_914" };

		/// <summary>Live MISSION_EVENT values (client DALA_Tavern): 101 = Bob's welcome (the hand is dealt), 102 = his goodbye.</summary>
		private const int TavernSize = 4;

		internal const int TavernWelcomeEvent = 101, TavernGoodbyeEvent = 102;

		/// <summary>The 5 tavern spells (CREATOR = the host; COIN_MANA_GEM: their cost shows as gold).</summary>
		private static void TavernDealHand(Game g, Controller player, IPlayable host)
		{
			var others = TavernOtherSpells.ToList();
			var hand = new List<string>
			{
				TavernTakeSpells[g.Random.Next(TavernTakeSpells.Length)],
				TavernRemoveSpells[g.Random.Next(TavernRemoveSpells.Length)],
			};
			for (int i = 0; i < 3 && others.Count > 0; i++)
			{
				string id = others[g.Random.Next(others.Count)];
				others.Remove(id);
				hand.Add(id);
			}
			foreach (string id in hand)
				if (TryCard(id) is Card card && !player.HandZone.IsFull)
					Generic.AddHandPhase.Invoke(player, Entity.FromCard(player, card, new EntityData
					{
						[GameTag.CREATOR] = host.Id, [GameTag.COIN_MANA_GEM] = 1,
					}));
		}

		/// <summary>
		/// Bob's (and Bartendotron's) triggers. At the player's first turn start the tavern is set (the player's minions, the host's
		/// minions, 2 gold, the hand, MISSION_EVENT 101); the player draws no card that turn (BossRules.SkipsTurnDraw). At the host's
		/// own turn start: MISSION_EVENT 102 and the host destroys itself — the player always wins.
		/// </summary>
		private static Trigger TavernHostTriggers() => new MultiTrigger(
			new Trigger(TriggerType.TURN_START)
			{
				EitherTurn = true,
				SingleTask = new CustomTask((g, c, s, t, stack) =>
				{
					if (!(s is Hero host) || g.CurrentPlayer == c || host[GameTag.TAG_SCRIPT_DATA_NUM_1] != 0) return;
					host[GameTag.TAG_SCRIPT_DATA_NUM_1] = 1;
					Controller player = c.Opponent;
					RefreshTavern(g, player, host);
					player.BaseMana = 2;
					player.UsedMana = 0;
					TavernDealHand(g, player, host);
					g[GameTag.MISSION_EVENT] = TavernWelcomeEvent;
				}),
			},
			new Trigger(TriggerType.TURN_START)
			{
				SingleTask = new CustomTask((g, c, s, t, stack) =>
				{
					if (!(s is Hero host) || g.CurrentPlayer != c) return;
					g[GameTag.MISSION_EVENT] = TavernGoodbyeEvent;
					host.ToBeDestroyed = true;
					g.DeathProcessingAndAuraUpdate();
				}),
			});

		private static void HeistTavern(IDictionary<string, CardDef> cards)
		{
			// ------------------------------------------------------------------------------------------------ the hosts

			// [DALA_BOSS_99h] Bartender Bob — the tavern's host. [DALA_BOSS_98h] Bartendotron — "only offers Mech minions".
			cards.Add("DALA_BOSS_99h", new CardDef(new Power { Trigger = TavernHostTriggers() })
            {
                Configure = card => DeclareHost(card, TavernSize, null)
            });
			cards.Add("DALA_BOSS_98h", new CardDef(new Power { Trigger = TavernHostTriggers() })
            {
                Configure = card => DeclareHost(card, TavernSize, candidate => candidate.IsRace(Race.MECHANICAL))
            });

			// ------------------------------------------------------------------------------------------------ the spells

			// [DALA_901] Recruit (1) — Choose an enemy minion. Add it to your Adventure Deck.
			cards.Add("DALA_901", new CardDef(TavernEnemyMinion, new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) => TavernRecruit(c, s, t as Minion))
			}));

			// [DALA_911] Kindle (0) — Look at four spells from your Adventure Deck. Choose one to remove.
			cards.Add("DALA_911", new CardDef(new Power
			{
				PowerTask = TavernDeckSpellChoice("adventure/DALA_911/v1", (g, c, s, card) =>
				{
					if (RunDeckRules.Remove(c, card) && card.Zone?.Type == Zone.DECK) c.GraveyardZone.Add(c.DeckZone.Remove(card));
				})
			}));

		}
	}
}
