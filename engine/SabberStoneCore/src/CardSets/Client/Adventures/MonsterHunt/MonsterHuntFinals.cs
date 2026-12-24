using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Model.Rewind;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;
using static SabberStoneCore.CardSets.Client.Adventures.MonsterHunt.MonsterHuntRounds2To3;
using static SabberStoneCore.CardSets.Client.Adventures.MonsterHunt.MonsterHuntTreasures;

namespace SabberStoneCore.CardSets.Client.Adventures.MonsterHunt
{
    internal static class MonsterHuntFinals
    {
        internal static void Apply(System.Action<int, string, System.Action<Card>> register)
        {
            register(48947, "GILA_BOSS_59h", Empty);
            register(48948, "GILA_BOSS_59p", card => Targeted(card, new CustomTask((g, c, s, t, stack) => {
                var target = (Minion)t;
                var neighbors = target.GetAdjacentMinions();
                var damage = new DamageTask(2, EntityType.TARGET, true);
                damage.Process(g, c, s, target);
                foreach (var neighbor in neighbors) damage.Process(g, c, s, neighbor);
                if (target.Health <= 0 || neighbors.Any(minion => minion.Health <= 0))
                    g[GameTag.MISSION_EVENT] = 101;
            })));

            register(48785, "GILA_BOSS_49h", Empty);
            register(48791, "GILA_BOSS_49p", card => {
                Empty(card);
                PassiveHeroPowerRules.Mark(card);
                card.Power.Aura = new Aura(AuraType.HERO, Effects.Immune) {
                    Restless = true,
                    Condition = new SelfCondition(hero => hero.Controller.BoardZone.Interactable.Any(m => !m.ToBeDestroyed))
                };
            });
            register(48790, "GILA_BOSS_49t", card => {
                Empty(card);
                card.Power.DeathrattleTask = ComplexTask.Create(new DrawTask(), new CustomTask((g, c, s, t, stack) => {
                    if (!c.DeckZone.IsFull) Generic.ShuffleIntoDeck(c, s, Entity.FromCard(c, s.Card));
                }));
            });
            register(48792, "GILA_BOSS_49t2", card => Targeted(card, new CustomTask((g, c, s, t, stack) => {
                var faithful = (Minion)Generic.ChangeEntityBlock(t.Controller, t, Cards.FromId("GILA_BOSS_49t"), true);
                faithful.ClearNativeKeywords();
                if (faithful.Controller != c && !c.BoardZone.IsFull)
                    new ControlTask(EntityType.TARGET).Process(g, c, s, faithful);
            })));

            register(48951, "GILA_BOSS_60h", Empty);
            register(48952, "GILA_BOSS_60p", card => Effect(card,
                new CustomTask((g, c, s, t, stack) => DrawMatching(c, candidate => candidate is Weapon))));
            register(48953, "GILA_BOSS_60t", card => Effect(card, ComplexTask.Create(new DrawTask(2),
                new CustomTask((g, c, s, t, stack) => {
                    foreach (var held in c.HandZone.ToArray())
                    {
                        if (c.DeckZone.IsFull) break;
                        var copy = Generic.Copy(c, s, held, Zone.SETASIDE, preserveCapturedState: true);
                        c.SetasideZone.Remove(copy);
                        Generic.ShuffleIntoDeck(c, s, copy);
                    }
                }))));

            register(48766, "GILA_BOSS_48h", Empty);
            register(48763, "GILA_BOSS_48p", card => Targeted(card,
                new AddEnchantmentTask("GILA_BOSS_48e", EntityType.TARGET), friendly: true));
            register(48765, "GILA_BOSS_48e", card => {
                Enchant(card, new Effect(GameTag.MEGA_WINDFURY, EffectOperator.SET, 1));
                card.Power.Trigger = new Trigger(TriggerType.TURN_END) {
                    SingleTask = new DestroyTask(EntityType.TARGET)
                };
            });
            register(48768, "GILA_BOSS_48e2", Empty);
            register(48767, "GILA_BOSS_48t", card => Effect(card,
                new CustomTask((g, c, s, t, stack) => TimeResetRules.RequestAlternateTimeline(c))));
            register(48821, "GILA_BOSS_99t3", card => Effect(card,
                ComplexTask.Create(new DrawTask(3), new ArmorTask(10))));
        }

    }
}
