using System.Collections.Generic;
using SabberStoneCore.Auras;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.Loader
{
    internal static class ClassicCardRules
    {
        internal static void Apply(Card card)
        {
            switch (card.Id)
            {
                // This printing predates the reduction to one overloaded crystal.
                case "VAN_EX1_248":
                    card.Overload = 2;
                    break;
                case "VAN_EX1_560":
                    card.Power = new Power { Aura = new Aura(AuraType.CONTROLLERS,
                        new Effect(GameTag.TIMEOUT, EffectOperator.SET, -60)) };
                    break;
                // CARD_TAG records keyword presence (1) on this printing. Its printed modifier is five.
                case "VAN_EX1_563":
                    card.SetPrintedSpellPower(5);
                    break;
                // These two Classic prints omit the mechanical tag in the installed CARD_TAG table.
                case "VAN_EX1_045":
                case "VAN_EX1_298":
                    card.SetPrintedCantAttack();
                    break;
                case "VAN_CS2_032":
                    card.Power = new Power { PowerTask = new DamageTask(4, EntityType.OP_MINIONS, true) };
                    break;
                case "VAN_DS1_184":
                    card.Power = new Power { PowerTask = ComplexTask.Create(new FuncNumberTask(p => {
                        var deck = p.Controller.DeckZone;
                        if (deck.IsEmpty) return 0;
                        var ids = new List<int>(3);
                        for (int i = 0; i < 3 && deck.Count != 0; i++)
                        {
                            IPlayable entity = deck.Remove(deck.TopCard);
                            ids.Add(entity.Id);
                            p.Controller.SetasideZone.Add(entity);
                        }
                        Actions.Generic.CreateChoice(p.Controller, p, ChoiceType.GENERAL, ChoiceAction.HAND, ids);
                        return 0;
                    })) };
                    break;
                case "VAN_EX1_085":
                    card.SetPlayRequirements(new Dictionary<PlayReq, int>());
                    card.TargetingAvailabilityPredicate = null;
                    card.Power = new Power { PowerTask = ComplexTask.Create(
                        new IncludeTask(EntityType.OP_MINIONS),
                        new ConditionTask(EntityType.SOURCE, new SelfCondition(LegacyPoweredUpRules.FourEnemyMinions)),
                        new FlagTask(false, new FuncPlayablesTask(p => new List<IPlayable>())),
                        new RandomTask(1, EntityType.STACK),
                        new ConditionTask(EntityType.SOURCE, SelfCondition.IsBoardFull),
                        new FlagTask(false, new ControlTask(EntityType.STACK)),
                        new FlagTask(true, new DestroyTask(EntityType.STACK))) };
                    break;
                case "VAN_EX1_608":
                    card.Power = new Power { Aura = new Aura(AuraType.HAND, Effects.ReduceCost(1)) {
                        Condition = SelfCondition.IsSpell } };
                    break;
                case "VAN_EX1_609":
                    card.Power = new Power { Trigger = new Trigger(TriggerType.AFTER_PLAY_MINION) {
                        SingleTask = ComplexTask.Create(
                            new ConditionTask(EntityType.EVENT_SOURCE, SelfCondition.IsStillInPlay),
                            new FlagTask(true, ComplexTask.Secret(new DamageTask(4, EntityType.TARGET, true)))) } };
                    break;
                case "VAN_CS2_103e2":
                    card.Power = new Power { Enchant = new Enchant(Effects.Attack_N(2), Effects.Charge) };
                    break;
                case "VAN_CS2_233":
                    card.Power = new Power { PowerTask = ComplexTask.Create(
                        new GetGameTagTask(GameTag.ATK, EntityType.WEAPON), new DestroyTask(EntityType.WEAPON),
                        new DamageNumberTask(EntityType.ENEMIES, true)) };
                    break;
                case "VAN_EX1_084":
                    card.Power = new Power { Trigger = new Trigger(TriggerType.SUMMON) {
                        TriggerSource = TriggerSource.FRIENDLY, Condition = SelfCondition.IsTagValue(GameTag.ATK, 3, RelaSign.LEQ),
                        SingleTask = ComplexTask.Charge(EntityType.EVENT_SOURCE) } };
                    break;
                case "VAN_EX1_103":
                    card.Power = new Power { PowerTask = ComplexTask.Create(new IncludeTask(EntityType.ALLMINIONS_NOSOURCE),
                        new FilterStackTask(SelfCondition.IsRace(Race.MURLOC)), new AddEnchantmentTask("EX1_103e", EntityType.STACK)) };
                    break;
                case "VAN_EX1_145o":
                    card.Power = new Power { Aura = new Aura(AuraType.HAND, Effects.ReduceCost(3)) {
                        Condition = SelfCondition.IsSpell, RemoveTrigger = (TriggerType.CAST_SPELL, null) } };
                    break;
                case "VAN_EX1_169":
                    card.Power = new Power { PowerTask = new TempManaTask(2) };
                    break;
                case "VAN_EX1_320":
                    card.Text = card.Text?.Replace("$3", "$2");
                    card.Entourage = new[] { "VAN_CS2_059", "VAN_CS2_065", "VAN_EX1_319", "VAN_CS2_064", "VAN_EX1_306", "VAN_EX1_301" };
                    card.Power = new Power { PowerTask = ComplexTask.Create(new DamageTask(2, EntityType.TARGET),
                        new ConditionTask(EntityType.TARGET, SelfCondition.IsDead), new FlagTask(true,
                            ComplexTask.Create(new RandomEntourageTask(), new SummonTask()))) };
                    break;
                case "VAN_EX1_507":
                case "VAN_EX1_508":
                    var effects = card.Id == "VAN_EX1_507" ? new[] { Effects.Attack_N(2), Effects.Health_N(1) } : new[] { Effects.Attack_N(1) };
                    card.Power = new Power { Aura = new MultiAura(
                        new Aura(AuraType.BOARD_EXCEPT_SOURCE, effects) { Condition = SelfCondition.IsRace(Race.MURLOC) },
                        new Aura(AuraType.OP_BOARD, effects) { Condition = SelfCondition.IsRace(Race.MURLOC) }) };
                    break;
                case "VAN_EX1_509":
                    card.Power = new Power { Trigger = new Trigger(TriggerType.SUMMON) {
                        TriggerSource = TriggerSource.ALL_MINIONS_EXCEPT_SELF, Condition = SelfCondition.IsRace(Race.MURLOC),
                        SingleTask = new AddEnchantmentTask("EX1_509e", EntityType.SOURCE) } };
                    break;
                case "VAN_EX1_536":
                    card.Power = new Power { Trigger = new Trigger(TriggerType.SECRET_REVEALED) {
                        SingleTask = new AddEnchantmentTask("EX1_536e", EntityType.WEAPON) } };
                    break;
                case "VAN_EX1_549":
                    var reqs = new Dictionary<PlayReq, int>(card.PlayRequirements);
                    reqs.Remove(PlayReq.REQ_FRIENDLY_TARGET);
                    card.SetPlayRequirements(reqs);
                    break;
                case "VAN_NEW1_008b":
                    card.Power = new Power { PowerTask = new HealTask(5, EntityType.TARGET) };
                    break;
                case "VAN_NEW1_014":
                    card.Power = new Power { PowerTask = new SetGameTagTask(GameTag.STEALTH, 1, EntityType.TARGET) };
                    break;
                case "VAN_NEW1_016":
                    card.Power = new Power { PowerTask = ComplexTask.DrawFromDeck(1, SelfCondition.IsRace(Race.PIRATE)) };
                    break;
                case "VAN_PRO_001":
                    card.Entourage = new[] { "PRO_001a", "PRO_001b", "VAN_PRO_001c" };
                    card.Power = new Power { PowerTask = ComplexTask.Create(new RandomEntourageTask(), new AddStackTo(EntityType.HAND),
                        new RandomEntourageTask(opponent: true), new AddStackTo(EntityType.OP_HAND)) };
                    break;
                case "VAN_PRO_001c":
                    card.UseBehaviourFrom(Cards.FromId("PRO_001c"));
                    card.Power = new Power { PowerTask = ComplexTask.Create(new RandomEntourageTask(), new SummonTask()) };
                    break;
                case "PRO_001a":
                    card.Power = new Power { PowerTask = ComplexTask.Create(new FuncNumberTask((IPlayable p) => 3 + p.Game.Random.Next(3)),
                        new EnqueueNumberTask(new SummonTask("PRO_001at"))) };
                    break;
                case "PRO_001b":
                    card.Power = new Power { PowerTask = ComplexTask.Create(new DamageTask(4, EntityType.TARGET), new DrawTask()) };
                    break;
                default: return;
            }
            card.Implemented = true;
        }
    }
}
