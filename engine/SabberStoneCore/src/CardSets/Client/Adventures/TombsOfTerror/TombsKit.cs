// SPDX-License-Identifier: AGPL-3.0-only
// Tombs of Terror: the pieces its card scripts share. Written for SoloStone from the cards' own text and data and the public wiki
// (hearthstone.wiki.gg); see TombsCommon.cs below. The Dalaran Heist port is not referenced: shared operations come from
// SharedAdventure (AdventureEffects, AdventureHeroPowers, AdventureTavernRules) and the small local helpers below.
using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enchants;
using SabberStoneCore.EffectSystem;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.src.Loader;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;

using static SabberStoneCore.CardSets.Client.Adventures.SharedAdventure.AdventureEffects;

namespace SabberStoneCore.CardSets.Client.Adventures.TombsOfTerror
{
    internal static partial class TombsCardScripts
    {
        private static void GiveAll(Game game, IEntity source, IEnumerable<IPlayable> targets, string enchantment)
        {
            foreach (var target in targets.ToArray()) Give(game, source, target, enchantment);
        }

        private static IPlayable DrawOne(Game game, Controller owner, Func<IPlayable, bool> filter) =>
            new EffectContext(game, owner.Id, 0).DrawWhere(filter);

        private static readonly Dictionary<PlayReq, int> TombsFriendlyMinion =
            new() { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_FRIENDLY_TARGET, 0 } };

        // ---------------------------------------------------------------- treasures

        /// <summary>The treasure pool (wiki Tombs_of_Terror, Treasures: 28 dbf ids — "selected from one of three random cards from the
        /// pool of treasure cards" after rounds 3 and 7): what "a random Treasure" and "Discover a Treasure" pick from.</summary>
        internal static readonly string[] TombsTreasurePool =
        {
            "ULDA_001", "ULDA_004", "ULDA_006", "ULDA_008", "ULDA_012", "ULDA_013", "ULDA_034", "ULDA_035", "ULDA_036", "ULDA_040",
            "ULDA_041", "ULDA_043", "ULDA_044", "ULDA_110", "ULDA_111", "ULDA_112", "ULDA_113", "ULDA_114", "ULDA_115", "ULDA_118",
            "ULDA_202", "ULDA_301", "ULDA_306", "ULDA_307", "ULDA_403", "ULDA_406", "ULDA_407", "ULDA_503",
        };

        /// <summary>The treasures an effect can give during a game: the pool's cards that work, without the ones that only make
        /// sense in a deck from the start of a game ("Start of Game: Draw this", tag 968) or act on the run itself.</summary>
        internal static List<Card> TombsGeneratedTreasures(IEntity source)
        {
            string self = (source as IPlayable)?.Card.Id ?? (source as Enchantment)?.Creator?.Card.Id;
            return TombsTreasurePool.Where(id => id != self).Select(TryCard)
                .Where(card => card != null && card.Implemented && card[(GameTag)968] == 0 && card.Id != "ULDA_115" && card.Id != "ULDA_306").ToList();
        }

        /// <summary>A random Treasure for an effect (Flo Slatebrand), never the card generating it; null when none works.</summary>
        internal static Card TombsRandomTreasure(Game g, IEntity source)
        {
            var pool = TombsGeneratedTreasures(source);
            return pool.Count > 0 ? pool[g.Random.Next(pool.Count)] : null;
        }

        // ---------------------------------------------------------------- the explorers' two classes

        /// <summary>The classes of a player: a Tombs of Terror explorer has two (MULTIPLE_CLASSES on the hero card: Reno Mage and
        /// Rogue, Sir Finley Paladin and Shaman, Elise Druid and Priest, Brann Hunter and Warrior); anyone else, the hero's class.</summary>
        internal static IReadOnlyList<CardClass> TombsClasses(Controller c)
        {
            int mask = c.Hero?.Card[GameTag.MULTIPLE_CLASSES] ?? 0;
            if (mask == 0) return new[] { c.HeroClass };
            var classes = new List<CardClass>();
            for (int value = 1; value <= 14; value++)
                if ((mask & (1 << (value - 1))) != 0) classes.Add((CardClass)value);
            return classes;
        }

        /// <summary>A card of one of the player's classes (both, for an explorer).</summary>
        internal static bool TombsIsClassCard(Controller c, Card card) => TombsClasses(c).Contains(card.Class);

        // ---------------------------------------------------------------- Lackeys

        /// <summary>A random Lackey card (the engine's Lackey list).</summary>
        internal static Card TombsRandomLackey(Game g) => AddLackeyTask.Lackeys[g.Random.Next(AddLackeyTask.Lackeys.Length)];

