using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.Actions
{
    // Forgetful, "50% chance to attack the wrong enemy" (https://hearthstone.wiki.gg/wiki/Forgetful): when the character
    // attacks, it has a 50% chance to attack an enemy that is not the intended target, if such an alternate target exists,
    // chosen at random among all other enemy characters (heroes and minions; Stealth and Immune ones too). It runs in the
    // attack step with Secrets (an on-attack trigger), in the order the cards came into play.
    public static class ForgetfulRules
    {
        public static Trigger DefenderTrigger() => Create(TriggerSource.SELF_AS_TARGET, defender: true);

        public static Trigger Trigger(TriggerSource attacks = TriggerSource.SELF) => Create(attacks, defender: false);

        private static Trigger Create(TriggerSource attacks, bool defender) => new Trigger(TriggerType.ATTACK) {
            TriggerSource = attacks,
            SingleTask = new CustomTask((game, controller, source, target, stack) => {
                var attack = game.CurrentEventData;
                if (!(attack?.EventSource is ICharacter attacker) || !(attack.EventTarget is ICharacter current)) return;
                if (defender && (attacker.Controller == controller || current != source)) return;
                var enemy = attacker.Controller.Opponent;
                var others = new List<ICharacter>();
                if (enemy.Hero != current && !enemy.Hero.IsDead) others.Add(enemy.Hero);
                others.AddRange(enemy.BoardZone.Interactable.Where(m => m != current && !m.IsDead));
                if (others.Count == 0) return;
                game.OnRandomHappened(true);
                if (game.Random.Next(2) == 0) return;
                var wrong = others[game.Random.Next(others.Count)];
                game.ProposedDefender = wrong.Id;
                attack.EventTarget = wrong;
                attack.ForgetfulRedirected = true;
            })
        };
    }
}
