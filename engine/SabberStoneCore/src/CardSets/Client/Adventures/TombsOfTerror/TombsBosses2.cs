// SPDX-License-Identifier: AGPL-3.0-only
// Tombs of Terror: bosses ULDA_BOSS_28..54 (the Plague Lords 37..40 are in TombsPlagueLords.cs) and the cards only they use.
// Written for SoloStone from the cards' own text and data and the public wiki (hearthstone.wiki.gg); see TombsCommon.cs.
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
		/// <summary>The centre-most minions of a side: the middle one of an odd number, the middle two of an even number.</summary>
		private static List<Minion> TombsB2Centre(Controller c)
		{
			var board = TombsMinions(c);
			int n = board.Count;
			if (n == 0) return board;
			return n % 2 == 1 ? new List<Minion> { board[n / 2] } : new List<Minion> { board[n / 2 - 1], board[n / 2] };
		}

		/// <summary>Mighty Windstorm for one player: a random minion of the hand takes the place of a random minion of the board,
		/// which returns to the hand. Nothing without a minion in both.</summary>
		private static void TombsB2Windstorm(Game g, Controller c, IEntity source)
		{
			var inHand = c.HandZone.GetAll().OfType<Minion>().ToList();
			var inPlay = TombsMinions(c);
			if (inHand.Count == 0 || inPlay.Count == 0) return;
			Minion coming = TombsPick(g, inHand), leaving = TombsPick(g, inPlay);
			int position = leaving.ZonePosition;
			c.HandZone.Remove(coming);
			Generic.ReturnToHandBlock.Invoke(c, leaving);
			// untouchable-ok: board insertion slot bound includes untouchable occupants
			Generic.SummonBlock.Invoke(g, coming, Math.Min(position, c.BoardZone.Count), source);
		}

		private static void TombsBossPowers2(IDictionary<string, CardDef> cards)
		{
			// ---------------------------------------------------------------- 28 Sazin
			// [ULDA_BOSS_28p] Mighty Windstorm (0) — Each player swaps a minion from their hand with one on their battlefield.
			// (A random minion of each; its user first. The minion from the hand is summoned in the other's place: no Battlecry.)
			cards.Add("ULDA_BOSS_28p", new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					TombsB2Windstorm(g, c, s);
					TombsB2Windstorm(g, c.Opponent, s);
				})
			}));

			// ---------------------------------------------------------------- 29 Ozara
			// [ULDA_BOSS_29p] Mother of Sand — Passive. After you Overload, summon a Dust Devil. (EX1_243; summoned: no Overload of its own)
			cards.Add("ULDA_BOSS_29p", TombsPassive(new Power
			{
				Trigger = new Trigger(TriggerType.OVERLOAD)
				{
					TriggerSource = TriggerSource.FRIENDLY,
					FastExecution = true, // (the Overload is raised inside the card's own resolution)
					SingleTask = new CustomTask((g, c, s, t, stack) => TombsSummon(g, c, "EX1_243", s))
				}
			}));

			// ---------------------------------------------------------------- 30 Ermavar
			// [ULDA_BOSS_30p] Fireshaper — Passive. After you cast a spell, deal $2 damage randomly split among all enemies.
			cards.Add("ULDA_BOSS_30p", TombsPassive(new Power
			{
				Trigger = new Trigger(TriggerType.AFTER_CAST)
				{
					TriggerSource = TriggerSource.FRIENDLY,
					SingleTask = new EnqueueTask(2, ComplexTask.DamageRandomTargets(1, EntityType.ENEMIES, 1))
				}
			}));

			// ---------------------------------------------------------------- 31 Pillager Drasar
			// [ULDA_BOSS_31p] Pillaged Relics (2) / [31px] (1) — Choose a minion. Give it +1/+1, Divine Shield or Taunt at random.
			// (One of the three; ULDA_BOSS_31e1 "Necklace of Power" is the +1/+1 — the card data has no enchantment for the other two.)
			foreach (string id in new[] { "ULDA_BOSS_31p", "ULDA_BOSS_31px" })
				cards.Add(id, new CardDef(TargetMinion, new Power
				{
					PowerTask = new CustomTask((g, c, s, t, stack) =>
					{
						if (!(t is Minion m)) return;
						g.OnRandomHappened(true);
						switch (g.Random.Next(3))
						{
							case 0: Give(g, s, m, "ULDA_BOSS_31e1"); break;
							case 1: ComplexTask.DivineShield(EntityType.TARGET).Process(g, c, s, m); break;
							default: ComplexTask.Taunt(EntityType.TARGET).Process(g, c, s, m); break;
						}
					})
				}));
			cards.Add("ULDA_BOSS_31e1", new CardDef(new Power { Enchant = new Enchant(Effects.AttackHealth_N(1)) }));

			// ---------------------------------------------------------------- 32 Edra
			// [ULDA_BOSS_32p] Whispering Sentinel (1) — Summon a 1/1 Wisp. Give it Lifesteal. (CS2_231; the card data has no enchantment
			// for it: the keyword on the new minion itself)
			cards.Add("ULDA_BOSS_32p", new CardDef(TombsMinionSlot, new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					if (TombsSummon(g, c, "CS2_231", s) is Minion wisp) Effects.Lifesteal.ApplyTo(wisp);
				})
			}));

			// ---------------------------------------------------------------- 33 Runaway Ruby
			// [ULDA_BOSS_33p] Out of Control (1) — Deal 1 damage to the Center-most minions. (Each side's: the middle minion of an odd
			// number, the middle two of an even number.)
			cards.Add("ULDA_BOSS_33p", new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					foreach (Minion m in TombsB2Centre(c).Concat(TombsB2Centre(c.Opponent)).ToList())
						Generic.DamageCharFunc((IPlayable)s, m, 1, false);
				})
			}));

			// ---------------------------------------------------------------- 34 Dovo Fastfuse
			// [ULDA_BOSS_34p] Tomb Boomin' (2) — Deal 4 damage split randomly between all characters.
			cards.Add("ULDA_BOSS_34p", new CardDef(new Power
			{
				PowerTask = new EnqueueTask(4, ComplexTask.DamageRandomTargets(1, EntityType.ALL, 1))
			}));

			// ---------------------------------------------------------------- 35 Earthrager Ptah
			// [ULDA_BOSS_35p] Vengeful Construct (3) — Choose a minion with 2 or less Health. Destroy it and its neighbors.
			cards.Add("ULDA_BOSS_35p", new CardDef(TargetMinion, new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					if (!(t is Minion m) || m.Zone?.Type != Zone.PLAY) return;
					var doomed = new List<Minion> { m };
					doomed.AddRange(m.GetAdjacentMinions());
					foreach (Minion d in doomed) TombsDestroy(d, s);
				})
			}) { Configure = card => card.SourceTargetingPredicate = (source, target) => target is Minion m && m.Health <= 2 });

			// ---------------------------------------------------------------- 36 Kasa Softspeaker
			// [ULDA_BOSS_36p] Madness Incarnate (1) — Gain +1 Attack this turn and attack 3 different random enemy minions. [36px]: +3.
			// (ULDA_BOSS_36e / 36ex "Madness"; fewer enemy minions: fewer attacks; it stops when the hero or a target is dead.)
			foreach ((string id, string buff) in new[] { ("ULDA_BOSS_36p", "ULDA_BOSS_36e"), ("ULDA_BOSS_36px", "ULDA_BOSS_36ex") })
				cards.Add(id, new CardDef(new Power
				{
					PowerTask = new CustomTask((g, c, s, t, stack) =>
					{
						Give(g, s, c.Hero, buff);
						foreach (Minion victim in PickMinions(g, TombsMinions(c.Opponent), 3))
						{
							if (c.Hero.IsDead || c.Hero.ToBeDestroyed || c.Hero.Health <= 0) break;
							if (victim.Zone?.Type != Zone.PLAY || victim.IsDead || victim.ToBeDestroyed) continue;
							new AttackTask(EntityType.HERO, EntityType.TARGET).Process(g, c, s, victim);
						}
					})
				}));
			cards.Add("ULDA_BOSS_36e", OneTurn(Effects.Attack_N(1)));
			cards.Add("ULDA_BOSS_36ex", OneTurn(Effects.Attack_N(3)));

			// ---------------------------------------------------------------- 41 Alda Petrik
			// [ULDA_BOSS_41p] Running Wild (2) / [41px] (1) — Draw a minion from your deck. If it's a Beast, add another copy to your hand.
			foreach (string id in new[] { "ULDA_BOSS_41p", "ULDA_BOSS_41px" })
				cards.Add(id, new CardDef(new Power
				{
					PowerTask = new CustomTask((g, c, s, t, stack) =>
					{
						IPlayable drawn = DrawOne(g, c, p => p is Minion);
						if (drawn != null && drawn.Zone?.Type == Zone.HAND && IsRaceCard(drawn, Race.BEAST) && !c.HandZone.IsFull)
							Generic.Copy(c, s, drawn, Zone.HAND);
					})
				}));

			// ---------------------------------------------------------------- 42 Sandshaper Rhogi
			// [ULDA_BOSS_42p] Sand Shapin' (3) / [42px] (1) — Shuffle a copy of an enemy minion into your deck. Summon it when drawn.
			// (The chosen enemy minion; the copy carries ULDA_BOSS_42e "Sand Rush: Summon when Drawn".)
			foreach (string id in new[] { "ULDA_BOSS_42p", "ULDA_BOSS_42px" })
				cards.Add(id, new CardDef(TombsEnemyMinion, new Power
				{
					PowerTask = new CustomTask((g, c, s, t, stack) =>
					{
						if (!(t is Minion m) || c.DeckZone.IsFull) return;
						IPlayable copy = Entity.FromCard(c, m.Card, new EntityData { [GameTag.CREATOR] = s.Id });
						if (Generic.ShuffleIntoDeck(c, s, copy)) Give(g, s, copy, "ULDA_BOSS_42e");
					})
				}));
			// [ULDA_BOSS_42e] Sand Rush — Summon when Drawn. (The drawn minion is summoned from the hand and gets ULDA_BOSS_42e3 "Sandy
			// Speed: Has Rush"; as with a card that casts when drawn, another card is drawn in its place. A full board: it stays in hand.)
			cards.Add("ULDA_BOSS_42e", new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.DRAW)
				{
					TriggerSource = TriggerSource.ENCHANTMENT_TARGET,
					EitherTurn = true,
					SingleTask = new CustomTask((g, c, s, t, stack) =>
					{
						if (!(s is Enchantment e) || !(e.Target is Minion m) || m.Zone?.Type != Zone.HAND) return;
						Controller owner = m.Controller;
						if (owner.BoardZone.IsFull) return;
						e.Remove();
						if (!SummonFromHand(owner, m, e.Creator ?? (IEntity)m)) return;
						if (m.Zone?.Type == Zone.PLAY) Give(g, e.Creator ?? m, m, "ULDA_BOSS_42e3");
						Generic.Draw(owner);
					})
				}
			}));
			cards.Add("ULDA_BOSS_42e3", new CardDef(new Power { Enchant = new Enchant(Effects.Rush) }));

			// ---------------------------------------------------------------- 43 Jolene Knottley
			// [ULDA_BOSS_43p] Spoil the Ending (2) / [43px] (0) — Copy a spell in your opponent's hand. It costs (2) less. (A random
			// spell; ULDA_BOSS_43e1 "Spoiled")
			foreach (string id in new[] { "ULDA_BOSS_43p", "ULDA_BOSS_43px" })
				cards.Add(id, new CardDef(TombsHandNotFull, new Power
				{
					PowerTask = new CustomTask((g, c, s, t, stack) =>
					{
						if (c.HandZone.IsFull || !(TombsPick(g, c.Opponent.HandZone.GetAll().Where(p => p is Spell).ToList()) is IPlayable spell)) return;
						IPlayable copy = Generic.Copy(c, s, spell, Zone.HAND);
						if (copy?.Zone?.Type == Zone.HAND) Give(g, s, copy, "ULDA_BOSS_43e1");
					})
				}));
			cards.Add("ULDA_BOSS_43e1", new CardDef(new Power { Enchant = new Enchant(Effects.ReduceCost(2)) }));

			// ---------------------------------------------------------------- 44 Trap Room
			// [ULDA_BOSS_44p] Tricks and Traps (2) / [44px] (1) — Play a random Secret from your hand or deck. (One it can hold; it is put
			// into play, no Mana paid.)
			foreach (string id in new[] { "ULDA_BOSS_44p", "ULDA_BOSS_44px" })
				cards.Add(id, new CardDef(new Power
				{
					PowerTask = new CustomTask((g, c, s, t, stack) =>
					{
						var secrets = c.HandZone.GetAll().Concat(c.DeckZone.GetAll())
							.Where(p => p is Spell && p.Card.IsSecret && CanHoldSecret(c, p.Card)).ToList();
						if (TombsPick(g, secrets) is Spell secret) PutSecretIntoPlay(c, secret);
					})
				}));

			// ---------------------------------------------------------------- 45 Belloc Brightblade
			// [ULDA_BOSS_45p] Reliquary's Relics — Passive. After your opponent casts a Spell, put a copy of it into your hand.
			cards.Add("ULDA_BOSS_45p", TombsPassive(new Power
			{
				Trigger = new Trigger(TriggerType.AFTER_CAST)
				{
					TriggerSource = TriggerSource.ENEMY,
					SingleTask = new CustomTask((g, c, s, t, stack) =>
					{
						if (t is Spell spell) TombsAddToHand(c, spell.Card, s);
					})
				}
			}));

			// ---------------------------------------------------------------- 46 Wildtooth
			// [ULDA_BOSS_46p] Maw of the Desert (0) — Destroy the minion with the lowest Health. (Either side's; a tie: one of them at random.)
			cards.Add("ULDA_BOSS_46p", new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					var all = TombsAllMinions(c);
					if (all.Count == 0) return;
					int lowest = all.Min(m => m.Health);
					if (TombsPick(g, all.Where(m => m.Health == lowest).ToList()) is Minion doomed) TombsDestroy(doomed, s);
				})
			}));

			// ---------------------------------------------------------------- 47 Totally Normal Jar
			// [ULDA_BOSS_47p] What's in the Jar? (2) — Choose a minion. Summon a 1/1 copy of it. (ULDA_BOSS_47e "Minion in a Jar")
			cards.Add("ULDA_BOSS_47p", new CardDef(new Dictionary<PlayReq, int>
				{ { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_NUM_MINION_SLOTS, 1 } }, new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					if (!(t is Minion m) || c.BoardZone.IsFull) return;
					if (Generic.Copy(c, s, m, Zone.PLAY) is Minion copy && copy.Zone?.Type == Zone.PLAY) Give(g, s, copy, "ULDA_BOSS_47e");
				})
			}));
			cards.Add("ULDA_BOSS_47e", new CardDef(new Power { Enchant = new Enchant(Effects.SetAttackHealth(1)) }));

			// ---------------------------------------------------------------- 48 Ilza Grimdrum
			// [ULDA_BOSS_48p] Arena Expert (0) — Summon a minion from each players deck. They fight. (The Dalaran Heist's Open Wormhole:
			// its user's minion first, then that one attacks the other.)
			cards.Add("ULDA_BOSS_48p", new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					Minion mine = SummonFromDeck(g, c, s, p => true);
					Minion theirs = SummonFromDeck(g, c.Opponent, s, p => true);
					if (mine != null && theirs != null && !mine.IsDead && !theirs.IsDead && theirs.Zone?.Type == Zone.PLAY)
						EffectAttack(g, mine, theirs);
				})
			}));

			// ---------------------------------------------------------------- 49 Craz
			// [ULDA_BOSS_49p] Demon Emissary (2) — Summon a random Demon that costs (3) or less. [49px]: (5) or less.
			foreach ((string id, int most) in new[] { ("ULDA_BOSS_49p", 3), ("ULDA_BOSS_49px", 5) })
				cards.Add(id, new CardDef(TombsMinionSlot, new Power
				{
					PowerTask = new CustomTask((g, c, s, t, stack) =>
						TombsSummon(g, c, RandomBoardMinion(g, x => x.IsRace(Race.DEMON) && x.Cost <= most), s))
				}));

			// ---------------------------------------------------------------- 50 Ol' Barkeye
			// [ULDA_BOSS_50p] Desert Warfare — Passive. After your hero attacks, add a random Hunter card to your hand.
			cards.Add("ULDA_BOSS_50p", TombsPassive(new Power
			{
				Trigger = new Trigger(TriggerType.AFTER_ATTACK)
				{
					TriggerSource = TriggerSource.HERO,
					SingleTask = new CustomTask((g, c, s, t, stack) => TombsAddToHand(c, RandomCard(g, x => x.Class == CardClass.HUNTER), s))
				}
			}));

			// ---------------------------------------------------------------- 51 Kasmut
			// [ULDA_BOSS_51p] Tol'vir Necromancy — Passive. After a minion is Reborn, restore its Health to full. (Either player's:
			// the minion that comes back.)
			cards.Add("ULDA_BOSS_51p", TombsPassive(new Power
			{
				Trigger = new Trigger(TriggerType.AFTER_SUMMON)
				{
					TriggerSource = TriggerSource.ALL_MINIONS,
					Condition = new SelfCondition(p => p is Minion m && m[GameTag.HAS_BEEN_REBORN] == 1 && m.Damage > 0),
					SingleTask = new CustomTask((g, c, s, t, stack) =>
					{
						if (t is Minion m && m.Zone?.Type == Zone.PLAY && !m.IsDead) m.TakeFullHeal((IPlayable)s);
					})
				}
			}));

			// ---------------------------------------------------------------- 52 Lich Baz'hial
			// [ULDA_BOSS_52p1] Lich's Phylactery (0) — Restore $@ Health to your Hero. Reduce by 1 for every friendly minion that dies.
			// (The @ is its TAG_SCRIPT_DATA_NUM_1, 20 in its data. At 0 the phylactery is broken: the Hero Power becomes Broken
			// Phylactery — my reading of the two cards; the wiki only lists both as her Hero Powers.)
			cards.Add("ULDA_BOSS_52p1", new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					int heal = Math.Max(0, s[GameTag.TAG_SCRIPT_DATA_NUM_1]);
					if (heal > 0) c.Hero.TakeHeal((IPlayable)s, heal);
				}),
				Trigger = new Trigger(TriggerType.DEATH)
				{
					TriggerSource = TriggerSource.MINIONS,
					SingleTask = new CustomTask((g, c, s, t, stack) =>
					{
						if (!(s is HeroPower power) || c.Hero.HeroPower != power) return;
						int left = Math.Max(0, power[GameTag.TAG_SCRIPT_DATA_NUM_1] - 1);
						power[GameTag.TAG_SCRIPT_DATA_NUM_1] = left;
						if (left == 0) AdventureHeroPowers.Replace(c, power, Cards.FromId("ULDA_BOSS_52p2"));
					})
				}
			}));
			// [ULDA_BOSS_52p2] Broken Phylactery — Passive. You take double damage from fatigue. (The engine's fatigue rule reads the
			// Hero Power: Actions/Draw.cs PreDrawPhase.)
			cards.Add("ULDA_BOSS_52p2", TombsPassive(new Power()));

			// ---------------------------------------------------------------- 53 Taskmaster Maru
			// [ULDA_BOSS_53p] E.V.I.L. Conscription (1) / [53px] (0) — Add a random Lackey to your hand.
			foreach (string id in new[] { "ULDA_BOSS_53p", "ULDA_BOSS_53px" })
				cards.Add(id, new CardDef(TombsHandNotFull, new Power
				{
					PowerTask = new CustomTask((g, c, s, t, stack) => TombsAddToHand(c, TombsRandomLackey(g), s))
				}));

			// ---------------------------------------------------------------- 54 Janak
			// [ULDA_BOSS_54p] Cavalry of E.V.I.L. (1) — Deal 1 damage to a minion and give it Charge. (ULDA_BOSS_54e "E.V.I.L. Charge")
			cards.Add("ULDA_BOSS_54p", new CardDef(TargetMinion, new Power
			{
				PowerTask = ComplexTask.Create(new DamageTask(1, EntityType.TARGET), new AddEnchantmentTask("ULDA_BOSS_54e", EntityType.TARGET))
			}));
			cards.Add("ULDA_BOSS_54e", new CardDef(new Power { Enchant = new Enchant(Effects.Charge) }));
		}
	}
}
