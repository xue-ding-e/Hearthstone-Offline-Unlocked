// SPDX-License-Identifier: AGPL-3.0-only
// Tombs of Terror: the final encounter — Tekahn, Plague Lord of Flame at the height of his power, against a relay of the four
// explorers (wiki Tekahn, Plague Lord of Flame). The player starts as the team (ULDA_Explorers), chooses an explorer and one of
// their Hero Powers, and each explorer who falls is rescued and replaced by the next; the fight is lost only when the fourth one
// falls, or when Soul Pyre (ULDA_BOSS_67p3) finishes them off.
using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;

namespace SabberStoneCore.CardSets.Client.Adventures.TombsOfTerror
{
    /// <summary>One explorer of the final encounter's relay: their hero card, their loadout's Hero Powers and deck.</summary>
    public sealed class TombsFinaleExplorer
    {
        public string Hero { get; set; }
        public IReadOnlyList<string> Powers { get; set; }
        public IReadOnlyList<string> Deck { get; set; }
    }

    /// <summary>The result of settling a final encounter. A tie (both sides fall together) is its own outcome: the run replays it.</summary>
    public enum TombsFinaleOutcome { Win, Loss, Tie }

    public static class TombsFinale
    {
        public const string BossId = "ULDA_BOSS_67h";
        // A persistent entry for the selection and each explorer. Each explorer owns the entries for their loadout.
        private const int ChoiceKey = 19013, ExplorerKey = 19014, PowerKey = 19015, DeckKey = 19016;
        private const int HeroicKey = 19017;
        private const int SoulPyreKey = 19018;

        internal static readonly ISimpleTask PickExplorerOrPower = new CustomTask((g, c, source, target, stack) =>
        {
            if (target == null) return;
            var encounter = (IPlayable)source;
            var party = PayloadRules.Entries(c, ExplorerKey);
            if (target.Card.Type == CardType.HERO)
            {
                var next = party.Single(member => member.Card == target.Card);
                encounter[PayloadRules.Link] = next.Id;
                var powers = PayloadRules.Entries(next, PowerKey).Select(entry => entry.Card).ToArray();
                if (powers.Length == 1) TakeOver(c, encounter, next, powers[0]);
                else Offer(c, encounter, powers);
            }
            else if (target.Card.Type == CardType.HERO_POWER)
            {
                var next = party.Single(member => member.Id == encounter[PayloadRules.Link]);
                TakeOver(c, encounter, next, target.Card);
            }
        });

        /// <summary>Prepares the final encounter: the selection card, the relay's loadouts and the immune explorer team.</summary>
        public static void Initialize(Game game, IReadOnlyList<TombsFinaleExplorer> explorers, bool heroic = false)
        {
            if (game == null || explorers == null) return;
            var c = game.Player1;
            var encounter = PayloadRules.StoreCard(c, ChoiceKey, Cards.FromId("ULDA_BOSS_67d"), 0);
            encounter[PayloadRules.Value] = 1;
            if (heroic)
            {
                PayloadRules.StoreCard(c, HeroicKey, Cards.FromId("GAME_005"), 0);
                game.Player2.Hero.HeroPower.Cost = 0;
            }
            foreach (var explorer in explorers)
            {
                var member = PayloadRules.StoreCard(c, ExplorerKey, Cards.FromId(explorer.Hero), 0);
                foreach (var id in explorer.Powers) PayloadRules.StoreCard(member, PowerKey, Cards.FromId(id), 0);
                foreach (var id in explorer.Deck) PayloadRules.StoreCard(member, DeckKey, Cards.FromId(id), 0);
            }
            c.Hero.IsImmune = true;
        }

        internal static void ApplyPhaseCost(Game game)
        {
            if (game?.Player2?.Hero == null || !game.Player2.Hero.Card.IsSameCardAs(Cards.FromId(BossId))) return;
            if (PayloadRules.Entries(game.Player1, HeroicKey).Length > 0)
                game.Player2.Hero.HeroPower.Cost = 0;
        }

        /// <summary>Soul Pyre killed the explorer: the relay cannot rescue them (ULDA_BOSS_67p3's task marks the lethal).</summary>
        internal static void MarkSoulPyreLethal(Game game)
        {
            if (PayloadRules.Entries(game.Player1, ChoiceKey).Length != 0 && !SoulPyreLethal(game))
                PayloadRules.StoreCard(game.Player1, SoulPyreKey, Cards.FromId("GAME_005"), 0);
        }

        internal static bool SoulPyreLethal(Game game) => PayloadRules.Entries(game.Player1, SoulPyreKey).Length != 0;

        /// <summary>The explorer who fell is rescued at 1 Health and the next one is offered; false when the last one fell or Soul
        /// Pyre finished them (the fight is lost then, the relay is over).</summary>
        public static bool RescueExplorer(Game game)
        {
            var c = game?.Player1;
            var hero = c?.Hero;
            if (hero == null || !hero.ToBeDestroyed || game.Player2?.Hero?.Card.IsSameCardAs(Cards.FromId(BossId)) != true) return false;
            if (SoulPyreLethal(game)) return false;
            var encounter = PayloadRules.Entries(c, ChoiceKey).FirstOrDefault();
            if (encounter == null || !PayloadRules.Entries(c, ExplorerKey).Any(member => member[PayloadRules.Value] == 0)) return false;
            encounter[PayloadRules.Value] = 1;
            hero.Damage = Math.Max(0, hero.BaseHealth - 1);
            hero.ToBeDestroyed = false;
            hero.IsImmune = true;
            OfferExplorer(game);
            return true;
        }

