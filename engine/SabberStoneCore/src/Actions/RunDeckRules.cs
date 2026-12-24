using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using System.Runtime.CompilerServices;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;

namespace SabberStoneCore.Actions
{
    public enum RunDeckMutationKind { Add, Remove, Enchant, StartingHealth, HeroPower, NextBossMana, NextBossDraws, BossDamage, Escape }

    public sealed class RunDeckMutation
    {
        public readonly RunDeckMutationKind Kind;
        public readonly int PlayerId, SlotId, Amount;
        public readonly string CardId;
        public readonly bool IsPassive;

        internal RunDeckMutation(RunDeckMutationKind kind, int playerId, int slotId, string cardId, int amount, bool isPassive)
        {
            Kind = kind;
            PlayerId = playerId;
            SlotId = slotId;
            CardId = cardId;
            Amount = amount;
            IsPassive = isPassive;
        }
    }

    // "Add it to your Dungeon Deck": cards a run fight adds to its player's run deck (Dungeon Run's Magic Mirror, Amulet of
    // Domination, Treasure Coffer). The run mode reads the journal at settlement. Legacy runs use side tables.
    // Slotted runs keep typed edits on private payloads so slots and edits rewind together.
    public static class RunDeckRules
    {
        private static readonly ConditionalWeakTable<Game, Dictionary<int, List<string>>> Additions =
            new ConditionalWeakTable<Game, Dictionary<int, List<string>>>();
        private static readonly ConditionalWeakTable<Game, Dictionary<int, List<string>>> PassiveRemovals =
            new ConditionalWeakTable<Game, Dictionary<int, List<string>>>();

        internal const GameTag RunSlot = (GameTag)34720, RunSlotOwner = (GameTag)34721;
        private const GameTag LastSlot = (GameTag)34722;
        internal const GameTag SlotDefinition = (GameTag)34723;
        private const int SlotEditKey = 19003, SavedUpgradeKey = 19002;

        public enum EditKind { AddCard = 1, RemoveCard, AddEnchantment }
        public static bool IsInternalTag(GameTag tag) => tag is RunSlot or RunSlotOwner or LastSlot or SlotDefinition;

        public static bool HasSlots(Controller owner) => owner.NativeTags.ContainsKey(LastSlot);

        /// <summary>Assign stable slots before play. The high-water mark may include retired slots.</summary>
        public static void InitializeSlots(Controller owner, IReadOnlyList<(IPlayable Card, int Slot)> cards, int lastSlot = 0)
        {
            if (HasSlots(owner)) throw new InvalidOperationException("Run-deck slots are already initialized.");
            var slots = new HashSet<int>();
            var entities = new HashSet<int>();
            foreach (var (card, slot) in cards)
                if (card?.Controller != owner || slot <= 0 || !slots.Add(slot) || !entities.Add(card.Id) || card[RunSlot] != 0)
                    throw new ArgumentException("Expected one positive, unique run slot per owned card.", nameof(cards));
            foreach (var (card, slot) in cards) Bind(owner, card, slot);
            owner.NativeTags[LastSlot] = Math.Max(lastSlot, slots.Count == 0 ? 0 : slots.Max());
        }

        public static int Slot(Controller owner, IPlayable card) =>
            card?.Game == owner.Game && card[RunSlotOwner] == owner.Id ? card[RunSlot] : 0;

        internal static Card OriginalDefinition(Controller owner, IPlayable card) =>
            Slot(owner, card) == 0 ? null : OriginalDefinition(card);

        // Older snapshots only recorded slot number and owner.
        private static Card OriginalDefinition(IPlayable card) =>
            card.NativeTags.TryGetValue(SlotDefinition, out int assetId) ? Cards.FromAssetId(assetId) : card.Card;

        private static void Bind(Controller owner, IPlayable card, int slot)
        {
            card.NativeTags[RunSlot] = slot;
            card.NativeTags[RunSlotOwner] = owner.Id;
            card.NativeTags[SlotDefinition] = card.Card.AssetId;
        }

        internal static void StripSlot(IDictionary<GameTag, int> tags)
        {
            tags.Remove(RunSlot);
            tags.Remove(RunSlotOwner);
            tags.Remove(SlotDefinition);
        }

