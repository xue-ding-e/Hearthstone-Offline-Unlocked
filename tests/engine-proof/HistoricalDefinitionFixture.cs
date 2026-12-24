using System.Globalization;
using System.Security.Cryptography;
using System.Xml.Linq;

// The test fixtures are ordered wire records captured from the old engine. Pack the
// stored values without consulting the current schema, catalogue, or callback registry.
internal static class HistoricalDefinitionFixture
{
    private enum Kind : byte
    {
        Null = 0, Scalar = 1, Reference = 2, Object = 3, Collection = 4,
        Callback = 5, Card = 6, Task = 7
    }

    internal static string Read(Stream fixture, string cardId, string expectedHash)
    {
        XElement definition = XElement.Load(fixture);
        if (definition.Name != "definition" || Attribute(definition, "card") != cardId
            || Attribute(definition, "version") != "5")
            throw new InvalidDataException("Expected historical v5 definition for " + cardId);

        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer);
        writer.Write((byte)255);
        writer.Write((byte)255);
        writer.Write((byte)5);
        WriteRecord(writer, definition.Elements().Single());

        byte[] bytes = buffer.ToArray();
        if (!Convert.ToHexString(SHA256.HashData(bytes)).Equals(expectedHash, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Historical definition checksum mismatch for " + cardId);
        return Convert.ToBase64String(bytes);
    }

    private static void WriteRecord(BinaryWriter writer, XElement record)
    {
        var kind = Enum.Parse<Kind>(record.Name.LocalName, ignoreCase: true);
        writer.Write((byte)kind);
        switch (kind)
        {
            case Kind.Null:
                return;
            case Kind.Reference:
                writer.Write(int.Parse(Attribute(record, "ref"), CultureInfo.InvariantCulture));
                return;
            case Kind.Card:
                writer.Write(Attribute(record, "id"));
                return;
            case Kind.Callback:
                writer.Write(record.Elements().Count());
                foreach (XElement invocation in record.Elements("invoke"))
                {
                    writer.Write(Attribute(invocation, "key"));
                    WriteRecord(writer, invocation.Elements().Single());
                }
                return;
            case Kind.Task:
                writer.Write(Attribute(record, "key"));
                break;
            default:
                string[] types = Attribute(record, "type").Split(' ');
                foreach (string type in types)
                    writer.Write(int.Parse(type.AsSpan(type.IndexOf(':') + 1), CultureInfo.InvariantCulture));
                if (kind == Kind.Scalar)
                {
                    string value = Attribute(record, "value");
                    switch (types[0].Split(':')[0])
                    {
                        case "String": writer.Write(value); break;
                        case "Boolean": writer.Write(bool.Parse(value)); break;
                        default: writer.Write(long.Parse(value, CultureInfo.InvariantCulture)); break;
                    }
                    return;
                }
                break;
        }

        if (kind == Kind.Collection)
            writer.Write(record.Elements().Count());
        foreach (XElement child in record.Elements())
            WriteRecord(writer, child);
    }

    private static string Attribute(XElement element, string name) =>
        (string)element.Attribute(name) ?? throw new InvalidDataException("Missing " + name + " on " + element.Name);
}
