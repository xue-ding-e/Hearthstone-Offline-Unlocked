using System;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Model.RandomPools;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.CardSets.Client.Adventures.MonsterHunt
{
    internal static class MonsterHuntTreasures
    {
        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            RegisterPassive(register, 48495, "GILA_506", 49342, "GILA_506e", card =>
                card.Power.Trigger = new Trigger(TriggerType.TURN_END) { SingleTask = new HealTask(2, EntityType.FRIENDS) });
            RegisterPassive(register, 48357, "GILA_805", 48356, "GILA_805e", card =>
                card.Power.Aura = new Aura(AuraType.BOARD, "GILA_805e2"));
            register(49340, "GILA_805e2", card => Enchant(card, Effects.Health_N(2)));
            RegisterPassive(register, 48372, "GILA_813", 49339, "GILA_813e", card =>
                card.Power.Aura = new Aura(AuraType.HAND, Effects.AddCost(-1)) { Condition = SelfCondition.IsMinion });
            RegisterPassive(register, 48375, "GILA_814", 48374, "GILA_814e", card =>
                card.Power.Trigger = new Trigger(TriggerType.AFTER_PLAY_MINION) {
                    TriggerSource = TriggerSource.OP_MINIONS, SingleTask = new DamageTask(1, EntityType.TARGET)
                });
            RegisterPassive(register, 49315, "GILA_414", 49314, "GILA_414e", card =>
                card.Power.Aura = new Aura(AuraType.BOARD, "GILA_414e2") {
                    Condition = new SelfCondition(p => p.Card.Id == "GILA_400t")
                });
            register(49487, "GILA_414e2", card => Enchant(card, Effects.Attack_N(2)));
            RegisterPassive(register, 49317, "GILA_415", 49316, "GILA_415e", card =>
                card.Power.Trigger = new Trigger(TriggerType.AFTER_PLAY_MINION) {
                    TriggerSource = TriggerSource.MINIONS, SingleTask = new ActivateDeathrattleTask(EntityType.TARGET)
                });
            RegisterPassive(register, 49308, "GILA_511", 49309, "GILA_511e", card => {
                card.ConsumesHistory = true;
                card.Power.Aura = new Aura(AuraType.HAND, Effects.AddCost(-1)) {
                    Condition = new SelfCondition(p => !p.Game.HistoryFacts.Query.StartedInDeck(p.Id, p.Controller.Id))
                };
            });
            RegisterPassive(register, 49313, "GILA_513", 49312, "GILA_513e", card =>
                card.Power.Aura = new MultiAura(
                    new Aura(AuraType.HEROPOWER, Effects.AddCost(-1)), new ExtraHeroPowerUseAura()));
            RegisterPassive(register, 47952, "GILA_602", 47954, "GILA_602e2");
            register(49185, "GILA_602e3", card => {
                Empty(card);
                card.Power.Enchant = new Enchant(Effects.Attack_N(1)) { IsOneTurnEffect = true };
            });
            RegisterPassive(register, 47959, "GILA_603", 47961, "GILA_603e2");
            register(47962, "GILA_603e3", card => Enchant(card, Effects.AddCost(-2)));
            RegisterPassive(register, 50750, "GILA_605", 50751, "GILA_605e2");
            RegisterPassive(register, 47983, "GILA_607", 47985, "GILA_607e2", card =>
                card.Power.Trigger = new Trigger(TriggerType.DEATH) {
                    TriggerSource = TriggerSource.WEAPON,
                    SingleTask = new CustomTask((g, c, s, t, stack) => {
                        if (t?.Controller != c || c.Hero.Weapon != null) return;
                        var weapons = MonsterHuntActiveTreasures.Pool(g, s, PoolDestination.Other, x => x.Type == CardType.WEAPON);
                        if (weapons.Length > 0)
                            new WeaponTask(weapons[MonsterHuntCards.Pick(g, weapons.Length)].Id).Process(g, c, s, null);
                    })
                });
            RegisterPassive(register, 49320, "GILA_911", 49319, "GILA_911e");
            RegisterPassive(register, 49322, "GILA_913", 49321, "GILA_913e", card =>
                card.Power.Trigger = new Trigger(TriggerType.AFTER_CAST) {
                    TriggerSource = TriggerSource.FRIENDLY, SingleTask = new CustomTask(DoubleTime)
                });
        }

        private static void RegisterPassive(Action<int, string, Action<Card>> register, int dbf, string id,
            int enchantDbf, string enchantId, Action<Card> configure = null)
        {
            register(dbf, id, card => {
                Empty(card);
                StartOfGameRules.Declare(card, source => {
                    // These player enchantments also carry rules in simulations without presentation history.
                    var actor = Enchantment.GetInstance(source.Controller, source, source.Controller, Cards.FromId(enchantId));
                    actor.Power.Aura?.Activate(actor);
                    actor.Power.Trigger?.Activate(actor);
                });
            });
            register(enchantDbf, enchantId, card => {
                Empty(card);
                configure?.Invoke(card);
            });
        }

        internal static void Empty(Card card)
        {
            card.Power = new Power();
            MonsterHuntCards.Plain(card);
        }

        internal static void Enchant(Card card, params IEffect[] effects)
        {
            card.Power = new Power { Enchant = new Enchant(effects) };
            MonsterHuntCards.Plain(card);
        }

        private static void DoubleTime(Game game, Controller c, IEntity source, IEntity target, TaskStack stack)
        {
            if (!(target is Spell spell) || source[GameTag.TAG_SCRIPT_DATA_NUM_1] == game.Turn) return;
            source[GameTag.TAG_SCRIPT_DATA_NUM_1] = game.Turn;
            AutoPlayRules.Play(Entity.FromCard(c, spell.Card, new EntityData {
                { GameTag.CREATOR, source.Id }
            }), source);
        }

        internal static void AfterCannonFire(Controller owner)
        {
            foreach (var actor in owner.AppliedEnchantments?.ToArray() ?? Array.Empty<Enchantment>())
            {
                if (actor.Card.Id == "GILA_602e2")
                    foreach (var minion in owner.BoardZone.Interactable.ToArray())
                        Generic.AddEnchantmentBlock(owner.Game, Cards.FromId("GILA_602e3"), actor, minion);
                else if (actor.Card.Id == "GILA_603e2" && !owner.HandZone.IsEmpty)
                    Generic.AddEnchantmentBlock(owner.Game, Cards.FromId("GILA_603e3"), actor,
                        owner.HandZone[MonsterHuntCards.Pick(owner.Game, owner.HandZone.Count)]);
            }
        }
    }
}
