using SabberStoneCore.Identity;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model.Entities;

namespace SabberStoneCore.Model
{
    public static class OfflineCardPools
    {
        private static readonly CardClass[] PlayableClasses = PoolRequirement.PlayableClasses.Select(PoolRequirement.HeroClass).ToArray();
        private static readonly int PlayableClassMask = PlayableClasses.Aggregate(0, (mask, c) => mask | 1 << ((int)c - 1));
        // The key carries both the pool format (a Wild match adds the Wild extras to Standard and Wild scopes) and the
        // unlocked conditional ban groups, so a Wild pick and a Standard pick of one filter never share a cache entry.
        private static readonly ConcurrentDictionary<(string, Config.GenerationFormat, CardClass, OfflinePoolFilter, int, PoolDestination, bool, int, GenerationBans.Groups, bool), IReadOnlyList<Card>> Cache =
            new ConcurrentDictionary<(string, Config.GenerationFormat, CardClass, OfflinePoolFilter, int, PoolDestination, bool, int, GenerationBans.Groups, bool), IReadOnlyList<Card>>();

        public static int PrintedClassMask(Card source)
        {
            if (source == null || source.Class == CardClass.NEUTRAL && source[GameTag.MULTIPLE_CLASSES] == 0 && source.MultiClassGroup == 0)
                return 0;
            int mask = 0;
            foreach (var c in PlayableClasses)
                if (CardClassRules.IsAllowedInDeck(source, c)) mask |= 1 << ((int)c - 1);
            return mask;
        }

        // The unlocked conditional groups come from the acting controller's starting deck (GenerationBans.Unlocked);
        // callers without a controller keep the default: no conditional group unlocked.
        public static IReadOnlyList<Card> Candidates(OfflinePoolManifest manifest, CardClass heroClass,
            OfflinePoolFilter filter, int sourceDbfId, PoolDestination destination = PoolDestination.Hand, int? sourceClassMask = null,
            GenerationBans.Groups unlocked = GenerationBans.Groups.None) =>
            Candidates(manifest, Config.GenerationFormat.Standard, heroClass, filter, sourceDbfId, destination, true, sourceClassMask, unlocked);

        private static IReadOnlyList<Card> Candidates(OfflinePoolManifest manifest, Config.GenerationFormat poolFormat, CardClass heroClass,
            OfflinePoolFilter filter, int sourceDbfId, PoolDestination destination, bool allowDiscoverFallback,
            int? sourceClassMask, GenerationBans.Groups unlocked)
        {
            if (manifest == null) throw new ArgumentNullException(nameof(manifest));
            if (!Enum.IsDefined(typeof(PoolDestination), destination)) throw new ArgumentOutOfRangeException(nameof(destination));
            // Runtime definitions may keep another card's class under a neutral generated-token ID.
            int classes = allowDiscoverFallback && filter.DiscoverFallback && filter.ClassMode == PoolClassMode.ControllerAndNeutral
                ? (sourceClassMask ?? PrintedClassMask(Cards.FromAssetId(sourceDbfId))) & PlayableClassMask : 0;
            bool original = manifest.OriginalGeneration;
            return Cache.GetOrAdd((manifest.Hash, poolFormat, heroClass, filter, sourceDbfId, destination,
                allowDiscoverFallback, classes, unlocked, original), _ => {
                int sourceIdentity = Cards.FromAssetId(sourceDbfId)?.Identity ?? sourceDbfId;
                IEnumerable<OfflinePoolPolicy.Member> scopeMembers;
                if (filter.Scope == PoolScope.Wild)
                {
                    var combined = manifest.Standard.Concat(manifest.Past);
                    if (poolFormat == Config.GenerationFormat.Wild)
                        combined = combined.Concat(RandomPools.MatchRandomPool.WildExtra(manifest));
                    scopeMembers = combined.GroupBy(m => m.DbfId).Select(g => g.First()).OrderBy(m => m.DbfId);
                }
                else if (filter.Scope == PoolScope.Standard)
                {
                    scopeMembers = poolFormat == Config.GenerationFormat.Wild
                        ? manifest.Standard.Concat(RandomPools.MatchRandomPool.WildExtra(manifest)).OrderBy(m => m.DbfId)
                        : (IEnumerable<OfflinePoolPolicy.Member>)manifest.Standard;
                }
                else
                {
                    scopeMembers = manifest.Past;
                }
                var eligible = scopeMembers
                // The source's reprints are the source too (#225).
                .Where(m => !IsSource(m.DbfId, sourceDbfId, sourceIdentity) &&
                    // Colossal bodies may be generated off-board, never selected for a direct summon/transform.
                    // Tag 2247 marks a Colossal body; a Herald Colossal is conditionally banned with every other Herald card.
                    (!m.Tags.TryGetValue(2247, out int colossal) || colossal <= 0 ||
                        (destination == PoolDestination.Hand || destination == PoolDestination.Deck) &&
                        (!original || !m.Tags.TryGetValue(4538, out int herald) || herald <= 0))).ToArray();
                // Before #525 an otherwise matching pool member needed no generation-ban group unlock.
                var selected = eligible.Where(m => Matches(m, heroClass, filter, unlocked, admitted: original)).ToArray();
                if (selected.Length == 0 && allowDiscoverFallback && filter.DiscoverFallback &&
                    filter.ClassMode == PoolClassMode.ControllerAndNeutral)
                {
                    // Unpinned empty-pool fallback; never fill a nonempty hero pool with source-class cards.
                    selected = eligible.Where(m => PlayableClasses.Any(c => (classes & 1 << ((int)c - 1)) != 0 && Matches(m, c, filter, unlocked, admitted: original))).ToArray();
                }
                return Array.AsReadOnly(selected.Select(OfflinePoolManifest.Definition).ToArray());
            });
        }

