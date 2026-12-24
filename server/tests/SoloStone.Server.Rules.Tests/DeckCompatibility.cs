using System.Text.Json;
using SabberStoneCore.Actions;
using SabberStoneCore.Model;
using SoloStone.Server.Core;
using SoloStone.Server.Rules;

// The output describes only independent rules-engine inputs and the code written by our application.
// Compare it locally with a user's own matching client. Never copy client files to an automated worker.
internal static class DeckCompatibility
{
    public static void Write(string path, RulesetCatalog catalog)
    {
        var rows = new List<object>();
        static int Db(string id) => Cards.FromId(id).AssetId;
        foreach (MatchMode mode in Enum.GetValues<MatchMode>())
        {
            if (!catalog.Supported.Contains(RulesetIdentity.IdFor(mode))) continue;
            foreach (var deck in catalog.Presets(mode))
            {
                var code = DeckCodes.Encode(mode, deck);
                var cards = deck.Cards.Where(c => !FabledRules.IsCompanion(c)).GroupBy(Db)
                    .Select(g => new[] { g.Key, g.Count() }).ToArray();
                var side = deck.Sideboards?.SelectMany(pair => pair.Value.GroupBy(Db)
                    .Select(g => new[] { g.Key, g.Count(), Db(pair.Key) })).ToArray() ?? [];
                rows.Add(new { label = mode.ToString(), format = mode switch { MatchMode.WildRanked => 1,
                    MatchMode.ClassicCasual => 3, _ => 2 }, hero = Db(deck.HeroId), cards, side, code });
            }
        }
        foreach (int format in new[] { 1, 2, 3 })
        {
            var cards = new[] { (900,1), (40,2), (77,2), (5000,3), (123456,1) };
            var side = new[] { (300,1,900), (301,2,900), (302,4,77) };
            var code = DeckCodeText.Write(format, 637, cards, side);
            rows.Add(new { label = "Synthetic", format, hero = 637,
                cards = cards.Select(c => new[] { c.Item1, c.Item2 }),
                side = side.Select(c => new[] { c.Item1, c.Item2, c.Item3 }), code });
        }
        using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        JsonSerializer.Serialize(output, rows);
        Console.WriteLine("PASS exported deck interoperability inputs " + rows.Count);
    }
}