        /// <summary>A Lackey (the card's MARK_OF_EVIL).</summary>
        internal static bool TombsIsLackey(IPlayable p) => p != null && p.Card[GameTag.MARK_OF_EVIL] == 1;

        // ---------------------------------------------------------------- Passive Hero Powers

        /// <summary>A Passive Hero Power: it can't be used, whatever its card data says (many of this adventure's lack HIDE_STATS,
        /// the tag the engine reads for it).</summary>
        internal static CardDef TombsPassive(Power power) => new CardDef(power) { Configure = PassiveHeroPowerRules.Mark };

        // ---------------------------------------------------------------- play requirements

        /// <summary>A Hero Power that summons needs a free board slot.</summary>
        internal static readonly Dictionary<PlayReq, int> TombsMinionSlot = new Dictionary<PlayReq, int> { { PlayReq.REQ_NUM_MINION_SLOTS, 1 } };
        /// <summary>A Hero Power that adds a card to the hand needs room in it.</summary>
        internal static readonly Dictionary<PlayReq, int> TombsHandNotFull = new Dictionary<PlayReq, int> { { PlayReq.REQ_HAND_NOT_FULL, 0 } };
        internal static readonly Dictionary<PlayReq, int> TombsEnemyMinion =
            new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_ENEMY_TARGET, 0 } };
        internal static readonly Dictionary<PlayReq, int> TombsDamagedMinion =
            new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_DAMAGED_TARGET, 0 } };
        internal static Dictionary<PlayReq, int> TombsFriendlyOfRace(Race race) => new Dictionary<PlayReq, int>
        {
            { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_FRIENDLY_TARGET, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_TARGET_WITH_RACE, (int)race }
        };

        // ---------------------------------------------------------------- the board

        /// <summary>The minions effects can see on a side (BoardZone.Interactable: on the board, alive, not Dormant).</summary>
        internal static List<Minion> TombsMinions(Controller c) => c.BoardZone.Interactable.Where(m => !m.IsDead && !m.ToBeDestroyed && m.Health > 0).ToList();

        /// <summary>The minions effects can see on both sides, the given player's first.</summary>
        internal static List<Minion> TombsAllMinions(Controller c) => TombsMinions(c).Concat(TombsMinions(c.Opponent)).ToList();

        /// <summary>A random element, or null for an empty list.</summary>
        internal static T TombsPick<T>(Game g, IList<T> list) where T : class
        {
            if (list == null || list.Count == 0) return null;
            if (list.Count > 1) g.OnRandomHappened(true);
            return list[g.Random.Next(list.Count)];
        }

        /// <summary>Summons a new minion of <paramref name="cardId"/> for <paramref name="c"/>; the minion when it is in play, else null.</summary>
        internal static Minion TombsSummon(Game g, Controller c, Card card, IEntity source, int position = -1)
        {
            if (card == null || card.Type != CardType.MINION || c.BoardZone.IsFull) return null;
            var m = (Minion)Entity.FromCard(c, card, new EntityData { [GameTag.CREATOR] = source.Id });
            Generic.SummonBlock.Invoke(g, m, position, source);
            return m.Zone?.Type == Zone.PLAY ? m : null;
        }

        internal static Minion TombsSummon(Game g, Controller c, string cardId, IEntity source, int position = -1) =>
            TombsSummon(g, c, TryCard(cardId), source, position);

        /// <summary>An enchantment whose first two effects take their numbers from the two script values (+N/+M).</summary>
        internal static void TombsGive(Game g, IEntity source, IPlayable target, string enchantment, int num1, int num2) =>
            Generic.AddEnchantmentBlock(g, Cards.FromId(enchantment), (IPlayable)source, target, num1, num2, 0);

        /// <summary>The minion an enchantment's effect belongs to (a granted Deathrattle runs with the enchantment or the minion as
        /// its source).</summary>
        internal static Minion TombsBearer(IEntity s) => s is Enchantment e ? e.Target as Minion : s as Minion;

        /// <summary>A card with Discover: the card's DISCOVER tag, or the keyword in its text (a few cards lack the tag).</summary>
        internal static bool TombsIsDiscoverCard(Card card) =>
            card != null && (card[GameTag.DISCOVER] > 0 || (card.Text?.IndexOf("Discover", StringComparison.Ordinal) ?? -1) >= 0);

        /// <summary>A new copy of <paramref name="card"/> in <paramref name="c"/>'s hand, made by <paramref name="source"/>; null with a full hand.</summary>
        internal static IPlayable TombsAddToHand(Controller c, Card card, IEntity source)
        {
            if (card == null || c.HandZone.IsFull) return null;
            IPlayable p = Entity.FromCard(c, card, new EntityData { [GameTag.CREATOR] = source.Id, [GameTag.DISPLAYED_CREATOR] = source.Id });
            return Generic.AddHandPhase.Invoke(c, p) ? p : null;
        }

        /// <summary>The number an "@" in a card's text shows (TAG_SCRIPT_DATA_NUM_1), at least <paramref name="least"/>.</summary>
        internal static int TombsNumber(IEntity s, int least = 1) => Math.Max(least, s[GameTag.TAG_SCRIPT_DATA_NUM_1]);

        /// <summary>The damaged minion a character just attacked died of it (the attack's defender).</summary>
        internal static bool TombsAttackKilledMinion(IPlayable attacker) =>
            attacker?.Game.CurrentEventData?.EventTarget is Minion m && (m.IsDead || m.ToBeDestroyed || m.Health <= 0);

        // ---------------------------------------------------------------- small local helpers (kept out of the Heist port)

        /// <summary>Destroys a card: a minion or weapon in play dies at the next death check; a card in hand is discarded; a deck
        /// card goes to the graveyard; a Secret is destroyed.</summary>
        internal static void TombsDestroy(IPlayable card, IEntity source)
        {
            if (card == null || card.ToBeDestroyed) return;
            switch (card.Zone?.Type)
            {
                case Zone.HAND:
                    Generic.DiscardBlock.Invoke(card.Controller, card);
                    break;
                case Zone.DECK:
                case Zone.SECRET:
                case Zone.SETASIDE:
                    card.Controller.GraveyardZone.Add(card.Zone.Remove(card));
                    break;
                case Zone.GRAVEYARD:
                case Zone.REMOVEDFROMGAME:
                    break;
                default:
                    DeathContextRules.RecordDestroy(card, source);
                    card.Destroy();
                    break;
            }
        }

        /// <summary>A "Legendary" card by its frame (ELITE) or rarity.</summary>
        internal static bool IsLegendary(Card card) => card != null && (card[GameTag.ELITE] > 0 || card.Rarity == Rarity.LEGENDARY);

        /// <summary>A Colossal minion (never a random pick for the battlefield).</summary>
        internal static bool IsColossal(Card card) => ColossalRules.AppendagesFor(card.Id) != null;

        /// <summary>A card of this minion type, in hand (a card, not yet a minion) or in play.</summary>
        internal static bool IsRaceCard(IPlayable p, Race race) => p is Minion m ? m.IsRace(race) : p?.Card.IsRace(race) == true;

        /// <summary>N different random minions of a pool (never Untouchable ones).</summary>
        internal static List<Minion> PickMinions(Game g, IEnumerable<Minion> from, int n)
        {
            var pool = from.Where(m => !m.Untouchable).ToList();
            var picked = new List<Minion>();
            while (picked.Count < n && pool.Count > 0)
            {
                Minion m = pool[g.Random.Next(pool.Count)];
                pool.Remove(m);
                picked.Add(m);
            }
            return picked;
        }

        /// <summary>The cards of a controller that died this game, the first death first.</summary>
        internal static List<IPlayable> DiedThisGame(Controller c)
        {
            var dead = new List<IPlayable>();
            foreach (var death in c.Game.HistoryFacts.Query.Deaths())
                if (death.ControllerId == c.Id && c.Game.IdEntityDic.TryGetValue(death.EntityId, out IPlayable p))
                    dead.Add(p);
            return dead;
        }

        /// <summary>A pre-damage trigger's task that prevents the damage.</summary>
        internal static readonly ISimpleTask PreventDamage = new CustomTask((g, c, s, t, stack) =>
        {
            if (g.CurrentEventData != null) g.CurrentEventData.EventNumber = 0;
        });

        /// <summary>"They cost (0) this turn": a one-turn ADD of (0 - Cost).</summary>
        internal static void FreeThisTurn(Game g, IEntity source, IPlayable card, string enchantment)
        {
            if (card?.Zone?.Type == Zone.HAND)
                Generic.AddEnchantmentBlock(g, Cards.FromId(enchantment), (IPlayable)source, card, 0 - card.Cost, 0, 0);
        }

        /// <summary>A weapon loses 1 Durability (the hero holds it: no zone).</summary>
        internal static void LoseDurability(IEntity source)
        {
            if (source is Weapon w && w.Controller?.Hero?.Weapon?.Id == w.Id) w.Damage += 1;
        }

        /// <summary>Reborn for a minion already in play or one that is dying (Death's Embrace).</summary>
        internal static void GiveReborn(IPlayable target)
        {
            if (!(target is Minion minion)) return;
            new Effect(GameTag.REBORN, EffectOperator.SET, 1).ApplyTo(minion);
            minion[GameTag.HAS_BEEN_REBORN] = 0;
        }
    }
}
