using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Model.Effects;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;

namespace SabberStoneCore.Actions
{
    internal static class TaughtSpellRules
    {
        internal static void ConfigureBattlecry(Card card, bool chooseMode = false)
        {
            card.SetPlayRequirements(new Dictionary<PlayReq, int> { [PlayReq.REQ_TARGET_IF_AVAILABLE] = 0 });
            card.SourceTargetingPredicate = (source, target) => {
                var taught = PayloadRules.Entries(source, 1).FirstOrDefault();
                if (taught == null) return false;
                if (source.Power.PowerTask is DecisionBattlecryTask && DefersTarget(taught, source.Controller))
                    return false;
                if (taught.ChooseOne && Generic.UsesChooseBoth(taught, source.Controller))
                    return taught.ChooseOnePlayables.Any(option => AcceptsTarget(source.Controller, option.Card, target));
                return AcceptsTarget(source.Controller, taught.Card, target);
            };
            card.Power = new Power { PowerTask = chooseMode
                ? new DecisionBattlecryTask("client/" + card.Id + "/carved-mode/v1",
                    new DiscoverThenContinueTask((g, c, s, stack) => {
                        var taught = PayloadRules.Entries(s, 1).FirstOrDefault();
                        return taught?.ChooseOne == true && !Generic.UsesChooseBoth(taught, c)
                            ? taught.ChooseOnePlayables.Select(option => option.Card).ToArray() : Array.Empty<Card>();
                    }), new CustomTask(PrepareBranchTarget),
                    new SelectEntityThenContinueTask(new SelectorSpec(SelectorSource.CapturedBoard, SelectorSide.Both, includeHeroes: true)),
                    new CustomTask((g, c, s, t, stack) => {
                        int selected = g.Resolution.CurrentEffect.LastSelectionEntityId;
                        Cast(g, c, s, selected == 0 ? t : g.IdEntityDic[selected], stack.Number > 0 ? stack.Number : (int?)null);
                    }))
                : (ISimpleTask)new CustomTask((g, c, s, t, stack) => Cast(g, c, s, t, null)) };
        }

        private static void PrepareBranchTarget(Game g, Controller owner, IEntity source, IPlayable target, TaskStack stack)
        {
            var taught = PayloadRules.Entries(source, 1).FirstOrDefault();
            var picked = stack.Playables?.LastOrDefault();
            stack.Number = picked == null || taught == null ? 0
                : Array.FindIndex(taught.ChooseOnePlayables, option => option.Card.IsSameCardAs(picked.Card)) + 1;
            if (stack.Number == 0 || target != null || !DefersTarget(taught, owner)) return;
            var branch = new Spell(owner, picked.Card, costProbe: true);
            g.Resolution.CurrentEffect.CapturedCandidateIds = branch.ValidPlayTargets
                .Where(branch.IsValidPlayTarget).Select(candidate => candidate.Id).ToArray();
        }

        // A native play option has one targeting arrow. Ask for the branch first when only some branches need it.
        private static bool DefersTarget(IPlayable taught, Controller owner) =>
            taught.ChooseOne && !Generic.UsesChooseBoth(taught, owner)
            && taught.ChooseOnePlayables.Any(option => option.Card.TargetingType == TargetingType.None)
            && taught.ChooseOnePlayables.Any(option => option.Card.TargetingType != TargetingType.None);

        private static bool AcceptsTarget(Controller owner, Card card, ICharacter target)
        {
            var profile = new Spell(owner, card, costProbe: true);
            return profile.ValidPlayTargets.Contains(target) && profile.IsValidPlayTarget(target);
        }

        internal static void LegacyCast(Game g, Controller c, IEntity source, IPlayable target, TaskStack stack) =>
            Cast(g, c, source, target, null);

        private static void Cast(Game g, Controller c, IEntity source, IPlayable target, int? mode)
        {
            var taught = PayloadRules.Entries(source, 1).FirstOrDefault();
            if (taught == null) return;
            var spell = Entity.FromCard(c, taught.Card, new EntityData { [GameTag.DISPLAYED_CREATOR] = source.Id });
            if (mode.HasValue && target is ICharacter character && !AcceptsTarget(c, spell.ChooseOnePlayables[mode.Value - 1].Card, character))
                target = null;
            new PlayTask(PlayType.SPELL, EntityType.TARGET).ProcessWithMode(g, c, source, target,
                new TaskStack { Playables = new[] { spell } }, mode);
        }
    }
}
