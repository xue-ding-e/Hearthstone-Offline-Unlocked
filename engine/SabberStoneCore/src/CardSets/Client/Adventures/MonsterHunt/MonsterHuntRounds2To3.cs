using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;
using static SabberStoneCore.CardSets.Client.Adventures.MonsterHunt.MonsterHuntTreasures;

namespace SabberStoneCore.CardSets.Client.Adventures.MonsterHunt
{
    internal static class MonsterHuntRounds2To3
    {
        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            register(48635, "GILA_BOSS_45h", Empty);
            register(48633, "GILA_BOSS_45p", card => {
                Empty(card);
                PassiveHeroPowerRules.Mark(card);
                card.Power.Trigger = new Trigger(TriggerType.DRAW) {
                    TriggerSource = TriggerSource.ALL,
                    SingleTask = new CustomTask((game, owner, source, drawn, stack) =>
                        drawn?.Controller.Hero.TakeDamage((IPlayable)source, 1))
                };
            });

            register(48070, "GILA_BOSS_22h", Empty);
            register(48071, "GILA_BOSS_22p", card => Targeted(card, ComplexTask.Create(
                new DamageTask(1, EntityType.TARGET), new DrawTask())));

            register(48624, "GILA_BOSS_44h", Empty);
            register(48623, "GILA_BOSS_44p", card => Targeted(card, ComplexTask.Create(
                new DamageTask(1, EntityType.TARGET),
                new CustomTask((game, owner, source, target, stack) => {
                    if (target is Minion victim && (victim.Health <= 0 || victim.ToBeDestroyed))
                        HealingRules.Heal((IPlayable)source, new[] { owner.Hero }, 3);
                }))));

            register(48311, "GILA_BOSS_31h", Empty);
            register(48310, "GILA_BOSS_31p", card => Effect(card, ComplexTask.Create(
                new DamageTask(2, EntityType.HERO), new SummonTask("EX1_158t"))));

            register(48337, "GILA_BOSS_36h", Empty);
            register(48336, "GILA_BOSS_36p", card => Effect(card, new CustomTask((game, owner, source, target, stack) => {
                var minion = MonsterHuntActiveTreasures.Pick(game, owner.BoardZone.Interactable.Concat(owner.Opponent.BoardZone.Interactable));
                if (minion != null)
                    new TransformTask("hexfrog", EntityType.TARGET, clearNativeKeywords: true).Process(game, owner, source, minion);
            })));

            register(48314, "GILA_BOSS_32h", Empty);
            register(48313, "GILA_BOSS_32p", card => Effect(card, new AddEnchantmentTask("GILA_BOSS_32e", EntityType.ALLMINIONS)));
            register(48312, "GILA_BOSS_32e", card => Enchant(card, Effects.AttackHealth_N(1)));

            register(48580, "GILA_BOSS_38h", Empty);
            register(48579, "GILA_BOSS_38p", card => Effect(card, new CustomTask((game, owner, source, target, stack) => {
                var minion = MonsterHuntActiveTreasures.Pick(game,
                    MonsterHuntActiveTreasures.Pool(game, source, PoolDestination.Hand, candidate => candidate.Type == CardType.MINION && candidate.Cost == 1));
                if (minion != null) Generic.DrawCard(owner, minion);
            })));

            register(49210, "GILA_BOSS_66h", Empty);
            register(49209, "GILA_BOSS_66p", card => Targeted(card, new SilenceTask(EntityType.TARGET)));

            register(48611, "GILA_BOSS_43h", Empty);
            register(48610, "GILA_BOSS_43p", card => Effect(card, MonsterHuntActiveTreasures.GraveMistake()));

            register(48144, "GILA_BOSS_23h", Empty);
            register(48143, "GILA_BOSS_23p", card => Targeted(card, new CustomTask((game, owner, source, target, stack) => {
                var minion = (Minion)target;
                int attack = minion.AttackDamage;
                minion.Destroy();
                if (attack > 0) owner.Opponent.Hero.TakeDamage((IPlayable)source, attack);
            }), friendly: true));

            register(48299, "GILA_BOSS_29h", Empty);
            register(48297, "GILA_BOSS_29p", card => Effect(card, new CustomTask((game, owner, source, target, stack) => {
                var candidates = owner.Opponent.BoardZone.Interactable.Where(minion => minion.AttackDamage <= 1).ToArray();
                foreach (var minion in candidates)
                {
                    if (owner.BoardZone.IsFull) break;
                    new ControlTask(EntityType.TARGET).Process(game, owner, source, minion);
                }
            })));

            register(48332, "GILA_BOSS_37h", Empty);
            register(48331, "GILA_BOSS_37p", card => Effect(card, new CustomTask((game, owner, source, target, stack) => {
                for (int count = 0; count < 3; count++)
                {
                    if (!DrawMatching(owner, card => card is Minion minion && minion.IsRace(Race.MURLOC))) break;
                }
            })));
        }

        internal static bool DrawMatching(Controller owner, Func<IPlayable, bool> condition)
        {
            var chosen = MonsterHuntActiveTreasures.Pick(owner.Game, owner.DeckZone.Where(condition));
            if (chosen == null) return false;
            Generic.Draw(owner, chosen);
            return true;
        }

        internal static void Effect(Card card, ISimpleTask task)
        {
            Empty(card);
            card.Power.PowerTask = task;
        }

        internal static void Targeted(Card card, ISimpleTask task, bool friendly = false, bool enemy = false, bool freeSlot = false)
        {
            var requirements = new Dictionary<PlayReq, int> {
                { PlayReq.REQ_TARGET_TO_PLAY, 0 },
                { PlayReq.REQ_MINION_TARGET, 0 }
            };
            if (friendly) requirements.Add(PlayReq.REQ_FRIENDLY_TARGET, 0);
            if (enemy) requirements.Add(PlayReq.REQ_ENEMY_TARGET, 0);
            if (freeSlot) requirements.Add(PlayReq.REQ_NUM_MINION_SLOTS, 1);
            card.SetPlayRequirements(requirements);
            Effect(card, task);
        }

        internal static void Passive(Card card, TriggerType type, TriggerSource source, ISimpleTask task)
        {
            Empty(card);
            PassiveHeroPowerRules.Mark(card);
            card.Power.Trigger = new Trigger(type) { TriggerSource = source, SingleTask = task };
        }

        internal static Minion[] BoardMinions(Controller owner) =>
            owner.BoardZone.Interactable.Concat(owner.Opponent.BoardZone.Interactable)
                .Where(minion => !minion.ToBeDestroyed).OrderBy(minion => minion.OrderOfPlay).ToArray();
    }
}
