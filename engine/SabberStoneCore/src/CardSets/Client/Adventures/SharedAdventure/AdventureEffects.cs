// SPDX-License-Identifier: AGPL-3.0-only
// Shared card effect helpers adapted from OpenHS Server (Renovice).
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Conditions;
using SabberStoneCore.EffectSystem;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Model.RandomPools;
using SabberStoneCore.Model;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Tasks;
using SabberStoneCore.Triggers;
using SabberStoneCore.src.Loader;
using System.Collections.Generic;
using System.Linq;
using System;

namespace SabberStoneCore.CardSets.Client.Adventures.SharedAdventure
{
    internal static class AdventureEffects
    {
        internal static void Configure(Card card, CardDef rules)
        {
            if (rules.PlayReqs != null) card.SetPlayRequirements(rules.PlayReqs);
            if (rules.Entourage != null) card.Entourage = rules.Entourage;
            if (rules.Power != null)
            {
                rules.Power.InfoCardId ??= card.Power?.InfoCardId;
                card.Power = rules.Power;
            }
            rules.Configure?.Invoke(card);
            if (card.Power?.DeathrattleTask != null && !card.Deathrattle) card.SetPrintedDeathrattle();
            card.Implemented = true;
            card.ExcludeFromLegacyRandomPools = true;
        }

        internal static void AddToHand(Controller c, Card card)
        {
            if (!c.HandZone.IsFull) Generic.AddHandPhase.Invoke(c, Entity.FromCard(c, card));
        }

        internal static void EffectAttack(Game g, ICharacter attacker, ICharacter defender)
        {
            if (attacker == null || defender == null || attacker.Zone?.Type != SabberStoneCore.Enums.Zone.PLAY) return;
            new AttackTask(EntityType.SOURCE, EntityType.TARGET).Process(g, attacker.Controller, attacker, (IPlayable)defender);
        }

        internal static CardDef EngineOnly => new CardDef(new Power());

        internal static void Give(Game g, IEntity source, IPlayable target, string enchantment, int num1 = 0) =>
            Generic.AddEnchantmentBlock(g, Cards.FromId(enchantment), (IPlayable)source, target, num1, 0, 0);

        internal static CardDef OneTurn(params IEffect[] effects) => new CardDef(new Power { Enchant = new Enchant(effects) { IsOneTurnEffect = true } });

        internal static List<Card> Pick(Game g, IEnumerable<Card> pool, int n)
        {
            var list = pool.ToList();
            var picks = new List<Card>();
            while (picks.Count < n && list.Count > 0)
            {
                Card c = list[g.Random.Next(list.Count)];
                list.Remove(c);
                picks.Add(c);
            }
            return picks;
        }

        internal static DiscoverThenContinueTask DiscoverOffers(Func<Game, Controller, IEnumerable<Card>> pool, Func<TaskStack, bool> when = null) =>
            new DiscoverThenContinueTask((game, owner, source, stack) =>
            {
                if (when != null && !when(stack)) return Array.Empty<Card>();
                var candidates = pool(game, owner).Distinct(Identity.CardIdentity.Comparer).ToArray();
                if (candidates.Length > 3) game.OnRandomHappened(true);
                return DiscoverTask.GetChoices(new[] { candidates }, 3, game.Random);
            }, (source, offer) =>
            {
                var choice = source.Controller.Choice;
                if (choice.HistoryDiscoverId == 0) source.Game.Facts.MarkDiscover(choice);
            });

        internal static Card RandomBoardMinion(Game g, int cost, Func<Card, bool> where)
        {
            if (!MatchRandomPool.For(g, PoolDestination.Summon).TryMinionsOfCost(cost, out var all)) return null;
            Card self = GeneratingCard(g);
            var pool = all.Where(card => (self == null || !card.IsSameCardAs(self)) && where(card)).ToList();
            return pool.Count > 0 ? pool[g.Random.Next(pool.Count)] : null;
        }

        internal static Card RandomCard(Game g, Func<Card, bool> where)
        {
            Card self = GeneratingCard(g);
            return Pick(g, MatchRandomPool.For(g, PoolDestination.Hand, g.CurrentEventData?.EventSource).All.Where(card => (self == null || !card.IsSameCardAs(self)) && where(card)), 1).FirstOrDefault();
        }

