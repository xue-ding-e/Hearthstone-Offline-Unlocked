// SPDX-License-Identifier: AGPL-3.0-only
// Tombs of Terror treasures and passives. Written for SoloStone from public card facts and the wiki.
// Passives resolve as adventure loadout effects. See TombsCommon.cs.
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
		/// <summary>Payload key of the hand Mystical Mirage keeps aside on its player enchantment.</summary>
		private const int TombsMirageHand = 135035;

		/// <summary>A Plague Lord's hero card (any phase).</summary>
		internal static bool TombsIsPlagueLord(Card hero) => hero != null && hero.Type == CardType.HERO &&
			(hero.Id.StartsWith("ULDA_BOSS_37h", StringComparison.Ordinal) || hero.Id.StartsWith("ULDA_BOSS_38h", StringComparison.Ordinal) ||
			 hero.Id.StartsWith("ULDA_BOSS_39h", StringComparison.Ordinal) || hero.Id.StartsWith("ULDA_BOSS_40h", StringComparison.Ordinal) ||
			 hero.Id.StartsWith("ULDA_BOSS_67h", StringComparison.Ordinal));

		/// <summary>A spell that restores Health, by its text (the card data has no tag for it).</summary>
		private static bool TombsIsHealingSpell(Card card) => card.Type == CardType.SPELL && card.Text != null &&
			card.Text.IndexOf("Restore", StringComparison.Ordinal) >= 0 && card.Text.IndexOf("Health", StringComparison.Ordinal) >= 0;

		/// <summary>The opponent's card leaves for <paramref name="c"/>'s hand (a steal: the same card changes side).</summary>
		private static void TombsStealFromHand(Game g, Controller c)
		{
			if (c.HandZone.IsFull || !(TombsPick(g, c.Opponent.HandZone.GetAll().ToList()) is IPlayable stolen)) return;
			Generic.AddHandPhase.Invoke(c, GiveTo(stolen, c));
		}

		/// <summary>Fills <paramref name="c"/>'s board with copies of <paramref name="original"/>; each copy gets <paramref name="enchantment"/> (null: none).</summary>
		private static void TombsFillWithCopies(Game g, Controller c, IEntity source, Minion original, string enchantment)
		{
			for (int i = 0; i < 7 && !c.BoardZone.IsFull; i++)
			{
				if (!(Generic.Copy(c, source, original, Zone.PLAY) is Minion copy) || copy.Zone?.Type != Zone.PLAY) return;
				if (enchantment != null) Give(g, source, copy, enchantment);
			}
		}

		/// <summary>Mystical Mirage: the Mana Crystals are refreshed; the hand is kept aside on the player enchantment and a full hand
		/// of random copies of cards that started in the deck takes its place. A second Mirage in the same turn only deals a new hand.</summary>
		private static void TombsMirageBegins(Game g, Controller c, IEntity source)
		{
			c.UsedMana = 0;
			Enchantment actor = c.AppliedEnchantments?.FirstOrDefault(e => e.Card.Id == "ULDA_035e");
			bool first = actor == null;
			if (first)
			{
				Generic.AddEnchantmentBlock(g, Cards.FromId("ULDA_035e"), (IPlayable)source, c, 0, 0, 0);
				actor = c.AppliedEnchantments?.LastOrDefault(e => e.Card.Id == "ULDA_035e");
				if (actor == null) return;
			}
			var started = g.IdEntityDic.Values.Where(p => p.Controller == c && !(p is Enchantment) && !(p is Hero) && !(p is HeroPower)
				&& p.Card.Id != "ULDA_035" && p.Card.Id != "ULDA_035ts" && StartedInDeck(p)).OrderBy(p => p.Id).Select(p => p.Card).ToList();
			using (c.HandZone.BeginCardStateMutation())
			{
				int order = PayloadRules.Entries(actor, TombsMirageHand).Length;
				foreach (IPlayable card in c.HandZone.ToArray())
				{
					if (!first) { c.SetasideZone.Add(c.HandZone.Remove(card)); continue; }
					CardStateBoundary.EnrollAttachments(card);
					c.HandZone.DetachForEscrow(card);
					PayloadRules.Retain(actor, TombsMirageHand, card);
					card[PayloadRules.Value] = ++order;
					c.SetasideZone.Add(card);
				}
				while (!c.HandZone.IsFull && started.Count > 0)
				{
					IPlayable copy = Entity.FromCard(c, started[g.Random.Next(started.Count)], new EntityData { [GameTag.CREATOR] = source.Id });
					CardStateBoundary.EnrollAttachments(copy);
					if (!Generic.AddHandPhase.Invoke(c, copy)) break;
				}
			}
			g.OnRandomHappened(true);
		}

		/// <summary>Mystical Mirage ends (the end of the turn): whatever is in hand disappears and the hand kept aside comes back.</summary>
		private static void TombsMirageEnds(Controller c, Enchantment actor)
		{
			using (c.HandZone.BeginCardStateMutation())
			{
				foreach (IPlayable card in c.HandZone.ToArray()) c.SetasideZone.Add(c.HandZone.Remove(card));
				foreach (IPlayable card in PayloadRules.Entries(actor, TombsMirageHand).OrderBy(x => x[PayloadRules.Value]).ToArray())
				{
					card[PayloadRules.Owner] = 0;
					card[PayloadRules.Key] = 0;
					card[PayloadRules.Stored] = 0;
					c.SetasideZone.Remove(card);
					card[GameTag.ZONE] = (int)Zone.HAND;
					Generic.AddHandPhase.Invoke(c, card);
				}
			}
			actor.Remove();
		}

		/// <summary>Murky's Battle Horn: 7 random Murlocs (as many as fit), each with Rush.</summary>
		private static void TombsMurkysHorn(Game g, Controller c, IEntity source)
		{
			for (int i = 0; i < 7 && !c.BoardZone.IsFull; i++)
				if (TombsSummon(g, c, RandomBoardMinion(g, x => x.IsRace(Race.MURLOC)), source) is Minion murloc) Give(g, source, murloc, "ULDA_406e");
		}

		private static void TombsTreasures(IDictionary<string, CardDef> cards)
		{
			TombsPassives(cards);
			TombsTreasureCards(cards);
		}

		// =============================================================================================================== passives

		private static void TombsPassives(IDictionary<string, CardDef> cards)
		{

			// [ULDA_005] Mummy Magic — After you play a Deathrattle minion, give it Reborn. (ULDA_005e on the player)
			cards.Add("ULDA_005", new CardDef(new Power { PowerTask = new AddEnchantmentTask("ULDA_005e", EntityType.CONTROLLER) }));
			cards.Add("ULDA_005e", new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.AFTER_PLAY_MINION)
				{
					TriggerSource = TriggerSource.FRIENDLY,
					Condition = new SelfCondition(p => p is Minion m && m.HasDeathrattle),
					SingleTask = new CustomTask((g, c, s, t, stack) =>
					{
						if (t is Minion m && m.Zone?.Type == Zone.PLAY) GiveReborn(m);
					})
				}
			}));

			// [ULDA_007] Crook and Flail — After you cast a spell, put a minion from your deck into the battlefield. (ULDA_007e2 on the player)
			cards.Add("ULDA_007", new CardDef(new Power { PowerTask = new AddEnchantmentTask("ULDA_007e2", EntityType.CONTROLLER) }));
			cards.Add("ULDA_007e2", new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.AFTER_CAST)
				{
					TriggerSource = TriggerSource.FRIENDLY,
					SingleTask = new CustomTask((g, c, s, t, stack) => SummonFromDeck(g, c, s, p => true))
				}
			}));

			// [ULDA_009] Unlocked Potential — At the start of the game, set the Attack of each of your minions equal to its Health.
			// (The minions of the deck and the hand then: ULDA_009e "Has Attack equal to its Health." Cards made later are not changed —
			// wiki, Tombs of Terror: passives "are applied at the start of the match, meaning some buffs that affect cards will not
			// affect cards added to your hand or deck later in the game.")
			cards.Add("ULDA_009", new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					foreach (Minion m in c.DeckZone.GetAll().Concat(c.HandZone.GetAll()).Concat(c.BoardZone.Interactable).OfType<Minion>().ToList())
						if (m.AttackDamage != m.Health) TombsGive(g, s, m, "ULDA_009e", m.Health, 0);
				})
			}));
			cards.Add("ULDA_009e", new CardDef(new Power { Enchant = new Enchant(Effects.SetAttack(0)) { UseScriptTag = true } }));

			// [ULDA_011] VIP Membership — Taverns you visit are upgraded! (The run's: the tavern's host reads it — TombsRules.TavernUpgraded.)
			cards.Add("ULDA_011", EngineOnly);

			// [ULDA_014] Disks of Legend — After you play a Legendary minion, summon a copy of it. (ULDA_014e on the player)
			cards.Add("ULDA_014", new CardDef(new Power { PowerTask = new AddEnchantmentTask("ULDA_014e", EntityType.CONTROLLER) }));
			cards.Add("ULDA_014e", new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.AFTER_PLAY_MINION)
				{
					TriggerSource = TriggerSource.FRIENDLY,
					Condition = new SelfCondition(p => p is Minion && IsLegendary(p.Card)),
					SingleTask = new CustomTask((g, c, s, t, stack) =>
					{
						if (t is Minion m && m.Zone?.Type == Zone.PLAY && !c.BoardZone.IsFull) Generic.Copy(c, s, m, Zone.PLAY);
					})
				}
			}));

			// [ULDA_042] Darklight Torch — After you play an even-Cost card, refresh your hero power. It costs (0) this turn. (The card's
			// own Cost; ULDA_042e on the player, ULDA_042e2 on the Hero Power.)
			cards.Add("ULDA_042", new CardDef(new Power { PowerTask = new AddEnchantmentTask("ULDA_042e", EntityType.CONTROLLER) }));
			cards.Add("ULDA_042e", new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.AFTER_PLAY_CARD)
				{
					TriggerSource = TriggerSource.FRIENDLY,
					Condition = new SelfCondition(p => !(p is HeroPower) && p.Card.Cost % 2 == 0),
					SingleTask = new CustomTask((g, c, s, t, stack) =>
					{
						HeroPower power = c.Hero?.HeroPower;
						if (power == null || power.IsPassiveHeroPower) return;
						power.IsExhausted = false;
						if (power.Cost > 0) Give(g, s, power, "ULDA_042e2");
					})
				}
			}));
			cards.Add("ULDA_042e2", new CardDef(new Power { Enchant = new Enchant(Effects.SetCost(0)) { IsOneTurnEffect = true } }));

			// [ULDA_045] Primordial Bulwark — Block lethal damage and deal $20 damage to the enemy hero (once per game). (It puts its
			// Secret ULDA_045t into play.)
			cards.Add("ULDA_045", new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					var secret = (Spell)Entity.FromCard(c, Cards.FromId("ULDA_045t"), new EntityData { [GameTag.CREATOR] = s.Id });
					if (PutSecretIntoPlay(c, secret)) secret.IsExhausted = false;
				})
			}));
			// [ULDA_045t] Primordial Bulwark — Secret: Block fatal damage and deal $20 damage to the enemy hero (can trigger on your
			// turn). (On its owner's turn too: it is readied again at each of its owner's turn starts.)
			cards.Add("ULDA_045t", new CardDef(new Power
			{
				Trigger = new MultiTrigger(
					new Trigger(TriggerType.PREDAMAGE)
					{
						TriggerSource = TriggerSource.HERO,
						Condition = SelfCondition.IsHeroLethalPreDamaged,
						FastExecution = true,
						SingleTask = ComplexTask.Secret(PreventDamage, new DamageTask(20, EntityType.OP_HERO, true))
					},
					new Trigger(TriggerType.TURN_START)
					{
						FastExecution = true,
						SingleTask = new CustomTask((g, c, s, t, stack) =>
						{
							if (s is Spell secret && secret.Zone?.Type == Zone.SECRET) secret.IsExhausted = false;
						})
					})
			}));

			// [ULDA_046] Band of Bees — Your minions that cost (2) or less have Poisonous. (ULDA_046e on the player, ULDA_046e2 on the minions)
			cards.Add("ULDA_046", new CardDef(new Power { PowerTask = new AddEnchantmentTask("ULDA_046e", EntityType.CONTROLLER) }));
			cards.Add("ULDA_046e", new CardDef(new Power { Aura = new Aura(AuraType.BOARD, "ULDA_046e2") { Condition = new SelfCondition(p => p.Card.Cost <= 2) } }));
			cards.Add("ULDA_046e2", new CardDef(new Power { Enchant = new Enchant(new Effect(GameTag.POISONOUS, EffectOperator.SET, 1)) }));

			// [ULDA_101] Band of Scarabs — Enemy minions have -1 Attack. (ULDA_101e on the player, ULDA_101e2 on the enemy minions)
			cards.Add("ULDA_101", new CardDef(new Power { PowerTask = new AddEnchantmentTask("ULDA_101e", EntityType.CONTROLLER) }));
			cards.Add("ULDA_101e", new CardDef(new Power { Aura = new Aura(AuraType.OP_BOARD, "ULDA_101e2") }));
			cards.Add("ULDA_101e2", new CardDef(new Power { Enchant = new Enchant(Effects.Attack_N(-1)) }));

			// [ULDA_102] Disks of Swiftness — Your opponent must pass their first 2 turns. (ULDA_102e on the player counts the
			// opponent's turns. While it lasts the opponent can play no card — Actions/PlayLockRules.cs —, its Hero Power is off and
			// its characters can't attack; its turns begin and end as usual, so it draws and gains its Mana Crystals.)
			cards.Add("ULDA_102", new CardDef(new Power { PowerTask = new AddEnchantmentTask("ULDA_102e", EntityType.CONTROLLER) }));
			cards.Add("ULDA_102e", new CardDef(new Power
			{
				Aura = new Aura(AuraType.OPPONENT, new Effect(GameTag.HERO_POWER_DISABLED, EffectOperator.ADD, 1)),
				Trigger = new Trigger(TriggerType.TURN_END)
				{
					EitherTurn = true,
					SingleTask = new CustomTask((g, c, source, target, stack) =>
					{
						if (g.CurrentPlayer != c.Opponent || !(source is Enchantment effect)) return;
						if (++effect[GameTag.TAG_SCRIPT_DATA_NUM_1] < 2) return;
						effect.Remove();
						PlayLockRules.PublishHand(c.Opponent);
					})
				}
			}));

			// [ULDA_103] Alchemist's Stone — After you play an odd-Cost card, reduce the Cost of cards in your hand by (1). (The card's
			// own Cost; ULDA_103e on the player, ULDA_103e2 "Alchemy's First Law" on the cards.)
			cards.Add("ULDA_103", new CardDef(new Power { PowerTask = new AddEnchantmentTask("ULDA_103e", EntityType.CONTROLLER) }));
			cards.Add("ULDA_103e", new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.AFTER_PLAY_CARD)
				{
					TriggerSource = TriggerSource.FRIENDLY,
					Condition = new SelfCondition(p => !(p is HeroPower) && p.Card.Cost % 2 == 1),
					SingleTask = new CustomTask((g, c, s, t, stack) => GiveAll(g, s, c.HandZone.GetAll().ToList(), "ULDA_103e2"))
				}
			}));
			cards.Add("ULDA_103e2", new CardDef(new Power { Enchant = new Enchant(Effects.ReduceCost(1)) }));

			// [ULDA_116] Ever-Changing Elixir — At the end of your turn, transform a friendly minion into one that costs (1) more.
			// (A random one; none of that Cost: it stays. ULDA_116e on the player.)
			cards.Add("ULDA_116", new CardDef(new Power { PowerTask = new AddEnchantmentTask("ULDA_116e", EntityType.CONTROLLER) }));
			cards.Add("ULDA_116e", new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.TURN_END)
				{
					SingleTask = new CustomTask((g, c, s, t, stack) =>
					{
						if (!(TombsPick(g, TombsMinions(c)) is Minion m)) return;
						if (RandomMinionOfCost(g, m.Cost + 1) is Card into) new TransformTask(into, EntityType.TARGET).Process(g, c, s, m);
					})
				}
			}));

			// [ULDA_117] Scroll of Nonsense — Spell Damage +10. At the end of your turn, this loses 1 Spell Damage. (ULDA_117e on the
			// player: its TAG_SCRIPT_DATA_NUM_1, 10 in its data, is the Spell Damage left; the hero carries it.)
			cards.Add("ULDA_117", new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					Generic.AddEnchantmentBlock(g, Cards.FromId("ULDA_117e"), (IPlayable)s, c, 0, 0, 0);
					Enchantment scroll = c.AppliedEnchantments?.LastOrDefault(e => e.Card.Id == "ULDA_117e");
					if (scroll == null) return;
					int power = Math.Max(0, scroll.Card[GameTag.TAG_SCRIPT_DATA_NUM_1]);
					scroll[GameTag.TAG_SCRIPT_DATA_NUM_1] = power;
					c.Hero[GameTag.SPELLPOWER] = c.Hero[GameTag.SPELLPOWER] + power;
				})
			}));
			cards.Add("ULDA_117e", new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.TURN_END)
				{
					SingleTask = new CustomTask((g, c, s, t, stack) =>
					{
						if (!(s is Enchantment scroll) || scroll[GameTag.TAG_SCRIPT_DATA_NUM_1] <= 0) return;
						scroll[GameTag.TAG_SCRIPT_DATA_NUM_1] = scroll[GameTag.TAG_SCRIPT_DATA_NUM_1] - 1;
						c.Hero[GameTag.SPELLPOWER] = Math.Max(0, c.Hero[GameTag.SPELLPOWER] - 1);
					})
				}
			}));

			// [ULDA_205] Lucky Spade — After you Discover a card, add 2 copies of it to your hand. They all cost (2) less. (ULDA_205e on
			// the player; the engine's Discover completion runs its task with the chosen card — Actions/DiscoverRealRules.Completed.
			// The card data has no "costs (2) less" enchantment for it: Ol' Toomba's "Discounted Loot" ULDA_BOSS_27e carries it.)
			cards.Add("ULDA_205", new CardDef(new Power { PowerTask = new AddEnchantmentTask("ULDA_205e", EntityType.CONTROLLER) }));
			cards.Add("ULDA_205e", new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					if (!(s is Enchantment) || t == null) return;
					Give(g, s, t, "ULDA_BOSS_27e");
					int copies = Math.Min(2, c.HandZone.MaxSize - c.HandZone.Count - (t.Zone == c.HandZone ? 0 : 1));
					for (int i = 0; i < copies; i++)
						if (TombsAddToHand(c, t.Card, s) is IPlayable copy) Give(g, s, copy, "ULDA_BOSS_27e");
				})
			}));

			// [ULDA_208] Titanic Ring — Your minions have +1 Health and Taunt. (ULDA_208e on the player, ULDA_208e2 on the minions)
			cards.Add("ULDA_208", new CardDef(new Power { PowerTask = new AddEnchantmentTask("ULDA_208e", EntityType.CONTROLLER) }));
			cards.Add("ULDA_208e", new CardDef(new Power { Aura = new Aura(AuraType.BOARD, "ULDA_208e2") }));
			cards.Add("ULDA_208e2", new CardDef(new Power { Enchant = new Enchant(Effects.Health_N(1), Effects.TauntEff) }));

			// [ULDA_508] Robes of Diminishing — After you draw a spell, reduce its Cost to (0) this turn. (ULDA_508e on the player,
			// ULDA_508e2 "Fleeting Knowledge" on the spell)
			cards.Add("ULDA_508", new CardDef(new Power { PowerTask = new AddEnchantmentTask("ULDA_508e", EntityType.CONTROLLER) }));
			cards.Add("ULDA_508e", new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.DRAW)
				{
					TriggerSource = TriggerSource.FRIENDLY,
					Condition = SelfCondition.IsSpell,
					SingleTask = new CustomTask((g, c, s, t, stack) =>
					{
						IPlayable drawn = t ?? g.CurrentEventData?.EventSource as IPlayable;
						if (drawn is Spell && drawn.Zone?.Type == Zone.HAND) FreeThisTurn(g, s, drawn, "ULDA_508e2");
					})
				}
			}));
			cards.Add("ULDA_508e2", new CardDef(new Power { Enchant = new Enchant(Effects.AddCost(0)) { UseScriptTag = true, IsOneTurnEffect = true } }));
		}

		// =============================================================================================================== treasures

		private static void TombsTreasureCards(IDictionary<string, CardDef> cards)
		{
			// [ULDA_001] Amakir the Light (3, 3/6) — After this minion attacks, add 2 random healing spells to your hand. They cost (0).
			// (Spells that restore Health; the client's generic "Costs (0)" GBL_009e.)
			cards.Add("ULDA_001", new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.AFTER_ATTACK)
				{
					TriggerSource = TriggerSource.SELF,
					SingleTask = new CustomTask((g, c, s, t, stack) =>
					{
						for (int i = 0; i < 2; i++)
							if (TombsAddToHand(c, RandomCard(g, TombsIsHealingSpell), s) is IPlayable spell) Give(g, s, spell, "GBL_009e");
					})
				}
			}));

			// [ULDA_004] Canopic Jars (3) — Give your minions "Deathrattle: Summon a random Legendary minion." (ULDA_004e)
			cards.Add("ULDA_004", new CardDef(new Power { PowerTask = new AddEnchantmentTask("ULDA_004e", EntityType.MINIONS) }));
			cards.Add("ULDA_004e", new CardDef(new Power
			{
				DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
				{
					if (!(TombsBearer(s) is Minion me)) return;
					// untouchable-ok: board insertion slot bound includes untouchable occupants
					TombsSummon(g, me.Controller, RandomBoardMinion(g, x => IsLegendary(x) && !IsColossal(x)), me, Math.Min(me.LastBoardPosition, me.Controller.BoardZone.Count));
				})
			}));

			// [ULDA_006] Book of the Dead (12) — Deal $7 damage to all enemies. Costs (1) less for each minion that's died this game.
			// (Either player's minions.)
			cards.Add("ULDA_006", new CardDef(new Power
			{
				PowerTask = new DamageTask(7, EntityType.ENEMIES, true),
				Aura = new AdaptiveCostEffect(p => p.Game.HistoryFacts.Query.Deaths().Count())
			}));

			// [ULDA_008] Staff of Scales (5) — Summon three 1/1 Snakes with Rush, Poisonous and Reborn. (ULDA_008t "Ancient Snake")
			cards.Add("ULDA_008", new CardDef(TombsMinionSlot, new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					for (int i = 0; i < 3; i++) TombsSummon(g, c, "ULDA_008t", s);
				})
			}));
			cards.Add("ULDA_008t", new CardDef(new Power()));

			// [ULDA_012] Stone Fox Statue (5) — Choose a minion and add 2 copies of it to your hand that cost (0).
			cards.Add("ULDA_012", new CardDef(TargetMinion, new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					if (!(t is Minion m)) return;
					for (int i = 0; i < 2; i++)
						if (TombsAddToHand(c, m.Card, s) is IPlayable copy) Give(g, s, copy, "GBL_009e");
				})
			}));

			// [ULDA_013] Zephrys's Lamp (0) — Start of Game: Draw this. Wish for the perfect card. (Zephrys the Great's wish, without
			// his condition.)
			cards.Add("ULDA_013", new CardDef(new Power
			{
				PowerTask = new DecisionSpellTask("client/ULDA_013/v1",
					new DiscoverThenContinueTask((g, c, source, stack) => ZephrysWish.Offers(g, c, source)),
					new CustomTask((g, c, source, target, stack) =>
					{
						if (stack.Playables.FirstOrDefault() is IPlayable chosen)
							Generic.AddHandPhase(c, c.SetasideZone.Remove(chosen));
					}))
			}));

			// [ULDA_034] Runaway Gyrocopter (5, 5/1) — Rush. Deathrattle: Deal 5 damage to all enemy minions, then shuffle this into your deck.
			cards.Add("ULDA_034", new CardDef(new Power
			{
				DeathrattleTask = ComplexTask.Create(new DamageTask(5, EntityType.OP_MINIONS), new MoveToDeck(EntityType.SOURCE))
			}));

			// [ULDA_035] Mystical Mirage (0) — Twinspell. Refresh your Mana Crystals and get a new hand this turn. [ULDA_035ts]: its
			// copy without Twinspell. Wiki (Mystical Mirage): "After using, a current hand is replaced by a new full hand of random
			// Temporary copies of cards that had started from the deck. When turn is ended, the new hand is replaced by previous
			// current hand, with a non-Twinspell Mystical Mirage. This means any new cards drawn or added to the hand before the turn
			// is ended will disappear and be replaced by the old hand."
			foreach (string id in new[] { "ULDA_035", "ULDA_035ts" })
				cards.Add(id, new CardDef(new Power { PowerTask = new CustomTask((g, c, s, t, stack) => TombsMirageBegins(g, c, s)) }));
			cards.Add("ULDA_035e", new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.TURN_END)
				{
					SingleTask = new CustomTask((g, c, s, t, stack) =>
					{
						if (s is Enchantment actor) TombsMirageEnds(c, actor);
					})
				}
			}));

			// [ULDA_036] LOCUUUUSTS!!! (3) — Twinspell. Choose an enemy. Fill your board with 2/2 Locusts that attack it. [ULDA_036ts]:
			// its copy without Twinspell. (Each Locust attacks once, while the enemy lives.)
			var locustTarget = new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_ENEMY_TARGET, 0 } };
			foreach (string id in new[] { "ULDA_036", "ULDA_036ts" })
				cards.Add(id, new CardDef(locustTarget, new Power
				{
					PowerTask = new CustomTask((g, c, s, t, stack) =>
					{
						var locusts = new List<Minion>();
						while (!c.BoardZone.IsFull && TombsSummon(g, c, "ULDA_036t", s) is Minion locust) locusts.Add(locust);
						if (!(t is ICharacter enemy)) return;
						foreach (Minion locust in locusts)
						{
							if (TombsB3Dying(enemy) || (enemy is Minion m && m.Zone?.Type != Zone.PLAY)) break;
							if (locust.Zone?.Type == Zone.PLAY && !TombsB3Dying(locust)) EffectAttack(g, locust, enemy);
						}
					})
				}));
			cards.Add("ULDA_036t", new CardDef(new Power()));

			// [ULDA_040] Sack of Lamps (0) — Start of Game: Draw this. Fill your hand with Zephrys's Lamps.
			cards.Add("ULDA_040", new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					while (TombsAddToHand(c, Cards.FromId("ULDA_013"), s) != null) { }
				})
			}));

			// [ULDA_041] Staff of Ammunae (4) — Twinspell. Your minions have Windfury and Immune this turn. [ULDA_041ts]: its copy
			// without Twinspell. (ULDA_041e2 on the player until the turn ends, ULDA_041e "Royal Fervor" on the minions.)
			foreach (string id in new[] { "ULDA_041", "ULDA_041ts" })
				cards.Add(id, new CardDef(new Power { PowerTask = new AddEnchantmentTask("ULDA_041e2", EntityType.CONTROLLER) }));
			cards.Add("ULDA_041e2", new CardDef(new Power { Aura = new Aura(AuraType.BOARD, "ULDA_041e") { RemoveTrigger = (TriggerType.TURN_END, null) } }));
			cards.Add("ULDA_041e", new CardDef(new Power { Enchant = new Enchant(Effects.Windfury, Effects.Immune) }));

			// [ULDA_043] Phaoris' Blade (5, 1/3) — Windfury. After your hero attacks and kills a minion, this gains +2/+1. (ULDA_043e
			// "Phaoris' Fury": +2 Attack and +1 Durability. The card data has no WINDFURY tag: the weapon gives it to itself.)
			cards.Add("ULDA_043", new CardDef(new Power
			{
				Trigger = new MultiTrigger(
					new Trigger(TriggerType.EQUIP_WEAPON)
					{
						TriggerSource = TriggerSource.SELF,
						FastExecution = true,
						SingleTask = new CustomTask((g, c, s, t, stack) => { if (s is Weapon blade && !blade.IsWindfury) blade.IsWindfury = true; })
					},
					new Trigger(TriggerType.AFTER_ATTACK)
					{
						TriggerSource = TriggerSource.HERO,
						Condition = new SelfCondition(p => TombsAttackKilledMinion(p)),
						SingleTask = new CustomTask((g, c, s, t, stack) =>
						{
							if (s is Weapon blade && c.Hero.Weapon == blade) Give(g, s, blade, "ULDA_043e");
						})
					})
			}));
			cards.Add("ULDA_043e", new CardDef(new Power
			{
				Enchant = new Enchant(new Effect(GameTag.ATK, EffectOperator.ADD, 2), new Effect(GameTag.DURABILITY, EffectOperator.ADD, 1))
			}));

			// [ULDA_044] Blade of the Burning Sun (4, 4/2) — Battlecry: Give all minions in your deck +2 Attack. Deathrattle: Return this
			// to your hand. (ULDA_044e "Sun's Flames"; a new card of the weapon comes to the hand.)
			cards.Add("ULDA_044", new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) => GiveAll(g, s, c.DeckZone.GetAll().Where(p => p is Minion).ToList(), "ULDA_044e")),
				DeathrattleTask = new CustomTask((g, c, s, t, stack) => TombsAddToHand(c, ((IPlayable)s).Card, s))
			}));
			cards.Add("ULDA_044e", new CardDef(new Power { Enchant = new Enchant(Effects.Attack_N(2)) }));

			// [ULDA_110] Crawling Claw (3, 2/4) — Rush. Reborn. Deathrattle: Steal a card from your opponent's hand.
			cards.Add("ULDA_110", new CardDef(new Power { DeathrattleTask = new CustomTask((g, c, s, t, stack) => TombsStealFromHand(g, c)) }));

			// [ULDA_111] Hearthstone (0) — Start of Game: Draw this. Escape to the Tavern and remove this from your Adventure deck.
			// Wiki (Hearthstone (card)): "Upon using the Hearthstone, player will leave the fight and visit a tavern. Afterwards,
			// proceeds as normal but gets different bosses to fight than did the previous time. When used while battling a Plague
			// Lord, the damage done to it will be retained. … Bosses can acquire and use this card. However it has no effect". The
			// fight ends as the run's player leaving it; the run (TombsRules.EscapeToTavern) does the rest. Outside a run, and
			// in a tavern, it does nothing.
			cards.Add("ULDA_111", new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					if (TombsRules.IsTavern(g) || !TombsRules.EscapeToTavern(c)) return;
					RunDeckRules.Remove(c, (IPlayable)s);
					c.Opponent.Hero.ToBeDestroyed = true;
				})
			}));

			// [ULDA_112] Bob's Bouncer (4) — Choose a minion and then cast 'Brawl.' If that minion survives, fill your board with copies
			// of it. (Wiki: "This spell requires at least two minions be on the board". Brawl leaves one minion at random; the copies
			// come once the others have died.)
			cards.Add("ULDA_112", new CardDef(new Dictionary<PlayReq, int>
				{ { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_MINIMUM_TOTAL_MINIONS, 2 } }, new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					var all = TombsAllMinions(c);
					Minion survivor = CombatRules.BrawlSurvivor(g, all);
					foreach (Minion m in all.Where(m => m != survivor)) TombsDestroy(m, s);
					if (!(t is Minion chosen) || chosen != survivor) return;
					g.DeathProcessingAndAuraUpdate();
					if (chosen.Zone?.Type == Zone.PLAY && !TombsB3Dying(chosen)) TombsFillWithCopies(g, c, s, chosen, null);
				})
			}));

			// [ULDA_113] Crusty the Crustacean (1, 3/4) — Battlecry: Destroy a minion. Gain double its Attack and Health. (ULDA_113e "Om Nom Nom")
			cards.Add("ULDA_113", new CardDef(BattlecryMinion, new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					if (!(t is Minion meal) || !(s is Minion crusty)) return;
					int attack = Math.Max(0, meal.AttackDamage) * 2, health = Math.Max(0, meal.Health) * 2;
					TombsDestroy(meal, s);
					if (crusty.Zone?.Type == Zone.PLAY) TombsGive(g, s, crusty, "ULDA_113e", attack, health);
				})
			}));
			cards.Add("ULDA_113e", new CardDef(new Power { Enchant = new Enchant(Effects.AttackHealth_N(0)) { UseScriptTag = true } }));

			// [ULDA_114] Aegis of Death (1, 0/10) — Your hero is Immune. Each turn, lose 1 Durability. Deathrattle: Deal 100 damage to
			// your hero. (A Durability at the start of each of its owner's turns; the damage comes once the Aegis and its Immune are gone.)
			cards.Add("ULDA_114", new CardDef(new Power
			{
				Aura = new Aura(AuraType.HERO, Effects.Immune),
				Trigger = new Trigger(TriggerType.TURN_START) { SingleTask = new CustomTask((g, c, s, t, stack) => LoseDurability(s)) },
				DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
				{
					g.AuraUpdate();
					Generic.DamageCharFunc((IPlayable)s, c.Hero, 100, false);
				})
			}));

			// [ULDA_115] "Gnomebliterator" (2) — Deal $10 damage. Also deal $10 damage to the Plague Lord when you fight it. Wiki
			// ("Gnomebliterator"): "If used during a Plague Lord encounter, "Gnomebilterator" will deal an additional 10 damage to
			// them. If an enemy steals/copies and plays "Gnomebliterator", an additional 10 damage will be done when you fight the
			// Plague Lord, despite the fact that you did not cast it. Every time "Gnomebliterator" is cast, it will deal its damage to
			// the final Plague Lord for each time it was cast during the run. … If "Gnomebliterator" is cast when any spell damage is
			// on the board, the Plague Lord will receive the bonus damage".
			cards.Add("ULDA_115", new CardDef(TargetAny, new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					int damage = 10 + Math.Max(0, c.CurrentSpellPower);
					if (t is ICharacter target) Generic.DamageCharFunc((IPlayable)s, target, 10, true);
					Hero lord = g.Player2?.Hero;
					if (lord != null && TombsIsPlagueLord(lord.Card) && TombsRules.HasRun(g))
					{
						if (!TombsB3Dying(lord)) Generic.DamageCharFunc((IPlayable)s, lord, damage, false);
					}
					else TombsRules.AddPlagueLordDamage(g, damage);
				})
			}));

			// [ULDA_118] Flex-plosion (7) — Blow up half your opponent's stuff. Wiki (Flex-plosion): it "destroys half of a number of
			// "everything" on the opponent's board, hand and deck, and even their health and mana. If the total is odd, the number is
			// rounded up. Flex-plosion does not bypass immune effects." (Half of each: minions destroyed, cards of the hand and of the
			// deck removed, Mana Crystals destroyed, and damage for half the hero's Health.)
			cards.Add("ULDA_118", new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					Controller op = c.Opponent;
					var minions = PickMinions(g, TombsMinions(op), (TombsMinions(op).Count + 1) / 2);
					foreach (Minion m in minions) TombsDestroy(m, s);
					foreach (IPlayable card in op.HandZone.GetAll().OrderBy(_ => g.Random.Next()).Take((op.HandZone.Count + 1) / 2).ToList())
						op.GraveyardZone.Add(op.HandZone.Remove(card));
					foreach (IPlayable card in op.DeckZone.GetAll().OrderBy(_ => g.Random.Next()).Take((op.DeckZone.Count + 1) / 2).ToList())
						op.GraveyardZone.Add(op.DeckZone.Remove(card));
					if (op.BaseMana > 0) op.BaseMana = op.BaseMana - (op.BaseMana + 1) / 2;
					if (op.UsedMana > op.BaseMana) op.UsedMana = op.BaseMana;
					int blast = (op.Hero.Health + 1) / 2;
					if (blast > 0) Generic.DamageCharFunc((IPlayable)s, op.Hero, blast, false);
					g.OnRandomHappened(true);
				})
			}));

			// [ULDA_202] Kodo Hide Whip (2, 2/3) — After your hero attacks a minion and it survives, put that minion in your hand.
			// (The same minion, as it is printed — it leaves play; an enemy minion changes side.)
			cards.Add("ULDA_202", new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.AFTER_ATTACK)
				{
					TriggerSource = TriggerSource.HERO,
					Condition = new SelfCondition(p => p.Game.CurrentEventData?.EventTarget is Minion m && !TombsB3Dying(m) && m.Zone?.Type == Zone.PLAY),
					SingleTask = new CustomTask((g, c, s, t, stack) =>
					{
						if (!(g.CurrentEventData?.EventTarget is Minion m) || TombsB3Dying(m) || m.Zone?.Type != Zone.PLAY || c.HandZone.IsFull) return;
						Generic.RemoveFromZone.Invoke(m.Controller, m);
						m.Reset();
						Generic.AddHandPhase.Invoke(c, GiveTo(m, c));
					})
				}
			}));

			// [ULDA_301] Map of Uldum (0) — Discover a card and gain a Mana Crystal for each Boss you've defeated this run. Wiki (Map
			// of Uldum): "Both the number of discovered cards and gained Mana Crystals are increased." (That many Discovers, one after
			// the other, among the cards of the hero's classes and the neutral ones; outside a run, one. The spell's
			// TAG_SCRIPT_DATA_NUM_2 counts the Discovers left.)
			// A Tombs run has at most eight defeated bosses. Each recipe step is independently resumable.
			const int maxBosses = 8;
			var mapPick = new CustomTask((g, c, source, target, stack) =>
			{
				if (stack.Playables.FirstOrDefault() is IPlayable picked)
					Generic.AddHandPhase(c, c.SetasideZone.Remove(picked));
			});
			var mapSteps = new List<ISimpleTask>
			{
				new CustomTask((g, c, source, target, stack) =>
				{
					stack.Number = Math.Clamp(TombsRules.BossesDefeated(g), 1, maxBosses);
					c.BaseMana = Math.Min(10, c.BaseMana + stack.Number);
				})
			};
			for (int step = 0; step < maxBosses; step++)
			{
				int pick = step;
				mapSteps.Add(DiscoverOffers((g, c) => TombsHeroClassPool(c),
					when: stack => pick < stack.Number));
				mapSteps.Add(mapPick);
			}
			cards.Add("ULDA_301", new CardDef(new Power { PowerTask = new DecisionSpellTask("tombs/ULDA_301/v1", mapSteps.ToArray()) }));

			// [ULDA_306] Stolen Titan Secrets (1) — Copy the Boss's Hero Power for the rest of this run. (At once and, through the
			// run, in the games that follow. Wiki: "The player will not have an auto-cast if auto-cast hero power is copied.")
			cards.Add("ULDA_306", new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					Card stolen = c.Opponent.Hero?.HeroPower?.Card;
					if (stolen == null || !stolen.Implemented || TombsRules.IsTavern(g)) return;
					AdventureHeroPowers.Replace(c, s, stolen);
					TombsRules.SetHeroPower(c, stolen);
				})
			}));

			// [ULDA_307] Bauble of Beetles (4) — Twinspell. Resurrect the first 4 friendly minions that died this game. Give them
			// Reborn. [ULDA_307ts]: its copy without Twinspell.
			foreach (string id in new[] { "ULDA_307", "ULDA_307ts" })
				cards.Add(id, new CardDef(new Power
				{
					PowerTask = new CustomTask((g, c, s, t, stack) =>
					{
						foreach (IPlayable dead in DiedThisGame(c).Where(p => p is Minion).Take(4).ToList())
						{
							if (c.BoardZone.IsFull) break;
							var back = (Minion)NewFromGraveyard(c, dead);
							Generic.SummonBlock.Invoke(g, back, -1, s);
							if (back.Zone?.Type == Zone.PLAY) GiveReborn(back);
						}
					})
				}));

			// [ULDA_403] Ancient Reflections (5) — Choose a minion. Fill your board with 1/1 copies of it. (ULDA_403e "Titan Hologram")
			cards.Add("ULDA_403", new CardDef(TargetMinion, new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					if (t is Minion m) TombsFillWithCopies(g, c, s, m, "ULDA_403e");
				})
			}));
			cards.Add("ULDA_403e", new CardDef(new Power { Enchant = new Enchant(Effects.SetAttackHealth(1)) }));

			// [ULDA_406] Murky's Battle Horn (7) — Summon 7 Murlocs and give them Rush. At the start of your next turn, do it again.
			// (Random Murlocs; ULDA_406e "To Mrrgl!" the Rush, ULDA_406e2 on the player until its next turn starts.)
			cards.Add("ULDA_406", new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					TombsMurkysHorn(g, c, s);
					Generic.AddEnchantmentBlock(g, Cards.FromId("ULDA_406e2"), (IPlayable)s, c, 0, 0, 0);
				})
			}));
			cards.Add("ULDA_406e", new CardDef(new Power { Enchant = new Enchant(Effects.Rush) }));
			cards.Add("ULDA_406e2", new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.TURN_START)
				{
					SingleTask = new CustomTask((g, c, s, t, stack) =>
					{
						TombsMurkysHorn(g, c, s);
						(s as Enchantment)?.Remove();
					})
				}
			}));

			// [ULDA_407] Tracking Device (1) — Start of Game: Draw this. Draw a 2, 3, 4, and 5-Cost card from your deck.
			cards.Add("ULDA_407", new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					for (int cost = 2; cost <= 5; cost++)
					{
						int wanted = cost;
						DrawOne(g, c, p => p.Cost == wanted);
					}
				})
			}));

			// [ULDA_503] Advanced Targeting Monocle (5) — Cast a copy of all spells in your deck (targets chosen randomly).
			cards.Add("ULDA_503", new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					foreach (Card spell in c.DeckZone.GetAll().Where(p => p is Spell).Select(p => p.Card).ToList())
					{
						if (TombsB3Dying(c.Hero) || TombsB3Dying(c.Opponent.Hero)) break;
						CastCopy(g, c, s, spell);
					}
				})
			}));
		}
	}
}
