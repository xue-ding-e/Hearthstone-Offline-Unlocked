using System;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using static SabberStoneCore.CardSets.Client.Adventures.MonsterHunt.MonsterHuntRounds2To3;
using static SabberStoneCore.CardSets.Client.Adventures.MonsterHunt.MonsterHuntTreasures;

namespace SabberStoneCore.CardSets.Client.Adventures.MonsterHunt
{
    internal static class MonsterHuntRounds6To7
    {
        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            register(48936, "GILA_BOSS_55h", Empty);
            register(48939, "GILA_BOSS_55p", card => Effect(card, new SummonTask("GILA_BOSS_55t", 3)));
            register(48937, "GILA_BOSS_55t", Empty);
            register(48938, "GILA_BOSS_55t2", card => Effect(card, new CustomTask((g, c, s, t, stack) => {
                var wisps = c.BoardZone.Interactable.Where(m => m.Card.Id == "GILA_BOSS_55t"
                    || m.Card.IsSameCardAs(Cards.FromId("CS2_231"))).ToArray();
                foreach (var wisp in wisps) wisp.Destroy();
                g.DeathProcessingAndAuraUpdate();
                for (int count = 0; count < wisps.Length && !c.BoardZone.IsFull; count++)
                {
                    var target = MonsterHuntActiveTreasures.Pick(g, c.Opponent.BoardZone.Interactable.Where(m => !m.ToBeDestroyed));
                    if (target == null) break;
                    new ControlTask(EntityType.TARGET).Process(g, c, s, target);
                }
            })));

            register(48934, "GILA_BOSS_54h", Empty);
            register(48935, "GILA_BOSS_54p", card => Effect(card, new CustomTask((g, c, s, t, stack) => {
                foreach (var minion in c.HandZone.OfType<Minion>().ToArray())
                    Generic.AddEnchantmentBlock(g, Cards.FromId("GILA_BOSS_54e"), (IPlayable)s, minion);
            })));
            register(49030, "GILA_BOSS_54e", card => Enchant(card, Effects.AddCost(-1)));

            register(48940, "GILA_BOSS_56h", Empty);
            register(48941, "GILA_BOSS_56p", card => Targeted(card, new CustomTask((g, c, s, t, stack) => {
                int cost = t.Cost + 2;
                var replacement = MonsterHuntActiveTreasures.Pick(g,
                    MonsterHuntActiveTreasures.Pool(g, s, PoolDestination.Transform, candidate => candidate.Type == CardType.MINION && candidate.Cost == cost));
                if (replacement == null) return;
                var changed = Generic.ChangeEntityBlock(t.Controller, t, replacement, true);
                if (changed is Minion minion) minion.ClearNativeKeywords();
            })));

            register(48593, "GILA_BOSS_39h", Empty);
            register(48591, "GILA_BOSS_39p", card => Passive(card, TriggerType.DEATH, TriggerSource.MINIONS,
                new CustomTask((g, c, s, t, stack) => {
                    if (!c.DeckZone.IsFull) Generic.ShuffleIntoDeck(c, s, Entity.FromCard(c, t.Card), revealGenerated: true);
                })));

            register(48196, "GILA_BOSS_26h", Empty);
            register(48194, "GILA_BOSS_26p", card => Targeted(card, new CustomTask(Nab), enemy: true));
            register(48188, "GILA_BOSS_26t", card => {
                Empty(card);
                card.Power.DeathrattleTask = new CustomTask((g, c, s, t, stack) => {
                    var stored = PayloadRules.Entries(s, 1).FirstOrDefault();
                    if (stored == null) return;
                    var owner = stored.Controller;
                    if (!owner.BoardZone.IsFull)
                        Generic.Copy(owner, s, stored, Zone.PLAY, preserveCapturedState: true);
                    PayloadRules.Remove(stored);
                });
            });

            register(48151, "GILA_BOSS_24h", Empty);
            register(48150, "GILA_BOSS_24p", card => Passive(card, TriggerType.DEATH, TriggerSource.OP_MINIONS,
                new SummonTask("GILA_BOSS_24t")));
            register(48149, "GILA_BOSS_24t", card => {
                Empty(card);
                card.Power.DeathrattleTask = new DamageTask(1, EntityType.ALL);
            });

            register(48942, "GILA_BOSS_57h", Empty);
            register(48943, "GILA_BOSS_57p", card => Effect(card, new CustomTask((g, c, s, t, stack) => {
                int before = g.NumMinionsKilledThisTurn;
                new DamageTask(1, EntityType.ALLMINIONS).Process(g, c, s, null);
                g.DeathProcessingAndAuraUpdate();
                if (g.NumMinionsKilledThisTurn > before) BasicHeroPowerRules.RequestRefresh((HeroPower)s);
            })));

            register(48814, "GILA_BOSS_50h", Empty);
            register(48813, "GILA_BOSS_50p", card => {
                Empty(card);
                PassiveHeroPowerRules.Mark(card);
                card.Power.Aura = new Aura(AuraType.HANDS, new Effect(GameTag.ECHO, EffectOperator.ADD, 1)) {
                    Condition = new SelfCondition(playable => playable is Spell)
                };
            });

            register(48730, "GILA_BOSS_46h", Empty);
            register(48729, "GILA_BOSS_46p", card => {
                Empty(card);
                PassiveHeroPowerRules.Mark(card);
                card.Power.Aura = new Aura(AuraType.BOARD, "GILA_BOSS_46e") {
                    Condition = new SelfCondition(playable => playable is Minion minion && !minion.Untouchable)
                };
            });
            register(48728, "GILA_BOSS_46e", card => Enchant(card, Effects.AttackHealth_N(1)));

            register(48266, "GILA_BOSS_27h", Empty);
            register(48270, "GILA_BOSS_27p", card => Targeted(card, ComplexTask.Create(
                new DestroyTask(EntityType.TARGET), new DrawTask(3)), friendly: true));

            register(48315, "GILA_BOSS_33h", Empty);
            register(48316, "GILA_BOSS_33p", card => Targeted(card, ComplexTask.Create(
                new DestroyTask(EntityType.TARGET), new HealTask(8, EntityType.HERO)), friendly: true));
        }

        private static void Nab(Game game, Controller boss, IEntity source, IPlayable target, TaskStack stack)
        {
            if (!(target is Minion victim) || victim.Zone != boss.Opponent.BoardZone || victim.Untouchable) return;
            if (boss.BoardZone.IsFull)
            {
                victim.Destroy();
                return;
            }
            var sack = (Minion)Entity.FromCard(boss, Cards.FromId("GILA_BOSS_26t"));
            PayloadRules.Store(sack, 1, victim, PayloadPolicy.Copy | PayloadPolicy.Silence | PayloadPolicy.ShowAll);
            var victimOwner = victim.Controller;
            victimOwner.SetasideZone.Add(victimOwner.BoardZone.Remove(victim));
            Generic.SummonBlock(game, sack, -1, source);
        }
    }
}
