using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Conditions;
using SabberStoneCore.EffectSystem;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Identity;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.CardSets.Client.Adventures
{
    // The League of Explorers: Revived! (September 2019 solo Tavern Brawl, TB_LEAGUE_REVIVAL_*;
    // https://hearthstone.wiki.gg/wiki/The_League_of_Explorers:_Revived!).
    // Five-encounter fixed-hero Elise run: Terraviss -> Buried Finley -> Brann Bronzebeard (co-op vs King Krush, Untamed)
    // -> Reno Jackson -> Dark Pharaoh Tekahn. None of these event cards are collectible and all stay out of legacy pools.
    public static class LeagueRevivalCards
    {
        // Buried Finley Pile of Sand Deathrattle pool (7 minions, wiki: https://hearthstone.wiki.gg/wiki/Buried_Finley).
        public static readonly IReadOnlyList<string> SandPool = new[]
        {
            "LOE_009t",                       // Scarab (1/1 Taunt)
            "TRL_503",                        // Scarab Egg
            "ULD_174",                        // Serpent Egg
            "TB_LEAGUE_REVIVAL_FinleyChest",  // Sandy Chest
            "GIL_562",                        // Vilebrood Skitterer
            "LOE_009",                        // Obsidian Destroyer
            "OG_308",                         // Giant Sand Worm
        };

        // Sandy Chest Deathrattle pool (4 Marin fantastic treasures, wiki: https://hearthstone.wiki.gg/wiki/Sandy_Chest).
        public static readonly IReadOnlyList<string> ChestPool = new[]
        {
            "LOOT_998l", // Wondrous Wand
            "LOOT_998h", // Tolin's Goblet
            "LOOT_998k", // Golden Kobold
            "LOOT_998j", // Zarog's Crown
        };

        // Brann's Dino Buddies pool (22 dinosaurs, wiki: https://hearthstone.wiki.gg/wiki/Dino_Buddies).
        public static readonly IReadOnlyList<string> DinoPool = new[]
        {
            "UNG_085", // Emerald Hive Queen
            "UNG_914", // Raptor Hatchling
            "CS2_172", // Bloodfen Raptor
            "UNG_915", // Crackling Razormaw
            "UNG_009", // Ravasaur Runt
            "UNG_083", // Devilsaur Egg
            "UNG_109", // Elder Longneck
            "UNG_001", // Pterrordax Hatchling
            "UNG_082", // Thunder Lizard
            "UNG_075", // Vicious Fledgling
            "UNG_089", // Gentle Megasaur
            "UNG_962", // Lightfused Stegodon
            "UNG_047", // Ravenous Pterrordax
            "UNG_810", // Stegodon
            "UNG_087", // Bittertide Hydra
            "UNG_957", // Direhorn Hatchling
            "BOT_573", // Subject 9
            "UNG_100", // Verdant Longneck
            "UNG_925", // Ornery Direhorn
            "TRL_232", // Ironhide Direhorn
            "UNG_919", // Swamp King Dred
            "UNG_071", // Giant Mastodon
        };

        // Dark Pharaoh Tekahn EVIL Grasp Lackey pool (6 RoS + Uldum Lackeys).
        public static readonly IReadOnlyList<string> LackeyPool = new[]
        {
            "DAL_741", // Ethereal Lackey
            "DAL_613", // Faceless Lackey
            "DAL_739", // Goblin Lackey
            "DAL_614", // Kobold Lackey
            "ULD_616", // Titanic Lackey
            "DAL_615", // Witchy Lackey
        };

        // Private state tags inside CoopRules.IsInternalTag (34710..34719): Krush's <= 35 Health VO threshold and
        // Gatling Wand's fired-once escalation VO.
        private const GameTag KrushLowHealthVoSent = (GameTag)34712;
        private const GameTag GatlingEscalationVoSent = (GameTag)34718;

        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            // Player hero: Elise the Enlightened (Druid, Shapeshift CS2_017).
            register(56768, "TB_LEAGUE_REVIVAL_Elise", Plain);

            // Round 1 — Terraviss (30 Health) + Well Equipped (2 Mana, autocast).
            register(56769, "TB_LEAGUE_REVIVAL_Terraviss", Plain);
            register(57859, "TB_LEAGUE_REVIVAL_TerravisHp", card =>
            {
                BossRules.MarkStandingTrigger(card);
                card.Power = new Power
                {
                    Trigger = OpeningTurnEvent(16),
                    PowerTask = new CustomTask((game, controller, source, target, stack) =>
                    {
                        if (controller.Hero.Weapon != null)
                        {
                            new EffectContext(game, controller.Id, source.Id).GiveBuff(controller.Hero.Weapon.Id, "GIL_902e");
                            return;
                        }
                        var weapons = Cards.RandomPool(game, PoolDestination.Other, source, controller).All
                            .Where(c => c.Collectible && c.Type == CardType.WEAPON && c.Implemented)
                            .OrderBy(c => c.Id, StringComparer.Ordinal)
                            .Distinct(CardIdentity.Comparer)
                            .ToList();
                        if (weapons.Count == 0) return;
                        Card weapon = weapons[Pick(game, weapons.Count)];
                        new WeaponTask(weapon.Id).Process(game, controller, source, null);
                    })
                };
                Plain(card);
            });

            // Round 2 — Buried Finley (40 Health, CANT_DRAW, no cards played) + Shifting Sands + Pile of Sand + Sandy Chest.
            register(56235, "TB_LEAGUE_REVIVAL_FinleySandHero", card =>
            {
                BossRules.MarkDrawsNothing(card);
                BossRules.HoldCardsUntilTurn(card, int.MaxValue);
                Plain(card);
            });
            register(56785, "TB_LEAGUE_REVIVAL_FinleySandHP", card =>
            {
                BossRules.MarkStandingTrigger(card);
                card.Power = new Power
                {
                    Trigger = new Trigger(TriggerType.TURN_START)
                    {
                        EitherTurn = true,
                        Condition = new SelfCondition(p => p.Game.Turn == 1),
                        SingleTask = new CustomTask((game, controller, source, target, stack) =>
                        {
                            game[GameTag.MISSION_EVENT] = 10;
                            game[GameTag.MISSION_EVENT] = 20;
                        })
                    },
                    PowerTask = new CustomTask((game, controller, source, target, stack) =>
                    {
                        new DamageTask(1, EntityType.ALLMINIONS).Process(game, controller, source, null);
                        game.DeathProcessingAndAuraUpdate();
                        if (!controller.BoardZone.IsFull)
                            new SummonTask("TB_LEAGUE_REVIVAL_FinleySandPile").Process(game, controller, source, null);
                    })
                };
                Plain(card);
            });
            register(56236, "TB_LEAGUE_REVIVAL_FinleySandPile", card =>
            {
                card.Power = new Power
                {
                    Aura = new Aura(AuraType.HERO, Effects.Immune),
                    DeathrattleTask = new CustomTask((game, controller, source, target, stack) =>
                    {
                        if (controller.BoardZone.IsFull) return;
                        string chosen = SandPool[Pick(game, SandPool.Count)];
                        new SummonTask(chosen).Process(game, controller, source, null);
                        if (chosen == "OG_308") game[GameTag.MISSION_EVENT] = 21;
                    })
                };
                Plain(card);
            });
            register(56237, "TB_LEAGUE_REVIVAL_FinleyChest", card =>
            {
                card.Power = new Power
                {
                    DeathrattleTask = new CustomTask((game, controller, source, target, stack) =>
                    {
                        if (controller.Opponent.HandZone.IsFull) return;
                        string treasure = ChestPool[Pick(game, ChestPool.Count)];
                        Generic.AddHandPhase(controller.Opponent, Entity.FromCard(controller.Opponent, Cards.FromId(treasure)));
                    })
                };
                Plain(card);
            });
            register(56773, "TB_LEAGUE_REVIVAL_FinleyHero", Plain);
            register(57869, "TB_LEAGUE_REVIVAL_FinleyAIHero", Plain);
            register(58614, "TB_LEAGUE_REVIVAL_FinleyHistory", Plain);
            register(58506, "TB_LEAGUE_REVIVAL_FinleySwap", Plain);

            // Round 3 — Brann Bronzebeard (co-op ally) + Dino Buddies + King Krush, Untamed (8/60 Taunt Boss).
            register(57860, "TB_LEAGUE_REVIVAL_BrannAIHero", Plain);
            register(57862, "TB_LEAGUE_REVIVAL_BrannAIHp", card =>
            {
                BossRules.MarkStandingTrigger(card);
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_NUM_MINION_SLOTS, 1 } });
                card.Power = new Power
                {
                    Trigger = new MultiTrigger(
                        new Trigger(TriggerType.TURN_START)
                        {
                            EitherTurn = true,
                            Condition = new SelfCondition(p => p.Game.Turn == 1),
                            SingleTask = new CustomTask((game, controller, source, target, stack) =>
                            {
                                game[GameTag.MISSION_EVENT] = 12;
                                game[GameTag.MISSION_EVENT] = 30;
                            })
                        },
                        TurnStartEvent(2, 32)),
                    PowerTask = new CustomTask((game, controller, source, target, stack) =>
                    {
                        if (controller.BoardZone.IsFull) return;
                        string dino = DinoPool[Pick(game, DinoPool.Count)];
                        new SummonTask(dino).Process(game, controller, source, null);
                    })
                };
                Plain(card);
            });
            register(57867, "TB_LEAGUE_REVIVAL_BrannBoss", card =>
            {
                card.Power = new Power
                {
                    Trigger = new MultiTrigger(
                        new Trigger(TriggerType.TAKE_DAMAGE)
                        {
                            TriggerSource = TriggerSource.SELF,
                            Condition = new SelfCondition(p => p[KrushLowHealthVoSent] == 0 && p is Minion m && m.Health <= 35),
                            SingleTask = new CustomTask((game, controller, source, target, stack) =>
                            {
                                source[KrushLowHealthVoSent] = 1;
                                game[GameTag.MISSION_EVENT] = 31;
                            })
                        },
                        new Trigger(TriggerType.TURN_END)
                        {
                            EitherTurn = true,
                            SingleTask = new CustomTask((game, controller, source, target, stack) =>
                                KrushEndOfTurn(game, source as Minion))
                        })
                };
                // King Krush, Untamed is a co-op boss (its death wins for the team; either hero dying loses),
                // but unlike Nefarian it CAN be targeted by spells. His Taunt and these two triggers are the fight
                // itself, so he cannot be silenced either (Minion.Silence honors the tag).
                card.Tags[GameTag.CANT_BE_SILENCED] = 1;
                CoopRules.MarkBoss(card, blocksTargetedSpells: false);
                Plain(card);
            });
            register(58613, "TB_LEAGUE_REVIVAL_BrannHistory", Plain);

            // Round 4 — Reno Jackson (avoids direct hero attacks/burn) + Gatling Wand (1 Mana, autocast, escalating damage).
            register(57863, "TB_LEAGUE_REVIVAL_RenoAIHero", card =>
            {
                BossRules.MarkAvoidsEnemyHero(card);
                Plain(card);
            });
            register(57864, "TB_LEAGUE_REVIVAL_RenoAIHp", card =>
            {
                BossRules.MarkStandingTrigger(card);
                card.Power = new Power
                {
                    // The wand escalates every one of Reno's turns ("Increases Each Turn!"), not every activation: a
                    // turn on which the Hero Power was unavailable (e.g. Mindbreaker) still counts.
                    Trigger = new MultiTrigger(
                        new Trigger(TriggerType.TURN_START)
                        {
                            EitherTurn = true,
                            Condition = new SelfCondition(p => p.Game.Turn == 1),
                            SingleTask = new CustomTask((game, controller, source, target, stack) =>
                            {
                                game[GameTag.MISSION_EVENT] = 14;
                                game[GameTag.MISSION_EVENT] = 40;
                            })
                        },
                        new Trigger(TriggerType.TURN_START)
                        {
                            Condition = new SelfCondition(p => p.Game.HistoryFacts.Query.TurnsTaken(p.Controller.Id) >= 2),
                            SingleTask = new CustomTask((game, controller, source, target, stack) =>
                                source[GameTag.TAG_SCRIPT_DATA_NUM_1] = Math.Max(3, source[GameTag.TAG_SCRIPT_DATA_NUM_1]) + 1)
                        }),
                    PowerTask = new CustomTask((game, controller, source, target, stack) =>
                    {
                        int missiles = Math.Max(3, source[GameTag.TAG_SCRIPT_DATA_NUM_1]);
                        SplitHits.Inline(game, controller, source, missiles,
                            ComplexTask.DamageRandomTargets(1, EntityType.ENEMIES, 1), deathProcessing: false);
                        // The escalation VO fires once, on the first cast of four missiles or more.
                        if (missiles >= 4 && source[GatlingEscalationVoSent] == 0)
                        {
                            source[GatlingEscalationVoSent] = 1;
                            game[GameTag.MISSION_EVENT] = 41;
                        }
                    })
                };
                Plain(card);
            });
            register(58615, "TB_LEAGUE_REVIVAL_RenoHistory", Plain);

            // Round 5 — Dark Pharaoh Tekahn + EVIL Grasp (2 Mana, autocast: add random Lackey; all Lackeys are 4/4).
            register(57865, "TB_LEAGUE_REVIVAL_TekahnAIHero", Plain);
            register(57866, "TB_LEAGUE_REVIVAL_TekahnAIHp", card =>
            {
                BossRules.MarkStandingTrigger(card);
                card.Power = new Power
                {
                    Trigger = new Trigger(TriggerType.TURN_START)
                    {
                        EitherTurn = true,
                        Condition = new SelfCondition(p => p.Game.Turn == 1),
                        SingleTask = new CustomTask((game, controller, source, target, stack) =>
                        {
                            game[GameTag.MISSION_EVENT] = 50;
                            // Attach ULD_168e (all Lackeys are 4/4 in hand and on board) to both controllers.
                            new AddEnchantmentTask("ULD_168e", EntityType.CONTROLLER).Process(game, controller, source, null);
                            new AddEnchantmentTask("ULD_168e", EntityType.OP_CONTROLLER).Process(game, controller, source, null);
                            game.AuraUpdate();
                        })
                    },
                    PowerTask = new CustomTask((game, controller, source, target, stack) =>
                    {
                        if (controller.HandZone.IsFull) return;
                        string lackey = LackeyPool[Pick(game, LackeyPool.Count)];
                        Generic.AddHandPhase(controller, Entity.FromCard(controller, Cards.FromId(lackey)));
                    })
                };
                Plain(card);
            });
        }

        // At the end of each turn, King Krush switches to the player who just ended their turn (destroying their board first
        // if they ended with 7 minions), then attacks a random enemy character on the opposing side.
        private static void KrushEndOfTurn(Game game, Minion krush)
        {
            if (krush == null || krush.Zone?.Type != Zone.PLAY || krush.IsDead || game.State == State.COMPLETE) return;
            Controller destination = game.CurrentPlayer;
            if (krush.Controller != destination)
            {
                if (destination.BoardZone.IsFull)
                {
                    foreach (Minion m in destination.BoardZone.Interactable.ToList())
                    {
                        DeathContextRules.RecordDestroy(m, krush);
                        m.Destroy();
                    }
                    CoopRules.ResolveBoardClear(game, destination);
                }
                if (destination.BoardZone.IsFull || krush.Zone?.Type != Zone.PLAY || krush.IsDead || game.State == State.COMPLETE) return;
                new ControlTask(EntityType.SOURCE, opposite: true).Process(game, krush.Controller, krush, null);
            }
            if (krush.Zone?.Type != Zone.PLAY || krush.IsDead || game.State == State.COMPLETE) return;

            Controller victimSide = krush.Controller.Opponent;
            var targets = new List<ICharacter>();
            if (victimSide.Hero != null && !victimSide.Hero.IsDead && !victimSide.Hero.IsImmune)
                targets.Add(victimSide.Hero);
            foreach (Minion m in victimSide.BoardZone.Interactable)
                if (!m.IsDead && !m.IsImmune) targets.Add(m);
            if (targets.Count == 0) return;

            ICharacter target = targets[Pick(game, targets.Count)];
            new AttackTask(EntityType.SOURCE, EntityType.TARGET).Process(game, krush.Controller, krush, target);
            game.DeathProcessingAndAuraUpdate();
            CoopRules.CheckBoss(game);
            game.CheckDeadHeroes();
        }

        private static Trigger OpeningTurnEvent(int missionEvent) => new Trigger(TriggerType.TURN_START)
        {
            EitherTurn = true,
            Condition = new SelfCondition(p => p.Game.Turn == 1),
            SingleTask = new CustomTask((game, controller, source, target, stack) => game[GameTag.MISSION_EVENT] = missionEvent)
        };

        private static Trigger TurnStartEvent(int turn, int missionEvent) => new Trigger(TriggerType.TURN_START)
        {
            Condition = new SelfCondition(p => p.Game.HistoryFacts.Query.TurnsTaken(p.Controller.Id) == turn),
            SingleTask = new CustomTask((game, controller, source, target, stack) => game[GameTag.MISSION_EVENT] = missionEvent)
        };

        private static int Pick(Game game, int count)
        {
            game.OnRandomHappened(true);
            return game.Random.Next(count);
        }

        internal static void Plain(Card card)
        {
            card.Implemented = true;
            card.ExcludeFromLegacyRandomPools = true;
        }
    }
}