        private static OfflinePoolManifest Manifest(Game game)
        {
            if (game == null) throw new ArgumentNullException(nameof(game));
            if (game.LegacyPoolReplay) throw new InvalidOperationException("Offline pools are unavailable in schema-2 legacy replay mode.");
            return game.OfflinePools ?? throw new InvalidOperationException("Offline pools require StartGame.");
        }

        private static bool IsSource(int dbfId, int sourceDbfId, int sourceIdentity) =>
            dbfId == sourceDbfId || sourceDbfId != 0 && Cards.FromAssetId(dbfId)?.Identity == sourceIdentity;

        // The acting controller unlocks their starting deck's conditional ban groups for the pool (#481); omitted means none.
        public static IReadOnlyList<Card> Candidates(Game game, CardClass heroClass,
            OfflinePoolFilter filter, int sourceDbfId, PoolDestination destination = PoolDestination.Hand, int? sourceClassMask = null,
            Controller controller = null) =>
            Candidates(Manifest(game), game.PoolFormat, heroClass, filter, sourceDbfId, destination, true, sourceClassMask, GenerationBans.Unlocked(controller));

        public static Card[] SampleDistinct(Game game, OfflinePoolFilter filter, CardClass heroClass, int sourceDbfId,
            PoolDestination destination = PoolDestination.Hand, int? sourceClassMask = null, Controller controller = null) =>
            SampleDistinct(Manifest(game), game.PoolFormat, game.Random, filter, heroClass, sourceDbfId, destination, sourceClassMask, GenerationBans.Unlocked(controller));

        public static Card Pick(Game game, OfflinePoolFilter filter, CardClass heroClass, int sourceDbfId,
            PoolDestination destination = PoolDestination.Hand, Controller controller = null) =>
            Pick(Manifest(game), game.PoolFormat, game.Random, filter, heroClass, sourceDbfId, destination, GenerationBans.Unlocked(controller));

        private static bool Matches(OfflinePoolPolicy.Member m, CardClass heroClass, OfflinePoolFilter f,
            GenerationBans.Groups unlocked, bool admitted = false)
        {
            string hero = ClassName(heroClass);
            bool classMatch = f.ClassMode == PoolClassMode.Any ||
                (f.ClassMode == PoolClassMode.ControllerAndNeutral && (m.Classes.Contains(hero) || m.Classes.Contains("NEUTRAL"))) ||
                (f.ClassMode == PoolClassMode.OtherClass && !m.Classes.Contains(hero) && !m.Classes.Contains("NEUTRAL")) ||
                (f.ClassMode == PoolClassMode.Exact && m.Classes.Contains(ClassName(f.ExactClass.Value)));
            bool matches = (!f.ExactAttack.HasValue || m.Attack == f.ExactAttack.Value) &&
                (!f.AttackParity.HasValue || m.Attack % 2 == f.AttackParity.Value) &&
                (!f.CostParity.HasValue || m.Cost % 2 == f.CostParity.Value) &&
                (f.CardIds == null || f.CardIds.Contains(m.CardId)) &&
                classMatch && (!f.Type.HasValue || m.Type == f.Type.Value.ToString()) &&
                (!f.MinCost.HasValue || m.Cost >= f.MinCost.Value) && (!f.MaxCost.HasValue || m.Cost <= f.MaxCost.Value) &&
                (!f.Race.HasValue || IsRace(m, f.Race.Value)) &&
                (!f.MultipleMinionTypes || m.Races.Count > 1 || m.Races.Contains("ALL")) &&
                (!f.SpellSchool.HasValue || School(m.SpellSchool) == f.SpellSchool.Value) &&
                (!f.Rarity.HasValue || m.Rarity == f.Rarity.Value.ToString()) &&
                (!f.Keyword.HasValue || HasKeyword(m, f.Keyword.Value));
            if (!matches) return false;
            // A union branch may bypass a generation ban only if the card matches that branch.
            admitted = admitted || GenerationBans.Allowed(f, m, unlocked);
            return f.AnyOf.Count == 0 ? admitted : f.AnyOf.Any(branch => Matches(m, heroClass, branch, unlocked, admitted));
        }

        private static bool HasKeyword(OfflinePoolPolicy.Member member, GameTag keyword)
        {
            if (member.Tags.TryGetValue((int)keyword, out int value) && value > 0) return true;
            if (keyword == GameTag.IMBUE) return ImbueRules.IsConsumer(Cards.FromId(member.CardId));
            return false;
        }

