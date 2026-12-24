// SPDX-License-Identifier: AGPL-3.0-only
// Tombs of Terror: the four explorers' Hero Powers (ULDA_<Hero>_HP1..3) and signature treasures. Written for SoloStone from the cards'
// own text and data and the public wiki (hearthstone.wiki.gg, Tombs of Terror: Heroes and Signature Treasures); see TombsCommon.cs.
using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Conditions;
using SabberStoneCore.EffectSystem;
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
		/// <summary>The enemies an effect can hit at random: the enemy hero and the enemy minions that are not already dying.</summary>
		private static List<ICharacter> TombsHeroEnemies(Controller c)
		{
			var enemies = TombsMinions(c.Opponent).Where(m => m.Health > 0).Cast<ICharacter>().ToList();
			if (!c.Opponent.Hero.IsDead && !c.Opponent.Hero.ToBeDestroyed && c.Opponent.Hero.Health > 0) enemies.Add(c.Opponent.Hero);
			return enemies;
		}

		/// <summary>"Deal N damage split randomly among all enemies": N hits of 1 damage, each at a random enemy still standing.</summary>
		private static void TombsHeroSplitDamage(Game g, Controller c, IEntity source, int hits)
		{
			for (int i = 0; i < hits; i++)
			{
				if (!(TombsPick(g, TombsHeroEnemies(c)) is ICharacter victim)) return;
				Generic.DamageCharFunc((IPlayable)source, victim, 1, false);
			}
		}

		/// <summary>The cards of an explorer's classes (both of them) and the neutral ones that can be generated.</summary>
		private static IEnumerable<Card> TombsHeroClassPool(Controller c)
		{
			var classes = TombsClasses(c);
			return GenerationPool(c.Game, c).Where(card => card.Class == CardClass.NEUTRAL || classes.Contains(card.Class));
		}

		/// <summary>Draws <paramref name="count"/> cards; each minion drawn gets <paramref name="discount"/> (the Excavators).</summary>
		private static void TombsHeroExcavate(Game g, Controller c, IEntity source, int count, string discount)
		{
			for (int i = 0; i < count; i++)
			{
				IPlayable drawn = Generic.Draw(c);
				if (drawn is Minion && drawn.Zone?.Type == Zone.HAND) Give(g, source, drawn, discount);
			}
		}

		private static void TombsHeroes(IDictionary<string, CardDef> cards)
		{
			// =============================================================================================== Reno Jackson (Mage, Rogue)

			// [ULDA_Reno_HP1] Amateur Mage (2) — Deal $1 damage. Combo: $2 instead. (The Hero Power's own COMBO: Actions/HeroPower.cs.)
			cards.Add("ULDA_Reno_HP1", new CardDef(TargetAny, new Power
			{
				PowerTask = new DamageTask(1, EntityType.TARGET),
				ComboTask = new DamageTask(2, EntityType.TARGET)
			}));
			// [ULDA_Reno_HP2] "Relicologist" (0) — Your next spell this turn has Spell Damage +2. (ULDA_Reno_HP2e "Relic Power" on the
			// player: gone after the next spell, or when the turn ends.)
			cards.Add("ULDA_Reno_HP2", new CardDef(new Power { PowerTask = new AddEnchantmentTask("ULDA_Reno_HP2e", EntityType.CONTROLLER) }));
			cards.Add("ULDA_Reno_HP2e", new CardDef(new Power
			{
				Aura = new Aura(AuraType.CONTROLLER, new Effect(GameTag.SPELLPOWER, EffectOperator.ADD, 2)) { RemoveTrigger = (TriggerType.TURN_END, null) },
				Trigger = new Trigger(TriggerType.AFTER_CAST) { TriggerSource = TriggerSource.FRIENDLY, SingleTask = RemoveEnchantmentTask.Task }
			}));
			// [ULDA_Reno_HP3] Arcane Craftiness (2) — Fire two missiles that deal $1 damage each. If any minion dies, repeat this.
			// (Each missile at a random enemy; a volley that kills a minion is followed by another.)
			cards.Add("ULDA_Reno_HP3", new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					for (int volley = 0; volley < 30; volley++)
					{
						bool killed = false;
						for (int i = 0; i < 2; i++)
						{
							if (!(TombsPick(g, TombsHeroEnemies(c)) is ICharacter victim)) return;
							Generic.DamageCharFunc((IPlayable)s, victim, 1, false);
							killed |= victim is Minion && (victim.IsDead || victim.ToBeDestroyed || victim.Health <= 0);
						}
						if (!killed) return;
					}
				})
			}));

			// [ULDA_203] Reno's Lucky Hat (1) — Give a minion +2/+2 and Spell Damage +2.
			cards.Add("ULDA_203", new CardDef(TargetMinion, new Power { PowerTask = new AddEnchantmentTask("ULDA_203e", EntityType.TARGET) }));
			cards.Add("ULDA_203e", new CardDef(new Power
			{
				Enchant = new Enchant(Effects.AttackHealth_N(2).Append(new Effect(GameTag.SPELLPOWER, EffectOperator.ADD, 2)).ToArray())
			}));
			// [ULDA_201] Reno's Crafty Lasso (2, 3/2) — After your hero attacks, steal a card from your opponent's hand. (a random one)
			cards.Add("ULDA_201", new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.AFTER_ATTACK)
				{
					TriggerSource = TriggerSource.HERO,
					SingleTask = new CustomTask((g, c, s, t, stack) =>
					{
						if (c.HandZone.IsFull || !(TombsPick(g, c.Opponent.HandZone.GetAll().ToList()) is IPlayable stolen)) return;
						Generic.AddHandPhase.Invoke(c, GiveTo(stolen, c));
					})
				}
			}));
			// [ULDA_204] Reno's Magical Torch (2) — Deal $@ damage. Combo: Shuffle a copy of this card into your deck that deals 2
			// more damage. (The @ is the card's TAG_SCRIPT_DATA_NUM_1, 4 in its data; the copy carries its own number. The card data has
			// no COMBO tag, so the script reads the Combo itself: another card was played before it this turn.)
			ISimpleTask torch = new CustomTask((g, c, s, t, stack) =>
			{
				if (t is ICharacter target) Generic.DamageCharFunc((IPlayable)s, target, TombsNumber(s), true);
			});
			cards.Add("ULDA_204", new CardDef(TargetAny, new Power
			{
				PowerTask = ComplexTask.Create(torch, new CustomTask((g, c, s, t, stack) =>
				{
					if (!c.IsComboActive) return;
					TombsRules.RecordExtraCombo(c);
					if (c.DeckZone.IsFull) return;
					Generic.ShuffleIntoDeck(c, s, Entity.FromCard(c, ((IPlayable)s).Card, new EntityData
					{
						[GameTag.CREATOR] = s.Id, [GameTag.TAG_SCRIPT_DATA_NUM_1] = TombsNumber(s) + 2,
					}));
				}))
			}));
			// [ULDA_016] Jr. Tomb Diver (4, 5/5) — Battlecry: If you played 6 Secrets this game, your Hero Power becomes 'Discover a
			// Treasure'. [ULDA_021] Sr. Tomb Diver (4, 7/7): 3 Secrets.
			foreach ((string id, int secrets) in new[] { ("ULDA_016", 6), ("ULDA_021", 3) })
				cards.Add(id, new CardDef(new Power
				{
					PowerTask = new CustomTask((g, c, s, t, stack) =>
					{
						if (c.NumSecretsPlayedThisGame >= secrets) AdventureHeroPowers.Replace(c, s, Cards.FromId("ULDA_039"));
					})
				}));
			// [ULDA_039] Uldum Treasure Cache (2) — Discover a Treasure. (The treasures an effect can give: TombsGeneratedTreasures.)
			cards.Add("ULDA_039", new CardDef(TombsHandNotFull, new Power
			{
				PowerTask = PowerDiscover("tombs/ULDA_039/v1", c => TombsGeneratedTreasures(null).ToArray(), ChoiceAction.HAND, (g, c, s, picked) => { })
			}));
			// [ULDA_206] Lei Flamepaw (2, 2/6) — After you cast a spell, cast it again (on the same target). (A spell played from the
			// hand: a new copy is cast; a spell whose target is gone is not cast again.)
			cards.Add("ULDA_206", new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.AFTER_CAST)
				{
					TriggerSource = TriggerSource.FRIENDLY,
					SingleTask = new CustomTask((g, c, s, t, stack) =>
					{
						if (!(t is Spell spell) || !c.PlayHistory.Any(h => h.SourceId == spell.Id)) return;
						if (c.Hero.IsDead || c.Opponent.Hero.IsDead) return;
						var again = (Spell)Entity.FromCard(c, spell.Card, new EntityData { [GameTag.CREATOR] = s.Id, [GameTag.DISPLAYED_CREATOR] = s.Id });
						if (spell.Card.TargetingType == TargetingType.None) { new EffectContext(g, c.Id, s.Id, stack: stack).CastSpell(again.Id, HistoryCastKind.Effect); return; }
						if (!g.IdEntityDic.TryGetValue(spell.CardTarget, out IPlayable target) || !(target is ICharacter victim) ||
						    TombsB3Dying(victim) || (victim is Minion m && m.Zone?.Type != Zone.PLAY))
						{
							c.GraveyardZone.Add(again);
							return;
						}
						new EffectContext(g, c.Id, s.Id, stack: stack).CastSpell(again.Id, HistoryCastKind.Effect, victim.Id);
					})
				}
			}));
			// [ULDA_207] The Gatling Wand (5) — Deal $@ damage split randomly among all enemies (improves for each spell you've cast
			// this game). (3 in its data, +1 for each spell cast before it; Spell Damage adds hits. In hand its number follows.)
			int Wand(Controller c, IEntity self)
			{
				int cast = c.Game.HistoryFacts.Query.Casts().Count(f => f.ControllerId == c.Id && f.Outcome == HistoryCastOutcome.Started && f.EntityId != self.Id);
				return Math.Max(1, ((IPlayable)self).Card[GameTag.TAG_SCRIPT_DATA_NUM_1]) + cast;
			}
			cards.Add("ULDA_207", new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) => TombsHeroSplitDamage(g, c, s, Wand(c, s) + c.CurrentSpellPower)),
				Trigger = new Trigger(TriggerType.AFTER_CAST)
				{
					TriggerActivation = TriggerActivation.HAND,
					TriggerSource = TriggerSource.FRIENDLY,
					SingleTask = new CustomTask((g, c, s, t, stack) => s[GameTag.TAG_SCRIPT_DATA_NUM_1] = Wand(c, s))
				}
			}));

			// =============================================================================================== Sir Finley (Paladin, Shaman)

			// [ULDA_Finley_HP1] New "Recruits" (2) — Summon a 2/1 Amalgam Explorer.
			cards.Add("ULDA_Finley_HP1", new CardDef(TombsMinionSlot, new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) => TombsSummon(g, c, "ULDA_Finley_HP1t", s))
			}));
			// [ULDA_Finley_HP1t] Amalgam Explorer (1, 2/1) — This is an Elemental, Mech, Demon, Murloc, Dragon, Beast, Pirate and Totem. (its card's race)
			cards.Add("ULDA_Finley_HP1t", new CardDef(new Power()));
			// [ULDA_Finley_HP2] Bubble Blower (1) — Discover a Shaman or Paladin minion with Battlecry. Overload: (1).
			cards.Add("ULDA_Finley_HP2", new CardDef(TombsHandNotFull, new Power
			{
				PowerTask = StateTaskList.Suspendable("tombs/ULDA_Finley_HP2/v1",
					new CustomTask((g, c, source, target, stack) =>
					{
						int owed = AddOverload(c, 1);
						if (owed > 0) g.TriggerManager.OnOverloadTrigger((IPlayable)source, owed);
					}),
					DiscoverOffers((g, c) => GenerationPool(g, c).Where(card => card.Type == CardType.MINION
						&& card[GameTag.BATTLECRY] > 0 && (card.Class == CardClass.SHAMAN || card.Class == CardClass.PALADIN))),
					new CustomTask((g, c, source, target, stack) =>
					{
						if (stack.Playables.FirstOrDefault() is IPlayable picked)
							Generic.AddHandPhase(c, c.SetasideZone.Remove(picked));
					}))
			}));
			// [ULDA_Finley_HP3] Power Up! (2) — Give a minion Divine Shield & Windfury.
			cards.Add("ULDA_Finley_HP3", new CardDef(TargetMinion, new Power
			{
				PowerTask = ComplexTask.Create(ComplexTask.DivineShield(EntityType.TARGET), ComplexTask.WindFury(EntityType.TARGET))
			}));

			// [ULDA_502] Finley's Pith Helmet (2) — Give all friendly minions +2 Health. Shuffle this card into your deck. (ULDA_502e
			// "Desert Explorer"; a new card of it goes into the deck)
			cards.Add("ULDA_502", new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					GiveAll(g, s, TombsMinions(c), "ULDA_502e");
					if (!c.DeckZone.IsFull)
						Generic.ShuffleIntoDeck(c, s, Entity.FromCard(c, ((IPlayable)s).Card, new EntityData { [GameTag.CREATOR] = s.Id }));
				})
			}));
			cards.Add("ULDA_502e", new CardDef(new Power { Enchant = new Enchant(Effects.Health_N(2)) }));
			// [ULDA_501] Maxwell, Mighty Steed (3, 3/5) — Rush. Reborn. Has +2 Attack for each other minion on the battlefield. (both sides')
			cards.Add("ULDA_501", new CardDef(new Power
			{
				Aura = new AdaptiveEffect(GameTag.ATK, EffectOperator.ADD, p =>
					p.Zone?.Type != Zone.PLAY ? 0 : 2 * (p.Controller.BoardZone.CountInteractable(m => m != p) + p.Controller.Opponent.BoardZone.CountInteractable()))
			}));
			// [ULDA_505] Truesilver Lance (3, 5/1) — Lifesteal. After you Overload, gain +2 Durability. (ULDA_505e "Mighty!")
			cards.Add("ULDA_505", new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.OVERLOAD)
				{
					TriggerSource = TriggerSource.FRIENDLY,
					FastExecution = true, // (the Overload is raised inside the card's own resolution)
					SingleTask = new CustomTask((g, c, s, t, stack) =>
					{
						if (s is Weapon lance && c.Hero.Weapon == lance) Give(g, s, lance, "ULDA_505e");
					})
				}
			}));
			cards.Add("ULDA_505e", new CardDef(new Power { Enchant = new Enchant(new Effect(GameTag.DURABILITY, EffectOperator.ADD, 2)) }));
			// [ULDA_015] Jr. Scout (3, 4/4) — Charge. Windfury. At the end of your turn, deal 4 damage to a random enemy minion.
			// [ULDA_020] Sr. Scout (3, 6/6) — … deal 6 damage …
			foreach ((string id, int damage) in new[] { ("ULDA_015", 4), ("ULDA_020", 6) })
				cards.Add(id, new CardDef(new Power
				{
					Trigger = new Trigger(TriggerType.TURN_END) { SingleTask = ComplexTask.DamageRandomTargets(1, EntityType.OP_MINIONS, damage) }
				}));
			// [ULDA_507] Karl the Lost (5, 6/6) — Battlecry: Summon six 1/1 Silver Hand Recruits and give all friendly minions Taunt
			// and Divine Shield. (As many Recruits as fit; the card data has no enchantment for the keywords.)
			cards.Add("ULDA_507", new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					for (int i = 0; i < 6 && !c.BoardZone.IsFull; i++) TombsSummon(g, c, "CS2_101t", s);
					foreach (Minion m in TombsMinions(c))
					{
						Effects.TauntEff.ApplyTo(m);
						new Effect(GameTag.DIVINE_SHIELD, EffectOperator.SET, 1).ApplyTo(m);
					}
				})
			}));
			// [ULDA_010] Scales of Justice (4) — Transform all minions into 1/1 Murlocs. Fill your hand with random Murlocs that cost
			// (0). (The 1/1 Murloc Scout EX1_506a; the client's generic "Costs (0)" GBL_009e.)
			cards.Add("ULDA_010", new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					Card scout = Cards.FromId("EX1_506a");
					foreach (Minion m in TombsAllMinions(c)) Generic.ChangeEntityBlock(m.Controller, m, scout, true);
					while (!c.HandZone.IsFull)
					{
						if (!(RandomCard(g, x => x.Type == CardType.MINION && x.IsRace(Race.MURLOC)) is Card murloc)) break;
						if (!(TombsAddToHand(c, murloc, s) is IPlayable got)) break;
						Give(g, s, got, "GBL_009e");
					}
				})
			}));

			// =============================================================================================== Elise Starseeker (Druid, Priest)

			// [ULDA_Elise_HP1] Elise's Might (2) — Choose One - +2 Attack this turn; or Gain 2 Armor. (The options are its two cards:
			// ULDA_Elise_HP1a "Defensive Posture: +2 Armor." and ULDA_Elise_HP1b "Offensive Posture: +2 Attack.")
			cards.Add("ULDA_Elise_HP1", new CardDef(new Power()));
			cards.Add("ULDA_Elise_HP1a", new CardDef(new Power { PowerTask = new ArmorTask(2) }));
			cards.Add("ULDA_Elise_HP1b", new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) => Effects.Attack_N(2).ApplyTo(c.Hero, true))
			}));
			// [ULDA_Elise_HP2] Druidic Teaching (2) — Restore #2 Health, then draw a card if the target is at full Health.
			cards.Add("ULDA_Elise_HP2", new CardDef(TargetAny, new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					if (!(t is ICharacter target)) return;
					target.TakeHeal((IPlayable)s, 2);
					if (target.Damage == 0 && !target.IsDead) Generic.Draw(c);
				})
			}));
			// [ULDA_Elise_HP3] Starseeker — Passive. After you cast 2 spells in a turn, add a 'Moonfire' to your hand. (After every
			// second spell of a turn: its TAG_SCRIPT_DATA_NUM_1 counts the turn's spells.)
			cards.Add("ULDA_Elise_HP3", TombsPassive(new Power
			{
				Trigger = new MultiTrigger(
					new Trigger(TriggerType.AFTER_CAST)
					{
						TriggerSource = TriggerSource.FRIENDLY,
						SingleTask = new CustomTask((g, c, s, t, stack) =>
						{
							int cast = s[GameTag.TAG_SCRIPT_DATA_NUM_1] + 1;
							s[GameTag.TAG_SCRIPT_DATA_NUM_1] = cast;
							if (cast % 2 == 0) TombsAddToHand(c, Cards.FromId("CS2_008"), s);
						})
					},
					new Trigger(TriggerType.TURN_START)
					{
						EitherTurn = true,
						SingleTask = new CustomTask((g, c, s, t, stack) =>
						{
							if (s[GameTag.TAG_SCRIPT_DATA_NUM_1] != 0) s[GameTag.TAG_SCRIPT_DATA_NUM_1] = 0;
						})
					})
			}));

			// [ULDA_303] Starseeker's Tools (2) — Discover a minion and a spell. They cost (2) less. (Of her classes and neutral;
			// the minion first, then the spell; ULDA_303e "Planned")
			var planned = new CustomTask((g, c, source, target, stack) =>
			{
				if (stack.Playables.FirstOrDefault() is IPlayable picked)
				{
					Give(g, source, picked, "ULDA_303e");
					Generic.AddHandPhase(c, c.SetasideZone.Remove(picked));
				}
			});
			cards.Add("ULDA_303", new CardDef(new Power
			{
				PowerTask = new DecisionSpellTask("tombs/ULDA_303/v1",
					DiscoverOffers((_, c) => TombsHeroClassPool(c).Where(card => card.Type == CardType.MINION)),
					planned,
					DiscoverOffers((_, c) => TombsHeroClassPool(c).Where(card => card.Type == CardType.SPELL)),
					planned)
			}));
			cards.Add("ULDA_303e", new CardDef(new Power { Enchant = new Enchant(Effects.ReduceCost(2)) }));
			// [ULDA_305] Elise's Machete (3, 3/3) — After your hero attacks, summon two 2/2 Treants. Give them Rush. (ULD_137t)
			cards.Add("ULDA_305", new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.AFTER_ATTACK)
				{
					TriggerSource = TriggerSource.HERO,
					SingleTask = new CustomTask((g, c, s, t, stack) =>
					{
						for (int i = 0; i < 2; i++)
							if (TombsSummon(g, c, "ULD_137t", s) is Minion treant) Effects.Rush.ApplyTo(treant);
					})
				}
			}));
			// [ULDA_003] Addarah (3, 3/6) — Battlecry: Shuffle all enemy minions into your deck.
			cards.Add("ULDA_003", new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					foreach (Minion m in TombsMinions(c.Opponent)) MoveToDeck(c, s, m);
				})
			}));
			// [ULDA_017] Jr. Navigator (3, 1/5) / [ULDA_022] Sr. Navigator (3, 2/10) — Whenever you target this minion with a spell,
			// add 2 copies of the spell to your hand.
			foreach (string id in new[] { "ULDA_017", "ULDA_022" })
				cards.Add(id, new CardDef(new Power
				{
					Trigger = new Trigger(TriggerType.CAST_SPELL)
					{
						TriggerSource = TriggerSource.FRIENDLY_SPELL_CASTED_ON_THE_OWNER,
						SingleTask = new CustomTask((g, c, s, t, stack) =>
						{
							if (!(t is Spell spell)) return;
							for (int i = 0; i < 2; i++) TombsAddToHand(c, spell.Card, s);
						})
					}
				}));
			// [ULDA_302] Academic Research (0) — Start of Game: Draw this. Gain @ Mana Crystals. (Upgrades each time a friendly
			// minion dies). (The @ is its TAG_SCRIPT_DATA_NUM_1, 1 in its data, counted up while it is in hand. The adventure draws it
			// at the start of the game: StartOfGameRules.)
			cards.Add("ULDA_302", new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) => new ManaCrystalFullTask(TombsNumber(s)).Process(g, c, s, null)),
				Trigger = new Trigger(TriggerType.DEATH)
				{
					TriggerActivation = TriggerActivation.HAND,
					TriggerSource = TriggerSource.MINIONS,
					SingleTask = new CustomTask((g, c, s, t, stack) => s[GameTag.TAG_SCRIPT_DATA_NUM_1] = TombsNumber(s) + 1)
				}
			}));
			// [ULDA_304] Staff of Renewal (7) — Resurrect 7 friendly minions with the highest Cost. Give them Taunt. (As many as fit.)
			cards.Add("ULDA_304", new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					var dead = DiedThisGame(c).Where(p => p is Minion).OrderByDescending(p => p.Card.Cost).Take(7).ToList();
					foreach (IPlayable minion in dead)
					{
						if (c.BoardZone.IsFull) break;
						var back = (Minion)NewFromGraveyard(c, minion);
						Generic.SummonBlock.Invoke(g, back, -1, s);
						if (back.Zone?.Type == Zone.PLAY) Effects.TauntEff.ApplyTo(back);
					}
				})
			}));

			// =============================================================================================== Brann Bronzebeard (Hunter, Warrior)

			// [ULDA_Brann_HP1] Spread Shot (2) — Deal $1 damage, then deal $1 damage to the enemy hero.
			cards.Add("ULDA_Brann_HP1", new CardDef(TargetAny, new Power
			{
				PowerTask = ComplexTask.Create(new DamageTask(1, EntityType.TARGET), new DamageTask(1, EntityType.OP_HERO))
			}));
			// [ULDA_Brann_HP2] Well Equipped (2) — Equip a random weapon and set its Durability to 1. (any collectible weapon)
			cards.Add("ULDA_Brann_HP2", new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					if (!(RandomCard(g, x => x.Type == CardType.WEAPON) is Card weapon)) return;
					new WeaponTask(weapon.Id).Process(g, c, s, null);
					if (c.Hero.Weapon != null) c.Hero.Weapon.Durability = 1;
				})
			}));
			// [ULDA_Brann_HP3] Dino Tracking — Passive. At the start of your turn, Discover which card you draw. (The turn's draw is
			// a Discover among cards of the deck — the engine's draw rule runs this task in its place: DrawReplacementRules.)
			cards.Add("ULDA_Brann_HP3", TombsPassive(new Power
			{
				PowerTask = StateTaskList.Suspendable("completion/tombs/ULDA_Brann_HP3/v1",
					new DiscoverThenContinueTask(DiscoverEntitySource.Deck, DiscoverEntityAction.Draw, RejectedOfferAction.Keep))
			}));

			// [ULDA_401] Ol' Faithful (3, 4/2) — After your hero attacks, deal 1 damage to all enemies.
			cards.Add("ULDA_401", new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.AFTER_ATTACK) { TriggerSource = TriggerSource.HERO, SingleTask = new DamageTask(1, EntityType.ENEMIES) }
			}));
			// [ULDA_402] Brann's Saddle (2) — Give a friendly Beast +3/+3 and "Deathrattle: Give Brann's Saddle to another friendly Beast."
			cards.Add("ULDA_402", new CardDef(TombsFriendlyOfRace(Race.BEAST), new Power { PowerTask = new AddEnchantmentTask("ULDA_402e", EntityType.TARGET) }));
			// [ULDA_402e] Saddled Up! — +3/+3. Deathrattle: Give Brann's Saddle to another friendly Beast. (a random one, with the same enchantment)
			cards.Add("ULDA_402e", new CardDef(new Power
			{
				Enchant = new Enchant(Effects.AttackHealth_N(3)),
				DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
				{
					if (!(TombsBearer(s) is Minion rider)) return;
					var beasts = TombsMinions(rider.Controller).Where(m => m != rider && m.IsRace(Race.BEAST)).ToList();
					if (TombsPick(g, beasts) is Minion next) Give(g, rider, next, "ULDA_402e");
				})
			}));
			// [ULDA_404] Titan-Forged Grapnel (3) — Destroy 2 random enemy minions. Gain Armor equal to their combined attack.
			cards.Add("ULDA_404", new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					var doomed = PickMinions(g, TombsMinions(c.Opponent), 2);
					int attack = doomed.Sum(m => Math.Max(0, m.AttackDamage));
					foreach (Minion m in doomed) TombsDestroy(m, s);
					if (attack > 0) new ArmorTask(attack).Process(g, c, s, null);
				})
			}));
			// [ULDA_018] Jr. Excavator (4, 2/5) — Battlecry: Draw 3 cards. Any minions you draw cost (2) less. (ULDA_018e "Excavated")
			// [ULDA_023] Sr. Excavator (4, 3/6) — … cost (5) less. (ULDA_023e "Very Excavated")
			cards.Add("ULDA_018", new CardDef(new Power { PowerTask = new CustomTask((g, c, s, t, stack) => TombsHeroExcavate(g, c, s, 3, "ULDA_018e")) }));
			cards.Add("ULDA_023", new CardDef(new Power { PowerTask = new CustomTask((g, c, s, t, stack) => TombsHeroExcavate(g, c, s, 3, "ULDA_023e")) }));
			cards.Add("ULDA_018e", new CardDef(new Power { Enchant = new Enchant(Effects.ReduceCost(2)) }));
			cards.Add("ULDA_023e", new CardDef(new Power { Enchant = new Enchant(Effects.ReduceCost(5)) }));
			// [ULDA_002] Flo Slatebrand (2, 4/4) — Battlecry and Deathrattle: Add a random Treasure to your hand.
			ISimpleTask flo = new CustomTask((g, c, s, t, stack) => TombsAddToHand(c, TombsRandomTreasure(g, s), s));
			cards.Add("ULDA_002", new CardDef(new Power { PowerTask = flo, DeathrattleTask = flo }));
			// [ULDA_405] Brann's Epic Egg (6, 0/5) — After this takes damage, summon King Krush. (EX1_543, next to it; each time)
			cards.Add("ULDA_405", new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.TAKE_DAMAGE)
				{
					TriggerSource = TriggerSource.SELF,
					SingleTask = new CustomTask((g, c, s, t, stack) =>
					{
						if (s is Minion egg) TombsSummon(g, c, "EX1_543", s, egg.Zone?.Type == Zone.PLAY ? egg.ZonePosition + 1 : -1);
					})
				}
			}));
		}
	}
}
