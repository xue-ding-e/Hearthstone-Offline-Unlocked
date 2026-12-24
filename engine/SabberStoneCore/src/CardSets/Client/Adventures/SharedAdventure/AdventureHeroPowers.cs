using SabberStoneCore.Actions;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using ReplaceHeroPowerTask = SabberStoneCore.Tasks.SimpleTasks.ReplaceHeroPower;

namespace SabberStoneCore.CardSets.Client.Adventures.SharedAdventure
{
    public static class AdventureHeroPowers
    {
        internal static void Configure(Card card)
        {
            if (card.Power?.Aura != null) BasicHeroPowerRules.DeclareInstalledAura(card);
            if (card.Power?.Trigger == null && card.Power?.Aura == null) return;
            if (card.Power.PowerTask == null) PassiveHeroPowerRules.Mark(card);
            else BossRules.MarkStandingTrigger(card);
        }

        public static void Activate(Controller owner)
        {
            var hero = owner?.Hero;
            if (hero == null) return;
            if (hero.ActivatedTrigger == null) hero.Power?.Trigger?.Activate(hero);
            if (hero.HeroPower != null) BasicHeroPowerRules.EnrollPowerAuras(owner, hero.HeroPower);
            owner.Game.AuraUpdate();
        }

        public static HeroPower Replace(Controller owner, IEntity source, Card definition)
        {
            new ReplaceHeroPowerTask(definition).Process(owner.Game, owner, source, null);
            return owner.Hero.HeroPower;
        }
    }
}
