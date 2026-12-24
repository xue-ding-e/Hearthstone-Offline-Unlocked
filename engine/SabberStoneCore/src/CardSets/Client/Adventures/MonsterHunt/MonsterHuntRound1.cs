using System;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;
using static SabberStoneCore.CardSets.Client.Adventures.MonsterHunt.MonsterHuntTreasures;

namespace SabberStoneCore.CardSets.Client.Adventures.MonsterHunt
{
    internal static class MonsterHuntRound1
    {
        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            register(47903, "GILA_BOSS_20h", Empty);
            // Guttural Howl selects from the Wolf's own minions in hand.
            register(47902, "GILA_BOSS_20p", card => {
                Empty(card);
                card.Power.PowerTask = new CustomTask((game, owner, source, target, stack) => {
                    var minions = owner.HandZone.OfType<Minion>().ToArray();
                    if (minions.Length > 0) Generic.AddEnchantmentBlock(game, Cards.FromId("GILA_BOSS_20e"),
                        (IPlayable)source, minions[MonsterHuntCards.Pick(game, minions.Length)]);
                });
            });
            register(48883, "GILA_BOSS_20e", card => Enchant(card, Effects.AttackHealth_N(1)));

            register(48998, "GILA_BOSS_65h", Empty);
            // Starving draws once for each friendly Beast that dies.
            register(49002, "GILA_BOSS_65p", card => {
                Empty(card);
                PassiveHeroPowerRules.Mark(card);
                card.Power.Trigger = new Trigger(TriggerType.DEATH) {
                    TriggerSource = TriggerSource.MINIONS,
                    Condition = new SelfCondition(minion => minion.Card.IsRace(Race.BEAST)),
                    SingleTask = new DrawTask()
                };
            });

            register(48046, "GILA_BOSS_21h", Empty);
            register(48057, "GILA_BOSS_21p", card => {
                Empty(card);
                card.Power.PowerTask = new AddEnchantmentTask("GILA_BOSS_21e", EntityType.HERO);
            });
            register(48055, "GILA_BOSS_21e", card => {
                Enchant(card, Effects.Attack_N(2));
                card.Power.Enchant.IsOneTurnEffect = true;
            });
        }
    }
}
