using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;

namespace SabberStoneCore.Actions
{
    /// <summary>
    /// Darius Crowley's Cannon permanent geometry and damage scaling.
    /// </summary>
    public static class CannonRules
    {
        public const GameTag FiresThisGame = (GameTag)34800;

        /// <summary>Total damage dealt per Cannon shot for <paramref name="owner"/>.</summary>
        public static int CannonDamage(Controller owner)
        {
            if (owner == null) return 1;
            int damage = 1;
            var enchantments = owner.AppliedEnchantments;
            if (enchantments == null) return damage;
            for (int i = 0; i < enchantments.Count; i++)
            {
                string id = enchantments[i].Card.Id;
                if (id == "GILA_605e2") damage += 1;
                else if (id == "GILA_604e2") damage += 2;
            }
            return damage;
        }

        /// <summary>Syncs the printed <c>@</c> damage tag on friendly Cannons in play and hand.</summary>
        public static void RefreshCannons(Controller owner)
        {
            if (owner == null) return;
            int damage = CannonDamage(owner);
            var board = owner.BoardZone;
            for (int i = 0, n = board.SlotCount; i < n; i++)
            {
                var entity = board.GetSlot(i);
                if (entity.Card.Id == "GILA_601" && entity[GameTag.TAG_SCRIPT_DATA_NUM_1] != damage)
                    entity[GameTag.TAG_SCRIPT_DATA_NUM_1] = damage;
            }
            var hand = owner.HandZone;
            for (int i = 0, n = hand.Count; i < n; i++)
            {
                var entity = hand[i];
                if (entity.Card.Id == "GILA_601" && entity[GameTag.TAG_SCRIPT_DATA_NUM_1] != damage)
                    entity[GameTag.TAG_SCRIPT_DATA_NUM_1] = damage;
            }
        }

        /// <summary>
        /// Fires all friendly Cannons left-to-right at opposite enemies (or enemy hero if none are opposite).
        /// Returns <c>true</c> if any enemy minion was mortally wounded by the shots.
        /// </summary>
        public static bool FireCannons(Controller owner)
        {
            if (owner == null) return false;
            Game game = owner.Game;
            int friendlyCount = owner.BoardZone.SlotCount;
            var cannons = new List<(Minion Cannon, int SlotIndex)>();
            for (int i = 0; i < friendlyCount; i++)
            {
                if (owner.BoardZone.GetSlot(i) is Minion minion && minion.Card.Id == "GILA_601")
                    cannons.Add((minion, i));
            }
            if (cannons.Count == 0) return false;

            owner[FiresThisGame] = owner[FiresThisGame] + 1;
            CardSets.Client.Adventures.MonsterHunt.MonsterHuntTreasures.AfterCannonFire(owner);

            Controller enemy = owner.Opponent;
            int enemyCount = enemy.BoardZone.SlotCount;
            bool sameParity = (friendlyCount & 1) == (enemyCount & 1);
            int damage = CannonDamage(owner);
            var hitMinions = new List<Minion>();

            foreach ((Minion cannon, int i) in cannons)
            {
                int c = 2 * i - (friendlyCount - 1);
                var targets = new List<ICharacter>();
                for (int j = 0; j < enemyCount; j++)
                {
                    int e = 2 * j - (enemyCount - 1);
                    bool aligned = sameParity ? e == c : Math.Abs(e - c) == 1;
                    if (!aligned) continue;
                    if (enemy.BoardZone.GetSlot(j) is Minion target && !target.Untouchable)
                        targets.Add(target);
                }
                if (targets.Count == 0) targets.Add(enemy.Hero);

                if (game.History)
                    game.PowerHistory.Add(PowerHistoryBuilder.BlockStart(BlockType.TRIGGER, cannon.Id, "", 0, 0));
                foreach (ICharacter target in targets)
                {
                    Generic.DamageCharFunc(cannon, target, damage, false);
                    if (target is Minion minion) hitMinions.Add(minion);
                }
                if (game.History)
                    game.PowerHistory.Add(PowerHistoryBuilder.BlockEnd());
            }

            bool killedAny = hitMinions.Any(m => m.Health <= 0 || m.ToBeDestroyed);
            game.DeathProcessingAndAuraUpdate();
            return killedAny;
        }

    }
}