        // Native class 14 has no named value in the legacy engine enum.
        internal static string ClassName(CardClass value) => (int)value == 14 ? "DEMONHUNTER" : value.ToString();
        private static int School(string school)
        {
            switch (school)
            {
                case "NONE": return 0; case "ARCANE": return 1; case "FIRE": return 2;
                case "FROST": return 3; case "NATURE": return 4; case "HOLY": return 5;
                case "SHADOW": return 6; case "FEL": return 7;
                default: throw new InvalidOperationException("Unknown catalog spell school: " + school);
            }
        }
        private static bool IsRace(OfflinePoolPolicy.Member member, Race race)
        {
            // Same ALL/minion-type semantics as Card.IsRace, using pinned catalog metadata.
            if (race == Race.ALL) return member.Races.Contains("ALL");
            switch (race)
            {
                case Race.DRAENEI: case Race.UNDEAD: case Race.MURLOC: case Race.DEMON:
                case Race.MECHANICAL: case Race.ELEMENTAL: case Race.BEAST: case Race.TOTEM:
                case Race.PIRATE: case Race.DRAGON: case Race.QUILBOAR: case Race.NAGA:
                    return member.Races.Contains("ALL") || member.Races.Contains(race.ToString());
                default: return false;
            }
        }

        internal static Card[] SampleDistinct(OfflinePoolManifest manifest, Util.DeepCloneableRandom random,
            OfflinePoolFilter filter, CardClass heroClass, int sourceDbfId, PoolDestination destination = PoolDestination.Hand,
            int? sourceClassMask = null, GenerationBans.Groups unlocked = GenerationBans.Groups.None) =>
            SampleDistinct(manifest, Config.GenerationFormat.Standard, random, filter, heroClass, sourceDbfId, destination, sourceClassMask, unlocked);

        private static Card[] SampleDistinct(OfflinePoolManifest manifest, Config.GenerationFormat poolFormat, Util.DeepCloneableRandom random,
            OfflinePoolFilter filter, CardClass heroClass, int sourceDbfId, PoolDestination destination, int? sourceClassMask, GenerationBans.Groups unlocked)
        {
            if (random == null) throw new ArgumentNullException(nameof(random));
            var candidates = Candidates(manifest, poolFormat, heroClass, filter, sourceDbfId, destination, true, sourceClassMask, unlocked);
            // Two printings of one card are one choice (#225): a pick that repeats a chosen card is dropped and redrawn, so a pool
            // without reprints consumes exactly the draws it always did.
            if (candidates.Count <= 3) return CardIdentity.Distinct(candidates.ToArray());
            var indices = Enumerable.Range(0, candidates.Count).ToArray();
            var result = new Card[3];
            int live = indices.Length;
            for (int i = 0; i < result.Length; i++)
            {
                if (live - i <= 0) return result.Take(i).ToArray();
                // Existing Game.Random API: Next(bound) consumes exactly one primitive draw.
                int j = i + random.Next(live - i);
                int swap = indices[i]; indices[i] = indices[j]; indices[j] = swap;
                Card pick = candidates[indices[i]];
                bool repeated = false;
                for (int k = 0; k < i; k++) if (result[k].IsSameCardAs(pick)) { repeated = true; break; }
                if (repeated)
                {
                    live--;
                    int tail = indices[live]; indices[live] = indices[i]; indices[i] = tail;
                    i--;
                    continue;
                }
                result[i] = pick;
            }
            return result;
        }

        internal static Card Pick(OfflinePoolManifest manifest, Util.DeepCloneableRandom random,
            OfflinePoolFilter filter, CardClass heroClass, int sourceDbfId, PoolDestination destination = PoolDestination.Hand,
            GenerationBans.Groups unlocked = GenerationBans.Groups.None) =>
            Pick(manifest, Config.GenerationFormat.Standard, random, filter, heroClass, sourceDbfId, destination, unlocked);

        private static Card Pick(OfflinePoolManifest manifest, Config.GenerationFormat poolFormat, Util.DeepCloneableRandom random,
            OfflinePoolFilter filter, CardClass heroClass, int sourceDbfId, PoolDestination destination, GenerationBans.Groups unlocked)
        {
            if (random == null) throw new ArgumentNullException(nameof(random));
            var candidates = Candidates(manifest, poolFormat, heroClass, filter, sourceDbfId, destination, false, null, unlocked);
            return candidates.Count == 0 ? null : candidates[random.Next(candidates.Count)];
        }

        /// <summary>Pick with rejected cards left out first: the same pool and empty-pool fallback setting (off) as Pick, one Next(count) draw.</summary>
        internal static Card Pick(Game game, OfflinePoolFilter filter, CardClass heroClass, int sourceDbfId, PoolDestination destination, Func<Card, bool> exclude,
            Controller controller = null)
        {
            var candidates = Candidates(Manifest(game), game.PoolFormat, heroClass, filter, sourceDbfId, destination, false, null, GenerationBans.Unlocked(controller))
                .Where(card => !exclude(card)).ToArray();
            return candidates.Length == 0 ? null : candidates[game.Random.Next(candidates.Length)];
        }
    }
}
