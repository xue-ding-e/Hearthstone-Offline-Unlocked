// SPDX-License-Identifier: AGPL-3.0-only
// The Dalaran Heist: the card rules the adventure service calls when it sets up a game. Adapted from OpenHS Server (Renovice),
// Actions/DalaranHeistGroup2.cs (ActivateStartingHeroPower).
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.SimpleTasks;

namespace SabberStoneCore.CardSets.Client.Adventures.DalaranHeist
{
    /// <summary>Card rules of the adventure that the adventure service (engine/SabberStoneCore/src/Adventure) calls.</summary>
    public static class HeistRules
    {
        internal static void SucceedRatKing(Controller owner)
        {
            if (!owner.Hero.ToBeDestroyed || owner.PlayState == PlayState.CONCEDED || owner.Game.State == State.COMPLETE) return;
            var heir = owner.BoardZone.Interactable.Where(m => m.Card.Id == "DALA_BOSS_30t" && !m.IsSilenced && !m.IsDead)
                .OrderBy(m => m.OrderOfPlay).FirstOrDefault();
            if (heir == null) return;
            int health = heir.Health;
            Generic.RemoveMinionFromGame(heir);
            var hero = owner.Hero;
            hero.ToBeDestroyed = false;
            if (health > hero.BaseHealth) hero.BaseHealth = health;
            hero.Damage = hero.BaseHealth - health;
            owner.PlayState = PlayState.PLAYING;
        }

        public static bool IsTavernHost(Card hero) =>
            hero?.Id is "DALA_BOSS_99h" or "DALA_BOSS_98h";
    }
}
