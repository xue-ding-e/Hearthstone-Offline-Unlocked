// SPDX-License-Identifier: AGPL-3.0-only
// Shared tavern operations adapted from OpenHS Server (Renovice), DalaranHeistCardsGenHs5.cs.
using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.CardSets.Client.Adventures.TombsOfTerror;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using static SabberStoneCore.CardSets.Client.Adventures.SharedAdventure.AdventureEffects;

namespace SabberStoneCore.CardSets.Client.Adventures.SharedAdventure
{
    public static class AdventureTavernRules
    {
        private const GameTag PlacedBy = (GameTag)1254;
        private const int StartingHealthUpgrade = 19004;
        private static readonly Dictionary<int, (int Count, Func<Card, bool> Filter)> Hosts = new();

        internal static readonly Dictionary<PlayReq, int> TavernFriendlyMinion = new()
        {
            { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_FRIENDLY_TARGET, 0 }
        };
        internal static readonly Dictionary<PlayReq, int> TavernEnemyMinion = new()
        {
            { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_ENEMY_TARGET, 0 }
        };

        internal static void DeclareHost(Card hero, int count, Func<Card, bool> filter)
        {
            Hosts.Add(hero.AssetId, (count, filter));
            BossRules.SkipOpponentTurnDraw(hero);
        }

        internal static bool IsHost(Card hero) => hero != null && Hosts.ContainsKey(hero.AssetId);

        internal static void RefreshTavern(Game game, Controller player, IEntity source)
        {
            var host = player.Opponent;
            if (!Hosts.TryGetValue(host.Hero.Card.AssetId, out var display)) return;
            int count = host.Hero.Card.Id == "ULDA_BOSS_99h" && TombsRules.TavernUpgraded(game) ? 7 : display.Count;
            var deck = player.DeckZone.OfType<Minion>()
                .Where(m => !m.Untouchable && RunDeckRules.Slot(player, m) > 0).ToArray();
            foreach (var minion in Sample(game, deck, count))
            {
                if (player.BoardZone.IsFull) break;
                Generic.RemoveFromZone(player, minion);
                Generic.SummonBlock(game, minion, -1, source);
                if (minion.Zone == player.BoardZone)
                {
                    Settle(minion, source);
                    minion[GameTag.CANT_ATTACK] = 1;
                }
            }

            for (int i = 0; i < count && !host.BoardZone.IsFull; i++)
            {
                Card card = RandomBoardMinion(game, candidate => !candidate.Untouchable && (display.Filter?.Invoke(candidate) ?? true));
                if (card == null) break;
                var minion = (Minion)Entity.FromCard(host, card, new EntityData { [GameTag.CREATOR] = source.Id });
                Generic.SummonBlock(game, minion, -1, source);
                if (minion.Zone == host.BoardZone) Settle(minion, source);
            }
        }

        private static void Settle(Minion minion, IEntity source)
        {
            minion[PlacedBy] = source.Id;
            minion.IsExhausted = false;
        }

        internal static Minion TavernTarget(Controller owner, IPlayable target) =>
            target is Minion m && m.Zone == owner.BoardZone && !m.Untouchable ? m : null;

        internal static List<IPlayable> TavernRunDeckCards(Controller owner) =>
            owner.DeckZone.Concat<IPlayable>(owner.BoardZone.Interactable)
                .Where(card => RunDeckRules.Slot(owner, card) > 0).ToList();

        internal static int TavernRunDeckCost(Controller owner, IPlayable card)
        {
            int cost = RunDeckRules.OriginalDefinition(owner, card).Cost;
            foreach (var effect in RunDeckRules.CostUpgradesOf(owner, card))
                cost = AttributeArithmetic.Apply(cost, effect.Operator, effect.Value);
            return Math.Max(0, cost);
        }

        internal static void TavernRunBuff(Controller owner, IEntity source, IPlayable card, string enchantment, bool revealTarget = false)
        {
            if (!TryApplyUpgrade(owner, source, card, Cards.FromId(enchantment), fromSetup: false) || !revealTarget || !owner.Game.History)
                return;
            if (card.Zone == owner.DeckZone)
                Generic.RevealCardBlock((IPlayable)source, card);
            else if (card.Zone == owner.BoardZone)
                owner.Game.PowerHistory.TargetRange(new[] { card.Id });
        }

        public static void ApplyUpgrade(Controller owner, IEntity source, IPlayable card, Card upgrade, bool fromSetup = false) =>
            TryApplyUpgrade(owner, source, card, upgrade, fromSetup);

