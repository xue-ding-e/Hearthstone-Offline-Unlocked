// SPDX-License-Identifier: AGPL-3.0-only
// Tombs of Terror: bosses ULDA_BOSS_55..79 (Tekahn 67 is in TombsPlagueLords.cs) and the cards only they use. Written for SoloStone
// from the cards' own text and data and the public wiki (hearthstone.wiki.gg); see TombsCommon.cs.
// Not scripted: Jythiros of Questions (ULDA_BOSS_58p Riddle of the Sphinx) — the player's guess during the boss's turn needs a
// choice the opponent answers while the other side plays, which the match flow has no place for yet; without a working Hero Power
// the run never meets him.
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
		/// <summary>A character that took lethal damage or is otherwise dying.</summary>
		private static bool TombsB3Dying(ICharacter ch) => ch == null || ch.IsDead || ch.ToBeDestroyed || ch.Health <= 0;

		private const int MiragePair = 56208;

		/// <summary>Retires the private pair and removes the remaining twin, or the copy if both are held.</summary>
		private static void TombsB3MirageEnds(IPlayable power)
		{
			var pair = PayloadRules.Entries(power, MiragePair).SingleOrDefault();
			if (pair == null) return;
			PayloadRules.Remove(pair);
			power.Game.IdEntityDic.TryGetValue(pair[PayloadRules.Link], out IPlayable original);
			power.Game.IdEntityDic.TryGetValue(pair[PayloadRules.Recipient], out IPlayable copy);
			bool originalHeld = original?.Zone?.Type == Zone.HAND, copyHeld = copy?.Zone?.Type == Zone.HAND;
			if (copyHeld) copy.Controller.SetasideZone.Add(copy.Controller.HandZone.Remove(copy));
			else if (originalHeld) original.Controller.SetasideZone.Add(original.Controller.HandZone.Remove(original));
		}

		private static void TombsBossPowers3(IDictionary<string, CardDef> cards)
		{
			// ---------------------------------------------------------------- 55 Water-Toting Murlocs
			// [ULDA_BOSS_55p] Fish Food (1) — Restore #2 Health to all Murlocs. (either side's)
			cards.Add("ULDA_BOSS_55p", new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					foreach (Minion m in TombsAllMinions(c).Where(m => m.IsRace(Race.MURLOC)).ToList()) m.TakeHeal((IPlayable)s, 2);
				})
			}));

			// ---------------------------------------------------------------- 56 Sand Puffer Frog
			// [ULDA_BOSS_56p] Sandy Surprise — Passive. After you play a 1-Cost minion, give it Stealth. (The card's Cost;
			// ULDA_BOSS_56e "Shrouded in Sand")
			cards.Add("ULDA_BOSS_56p", TombsPassive(new Power
			{
				Trigger = new Trigger(TriggerType.AFTER_PLAY_MINION)
				{
					TriggerSource = TriggerSource.FRIENDLY,
					Condition = new SelfCondition(p => p is Minion && p.Card.Cost == 1),
					SingleTask = new CustomTask((g, c, s, t, stack) =>
					{
						if (t is Minion m && m.Zone?.Type == Zone.PLAY) Give(g, s, m, "ULDA_BOSS_56e");
					})
				}
			}));
			cards.Add("ULDA_BOSS_56e", new CardDef(new Power { Enchant = new Enchant(Effects.StealthEff) }));

			// ---------------------------------------------------------------- 57 Winged Guardian
			// [ULDA_BOSS_57p] Titan's Beast (2) / [57px] (0) — Set a minion's Attack and Health to 3. (ULDA_BOSS_57e "Titanic Fortitude")
			foreach (string id in new[] { "ULDA_BOSS_57p", "ULDA_BOSS_57px" })
				cards.Add(id, new CardDef(TargetMinion, new Power { PowerTask = new AddEnchantmentTask("ULDA_BOSS_57e", EntityType.TARGET) }));
			cards.Add("ULDA_BOSS_57e", new CardDef(new Power { Enchant = new Enchant(Effects.SetAttackHealth(3)) }));

			// ---------------------------------------------------------------- 59 Dire Bat
			// [ULDA_BOSS_59p] Food Chain (2) / [59px] (1) — Deal 2 damage to a minion. If it dies, restore 5 Health to your Hero.
			foreach (string id in new[] { "ULDA_BOSS_59p", "ULDA_BOSS_59px" })
				cards.Add(id, new CardDef(TargetMinion, new Power
				{
					PowerTask = new CustomTask((g, c, s, t, stack) =>
					{
						if (!(t is Minion m)) return;
						Generic.DamageCharFunc((IPlayable)s, m, 2, false);
						if (TombsB3Dying(m)) c.Hero.TakeHeal((IPlayable)s, 5);
					})
				}));

			// ---------------------------------------------------------------- 60 Zaraam
			// [ULDA_BOSS_60p] Forbidden Power (4) / [60px] (2) — Deal $@ damage to a random enemy (upgrades whenever a friendly minion
			// dies). (The @ is its TAG_SCRIPT_DATA_NUM_1, 1 in its data, +1 for each friendly minion that dies.)
			foreach (string id in new[] { "ULDA_BOSS_60p", "ULDA_BOSS_60px" })
				cards.Add(id, new CardDef(new Power
				{
					PowerTask = new CustomTask((g, c, s, t, stack) =>
					{
						var enemies = TombsMinions(c.Opponent).Cast<ICharacter>().ToList();
						if (!c.Opponent.Hero.IsDead) enemies.Add(c.Opponent.Hero);
						if (TombsPick(g, enemies) is ICharacter victim) Generic.DamageCharFunc((IPlayable)s, victim, TombsNumber(s), false);
					}),
					Trigger = new Trigger(TriggerType.DEATH)
					{
						TriggerSource = TriggerSource.MINIONS,
						SingleTask = new CustomTask((g, c, s, t, stack) => s[GameTag.TAG_SCRIPT_DATA_NUM_1] = TombsNumber(s) + 1)
					}
				}));

			// ---------------------------------------------------------------- 61 Kyriss
			// [ULDA_BOSS_61p] Chain Lightning (4) / [61px] (2) — Deal $1 damage to a minion. Jumps to an adjacent minion until one dies.
			// (After each hit that kills nothing the lightning goes on to a random minion next to the one just hit; with no neighbour
			// it ends.)
			foreach (string id in new[] { "ULDA_BOSS_61p", "ULDA_BOSS_61px" })
				cards.Add(id, new CardDef(TargetMinion, new Power
				{
					PowerTask = new CustomTask((g, c, s, t, stack) =>
					{
						Minion current = t as Minion;
						for (int jumps = 0; jumps < 60 && current != null && current.Zone?.Type == Zone.PLAY; jumps++)
						{
							Generic.DamageCharFunc((IPlayable)s, current, 1, false);
							if (TombsB3Dying(current)) return;
							current = TombsPick(g, current.GetAdjacentMinions().Where(m => !TombsB3Dying(m)).ToList());
						}
					})
				}));

			// ---------------------------------------------------------------- 62 A Beautiful Oasis
			// [ULDA_BOSS_62p] Mirage (0) — Give your opponent an illusion card. If played, they discard a random card. Wiki (A Beautiful
			// Oasis, Notes): "Mirage creates a copy of a random card in the player's hand ("illusion"). This effect lasts until the end
			// of the player's turn. If the player does not play any of the two copies of the illusion, a corrupted card will back to
			// its usual form and none of the player's cards will be discarded. The illusion can discard its second copy. Only one
			// random copy of the illusion discards a card. The other copy can be played as a normal card; however, it will cause the
			// second illusion to disappear at the end of the turn." The power keeps both IDs and the cursed ID in a private payload.
			cards.Add("ULDA_BOSS_62p", new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					if (!(s is IPlayable power)) return;
					Controller victim = c.Opponent;
					TombsB3MirageEnds(power);
					if (victim.HandZone.IsFull || !(TombsPick(g, victim.HandZone.GetAll().ToList()) is IPlayable original)) return;
					IPlayable copy = Generic.Copy(victim, power, original, Zone.HAND);
					if (copy?.Zone?.Type != Zone.HAND) return;
					g.OnRandomHappened(true);
					var pair = PayloadRules.StoreCard(power, MiragePair, Cards.FromId("GAME_005"), 0);
					pair.NativeTags[PayloadRules.Link] = original.Id;
					pair.NativeTags[PayloadRules.Recipient] = copy.Id;
					pair.NativeTags[PayloadRules.Value] = g.Random.Next(2) == 0 ? original.Id : copy.Id;
				}),
				Trigger = new MultiTrigger(
					new Trigger(TriggerType.PLAY_CARD)
					{
						TriggerSource = TriggerSource.ENEMY,
						Condition = new SelfCondition(p => p.Controller.Opponent.Hero?.HeroPower is HeroPower mirage
							&& PayloadRules.Entries(mirage, MiragePair).Any(pair => pair[PayloadRules.Value] == p.Id)),
						SingleTask = new CustomTask((g, c, s, t, stack) =>
						{
							if (!(t is IPlayable played)) return;
							var pair = PayloadRules.Entries(s, MiragePair).SingleOrDefault();
							if (pair == null || pair[PayloadRules.Value] != played.Id) return;
							pair.NativeTags.Remove(PayloadRules.Value);
							if (TombsPick(g, played.Controller.HandZone.GetAll().ToList()) is IPlayable lost)
								Generic.DiscardBlock.Invoke(played.Controller, lost);
						})
					},
					new Trigger(TriggerType.TURN_END)
					{
						EitherTurn = true,
						SingleTask = new CustomTask((g, c, s, t, stack) =>
						{
							if (g.CurrentPlayer != c && s is IPlayable power) TombsB3MirageEnds(power);
						})
					})
			}));

			// ---------------------------------------------------------------- 63 Vessina
			// [ULDA_BOSS_63p] Plaguebringer — Passive. Your spells Overload (1) but cost (2) less. (The Overload is owed when the spell
			// has been cast, on top of the spell's own.)
			cards.Add("ULDA_BOSS_63p", TombsPassive(new Power
			{
				Aura = new Aura(AuraType.HAND, Effects.ReduceCost(2)) { Condition = SelfCondition.IsSpell },
				Trigger = new Trigger(TriggerType.AFTER_CAST)
				{
					TriggerSource = TriggerSource.FRIENDLY,
					SingleTask = new CustomTask((g, c, s, t, stack) =>
					{
						int owed = AddOverload(c, 1);
						if (owed > 0 && t is IPlayable spell) g.TriggerManager.OnOverloadTrigger(spell, owed);
					})
				}
			}));

			// ---------------------------------------------------------------- 65 Thrud
			// [ULDA_BOSS_65p] Ogre-Sized Thief (3) / [65px] (1) — Steal a card from your opponent's deck and put it into your hand.
			// (A random card; the same card changes side.)
			foreach (string id in new[] { "ULDA_BOSS_65p", "ULDA_BOSS_65px" })
				cards.Add(id, new CardDef(TombsHandNotFull, new Power
				{
					PowerTask = new CustomTask((g, c, s, t, stack) =>
					{
						if (c.HandZone.IsFull || !(TombsPick(g, c.Opponent.DeckZone.GetAll().ToList()) is IPlayable card)) return;
						Generic.AddHandPhase.Invoke(c, GiveTo(card, c));
					})
				}));

			// ---------------------------------------------------------------- 66 Siamat
			// [ULDA_BOSS_66p] Masterful Djinn (2) — Summon a 1/4 servant with Taunt, Rush, Windfury, or Divine Shield (at random).
			// [ULDA_BOSS_66px] Lord of the South Wind (2) — Summon a 1/4 servant. Give it Taunt, Windfury, Rush and Divine Shield.
			// (Servant of Siamat ULDA_026; the card data has no enchantment for the keywords: they go on the new minion itself.)
			var servantBoons = new Action<Minion>[]
			{
				m => Effects.TauntEff.ApplyTo(m),
				m => Effects.Rush.ApplyTo(m),
				m => Effects.Windfury.ApplyTo(m),
				m => new Effect(GameTag.DIVINE_SHIELD, EffectOperator.SET, 1).ApplyTo(m),
			};
			cards.Add("ULDA_BOSS_66p", new CardDef(TombsMinionSlot, new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					if (!(TombsSummon(g, c, "ULDA_026", s) is Minion servant)) return;
					g.OnRandomHappened(true);
					servantBoons[g.Random.Next(servantBoons.Length)](servant);
				})
			}));
			cards.Add("ULDA_BOSS_66px", new CardDef(TombsMinionSlot, new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					if (!(TombsSummon(g, c, "ULDA_026", s) is Minion servant)) return;
					foreach (Action<Minion> boon in servantBoons) boon(servant);
				})
			}));
			// [ULDA_026] Servant of Siamat (2, 1/4) — no text of its own.
			cards.Add("ULDA_026", new CardDef(new Power()));

			// ---------------------------------------------------------------- 68 Weaponized Wasp
			// [ULDA_BOSS_68p] "Upgraded" Fauna (2) — Deal 1 damage to an enemy minion for each Beast you control. (one hit of that much)
			cards.Add("ULDA_BOSS_68p", new CardDef(TombsEnemyMinion, new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					int beasts = TombsMinions(c).Count(m => m.IsRace(Race.BEAST));
					if (beasts > 0 && t is Minion m) Generic.DamageCharFunc((IPlayable)s, m, beasts, false);
				})
			}));

			// ---------------------------------------------------------------- 69 Isiset
			// [ULDA_BOSS_69p] Mistress of Magic — Passive. Whenever a player casts their first spell, add a copy to their hand. (Their
			// first spell of each turn: the Hero Power remembers who has cast one this turn — TAG_SCRIPT_DATA_NUM_1 its owner,
			// NUM_2 the opponent — and forgets at each turn start.)
			cards.Add("ULDA_BOSS_69p", TombsPassive(new Power
			{
				Trigger = new MultiTrigger(
					new Trigger(TriggerType.CAST_SPELL)
					{
						TriggerSource = TriggerSource.ALL,
						SingleTask = new CustomTask((g, c, s, t, stack) =>
						{
							if (!(t is Spell spell)) return;
							GameTag seen = spell.Controller == c ? GameTag.TAG_SCRIPT_DATA_NUM_1 : GameTag.TAG_SCRIPT_DATA_NUM_2;
							if (s[seen] != 0) return;
							s[seen] = 1;
							TombsAddToHand(spell.Controller, spell.Card, s);
						})
					},
					new Trigger(TriggerType.TURN_START)
					{
						EitherTurn = true,
						SingleTask = new CustomTask((g, c, s, t, stack) =>
						{
							if (s[GameTag.TAG_SCRIPT_DATA_NUM_1] != 0) s[GameTag.TAG_SCRIPT_DATA_NUM_1] = 0;
							if (s[GameTag.TAG_SCRIPT_DATA_NUM_2] != 0) s[GameTag.TAG_SCRIPT_DATA_NUM_2] = 0;
						})
					})
			}));

			// ---------------------------------------------------------------- 70 Rajh
			// [ULDA_BOSS_70p] Lord of the Sun (1) / [70px] (0) — Gain Spell Damage +3 this turn. (ULDA_BOSS_70e "Sunshine" on the player)
			foreach (string id in new[] { "ULDA_BOSS_70p", "ULDA_BOSS_70px" })
				cards.Add(id, new CardDef(new Power { PowerTask = new AddEnchantmentTask("ULDA_BOSS_70e", EntityType.CONTROLLER) }));
			cards.Add("ULDA_BOSS_70e", new CardDef(new Power
			{
				Aura = new Aura(AuraType.CONTROLLER, new Effect(GameTag.SPELLPOWER, EffectOperator.ADD, 3)) { RemoveTrigger = (TriggerType.TURN_END, null) }
			}));

			// ---------------------------------------------------------------- 71 Ammunae
			// [ULDA_BOSS_71p] Lord of Life (2) / [71px] (1) — Restore a minion's Health to full.
			foreach (string id in new[] { "ULDA_BOSS_71p", "ULDA_BOSS_71px" })
				cards.Add(id, new CardDef(TargetMinion, new Power { PowerTask = new HealFullTask(EntityType.TARGET) }));

			// ---------------------------------------------------------------- 72 Setesh
			// [ULDA_BOSS_72p] Lord of Destruction (0) — Curse a random enemy minion to damage its owner each turn. Wiki (Setesh (boss),
			// Notes): it "puts the enchantment "Cursed!" on a minion, defined as "Deal 2 damage to your hero at the end of your turn".
			// This can be stacked more than once on the same minion."
			cards.Add("ULDA_BOSS_72p", new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					if (TombsPick(g, TombsMinions(c.Opponent)) is Minion victim) Give(g, s, victim, "ULDA_BOSS_72e");
				})
			}));
			// [ULDA_BOSS_72e] Cursed! — Deal 2 damage to your hero at the end of your turn. [ULDA_BOSS_72ex]: 4 (the Heroic curse).
			// ("Your": the cursed minion's owner.)
			foreach ((string id, int damage) in new[] { ("ULDA_BOSS_72e", 2), ("ULDA_BOSS_72ex", 4) })
				cards.Add(id, new CardDef(new Power
				{
					Trigger = new Trigger(TriggerType.TURN_END)
					{
						EitherTurn = true,
						SingleTask = new CustomTask((g, c, s, t, stack) =>
						{
							if (s is Enchantment e && e.Target is Minion m && m.Zone?.Type == Zone.PLAY && g.CurrentPlayer == m.Controller)
								Generic.DamageCharFunc(m, m.Controller.Hero, damage, false);
						})
					}
				}));

			// ---------------------------------------------------------------- 73 General Husam
			// [ULDA_BOSS_73p] Shockwave — Passive. All your minions have Rush. (ULDA_BOSS_73e "Sonic Boom" on each)
			cards.Add("ULDA_BOSS_73p", new CardDef(new Power { Aura = new Aura(AuraType.BOARD, "ULDA_BOSS_73e") }));
			cards.Add("ULDA_BOSS_73e", new CardDef(new Power { Enchant = new Enchant(Effects.Rush) }));

			// ---------------------------------------------------------------- 74 High Prophet Barim
			// [ULDA_BOSS_74p] Burst of Light (3) / [74px] (1) — Lifesteal. Deal $1 damage to all enemy minions. (Lifesteal is the Hero
			// Power's own keyword: the engine's Lifesteal rule heals for the damage dealt.)
			foreach (string id in new[] { "ULDA_BOSS_74p", "ULDA_BOSS_74px" })
				cards.Add(id, new CardDef(new Power { PowerTask = new DamageTask(1, EntityType.OP_MINIONS) }));

			// ---------------------------------------------------------------- 75 Avozu
			// [ULDA_BOSS_75p] Hunt the Weak (2) — Deal $@ damage to a minion and gain 1 bonus damage. If it dies, lose all bonus damage.
			// [ULDA_BOSS_75px] (1) — … gain 2 bonus damage. (The @ is its TAG_SCRIPT_DATA_NUM_1: 1, Heroic 2, in the card data — the
			// damage without a bonus.)
			foreach ((string id, int bonus) in new[] { ("ULDA_BOSS_75p", 1), ("ULDA_BOSS_75px", 2) })
				cards.Add(id, new CardDef(TargetMinion, new Power
				{
					PowerTask = new CustomTask((g, c, s, t, stack) =>
					{
						if (!(t is Minion m) || !(s is IPlayable power)) return;
						int damage = TombsNumber(power);
						Generic.DamageCharFunc(power, m, damage, false);
						power[GameTag.TAG_SCRIPT_DATA_NUM_1] = TombsB3Dying(m) ? Math.Max(1, power.Card[GameTag.TAG_SCRIPT_DATA_NUM_1]) : damage + bonus;
					})
				}));

			// ---------------------------------------------------------------- 76 Tarkus
			// [ULDA_BOSS_76p] Noble Champion (4) / [76px] (1) — Deal damage to a random enemy minion equal to its Attack.
			foreach (string id in new[] { "ULDA_BOSS_76p", "ULDA_BOSS_76px" })
				cards.Add(id, new CardDef(new Power
				{
					PowerTask = new CustomTask((g, c, s, t, stack) =>
					{
						if (TombsPick(g, TombsMinions(c.Opponent)) is Minion victim && victim.AttackDamage > 0)
							Generic.DamageCharFunc((IPlayable)s, victim, victim.AttackDamage, false);
					})
				}));

			// ---------------------------------------------------------------- 77 Gorebite
			// [ULDA_BOSS_77p] Snapping Jaw (2) / [77px] (0) — Double your hero's attack this turn. (ULDA_BOSS_77e "Strong Jaw": as much
			// Attack again as the hero has now, its weapon included, until the turn ends.)
			foreach (string id in new[] { "ULDA_BOSS_77p", "ULDA_BOSS_77px" })
				cards.Add(id, new CardDef(new Power
				{
					PowerTask = new CustomTask((g, c, s, t, stack) =>
					{
						int attack = c.Hero.AttackDamage;
						if (attack > 0) Give(g, s, c.Hero, "ULDA_BOSS_77e", attack);
					})
				}));
			cards.Add("ULDA_BOSS_77e", new CardDef(new Power { Enchant = new Enchant(Effects.Attack_N(0)) { UseScriptTag = true, IsOneTurnEffect = true } }));

			// ---------------------------------------------------------------- 78 Octosari
			// [ULDA_BOSS_78p] Massive Tentacles (0) — If there are 8 or more minions on the battlefield, destroy them all. (both sides together)
			cards.Add("ULDA_BOSS_78p", new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					var all = TombsAllMinions(c);
					if (all.Count < 8) return;
					foreach (Minion m in all) TombsDestroy(m, s);
				})
			}));

			// ---------------------------------------------------------------- 79 Armadillobot
			// [ULDA_BOSS_79p] Mech "Pilot" (1) — Give a Mech +2 Attack this turn and force it to attack a random enemy minion.
			// (ULDA_BOSS_79e "Auto Piloted"; "enemy": of the Mech's owner. Without an enemy minion it only gets the Attack.)
			cards.Add("ULDA_BOSS_79p", new CardDef(new Dictionary<PlayReq, int>
				{ { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_TARGET_WITH_RACE, (int)Race.MECHANICAL } }, new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					if (!(t is Minion mech) || mech.Zone?.Type != Zone.PLAY) return;
					Give(g, s, mech, "ULDA_BOSS_79e");
					if (TombsPick(g, TombsMinions(mech.Controller.Opponent)) is Minion victim) EffectAttack(g, mech, victim);
				})
			}));
			cards.Add("ULDA_BOSS_79e", OneTurn(Effects.Attack_N(2)));
		}
	}
}
