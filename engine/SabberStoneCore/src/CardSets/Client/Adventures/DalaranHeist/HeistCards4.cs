// SPDX-License-Identifier: AGPL-3.0-only
// Adapted from OpenHS Server (Renovice), Server/src/HsServer.Rules/src/CardSets/HsServer/DalaranHeistCardsGenHs4.cs.
// The Dalaran Heist — chunk 4: the treasures and passives (the complete pool: the wiki's
// The_Dalaran_Heist page lists 16 new + 13 returning passives and 29 treasures by dbf id; Server/data/heist/treasures.json), the player
// heroes' Hero Powers (DALA_<Class>_HP1/HP2) and the chapter twists (DALA_829-833). Shared pieces: Actions/DalaranHeistGroup4.cs —
// passives start set aside and act at the start of the game (Generic.PlayDungeonPassives), twists are played as the game starts
// (GameConfig.Player1PlotTwist → Generic.PlayPlotTwist), dummy effect cards, the Stench's swap, "cards cost half", Fatigue immunity,
// remembered cards. Live block shapes: the decoded Heist games (scratchpad boss-games).
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Loader;
using SabberStoneCore.src.Loader;
using static SabberStoneCore.CardSets.Client.Adventures.SharedAdventure.AdventureEffects;
using static SabberStoneCore.CardSets.Client.Adventures.SharedAdventure.AdventureTavernRules;
using SabberStoneCore.CardSets.Client.Adventures.SharedAdventure;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Model.RandomPools;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.CardSets.Client.Adventures.DalaranHeist
{
	internal static partial class HeistCardScripts
	{
		/// <summary>The Dalaran Heist's treasure pool (wiki The_Dalaran_Heist, Treasures: 29 dbf ids — "selected from one of three random
		/// cards from the pool of Treasure cards" after rounds 3 and 7): what "a random treasure" picks (The Box, Untold Splendor).</summary>
		internal static readonly string[] HeistTreasurePool =
		{
			"DALA_700", "DALA_701", "DALA_702", "DALA_703", "DALA_704", "DALA_705", "DALA_706", "DALA_707", "DALA_708", "DALA_709",
			"DALA_711", "DALA_712", "DALA_713", "DALA_714", "DALA_715", "DALA_716", "DALA_717", "DALA_718", "DALA_719", "DALA_720",
			"DALA_721", "DALA_722", "DALA_723", "DALA_724", "DALA_725", "DALA_726", "DALA_727", "DALA_729", "DALA_730",
		};

		/// <summary>A random Heist treasure, never the card generating it.</summary>
		private static Card HeistRandomTreasure(Game g, IEntity source)
		{
			string self = source is Enchantment ? "DALA_701" : source.Card.Id;
			var pool = HeistTreasurePool.Where(id => id != self).Select(TryCard).Where(card => card?.Implemented == true).ToArray();
			if (pool.Length == 0) return null;
			if (pool.Length > 1) g.OnRandomHappened(true);
			return pool[g.Random.Next(pool.Length)];
		}


		/// <summary>A player enchantment holding an aura (the passives' "… Player Enchantment": LOOTA_828e2, DALA_733e, GILA_813e…).</summary>
		private static CardDef HeistPlayerAura(IAura aura) => new CardDef(new Power { Aura = aura });

		private static void HeistTreasures(IDictionary<string, CardDef> cards)
		{
			HeistHeroPowers(cards);
			HeistPassives(cards);
			HeistTreasureCards(cards);
			HeistTwists(cards);
		}

		// =============================================================================================================== Hero Powers

		private static void HeistHeroPowers(IDictionary<string, CardDef> cards)
		{
			var friendlyMinion = new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_FRIENDLY_TARGET, 0 } };

			// [DALA_Druid_HP1] Lifebloom (2) — Restore a minion to full Health.
			cards.Add("DALA_Druid_HP1", new CardDef(TargetMinion, new Power { PowerTask = new HealFullTask(EntityType.TARGET) }));
			// [DALA_Druid_HP2] Touch of Bark (2) — Give a minion +1/+1. (DALA_Druid_HP2e "Barky")
			cards.Add("DALA_Druid_HP2", new CardDef(TargetMinion, new Power { PowerTask = new AddEnchantmentTask("DALA_Druid_HP2e", EntityType.TARGET) }));
			cards.Add("DALA_Druid_HP2e", new CardDef(new Power { Enchant = new Enchant(Effects.AttackHealth_N(1)) }));

			// [DALA_Hunter_HP1] Opportunist (2) — Give a minion +2 Attack this turn. (DALA_Hunter_HP1e: TAG_ONE_TURN_EFFECT)
			cards.Add("DALA_Hunter_HP1", new CardDef(TargetMinion, new Power { PowerTask = new AddEnchantmentTask("DALA_Hunter_HP1e", EntityType.TARGET) }));
			cards.Add("DALA_Hunter_HP1e", OneTurn(Effects.Attack_N(2)));
			// [DALA_Hunter_HP2] Pet Training (2) — Add a 1/1 Shifting Chameleon to your hand.
			// [DALA_Hunter_HP2t] Shifting Chameleon — Each turn this is in your hand, transform into a random 1-cost minion. The in-hand
			// shift of Shifter Zerus (OG_123) and Bandersmosh (DRG_096): the card changes in place, its outside enchantments gone, and the
			// new shape carries DALA_Hunter_HP2e "Shifting: Transforming into a random 1-cost minion", whose trigger makes the next shape.
			// (Once a turn: the enchantment remembers the turn it was attached on in its TAG_SCRIPT_DATA_NUM_1.)
			cards.Add("DALA_Hunter_HP2", new CardDef(new Dictionary<PlayReq, int> { { PlayReq.REQ_HAND_NOT_FULL, 0 } },
				new Power { PowerTask = new AddCardTo("DALA_Hunter_HP2t", EntityType.HAND) }));
			ISimpleTask chameleon = new CustomTask((g, c, s, t, stack) =>
			{
				IPlayable me = s is Enchantment e ? e.Target as IPlayable : s as IPlayable;
				if (me?.Zone?.Type != Zone.HAND || s is Enchantment shifting && shifting[GameTag.TAG_SCRIPT_DATA_NUM_1] == g.Turn) return;
				Card into = RandomCard(g, x => x.Type == CardType.MINION && x.Cost == 1);
				if (into == null) return;
				IPlayable now = Generic.ChangeEntityBlock(me.Controller, me, into, true);
				if (now?.Zone?.Type != Zone.HAND) return;
				Give(g, now, now, "DALA_Hunter_HP2e", g.Turn);
			});
			cards.Add("DALA_Hunter_HP2t", new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.TURN_START) { TriggerActivation = TriggerActivation.HAND, SingleTask = chameleon }
			}));
			cards.Add("DALA_Hunter_HP2e", new CardDef(new Power
			{
				Enchant = new Enchant(GameTag.SHIFTING, EffectOperator.SET, 1) { RemoveWhenPlayed = true },
				Trigger = new Trigger(TriggerType.TURN_START) { SingleTask = chameleon }
			}));
			// [DALA_Mage_HP1] Burning Wit (1) — Reduce the Cost of a random card in your hand by (2). (DALA_Mage_HP1e "Witty"; live 34
			// uses, e.g. live-session-20260929-122856)
			cards.Add("DALA_Mage_HP1", new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					if (c.HandZone.Count == 0) return;
					Give(g, s, c.HandZone[g.Random.Next(c.HandZone.Count)], "DALA_Mage_HP1e");
				})
			}));
			cards.Add("DALA_Mage_HP1e", new CardDef(new Power { Enchant = new Enchant(Effects.ReduceCost(2)) }));
			// [DALA_Mage_HP2] Frostburn (2) — Freeze a character. If it's already Frozen, deal 2 damage.
			cards.Add("DALA_Mage_HP2", new CardDef(TargetAny, new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					if (!(t is ICharacter target)) return;
					if (target.IsFrozen)
						Generic.DamageCharFunc((IPlayable)s, target, 2, false);
					else
						ComplexTask.Freeze(EntityType.TARGET).Process(g, c, s, t);
				})
			}));

			// [DALA_Paladin_HP1] Backup (2) — Add three 1/1 Silver Hand Recruits to your hand.
			cards.Add("DALA_Paladin_HP1", new CardDef(new Dictionary<PlayReq, int> { { PlayReq.REQ_HAND_NOT_FULL, 0 } },
				new Power { PowerTask = new AddCardTo("CS2_101t", EntityType.HAND, 3) }));
			// [DALA_Paladin_HP2] Boon of Light (2) — Give a friendly minion Divine Shield.
			cards.Add("DALA_Paladin_HP2", new CardDef(friendlyMinion, new Power { PowerTask = new SetGameTagTask(GameTag.DIVINE_SHIELD, 1, EntityType.TARGET) }));

			// [DALA_Priest_HP1] Distort (2) — Swap a minion's Attack and Health. (DALA_Priest_HP1e "Distorted")
			cards.Add("DALA_Priest_HP1", new CardDef(TargetMinion, new Power { PowerTask = new SwapAttackHealthTask(EntityType.TARGET, "DALA_Priest_HP1e") }));
			cards.Add("DALA_Priest_HP1e", new CardDef(new Power())); // (its record of the swap: the task sets the stats)
			// [DALA_Priest_HP2] Soothe (2) — Give a minion -2 Attack until your next turn. (DALA_Priest_HP2e "Soothed": its owner's next
			// turn start removes it, like EX1_196e)
			cards.Add("DALA_Priest_HP2", new CardDef(TargetMinion, new Power { PowerTask = new AddEnchantmentTask("DALA_Priest_HP2e", EntityType.TARGET) }));
			cards.Add("DALA_Priest_HP2e", new CardDef(new Power
			{
				Enchant = new Enchant(Effects.Attack_N(-2)),
				Trigger = new Trigger(TriggerType.TURN_START) { SingleTask = RemoveEnchantmentTask.Task }
			}));

			// [DALA_Rogue_HP1] Yoink! (2) — Add a random card to your hand (from another class).
			cards.Add("DALA_Rogue_HP1", new CardDef(new Dictionary<PlayReq, int> { { PlayReq.REQ_HAND_NOT_FULL, 0 } }, new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					var pool = OtherClassCards(g, c).ToList();
					if (pool.Count > 0) AddToHand(c, pool[g.Random.Next(pool.Count)]);
				})
			}));
			// [DALA_Rogue_HP2] Cut-less (2) — Deal 2 damage to an undamaged minion.
			cards.Add("DALA_Rogue_HP2", new CardDef(new Dictionary<PlayReq, int>
				{ { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_UNDAMAGED_TARGET, 0 } },
				new Power { PowerTask = new DamageTask(2, EntityType.TARGET) }));

			// [DALA_Shaman_HP1] Evolution (2) — Transform a friendly minion into one that costs (1) more (the Evolve rule: a random
			// minion of its Cost + 1; none of that Cost: nothing).
			cards.Add("DALA_Shaman_HP1", new CardDef(friendlyMinion, new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					if (!(t is Minion m) || m.Zone?.Type != Zone.PLAY) return;
					Card into = RandomMinionOfCost(g, m.Cost + 1);
					if (into != null) new TransformTask(into, EntityType.TARGET).Process(g, c, s, t);
				})
			}));
			// [DALA_Shaman_HP2] Refresh (2) — Draw a card. Overload: (1). (Overload from the client text: the engine's)
			// (SoloStone: a Hero Power's Overload is not the engine's; the power owes it itself)
			cards.Add("DALA_Shaman_HP2", new CardDef(new Power
			{
				PowerTask = ComplexTask.Create(new DrawTask(), new CustomTask((g, c, s, t, stack) =>
				{
					int owed = AddOverload(c, 1);
					if (owed > 0) g.TriggerManager.OnOverloadTrigger((IPlayable)s, owed);
				}))
			}));

			// [DALA_Warlock_HP1] Pain Split (2) — Take 2 damage. Deal 2 damage.
			cards.Add("DALA_Warlock_HP1", new CardDef(TargetAny, new Power
			{
				PowerTask = ComplexTask.Create(new DamageTask(2, EntityType.HERO),
					new DamageTask(2, EntityType.TARGET))
			}));
			// [DALA_Warlock_HP2] The Pact (2) — Take 2 damage. Summon a 2/2 Imp. (DALA_Warlock_HP2t "Devious Imp")
			cards.Add("DALA_Warlock_HP2", new CardDef(new Dictionary<PlayReq, int> { { PlayReq.REQ_NUM_MINION_SLOTS, 1 } }, new Power
			{
				PowerTask = ComplexTask.Create(new DamageTask(2, EntityType.HERO), new SummonTask("DALA_Warlock_HP2t"))
			}));

			// [DALA_Warrior_HP1] Invigorating Brew (2) — Deal 1 damage to a minion and give it +2 Attack. (DALA_Warrior_HP1e "Invigorated")
			cards.Add("DALA_Warrior_HP1", new CardDef(TargetMinion, new Power
			{
				PowerTask = ComplexTask.Create(new DamageTask(1, EntityType.TARGET),
					new AddEnchantmentTask("DALA_Warrior_HP1e", EntityType.TARGET))
			}));
			cards.Add("DALA_Warrior_HP1e", new CardDef(new Power { Enchant = new Enchant(Effects.Attack_N(2)) }));
			// [DALA_Warrior_HP2] Undermine (2) — Shuffle two Explosives into your opponent's deck.
			// [DALA_Warrior_HP2t] Improvised Explosive — Casts When Drawn. Take 3 damage. (its drawer's hero)
			cards.Add("DALA_Warrior_HP2", new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					for (int i = 0; i < 2 && !c.Opponent.DeckZone.IsFull; i++)
						Generic.ShuffleIntoDeck(c.Opponent, s, Entity.FromCard(c.Opponent, Cards.FromId("DALA_Warrior_HP2t"),
							new EntityData { [GameTag.CREATOR] = s.Id }));
				})
			}));
			cards.Add("DALA_Warrior_HP2t", DrawnExplosive(3));
		}

		private static CardDef DrawnExplosive(int damage) => new CardDef(new Power
		{
			PowerTask = new DamageTask(damage, EntityType.HERO),
			TopdeckTask = new CustomTask((g, c, s, t, stack) =>
			{
				new PlayTask(PlayType.SPELL, randTarget: true).Process(g, c, s, null,
					new TaskStack { Playables = new List<IPlayable> { (Spell)s } });
				if (g.State != State.COMPLETE && !c.Hero.IsDead) Generic.Draw(c);
			})
		}) { Configure = card => card.RefTags[GameTag.CASTSWHENDRAWN] = 1 };

		// =============================================================================================================== passives

		private static void HeistPassives(IDictionary<string, CardDef> cards)
		{
			// Passives act from the start of the game (Generic.PlayDungeonPassives): a copy is cast and its effect is usually a player
			// enchantment (live: "… Player Enchantment" ATTACHED to the player); the set-aside original only marks the deck list.

			// --------------------------------------------------------------------------------------- returning (Dungeon Run / Monster Hunt)

			// --------------------------------------------------------------------------------------- new in the Heist

			// [DALA_733] Emerald Goggles — The left-most card in your hand costs (2) less. Live (heist-session-20260929-122856; 222
			// DALA_733e2 sends): DALA_733e (AURA) on the player, DALA_733e2 "Cost reduced by (2)" on the left-most card, moving with it.
			cards.Add("DALA_733", new CardDef(new Power { PowerTask = new AddEnchantmentTask("DALA_733e", EntityType.CONTROLLER) }));
			cards.Add("DALA_733e", HeistPlayerAura(new Aura(AuraType.HAND, "DALA_733e2")
			{
				Condition = new SelfCondition(p => p.Zone?.Type == Zone.HAND && p.ZonePosition == 0), Restless = true
			}));
			cards.Add("DALA_733e2", new CardDef(new Power { Enchant = new Enchant(Effects.ReduceCost(2)) }));
			// [DALA_735] Robes of Gaudiness — Your cards cost half, but you can only play two cards each turn. Live
			// (live-session-20261001-162435 3379): DALA_735e on the player. (SoloStone: both halves are engine rules that read the player
			// enchantment — the cost in Actions/CostRules.cs AfterExternalCostAuras, rounded down after every other change; the limit in
			// Actions/PlayLockRules.cs BlocksPlay, every card in hand, drawn ones too, until the turn ends.)
			cards.Add("DALA_735", new CardDef(new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
				Enchantment.GetInstance(c, (IPlayable)s, c, Cards.FromId("DALA_735e"))) }));
			cards.Add("DALA_735e", new CardDef(new Power()));
			// [DALA_736] Stargazing — You can use your Hero Power twice each turn. It costs (1) less. Live (heist-session-20260929-122856):
			// DALA_736e (AURA) on the player, the Hero Power's COST lowered.
			cards.Add("DALA_736", new CardDef(new Power { PowerTask = new AddEnchantmentTask("DALA_736e", EntityType.CONTROLLER) }));
			// (SoloStone: the second use is the engine's Hero Power rule — Actions/HeroPower.cs counts this player's DALA_736e)
			cards.Add("DALA_736e", HeistPlayerAura(new Aura(AuraType.HEROPOWER, Effects.ReduceCost(1))));
			// [DALA_738] A Prince's Ring — Replace your starting Hero Power with a random Death Knight one. (the nine Death Knight Hero
			// Powers of Knights of the Frozen Throne — upstream's entourage)
			string[] dkPowers = { "ICC_831p", "ICC_828p", "ICC_833h", "ICC_832p", "ICC_834h", "ICC_830p", "ICC_481p", "ICC_829p", "ICC_827p" };
			cards.Add("DALA_738", new CardDef(dkPowers, new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					var pool = dkPowers.Select(TryCard).Where(x => x != null).ToList();
					if (pool.Count > 0) AdventureHeroPowers.Replace(c, s, pool[g.Random.Next(pool.Count)]);
				})
			}));
			// [DALA_740] Wondrous Wisdomball — Occasionally gives helpful advice. Live (live-session-20261005-140614): DALA_740e on the
			// player; its triggers: after you play a minion — DALA_740ts4 "Transform a minion into a random Legendary minion" cast at it
			// (TRIGGER index 15, 52810); when you play a spell — DALA_740e3 "Extra Spellcast" on the player, the spell casts twice
			// (TRIGGER index 18, MISSION_EVENT 523, 50216). The wiki lists ~21 kinds of advice (wiki Wondrous_Wisdomball, "it can trigger
			// almost every turn" late in a run); only these two are recorded — the rest and the chances are unknown (doubtful).
			// The client uses changes on the game entity to queue the Wisdomball portrait, subtitle and VO.
			void WisdomLine(Game game, int missionEvent)
			{
				if (game[GameTag.MISSION_EVENT] == missionEvent) game[GameTag.MISSION_EVENT] = 0;
				game[GameTag.MISSION_EVENT] = missionEvent;
			}
			cards.Add("DALA_740", new CardDef(new Power { PowerTask = ComplexTask.Create(
				new AddEnchantmentTask("DALA_740e", EntityType.CONTROLLER),
				new CustomTask((g, c, s, t, stack) => {
					if (g.Turn <= 1 && g.FirstPlayer == c) WisdomLine(g, 524);
				})) }));
			bool WisdomChance(Game g) => g.Random.Next(100) < 15;
			ISimpleTask WisdomTaunts() => new CustomTask((g, c, s, t, stack) =>
				PlayDummyEffect(c, s, "DALA_740ts5", c.Hero, () =>
				{
					for (int i = 0; i < 3 && !c.BoardZone.IsFull; i++)
						if (RandomBoardMinion(g, x => x.Taunt) is Card taunt)
						{
							if (i == 0) WisdomLine(g, 518);
							Summon(g, c, taunt, s);
						}
				}));
			cards.Add("DALA_740e", new CardDef(new Power
			{
				Trigger = new MultiTrigger(
					new Trigger(TriggerType.AFTER_PLAY_MINION)
					{
						TriggerSource = TriggerSource.FRIENDLY,
						Condition = new SelfCondition(p => p is Minion m && m.Zone?.Type == Zone.PLAY && WisdomChance(p.Game)),
						SingleTask = new CustomTask((g, c, s, t, stack) =>
						{
							if (!(t is Minion m) || m.Zone?.Type != Zone.PLAY) return;
							Card legend = RandomCard(g, x => x.Type == CardType.MINION && x.Rarity == Rarity.LEGENDARY && !IsColossal(x));
							if (legend == null) return;
							WisdomLine(g, 520);
							PlayDummyEffect(c, s, "DALA_740ts4", m, () => Generic.ChangeEntityBlock(c, m, legend, true));
						})
					},
					// (SoloStone: "Extra Spellcast" — after the spell, a copy of it is cast again, targets chosen randomly)
					new Trigger(TriggerType.AFTER_CAST)
					{
						TriggerSource = TriggerSource.FRIENDLY,
						Condition = new SelfCondition(p => WisdomChance(p.Game)),
						SingleTask = new CustomTask((g, c, s, t, stack) =>
						{
							if (t is Spell spell && !c.Hero.IsDead && !c.Opponent.Hero.IsDead)
							{
								WisdomLine(g, 519);
								CastSpellCopy(g, c, s, spell.Card);
							}
						})
					},
					// (2026-11-20) the rest of the advice, at the wiki's moments (wiki Wondrous_Wisdomball), each its client Tokenspell's
					// amounts; not recorded: their effect indexes and chances (the recorded two's chance) are DOUBT
					// "Drawing a minion or spell: Add 2-4 extra copies of it to your hand" — DALA_740ts: "2 - 5 extra copies"
					new Trigger(TriggerType.DRAW)
					{
						TriggerSource = TriggerSource.FRIENDLY,
						Condition = new SelfCondition(p => (p is Minion || p is Spell) && WisdomChance(p.Game)),
						SingleTask = new CustomTask((g, c, s, t, stack) =>
						{
							if (!(t is IPlayable drawn)) return;
							int n = g.Random.Next(2, 5 + 1);
							PlayDummyEffect(c, s, "DALA_740ts", drawn, () =>
							{
								if (n > 0 && !c.HandZone.IsFull) WisdomLine(g, 506);
								for (int i = 0; i < n && !c.HandZone.IsFull; i++) AddToHand(c, drawn.Card);
							});
						})
					},
					// "Start of turn and only having a few cards in hand: Add 3 random minions" (DALA_740ts3); an empty hand: 5 random cards
					// (DALA_740ts2 "Empty Hand")
					new Trigger(TriggerType.TURN_START)
					{
						Condition = new SelfCondition(p => p.Controller.HandZone.Count <= 2 && WisdomChance(p.Game)),
						SingleTask = new CustomTask((g, c, s, t, stack) =>
						{
							bool empty = c.HandZone.Count == 0;
							PlayDummyEffect(c, s, empty ? "DALA_740ts2" : "DALA_740ts3", c.Hero, () =>
							{
								for (int i = 0; i < (empty ? 5 : 3) && !c.HandZone.IsFull; i++)
									if (RandomCard(g, x => empty || x.Type == CardType.MINION) is Card card)
									{
										if (i == 0) WisdomLine(g, empty ? 509 : 514);
										AddToHand(c, card);
									}
							});
						})
					},
					// "Enemy summons a minion" / "Enemy minions attack your hero: Summon multiple minions with Taunt" (DALA_740ts5: 3)
					new Trigger(TriggerType.SUMMON)
					{
						TriggerSource = TriggerSource.OP_MINIONS,
						Condition = new SelfCondition(p => WisdomChance(p.Game)),
						SingleTask = WisdomTaunts()
					},
					new Trigger(TriggerType.ATTACK)
					{
						TriggerSource = TriggerSource.OP_MINIONS,
						Condition = new SelfCondition(p => p.Game.CurrentEventData?.EventTarget is Hero h && h.Controller != p.Controller && WisdomChance(p.Game)),
						SingleTask = WisdomTaunts()
					})
			}));

			// [DALA_741] Togwaggle's Dice — At the end of your turn, randomize the cost of all cards in your hand. (DALA_741e on the player,
			// DALA_741e2 "Roll the Dice: Cost manipulated" on each card.) Out of Games (outof.games/news/131): "Togwaggle's Dice does not
			// randomize between 0 and 10, it increases or decreases the cost of cards at random" — by how much isn't known: ours ±2
			// (doubtful), never below 0.
			cards.Add("DALA_741", new CardDef(new Power { PowerTask = new AddEnchantmentTask("DALA_741e", EntityType.CONTROLLER) }));
			cards.Add("DALA_741e", new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.TURN_END)
				{
					SingleTask = new CustomTask((g, c, s, t, stack) =>
					{
						int range = 2;
						foreach (IPlayable card in c.HandZone.ToList())
						{
							int change = g.Random.Next(-range, range + 1);
							// (never below 0: a decrease is at most the card's cost now)
							if (change < 0) change = -System.Math.Min(-change, card.Cost);
							if (change == 0) continue;
							Generic.AddEnchantmentBlock(g, Cards.FromId("DALA_741e2"), (IPlayable)s, card, change, 0, 0);
						}
					})
				}
			}));
			cards.Add("DALA_741e2", new CardDef(new Power
			{
				// TAG_SCRIPT_DATA_NUM_1 = the change, up or down (rolled when the dice roll)
				Enchant = new Enchant(Effects.AddCost(0)) { UseScriptTag = true },
			}));
			// [DALA_743] Dr. Boom's Remote — At the start of the game, summon three 1/1 Boom Bots (GVG_110t).
			cards.Add("DALA_743", new CardDef(new Power { PowerTask = new SummonTask("GVG_110t", 3, SummonSide.SPELL) }));
			// [DALA_744] Hagatha's Embrace — At the start of your turn, give a random minion in your hand +1/+1. (DALA_744e on the
			// player, DALA_744e2 "+1/+1", DALA_744d its dummy effect)
			cards.Add("DALA_744", new CardDef(new Power { PowerTask = new AddEnchantmentTask("DALA_744e", EntityType.CONTROLLER) }));
			cards.Add("DALA_744e", new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.TURN_START)
				{
					SingleTask = new CustomTask((g, c, s, t, stack) =>
					{
						var minions = c.HandZone.Where(p => IsMinionCard(p)).ToList();
						if (minions.Count == 0) return;
						IPlayable pick = minions[g.Random.Next(minions.Count)];
						Give(g, s, pick, "DALA_744e2");
					})
				}
			}));
			cards.Add("DALA_744e2", new CardDef(new Power { Enchant = new Enchant(Effects.AttackHealth_N(1)) }));
			// [DALA_745] The Hand of Rafaam — At the start of the game, give your opponent two 'Cursed!' cards (LOE_007t).
			cards.Add("DALA_745", new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					for (int i = 0; i < 2; i++) AddToHand(c.Opponent, Cards.FromId("LOE_007t"));
				})
			}));
			// [DALA_748] Elixir of Vile — Your spells cost Health instead of Mana. Live (heist-session-20260929-122856 16700): DALA_748e on
			// the player; the spells in hand get CARD_ALTERNATE_COST 1 (the engine's SPELLS_COST_HEALTH rule).
			cards.Add("DALA_748", new CardDef(new Power { PowerTask = new AddEnchantmentTask("DALA_748e", EntityType.CONTROLLER) }));
			cards.Add("DALA_748e", HeistPlayerAura(new Aura(AuraType.CONTROLLER, new Effect(GameTag.SPELLS_COST_HEALTH, EffectOperator.SET, 1))));
		}

		// =============================================================================================================== treasures

		private static void HeistTreasureCards(IDictionary<string, CardDef> cards)
		{
			// [DALA_700] Continuum Collider (4) — Take an extra turn. Your opponent takes an extra turn after. (the engine's turn queue:
			// this player once more, then the opponent twice; then turns alternate again)
			cards.Add("DALA_700", new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					if (g.CurrentPlayer != c) return;
					TurnQueueRules.Prepend(g, c, c.Opponent, c.Opponent);
				})
			}));
			// [DALA_701] The Box (0) — Each turn this is in your hand, transform it into a random treasure. (Can't be played: its own
			// play requirement; the in-hand shift as Shifting Chameleon's, DALA_701e "Sifting" on the new shape)
			ISimpleTask box = new CustomTask((g, c, s, t, stack) =>
			{
				IPlayable me = s is Enchantment e ? e.Target as IPlayable : s as IPlayable;
				if (me?.Zone?.Type != Zone.HAND || s is Enchantment sifting && sifting[GameTag.TAG_SCRIPT_DATA_NUM_1] == g.Turn) return;
				if (!(HeistRandomTreasure(g, s) is Card into)) return;
				IPlayable now = Generic.ChangeEntityBlock(me.Controller, me, into, true);
				if (now?.Zone?.Type == Zone.HAND) Give(g, now, now, "DALA_701e", g.Turn);
			});
			cards.Add("DALA_701", new CardDef(HeistTreasurePool, new Dictionary<PlayReq, int> { { PlayReq.REQ_CANNOT_PLAY_THIS, 0 } }, new Power
			{
				Trigger = new Trigger(TriggerType.TURN_START) { TriggerActivation = TriggerActivation.HAND, SingleTask = box }
			}));
			cards.Add("DALA_701e", new CardDef(new Power
			{
				Enchant = new Enchant(GameTag.SHIFTING, EffectOperator.SET, 1) { RemoveWhenPlayed = true },
				Trigger = new Trigger(TriggerType.TURN_START) { SingleTask = box }
			}));
			// [DALA_702] Gnomish Army Knife (5) — Give a minion Charge, Windfury, Divine Shield, Lifesteal, Poisonous, Taunt, and Stealth.
			// (DALA_702e "Tooled Up!"; live 9/9 NOTARGET)
			cards.Add("DALA_702", new CardDef(TargetMinion, new Power { PowerTask = new AddEnchantmentTask("DALA_702e", EntityType.TARGET) }));
			cards.Add("DALA_702e", new CardDef(new Power
			{
				Enchant = new Enchant(Effects.Charge, Effects.Windfury, new Effect(GameTag.DIVINE_SHIELD, EffectOperator.SET, 1), Effects.Lifesteal,
					new Effect(GameTag.POISONOUS, EffectOperator.SET, 1), Effects.TauntEff, Effects.StealthEff)
			}));
			// [DALA_703] The Muscle (4) — Battlecry: Add three random cards to your hand. They cost (0). (the client's generic "Costs (0)"
			// GBL_009e)
			cards.Add("DALA_703", new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					for (int i = 0; i < 3 && !c.HandZone.IsFull; i++)
						if (RandomCard(g, x => true) is Card card)
						{
							IPlayable got = Entity.FromCard(c, card, new EntityData { [GameTag.CREATOR] = s.Id });
							if (Generic.AddHandPhase.Invoke(c, got)) Give(g, s, got, "GBL_009e");
						}
				})
			}));
			// [DALA_704] Super Simian Sphere (5) — Summon King Mukla with Immune and Elusive. (EX1_014; no client enchantment: the keywords
			// on the new minion)
			cards.Add("DALA_704", new CardDef(new Dictionary<PlayReq, int> { { PlayReq.REQ_NUM_MINION_SLOTS, 1 } }, new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					if (c.BoardZone.IsFull) return;
					var mukla = (Minion)Entity.FromCard(c, Cards.FromId("EX1_014"), new EntityData { [GameTag.CREATOR] = s.Id });
					Generic.SummonBlock.Invoke(g, mukla, -1, s);
					if (mukla.Zone?.Type != Zone.PLAY) return;
					// (Elusive: "Can't be targeted by spells or Hero Powers"; the keywords on the new minion itself)
					mukla[GameTag.IMMUNE] = 1;
					mukla[GameTag.CANT_BE_TARGETED_BY_SPELLS] = 1;
					mukla[GameTag.CANT_BE_TARGETED_BY_HERO_POWERS] = 1;
				})
			}));
			// [DALA_706] EVIL Propaganda (10) — Take control of all enemy minions. (a full board: the rest die — rules C2 Z1, ControlTask)
			cards.Add("DALA_706", new CardDef(new Power { PowerTask = new ControlTask(EntityType.OP_MINIONS) }));
			// [DALA_707] Loyal Henchman (1) — Start of Game: Draw this. Taunt. Each turn this is in your hand, gain +1/+1. (DALA_707e
			// "Scheming"; live DALA_707 TRIGGER TARGET@start = itself)
			cards.Add("DALA_707", new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.TURN_START)
				{
					TriggerActivation = TriggerActivation.HAND,
					SingleTask = new CustomTask((g, c, s, t, stack) => { if (s is IPlayable me) Give(g, s, me, "DALA_707e"); })
				}
			})
			{
				Configure = card => StartOfGameRules.Declare(card, henchman =>
				{
					if (henchman.Zone == henchman.Controller.DeckZone) Generic.Draw(henchman.Controller, henchman);
				})
			});
			cards.Add("DALA_707e", new CardDef(new Power { Enchant = new Enchant(Effects.AttackHealth_N(1)) }));
			// [DALA_708] Untold Splendor (1) — Shuffle 5 random treasures into your deck.
			cards.Add("DALA_708", new CardDef(HeistTreasurePool, new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					for (int i = 0; i < 5 && !c.DeckZone.IsFull; i++)
						if (HeistRandomTreasure(g, s) is Card treasure)
							Generic.ShuffleIntoDeck(c, s, Entity.FromCard(c, treasure, new EntityData { [GameTag.CREATOR] = s.Id }));
				})
			}));
			// [DALA_709] Golden Candle (4) — Taunt. Battlecry: Replace ALL other cards with random Legendary minions. Live
			// (live-session-20261004-224614 11931): POWER 0 changes the opponent's cards, SLUSH_TIME 3000, POWER 1 the player's own (hands,
			// decks, boards: CHANGE_ENTITY each, CREATOR = the Candle, PREMIUM 1 — they turn golden).
			ISimpleTask CandleFor(bool opponent) => new CustomTask((g, c, s, t, stack) =>
			{
				Controller who = opponent ? c.Opponent : c;
				var all = who.HandZone.GetAll().Concat(who.DeckZone.GetAll()).Concat(who.BoardZone.Interactable)
					.Where(p => p.Id != s.Id && !p.ToBeDestroyed).ToList();
				foreach (IPlayable p in all)
				{
					Card legend = RandomCard(g, x => x.Type == CardType.MINION && x.Rarity == Rarity.LEGENDARY && (p.Zone?.Type != Zone.PLAY || !IsColossal(x)));
					if (legend == null) continue;
					IPlayable now = Generic.ChangeEntityBlock(who, p, legend, true);
					if (now != null) now[GameTag.PREMIUM] = 1;
				}
			});
			cards.Add("DALA_709", new CardDef(new Power { PowerTask = ComplexTask.Create(CandleFor(true), CandleFor(false)) }));
			// [DALA_711] Dreamgrove Ring (9) — Discover a Legendary minion. Summon five copies of it. (the pick is summoned, then four more
			// copies of it; a class or neutral Legendary of the match's pool, no Colossal)
			cards.Add("DALA_711", new CardDef(new Power
			{
				PowerTask = new DecisionSpellTask("adventure/DALA_711/v1",
                    DiscoverOffers((g, c) => MatchRandomPool.For(g, PoolDestination.Summon, controller: c).ClassAndNeutral(c.HeroClass)
                        .Where(x => x.Type == CardType.MINION && x.Rarity == Rarity.LEGENDARY && !IsColossal(x))),
                    new CustomTask((g, c, s, t, stack) =>
                    {
                        if (stack.Playables.FirstOrDefault() is not Minion picked || c.BoardZone.IsFull) return;
                        var definition = picked.Card;
                        Generic.RemoveFromZone(c, picked);
                        Generic.SummonBlock(g, picked, -1, s);
                        for (int i = 1; i < 5 && !c.BoardZone.IsFull; i++) Summon(g, c, definition, s);
                    }))
			}));
			// [DALA_713] Elder Taggawag (3) — Battlecry: Deal 4 damage to all enemy minions. Deathrattle: Shuffle this into your deck.
			cards.Add("DALA_713", new CardDef(new Power
			{
				PowerTask = new DamageTask(4, EntityType.OP_MINIONS),
				DeathrattleTask = new MoveToDeck(EntityType.SOURCE)
			}));
			// [DALA_714] THE... Candles? (3) — Twinspell ×3. Deal 3 damage to all enemy minions. (the copies DALA_714a/b/c come from the
			// client's ReplacementsWhenPlayed: Cards.OnPlayReplacement)
			ISimpleTask candles = new DamageTask(3, EntityType.OP_MINIONS, true);
			foreach (string id in new[] { "DALA_714", "DALA_714a", "DALA_714b", "DALA_714c" })
				cards.Add(id, new CardDef(new Power { PowerTask = candles }));
			// [DALA_715] Overpowered (2) — After you play a card this turn, replay it (targets chosen randomly). Live
			// (live-session-20261008-012951 2048-2225): DALA_715e (TAG_ONE_TURN_EFFECT) on the player; after a minion is played, a copy is
			// summoned in a TRIGGER on DALA_715e (CREATOR = it, no Battlecry); after a spell, a copy is cast (random target): PlayByEffect.
			cards.Add("DALA_715", new CardDef(new Power { PowerTask = new AddEnchantmentTask("DALA_715e", EntityType.CONTROLLER) }));
			cards.Add("DALA_715e", new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.AFTER_PLAY_CARD)
				{
					TriggerSource = TriggerSource.FRIENDLY,
					SingleTask = new CustomTask((g, c, s, t, stack) =>
					{
						if (t == null || t is HeroPower) return;
						PlayByEffect(g, c, s, t.Card);
					})
				}
			}));
			// [DALA_716] Fly-By (5) — Shuffle a Kadoom Bot into your opponent's deck. When drawn, it explodes for 50 damage.
			// [DALA_716t] Kadoom Bot — Casts When Drawn. You take 50 damage.
			cards.Add("DALA_716", new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					if (!c.Opponent.DeckZone.IsFull)
						Generic.ShuffleIntoDeck(c.Opponent, s, Entity.FromCard(c.Opponent, Cards.FromId("DALA_716t"), new EntityData { [GameTag.CREATOR] = s.Id }));
				})
			}));
			cards.Add("DALA_716t", DrawnExplosive(50));
			// [DALA_717] Case Study (1) — Discover a Quest Reward. (the nine Journey to Un'Goro rewards — upstream's entourage)
			string[] rewards = { "UNG_940t8", "UNG_116t", "UNG_067t1", "UNG_954t1", "UNG_942t", "UNG_829t1", "UNG_920t1", "UNG_934t1", "UNG_028t" };
			cards.Add("DALA_717", new CardDef(rewards, new Power
			{
				PowerTask = new DecisionSpellTask("adventure/DALA_717/v1",
                    DiscoverOffers((g, c) => rewards.Select(Cards.FromId)),
                    new CustomTask((g, c, s, t, stack) =>
                    {
                        if (stack.Playables.FirstOrDefault() is IPlayable picked)
                            Generic.AddHandPhase(c, c.SetasideZone.Remove(picked));
                    }))
			}));
			// [DALA_720] Swampqueen's Call (2) — Transform your minions into random Legendary minions. Repeatable this turn.
			// ("Repeatable this turn": client NON_KEYWORD_ECHO — the engine's Echo copy)
			cards.Add("DALA_720", new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					foreach (Minion m in c.BoardZone.Interactable.ToList())
					{
						Card legend = RandomCard(g, x => x.Type == CardType.MINION && x.Rarity == Rarity.LEGENDARY && !IsColossal(x));
						if (legend != null) Generic.ChangeEntityBlock(c, m, legend, true);
					}
				})
			}));
			// [DALA_721] Duplatransmogrifier (4) — Choose a friendly minion. Replace all minions in your Adventure deck with copies of it.
			// Live (live-session-20260929-183021 75509): in the game only DISPLAYED_CREATOR = the card on the minions of the deck; the run's
			// deck changes after the game. Each run minion slot is replaced unless it already holds the chosen minion in its current form
			// (RunDeckRules records the edits); in this game the deck's minions are only marked.
			cards.Add("DALA_721", new CardDef(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_FRIENDLY_TARGET, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } },
				new Power
				{
					PowerTask = new CustomTask((g, c, s, t, stack) =>
					{
						if (t is not Minion chosen || chosen.Untouchable || !RunDeckRules.HasSlots(c)) return;
						var upgrades = RunDeckRules.EnchantmentsOf(c, chosen);
						var runMinions = g.IdEntityDic.Values.Where(p =>
							RunDeckRules.OriginalDefinition(c, p) is Card original && original.Type == CardType.MINION
							&& (p != chosen || !original.IsSameCardAs(chosen.Card))).OrderBy(p => p.Id).ToList();
						foreach (IPlayable old in runMinions)
						{
							if (!RunDeckRules.Remove(c, old)) continue;
							var copy = Entity.FromCard(c, chosen.Card, new EntityData { [GameTag.CREATOR] = s.Id }, c.SetasideZone);
							RunDeckRules.Add(c, copy);
							foreach (var upgrade in upgrades)
								TavernRunBuff(c, s, copy, upgrade.Id);
							if (old.Zone?.Type == Zone.DECK) old[GameTag.DISPLAYED_CREATOR] = s.Id;
						}
					})
				}));
			// [DALA_722] Annoy-o Horn (7) — Fill your board with annoying minions. (Annoy-o-Tron, Annoy-o-Module, Psych-o-Tron: upstream's
			// entourage; one at random each)
			string[] annoying = { "BOT_911", "GVG_085", "OG_145" };
			cards.Add("DALA_722", new CardDef(annoying, new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					int n = c.BoardZone.FreeSpace;
					for (int i = 0; i < n && !c.BoardZone.IsFull; i++)
						Summon(g, c, Cards.FromId(annoying[g.Random.Next(annoying.Length)]), s);
				})
			}));
			// [DALA_723] Hyperblaster (3) — Poisonous. Your hero is Immune while attacking. (DALA_723e "Immune while attacking" on the hero,
			// like Gladiator's Longbow DS1_188e; live TRIGGER −1 TARGETS 22/22)
			cards.Add("DALA_723", new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.TARGET)
				{
					TriggerSource = TriggerSource.HERO, // (live: effect index −1, 22 of 22)
					SingleTask = new AddEnchantmentTask("DALA_723e", EntityType.HERO)
				}
			}));
			cards.Add("DALA_723e", new CardDef(new Power
			{
				Enchant = new Enchant(Effects.Immune),
				Trigger = new Trigger(TriggerType.AFTER_ATTACK) { TriggerSource = TriggerSource.HERO, SingleTask = RemoveEnchantmentTask.Task }
			}));
			// [DALA_724] Big Boomba (2) — Destroy ALL minions. Do it again at the start of your next turn. Live (live-session-20261008-012951
			// 111464 / 112052): DALA_724e on the player; at the start of the next turn a TRIGGER on it plays DALA_724d (the dummy) and
			// destroys every minion; then it is gone.
			cards.Add("DALA_724", new CardDef(new Power
			{
				PowerTask = ComplexTask.Create(new DestroyTask(EntityType.ALLMINIONS), new AddEnchantmentTask("DALA_724e", EntityType.CONTROLLER))
			}));
			cards.Add("DALA_724e", new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.TURN_START)
				{
					OwnerCondition = new SelfCondition(owner => owner is Enchantment { Target: Controller }),
					SingleTask = new CustomTask((g, c, s, t, stack) =>
					{
						new DestroyTask(EntityType.ALLMINIONS).Process(g, c, s, null);
						RemoveEnchantmentTask.Task.Process(g, c, s, null);
					})
				}
			}));
			// [DALA_725] Banana Split (2) — Give a friendly minion +2/+2. Summon two copies of it. (DALA_725e "Glowing Green"; the copies
			// keep the buff: SummonCopyTask copies its enchantments)
			cards.Add("DALA_725", new CardDef(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_FRIENDLY_TARGET, 0 } },
				new Power
				{
					PowerTask = ComplexTask.Create(new AddEnchantmentTask("DALA_725e", EntityType.TARGET),
						new SummonCopyTask(EntityType.TARGET), new SummonCopyTask(EntityType.TARGET))
				}));
			cards.Add("DALA_725e", new CardDef(new Power { Enchant = new Enchant(Effects.AttackHealth_N(2)) }));
			// [DALA_726] Master Scheme (3) — Deal @ damage. Draw @ card(s). Gain @ Armor. Summon @ Boom Bot(s). (Upgrades each turn!)
			// The number is the card's TAG_SCRIPT_DATA_NUM_1 (1 in the card data), +1 at each of its owner's turns in hand (live
			// live-session-20261008-012951 78600: TRIGGER on it, TARGET itself, NUM_1 2). Live (live-session-20261003-185040 96829): three
			// POWER blocks — damage + draw (0), Armor (1), Boom Bots (2); ours: damage + draw, then Armor + Boom Bots in the second
			// (index 1) block (doubtful: no third block).
			int Scheme(IEntity s) => System.Math.Max(1, s[GameTag.TAG_SCRIPT_DATA_NUM_1]);
			cards.Add("DALA_726", new CardDef(TargetAny, new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					int n = Scheme(s);
					if (t is ICharacter target) Generic.DamageCharFunc((IPlayable)s, target, n, true);
					for (int i = 0; i < n; i++) Generic.Draw(c);
					new ArmorTask(n).Process(g, c, s, null);
					int bots = System.Math.Min(n, c.BoardZone.FreeSpace);
					for (int i = 0; i < bots; i++) Summon(g, c, Cards.FromId("GVG_110t"), s);
				}),
				Trigger = new Trigger(TriggerType.TURN_START)
				{
					TriggerActivation = TriggerActivation.HAND,
					SingleTask = new CustomTask((g, c, s, t, stack) =>
					{
						s[GameTag.TAG_SCRIPT_DATA_NUM_1] = Scheme(s) + 1;
					})
				}
			}));
			// [DALA_727] Sow the Seeds (5) — Give all minions in your deck +3/+3. (DALA_727e "Seeds Sown")
			cards.Add("DALA_727", new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					foreach (IPlayable p in c.DeckZone.GetAll().Where(p => IsMinionCard(p)).ToList()) Give(g, s, p, "DALA_727e");
				})
			}));
			cards.Add("DALA_727e", new CardDef(new Power { Enchant = new Enchant(Effects.AttackHealth_N(3)) }));
			// [DALA_729] Dagwik Stickytoe (3) — Stealth. After this minion attacks a hero, steal a card from your opponent's hand.
			cards.Add("DALA_729", new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.AFTER_ATTACK)
				{
					TriggerSource = TriggerSource.SELF,
					Condition = new SelfCondition(p => p.Game.CurrentEventData?.EventTarget is Hero),
					SingleTask = new CustomTask((g, c, s, t, stack) =>
					{
						if (c.Opponent.HandZone.Count == 0 || c.HandZone.IsFull) return;
						IPlayable stolen = c.Opponent.HandZone[g.Random.Next(c.Opponent.HandZone.Count)];
						SwapRules.TransferHandCard(stolen, c, s);
					})
				}
			}));
			// [DALA_730] Murgatha (3) — Whenever you play a card, Overload one of your opponent's Mana Crystals. (OVERLOAD_OWED +1: locked on
			// their next turn)
			cards.Add("DALA_730", new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.PLAY_CARD)
				{
					TriggerSource = TriggerSource.FRIENDLY,
					Condition = new SelfCondition(p => !(p is HeroPower)),
					SingleTask = new CustomTask((g, c, s, t, stack) =>
					{
						var opponent = c.Opponent;
						int owed = AddOverload(opponent, 1);
						g.TriggerManager.OnOverloadTrigger(opponent.Hero, owed);
					})
				}
			}));
		}

		// =============================================================================================================== twists

		private static void HeistTwists(IDictionary<string, CardDef> cards)
		{
			// [DALA_829] Twist - The Coffers — Your opponent starts the game with a 'Cache of Cash.' Live (live-session-20260929-183021 417):
			// DALA_829t summoned for the opponent in the twist's POWER block (CREATOR = the twist).
			// [DALA_829t] Cache of Cash (0/3) — Deathrattle: Give each player two Coins. (wiki The_Dalaran_Heist: "When destroyed, two Coins
			// will be added to both players' hands.")
			cards.Add("DALA_829", new CardDef(new Power { PowerTask = new SummonOpTask("DALA_829t") }));
			cards.Add("DALA_829t", new CardDef(new Power
			{
				DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
				{
					foreach (Controller player in new[] { c, c.Opponent })
						for (int i = 0; i < 2; i++) AddToHand(player, Cards.FromId("GAME_005"));
				})
			}));
			// [DALA_830] Twist - The Finale — This run has four additional powerful bosses. (the run's: Chapter V has 12 bosses, HeistRuns;
			// nothing in the game)
			cards.Add("DALA_830", new CardDef(new Power { PowerTask = new CustomTask((g, c, s, t, stack) => { }) }));
			// Each minion gets its own Stinky enchantment. Drawing and playing a card keep the same swapped stats.
			cards.Add("DALA_831", new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					foreach (var minion in g.IdEntityDic.Values.OfType<Minion>()
						.Where(m => m.Zone?.Type is Zone.DECK or Zone.HAND or Zone.PLAY).ToArray())
						ApplyStench((IPlayable)s, minion);
					Generic.AddEnchantmentBlock(g, Cards.FromId("DALA_831e"), (IPlayable)s, c, 0, 0, 0);
				})
			}));
			cards.Add("DALA_831e", new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.ZONE)
				{
					TriggerSource = TriggerSource.ALL_MINIONS, FastExecution = true, EitherTurn = true,
					SingleTask = new CustomTask((g, c, s, t, stack) => ApplyStench((IPlayable)s, t as Minion))
				}
			}));
			cards.Add("DALA_831e2", new CardDef(new Power { Enchant = Enchants.Enchants.SetAttackHealthScriptTag }));
			// [DALA_832] Twist - The Prisons — Both players start the game with a 'Violet Prison.' wiki The_Dalaran_Heist (Chapter 2): "The
			// prisons are dormant, and they each contain a random minion. The prison will be replaced with the aforementioned minion after
			// a number of turns equal to the minion's mana cost. The minion cannot attack on the turn it is summoned unless it has Rush or
			// Charge." Live (session-20261120-132514 496-531, 920-927, 1976): the prison's TRIGGER block (index 2) right after it is made
			// names the minion inside (ALTERNATE_MOUSE_OVER_CARD = its dbf) and the turns left (ENCHANTMENT_BANNER_TEXT = its Cost); at each of
			// its owner's turn starts a TRIGGER_VISUAL block (index 0): the banner −1, TAG_SCRIPT_DATA_NUM_1 / SCORE_VALUE_2 = the turns gone;
			// the banner starts at the Cost + 3 (the card's NUM_2; Flamewaker 3 → 6, 4-Cost minions 7); once the turns gone reach the Cost
			// (wiki: "a number of turns equal to the minion's mana cost"; live 4 of 4) another TRIGGER block (index 1) CHANGE_ENTITYs the prison into the minion — the same entity, not a new summon.
			cards.Add("DALA_832", new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					foreach (Controller player in new[] { c, c.Opponent })
					{
						if (player.BoardZone.IsFull) continue;
						Card inside = RandomBoardMinion(g, x => x.Cost >= 0);
						if (inside == null) continue;
						var prison = (Minion)Entity.FromCard(player, Cards.FromId("DALA_832t"), new EntityData { [GameTag.CREATOR] = s.Id });
						Generic.SummonBlock.Invoke(g, prison, -1, s);
						if (prison.Zone?.Type != Zone.PLAY) continue;
						if (g.History) g.PowerHistory.Add(Kettle.PowerHistoryBuilder.BlockStart(BlockType.TRIGGER, prison.Id, "", -1, 0, effectIndex: 2));
						prison[GameTag.ALTERNATE_MOUSE_OVER_CARD] = inside.AssetId;
						prison[GameTag.ENCHANTMENT_BANNER_TEXT] = System.Math.Max(1, inside.Cost) + prison.Card[GameTag.TAG_SCRIPT_DATA_NUM_2]; // (live: Cost + 3)
						if (g.History) g.PowerHistory.Add(Kettle.PowerHistoryBuilder.BlockEnd());
					}
				})
			}));
			cards.Add("DALA_832t", new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.TURN_START)
				{
					SingleTask = new CustomTask((g, c, s, t, stack) =>
					{
						if (!(s is Minion prison) || prison.Zone?.Type != Zone.PLAY) return;
						int left = System.Math.Max(0, prison[GameTag.ENCHANTMENT_BANNER_TEXT] - 1);
						prison[GameTag.ENCHANTMENT_BANNER_TEXT] = left;
						prison[GameTag.TAG_SCRIPT_DATA_NUM_1] = prison[GameTag.TAG_SCRIPT_DATA_NUM_1] + 1;
						prison[GameTag.SCORE_VALUE_2] = prison[GameTag.TAG_SCRIPT_DATA_NUM_1];
						if (!(Cards.FromAssetId(prison[GameTag.ALTERNATE_MOUSE_OVER_CARD]) is Card inside) || prison[GameTag.TAG_SCRIPT_DATA_NUM_1] < System.Math.Max(1, inside.Cost)) return;
						if (g.History) g.PowerHistory.Add(Kettle.PowerHistoryBuilder.BlockStart(BlockType.TRIGGER, prison.Id, "", -1, 0, effectIndex: 1));
						prison[GameTag.DORMANT] = 0;
						prison[GameTag.DORMANT_VISUAL] = 0;
						prison[GameTag.UNTOUCHABLE] = 0;
						prison[GameTag.ALTERNATE_MOUSE_OVER_CARD] = 0;
						prison[GameTag.ENCHANTMENT_BANNER_TEXT] = 0;
						prison[GameTag.TAG_SCRIPT_DATA_NUM_1] = 0;
						prison[GameTag.SCORE_VALUE_2] = 0;
						// The in-place transform establishes the new form's Rush and Charge readiness.
						Generic.ChangeEntityBlock(c, prison, inside, true);
						if (g.History) g.PowerHistory.Add(Kettle.PowerHistoryBuilder.BlockEnd());
					})
				}
			}));
			// [DALA_833] Twist - The Carts — Both players can only have four minions. wiki The_Dalaran_Heist (Chapter 3): "Each player
			// always starts with three random Carts in play, they can either be a Dessert Cart, a Fish Cart, a Meat Cart, or a Fruit Cart.
			// They are dormant and cannot be removed." (DALA_833t / t2 / t3 / t4: UNTOUCHABLE permanents in the card data)
			string[] carts = { "DALA_833t", "DALA_833t2", "DALA_833t3", "DALA_833t4" };
			cards.Add("DALA_833", new CardDef(carts, new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					foreach (Controller player in new[] { c, c.Opponent })
						for (int i = 0; i < 3 && !player.BoardZone.IsFull; i++)
							Generic.SummonBlock.Invoke(g, (Minion)Entity.FromCard(player, Cards.FromId(carts[g.Random.Next(carts.Length)])), -1, s);
				})
			}));
		}

		internal static void ApplyStench(IPlayable source, Minion minion)
		{
			if (minion?.Card.Type != CardType.MINION || minion.AppliedEnchantments?.Any(e => e.Card.Id == "DALA_831e2") == true) return;
			int attack = minion.Health, health = minion.AttackDamage;
			var enchantment = Cards.FromId("DALA_831e2");
			Enchantment.GetInstance(source.Controller, source, minion, enchantment, attack, health);
			enchantment.Power.Enchant.ActivateTo(minion, attack, health);
		}
	}
}
