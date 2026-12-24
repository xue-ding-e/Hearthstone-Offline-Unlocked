using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;

namespace SabberStoneCore.Loader
{
    internal static class ClassicFactsOverlay
    {
        private static readonly Lazy<Dictionary<string, CardFacts.Entity>> Definitions =
            new Lazy<Dictionary<string, CardFacts.Entity>>(() => CardFacts.Embedded.Cards.Concat(
                CardFacts.Embedded.Overlay.Cards.Where(row => !row.ScopedSnapshot).Select(row => row.Entity))
                .ToDictionary(row => row.Id, StringComparer.Ordinal));

        internal static XDocument Create(XDocument catalog)
        {
            return new XDocument(new XElement("ClassicCatalog", new XAttribute("schema", 3),
                new XAttribute("factsSha256", CardFacts.EmbeddedSha256.Value),
                catalog.Root.Elements("Entity").Select(row => {
                    string id = (string)row.Attribute("CardID");
                    if (!Definitions.Value.TryGetValue(id, out var definition))
                        Definitions.Value.TryGetValue(ClassicMatchCatalog.BaseId(id), out definition);
                    return new XElement("Entity", row.Attributes(), definition == null ? null : new XAttribute("base", definition.Id),
                        row.Elements().Select(field => CompactTag(field, definition)));
                })));
        }

        internal static int BaseOverload(string id)
        {
            if (!Definitions.Value.TryGetValue(ClassicMatchCatalog.BaseId(id), out var definition)) return 1;
            return Math.Max(1, (int)definition.Tags.FirstOrDefault(tag => tag.GameTag == GameTag.OVERLOAD).TagValue);
        }

        internal static XDocument Expand(XElement overlay)
        {
            if (!string.Equals((string)overlay.Attribute("factsSha256"), CardFacts.EmbeddedSha256.Value, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Classic facts overlay does not match the embedded card facts.");

            return new XDocument(new XElement("ClassicCatalog", new XAttribute("schema", 2),
                overlay.Elements("Entity").Select(ExpandRow)));
        }

        private static XElement ExpandRow(XElement row)
        {
            string id = (string)row.Attribute("CardID");
            string baseId = (string)row.Attribute("base");
            CardFacts.Entity definition = null;
            if (baseId != null && !Definitions.Value.TryGetValue(baseId, out definition))
                throw new InvalidDataException("Unknown base card for Classic facts overlay: " + id + " -> " + baseId);

            return new XElement("Entity", new XAttribute("CardID", id), new XAttribute("ID", (int)row.Attribute("ID")),
                row.Elements().Select(field => ExpandTag(field, definition, id)));
        }

        private static TagValue Inherited(XElement field, CardFacts.Entity definition, GameTag tagId)
        {
            var tags = field.Name == "Tag" ? definition?.Tags : definition?.ReferencedTags;
            return tags?.FirstOrDefault(tag => tag.GameTag == tagId).TagValue ?? default(TagValue);
        }

        private static XElement CompactTag(XElement field, CardFacts.Entity definition)
        {
            var inherited = Inherited(field, definition, (GameTag)(int)field.Attribute("enumID"));
            if (inherited.HasIntValue && (int?)field.Attribute("value") == (int)inherited ||
                inherited.HasStringValue && (string)field.Attribute("type") == "String" && field.Value == (string)inherited)
                return new XElement(field.Name, field.Attribute("enumID"));
            return field;
        }

        private static XElement ExpandTag(XElement field, CardFacts.Entity definition, string id)
        {
            if (field.Name != "Tag" && field.Name != "ReferencedTag")
                throw new InvalidDataException("Unexpected field in Classic facts overlay: " + field.Name);
            var tagId = (GameTag)(int)field.Attribute("enumID");
            if (field.Attribute("value") != null || field.Attribute("type") != null) return field;

            var inherited = Inherited(field, definition, tagId);
            if (inherited.HasIntValue)
                return new XElement(field.Name, new XAttribute("enumID", (int)tagId), new XAttribute("value", (int)inherited));
            if (inherited.HasStringValue)
                return new XElement(field.Name, new XAttribute("enumID", (int)tagId), new XAttribute("type", "String"), (string)inherited);
            throw new InvalidDataException("Missing inherited tag in Classic facts overlay: " + id + "/" + tagId);
        }
    }
}
