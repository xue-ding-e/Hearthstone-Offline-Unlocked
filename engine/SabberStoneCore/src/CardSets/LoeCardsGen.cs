#region copyright
// SabberStone, Hearthstone Simulator in C# .NET Core
// Copyright (C) 2017-2019 SabberStone Team, darkfriend77 & rnilva
//
// SabberStone is free software: you can redistribute it and/or modify
// it under the terms of the GNU Affero General Public License as
// published by the Free Software Foundation, either version 3 of the
// License.
// SabberStone is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
// GNU Affero General Public License for more details.
#endregion
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Enchants;
using SabberStoneCore.Conditions;
using SabberStoneCore.Model;
using SabberStoneCore.Enums;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;
using SabberStoneCore.src.Loader;

// ReSharper disable RedundantEmptyObjectOrCollectionInitializer

namespace SabberStoneCore.CardSets
{
	public class LoeCardsGen
	{
		private static void Druid(IDictionary<string, CardDef> cards)
		{
			// ----------------------------------------- MINION - DRUID
			// [LOE_050] Mounted Raptor - COST:3 [ATK:3/HP:2]
			// - Race: beast, Set: loe, Rarity: common
			// --------------------------------------------------------
			// Text: <b>Deathrattle:</b> Summon a random 1-Cost minion.
			// --------------------------------------------------------
			// GameTag:
			// - DEATHRATTLE = 1
			// --------------------------------------------------------
			cards.Add("LOE_050", new CardDef(new Power
			{
				// 37.0: a Deathrattle (it was a battlecry-slot task that fired on play).
				DeathrattleTask = ComplexTask.Create(
					new RandomMinionTask(GameTag.COST, 1),
					new SummonTask(SummonSide.DEATHRATTLE))
			}));

			// ----------------------------------------- MINION - DRUID
			// [LOE_051] Jungle Moonkin - COST:4 [ATK:4/HP:4]
			// - Race: beast, Set: loe, Rarity: rare
			// --------------------------------------------------------
			// Text: Both players have
			//       <b>Spell Damage +2</b>.
			// --------------------------------------------------------
			// GameTag:
			// - SPELLPOWER = 2
			// --------------------------------------------------------
			cards.Add("LOE_051", new CardDef(new Power
			{
				Aura = new Aura(AuraType.OPPONENT, new Effect(GameTag.SPELLPOWER, EffectOperator.ADD, 2))
			}));

			// ------------------------------------------ SPELL - DRUID
			// [LOE_115] Raven Idol - COST:1
			// - Set: loe, Rarity: common
			// --------------------------------------------------------
			// Text: <b>Choose One -</b>
			//       <b>Discover</b> a minion; or <b>Discover</b> a spell.
			// --------------------------------------------------------
			// GameTag:
			// - DISCOVER = 1
			// - CHOOSE_ONE = 1
			// - USE_DISCOVER_VISUALS = 1
			// --------------------------------------------------------
			cards.Add("LOE_115",
				//CHOOSE_ONE
				new CardDef());

		}

		private static void DruidNonCollect(IDictionary<string, CardDef> cards)
		{
			// ------------------------------------------ SPELL - DRUID
			// [LOE_115a] Break Free (*) - COST:1
			// - Set: loe,
			// --------------------------------------------------------
			// Text: <b>Discover</b> a minion.
			// --------------------------------------------------------
			// GameTag:
			// - DISCOVER = 1
			// - USE_DISCOVER_VISUALS = 1
			// --------------------------------------------------------
			cards.Add("LOE_115a", new CardDef(new Power
			{
				PowerTask = new DiscoverTask(DiscoverType.MINION),
			}));

			// ------------------------------------------ SPELL - DRUID
			// [LOE_115b] Awakened (*) - COST:1
			// - Set: loe,
			// --------------------------------------------------------
			// Text: <b>Discover</b> a spell.
			// --------------------------------------------------------
			// GameTag:
			// - DISCOVER = 1
			// - USE_DISCOVER_VISUALS = 1
			// --------------------------------------------------------
			cards.Add("LOE_115b", new CardDef(new Power
			{
				PowerTask = new DiscoverTask(DiscoverType.SPELL),
			}));

		}

