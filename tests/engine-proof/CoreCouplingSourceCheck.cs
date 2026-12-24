using System.Text.RegularExpressions;
using SabberStoneCore.Model;

internal static class CoreCouplingSourceCheck
{
    // Re-baselined on main after Classic mode, #396, #391, #395 (+3), and C'Thun ritual display OG_280 (+1) = 1392.
    // The Monster Hunt branch adds 48 existing run and Wild-card literals (1440).
    // +30: existing engine string literals now matched by Cards.All after #468 pre-seeded post-2019 Wild card facts (zero new core references).
    // +3 net over main (1470): retail 37.2 SubSpellRecipes additions in #497 (+14) offset by #501 moving LegacyPoweredUpCards (-11).
    private const int CardIdLimit = 1473;
    private const int ClientSetReferenceLimit = 38;
    private static readonly Regex ClientSetReference = new(@"\bCardSets\s*\.\s*Client\s*\.\s*Sets\s*[.;]");

    [GroupProof("core-coupling")]
    internal static void Run()
    {
        string src = UntouchableBoardSourceCheck.EngineSrc();
        string cardSets = Path.Combine(src, "CardSets") + Path.DirectorySeparatorChar;
        var catalog = Cards.All.Select(card => card.Id).ToHashSet(StringComparer.Ordinal);
        SelfTest(catalog);
        int ids = 0, references = 0;
        foreach (string file in Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories))
        {
            if (file.StartsWith(cardSets, StringComparison.Ordinal)) continue;
            var count = Count(File.ReadAllText(file), catalog);
            ids += count.Ids;
            references += count.References;
        }
        string counts = $"{ids}/{CardIdLimit} card-ID literals, {references}/{ClientSetReferenceLimit} client set references";
        Core2026Proof.Check(ids <= CardIdLimit && references <= ClientSetReferenceLimit, "Core coupling grew: " + counts);
        Console.WriteLine("PASS core coupling: " + counts);
    }

    private static (int Ids, int References) Count(string source, HashSet<string> catalog)
    {
        int ids = 0;
        string code = UntouchableBoardSourceCheck.Strip(source, literal =>
        {
            int start = literal[0] == '@' ? 2 : 1;
            if (catalog.Contains(literal[start..^1])) ids++;
        });
        return (ids, ClientSetReference.Matches(code).Count);
    }

    private static void SelfTest(HashSet<string> catalog)
    {
        Core2026Proof.Check(Count("""
            var first = "Core_LOE_115";
            var second = @"Core_LOE_115";
            var unknown = "NOTACARD_999";
            // "Core_LOE_115"
            """, catalog) == (2, 0), "Core coupling counts repeated mixed-case catalog IDs and skips unknown IDs");
        Core2026Proof.Check(Count("""
            using SabberStoneCore.CardSets.Client.Sets;
            var value = SabberStoneCore.CardSets.Client.Sets.SomeCard.Value;
            // using SabberStoneCore.CardSets.Client.Sets;
            var text = "CardSets.Client.Sets.Fake";
            """, catalog) == (0, 2), "Core coupling counts client-set imports and qualified references");
    }
}
