using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

// The history behind a card (NativeCardHistory finds the facts and draws them when the player hovers the card). Pure: no Unity or
// engine types, so the launcher tests run it.
// Some cards draw on what happened earlier in the game: they resurrect minions that died, recast the spells their owner cast, or
// repeat the Battlecries they played. The card's text says which (HistoryQuery.For); the list is what the game has recorded so far,
// for the card's owner (or their opponent, for "enemy" minions).
internal enum HistoryKind { None, Died, Spells, Battlecries }

// One recorded card: what it was, and what the filters need.
internal sealed class RecordedCard
{
    internal string Id;
    internal string Name;
    internal int Cost;
    internal bool Legendary;
    // Its minion types, by the engine's names; empty for none.
    internal IReadOnlyCollection<string> Races = new string[0];
    internal bool Deathrattle;
}

internal sealed class HistoryQuery
{
    internal HistoryKind Kind;
    // Their minions, not the owner's: "enemy minions that died".
    internal bool Enemy;
    internal bool MinionsOnly, Other;
    // Only Deathrattle minions: "your Deathrattle minions that died".
    internal bool Deathrattle;
    // Only this minion type (the engine's name for it, such as BEAST or MECHANICAL); null for any.
    internal string Race;

    private static readonly Dictionary<string, string> Races = new Dictionary<string, string> {
        { "beast", "BEAST" }, { "demon", "DEMON" }, { "dragon", "DRAGON" }, { "elemental", "ELEMENTAL" }, { "mech", "MECHANICAL" },
        { "murloc", "MURLOC" }, { "naga", "NAGA" }, { "pirate", "PIRATE" }, { "totem", "TOTEM" }, { "undead", "UNDEAD" },
        { "quilboar", "QUILBOAR" }, { "draenei", "DRAENEI" },
    };

    // What a card's rules text (markup removed) asks of the history; null when it asks nothing.
    internal static HistoryQuery For(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        string t = Regex.Replace(text.ToLowerInvariant(), @"\s+", " ");
        if (Regex.IsMatch(t, @"\b(?:each|all|repeat|recast|random|a) (?:the )?spells? you(?:'ve)? (?:cast|played) this game(?: \(targets chosen randomly\))?(?:[.!]|$)"))
            return new HistoryQuery { Kind = HistoryKind.Spells };
        var battlecry = Regex.Match(t, @"\brepeat all (other )?(battlecries|battlecry minions) (from cards you played|you've played) this game");
        if (battlecry.Success)
            return new HistoryQuery { Kind = HistoryKind.Battlecries, Other = battlecry.Groups[1].Success,
                MinionsOnly = battlecry.Groups[2].Value == "battlecry minions" };
        // Accept complete, understood clauses. A substring like "friendly minion" is not
        // enough: school, cost, order, and other restrictions change the eligible cards.
        string subject = @"(?:a |an |all |\d+ |random |different |your |friendly |enemy |deathrattle )*(?:minions?|(?:"
            + string.Join("|", Races.Keys) + @")s?(?: minions?)?)";
        var effect = Regex.Match(t, @"\b(?:(?:summon (?:(?:a copy|\d+/\d+ copies) of )?|discover )(?<subject>" + subject
            + @") that died this (?:game|match)|resurrect (?<subject>" + subject + @")(?: that died this (?:game|match))?)(?:[.!]|$)");
        if (!effect.Success) return null;
        string before = effect.Groups["subject"].Value;
        var query = new HistoryQuery {
            Kind = HistoryKind.Died,
            Enemy = Regex.IsMatch(before, @"\b(enemy|opponent'?s?)\b"),
            Deathrattle = Regex.IsMatch(before, @"\bdeathrattle\b"),
        };
        foreach (var race in Races)
            if (Regex.IsMatch(before, @"\b" + race.Key + @"s?\b")) { query.Race = race.Value; break; }
        return query;
    }

    internal bool Keeps(RecordedCard card) =>
        card != null && (!Deathrattle || card.Deathrattle) && (Race == null || card.Races.Contains(Race) || card.Races.Contains("ALL"));

    internal string Title(int count)
    {
        string what = Kind == HistoryKind.Spells ? "Spells cast this game"
            : Kind == HistoryKind.Battlecries ? "Battlecries played this game"
            : (Enemy ? "Enemy " : "Friendly ") + (Deathrattle ? "Deathrattle " : "") + (Race == null ? "minions" : RaceName(Race) + "s") + " that died";
        return what + " (" + count + ")";
    }

    private static string RaceName(string race)
    {
        foreach (var pair in Races) if (pair.Value == race) return char.ToUpperInvariant(pair.Key[0]) + pair.Key.Substring(1);
        return race;
    }

    // The kept cards, one entry per card in the order they first came, with how many times.
    internal List<KeyValuePair<RecordedCard, int>> Entries(IEnumerable<RecordedCard> cards)
    {
        var order = new List<RecordedCard>();
        var counts = new Dictionary<string, int>();
        foreach (var card in cards.Where(Keeps))
        {
            string key = card.Id ?? card.Name;
            if (!counts.ContainsKey(key)) { counts[key] = 0; order.Add(card); }
            counts[key]++;
        }
        return order.Select(card => new KeyValuePair<RecordedCard, int>(card, counts[card.Id ?? card.Name])).ToList();
    }
}
