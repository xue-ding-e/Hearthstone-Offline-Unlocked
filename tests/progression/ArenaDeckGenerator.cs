using System.Globalization;
using System.Text;
using SabberStoneCore.Model;

// Generates data/npc/arena-decks-v1.json: the NPC decks of Arena (#6), drafted by the same offer rules the player drafts under
// (DraftRules) with the draft bot at mixed skill. Fixed seeds and no clock: the same code writes the same bytes.
//
//   dotnet ProgressionTests.dll --gen-arena-decks data/npc/arena-decks-v1.json
//
// Regenerate when the draft rules, groups, bot or active card pool change. ArenaMatchChecks verifies the bytes.
internal static class ArenaDeckGenerator
{
    internal const int DeckCount = 200;
    internal const int RootSeed = 0x41524e44;   // "ARND"
    internal static readonly double[] Skills = { 0.15, 0.35, 0.55, 0.75, 0.95 };

    internal sealed class Row
    {
        public string Id = "", Hero = "", Class = "";
        public int Seed, RulesVersion;
        public double Skill, Quality, Synergy;
        public LegendaryGroup Group;
        public List<KeyValuePair<string, int>> Cards = new();
    }

    internal static List<Row> Decks()
    {
        var rules = DraftRules.Arena();
        var rows = new List<Row>();
        var heroCounts = Skills.Select(_ => rules.Heroes.ToDictionary(hero => hero, _ => 0)).ToArray();
        for (int i = 0; i < DeckCount * 5; i++)
        {
            int seed = StableSeed.Derive(RootSeed, rules.SeedVersion, i);
            int skillIndex = i % Skills.Length;
            double skill = Skills[skillIndex];
            var counts = heroCounts[skillIndex];
            // Choose the least represented class at this skill from the three legal hero offers.
            string hero = rules.HeroOffers(seed).OrderBy(id => counts[id]).First();
            counts[hero]++;
            var draft = DraftBot.Draft(seed, skill, hero);
            rows.Add(new Row {
                Id = "npc-arena-" + (i + 1).ToString("0000", CultureInfo.InvariantCulture), Hero = draft.Hero,
                Class = LocalDecks.HeroClass(draft.Hero).ToString(), Seed = seed, Skill = skill, RulesVersion = rules.Version,
                Quality = Math.Round(draft.Quality, 4, MidpointRounding.AwayFromZero),
                Synergy = Math.Round(draft.Synergy, 4, MidpointRounding.AwayFromZero), Group = draft.LegendaryGroup,
                Cards = draft.Deck.GroupBy(id => id, StringComparer.Ordinal).OrderBy(group => group.Key, StringComparer.Ordinal)
                    .Select(group => new KeyValuePair<string, int>(group.Key, group.Count())).ToList()
            });
        }
        return SelectCatalog(rows);
    }

    // Match the quality distribution of the original 200 drafts, preserving each class/skill quota.
    // Favor synergy at higher skills so diversity selection preserves the drafter's skill curve.
    // Take the strongest slots first, where matchmaking has the narrowest spread.
    private static List<Row> SelectCatalog(List<Row> pool)
    {
        var original = pool.Take(DeckCount).ToArray();
        var remaining = original.GroupBy(r => (r.Hero, r.Skill)).ToDictionary(g => g.Key, g => g.Count());
        var chosen = new List<Row>();
        var seen = new HashSet<string>();
        var bucket = new List<Row>();
        foreach (var target in original.OrderByDescending(r => r.Quality))
        {
            if (bucket.Count == DeckCount / 5) bucket.Clear();
            double Cost(Row row) => Math.Abs(row.Quality - target.Quality)
                - 0.12 * (row.Skill - 0.5) * row.Synergy
                + 0.045 * bucket.Count(other => other.Hero == row.Hero)
                + (bucket.Any(other => other.Group.Legendary == row.Group.Legendary) ? 0.12 : 0)
                + (seen.Contains(row.Group.Legendary) ? 0.025 : 0);
            var pick = pool.Where(r => r.Skill == target.Skill && remaining.GetValueOrDefault((r.Hero, r.Skill)) > 0)
                .OrderBy(Cost).First();
            remaining[(pick.Hero, pick.Skill)]--;
            pool.Remove(pick);
            seen.Add(pick.Group.Legendary);
            bucket.Add(pick);
            chosen.Add(pick);
        }
        // Keep historical deck IDs bound to the same hero and drafter skill.
        var slots = chosen.GroupBy(r => (r.Hero, r.Skill)).ToDictionary(g => g.Key, g => new Queue<Row>(g));
        var ids = original.Select(r => (r.Id, r.Hero, r.Skill)).ToArray();
        return ids.Select(slot => {
            var row = slots[(slot.Hero, slot.Skill)].Dequeue();
            row.Id = slot.Id;
            return row;
        }).ToList();
    }

