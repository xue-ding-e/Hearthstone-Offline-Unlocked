using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model.Entities;

namespace SabberStoneCore.Model
{
    /// <summary>
    /// The card groups retail never deals at random (#481; the wiki's ban pools). Random generation ("random minion",
    /// "random spell"), Discover pools, Arena-style drafts and Dungeon Run loot buckets offer none of them without a
    /// reason. Always-banned groups (quests and questlines, Fabled bundles, Old Gods, Titans, three-rune Death Knight
    /// cards, the hard-coded wiki ids) never roll: a quest needs its deck slot, Fabled cards come as bundles, Old Gods
    /// and Titans are encounter cards, and three-rune cards are never generated (retail 26.0.4). Conditionally-banned
    /// groups (Herald, Imbue, C'Thun, Galakrond and Invoke) lean on a deck built around them: they roll only for a
    /// controller whose starting deck holds a card of the same group. Sidequests are NOT banned (they need no deck
    /// slot). A pool that names its picks by card id still gets any card, and so does a filter whose keyword is the
    /// group's own marker tag. Draft and loot pools exclude every group unconditionally (<see cref="DraftExcluded"/>):
    /// the deck is being built, not around them.
    /// </summary>
    public static class GenerationBans
    {
        internal const GameTag GalakrondHeroCard = (GameTag)1365;
        internal const GameTag Questline = (GameTag)1725;
        internal const GameTag Invoke = (GameTag)3623;
        internal const GameTag HeraldGroup = (GameTag)4538;
        internal const GameTag OldGod = (GameTag)4754;
        // Retail's Titan marker (tag 2772; no named enum entry in this engine).
        internal const GameTag Titan = (GameTag)2772;
        // Tag 2247 marks a Colossal body. Generation pools keep the destination rule (OfflineCardPools.Candidates,
        // MatchRandomPool): a Colossal may be added to a hand or deck, never summoned or transformed at random.
        // Standalone Colossals bring their own appendages when played, so drafts and loot buckets allow them unless
        // they also belong to a banned group (such as Herald).
        internal const GameTag Colossal = (GameTag)2247;

        /// <summary>The conditionally-banned groups. A controller whose starting deck holds a card of a group
        /// unlocks that group's cards for their own random generation and Discovers.</summary>
        [Flags]
        public enum Groups { None = 0, Herald = 1 << 0, Imbue = 1 << 1, Cthun = 1 << 2, Galakrond = 1 << 3,
            /// <summary>Every conditional group unlocked: for reachability analyses that must over-approximate what
            /// declared pools can admit (opening capture, payload tracking), never for an actual card offer.</summary>
            All = Herald | Imbue | Cthun | Galakrond }

        // Wiki ban pool 2. Kronx Dragonhoof (55907) and Dragon Soul, Shattered (123345) are in the current facts.
        private static readonly HashSet<int> HardCodedDbfIds = new HashSet<int> { 90606, 61503, 103354, 55907, 102983, 123345 };
        // Direct C'Thun printings (OG_279=38856, OG_280=38857, BE_013=132339) whose own text may not name "C'Thun".
        private static readonly HashSet<int> CthunDbfIds = new HashSet<int> { 38856, 38857, 132339 };

        /// <summary>Banned for every controller, starting deck or not: quests and questlines (never sidequests),
        /// Fabled cards and companions, Old Gods, Titans, three-rune Death Knight cards and the hard-coded wiki ids.</summary>
        public static bool AlwaysBanned(Card card)
        {
            if (card == null) return false;
            // The engine also uses IsQuest to run Storm the Gates, which is printed as a Sidequest.
            // Stormwind Questlines carry tag 1725 without QUEST (462).
            return card[GameTag.QUEST] > 0 || AlwaysBannedExceptQuest(card);
        }

        /// <summary>May a true Quest lead an explicitly curated Arena package? All other bans still apply.</summary>
        public static bool CuratedQuestAllowed(Card card) =>
            card != null && card[GameTag.QUEST] > 0 && !AlwaysBannedExceptQuest(card) && Group(card) == Groups.None;

        private static bool AlwaysBannedExceptQuest(Card card)
        {
            if (card[Questline] > 0) return true;
            if (card[OldGod] > 0 || card[Titan] > 0) return true;
            if (FabledRules.IsFabled(card.Id) || FabledRules.IsCompanion(card.Id)) return true;
            if (card[GameTag.COST_BLOOD] + card[GameTag.COST_FROST] + card[GameTag.COST_UNHOLY] >= 3) return true;
            return HardCodedDbfIds.Contains(card.AssetId);
        }

        /// <summary>The conditional groups this card belongs to, including any it unlocks while always banned itself.</summary>
        public static Groups Group(Card card)
        {
            if (card == null) return Groups.None;
            Groups groups = Groups.None;
            if (card[HeraldRules.Keyword] > 0 || card[HeraldGroup] > 0
                || (card.RefTags.TryGetValue(HeraldRules.Keyword, out int heraldRef) && heraldRef > 0)) groups |= Groups.Herald;
            if (ImbueRules.IsConsumer(card)) groups |= Groups.Imbue;
            if (NamesCthun(card)) groups |= Groups.Cthun;
            if (card[GalakrondHeroCard] > 0 || card[Invoke] > 0) groups |= Groups.Galakrond;
            return groups;
        }

