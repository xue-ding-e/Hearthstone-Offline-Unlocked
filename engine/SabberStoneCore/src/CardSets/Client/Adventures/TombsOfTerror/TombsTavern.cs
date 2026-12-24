// SPDX-License-Identifier: AGPL-3.0-only
// Bazaar Bob's tavern, from public card facts and the wiki. See TombsCommon.cs.
// House Special (ULDA_607) needs campaign deck recipes and is outside this engine module.
using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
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
using static SabberStoneCore.CardSets.Client.Adventures.SharedAdventure.AdventureTavernRules;

namespace SabberStoneCore.CardSets.Client.Adventures.TombsOfTerror
{
	internal static partial class TombsCardScripts
	{
		// Wiki (Bazaar Bob, Tavern cards: 14 returning and 9 new; VIP Membership: three exclusives). As in the Dalaran Heist a hand
		// has one card that takes the host's minions, one that removes cards, and others — the same shape, with this adventure's cards.
		private static readonly string[] TombsTavernTake = { "ULDA_912", "DALA_906", "ULDA_605" };
		private static readonly string[] TombsTavernRemove = { "DALA_902", "DALA_909", "ULDA_606", "ULDA_608", "ULDA_911" };
		private static readonly string[] TombsTavernOther =
		{
			"DALA_912", "DALA_904", "DALA_907", "DALA_905", "DALA_903", "DALA_913", "DALA_908", "DALA_910", "DALA_914",
			"ULDA_601", "ULDA_604", "ULDA_038", "ULDA_603", "ULDA_019", "ULDA_602",
		};
		private static readonly string[] TombsTavernVip = { "ULDA_504", "ULDA_024" };

		/// <summary>The tavern's hand: <paramref name="count"/> different spells (CREATOR = the host; COIN_MANA_GEM: their cost shows
		/// as gold) — one that takes the host's minions, one that removes, the rest from the others (an upgraded tavern: its
		/// exclusives among them).</summary>
		private static void TombsTavernDealHand(Game g, Controller player, IPlayable host, int count, bool vip)
		{
			var hand = new List<string>();
			void Take(List<string> from)
			{
				if (from.Count == 0 || hand.Count >= count) return;
				string id = from[g.Random.Next(from.Count)];
				from.Remove(id);
				hand.Add(id);
			}
			var take = TombsTavernTake.ToList();
			var remove = TombsTavernRemove.ToList();
			var others = (vip ? TombsTavernOther.Concat(TombsTavernVip) : TombsTavernOther).ToList();
			Take(take);
			Take(remove);
			others.AddRange(take);
			others.AddRange(remove);
			while (hand.Count < count && others.Count > 0) Take(others);
			foreach (string id in hand)
				if (!player.HandZone.IsFull)
					Generic.AddHandPhase.Invoke(player, Entity.FromCard(player, Cards.FromId(id), new EntityData
					{
						[GameTag.CREATOR] = host.Id, [GameTag.COIN_MANA_GEM] = 1,
					}));
		}

		/// <summary>
		/// Bazaar Bob's triggers. At the player's first turn start the tavern is set: four minions of the player's deck and four
		/// random minions for Bob, the gold (2 before the fifth boss is beaten, 3 after it), five tavern spells, MISSION_EVENT 101;
		/// an upgraded tavern (VIP Membership) has seven minions a side, nine spells and 6 or 7 gold. The player draws no card
		/// (AdventureTavernRules). At Bob's own turn start he leaves: the player always wins.
		/// </summary>
		private static Trigger TombsTavernHostTriggers() => new MultiTrigger(
			new Trigger(TriggerType.TURN_START)
			{
				EitherTurn = true,
				SingleTask = new CustomTask((g, c, s, t, stack) =>
				{
					if (!(s is Hero host) || g.CurrentPlayer == c || host[GameTag.TAG_SCRIPT_DATA_NUM_1] != 0) return;
					host[GameTag.TAG_SCRIPT_DATA_NUM_1] = 1;
					Controller player = c.Opponent;
					bool vip = TombsRules.TavernUpgraded(g);
					RefreshTavern(g, player, host);
					player.BaseMana = vip ? 6 + g.Random.Next(2) : TombsRules.BossesDefeated(g) >= 5 ? 3 : 2;
					player.UsedMana = 0;
					TombsTavernDealHand(g, player, host, vip ? 9 : 5, vip);
					g[GameTag.MISSION_EVENT] = 101;
				}),
			},
			new Trigger(TriggerType.TURN_START)
			{
				SingleTask = new CustomTask((g, c, s, t, stack) =>
				{
					if (!(s is Hero host) || g.CurrentPlayer != c) return;
					g[GameTag.MISSION_EVENT] = 102;
					host.ToBeDestroyed = true;
					g.DeathProcessingAndAuraUpdate();
				}),
			});