        internal static void TransferSlot(IPlayable oldCard, IPlayable newCard)
        {
            if (!oldCard.NativeTags.TryGetValue(RunSlot, out int slot)) return;
            newCard.NativeTags[RunSlot] = slot;
            newCard.NativeTags[RunSlotOwner] = oldCard[RunSlotOwner];
            newCard.NativeTags[SlotDefinition] = OriginalDefinition(oldCard).AssetId;
            StripSlot(oldCard.NativeTags);
        }

        private static IPlayable Record(Controller owner, int key, int slot, Card definition)
        {
            var row = PayloadRules.StoreCard(owner, key, Cards.FromId("GAME_005"), 0);
            row.NativeTags[PayloadRules.Link] = slot;
            row.NativeTags[PayloadRules.Value] = definition.AssetId;
            return row;
        }

        private static void Edit(Controller owner, EditKind kind, int slot, Card definition) =>
            Record(owner, SlotEditKey, slot, definition).NativeTags[PayloadRules.Generation] = (int)kind;

        /// <summary>Ordered edits for settlement. The slot identifies the original even after a transform.</summary>
        public static IReadOnlyList<(EditKind Kind, int Slot, Card Card)> EditsOf(Controller owner) =>
            !HasSlots(owner) ? Array.Empty<(EditKind, int, Card)>() : PayloadRules.Entries(owner, SlotEditKey)
                .Select(row => ((EditKind)row[PayloadRules.Generation], row[PayloadRules.Link], Cards.FromAssetId(row[PayloadRules.Value])))
                .ToArray();

        private static int AddSlot(Controller owner, Card card)
        {
            int slot = checked(owner[LastSlot] + 1);
            Edit(owner, EditKind.AddCard, slot, card);
            owner.NativeTags[LastSlot] = slot;
            return slot;
        }

        /// <summary>Record an addition and bind an unassigned actor after it joins the owner's side.</summary>
        public static void Add(Controller owner, IPlayable played)
        {
            if (played?.Game != owner.Game) return;
            if (!HasSlots(owner))
            {
                Add(owner, played.Card);
                return;
            }
            int slot = AddSlot(owner, played.Card);
            if (played.Controller == owner && played[RunSlot] == 0) Bind(owner, played, slot);
        }

        public static bool Remove(Controller owner, IPlayable card)
        {
            int slot = Slot(owner, card);
            if (slot == 0 || !HasSlots(owner)) return false;
            Edit(owner, EditKind.RemoveCard, slot, OriginalDefinition(card));
            StripSlot(card.NativeTags);
            return true;
        }

        /// <summary>Remember a saved upgrade applied by setup, or journal a newly earned upgrade.</summary>
        public static bool AddEnchantment(Controller owner, IPlayable card, Card enchantment, bool fromSetup = false)
        {
            int slot = Slot(owner, card);
            if (slot == 0 || !HasSlots(owner) || enchantment?.Type != CardType.ENCHANTMENT) return false;
            if (fromSetup) Record(owner, SavedUpgradeKey, slot, enchantment);
            else Edit(owner, EditKind.AddEnchantment, slot, enchantment);
            return true;
        }

        public static IReadOnlyList<Card> EnchantmentsOf(Controller owner, IPlayable card)
        {
            int slot = Slot(owner, card);
            if (slot == 0 || !HasSlots(owner)) return Array.Empty<Card>();
            return PayloadRules.Entries(owner, SavedUpgradeKey)
                .Concat(PayloadRules.Entries(owner, SlotEditKey).Where(row => row[PayloadRules.Generation] == (int)EditKind.AddEnchantment))
                .Where(row => row[PayloadRules.Link] == slot).Select(row => Cards.FromAssetId(row[PayloadRules.Value])).ToArray();
        }

        internal static IEnumerable<IEffect> CostUpgradesOf(Controller owner, IPlayable card)
        {
            foreach (var upgrade in EnchantmentsOf(owner, card))
            {
                var enchant = upgrade.Power?.Enchant;
                if (enchant == null || enchant.IsOneTurnEffect || upgrade[GameTag.TAG_ONE_TURN_EFFECT] != 0) continue;
                foreach (var effect in enchant.Effects)
                    if (effect.Tag == GameTag.COST)
                        yield return effect;
            }
        }

