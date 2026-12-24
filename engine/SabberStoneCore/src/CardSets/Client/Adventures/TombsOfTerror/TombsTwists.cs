// SPDX-License-Identifier: AGPL-3.0-only
// Tombs of Terror: the chapter twists (ULDA_801-804), cast as a game of the chapter starts (MatchSetup.PlotTwistCardId). Written for
// SoloStone from the cards' own text and data and the public wiki (hearthstone.wiki.gg, Plague Lords and the twists' pages); see
// TombsCommon.cs. Not scripted: the anomalies (ULDA_702-729), which belong to Anomaly Mode — the run service does not offer it yet.
using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Model.RandomPools;
using SabberStoneCore.src.Loader;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;
using static SabberStoneCore.CardSets.Client.Adventures.SharedAdventure.AdventureEffects;
using SabberStoneCore.CardSets.Client.Adventures.SharedAdventure;

namespace SabberStoneCore.CardSets.Client.Adventures.TombsOfTerror
{
	internal static partial class TombsCardScripts
	{
		/// <summary>The Eternal Tomb previews the next Deathrattle minion and counts down from that minion's printed cost.</summary>
		private static void TombsTombArms(Game g, Minion tomb)
		{
			// Khartut's Tomb releases a Deathrattle minion. Its mana cost determines the number of friendly deaths.
			if (RandomBoardMinion(g, x => x.Cost > 0 && x[GameTag.DEATHRATTLE] != 0) is Card inside)
			{
				tomb[GameTag.ALTERNATE_MOUSE_OVER_CARD] = inside.AssetId;
				tomb[GameTag.TAG_SCRIPT_DATA_NUM_1] = inside.Cost;
			}
		}

		private static void TombsTwists(IDictionary<string, CardDef> cards)
		{
			// The first fight adds one Surprise per deck. Later fights add one more per defeated boss.
			cards.Add("ULDA_801", new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					int copies = 1 + TombsRules.BossesDefeated(g);
					foreach (Controller player in new[] { c, c.Opponent })
						for (int i = 0; i < copies && !player.DeckZone.IsFull; i++)
							Generic.ShuffleIntoDeck(player, s, Entity.FromCard(player, Cards.FromId("ULDA_801t"),
								new EntityData { [GameTag.CREATOR] = s.Id }), revealGenerated: true);
				})
			}));
			// [ULDA_801t] Original adventure observations (Blizzard forums, topic 14244).
			// TURN counts both seats: turns 1–10 summon one, 11–20 two. Both seats use the same cost pool each round.
			ISimpleTask surprise = new CustomTask((g, c, s, t, stack) =>
			{
				if (c.BoardZone.IsFull) return;
				int quantity = 1 + (g.Turn - 1) / 10;
				int maxCost = Math.Max(0, (g.Turn - 1) / 2);
				Card tinyfin = Cards.FromId("LOEA10_3");
				var pool = new List<Card> { tinyfin };
				if (maxCost > 0)
					pool.AddRange(MatchRandomPool.For(g, PoolDestination.Summon, s).All.Where(card =>
						card.Type == CardType.MINION && card.Cost <= maxCost && card.IsRace(Race.MURLOC) && !card.IsSameCardAs(tinyfin)));
				for (int i = 0; i < quantity && !c.BoardZone.IsFull; i++)
					TombsSummon(g, c, pool.Count == 1 ? tinyfin : TombsPick(g, pool), s);
			});
			cards.Add("ULDA_801t", new CardDef(new Power { PowerTask = surprise, TopdeckTask = surprise }));

			// [ULDA_802] Twist - Plague of Madness — At the end of each player's turn, their right-most minion attacks a random enemy.
			// (ULDA_802e on the player who started the game; a minion that can't attack — 0 Attack, Dormant — stays put.)
			cards.Add("ULDA_802", new CardDef(new Power { PowerTask = new AddEnchantmentTask("ULDA_802e", EntityType.CONTROLLER) }));
			cards.Add("ULDA_802e", new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.TURN_END)
				{
					EitherTurn = true,
					SingleTask = new CustomTask((g, c, s, t, stack) =>
					{
						Controller turn = g.CurrentPlayer;
						Minion mad = TombsMinions(turn).LastOrDefault();
						if (mad == null || mad.AttackDamage <= 0 || mad.CantAttack) return;
						if (TombsPick(g, TombsHeroEnemies(turn)) is ICharacter victim) EffectAttack(g, mad, victim);
					})
				}
			}));

			// [ULDA_803] Twist - Plague of Wrath — After a minion takes damage, it gains +1 Attack. (Either player's; ULDA_803e on the
			// player who started the game, ULDA_803e2 "Rage" on the minion each time.)
			cards.Add("ULDA_803", new CardDef(new Power { PowerTask = new AddEnchantmentTask("ULDA_803e", EntityType.CONTROLLER) }));
			cards.Add("ULDA_803e", new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.TAKE_DAMAGE)
				{
					TriggerSource = TriggerSource.ALL_MINIONS,
					EitherTurn = true,
					SingleTask = new CustomTask((g, c, s, t, stack) =>
					{
						if (t is Minion m && m.Zone?.Type == Zone.PLAY && !TombsB3Dying(m)) Give(g, s, m, "ULDA_803e2");
					})
				}
			}));
			cards.Add("ULDA_803e2", new CardDef(new Power { Enchant = new Enchant(Effects.Attack_N(1)) }));

			// [ULDA_804] Twist - Plague of Death — Both players start the game with an 'Eternal Tomb.' Wiki (Plague Lords): it "causes
			// both players to start the game with an Eternal Tomb Permanent on their side of the board. When the specified number of
			// minions on their side of the board dies, it summons the minion designated on the Eternal Tomb. The process repeats
			// after each summon."
			cards.Add("ULDA_804", new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					foreach (Controller player in new[] { c, c.Opponent })
						if (TombsSummon(g, player, "ULDA_804t", s) is Minion tomb) TombsTombArms(g, tomb);
				})
			}));
			// [ULDA_804t] Eternal Tomb (a permanent) — When @ friendly minions die, summon a random minion. (The @ is its
			// TAG_SCRIPT_DATA_NUM_1, the deaths still to come; the minion it shows is the one summoned. A full board: the
			// summon is lost, the count starts again.)
			cards.Add("ULDA_804t", new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.DEATH)
				{
					TriggerSource = TriggerSource.MINIONS,
					SingleTask = new CustomTask((g, c, s, t, stack) =>
					{
						if (!(s is Minion tomb) || tomb.Zone?.Type != Zone.PLAY) return;
						int left = TombsNumber(tomb) - 1;
						if (left > 0) { tomb[GameTag.TAG_SCRIPT_DATA_NUM_1] = left; return; }
						int shown = tomb[GameTag.ALTERNATE_MOUSE_OVER_CARD];
						Card inside = shown > 0 ? Cards.FromAssetId(shown) : null;
						if (inside != null && inside.Type == CardType.MINION) TombsSummon(g, tomb.Controller, inside, tomb);
						TombsTombArms(g, tomb);
					})
				}
			}));
		}
	}
}