		private static void Hunter(IDictionary<string, CardDef> cards)
		{
			// ---------------------------------------- MINION - HUNTER
			// [LOE_020] Desert Camel - COST:3 [ATK:2/HP:4]
			// - Race: beast, Set: loe, Rarity: common
			// --------------------------------------------------------
			// Text: <b>Battlecry:</b> Put a 1-Cost minion from each deck into the battlefield.
			// --------------------------------------------------------
			// GameTag:
			// - BATTLECRY = 1
			// --------------------------------------------------------
			cards.Add("LOE_020", new CardDef(new Power
			{
				PowerTask = ComplexTask.Create(
					new ConditionTask(EntityType.SOURCE, SelfCondition.IsNotBoardFull),
					new FlagTask(true, ComplexTask.Create(
						new IncludeTask(EntityType.DECK),
						new FilterStackTask(SelfCondition.IsTagValue(GameTag.COST, 1), SelfCondition.IsMinion),
						new RandomTask(1, EntityType.STACK),
						new RemoveFromDeck(EntityType.STACK),
						new SummonTask())),
					new ConditionTask(EntityType.SOURCE, SelfCondition.IsOpNotBoardFull),
					new FlagTask(true, ComplexTask.Create(
						new IncludeTask(EntityType.OP_DECK),
						new FilterStackTask(SelfCondition.IsTagValue(GameTag.COST, 1), SelfCondition.IsMinion),
						new RandomTask(1, EntityType.STACK),
						new RemoveFromDeck(EntityType.STACK),
						new SummonOpTask())))
			}));

			// ----------------------------------------- SPELL - HUNTER
			// [LOE_021] Dart Trap - COST:2
			// - Set: loe, Rarity: common
			// --------------------------------------------------------
			// Text: <b>Secret:</b> After an opposing Hero Power is used, deal $5 damage to a random enemy. @spelldmg
			// --------------------------------------------------------
			// GameTag:
			// - SECRET = 1
			// --------------------------------------------------------
			cards.Add("LOE_021", new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.INSPIRE)
				{
					EitherTurn = true,
					SingleTask = ComplexTask.Secret(ComplexTask.DamageRandomTargets(1, EntityType.ENEMIES, 5, true))
				}
			}));

			// ----------------------------------------- SPELL - HUNTER
			// [LOE_105] Explorer's Hat - COST:2
			// - Set: loe, Rarity: rare
			// --------------------------------------------------------
			// Text: Give a minion +1/+1 and "<b>Deathrattle:</b> Add an Explorer's Hat to your hand."
			// --------------------------------------------------------
			// PlayReq:
			// - REQ_TARGET_TO_PLAY = 0
			// - REQ_MINION_TARGET = 0
			// --------------------------------------------------------
			// RefTag:
			// - DEATHRATTLE = 1
			// --------------------------------------------------------
			cards.Add("LOE_105", new CardDef(new Dictionary<PlayReq, int>() {{PlayReq.REQ_TARGET_TO_PLAY,0},{PlayReq.REQ_MINION_TARGET,0}}, new Power
			{
				PowerTask = new AddEnchantmentTask("LOE_105e", EntityType.TARGET)
			}));

		}

		private static void HunterNonCollect(IDictionary<string, CardDef> cards)
		{
			// ----------------------------------- ENCHANTMENT - HUNTER
			// [LOE_105e] Explorer's Hat (*) - COST:0
			// - Set: loe,
			// --------------------------------------------------------
			// Text: +1/+1. <b>Deathrattle:</b> Add an Explorer's Hat to your hand.
			// --------------------------------------------------------
			cards.Add("LOE_105e", new CardDef(new Power
			{
				Enchant = new Enchant(Effects.AttackHealth_N(1)),
				DeathrattleTask = new AddCardTo("LOE_105", EntityType.HAND)
			}));

		}

		private static void Mage(IDictionary<string, CardDef> cards)
		{
			// ------------------------------------------ MINION - MAGE
			// [LOE_003] Ethereal Conjurer - COST:5 [ATK:6/HP:3]
			// - Set: loe, Rarity: common
			// --------------------------------------------------------
			// Text: <b>Battlecry: Discover</b> a spell.
			// --------------------------------------------------------
			// GameTag:
			// - BATTLECRY = 1
			// - DISCOVER = 1
			// - USE_DISCOVER_VISUALS = 1
			// --------------------------------------------------------
			cards.Add("LOE_003", new CardDef(new Power
			{
				PowerTask = new DiscoverTask(DiscoverType.SPELL)
			}));

			// ------------------------------------------ MINION - MAGE
			// [LOE_119] Animated Armor - COST:4 [ATK:4/HP:4]
			// - Set: loe, Rarity: rare
			// --------------------------------------------------------
			// Text: Your hero can only take 1 damage at a time.
			// --------------------------------------------------------
			cards.Add("LOE_119", new CardDef(new Power
			{
				// Hero damage caps need a target finalized by damage redirection.
			}));

			// ------------------------------------------- SPELL - MAGE
			// [LOE_002] Forgotten Torch - COST:3
			// - Set: loe, Rarity: common
			// --------------------------------------------------------
			// Text: Deal $3 damage. Shuffle a 'Roaring Torch' into your deck that deals 6 damage. @spelldmg
			// --------------------------------------------------------
			// PlayReq:
			// - REQ_TARGET_TO_PLAY = 0
			// --------------------------------------------------------
			cards.Add("LOE_002", new CardDef(new Dictionary<PlayReq, int>() {{PlayReq.REQ_TARGET_TO_PLAY,0}}, new Power
			{
				PowerTask = ComplexTask.Create(
						new DamageTask(3, EntityType.TARGET, true),
						new AddCardTo("LOE_002t", EntityType.DECK)),
			}));

		}

		private static void MageNonCollect(IDictionary<string, CardDef> cards)
		{
			// ------------------------------------------- SPELL - MAGE
			// [LOE_002t] Roaring Torch (*) - COST:3
			// - Set: loe,
			// --------------------------------------------------------
			// Text: Deal $6 damage. @spelldmg
			// --------------------------------------------------------
			// PlayReq:
			// - REQ_TARGET_TO_PLAY = 0
			// --------------------------------------------------------
			cards.Add("LOE_002t", new CardDef(new Dictionary<PlayReq, int>() {{PlayReq.REQ_TARGET_TO_PLAY,0}}, new Power
			{
				PowerTask = new DamageTask(6, EntityType.TARGET, true),
			}));

		}

		private static void Paladin(IDictionary<string, CardDef> cards)
		{
			// --------------------------------------- MINION - PALADIN
			// [LOE_017] Keeper of Uldaman - COST:4 [ATK:3/HP:4]
			// - Set: loe, Rarity: common
			// --------------------------------------------------------
			// Text: <b>Battlecry:</b> Set a minion's Attack and Health to 3.
			// --------------------------------------------------------
			// GameTag:
			// - BATTLECRY = 1
			// --------------------------------------------------------
			// PlayReq:
			// - REQ_TARGET_IF_AVAILABLE = 0
			// - REQ_MINION_TARGET = 0
			// --------------------------------------------------------
			cards.Add("LOE_017", new CardDef(new Dictionary<PlayReq, int>() {{PlayReq.REQ_TARGET_IF_AVAILABLE,0},{PlayReq.REQ_MINION_TARGET,0}}, new Power
			{
				PowerTask = new AddEnchantmentTask("LOE_017e", EntityType.TARGET)
			}));

			// ---------------------------------------- SPELL - PALADIN
			// [LOE_026] Anyfin Can Happen - COST:10
			// - Set: loe, Rarity: rare
			// --------------------------------------------------------
			// Text: Summon 7 Murlocs that died this game.
			// --------------------------------------------------------
			cards.Add("LOE_026", new CardDef(new Power
			{
				PowerTask = ComplexTask.Create(
						new IncludeTask(EntityType.GRAVEYARD),
						new FilterStackTask(SelfCondition.IsMinion, SelfCondition.IsRace(Race.MURLOC)),
						new RandomTask(7, EntityType.STACK),
						//new CopyTask(EntityType.STACK, 1),
						new SummonCopyTask(EntityType.STACK))
			}));

			// ---------------------------------------- SPELL - PALADIN
			// [LOE_027] Sacred Trial - COST:1
			// - Set: loe, Rarity: common
			// --------------------------------------------------------
			// Text: <b>Secret:</b> After your opponent has at least 3 minions and plays another, destroy it.
			// --------------------------------------------------------
			// GameTag:
			// - SECRET = 1
			// --------------------------------------------------------
			cards.Add("LOE_027", new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.AFTER_PLAY_MINION)
				{
					SingleTask = ComplexTask.Create(
						new ConditionTask(EntityType.EVENT_SOURCE, SelfCondition.IsStillInPlay),
						new FlagTask(true, ComplexTask.Create(
							new ConditionTask(EntityType.SOURCE, SelfCondition.IsOpBoardCount(4, RelaSign.GEQ)),
							new FlagTask(true, ComplexTask.Secret(new DestroyTask(EntityType.TARGET))))))
				}
			}));

		}

		private static void PaladinNonCollect(IDictionary<string, CardDef> cards)
		{
			// ---------------------------------- ENCHANTMENT - PALADIN
			// [LOE_017e] Watched (*) - COST:0
			// - Set: loe,
			// --------------------------------------------------------
			// Text: Stats changed to 3/3.
			// --------------------------------------------------------
			cards.Add("LOE_017e", new CardDef(new Power
			{
				Enchant = new Enchant(Effects.SetAttackHealth(3))
			}));

		}

		private static void Priest(IDictionary<string, CardDef> cards)
		{
			// ---------------------------------------- MINION - PRIEST
			// [LOE_006] Museum Curator - COST:2 [ATK:1/HP:2]
			// - Set: loe, Rarity: common
			// --------------------------------------------------------
			// Text: <b>Battlecry: Discover</b> a <b>Deathrattle</b> card.
			// --------------------------------------------------------
			// GameTag:
			// - BATTLECRY = 1
			// - DISCOVER = 1
			// - USE_DISCOVER_VISUALS = 1
			// --------------------------------------------------------
			// RefTag:
			// - DEATHRATTLE = 1
			// --------------------------------------------------------
			cards.Add("LOE_006", new CardDef(new Power
			{
				PowerTask = new DiscoverTask(DiscoverType.DEATHRATTLE)
			}));

			// ----------------------------------------- SPELL - PRIEST
			// [LOE_104] Entomb - COST:6
			// - Set: loe, Rarity: common
			// --------------------------------------------------------
			// Text: Choose an enemy minion.
			//       Shuffle it into your deck.
			// --------------------------------------------------------
			// PlayReq:
			// - REQ_TARGET_TO_PLAY = 0
			// - REQ_MINION_TARGET = 0
			// - REQ_ENEMY_TARGET = 0
			// --------------------------------------------------------
			cards.Add("LOE_104", new CardDef(new Dictionary<PlayReq, int>() {{PlayReq.REQ_TARGET_TO_PLAY,0},{PlayReq.REQ_MINION_TARGET,0},{PlayReq.REQ_ENEMY_TARGET,0}}, new Power
			{
				PowerTask = new MoveToDeck(EntityType.TARGET)
			}));

			// ----------------------------------------- SPELL - PRIEST
			// [LOE_111] Excavated Evil - COST:5
			// - Set: loe, Rarity: rare
			// --------------------------------------------------------
			// Text: Deal $3 damage to all minions.
			//       Shuffle this card into your opponent's deck. @spelldmg
			// --------------------------------------------------------
			cards.Add("LOE_111", new CardDef(new Power
			{
				PowerTask = ComplexTask.Create(
						new DamageTask(3, EntityType.ALLMINIONS, true),
						new AddCardTo("LOE_111", EntityType.OP_DECK)),
			}));

		}

		private static void Rogue(IDictionary<string, CardDef> cards)
		{
			// ----------------------------------------- MINION - ROGUE
			// [LOE_010] Pit Snake - COST:1 [ATK:2/HP:1]
			// - Race: beast, Set: loe, Rarity: common
			// --------------------------------------------------------
			// Text: <b>Poisonous</b>
			// --------------------------------------------------------
			// GameTag:
			// - POISONOUS = 1
			// --------------------------------------------------------
			cards.Add("LOE_010", new CardDef());

			// ----------------------------------------- MINION - ROGUE
			// [LOE_012] Tomb Pillager - COST:4 [ATK:5/HP:4]
			// - Set: loe, Rarity: common
			// --------------------------------------------------------
			// Text: <b>Deathrattle:</b> Add a Coin to your hand.
			// --------------------------------------------------------
			// GameTag:
			// - DEATHRATTLE = 1
			// --------------------------------------------------------
			cards.Add("LOE_012", new CardDef(new Power
			{
				DeathrattleTask = new AddCardTo("GAME_005", EntityType.HAND),
			}));

			// ----------------------------------------- MINION - ROGUE
			// [LOE_019] Unearthed Raptor - COST:3 [ATK:3/HP:4]
			// - Set: loe, Rarity: rare
			// --------------------------------------------------------
			// Text: <b>Battlecry:</b> Choose a friendly minion. Gain a copy of its_<b>Deathrattle</b>.
			// --------------------------------------------------------
			// GameTag:
			// - BATTLECRY = 1
			// --------------------------------------------------------
			// PlayReq:
			// - REQ_TARGET_IF_AVAILABLE = 0
			// - REQ_FRIENDLY_TARGET = 0
			// - REQ_TARGET_WITH_DEATHRATTLE = 0
			// --------------------------------------------------------
			// RefTag:
			// - DEATHRATTLE = 1
			// --------------------------------------------------------
			cards.Add("LOE_019", new CardDef(new Dictionary<PlayReq, int>() {{PlayReq.REQ_TARGET_IF_AVAILABLE,0},{PlayReq.REQ_FRIENDLY_TARGET,0},{PlayReq.REQ_TARGET_WITH_DEATHRATTLE,0}}, new Power
			{
				PowerTask = ComplexTask.Create(
					new GetGameTagTask(GameTag.ENTITY_ID, EntityType.TARGET),
					new AddEnchantmentTask("LOE_019e", EntityType.SOURCE, false, true))
			}));

		}

		private static void RogueNonCollect(IDictionary<string, CardDef> cards)
		{
			// ------------------------------------ ENCHANTMENT - ROGUE
			// [LOE_019e] Unearthed Raptor (*) - COST:0
			// - Set: loe,
			// --------------------------------------------------------
			// Text: Copied Deathrattle from {0}.
			// --------------------------------------------------------
			cards.Add("LOE_019e", new CardDef(new Power
			{
				//DeathrattleTask = ComplexTask.Create(
				//	new IncludeTask(EntityType.SOURCE),
				//	new IncludeTask(EntityType.TARGET, null, true),
				//	new FuncPlayablesTask(p =>
				//	{
				//		p[0].Game.IdEntityDic[p[1][GameTag.TAG_SCRIPT_DATA_NUM_1]].ActivateTask(PowerActivation.DEATHRATTLE, null, 0, p[0]);
				//		return null;
				//	}))
				DeathrattleTask = ActivateCapturedDeathrattleTask.Task
			}));

		}

		private static void Shaman(IDictionary<string, CardDef> cards)
		{
			// ---------------------------------------- MINION - SHAMAN
			// [LOE_016] Rumbling Elemental - COST:4 [ATK:2/HP:6]
			// - Race: elemental, Set: loe, Rarity: common
			// --------------------------------------------------------
			// Text: After you play a <b>Battlecry</b> minion, deal 2 damage to a random enemy.
			// --------------------------------------------------------
			// RefTag:
			// - BATTLECRY = 1
			// --------------------------------------------------------
			cards.Add("LOE_016", new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.AFTER_PLAY_MINION)
				{
					TriggerSource = TriggerSource.FRIENDLY,
					Condition = SelfCondition.IsBattlecryMinion,
					SingleTask = ComplexTask.DamageRandomTargets(1, EntityType.ENEMIES, 2)
				}
			}));

			// ---------------------------------------- MINION - SHAMAN
			// [LOE_018] Tunnel Trogg - COST:1 [ATK:1/HP:3]
			// - Set: loe, Rarity: common
			// --------------------------------------------------------
			// Text: Whenever you <b>Overload</b>, gain +1 Attack per locked Mana Crystal.
			// --------------------------------------------------------
			// RefTag:
			// - OVERLOAD = 1
			// --------------------------------------------------------
			cards.Add("LOE_018", new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.PLAY_CARD)
				{
					TriggerSource = TriggerSource.FRIENDLY,
					Condition = SelfCondition.IsOverloadCard,
					SingleTask = ComplexTask.Create(
						new GetGameTagTask(GameTag.OVERLOAD, EntityType.TARGET),
						new AddEnchantmentTask("LOE_018e", EntityType.SOURCE, true))
				}
			}));

			// ----------------------------------------- SPELL - SHAMAN
			// [LOE_113] Everyfin is Awesome - COST:7
			// - Set: loe, Rarity: rare
			// --------------------------------------------------------
			// Text: Give your minions +2/+2.
			//       Costs (1) less for each Murloc you control.
			// --------------------------------------------------------
			cards.Add("LOE_113", new CardDef(new Power
			{
				Aura = new AdaptiveCostEffect(p => p.Controller.BoardZone.GetAll(q => q.IsRace(Race.MURLOC)).Length),
				// 37.0: "Give your minions +2/+2" (the script gave every minion on both sides the buff).
				PowerTask = new AddEnchantmentTask("LOE_113e", EntityType.MINIONS)
			}));

		}

		private static void ShamanNonCollect(IDictionary<string, CardDef> cards)
		{
			// ----------------------------------- ENCHANTMENT - SHAMAN
			// [LOE_018e] Trogg No Stupid (*) - COST:0
			// - Set: loe,
			// --------------------------------------------------------
			// Text: Increased Attack.
			// --------------------------------------------------------
			cards.Add("LOE_018e", new CardDef(new Power
			{
				// TODO: revise this
				Enchant = Enchants.Enchants.AddAttackScriptTag
			}));

		}

		private static void Warlock(IDictionary<string, CardDef> cards)
		{
			// --------------------------------------- MINION - WARLOCK
			// [LOE_023] Dark Peddler - COST:2 [ATK:2/HP:2]
			// - Set: loe, Rarity: common
			// --------------------------------------------------------
			// Text: <b>Battlecry: Discover</b> a
			//       1-Cost card.
			// --------------------------------------------------------
			// GameTag:
			// - BATTLECRY = 1
			// - DISCOVER = 1
			// - USE_DISCOVER_VISUALS = 1
			// --------------------------------------------------------
			cards.Add("LOE_023", new CardDef(new Power
			{
				PowerTask = new DiscoverTask(DiscoverType.ONE_COST)
			}));

			// --------------------------------------- MINION - WARLOCK
			// [LOE_116] Reliquary Seeker - COST:1 [ATK:1/HP:1]
			// - Set: loe, Rarity: rare
			// --------------------------------------------------------
			// Text: <b>Battlecry:</b> If you have 6 other minions, gain +4/+4.
			// --------------------------------------------------------
			// GameTag:
			// - BATTLECRY = 1
			// --------------------------------------------------------
			cards.Add("LOE_116", new CardDef(new Power
			{
				PowerTask = ComplexTask.Create(
					new ConditionTask(EntityType.SOURCE, new SelfCondition(me => me.Controller.BoardZone.CountInteractable(
						other => other != me) >= 6)),
					new FlagTask(true, ComplexTask.Create(
						new FuncNumberTask(p => {
							if (p.Game.History) p.Game.PowerHistory.TargetRange(new[] { p.Id });
							return 0;
						}),
						new AddEnchantmentTask("LOE_009e", EntityType.SOURCE))))
			}));

			// ---------------------------------------- SPELL - WARLOCK
			// [LOE_007] Curse of Rafaam - COST:2
			// - Set: loe, Rarity: common
			// --------------------------------------------------------
			// Text: Give your opponent a 'Cursed!' card.
			//       While they hold it, they take 2 damage on their turn.
			// --------------------------------------------------------
			cards.Add("LOE_007", new CardDef(new Power
			{
				PowerTask = new AddCardTo("LOE_007t", EntityType.OP_HAND)
			}));

		}

		private static void WarlockNonCollect(IDictionary<string, CardDef> cards)
		{
			// ---------------------------------- ENCHANTMENT - WARLOCK
			// [LOE_009e] Sinister Power (*) - COST:0
			// - Set: loe,
			// --------------------------------------------------------
			// Text: +4/+4.
			// --------------------------------------------------------
			cards.Add("LOE_009e", new CardDef(new Power
			{
				Enchant = Enchants.Enchants.GetAutoEnchantFromText("LOE_009e")
			}));

			// ---------------------------------------- SPELL - WARLOCK
			// [LOE_007t] Cursed! (*) - COST:2
			// - Set: loe,
			// --------------------------------------------------------
			// Text: While this is in your hand, take 2 damage at the start of your turn.
			// --------------------------------------------------------
			// GameTag:
			// - ImmuneToSpellpower = 1
			// - EVIL_GLOW = 1
			// --------------------------------------------------------
			cards.Add("LOE_007t", new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.TURN_START)
				{
					TriggerActivation = TriggerActivation.HAND,
					SingleTask = new DamageTask(2, EntityType.HERO)
				}
			}));

		}

		private static void Warrior(IDictionary<string, CardDef> cards)
		{
			// --------------------------------------- MINION - WARRIOR
			// [LOE_009] Obsidian Destroyer - COST:7 [ATK:7/HP:7]
			// - Set: loe, Rarity: common
			// --------------------------------------------------------
			// Text: At the end of your turn, summon a 1/1 Scarab with <b>Taunt</b>.
			// --------------------------------------------------------
			// RefTag:
			// - TAUNT = 1
			// --------------------------------------------------------
			cards.Add("LOE_009", new CardDef(new Power
			{
				InfoCardId = "LOE_009e",
				Trigger = new Trigger(TriggerType.TURN_END)
				{
					SingleTask = new SummonTask("LOE_009t", SummonSide.RIGHT)
				}
			}));

			// --------------------------------------- MINION - WARRIOR
			// [LOE_022] Fierce Monkey - COST:3 [ATK:3/HP:4]
			// - Race: beast, Set: loe, Rarity: common
			// --------------------------------------------------------
			// Text: <b>Taunt</b>
			// --------------------------------------------------------
			// GameTag:
			// - TAUNT = 1
			// --------------------------------------------------------
			cards.Add("LOE_022", new CardDef());

			// --------------------------------------- WEAPON - WARRIOR
			// [LOE_118] Cursed Blade - COST:1 [ATK:2/HP:0]
			// - Set: loe, Rarity: rare
			// --------------------------------------------------------
			// Text: Double all damage dealt to your hero.
			// --------------------------------------------------------
			// GameTag:
			// - DURABILITY = 3
			// --------------------------------------------------------
			cards.Add("LOE_118", new CardDef(new Power
			{
				InfoCardId = "LOE_118e"
			}) { Configure = card =>
			{
				card.Tags[CombatRules.DoubleHeroDamage] = 1;
				card.Implemented = true;
			} });

		}

		private static void WarriorNonCollect(IDictionary<string, CardDef> cards)
		{
			// ---------------------------------- ENCHANTMENT - WARRIOR
			// [LOE_118e] Cursed Blade (*) - COST:0
			// - Set: loe,
			// --------------------------------------------------------
			// Text: Double all damage dealt to your hero.
			// --------------------------------------------------------
			cards.Add("LOE_118e", new CardDef());

			// --------------------------------------- MINION - WARRIOR
			// [LOE_009t] Scarab (*) - COST:1 [ATK:1/HP:1]
			// - Race: beast, Set: loe,
			// --------------------------------------------------------
			// Text: <b>Taunt</b>
			// --------------------------------------------------------
			// GameTag:
			// - TAUNT = 1
			// --------------------------------------------------------
			cards.Add("LOE_009t", new CardDef());

		}

		private static void Neutral(IDictionary<string, CardDef> cards)
		{
			// --------------------------------------- MINION - NEUTRAL
			// [LOE_011] Reno Jackson - COST:6 [ATK:4/HP:6]
			// - Set: loe, Rarity: legendary
			// --------------------------------------------------------
			// Text: <b>Battlecry:</b> If your deck has no duplicates, fully heal your hero.
			// --------------------------------------------------------
			// GameTag:
			// - ELITE = 1
			// - BATTLECRY = 1
			// - AFFECTED_BY_HEALING_DOES_DAMAGE = 1
			// --------------------------------------------------------
			cards.Add("LOE_011", new CardDef(new Power
			{
				PowerTask = ComplexTask.Create(
					new ConditionTask(EntityType.SOURCE, SelfCondition.IsNoDupeInDeck),
					new FlagTask(true, new HealFullTask(EntityType.HERO)))
			}));

			// --------------------------------------- MINION - NEUTRAL
			// [LOE_029] Jeweled Scarab - COST:2 [ATK:1/HP:1]
			// - Race: beast, Set: loe, Rarity: common
			// --------------------------------------------------------
			// Text: <b>Battlecry: Discover</b> a
			//       3-Cost card.
			// --------------------------------------------------------
			// GameTag:
			// - BATTLECRY = 1
			// - DISCOVER = 1
			// - USE_DISCOVER_VISUALS = 1
			// --------------------------------------------------------
			cards.Add("LOE_029", new CardDef(new Power
			{
				PowerTask = new DiscoverTask(DiscoverType.THREE_COST)
			}));

			// --------------------------------------- MINION - NEUTRAL
			// [LOE_038] Naga Sea Witch - COST:8 [ATK:5/HP:5]
			// - Set: loe, Rarity: epic
			// --------------------------------------------------------
			// Text: Your cards cost (5).
			// --------------------------------------------------------
			// GameTag:
			// - AURA = 1
			// --------------------------------------------------------
			cards.Add("LOE_038", new CardDef(new Power
			{
				Aura = new Aura(AuraType.HAND, Effects.SetCost(5))
			}));

			// --------------------------------------- MINION - NEUTRAL
			// [LOEA10_3] Murloc Tinyfin - COST:0 [ATK:1/HP:1]
			// - Race: murloc, Set: loe, Rarity: common
			// --------------------------------------------------------
			cards.Add("LOEA10_3", new CardDef());

			// --------------------------------------- MINION - NEUTRAL
			// [LOE_039] Gorillabot A-3 - COST:4 [ATK:3/HP:4]
			// - Race: mechanical, Set: loe, Rarity: common
			// --------------------------------------------------------
			// Text: <b>Battlecry:</b> If you control another Mech, <b>Discover</b> a Mech.
			// --------------------------------------------------------
			// GameTag:
			// - BATTLECRY = 1
			// - DISCOVER = 1
			// - USE_DISCOVER_VISUALS = 1
			// --------------------------------------------------------
			cards.Add("LOE_039", new CardDef(new Power
			{
				PowerTask = ComplexTask.Create(
					new ConditionTask(EntityType.SOURCE, new SelfCondition(LegacyPoweredUpRules.AnotherMech)),
					new FlagTask(true, new DiscoverTask(DiscoverType.MECHANICAL)))
			}));

			// --------------------------------------- MINION - NEUTRAL
			// [LOE_046] Huge Toad - COST:2 [ATK:3/HP:2]
			// - Race: beast, Set: loe, Rarity: common
			// --------------------------------------------------------
			// Text: <b>Deathrattle:</b> Deal 1 damage to a random enemy.
			// --------------------------------------------------------
			// GameTag:
			// - DEATHRATTLE = 1
			// --------------------------------------------------------
			cards.Add("LOE_046", new CardDef(new Power
			{
				DeathrattleTask = ComplexTask.DamageRandomTargets(1, EntityType.ENEMIES, 1)
			}));

			// --------------------------------------- MINION - NEUTRAL
			// [LOE_047] Tomb Spider - COST:4 [ATK:3/HP:3]
			// - Race: beast, Set: loe, Rarity: common
			// --------------------------------------------------------
			// Text: <b>Battlecry: Discover</b> a Beast.
			// --------------------------------------------------------
			// GameTag:
			// - BATTLECRY = 1
			// - DISCOVER = 1
			// - USE_DISCOVER_VISUALS = 1
			// --------------------------------------------------------
			cards.Add("LOE_047", new CardDef(new Power
			{
				PowerTask = new DiscoverTask(DiscoverType.BEAST)
			}));

			// --------------------------------------- MINION - NEUTRAL
			// [LOE_053] Djinni of Zephyrs - COST:5 [ATK:4/HP:6]
			// - Race: elemental, Set: loe, Rarity: epic
			// --------------------------------------------------------
			// Text: After you cast a spell on another friendly minion, cast a copy of it on this one.
			// --------------------------------------------------------
			// GameTag:
			// - 1059 = 1
			// --------------------------------------------------------
			cards.Add("LOE_053", new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.AFTER_CAST)
				{
					TriggerSource = TriggerSource.FRIENDLY,
					SingleTask = new CustomTask((g, c, s, t, stack) =>
					{
						// After you cast a spell on another friendly minion, cast a copy of it on this one.
						if (!(s is SabberStoneCore.Model.Entities.Minion djinni) || djinni.Zone?.Type != Zone.PLAY) return;
						if (!(t is SabberStoneCore.Model.Entities.Spell spell) || spell.Controller != c) return;
						int friendlyTarget = spell[SabberStoneCore.Actions.Generic.FriendlyMinionSpellTarget];
						if (friendlyTarget == 0 || friendlyTarget == djinni.Id) return;
						int mode = 0;
						foreach (var entry in c.PlayHistory) if (entry.SourceId == spell.Id) mode = entry.SubOption;
						var copy = (SabberStoneCore.Model.Entities.Spell)SabberStoneCore.Model.Entities.Entity.FromCard(c, spell.Card,
							new SabberStoneCore.Model.Entities.EntityData { [GameTag.CREATOR] = s.Id, [GameTag.DISPLAYED_CREATOR] = s.Id });
						copy.CardTarget = djinni.Id;
						SabberStoneCore.Actions.Generic.CastAutomaticSpell(c, g, copy, djinni, mode > 0 ? mode : 0, lockedTarget: true);
					})
				}
			}));

			// --------------------------------------- MINION - NEUTRAL
			// [LOE_061] Anubisath Sentinel - COST:5 [ATK:4/HP:4]
			// - Set: loe, Rarity: common
			// --------------------------------------------------------
			// Text: <b>Deathrattle:</b> Give a random friendly minion +3/+3.
			// --------------------------------------------------------
			// GameTag:
			// - DEATHRATTLE = 1
			// --------------------------------------------------------
			cards.Add("LOE_061", new CardDef(new Power
			{
				InfoCardId = "LOE_061e",
				DeathrattleTask = ComplexTask.Create(
					new RandomTask(1, EntityType.MINIONS_NOSOURCE),
					new AddEnchantmentTask("LOE_061e", EntityType.STACK))
			}));

			// --------------------------------------- MINION - NEUTRAL
			// [LOE_073] Fossilized Devilsaur - COST:8 [ATK:8/HP:8]
			// - Set: loe, Rarity: common
			// --------------------------------------------------------
			// Text: <b>Battlecry:</b> If you control a Beast, gain <b>Taunt</b>.
			// --------------------------------------------------------
			// GameTag:
			// - BATTLECRY = 1
			// --------------------------------------------------------
			// RefTag:
			// - TAUNT = 1
			// --------------------------------------------------------
			cards.Add("LOE_073", new CardDef(new Power
			{
				InfoCardId = "LOE_073e",
				PowerTask = ComplexTask.Create(
					new ConditionTask(EntityType.SOURCE, new SelfCondition(LegacyPoweredUpRules.AnotherBeast)),
					new FlagTask(true, new AddEnchantmentTask("LOE_073e", EntityType.SOURCE)))
			}));

			// --------------------------------------- MINION - NEUTRAL
			// [LOE_076] Sir Finley Mrrgglton - COST:1 [ATK:1/HP:3]
			// - Race: murloc, Set: loe, Rarity: legendary
			// --------------------------------------------------------
			// Text: <b>Battlecry: Discover</b> a new basic Hero Power.
			// --------------------------------------------------------
			// Entourage: DS1h_292, CS2_056, CS2_101, CS1h_001, CS2_049, CS2_102, CS2_083b, CS2_034, CS2_017
			// --------------------------------------------------------
			// GameTag:
			// - ELITE = 1
			// - BATTLECRY = 1
			// - DISCOVER = 1
			// - USE_DISCOVER_VISUALS = 1
			// --------------------------------------------------------
			cards.Add("LOE_076", new CardDef(new[] {"DS1h_292","CS2_056","CS2_101","CS1h_001","CS2_049","CS2_102","CS2_083b","CS2_034","CS2_017"}, new Power
			{
				PowerTask = new DiscoverTask(DiscoverType.BASIC_HEROPOWERS)
			}));

			// --------------------------------------- MINION - NEUTRAL
			// [LOE_077] Brann Bronzebeard - COST:3 [ATK:2/HP:4]
			// - Set: loe, Rarity: legendary
			// --------------------------------------------------------
			// Text: Your <b>Battlecries</b> trigger twice.
			// --------------------------------------------------------
			// GameTag:
			// - ELITE = 1
			// - AURA = 1
			// - 1429 = 58400
			// - TECH_LEVEL = 5
			// - IS_BACON_POOL_MINION = 1
			// --------------------------------------------------------
			// RefTag:
			// - BATTLECRY = 1
			// --------------------------------------------------------
			cards.Add("LOE_077", new CardDef(new Power
			{
				Aura = new Aura(AuraType.CONTROLLER, new Effect(GameTag.EXTRA_BATTLECRIES_BASE, EffectOperator.SET, 1))
			}));

			// --------------------------------------- MINION - NEUTRAL
			// [LOE_079] Elise Starseeker - COST:4 [ATK:3/HP:5]
			// - Set: loe, Rarity: legendary
			// --------------------------------------------------------
			// Text: <b>Battlecry:</b> Shuffle the 'Map to the Golden Monkey'   into your deck.
			// --------------------------------------------------------
			// GameTag:
			// - ELITE = 1
			// - BATTLECRY = 1
			// --------------------------------------------------------
			// PlayReq:
			// - REQ_FRIENDLY_TARGET = 0
			// - REQ_MINION_TARGET = 0
			// --------------------------------------------------------
			cards.Add("LOE_079", new CardDef(new Dictionary<PlayReq, int>() {{PlayReq.REQ_FRIENDLY_TARGET,0},{PlayReq.REQ_MINION_TARGET,0}}, new Power
			{
				PowerTask = new AddCardTo("LOE_019t", EntityType.DECK)
			}));

			// --------------------------------------- MINION - NEUTRAL
			// [LOE_086] Summoning Stone - COST:5 [ATK:0/HP:6]
			// - Set: loe, Rarity: rare
			// --------------------------------------------------------
			// Text: Whenever you cast a spell, summon a random minion of the same Cost.
			// --------------------------------------------------------
			cards.Add("LOE_086", new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.CAST_SPELL)
				{
					TriggerSource = TriggerSource.FRIENDLY,
					SingleTask = ComplexTask.Create(
						new GetGameTagTask(GameTag.TAG_LAST_KNOWN_COST_IN_HAND, EntityType.TARGET),
						new RandomMinionNumberTask(GameTag.COST),
						new SummonTask())
				}
			}));

			// --------------------------------------- MINION - NEUTRAL
			// [LOE_089] Wobbling Runts - COST:6 [ATK:2/HP:6]
			// - Set: loe, Rarity: rare
			// --------------------------------------------------------
			// Text: <b>Deathrattle:</b> Summon three 2/2 Runts.
			// --------------------------------------------------------
			// GameTag:
			// - DEATHRATTLE = 1
			// --------------------------------------------------------
			cards.Add("LOE_089", new CardDef(new Power
			{
				DeathrattleTask = ComplexTask.Create(
							// Each summon takes the dying minion's slot and pushes the earlier ones right, so the last summoned
							// is leftmost: Rascally, Wily, Grumbly read left to right.
							new SummonTask("LOE_089t3", SummonSide.DEATHRATTLE),
							new SummonTask("LOE_089t2", SummonSide.DEATHRATTLE),
							new SummonTask("LOE_089t", SummonSide.DEATHRATTLE))
			}));

			// --------------------------------------- MINION - NEUTRAL
			// [LOE_092] Arch-Thief Rafaam - COST:9 [ATK:7/HP:8]
			// - Set: loe, Rarity: legendary
			// --------------------------------------------------------
			// Text: <b>Battlecry: Discover</b> a powerful Artifact.
			// --------------------------------------------------------
			// GameTag:
			// - ELITE = 1
			// - BATTLECRY = 1
			// - DISCOVER = 1
			// - USE_DISCOVER_VISUALS = 1
			// --------------------------------------------------------
			cards.Add("LOE_092", new CardDef(new Power
			{
				PowerTask = new DiscoverTask(DiscoverType.ARTIFACT)
			}));

			// --------------------------------------- MINION - NEUTRAL
			// [LOE_107] Eerie Statue - COST:4 [ATK:7/HP:7]
			// - Set: loe, Rarity: rare
			// --------------------------------------------------------
			// Text: Can’t attack unless it’s the only minion on the battlefield.
			// --------------------------------------------------------
			cards.Add("LOE_107", new CardDef(new Power
			{
				// 37.0: "unless it's the only minion on the battlefield" (either side).
				Aura = new AdaptiveEffect(new SelfCondition(me =>
					me.Controller.BoardZone.AnyInteractable(other => other != me)
					|| me.Controller.Opponent.BoardZone.AnyInteractable()), GameTag.CANT_ATTACK)
			}));

			// --------------------------------------- MINION - NEUTRAL
			// [LOE_110] Ancient Shade - COST:4 [ATK:7/HP:4]
			// - Set: loe, Rarity: rare
			// --------------------------------------------------------
			// Text: <b>Battlecry:</b> Shuffle an 'Ancient Curse' into your deck that deals 7 damage to you when drawn.
			// --------------------------------------------------------
			// GameTag:
			// - BATTLECRY = 1
			// --------------------------------------------------------
			cards.Add("LOE_110", new CardDef(new Power
			{
				PowerTask = new AddCardTo("LOE_110t", EntityType.DECK)
			}));

		}

		private static void NeutralNonCollect(IDictionary<string, CardDef> cards)
		{
			// ---------------------------------- ENCHANTMENT - NEUTRAL
			// [LOE_030e] Hollow (*) - COST:0
			// - Set: loe,
			// --------------------------------------------------------
			// Text: Stats copied.
			// --------------------------------------------------------
			cards.Add("LOE_030e", new CardDef(new Power
			{
				// TODO [LOE_030e] Hollow && Test: Hollow_LOE_030e
				//PowerTask = null,
				//Trigger = null,
			}));

			// ---------------------------------- ENCHANTMENT - NEUTRAL
			// [LOE_038e] Seawitching (*) - COST:0
			// - Set: loe,
			// --------------------------------------------------------
			// Text: Costs (5).
			// --------------------------------------------------------
			cards.Add("LOE_038e", new CardDef(new Power
			{
				// TODO [LOE_038e] Seawitching && Test: Seawitching_LOE_038e
				//Enchant = Enchants.Enchants.GetAutoEnchantFromText("LOE_038e")
			}));

			// ---------------------------------- ENCHANTMENT - NEUTRAL
			// [LOE_061e] Power of the Titans (*) - COST:0
			// - Set: loe,
			// --------------------------------------------------------
			// Text: +3/+3.
			// --------------------------------------------------------
			cards.Add("LOE_061e", new CardDef(new Power
			{
				Enchant = Enchants.Enchants.GetAutoEnchantFromText("LOE_061e")
			}));

			// ---------------------------------- ENCHANTMENT - NEUTRAL
			// [LOE_073e] Fossilized (*) - COST:0
			// - Set: loe,
			// --------------------------------------------------------
			// Text: Has <b>Taunt</b>.
			// --------------------------------------------------------
			cards.Add("LOE_073e", new CardDef(new Power
			{
				Enchant = Enchants.Enchants.GetAutoEnchantFromText("LOE_073e")
			}));

			// ---------------------------------- ENCHANTMENT - NEUTRAL
			// [LOE_077e] Bronzebeard Battlecry (*) - COST:0
			// - Set: loe,
			// --------------------------------------------------------
			// Text: Your <b>Battlecries</b> trigger twice.
			// --------------------------------------------------------
			cards.Add("LOE_077e", new CardDef(new Power
			{
				// TODO [LOE_077e] Bronzebeard Battlecry && Test: Bronzebeard Battlecry_LOE_077e
				//Enchant = Enchants.Enchants.GetAutoEnchantFromText("LOE_077e")
			}));

			// ---------------------------------- ENCHANTMENT - NEUTRAL
			// [LOE_113e] Mrglllraawrrrglrur! (*) - COST:0
			// - Set: loe,
			// --------------------------------------------------------
			// Text: +2/+2.
			// --------------------------------------------------------
			cards.Add("LOE_113e", new CardDef(new Power
			{
				Enchant = Enchants.Enchants.GetAutoEnchantFromText("LOE_113e")
			}));

			// --------------------------------------- MINION - NEUTRAL
			// [LOE_016t] Rock (*) - COST:1 [ATK:0/HP:6]
			// - Set: loe,
			// --------------------------------------------------------
			// Text: <b>Taunt</b>
			// --------------------------------------------------------
			// GameTag:
			// - TAUNT = 1
			// --------------------------------------------------------
			cards.Add("LOE_016t", new CardDef());

			// --------------------------------------- MINION - NEUTRAL
			// [LOE_019t2] Golden Monkey (*) - COST:4 [ATK:6/HP:6]
			// - Set: loe,
			// --------------------------------------------------------
			// Text: <b>Taunt</b>
			//       <b>Battlecry:</b> Replace your hand and deck with <b>Legendary</b> minions.
			// --------------------------------------------------------
			// GameTag:
			// - TAUNT = 1
			// - BATTLECRY = 1
			// --------------------------------------------------------
			cards.Add("LOE_019t2", new CardDef(new Power
			{
				PowerTask = ComplexTask.Create(
					new ChangeEntityTask(EntityType.HAND, CardType.MINION, CardClass.INVALID, Rarity.LEGENDARY),
					new ChangeEntityTask(EntityType.DECK, CardType.MINION, CardClass.INVALID, Rarity.LEGENDARY))
			}));

			// --------------------------------------- MINION - NEUTRAL
			// [LOE_024t] Rolling Boulder (*) - COST:4 [ATK:0/HP:4]
			// - Set: loe,
			// --------------------------------------------------------
			// Text: At the end of your turn, destroy the minion to the left.
			// --------------------------------------------------------
			cards.Add("LOE_024t", new CardDef(new Power
			{
				// TODO [LOE_024t] Rolling Boulder && Test: Rolling Boulder_LOE_024t
				//PowerTask = null,
				//Trigger = null,
			}));

			// ---------------------------------------- SPELL - NEUTRAL
			// [LOEA16_3] Lantern of Power (*) - COST:10
			// - Set: loe,
			// --------------------------------------------------------
			// Text: Give a minion +10/+10.
			// --------------------------------------------------------
			// PlayReq:
			// - REQ_TARGET_TO_PLAY = 0
			// - REQ_MINION_TARGET = 0
			// --------------------------------------------------------
			cards.Add("LOEA16_3", new CardDef(new Dictionary<PlayReq, int>() {{PlayReq.REQ_TARGET_TO_PLAY,0},{PlayReq.REQ_MINION_TARGET,0}}, new Power
			{
				PowerTask = new AddEnchantmentTask("LOEA16_3e", EntityType.TARGET)
			}));

			// ----------------------------------- ENCHANTMENT - NEUTRAL
			// [LOEA16_3e] Lantern of Power (*) - COST:0
			// - Set: loe,
			// --------------------------------------------------------
			// Text: +10/+10.
			// --------------------------------------------------------
			cards.Add("LOEA16_3e", new CardDef(new Power
			{
				Enchant = new Enchant(Effects.AttackHealth_N(10))
			}));

			// ---------------------------------------- SPELL - NEUTRAL
			// [LOEA16_4] Timepiece of Horror (*) - COST:10
			// - Set: loe,
			// --------------------------------------------------------
			// Text: Deal $10 damage randomly split among all enemies. @spelldmg
			// --------------------------------------------------------
			cards.Add("LOEA16_4", new CardDef(new Power
			{
				PowerTask = new EnqueueTask(10, ComplexTask.DamageRandomTargets(1, EntityType.ENEMIES, 1), true)
			}));

			// ---------------------------------------- SPELL - NEUTRAL
			// [LOEA16_5] Mirror of Doom (*) - COST:10
			// - Set: loe,
			// --------------------------------------------------------
			// Text: Fill your board with 3/3 Mummy Zombies.
			// --------------------------------------------------------
			cards.Add("LOEA16_5", new CardDef(new Power
			{
				PowerTask = new SummonTask("LOEA16_5t", 7)
			}));

			// --------------------------------------- MINION - NEUTRAL
			// [LOEA16_5t] Mummy Zombie (*) - COST:3 [ATK:3/HP:3]
			// - Race: undead, Set: loe,
			// --------------------------------------------------------
			cards.Add("LOEA16_5t", new CardDef() { Configure = card => card.SetPrintedRaces(Race.UNDEAD) });

			// --------------------------------------- MINION - NEUTRAL
			// [LOE_089t] Rascally Runt (*) - COST:2 [ATK:2/HP:2]
			// - Set: loe,
			// --------------------------------------------------------
			cards.Add("LOE_089t", new CardDef());

			// --------------------------------------- MINION - NEUTRAL
			// [LOE_089t2] Wily Runt (*) - COST:2 [ATK:2/HP:2]
			// - Set: loe,
			// --------------------------------------------------------
			cards.Add("LOE_089t2", new CardDef());

			// --------------------------------------- MINION - NEUTRAL
			// [LOE_089t3] Grumbly Runt (*) - COST:2 [ATK:2/HP:2]
			// - Set: loe,
			// --------------------------------------------------------
			cards.Add("LOE_089t3", new CardDef());

			// ---------------------------------------- SPELL - NEUTRAL
			// [LOE_008] Eye of Hakkar (*) - COST:1
			// - Set: loe,
			// --------------------------------------------------------
			// Text: Take a secret from your opponent's deck and put it into the battlefield.
			// --------------------------------------------------------
			// PlayReq:
			// - REQ_MINION_TARGET = 0
			// --------------------------------------------------------
			cards.Add("LOE_008", new CardDef(new Dictionary<PlayReq, int>() {{PlayReq.REQ_MINION_TARGET,0}}, new Power
			{
				// TODO [LOE_008] Eye of Hakkar && Test: Eye of Hakkar_LOE_008
				//PowerTask = null,
				//Trigger = null,
			}));

			// ---------------------------------------- SPELL - NEUTRAL
			// [LOE_008H] Eye of Hakkar (*) - COST:1
			// - Set: loe,
			// --------------------------------------------------------
			// Text: Take a secret from your opponent's deck and put it into the battlefield.
			// --------------------------------------------------------
			cards.Add("LOE_008H", new CardDef(new Power
			{
				// TODO [LOE_008H] Eye of Hakkar && Test: Eye of Hakkar_LOE_008H
				//PowerTask = null,
				//Trigger = null,
			}));

			// ---------------------------------------- SPELL - NEUTRAL
			// [LOE_019t] Map to the Golden Monkey (*) - COST:2
			// - Set: loe,
			// --------------------------------------------------------
			// Text: Shuffle the Golden Monkey into your deck. Draw a card.
			// --------------------------------------------------------
			cards.Add("LOE_019t", new CardDef(new Power
			{
				PowerTask = ComplexTask.Create(
					new AddCardTo("LOE_019t2", EntityType.DECK),
					new DrawTask())
			}));

			// ---------------------------------------- SPELL - NEUTRAL
			// [LOE_110t] Ancient Curse (*) - COST:4
			// - Set: loe,
			// --------------------------------------------------------
			// Text: <b>Casts When Drawn</b>
			//       You take 7 damage.
			// --------------------------------------------------------
			// GameTag:
			// - ImmuneToSpellpower = 1
			// - TOPDECK = 1
			// --------------------------------------------------------
			// RefTag:
			// - CASTSWHENDRAWN = 1
			// --------------------------------------------------------
			cards.Add("LOE_110t", new CardDef(new Power
			{
				// Like Burrowing Mine (GVG_056t): the topdeck plays the curse (damage, then the graveyard),
				// and only the drawn cast draws the replacement. A copy played from hand (e.g. Shadow Visions)
				// just deals its damage; the draw belongs to Casts When Drawn, not to the spell itself.
				PowerTask = new DamageTask(7, EntityType.HERO),
				TopdeckTask = ComplexTask.Create(
					new IncludeTask(EntityType.SOURCE),
					new PlayTask(PlayType.SPELL),
					new DrawTask())
			}));

		}

		public static void AddAll(Dictionary<string, CardDef> cards)
		{
			Druid(cards);
			DruidNonCollect(cards);
			Hunter(cards);
			HunterNonCollect(cards);
			Mage(cards);
			MageNonCollect(cards);
			Paladin(cards);
			PaladinNonCollect(cards);
			Priest(cards);
			Rogue(cards);
			RogueNonCollect(cards);
			Shaman(cards);
			ShamanNonCollect(cards);
			Warlock(cards);
			WarlockNonCollect(cards);
			Warrior(cards);
			WarriorNonCollect(cards);
			Neutral(cards);
			NeutralNonCollect(cards);
		}
	}
}
