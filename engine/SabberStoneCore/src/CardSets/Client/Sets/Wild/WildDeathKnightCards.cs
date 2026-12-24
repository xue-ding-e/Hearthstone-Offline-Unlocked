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
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.CardSets.Client.Sets.Wild
{
    internal static class WildDeathKnightCards
    {
        internal static readonly string[] CollectibleIds = new[] {
            "RLK_015", "RLK_018", "RLK_034", "RLK_035", "RLK_038", "RLK_039", "RLK_042",
            "RLK_051", "RLK_057", "RLK_122", "RLK_705", "RLK_730", "JAM_006", "JAM_008",
            "RLK_071", "RLK_077", "RLK_012", "RLK_504", "RLK_711", "RLK_741", "RLK_752",
            "RLK_516", "NX2_036", "ETC_526", "JAM_005", "JAM_007"
        };

        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            void Register(int dbfId, string id, Action<Card> configure = null)
            {
                register(dbfId, id, card => {
                    card.Implemented = true;
                    card.ExcludeFromLegacyRandomPools = true;
                    configure?.Invoke(card);
                });
            }

            // Howling Blast
            Register(78317, "RLK_015", card => SetTargetedPower(card, ComplexTask.Create(
                new DamageTask(3, EntityType.TARGET, true),
                ComplexTask.Freeze(EntityType.TARGET),
                new DamageTask(1, EntityType.ENEMIES_NOTARGET, true)),
                PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_ENEMY_TARGET));
            Register(78320, "RLK_018", card => SetTargetedPower(card, new CustomTask(PlagueStrike),
                PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET));
            Register(78332, "RLK_034", card => SetTargetedPower(card, new CustomTask(HeartStrike),
                PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET));
            Register(78333, "RLK_035", card => {
                card.PoweredUpWhen(CanSpend1);
                card.Power = new Power { PowerTask = new CustomTask(CorpseExplosion) };
            });
            // Icy Touch
            Register(78334, "RLK_038", card => SetTargetedPower(card, ComplexTask.Create(
                new DamageTask(2, EntityType.TARGET, true), ComplexTask.Freeze(EntityType.TARGET)),
                PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_ENEMY_TARGET));
            // Plagued Grain
            Register(78335, "RLK_039", card => card.Power = new Power { PowerTask = ComplexTask.Create(
                new CustomTask((g, c, s, t, stack) => CorpseRules.Gain(c, 4)),
                new AddCardTo("RLK_039t", EntityType.DECK, 4)) });
            // Horn of Winter
            Register(78338, "RLK_042", card => card.Power = new Power {
                PowerTask = new CustomTask((g, c, s, t, stack) => c.UsedMana = Math.Max(0, c.UsedMana - 2))
            });
            Register(78345, "RLK_051", card => {
                card.PoweredUpWhen(CanSpend3);
                card.Power = new Power { PowerTask = new CustomTask(VampiricBlood) };
            });
            // Dark Transformation
            Register(78349, "RLK_057", card => {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> {
                    { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 },
                    { PlayReq.REQ_TARGET_WITH_RACE, (int)Race.UNDEAD }
                });
                card.Power = new Power { PowerTask = new TransformTask("RLK_057t", EntityType.TARGET, clearNativeKeywords: true) };
            });
            Register(80090, "RLK_122", card => card.Power = new Power { PowerTask = new CustomTask(TheScourge) });
            Register(80641, "RLK_705", card => {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_NUM_MINION_SLOTS, 1 } });
                card.Power = new Power { PowerTask = new SummonTask("RLK_705t", 2) };
            });
            Register(81206, "RLK_730", card => {
                card.SetPrintedLifesteal(true);
                card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) => {
                    var infection = Cards.FromId("RLK_730e");
                    foreach (var minion in c.Opponent.BoardZone.Interactable)
                        if (!minion.IsDead) Generic.AddEnchantmentBlock(g, infection, (IPlayable)s, minion);
                }) };
            });
            Register(98390, "JAM_006", ConfigureColdFeet);
            Register(98410, "JAM_008", card => card.Power = new Power { PowerTask = new CustomTask(DeadAir) });

            Register(78601, "RLK_071", card => card.Power = new Power { PowerTask = new CustomTask(Patchwerk) });
            Register(78633, "RLK_077", card => card.Power = new Power { PowerTask = new SummonTask("RLK_077t", 2, SummonSide.ALTERNATE) });
            // Soulbreaker
            Register(78314, "RLK_012", card => card.Power = new Power {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK) {
                    TriggerSource = TriggerSource.HERO,
                    SingleTask = new CustomTask((g, c, s, t, stack) => {
                        if (g.CurrentEventData?.EventTarget is Minion { IsDead: true }) CorpseRules.Gain(c, 2);
                    })
                }
            });
            Register(80820, "RLK_504", card => {
                card.PoweredUpWhen(CanSpend1);
                card.Power = new Power { PowerTask = new CustomTask(CorpseBride) };
            });
            Register(80663, "RLK_711", card => card.Power = new Power { PowerTask = new CustomTask(ViciousBloodworm) });
            Register(81963, "RLK_741", card => card.Power = new Power { PowerTask = new CustomTask(Soulstealer) });
            Register(82116, "RLK_752", card => card.Power = new Power { PowerTask = new SummonTask("RLK_907t", 2, SummonSide.ALTERNATE) });
            // Bone Breaker
            Register(82067, "RLK_516", card => card.Power = new Power {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK) {
                    TriggerSource = TriggerSource.HERO,
                    SingleTask = new CustomTask((g, c, s, t, stack) => {
                        if (g.CurrentEventData?.EventTarget is Minion)
                            new DamageTask(2, EntityType.OP_HERO).Process(g, c, s, t, stack);
                    })
                }
            });
            Register(87326, "NX2_036", ConfigureConstructQuarter);
            Register(90497, "ETC_526", card => card.Power = new Power {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                    new EffectContext(g, c.Id, s.Id).Summon("ETC_526t", EffectContext.DeathrattlePosition(c, s)))
            });
            Register(95344, "JAM_005", card => SetTargetedPower(card, new CustomTask(YellingYodeler),
                PlayReq.REQ_TARGET_IF_AVAILABLE, PlayReq.REQ_MINION_TARGET, PlayReq.REQ_FRIENDLY_TARGET,
                PlayReq.REQ_TARGET_WITH_DEATHRATTLE));
            Register(94736, "JAM_007");

            Register(94902, "RLK_018t");
            Register(87267, "RLK_039t", card => {
                var summon = new SummonTask("RLK_070t");
                card.Power = new Power { PowerTask = summon, TopdeckTask = ComplexTask.DrawAfter(summon) };
            });
            Register(78608, "RLK_070t");
            Register(114580, "RLK_051e", card => card.Power = new Power { Enchant = new Enchant(Effects.Health_N(5)) });
            Register(78572, "RLK_057t");
            Register(80643, "RLK_705t");
            Register(96195, "RLK_730e", card => card.Power = new Power {
                Trigger = new Trigger(TriggerType.TURN_END) { SingleTask = new CustomTask(BloodBoilTick) }
            });
            Register(98391, "JAM_006e", ConfigureColdFeetTax);
            Register(98392, "JAM_006e2", card => card.Power = new Power { Enchant = new Enchant(Effects.AddCost(5)) });
            Register(78632, "RLK_077t");
            Register(80831, "RLK_506t");
            Register(93988, "RLK_711e", card => card.Power = new Power {
                Enchant = new Enchant(Effects.Attack_N(0)) { UseScriptTag = true }
            });
            Register(83057, "RLK_907t", card => card.Power = new Power {
                DeathrattleTask = ComplexTask.DamageRandomTargets(1, EntityType.ENEMIES, 2)
            });
            Register(87327, "NX2_036t");
            Register(94197, "ETC_526t");
        }

        private static void SetTargetedPower(Card card, ISimpleTask task, params PlayReq[] requirements)
        {
            card.SetPlayRequirements(requirements.ToDictionary(requirement => requirement, _ => 0));
            card.Power = new Power { PowerTask = task };
        }

        private static bool CanSpend1(IPlayable source) => CanSpend(source, 1);
        private static bool CanSpend3(IPlayable source) => CanSpend(source, 3);
        private static bool CanSpend(IPlayable source, int amount) =>
            source.Game.EnableCorpses && CorpseRules.Available(source.Controller) >= amount;

        private static void PlagueStrike(Game game, Controller controller, IEntity source, IPlayable target, TaskStack stack)
        {
            new DamageTask(3, EntityType.TARGET, true).Process(game, controller, source, target, stack);
            if (target is Minion { IsDead: true })
                new SummonTask("RLK_018t").Process(game, controller, source, target, stack);
        }

        private static void HeartStrike(Game game, Controller controller, IEntity source, IPlayable target, TaskStack stack)
        {
            new DamageTask(3, EntityType.TARGET, true).Process(game, controller, source, target, stack);
            if (target is Minion { IsDead: true }) CorpseRules.Gain(controller, 1);
        }

        private static void CorpseExplosion(Game game, Controller controller, IEntity source, IPlayable target, TaskStack stack)
        {
            const int maxWaves = 50;
            var damage = new DamageTask(1, EntityType.ALLMINIONS, true);
            for (int wave = 0; wave < maxWaves && game.State == State.RUNNING; wave++)
            {
                if (!controller.BoardZone.AnyInteractable(m => !m.IsDead) &&
                    !controller.Opponent.BoardZone.AnyInteractable(m => !m.IsDead)) break;
                if (!CorpseRules.TrySpend(controller, 1, source)) break;
                damage.Process(game, controller, source, target, stack);
                game.DeathProcessingAndAuraUpdate();
            }
        }

        private static void VampiricBlood(Game game, Controller controller, IEntity source, IPlayable target, TaskStack stack)
        {
            var strength = Cards.FromId("RLK_051e");
            Generic.AddEnchantmentBlock(game, strength, (IPlayable)source, controller.Hero);
            if (!CorpseRules.TrySpend(controller, 3, source)) return;
            Generic.AddEnchantmentBlock(game, strength, (IPlayable)source, controller.Hero);
            new DrawTask().Process(game, controller, source, target, stack);
        }

        private static void TheScourge(Game game, Controller controller, IEntity source, IPlayable target, TaskStack stack)
        {
            var pool = Cards.RandomPool(game, PoolDestination.Summon, source);
            var undead = pool.All.Where(card => card.Type == CardType.MINION && card.IsRace(Race.UNDEAD)).ToArray();
            if (undead.Length == 0) return;

            int slots = controller.BoardZone.FreeSpace;
            for (int i = 0; i < slots && !controller.BoardZone.IsFull; i++)
            {
                var chosen = undead.Choose(game.Random);
                game.OnRandomHappened(true);
                new SummonTask(SummonSide.DEFAULT, chosen).Process(game, controller, source, target, stack);
            }
        }

        private static void BloodBoilTick(Game game, Controller controller, IEntity source, IPlayable target, TaskStack stack)
        {
            var infection = (Enchantment)source;
            if (infection.Target is not Minion minion || minion.IsDead ||
                !minion.Controller.BoardZone.AnyInteractable(m => m == minion)) return;
            int damage = Generic.DamageCharFunc(infection, minion, 2, false);
            HealingRules.Lifesteal(infection.Creator, damage);
        }

        private static void ConfigureColdFeet(Card card)
        {
            card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) => {
                var tax = Cards.FromId("JAM_006e");
                var effect = Enchantment.GetInstance(c, (IPlayable)s, c.Opponent, tax);
                tax.Power.Trigger.Activate(effect);
            }) };
        }

        private static void ConfigureColdFeetTax(Card card)
        {
            card.Power = new Power {
                Aura = new Aura(AuraType.OP_HAND, "JAM_006e2") { Condition = SelfCondition.IsMinion },
                Trigger = new MultiTrigger(
                    new Trigger(TriggerType.TURN_START) {
                        EitherTurn = true, TriggerSource = TriggerSource.ENEMY,
                        OwnerCondition = new SelfCondition(owner => owner.OngoingEffect == null),
                        SingleTask = new CustomTask((g, c, s, t, stack) => s.Card.Power.Aura.Activate((IPlayable)s))
                    },
                    new Trigger(TriggerType.TURN_END) {
                        EitherTurn = true, TriggerSource = TriggerSource.ENEMY,
                        OwnerCondition = new SelfCondition(owner => owner.OngoingEffect != null),
                        SingleTask = RemoveEnchantmentTask.Task
                    })
            };
        }

        private static void DeadAir(Game game, Controller controller, IEntity source, IPlayable target, TaskStack stack)
        {
            var undead = controller.BoardZone.Interactable.Where(m => !m.IsDead && m.IsRace(Race.UNDEAD))
                .Select(m => (Minion: m, Definition: m.Card)).ToArray();
            if (undead.Length == 0) return;

            var destroy = new DestroyTask(EntityType.TARGET);
            foreach (var entry in undead) destroy.Process(game, controller, source, entry.Minion, stack);
            game.DeathProcessingAndAuraUpdate();

            foreach (var entry in undead)
                if (entry.Minion.Zone != controller.BoardZone)
                    new SummonTask(SummonSide.DEFAULT, entry.Definition).Process(game, controller, source, null, stack);
        }

        private static void Patchwerk(Game game, Controller controller, IEntity source, IPlayable target, TaskStack stack)
        {
            var enemy = controller.Opponent;
            var fromHand = PickMinion(game, enemy.HandZone.OfType<Minion>().ToArray());
            var fromDeck = PickMinion(game, enemy.DeckZone.OfType<Minion>().ToArray());
            var fromBoard = PickMinion(game, enemy.BoardZone.Interactable.Where(m => !m.IsDead).ToArray());
            var destroyOffBoard = new MoveToGraveYard(EntityType.TARGET, destroy: true);
            if (fromHand?.Zone == enemy.HandZone) destroyOffBoard.Process(game, controller, source, fromHand, stack);
            if (fromDeck?.Zone == enemy.DeckZone) destroyOffBoard.Process(game, controller, source, fromDeck, stack);
            if (fromBoard?.Zone == enemy.BoardZone && !fromBoard.Untouchable && !fromBoard.IsDead)
                new DestroyTask(EntityType.TARGET).Process(game, controller, source, fromBoard, stack);
        }

        private static Minion PickMinion(Game game, Minion[] candidates)
        {
            if (candidates.Length == 0) return null;
            game.OnRandomHappened(true);
            return candidates.Choose(game.Random);
        }

        private static void CorpseBride(Game game, Controller controller, IEntity source, IPlayable target, TaskStack stack)
        {
            if (controller.BoardZone.IsFull) return;
            int spent = Math.Min(10, CorpseRules.Available(controller));
            if (spent == 0 || !CorpseRules.TrySpend(controller, spent, source)) return;

            var groom = (Minion)Entity.FromCard(controller, Cards.FromId("RLK_506t"), new EntityData {
                [GameTag.ATK] = spent, [GameTag.HEALTH] = spent, [GameTag.DISPLAYED_CREATOR] = source.Id
            });
            groom.AttackDamage = spent;
            groom.BaseHealth = spent;
            int position = ((Minion)source).ZonePosition + 1;
            Generic.SummonBlock(game, groom, Math.Min(position, controller.BoardZone.SlotCount), source);
        }

        private static void ViciousBloodworm(Game game, Controller controller, IEntity source, IPlayable target, TaskStack stack)
        {
            int attack = ((Minion)source).AttackDamage;
            var recipient = PickMinion(game, controller.HandZone.OfType<Minion>().ToArray());
            if (recipient != null)
                Generic.AddEnchantmentBlock(game, Cards.FromId("RLK_711e"), (IPlayable)source, recipient, attack);
        }

        private static void Soulstealer(Game game, Controller controller, IEntity source, IPlayable target, TaskStack stack)
        {
            var destroy = new DestroyTask(EntityType.TARGET);
            foreach (var minion in controller.BoardZone.Interactable)
                if (minion != source && !minion.IsDead) destroy.Process(game, controller, source, minion, stack);

            int killed = 0;
            foreach (var minion in controller.Opponent.BoardZone.Interactable)
            {
                if (minion.IsDead) continue;
                destroy.Process(game, controller, source, minion, stack);
                if (minion.ToBeDestroyed) killed++;
            }
            CorpseRules.Gain(controller, killed);
        }

        private static void ConfigureConstructQuarter(Card card)
        {
            card.Power = new Power { LocationActivation = new LocationActivation {
                Target = LocationTargetKind.Minion,
                TargetCondition = (controller, target) => target.Controller == controller,
                ClearsSlotBeforeFinalEffect = true,
                Task = new CustomTask((g, c, s, t, stack) => {
                    new DestroyTask(EntityType.TARGET, forcedDeathPhase: true).Process(g, c, s, t, stack);
                    // The current location summons the 4/5 Monstrosity shared with Dark Transformation.
                    new EffectContext(g, c.Id, s.Id).SummonAtLocation("RLK_057t");
                })
            } };
        }

        private static void YellingYodeler(Game game, Controller controller, IEntity source, IPlayable target, TaskStack stack)
        {
            if (target == null) return;
            var activate = new ActivateDeathrattleTask(EntityType.TARGET);
            for (int i = 0; i < 2; i++)
            {
                game.TaskQueue.StartEvent();
                try
                {
                    activate.Process(game, controller, source, target, stack);
                    game.ProcessTasks();
                }
                finally { game.TaskQueue.EndEvent(); }
            }
        }
    }
}