        internal static void Summon(Game g, Controller c, Card card, IEntity source, int position = -1)
        {
            if (card != null && !c.BoardZone.IsFull)
                Generic.SummonBlock.Invoke(g, (Minion)Entity.FromCard(c, card), position, source);
        }

        internal static readonly Dictionary<PlayReq, int> TargetAny =
            new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 } };

        internal static readonly Dictionary<PlayReq, int> TargetMinion =
            new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } };

        internal static Card GeneratingCard(Game g) => g.CurrentEventData?.EventSource?.Card;

        internal static readonly Dictionary<PlayReq, int> BattlecryMinion =
            new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_IF_AVAILABLE, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } };

        internal static IEnumerable<Card> SpellsCast(Game game) => game.HistoryFacts.Query.Casts()
            .Where(cast => cast.Outcome == HistoryCastOutcome.Completed && cast.DefinitionKnown)
            .Select(cast => cast.Definition.ReadDefinition());

        internal static bool IsMinionCard(IPlayable p) => p is Minion;

        internal static int PlayedCost(IPlayable p) => p == null ? 0 : p.Game.HistoryFacts.Query.LatestPlay(p.Id)?.PaidCost ?? p.Cost;

        internal static bool StartedInDeck(IPlayable p) => p.Game.HistoryFacts.Query.StartedInDeck(p.Id, p.Controller.Id);

        internal static void CastCopy(Game g, Controller c, IEntity source, Card card)
        {
            var spell = (Spell)Entity.FromCard(c, card, new EntityData { [GameTag.CREATOR] = source.Id, [GameTag.DISPLAYED_CREATOR] = source.Id });
            new PlayTask(PlayType.SPELL, randTarget: true).Process(g, c, source, null,
                new TaskStack { Playables = new List<IPlayable> { spell } });
        }

        /// <summary>The card with this id, or null when the card file has none.</summary>
        internal static Card TryCard(string id)
        {
            return id != null && Cards.TryFromId(id, out Card card) ? card : null;
        }

        /// <summary>A random collectible minion for the battlefield matching <paramref name="where"/> (any Cost), or null.</summary>
        internal static Card RandomBoardMinion(Game g, Func<Card, bool> where) =>
            Pick(g, MatchRandomPool.For(g, PoolDestination.Summon, g.CurrentEventData?.EventSource).All
                .Where(card => card.Type == CardType.MINION && !card.IsSameCardAs(GeneratingCard(g))
                    && ColossalRules.AppendagesFor(card.Id) == null && where(card)), 1).FirstOrDefault();

        /// <summary>A random collectible minion of exactly this Cost for the battlefield, or null.</summary>
        internal static Card RandomMinionOfCost(Game g, int cost) => RandomBoardMinion(g, cost, _ => true);

        /// <summary>The cards of the match's format that can be generated for <paramref name="c"/>.</summary>
        internal static IEnumerable<Card> GenerationPool(Game g, Controller c) => MatchRandomPool.For(g, PoolDestination.Hand, controller: c).All;

        /// <summary>A card an effect generates from a dead one is a new entity (CREATOR = the dead one).</summary>
        internal static IPlayable NewFromGraveyard(Controller c, IPlayable dead)
        {
            IPlayable fresh = Entity.FromCard(c, dead.Card);
            fresh[GameTag.CREATOR] = dead.Id;
            return fresh;
        }

        /// <summary><paramref name="card"/> (out of its zone) changes owner to <paramref name="to"/>; the caller puts it somewhere.</summary>
        internal static IPlayable GiveTo(IPlayable card, Controller to)
        {
            card.Zone?.Remove(card);
            if (card.Controller != to)
            {
                card.Controller = to;
                card[GameTag.CONTROLLER] = to.PlayerId;
            }
            return card;
        }

        /// <summary>Summons a minion of the hand (the same entity: no Battlecry).</summary>
        internal static bool SummonFromHand(Controller c, Minion minion, IEntity source)
        {
            if (minion?.Zone?.Type != Zone.HAND || c.BoardZone.IsFull) return false;
            c.HandZone.Remove(minion);
            Generic.SummonBlock.Invoke(c.Game, minion, -1, source);
            return true;
        }

        /// <summary>Summons a random minion of the deck matching <paramref name="where"/> (it leaves the deck); the minion, or null.</summary>
        internal static Minion SummonFromDeck(Game g, Controller c, IEntity source, Func<IPlayable, bool> where)
        {
            if (c.BoardZone.IsFull) return null;
            var pool = c.DeckZone.Where(p => p is Minion && where(p)).ToList();
            if (pool.Count == 0) return null;
            var m = (Minion)pool[g.Random.Next(pool.Count)];
            Generic.RemoveFromZone.Invoke(c, m);
            Generic.SummonBlock.Invoke(g, m, -1, source);
            return m.Zone?.Type == Zone.PLAY ? m : null;
        }

        /// <summary>Shuffles a card into <paramref name="c"/>'s deck from wherever it is (enchantments and damage reset; a full deck:
        /// a minion in play dies, anything else goes to the graveyard).</summary>
        internal static bool MoveToDeck(Controller c, IEntity source, IPlayable p)
        {
            if (p.Zone?.Type == Zone.DECK) return false;
            if (p.Zone?.Type == Zone.GRAVEYARD)
            {
                if (!c.DeckZone.IsFull) Generic.ShuffleIntoDeck(c, source, NewFromGraveyard(c, p));
                return false;
            }
            if (c.DeckZone.IsFull)
            {
                if (p is Minion m && p.Zone?.Type == Zone.PLAY) m.Destroy();
                else if (p.Zone != null) p.Controller.GraveyardZone.Add(p.Zone.Remove(p));
                return false;
            }
            if (p is Minion && p.Zone?.Type == Zone.PLAY)
            {
                Generic.RemoveFromZone.Invoke(p.Controller, p);
                p.Reset();
                GiveTo(p, c);
                return Generic.ShuffleFromBoardIntoDeck(c, source, p);
            }
            p.Zone?.Remove(p);
            GiveTo(p, c);
            return Generic.ShuffleIntoDeck(c, source, p);
        }

        internal static void SwitchSides(List<(Minion Minion, int Position)> moves, IEntity source)
        {
            var transfers = moves.Select(move => (move.Minion, move.Position, Destination: move.Minion.Controller.Opponent)).ToArray();
            var history = transfers.Select(move =>
                move.Destination.BoardZone.IsFull && !transfers.Any(other => other.Minion.Controller == move.Destination)
                    ? null : move.Minion.Game.Facts.ControlTransfer(move.Minion, source)).ToArray();
            try
            {
                foreach (var move in transfers) move.Minion.Controller.BoardZone.Remove(move.Minion);
                foreach (var move in transfers)
                {
                    var minion = move.Minion;
                    var owner = move.Destination;
                    minion.Controller = owner;
                    minion[GameTag.CONTROLLER] = owner.PlayerId;
                    if (owner.BoardZone.IsFull)
                    {
                        owner.GraveyardZone.Add(minion);
                        continue;
                    }
                    owner.BoardZone.Add(minion, Math.Min(move.Position, owner.BoardZone.SlotCount), applyEntrySetters: false, preserveAge: true);
                    minion.IsExhausted = !minion.HasCharge && !minion.IsRush;
                    minion.AttackableByRush = minion.IsRush && !minion.HasCharge;
                }
            }
            finally
            {
                for (int i = history.Length - 1; i >= 0; i--) history[i]?.Dispose();
            }
            transfers.FirstOrDefault().Destination?.Game.AuraUpdate();
        }

        /// <summary>Can this player put <paramref name="secret"/> into play? Not with the Secret zone full or a copy of it already up.</summary>
        internal static bool CanHoldSecret(Controller c, Card secret) =>
            !c.SecretZone.IsFull && !(secret.IsSecret && c.SecretZone.Any(p => p.Card.IsSameCardAs(secret))) && !(secret.IsQuest && c.SecretZone.Quest != null);

        /// <summary>A Secret put straight into play (not a cast); false when it can't be held.</summary>
        internal static bool PutSecretIntoPlay(Controller c, Spell secret)
        {
            if (!CanHoldSecret(c, secret.Card)) return false;
            secret.Zone?.Remove(secret);
            secret.Power?.Trigger?.Activate(secret);
            c.SecretZone.Add(secret);
            if (c == c.Game.CurrentPlayer) secret.IsExhausted = true;
            return true;
        }

        /// <summary>Overload owed by a player ("Overload you for (N)"); returns what was owed.</summary>
        internal static int AddOverload(Controller c, int amount)
        {
            if (c == null || amount <= 0) return 0;
            c.OverloadOwed += amount;
            c.OverloadThisGame += amount;
            return amount;
        }
    }
}
