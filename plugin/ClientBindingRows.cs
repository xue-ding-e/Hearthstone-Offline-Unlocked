using System;
using System.IO;
using System.Linq;

// The offline metadata check and in-game reflection check read the same release contract.
internal static partial class ClientBindings
{
    internal static string[] ReadRows(Stream stream)
    {
        if (stream == null) throw new InvalidOperationException("This SoloStone build is missing its client binding list.");
        using (var reader = new StreamReader(stream))
        {
            // '\r' too: a checkout with Windows line endings embeds the list with CRLF, and no row may keep the '\r'.
            var rows = reader.ReadToEnd().Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries).Where(line => line[0] != '#').ToArray();
            if (rows.Length == 0) throw new InvalidOperationException("This SoloStone build has an empty client binding list.");
            return rows;
        }
    }

    internal static string[] Alternatives(string row) => row.Split(new[] { " | " }, StringSplitOptions.None);

    internal static bool ValidAlternatives(string[][] alternatives) =>
        alternatives.All(p => p.Length == 5 && p[0].Length == 1 && "ATMCFPE".Contains(p[0]))
        && (alternatives.Length == 1 || alternatives.Length == 2 && alternatives.All(p =>
            (p[0] == "M" || p[0] == "C") && p[1] != "*" && p[1].Length > 0
            && p[2].Length > 0 && p[3].Length > 0 && p[4].IndexOf('(') > 0 && p[4].EndsWith(")", StringComparison.Ordinal)));
}