		/// <summary>A new card of <paramref name="card"/> joins the run deck (shuffled into the deck of this game); the card, or null.</summary>
		private static IPlayable TombsTavernAdd(Game g, Controller c, IEntity source, Card card)
		{
			if (card == null || c.DeckZone.IsFull) return null;
			IPlayable copy = Entity.FromCard(c, card, new EntityData { [GameTag.CREATOR] = source.Id });
			if (!Generic.ShuffleIntoDeck(c, source, copy)) return null;
			RunDeckRules.Add(c, copy);
			return copy;
		}

		/// <summary>A card of the run deck leaves it: a minion on the tavern's board is dismissed, a card in the deck is removed.</summary>
		private static void TombsTavernRemoveCard(Controller c, IEntity source, IPlayable card)
		{
			if (card is Minion m && m.Zone?.Type == Zone.PLAY) { TavernDismiss(c, m); return; }
			if (!RunDeckRules.Remove(c, card)) return;
			if (card.Zone?.Type == Zone.DECK) c.GraveyardZone.Add(c.DeckZone.Remove(card));
		}

		private static void TombsTavern(IDictionary<string, CardDef> cards)
		{
			// [ULDA_BOSS_99h] Bazaar Bob — the tavern's host.
			cards.Add("ULDA_BOSS_99h", new CardDef(new Power { Trigger = TombsTavernHostTriggers() }));

			// [ULDA_911] Kindle (0) — Look at four spells from your Adventure Deck. Choose one to remove. (The Dalaran Heist's Kindle.)
			cards.Add("ULDA_911", new CardDef(new Power
			{
				PowerTask = TavernDeckSpellChoice("ULDA_911", (g, c, s, card) => TombsTavernRemoveCard(c, s, card))
			}));

			// [ULDA_912] Recruit (1) — Choose an enemy minion. Add it to your Adventure Deck. (The Dalaran Heist's Recruit.)
			cards.Add("ULDA_912", new CardDef(TavernEnemyMinion, new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) => TavernRecruit(c, s, t as Minion))
			}));

			// [ULDA_601] Hiring Replacements (0) — Choose a friendly minion. Discover a minion to replace it in your Adventure Deck.
			// (A minion of the hero's classes or a neutral one; the chosen minion leaves the run deck when the pick is made — the
			// spell remembers it in its TAG_SCRIPT_DATA_ENT_1.)
			cards.Add("ULDA_601", new CardDef(TavernFriendlyMinion, new Power
			{
				PowerTask = new DecisionSpellTask("tombs/ULDA_601/v1",
					DiscoverOffers((_, owner) => TombsHeroClassPool(owner).Where(card => card.Type == CardType.MINION && !IsColossal(card))),
					new CustomTask((g, c, source, target, stack) =>
					{
						if (stack.Playables.FirstOrDefault() is IPlayable picked && TavernTarget(c, target) is Minion leaving
							&& TavernDismiss(c, leaving))
							TombsTavernAdd(g, c, source, picked.Card);
					}))
			}));

			// [ULDA_602] Study Break (1) — Discover a spell. Add it to your Adventure deck. It always starts in your hand. (The run
			// enchantment of Right Hand Man, DALA_905e, is what "always starts in your hand" is.)
			cards.Add("ULDA_602", new CardDef(new Power
			{
				PowerTask = DiscoverThen("tombs/ULDA_602/v1", c => TombsHeroClassPool(c).Where(x => x.Type == CardType.SPELL).ToArray(),
					ChoiceAction.STACK, (g, c, s, picked) =>
					{
						if (picked != null && TombsTavernAdd(g, c, s, picked.Card) is IPlayable spell) TavernRunBuff(c, s, spell, "DALA_905e");
					})
			}));

			// [ULDA_603] Friendly Smith (1) — Discover a weapon from any class. Add it to your Adventure Deck with +2/+2. (ULDA_603e
			// "Friendly Upgrade": +2 Attack and +2 Durability, for the run)
			cards.Add("ULDA_603", new CardDef(new Power
			{
				PowerTask = DiscoverThen("tombs/ULDA_603/v1", c => GenerationPool(c.Game, c).Where(x => x.Type == CardType.WEAPON).ToArray(),
					ChoiceAction.STACK, (g, c, s, picked) =>
					{
						if (picked != null && TombsTavernAdd(g, c, s, picked.Card) is IPlayable weapon) TavernRunBuff(c, s, weapon, "ULDA_603e");
					})
			}));
			cards.Add("ULDA_603e", new CardDef(new Power
			{
				Enchant = new Enchant(new Effect(GameTag.ATK, EffectOperator.ADD, 2), new Effect(GameTag.DURABILITY, EffectOperator.ADD, 2))
			}));

			// [ULDA_604] Party of Four (0) — Discover a minion. Replace enemy minions with minions of that type. (A minion with a
			// minion type; each of the host's minions becomes a random minion of that type.)
			cards.Add("ULDA_604", new CardDef(new Power
			{
				PowerTask = DiscoverThen("tombs/ULDA_604/v1", c => MatchRandomPool.For(c.Game, PoolDestination.Summon).All.Where(x => x.Type == CardType.MINION && x.Races.Count == 1 && x.Races[0] != Race.ALL
						&& !IsColossal(x)).GroupBy(x => x.Races[0]).Select(group => group.OrderBy(x => x.Id, StringComparer.Ordinal).First()).ToArray(),
					ChoiceAction.STACK, (g, c, s, picked) =>
					{
						if (picked == null) return;
						if (picked.Card.Races.Count == 0) return;
						Race type = picked.Card.Races[0];
						foreach (Minion m in c.Opponent.BoardZone.Interactable.ToList())
							if (RandomBoardMinion(g, x => x.IsRace(type)) is Card card) Generic.ChangeEntityBlock.Invoke(c.Opponent, m, card, true);
					})
			}));

			// [ULDA_038] Explorer Retraining (1) — Choose a new starting Hero Power. (One of the explorer's other Hero Powers; the run
			// starts its games with it from now on. Anyone who is no explorer has nothing to choose.)
			ISimpleTask retraining = null;
			retraining = new CustomTask((g, c, s, t, stack) =>
			{
				Choice pending = c.Choice;
				if (t != null && pending != null && pending.Choices != null && pending.Choices.Contains(t.Id))
				{
					TombsRules.SetHeroPower(c, t.Card);
					return;
				}
				string hero = c.Hero.Card.Id;
				Card[] powers = new[] { hero + "_HP1", hero + "_HP2", hero + "_HP3" }.Select(TryCard)
					.Where(p => p != null && p.Type == CardType.HERO_POWER && p.Implemented && !p.IsSameCardAs(c.Hero.HeroPower.Card)).ToArray();
				if (powers.Length > 0) Generic.CreateChoiceCards.Invoke(c, s, null, ChoiceType.GENERAL, ChoiceAction.STACK, powers, retraining);
			});
			cards.Add("ULDA_038", new CardDef(new Power { PowerTask = retraining }));

			// [ULDA_605] Fast Food (1) — Add all enemy minions to your Adventure Deck. They cost (1) less. (ULDA_605e "Satiated", for the run)
			cards.Add("ULDA_605", new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					foreach (Minion m in c.Opponent.BoardZone.Interactable.ToList())
						if (TavernRecruit(c, s, m)) TavernRunBuff(c, s, m, "ULDA_605e");
				})
			}));
			cards.Add("ULDA_605e", new CardDef(new Power { Enchant = new Enchant(Effects.ReduceCost(1)) }));

			// [ULDA_606] Work, Work! (2) — Remove a friendly minion from your Adventure Deck. Give adjacent minions +2/+2. (ULDA_606e, for the run)
			cards.Add("ULDA_606", new CardDef(TavernFriendlyMinion, new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					if (!(TavernTarget(c, t) is Minion m)) return;
					var neighbours = m.GetAdjacentMinions().ToList();
					if (!TavernDismiss(c, m)) return;
					foreach (Minion neighbour in neighbours) TavernRunBuff(c, s, neighbour, "ULDA_606e");
				})
			}));
			cards.Add("ULDA_606e", new CardDef(new Power { Enchant = new Enchant(Effects.AttackHealth_N(2)) }));

			// [ULDA_608] Do the Math (2) — Remove all cards from your Adventure deck that cost (2) or less.
			cards.Add("ULDA_608", new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					foreach (IPlayable card in TavernRunDeckCards(c).Where(p => TavernRunDeckCost(c, p) <= 2))
						TombsTavernRemoveCard(c, s, card);
				})
			}));

			// [ULDA_019] Pack Mule (1) — Reduce the Cost of your 10 starter cards by (1). (The run deck's first ten cards;
			// ULDA_019e "Unencumbered", for the run)
			cards.Add("ULDA_019", new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					foreach (IPlayable card in TavernRunDeckCards(c).Where(p => RunDeckRules.Slot(c, p) <= 10).ToList()) TavernRunBuff(c, s, card, "ULDA_019e");
				})
			}));
			cards.Add("ULDA_019e", new CardDef(new Power { Enchant = new Enchant(Effects.ReduceCost(1)) }));

			// [ULDA_024] Upgraded Pack Mule (2) — Reduce the Cost of all cards in your deck by (1). (ULDA_024e "Unencumbered", for the run)
			cards.Add("ULDA_024", new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					foreach (IPlayable card in TavernRunDeckCards(c)) TavernRunBuff(c, s, card, "ULDA_024e");
				})
			}));
			cards.Add("ULDA_024e", new CardDef(new Power { Enchant = new Enchant(Effects.ReduceCost(1)) }));

			// [ULDA_504] Tea Time (2) — Gain 4 Mana Crystals and draw 2 extra cards for the next boss only. (The run's: it gives both
			// to the next boss game.)
			cards.Add("ULDA_504", new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) => TombsRules.AddNextBossBonus(c, ((IPlayable)s).Card))
			}));
		}
	}
}