        /// <summary>May random generation or a Discover offer this card? Always-banned groups never pass; conditional
        /// groups pass once unlocked (the acting controller's starting deck holds a card of the group).</summary>
        public static bool Banned(Card card, Groups unlocked = Groups.None) =>
            AlwaysBanned(card) || (Group(card) & ~unlocked) != 0;

        /// <summary>The groups the controller's starting deck unlocks; null or an empty deck unlocks nothing.</summary>
        public static Groups Unlocked(Controller controller) =>
            controller == null ? Groups.None : controller.GenerationUnlocksOverride ?? Unlocked(controller.DeckCards);

        /// <summary>The starting deck as dealt at setup (Game fills DeckCards from the config and the setup fill; mid-game
        /// deck additions never touch it), so the unlocked groups stay fixed for the whole match.</summary>
        public static Groups Unlocked(IEnumerable<Card> startingDeck)
        {
            Groups unlocked = Groups.None;
            if (startingDeck != null)
                foreach (var card in startingDeck) unlocked |= Group(card);
            return unlocked;
        }

        public static bool IsColossal(Card card) => card != null && card[Colossal] > 0;

        /// <summary>Draft and loot buckets (Arena, Dungeon Run class pools) exclude every banned group outright:
        /// a drafted deck is not built around quests, Fabled bundles, Old Gods, Titans, three-rune cards, or the
        /// conditional groups' mechanics. Standalone Colossal minions stay draftable.</summary>
        public static bool DraftExcluded(Card card) => Banned(card);

        // Fabled cards come as bundles (FabledRules holds the canonical map); the 2936 tag marks deck-conditioned
        // legendaries in general, not only Fabled ones.

        // C'Thun and its followers (no single tag spans the printings): explicit C'Thun DBF ids or printed text
        // referencing C'Thun (never plain card names, so unrelated spells like Mask of C'Thun stay free).
        private static bool NamesCthun(Card card) =>
            card != null && (CthunDbfIds.Contains(card.AssetId)
                || (card.Text != null && card.Text.IndexOf("C'Thun", StringComparison.Ordinal) >= 0));

        /// <summary>May this filter or union branch pick this member? An id list or the group's keyword explicitly
        /// asks for its cards. An unlocked group needs no explicit request.</summary>
        internal static bool Allowed(OfflinePoolFilter filter, OfflinePoolPolicy.Member member, Groups unlocked)
        {
            if (filter.CardIds?.Contains(member.CardId) == true) return true;
            var card = Cards.FromId(member.CardId);
            if (AlwaysBanned(card) || MemberAlwaysBanned(member))
                return filter.Keyword.HasValue && filter.Keyword == AlwaysMarker(card, member);
            return ((Group(card) | MemberGroups(member)) & ~(unlocked | KeywordGroup(filter.Keyword))) == Groups.None;
        }

        internal static bool Banned(Card card, OfflinePoolPolicy.Member member, Groups unlocked) =>
            AlwaysBanned(card) || MemberAlwaysBanned(member) || ((Group(card) | MemberGroups(member)) & ~unlocked) != 0;

        private static bool MemberAlwaysBanned(OfflinePoolPolicy.Member member) =>
            member.Tags.TryGetValue((int)GameTag.QUEST, out int quest) && quest > 0 ||
            member.Tags.TryGetValue((int)Questline, out int questline) && questline > 0 ||
            member.Tags.TryGetValue((int)OldGod, out int oldGod) && oldGod > 0 ||
            member.Tags.TryGetValue((int)Titan, out int titan) && titan > 0;

        private static Groups MemberGroups(OfflinePoolPolicy.Member member)
        {
            Groups groups = Groups.None;
            if (member.Tags.TryGetValue((int)HeraldRules.Keyword, out int herald) && herald > 0 ||
                member.Tags.TryGetValue((int)HeraldGroup, out int heraldBody) && heraldBody > 0) groups |= Groups.Herald;
            if (member.Tags.TryGetValue((int)GameTag.IMBUE, out int imbue) && imbue > 0) groups |= Groups.Imbue;
            if (member.Tags.TryGetValue((int)GalakrondHeroCard, out int galakrond) && galakrond > 0 ||
                member.Tags.TryGetValue((int)Invoke, out int invoke) && invoke > 0) groups |= Groups.Galakrond;
            return groups;
        }

        private static GameTag? AlwaysMarker(Card card, OfflinePoolPolicy.Member member)
        {
            if (card != null && card[GameTag.QUEST] > 0 || member.Tags.TryGetValue((int)GameTag.QUEST, out int quest) && quest > 0)
                return GameTag.QUEST;
            if (card != null && card[Questline] > 0 || member.Tags.TryGetValue((int)Questline, out int questline) && questline > 0)
                return Questline;
            if (card != null && card[OldGod] > 0 || member.Tags.TryGetValue((int)OldGod, out int oldGod) && oldGod > 0)
                return OldGod;
            if (card != null && card[Titan] > 0 || member.Tags.TryGetValue((int)Titan, out int titan) && titan > 0)
                return Titan;
            return null;
        }

        private static Groups KeywordGroup(GameTag? keyword)
        {
            switch (keyword)
            {
                case HeraldRules.Keyword:
                case HeraldGroup: return Groups.Herald;
                case GameTag.IMBUE: return Groups.Imbue;
                case GalakrondHeroCard:
                case Invoke: return Groups.Galakrond;
                default: return Groups.None;
            }
        }
    }
}
