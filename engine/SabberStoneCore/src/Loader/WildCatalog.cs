using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using SabberStoneCore.Model;

namespace SabberStoneCore.Loader
{
    /// <summary>
    /// Versioned admitted-Wild catalog shared by Wild generation pools, deckbuilding legality, and Wild packs.
    /// Lives in SabberStoneCore.Loader so it never enters SnapshotSchema's namespace-discovered type table.
    /// </summary>
    public static class WildCatalog
    {
        public sealed class Wave
        {
            public int PoolVersion { get; }
            public string Label { get; }
            public IReadOnlyList<string> CardIds { get; }
            internal Wave(int poolVersion, string label, string[] cardIds)
            {
                PoolVersion = poolVersion;
                Label = label;
                CardIds = Array.AsReadOnly(cardIds);
            }
        }

        private sealed class CatalogData
        {
            public int CurrentPoolVersion;
            public int BoosterId;
            public string Digest;
            public IReadOnlyList<Wave> Waves;
            public IReadOnlyList<string> AdmittedIds;
            public HashSet<string> AdmittedSet;
            public Dictionary<int, IReadOnlyList<string>> CumulativeByVersion;
        }

        private static readonly Lazy<CatalogData> Data = new Lazy<CatalogData>(Load);
        private static readonly ConditionalWeakTable<OfflinePoolManifest, IReadOnlyList<OfflinePoolPolicy.Member>> PerManifest =
            new ConditionalWeakTable<OfflinePoolManifest, IReadOnlyList<OfflinePoolPolicy.Member>>();

        public static int CurrentPoolVersion => Data.Value.CurrentPoolVersion;
        public static int BoosterId => Data.Value.BoosterId;
        public static string CatalogDigest => Data.Value.Digest;
        public static IReadOnlyList<Wave> Waves => Data.Value.Waves;
        public static IReadOnlyList<string> AdmittedIds => Data.Value.AdmittedIds;
        public static bool IsAdmitted(string cardId) => cardId != null && Data.Value.AdmittedSet.Contains(cardId);

        public static IReadOnlyList<string> IdsAtVersion(int poolVersion)
        {
            if (Data.Value.CumulativeByVersion.TryGetValue(poolVersion, out var ids)) return ids;
            throw new ArgumentOutOfRangeException(nameof(poolVersion), "Unknown Wild pool version: " + poolVersion);
        }

        internal static IReadOnlyList<OfflinePoolPolicy.Member> PoolMembers(OfflinePoolManifest manifest)
        {
            if (manifest == null) throw new ArgumentNullException(nameof(manifest));
            return PerManifest.GetValue(manifest, BuildPoolMembers);
        }

        private static IReadOnlyList<OfflinePoolPolicy.Member> BuildPoolMembers(OfflinePoolManifest manifest)
        {
            var standard = new HashSet<string>(manifest.Standard.Select(m => m.CardId), StringComparer.Ordinal);
            var members = new List<OfflinePoolPolicy.Member>();
            foreach (string id in Data.Value.AdmittedIds)
            {
                if (standard.Contains(id)) continue;
                var card = Cards.FromId(id);
                if (card == null || !card.Collectible || !card.Implemented) continue;
                if (OfflinePoolPolicy.Load().IsUnreleasedMetaSet((int)card.Set)) continue;
                members.Add(new OfflinePoolPolicy.Member(card, "Wild"));
            }
            return Array.AsReadOnly(members.OrderBy(m => m.DbfId).ToArray());
        }

        private static CatalogData Load()
        {
            byte[] bytes;
            using (var stream = typeof(WildCatalog).Assembly.GetManifestResourceStream("SabberStoneCore.Resources.WildEligibilityV1.json")
                ?? throw new InvalidDataException("Missing embedded Wild eligibility catalog."))
            using (var ms = new MemoryStream())
            {
                stream.CopyTo(ms);
                bytes = ms.ToArray();
            }
            string json = Encoding.UTF8.GetString(bytes);
            int schema = ReadInt(json, "schemaVersion");
            if (schema != 1) throw new InvalidDataException("Unsupported Wild eligibility schemaVersion: " + schema);
            int currentVersion = ReadInt(json, "currentPoolVersion");
            int boosterId = ReadInt(json, "boosterId");
            if (currentVersion < 1 || boosterId < 1) throw new InvalidDataException("Invalid Wild eligibility header.");

            var waves = new List<Wave>();
            int wavesStart = json.IndexOf("\"waves\"", StringComparison.Ordinal);
            if (wavesStart < 0) throw new InvalidDataException("Wild eligibility catalog missing waves.");
            var waveObjRegex = new Regex(@"\{[^{}]*\}", RegexOptions.Singleline);
            var cardRegex = new Regex(@"""([^""]+)""");
            foreach (Match m in waveObjRegex.Matches(json, wavesStart))
            {
                string block = m.Value;
                var vMatch = Regex.Match(block, @"""poolVersion""\s*:\s*(\d+)");
                var lMatch = Regex.Match(block, @"""label""\s*:\s*""([^""]+)""");
                var cMatch = Regex.Match(block, @"""cards""\s*:\s*\[([^\]]*)\]", RegexOptions.Singleline);
                if (!vMatch.Success || !lMatch.Success || !cMatch.Success)
                    throw new InvalidDataException("Malformed Wild eligibility wave entry.");
                int version = int.Parse(vMatch.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
                string label = lMatch.Groups[1].Value;
                var cards = cardRegex.Matches(cMatch.Groups[1].Value).Cast<Match>().Select(c => c.Groups[1].Value).ToArray();
                if (cards.Distinct(StringComparer.Ordinal).Count() != cards.Length)
                    throw new InvalidDataException("Duplicate card ID in Wild wave " + version);
                waves.Add(new Wave(version, label, cards));
            }
            if (waves.Count == 0) throw new InvalidDataException("Wild eligibility catalog has no waves.");
            waves.Sort((a, b) => a.PoolVersion.CompareTo(b.PoolVersion));
            if (waves[waves.Count - 1].PoolVersion != currentVersion)
                throw new InvalidDataException("Wild eligibility currentPoolVersion does not match latest wave.");

            var cumulative = new Dictionary<int, IReadOnlyList<string>>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            int expected = 1;
            foreach (var wave in waves)
            {
                if (wave.PoolVersion != expected++)
                    throw new InvalidDataException("Wild eligibility wave versions must be contiguous from 1.");
                foreach (string id in wave.CardIds)
                {
                    if (!seen.Add(id)) throw new InvalidDataException("Card repeated across Wild waves: " + id);
                }
                cumulative[wave.PoolVersion] = Array.AsReadOnly(seen.OrderBy(id => id, StringComparer.Ordinal).ToArray());
            }

            string digest;
            using (var sha = SHA256.Create())
                digest = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();

            var latest = cumulative[currentVersion];
            return new CatalogData
            {
                CurrentPoolVersion = currentVersion,
                BoosterId = boosterId,
                Digest = digest,
                Waves = Array.AsReadOnly(waves.ToArray()),
                AdmittedIds = latest,
                AdmittedSet = new HashSet<string>(latest, StringComparer.Ordinal),
                CumulativeByVersion = cumulative
            };
        }

        private static int ReadInt(string json, string field)
        {
            var m = Regex.Match(json, @"""" + Regex.Escape(field) + @"""\s*:\s*(\d+)");
            if (!m.Success) throw new InvalidDataException("Missing Wild eligibility field: " + field);
            return int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
