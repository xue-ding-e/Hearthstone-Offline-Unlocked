using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;

namespace SabberStoneCore.Loader
{
    internal static class PinnedClassicCatalog
    {
        private const string SourceBuild = "254477";
        private const string CacheFile = "overlay-" + SourceBuild + ".xml";
        // Gameplay rows from HearthSim's 254477 CardDefs.xml, after the normalizations below.
        // Names come from the client locale and do not affect gameplay or the fingerprint.
        private const string GameplaySha256 = "da3324b2c948b5439a58c110496eb9329069ac0f8d9ace5eefac513afc856e3b";

        internal static string Install(string cacheFolder, Func<string, int, bool> installed, Func<XDocument> readInstalled)
        {
            string path = Path.Combine(cacheFolder, CacheFile);
            var cached = ReadLocalOverlay(path);
            if (cached != null)
            {
                InstalledClassicDefinitions.CheckInstalledIds(cached, installed);
                ClassicMatchCatalog.SetInstalledCatalog(cached);
                return "reused local overlay";
            }

            var pinned = RequirePin(readInstalled());
            var overlay = ClassicFactsOverlay.Create(pinned);
            var catalog = ClassicFactsOverlay.Expand(overlay.Root);
            InstalledClassicDefinitions.CheckInstalledIds(catalog, installed);
            ClassicMatchCatalog.SetInstalledCatalog(catalog);
            return SaveLocalOverlay(path, overlay) ? "generated local overlay" : "verified in memory (local cache unavailable)";
        }

        private static XDocument ReadLocalOverlay(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                var root = XDocument.Load(path).Root;
                return root?.Name == "ClassicCatalog" && (string)root.Attribute("schema") == "3"
                    ? RequirePin(ClassicFactsOverlay.Expand(root)) : null;
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is XmlException ||
                error is InvalidDataException || error is ArgumentException || error is FormatException || error is OverflowException)
            { return null; }
        }

        private static bool SaveLocalOverlay(string path, XDocument overlay)
        {
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                overlay.Save(temp, SaveOptions.DisableFormatting);
                if (File.Exists(path)) File.Replace(temp, path, null); else File.Move(temp, path);
                return true;
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException) { return false; }
            finally
            {
                try { File.Delete(temp); }
                catch (Exception error) when (error is IOException || error is UnauthorizedAccessException) { }
            }
        }

        internal static XDocument RequirePin(XDocument source)
        {
            var signature = new StringBuilder();
            var rows = source.Root.Elements("Entity").Select(CardLoader.ParseEntity)
                .OrderBy(row => row.Id, StringComparer.Ordinal);
            var result = new XDocument(new XElement("ClassicCatalog", new XAttribute("schema", 2),
                rows.Select(row => Normalize(row, signature))));
            using (var sha = SHA256.Create())
            {
                var digest = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(signature.ToString()))).Replace("-", "");
                if (!digest.Equals(GameplaySha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("The Classic rules do not match HearthSim build " + SourceBuild + ".");
            }
            return result;
        }

        private static XElement Normalize(CardFacts.Entity row, StringBuilder signature)
        {
            var tags = NumericTags(row.Tags);
            var refs = NumericTags(row.ReferencedTags);
            // CARD_TAG can expose Overload as a presence flag. The historical Forked Lightning amount is two.
            if (tags.TryGetValue(GameTag.OVERLOAD, out int overload) && overload == 1)
                tags[GameTag.OVERLOAD] = row.Id == "VAN_EX1_251" ? 2 : ClassicFactsOverlay.BaseOverload(row.Id);
            if (row.Id == "VAN_EX1_045" || row.Id == "VAN_EX1_298")
                tags.TryAdd(GameTag.CANT_ATTACK, 1);
            // The installed cat form exposes Charge as a referenced tag. CardDefs puts it on the form itself.
            if (row.Id == "VAN_EX1_165a" && !tags.ContainsKey(GameTag.CHARGE) && refs.TryGetValue(GameTag.CHARGE, out int charge))
            {
                tags.Add(GameTag.CHARGE, charge);
                refs.Remove(GameTag.CHARGE);
            }

            string rules = ((string)row.Tags.FirstOrDefault(tag => tag.GameTag == GameTag.CARDTEXT).TagValue ?? "").TrimEnd();
            string name = (string)row.Tags.FirstOrDefault(tag => tag.GameTag == GameTag.CARDNAME).TagValue;
            signature.Append(row.Id).Append('\t').Append(row.AssetId.ToString(CultureInfo.InvariantCulture)).Append('\n');
            var result = new XElement("Entity", new XAttribute("CardID", row.Id), new XAttribute("ID", row.AssetId),
                WriteTags("Tag", 'T', tags, signature), WriteTags("ReferencedTag", 'R', refs, signature),
                name == null ? null : new XElement("Tag", new XAttribute("enumID", (int)GameTag.CARDNAME), new XAttribute("type", "String"), name),
                rules.Length == 0 ? null : new XElement("Tag", new XAttribute("enumID", (int)GameTag.CARDTEXT), new XAttribute("type", "String"), rules));
            signature.Append("X\t").Append(Convert.ToBase64String(Encoding.UTF8.GetBytes(rules))).Append('\n');
            return result;
        }

        private static Dictionary<GameTag, int> NumericTags(IEnumerable<Tag> tags) => tags
            .Where(tag => tag.TagValue.HasIntValue && (int)tag.TagValue != 0)
            .ToDictionary(tag => tag.GameTag, tag => (int)tag.TagValue);

        private static IEnumerable<XElement> WriteTags(string name, char prefix, Dictionary<GameTag, int> tags, StringBuilder signature)
        {
            foreach (var tag in tags.OrderBy(pair => pair.Key))
            {
                signature.Append(prefix).Append('\t').Append(((int)tag.Key).ToString(CultureInfo.InvariantCulture))
                    .Append('\t').Append(tag.Value.ToString(CultureInfo.InvariantCulture)).Append('\n');
                yield return new XElement(name, new XAttribute("enumID", (int)tag.Key), new XAttribute("value", tag.Value));
            }
        }
    }
}