        // Run-wide rewards and passive grants have no physical deck actor.
        public static void Record(Controller owner, RunDeckMutationKind kind, int slotId = 0,
            string cardId = null, int amount = 0, bool isPassive = false)
        {
            switch (kind)
            {
                case RunDeckMutationKind.Add when !isPassive:
                    Add(owner, Cards.FromId(cardId));
                    return;
                case RunDeckMutationKind.Remove:
                case RunDeckMutationKind.Enchant:
                    var target = slotId > 0
                        ? owner.Game.IdEntityDic.Select(pair => pair.Value).FirstOrDefault(card => Slot(owner, card) == slotId)
                        : null;
                    bool applied = kind == RunDeckMutationKind.Remove ? Remove(owner, target)
                        : AddEnchantment(owner, target, Cards.FromId(cardId));
                    if (!applied) throw new ArgumentException("Expected a valid run deck edit.");
                    return;
            }

            var game = owner.Game;
            if (game.RunDeckMutations == null) game.RunDeckMutations = new List<RunDeckMutation>();
            game.RunDeckMutations.Add(new RunDeckMutation(kind, owner.PlayerId, slotId, cardId, amount, isPassive));
        }

        public static IReadOnlyList<RunDeckMutation> MutationsOf(Controller owner) =>
            owner.Game.RunDeckMutations?.Where(edit => edit.PlayerId == owner.PlayerId).ToArray()
            ?? Array.Empty<RunDeckMutation>();

        internal static void Add(Controller owner, Card card)
        {
            if (HasSlots(owner))
            {
                AddSlot(owner, card);
                return;
            }
            var byPlayer = Additions.GetOrCreateValue(owner.Game);
            if (!byPlayer.TryGetValue(owner.PlayerId, out var cards)) byPlayer[owner.PlayerId] = cards = new List<string>();
            cards.Add(card.Id);
        }

        public static IReadOnlyList<string> Of(Controller owner) =>
            HasSlots(owner) ? EditsOf(owner).Where(edit => edit.Kind == EditKind.AddCard).Select(edit => edit.Card.Id).ToArray() :
            Additions.TryGetValue(owner.Game, out var byPlayer) && byPlayer.TryGetValue(owner.PlayerId, out var cards)
                ? cards.ToArray() : new string[0];

        internal static void RemovePassive(Controller owner, string cardId)
        {
            if (owner == null || string.IsNullOrEmpty(cardId)) return;
            var byPlayer = PassiveRemovals.GetOrCreateValue(owner.Game);
            if (!byPlayer.TryGetValue(owner.PlayerId, out var cards)) byPlayer[owner.PlayerId] = cards = new List<string>();
            cards.Add(cardId);
        }

        public static IReadOnlyList<string> RemovedPassives(Controller owner) =>
            PassiveRemovals.TryGetValue(owner.Game, out var byPlayer) && byPlayer.TryGetValue(owner.PlayerId, out var cards)
                ? cards.ToArray() : new string[0];

        internal static Dictionary<int, List<string>> SnapshotAdditions(Game game) => Snapshot(game, Additions);
        internal static Dictionary<int, List<string>> SnapshotRemovals(Game game) => Snapshot(game, PassiveRemovals);

        private static Dictionary<int, List<string>> Snapshot(Game game, ConditionalWeakTable<Game, Dictionary<int, List<string>>> journal)
        {
            if (!journal.TryGetValue(game, out var byPlayer) || byPlayer.Count == 0) return null;
            var copy = new Dictionary<int, List<string>>(byPlayer.Count);
            foreach (var pair in byPlayer) copy[pair.Key] = new List<string>(pair.Value);
            return copy;
        }

        internal static void RestoreAdditions(Game game, Dictionary<int, List<string>> saved) => Restore(game, Additions, saved);
        internal static void RestoreRemovals(Game game, Dictionary<int, List<string>> saved) => Restore(game, PassiveRemovals, saved);

        private static void Restore(Game game, ConditionalWeakTable<Game, Dictionary<int, List<string>>> journal,
            Dictionary<int, List<string>> saved)
        {
            journal.Remove(game);
            if (saved == null || saved.Count == 0) return;
            var copy = new Dictionary<int, List<string>>(saved.Count);
            foreach (var pair in saved) copy[pair.Key] = new List<string>(pair.Value);
            journal.Add(game, copy);
        }
    }
}
