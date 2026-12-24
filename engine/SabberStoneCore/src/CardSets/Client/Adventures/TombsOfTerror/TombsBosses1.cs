// SPDX-License-Identifier: AGPL-3.0-only
// Tombs of Terror: bosses ULDA_BOSS_01..27 and the cards only they use. Written for SoloStone from the cards' own text and data and the public
// wiki (hearthstone.wiki.gg); see TombsCommon.cs.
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
		private static void TombsBossPowers1(IDictionary<string, CardDef> cards)
		{
			// ---------------------------------------------------------------- 01 Waste Wanderer Cardish
			// [ULDA_BOSS_01p] Boom Bullets (2) — Summon a 0/2 Goblin Bomb. Give all other Goblin Bombs +1 Attack. [01px]: +2 Attack.
			// (ULDA_BOSS_01e / 01ex "Power of the Boom". "All other": every Goblin Bomb in play but the new one, on either side.)
			foreach ((string id, string buff) in new[] { ("ULDA_BOSS_01p", "ULDA_BOSS_01e"), ("ULDA_BOSS_01px", "ULDA_BOSS_01ex") })
				cards.Add(id, new CardDef(new Power
				{
					PowerTask = new CustomTask((g, c, s, t, stack) =>
					{
						var others = c.BoardZone.Interactable.Concat(c.Opponent.BoardZone.Interactable).Where(m => m.Card.Id == "BOT_031").ToList();
						Summon(g, c, Cards.FromId("BOT_031"), s);
						GiveAll(g, s, others, buff);
					})
				}));
			cards.Add("ULDA_BOSS_01e", new CardDef(new Power { Enchant = new Enchant(Effects.Attack_N(1)) }));
			cards.Add("ULDA_BOSS_01ex", new CardDef(new Power { Enchant = new Enchant(Effects.Attack_N(2)) }));

			// ---------------------------------------------------------------- 02 Dark Ritualist Zafarr
			// [ULDA_BOSS_02p] Mummy Ritual (3) / [02px] (2) — Resurrect a Reborn minion with 1 Health. (A random friendly minion that died
			// this game whose card has Reborn; a new copy with 1 Health left, as a minion that was Reborn comes back. My reading: the
			// new copy is the card as printed, so it has Reborn again.)
			foreach (string id in new[] { "ULDA_BOSS_02p", "ULDA_BOSS_02px" })
				cards.Add(id, new CardDef(TombsMinionSlot, new Power
				{
					PowerTask = new CustomTask((g, c, s, t, stack) =>
					{
						if (c.BoardZone.IsFull) return;
						var pool = DiedThisGame(c).Where(p => p is Minion && p.Card[GameTag.REBORN] == 1).ToList();
						if (!(TombsPick(g, pool) is IPlayable dead)) return;
						var back = (Minion)NewFromGraveyard(c, dead);
						back.Damage = Math.Max(0, back.BaseHealth - 1);
						Generic.SummonBlock.Invoke(g, back, -1, s);
					})
				}));

			// ---------------------------------------------------------------- 03 Vera Ridley
			// [ULDA_BOSS_03p] E.V.I.L. Promotion — Passive. After you play a Lackey, give it +@/+@ (upgrades each time you play a Lackey).
			// (The @ is the Hero Power's TAG_SCRIPT_DATA_NUM_1, 1 in its data: the first Lackey gets +1/+1, the next +2/+2. ULDA_BOSS_03e
			// "E.V.I.L. Promotion: Increased Stats" carries the two numbers.)
			cards.Add("ULDA_BOSS_03p", TombsPassive(new Power
			{
				Trigger = new Trigger(TriggerType.AFTER_PLAY_MINION)
				{
					TriggerSource = TriggerSource.FRIENDLY,
					Condition = new SelfCondition(p => TombsIsLackey(p)),
					SingleTask = new CustomTask((g, c, s, t, stack) =>
					{
						int n = TombsNumber(s);
						if (t is Minion lackey && lackey.Zone?.Type == Zone.PLAY) TombsGive(g, s, lackey, "ULDA_BOSS_03e", n, n);
						s[GameTag.TAG_SCRIPT_DATA_NUM_1] = n + 1;
					})
				}
			}));
			cards.Add("ULDA_BOSS_03e", new CardDef(new Power { Enchant = new Enchant(Effects.AttackHealth_N(0)) { UseScriptTag = true } }));

			// ---------------------------------------------------------------- 04 Nash the Greatworm
			// [ULDA_BOSS_04p] Belch (3) / [04px] (1) — Summon a minion that died this game. (The text names no side: any minion that
			// died this game, either player's; a new copy.)
			foreach (string id in new[] { "ULDA_BOSS_04p", "ULDA_BOSS_04px" })
				cards.Add(id, new CardDef(TombsMinionSlot, new Power
				{
					PowerTask = new CustomTask((g, c, s, t, stack) =>
					{
						if (c.BoardZone.IsFull) return;
						var pool = DiedThisGame(c).Concat(DiedThisGame(c.Opponent)).Where(p => p is Minion).ToList();
						if (TombsPick(g, pool) is IPlayable dead) Generic.SummonBlock.Invoke(g, (Minion)NewFromGraveyard(c, dead), -1, s);
					})
				}));

			// ---------------------------------------------------------------- 05 Glack the Scorpid
			// [ULDA_BOSS_05p] Venomous Stinger (2) — Sting a minion. When it takes damage, destroy it.
			cards.Add("ULDA_BOSS_05p", new CardDef(TargetMinion, new Power { PowerTask = new AddEnchantmentTask("ULDA_BOSS_05e", EntityType.TARGET) }));
			// [ULDA_BOSS_05e] Venomous Stinger — If this minion takes damage, it will be destroyed. (The Dalaran Heist's Blast Powder.)
			cards.Add("ULDA_BOSS_05e", new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.TAKE_DAMAGE)
				{
					TriggerSource = TriggerSource.ENCHANTMENT_TARGET,
					EitherTurn = true,
					SingleTask = new CustomTask((g, c, s, t, stack) =>
					{
						if (s is Enchantment e && e.Target is Minion m && !m.IsDead && !m.ToBeDestroyed) TombsDestroy(m, e);
					})
				}
			}));

			// ---------------------------------------------------------------- 06 Mister Chu
			// [ULDA_BOSS_06p] "Confiscated" Goods — Passive. After you attack and kill a minion, equip a random weapon. (The hero's
			// attack; any collectible weapon — the text names no class. It replaces the weapon in hand.)
			cards.Add("ULDA_BOSS_06p", new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.AFTER_ATTACK)
				{
					TriggerSource = TriggerSource.HERO,
					Condition = new SelfCondition(p => TombsAttackKilledMinion(p)),
					SingleTask = new CustomTask((g, c, s, t, stack) =>
					{
						if (RandomCard(g, x => x.Type == CardType.WEAPON) is Card weapon) new WeaponTask(weapon.Id).Process(g, c, s, null);
					})
				}
			}));

			// ---------------------------------------------------------------- 07 Squeamlish
			// [ULDA_BOSS_07p] Druid of the Rat (2) — Give your minions +1/+1. (ULDA_BOSS_07e "Essense of the Rat")
			cards.Add("ULDA_BOSS_07p", new CardDef(new Power { PowerTask = new AddEnchantmentTask("ULDA_BOSS_07e", EntityType.MINIONS) }));
			cards.Add("ULDA_BOSS_07e", new CardDef(new Power { Enchant = new Enchant(Effects.AttackHealth_N(1)) }));

			// ---------------------------------------------------------------- 08 Sinkhole
			// [ULDA_BOSS_08p] Sand Surge (1) / [08px] (0) — Shuffle a Sand Trap into your opponent's deck that swallows cards when drawn.
			foreach (string id in new[] { "ULDA_BOSS_08p", "ULDA_BOSS_08px" })
				cards.Add(id, new CardDef(new Power
				{
					PowerTask = new CustomTask((g, c, s, t, stack) =>
					{
						if (!c.Opponent.DeckZone.IsFull)
							Generic.ShuffleIntoDeck(c.Opponent, s, Entity.FromCard(c.Opponent, Cards.FromId("ULDA_030"), new EntityData { [GameTag.CREATOR] = s.Id }));
					})
				}));
			// [ULDA_030] Sand Trap — Casts When Drawn. Remove the top 2 cards of your deck. (Its drawer's deck; "remove": the cards go
			// to the graveyard, they are neither drawn nor discarded.)
			ISimpleTask sandTrap = new CustomTask((g, c, s, t, stack) =>
			{
				for (int i = 0; i < 2 && !c.DeckZone.IsEmpty; i++)
					c.GraveyardZone.Add(c.DeckZone.Remove(c.DeckZone.TopCard));
			});
			cards.Add("ULDA_030", new CardDef(new Power { PowerTask = sandTrap, TopdeckTask = sandTrap }));

			// ---------------------------------------------------------------- 09 Demolisher 3V-11
			// [ULDA_BOSS_09p] Armor Repairs (2) — Gain 2 Armor. If you have less than 10 Armor, gain 4 Armor instead.
			cards.Add("ULDA_BOSS_09p", new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) => new ArmorTask(c.Hero.Armor < 10 ? 4 : 2).Process(g, c, s, null))
			}));

			// ---------------------------------------------------------------- 10 Terraviss
			// [ULDA_BOSS_10p] Well Equipped (2) — Put a random Rogue Spell or Weapon into your hand.
			cards.Add("ULDA_BOSS_10p", new CardDef(TombsHandNotFull, new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
					TombsAddToHand(c, RandomCard(g, x => x.Class == CardClass.ROGUE && (x.Type == CardType.SPELL || x.Type == CardType.WEAPON)), s))
			}));

			// ---------------------------------------------------------------- 11 R.O.B.O.L.D.
			// [ULDA_BOSS_11p] Unstable Weaponry — Passive. After you summon a Mech, deal 2 damage to a random enemy.
			cards.Add("ULDA_BOSS_11p", TombsPassive(new Power
			{
				Trigger = new Trigger(TriggerType.AFTER_SUMMON)
				{
					TriggerSource = TriggerSource.MINIONS,
					Condition = new SelfCondition(p => p is Minion m && m.IsRace(Race.MECHANICAL)),
					SingleTask = ComplexTask.DamageRandomTargets(1, EntityType.ENEMIES, 2)
				}
			}));

			// ---------------------------------------------------------------- 12 Pyramad
			// [ULDA_BOSS_12p] Brick by Brick (3) / [12px] (1) — Discover an Elemental. It costs (2) less. (ULDA_BOSS_12e "Bricked")
			foreach (string id in new[] { "ULDA_BOSS_12p", "ULDA_BOSS_12px" })
				cards.Add(id, new CardDef(TombsHandNotFull, new Power
				{
					PowerTask = PowerDiscover("tombs/" + id + "/v1", c => MatchRandomPool.For(c.Game, PoolDestination.Hand).ClassAndNeutral(c.HeroClass)
							.Where(x => x.Type == CardType.MINION && x.IsRace(Race.ELEMENTAL)).ToArray(),
						ChoiceAction.HAND, (g, c, s, picked) =>
						{
							if (picked?.Zone?.Type == Zone.HAND) Give(g, s, picked, "ULDA_BOSS_12e");
						})
				}));
			cards.Add("ULDA_BOSS_12e", new CardDef(new Power { Enchant = new Enchant(Effects.ReduceCost(2)) }));

			// ---------------------------------------------------------------- 13 Snakeflinger Scalesnout
			// [ULDA_BOSS_13p] Snakeshot (2) — Summon a 1/1 Snake and give it Poisonous. (The Snake of Snake Trap, EX1_554t;
			// ULDA_BOSS_13e "Incredibly Deadly")
			cards.Add("ULDA_BOSS_13p", new CardDef(TombsMinionSlot, new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					if (TombsSummon(g, c, "EX1_554t", s) is Minion snake) Give(g, s, snake, "ULDA_BOSS_13e");
				})
			}));
			cards.Add("ULDA_BOSS_13e", new CardDef(new Power { Enchant = new Enchant(new Effect(GameTag.POISONOUS, EffectOperator.SET, 1)) }));

			// ---------------------------------------------------------------- 14 Sword Dancer Sirinell
			// [ULDA_BOSS_14p] Sword Dance — Passive. After your weapon is destroyed, shuffle it back into your deck. It keeps any
			// enchantments. (A new card of the weapon with the destroyed one's lasting enchantments given again; a weapon replaced by
			// another is destroyed too.)
			cards.Add("ULDA_BOSS_14p", TombsPassive(new Power
			{
				Trigger = new Trigger(TriggerType.DEATH)
				{
					TriggerSource = TriggerSource.FRIENDLY,
					FastExecution = true, // (while the dying weapon still has its enchantments)
					Condition = new SelfCondition(p => p is Weapon),
					SingleTask = new CustomTask((g, c, s, t, stack) =>
					{
						if (!(t is Weapon dead) || c.DeckZone.IsFull) return;
						IPlayable again = Entity.FromCard(c, dead.Card, new EntityData { [GameTag.CREATOR] = s.Id });
						if (!Generic.ShuffleIntoDeck(c, s, again)) return;
						foreach (Enchantment e in dead.AppliedEnchantments?.ToList() ?? new List<Enchantment>())
							if (!e.IsOneTurnActive && e.Card.Power?.Enchant != null)
								TombsGive(g, e.Creator ?? (IPlayable)s, again, e.Card.Id, e[GameTag.TAG_SCRIPT_DATA_NUM_1], e[GameTag.TAG_SCRIPT_DATA_NUM_2]);
					})
				}
			}));

			// ---------------------------------------------------------------- 15 Lt. Herring
			// [ULDA_BOSS_15p] Puffertrooper (2) / [15px] (1) — Give your Murlocs Rush. (ULDA_BOSS_15e "Puffer Rush" on each Murloc in play.)
			foreach (string id in new[] { "ULDA_BOSS_15p", "ULDA_BOSS_15px" })
				cards.Add(id, new CardDef(new Power
				{
					PowerTask = new CustomTask((g, c, s, t, stack) => GiveAll(g, s, TombsMinions(c).Where(m => m.IsRace(Race.MURLOC)), "ULDA_BOSS_15e"))
				}));
			cards.Add("ULDA_BOSS_15e", new CardDef(new Power { Enchant = new Enchant(Effects.Rush) }));

			// ---------------------------------------------------------------- 16 Battrund
			// [ULDA_BOSS_16p] Under Wraps — Passive. After you play a minion, give it Reborn. (ULDA_BOSS_16e "Wrapped Up")
			cards.Add("ULDA_BOSS_16p", TombsPassive(new Power
			{
				Trigger = new Trigger(TriggerType.AFTER_PLAY_MINION)
				{
					TriggerSource = TriggerSource.FRIENDLY,
					SingleTask = new CustomTask((g, c, s, t, stack) =>
					{
						if (!(t is Minion m) || m.Zone?.Type != Zone.PLAY) return;
						Give(g, s, m, "ULDA_BOSS_16e");
						m[GameTag.HAS_BEEN_REBORN] = 0;
					})
				}
			}));
			cards.Add("ULDA_BOSS_16e", new CardDef(new Power { Enchant = new Enchant(new Effect(GameTag.REBORN, EffectOperator.SET, 1)) }));

			// ---------------------------------------------------------------- 17 Ichabod the Cursed
			// [ULDA_BOSS_17p] Spreading the Curse (2) / [17px] (1) — Summon a Leper Gnome and give it Rush. (EX1_029; ULDA_BOSS_17e "The Cursed")
			foreach (string id in new[] { "ULDA_BOSS_17p", "ULDA_BOSS_17px" })
				cards.Add(id, new CardDef(TombsMinionSlot, new Power
				{
					PowerTask = new CustomTask((g, c, s, t, stack) =>
					{
						if (TombsSummon(g, c, "EX1_029", s) is Minion gnome) Give(g, s, gnome, "ULDA_BOSS_17e");
					})
				}));
			cards.Add("ULDA_BOSS_17e", new CardDef(new Power { Enchant = new Enchant(Effects.Rush) }));

			// ---------------------------------------------------------------- 18 Twizzleflux
			// [ULDA_BOSS_18p] Plagued Horde (2) / [18px] (0) — Give a minion "Deathrattle: Deal 2 damage to the enemy hero."
			foreach (string id in new[] { "ULDA_BOSS_18p", "ULDA_BOSS_18px" })
				cards.Add(id, new CardDef(TargetMinion, new Power { PowerTask = new AddEnchantmentTask("ULDA_BOSS_18e", EntityType.TARGET) }));
			// [ULDA_BOSS_18e] The Plagued — Deathrattle: Deal 2 damage to the enemy hero. (the enemy of the minion's owner)
			cards.Add("ULDA_BOSS_18e", new CardDef(new Power
			{
				DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
				{
					if (TombsBearer(s) is Minion me) Generic.DamageCharFunc(me, me.Controller.Opponent.Hero, 2, false);
				})
			}));

			// ---------------------------------------------------------------- 19 Sothis
			// [ULDA_BOSS_19p] Titan Ritual (2) / [19px] (1) — Summon two 1/1 Mogu Cultists. (ULD_705; summoned: no Battlecry)
			foreach (string id in new[] { "ULDA_BOSS_19p", "ULDA_BOSS_19px" })
				cards.Add(id, new CardDef(TombsMinionSlot, new Power
				{
					PowerTask = new CustomTask((g, c, s, t, stack) =>
					{
						for (int i = 0; i < 2; i++) TombsSummon(g, c, "ULD_705", s);
					})
				}));

			// ---------------------------------------------------------------- 20 Kham
			// [ULDA_BOSS_20p] Spectral Swordsman — Passive. Your hero is Stealthed while you have a weapon equipped.
			// (A hero reads no Stealth from an aura: the Hero Power gives it when a weapon is equipped and takes it when the weapon
			// is destroyed — a weapon replaced by another is destroyed first, then the new one is equipped.)
			cards.Add("ULDA_BOSS_20p", new CardDef(new Power
			{
				Trigger = new MultiTrigger(
					new Trigger(TriggerType.EQUIP_WEAPON)
					{
						TriggerSource = TriggerSource.FRIENDLY,
						FastExecution = true,
						SingleTask = new CustomTask((g, c, s, t, stack) => { if (!c.Hero.HasStealth) c.Hero.HasStealth = true; })
					},
					new Trigger(TriggerType.DEATH)
					{
						TriggerSource = TriggerSource.FRIENDLY,
						FastExecution = true,
						Condition = new SelfCondition(p => p is Weapon),
						SingleTask = new CustomTask((g, c, s, t, stack) => { if (c.Hero.HasStealth) c.Hero.HasStealth = false; })
					})
			}));

			// ---------------------------------------------------------------- 21 Illidara Sunsdawn
			// [ULDA_BOSS_21p] Staking A Claim — Passive. Whenever a Discover card is played, all minions gain +1/+1. (Either player's
			// card; ULDA_BOSS_21e "Struck Claim")
			cards.Add("ULDA_BOSS_21p", TombsPassive(new Power
			{
				Trigger = new Trigger(TriggerType.PLAY_CARD)
				{
					TriggerSource = TriggerSource.ALL,
					Condition = new SelfCondition(p => !(p is HeroPower) && TombsIsDiscoverCard(p.Card)),
					SingleTask = new CustomTask((g, c, s, t, stack) => GiveAll(g, s, TombsAllMinions(c), "ULDA_BOSS_21e"))
				}
			}));
			cards.Add("ULDA_BOSS_21e", new CardDef(new Power { Enchant = new Enchant(Effects.AttackHealth_N(1)) }));

			// ---------------------------------------------------------------- 22 Colossus of the Sun
			// [ULDA_BOSS_22p] Power of Wrath (0) — Deal 1 damage to all damaged minions. [22px]: 2 damage.
			foreach ((string id, int damage) in new[] { ("ULDA_BOSS_22p", 1), ("ULDA_BOSS_22px", 2) })
				cards.Add(id, new CardDef(new Power
				{
					PowerTask = new CustomTask((g, c, s, t, stack) =>
					{
						foreach (Minion m in TombsAllMinions(c).Where(m => m.Damage > 0).ToList())
							Generic.DamageCharFunc((IPlayable)s, m, damage, false);
					})
				}));

			// ---------------------------------------------------------------- 23 Skarik
			// [ULDA_BOSS_23p] Hatching Time (2) — Reduce the Cost of Beasts in your hand by (1). (ULDA_BOSS_23e "Hatching")
			cards.Add("ULDA_BOSS_23p", new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
					GiveAll(g, s, c.HandZone.GetAll().Where(p => IsRaceCard(p, Race.BEAST)), "ULDA_BOSS_23e"))
			}));
			cards.Add("ULDA_BOSS_23e", new CardDef(new Power { Enchant = new Enchant(Effects.ReduceCost(1)) }));

			// ---------------------------------------------------------------- 24 Suspicious Palm Tree
			// [ULDA_BOSS_24p] Corrupted Oasis (2) / [24px] (0) — Add two 2/2 Treants to your hand. (Saviors of Uldum's Treant, ULD_137t)
			foreach (string id in new[] { "ULDA_BOSS_24p", "ULDA_BOSS_24px" })
				cards.Add(id, new CardDef(TombsHandNotFull, new Power
				{
					PowerTask = new CustomTask((g, c, s, t, stack) =>
					{
						for (int i = 0; i < 2; i++) TombsAddToHand(c, Cards.FromId("ULD_137t"), s);
					})
				}));

			// ---------------------------------------------------------------- 25 Beetle Herder Zenda
			// [ULDA_BOSS_25p] Beetle Stampede (2) — Summon a Plated Beetle. (LOOT_413)
			cards.Add("ULDA_BOSS_25p", new CardDef(TombsMinionSlot, new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) => TombsSummon(g, c, "LOOT_413", s))
			}));

			// ---------------------------------------------------------------- 26 Thudd Lockspring
			// [ULDA_BOSS_26p] Gatling Wand (2) — Deal 2 damage split among enemy minions. (two random 1-damage hits)
			cards.Add("ULDA_BOSS_26p", new CardDef(new Power
			{
				PowerTask = new EnqueueTask(2, ComplexTask.DamageRandomTargets(1, EntityType.OP_MINIONS, 1))
			}));

			// ---------------------------------------------------------------- 27 Ol' Toomba
			// [ULDA_BOSS_27p] "Retired" Treasure Hunter (2) — Copy a card from your opponent's hand and add it to your hand.
			// [ULDA_BOSS_27px] — … It costs (2) less. (A random card; ULDA_BOSS_27e "Discounted Loot")
			foreach ((string id, bool cheaper) in new[] { ("ULDA_BOSS_27p", false), ("ULDA_BOSS_27px", true) })
				cards.Add(id, new CardDef(TombsHandNotFull, new Power
				{
					PowerTask = new CustomTask((g, c, s, t, stack) =>
					{
						if (c.HandZone.IsFull || !(TombsPick(g, c.Opponent.HandZone.GetAll().ToList()) is IPlayable theirs)) return;
						IPlayable copy = Generic.Copy(c, s, theirs, Zone.HAND);
						if (cheaper && copy?.Zone?.Type == Zone.HAND) Give(g, s, copy, "ULDA_BOSS_27e");
					})
				}));
			cards.Add("ULDA_BOSS_27e", new CardDef(new Power { Enchant = new Enchant(Effects.ReduceCost(2)) }));
		}
	}
}