        private static bool TryApplyUpgrade(Controller owner, IEntity source, IPlayable card, Card upgrade, bool fromSetup)
        {
            if (!RunDeckRules.AddEnchantment(owner, card, upgrade, fromSetup)) return false;
            AttachUpgrade(source, card, upgrade);
            return true;
        }

        private static void AttachUpgrade(IEntity source, IPlayable card, Card upgrade)
        {
            // Marker-only upgrades must still have an actor when history is disabled.
            if (upgrade.Power.Enchant == null && upgrade.Power.Aura == null && upgrade.Power.Trigger == null)
                Enchantment.GetInstance(source.Controller, (IPlayable)source, card, upgrade);
            else
                Give(card.Game, source, card, upgrade.Id);
        }

        internal static bool TavernRecruit(Controller owner, IEntity source, Minion minion)
        {
            if (minion == null || minion.Zone != owner.Opponent.BoardZone || minion.Untouchable || owner.DeckZone.IsFull)
                return false;
            minion[PlacedBy] = 0;
            if (!MoveToDeck(owner, source, minion)) return false;
            RunDeckRules.Add(owner, minion);
            return true;
        }

        internal static bool TavernDismiss(Controller owner, Minion minion)
        {
            if (TavernTarget(owner, minion) == null || !RunDeckRules.Remove(owner, minion)) return false;
            minion[PlacedBy] = 0;
            Generic.RemoveMinionFromGame(minion);
            return true;
        }

        internal static void ReturnTavernMinion(IEntity source, Minion minion)
        {
            minion[PlacedBy] = 0;
            var owner = minion.Controller;
            var upgrades = RunDeckRules.EnchantmentsOf(owner, minion);
            if (!MoveToDeck(owner, source, minion)) return;
            foreach (var upgrade in upgrades)
                AttachUpgrade(source, minion, upgrade);
        }

        internal static void TavernCopyUpgrades(Controller owner, IEntity source, IPlayable original, IPlayable copy)
        {
            foreach (var enchantment in RunDeckRules.EnchantmentsOf(owner, original))
                TavernRunBuff(owner, source, copy, enchantment.Id);
        }

        internal static void TavernNewDeckCards(Controller owner, IEntity source, Card card, int copies, IPlayable original = null)
        {
            for (int i = 0; i < copies && !owner.DeckZone.IsFull; i++)
            {
                var copy = Entity.FromCard(owner, card, new EntityData { [GameTag.CREATOR] = source.Id });
                if (!Generic.ShuffleIntoDeck(owner, source, copy)) break;
                RunDeckRules.Add(owner, copy);
                TavernCopyUpgrades(owner, source, original, copy);
            }
        }

        internal static void AddStartingHealth(Controller owner, int health)
        {
            var upgrade = PayloadRules.StoreCard(owner, StartingHealthUpgrade, Cards.FromId("GAME_005"), 0);
            upgrade.NativeTags[PayloadRules.Value] = health;
        }

        public static int StartingHealthBonus(Controller owner) =>
            PayloadRules.Entries(owner, StartingHealthUpgrade).Sum(upgrade => upgrade[PayloadRules.Value]);

        internal static ISimpleTask TavernDeckSpellChoice(string recipe, Action<Game, Controller, IEntity, IPlayable> picked)
        {
            return new DecisionSpellTask(recipe,
                new DiscoverThenContinueTask((game, owner, source, stack) =>
                    Pick(game, owner.DeckZone.Where(card => card is Spell && RunDeckRules.Slot(owner, card) > 0)
                        .Select(card => card.Card).Distinct(Identity.CardIdentity.Comparer), 4).ToArray()),
                new CustomTask((game, owner, source, target, stack) =>
                {
                    var offer = stack.Playables.FirstOrDefault();
                    if (offer == null) return;
                    var deckCard = owner.DeckZone.FirstOrDefault(card => card is Spell && RunDeckRules.Slot(owner, card) > 0
                        && card.Card.IsSameCardAs(offer.Card));
                    if (deckCard != null) picked(game, owner, source, deckCard);
                }));
        }

        private static IEnumerable<T> Sample<T>(Game game, T[] pool, int count)
        {
            int remaining = pool.Length;
            while (count-- > 0 && remaining > 0)
            {
                if (remaining > 1) game.OnRandomHappened(true);
                int index = game.Random.Next(remaining);
                yield return pool[index];
                pool[index] = pool[--remaining];
            }
        }
    }
}