        /// <summary>Offers the next explorer (and their Hero Powers) to the player at the start of their turn.</summary>
        public static bool OfferExplorer(Game game)
        {
            var c = game?.Player1;
            if (c == null || game.CurrentPlayer != c || c.Choice != null || game.Player2?.Hero?.Card.Id != BossId) return false;
            var encounter = PayloadRules.Entries(c, ChoiceKey).FirstOrDefault();
            if (encounter == null || encounter[PayloadRules.Value] == 0) return false;
            if (c.Hero.Card.Id == "ULDA_Explorers" && encounter[PayloadRules.Generation] == 0)
            {
                encounter[PayloadRules.Generation] = 1;
                var boss = c.Opponent;
                var rakanishu = boss.DeckZone.FirstOrDefault(card => card.Card.Id == "ULDA_033");
                if (rakanishu != null && !boss.HandZone.Any(card => card.Card.Id == "ULDA_033"))
                {
                    var replaced = boss.HandZone.FirstOrDefault(card => card.Card.Id != "GAME_005");
                    if (replaced != null) boss.DeckZone.Add(boss.HandZone.Remove(replaced));
                    Generic.AddHandPhase(boss, boss.DeckZone.Remove(rakanishu));
                    boss.DeckZone.Shuffle();
                }
            }
            Offer(c, encounter, PayloadRules.Entries(c, ExplorerKey).Where(member => member[PayloadRules.Value] == 0)
                .Select(member => member.Card).ToArray());
            return true;
        }

        internal static bool IsSelectingExplorer(Controller c) =>
            c.Choice is { SourceId: var sourceId } && c.Game.IdEntityDic.TryGetValue(sourceId, out var source)
            && source[PayloadRules.Key] == ChoiceKey && source[PayloadRules.Owner] == c.Id;

        private static void Offer(Controller c, IPlayable encounter, Card[] options) =>
            Generic.CreateChoiceCards.Invoke(c, encounter, null, ChoiceType.GENERAL, ChoiceAction.STACK, options, PickExplorerOrPower);

        private static void TakeOver(Controller c, IPlayable encounter, IPlayable member, Card power)
        {
            bool first = c.Hero.Card.Id == "ULDA_Explorers";
            var oldHero = c.Hero;
            oldHero.IsImmune = false;
            oldHero.HeroPower.ActivatedTrigger?.Remove();
            oldHero.HeroPower.OngoingEffect?.Remove();
            c.AddHeroAndPower(member.Card, power);
            c.BaseClass = c.HeroClass;
            c.Hero.BaseHealth = 50;
            HeroSwapRules.RebindAuras(c, oldHero, c.Hero);
            SharedAdventure.AdventureHeroPowers.Activate(c);
            foreach (var old in c.DeckZone.GetAll()) c.SetasideZone.Add(c.DeckZone.Remove(old));
            foreach (var card in PayloadRules.Entries(member, DeckKey))
                Entity.FromCard(c, card.Card, new EntityData { [GameTag.CREATOR] = encounter.Id }, c.DeckZone);
            c.DeckZone.Shuffle();
            member[PayloadRules.Value] = 1;
            encounter[PayloadRules.Link] = 0;
            encounter[PayloadRules.Value] = 0;
            // A fresh hand: the first explorer's is refilled to four cards, a later relay member's to one.
            int refill = first ? 4 : 1;
            while (c.HandZone.Count < refill && !c.DeckZone.IsEmpty) Generic.Draw(c);
        }

        /// <summary>The encounter's outcome: a win when Tekahn fell, a loss when the relay is spent, and an explicit Tie when both
        /// sides fell together — the run replays a tie rather than counting it as either.</summary>
        public static TombsFinaleOutcome Settle(Game game)
        {
            if (game?.Player1?.Hero == null || game.Player2?.Hero == null) return TombsFinaleOutcome.Loss;
            if (game.Player1.PlayState == PlayState.TIED) return TombsFinaleOutcome.Tie;
            bool playerDead = game.Player1.Hero.ToBeDestroyed || game.Player1.Hero.IsDead || game.Player1.Hero.Health <= 0;
            bool bossDead = game.Player2.Hero.ToBeDestroyed || game.Player2.Hero.IsDead || game.Player2.Hero.Health <= 0;
            if (playerDead && bossDead) return TombsFinaleOutcome.Tie;
            if (bossDead) return TombsFinaleOutcome.Win;
            if (playerDead) return TombsFinaleOutcome.Loss;
            return game.State == State.COMPLETE && game.Player1.PlayState == PlayState.WON ? TombsFinaleOutcome.Win : TombsFinaleOutcome.Loss;
        }
    }
}