    private static string Number(double value) => value.ToString("0.####", CultureInfo.InvariantCulture);

    internal static string Json(IReadOnlyList<Row> rows)
    {
        var order = rows.OrderBy(row => row.Quality).ThenBy(row => row.Id, StringComparer.Ordinal).ToList();
        var text = new StringBuilder();
        text.Append("{\n \"schema\": 1,\n \"libraryVersion\": 1,\n \"activeMeta\": \"violet-hold\",\n");
        text.Append(" \"_doc\": \"SoloStone Arena NPC decks drafted under player offer rules with fixed seeds and drafter skill 0.15-0.95.");
        text.Append(" Generated by tests/progression/ArenaDeckGenerator.cs. Quality uses a common scoring rubric.");
        text.Append(" Synergy is the mean race, keyword and card type fit of the 26 picks after the Legendary group.\",\n");
        text.Append(" \"decks\": [\n");
        for (int i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            int tier = 5 - Math.Min(4, order.IndexOf(row) * 5 / rows.Count);   // 1 = top fifth by quality ... 5 = bottom fifth
            text.Append("  {\"id\": \"").Append(row.Id).Append("\", \"version\": 1, \"name\": \"Arena Draft ").Append(i + 1)
                .Append("\", \"class\": \"").Append(row.Class).Append("\", \"hero\": \"").Append(row.Hero)
                .Append("\", \"origin\": \"arena-drafted\", \"admission\": \"arena\", \"rulesVersion\": ").Append(row.RulesVersion)
                .Append(", \"seed\": ").Append(row.Seed.ToString(CultureInfo.InvariantCulture))
                .Append(", \"skill\": ").Append(Number(row.Skill)).Append(", \"quality\": ").Append(Number(row.Quality))
                .Append(", \"legendaryGroup\": \"").Append(row.Group.Legendary).Append("\", \"synergy\": ").Append(Number(row.Synergy))
                .Append(",\n   \"tags\": {\"archetype\": \"").Append(row.Group.Synergy.Curve.ToString().ToLowerInvariant()).Append("\", \"powerTier\": ").Append(tier)
                .Append(", \"pilotDifficulty\": 3, \"annoyance\": 0, \"fun\": 3, \"bands\": [\"bronze\", \"legend\"]},\n")
                .Append("   \"source\": {\"site\": \"solostone\", \"url\": null, \"accessed\": \"2026-11-15\", \"deckCode\": null, \"changes\": \"drafted by the draft bot\"},\n")
                .Append("   \"cards\": [").Append(string.Join(", ", row.Cards.Select(card => "{\"id\": \"" + card.Key + "\", \"count\": " + card.Value + "}")))
                .Append("]}").Append(i + 1 < rows.Count ? "," : "").Append('\n');
        }
        text.Append(" ]\n}\n");
        return text.ToString();
    }

    internal static void Write(string path) => File.WriteAllBytes(path, new UTF8Encoding(false).GetBytes(Json(Decks())));
}
