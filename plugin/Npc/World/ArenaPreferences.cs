using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;

// Derived once from the NPC list. No reference to the player, their class or their draft.
internal sealed class ArenaPreferences
{
    internal static ArenaStyle Resolve(NpcIdentity npc)
    {
        switch (npc.PersonalityId)
        {
            case "speedster": return ArenaStyle.Tempo;
            case "veteran": case "grinder": return ArenaStyle.Control;
            case "professor": return ArenaStyle.Discover;
            case "chaotic": return ArenaStyle.Brewer;
            case "showboat": return ArenaStyle.Tribal;
            case "friendly": case "gambler":
                switch (npc.Taste)
                {
                    case DeckTaste.Brewer: case DeckTaste.MemeLord: return ArenaStyle.Brewer;
                    case DeckTaste.ClassLoyalist: return ArenaStyle.Tribal;
                    case DeckTaste.Tryhard: return ArenaStyle.Tempo;
                    default: return ArenaStyle.Discover;
                }
            default: return ArenaStyle.Neutral;
        }
    }

    internal ArenaPlay For(NpcIdentity npc)
    {
        var primary = For(Resolve(npc));
        if (primary == null) return null;
        // A persistent inclination to develop the board or conserve resources.
        bool proactive = npc.PersonalityId == "speedster" || npc.Taste == DeckTaste.Tryhard ||
            npc.PersonalityId != "professor" && npc.PersonalityId != "grinder" &&
            (SkilledPilot.StableHashOf(npc.Id) & 1) == 0;
        return primary.WithSecondary(proactive ? ArenaStyle.Tempo : ArenaStyle.Control);
    }

    private readonly double[] fit;
    internal double Fit(ArenaStyle style) => fit[(int)style];

    private readonly Dictionary<ArenaStyle, ArenaPlay> hints = new Dictionary<ArenaStyle, ArenaPlay>();
    internal ArenaPlay For(ArenaStyle style) => style == ArenaStyle.Neutral ? null : hints[style];

    internal ArenaPreferences(NpcDeckEntry deck, double? synergy, string leader, string[] supports)
    {
        var cards = deck.ExpandedCardIds().Select(id => Cards.FromId(id)).Where(c => c != null).ToArray();
        var minions = cards.Where(c => c.Type == CardType.MINION).ToArray();
        var tribe = minions.SelectMany(c => c.Races).Where(r => r != Race.ALL && r != Race.INVALID)
            .GroupBy(r => r).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).FirstOrDefault();
        int early = minions.Count(c => c.Cost <= 2);
        int late = cards.Count(c => c.Cost >= 6);
        // Frame Job selects the opponent's next draw. The other three cards only consume Discover triggers.
        var generators = cards.Where(c => c.Id != "CAP_403" && c.Id != "TLC_365" && c.Id != "TLC_462" && c.Id != "TLC_483"
            && (c.Text ?? "").IndexOf("discover", StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
        int discover = generators.Length;
        hints[ArenaStyle.Tempo] = new ArenaPlay(ArenaStyle.Tempo, Array.Empty<string>());
        hints[ArenaStyle.Control] = new ArenaPlay(ArenaStyle.Control, Array.Empty<string>());
        var members = minions.Where(c => tribe != null && c.IsRace(tribe.Key)).Select(c => c.Id).ToArray();
        string name = tribe?.Key == Race.MECHANICAL ? "Mech" : tribe?.Key.ToString();
        var payoffs = cards.Where(c => name != null && (c.Text ?? "").IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0)
            .Select(c => c.Id);
        hints[ArenaStyle.Tribal] = new ArenaPlay(ArenaStyle.Tribal, members, payoffs);
        hints[ArenaStyle.Brewer] = new ArenaPlay(ArenaStyle.Brewer, supports,
            leader == null ? Array.Empty<string>() : new[] { leader });
        // Only static definitions of the offered cards and this NPC's own deck inform the tie break.
        double Offer(string id)
        {
            var card = Cards.FromId(id);
            if (card == null) return 0;
            if (supports.Contains(id) || id == leader || tribe != null && tribe.Count() >= 5 && card.IsRace(tribe.Key)) return 1;
            var roles = CardRoleClassifier.Classify(id).Auto;
            if (early < 6 && card.Cost <= 2 && card.Type == CardType.MINION) return 1;
            return (roles & (AutoRole.Removal | AutoRole.Draw | AutoRole.Taunt)) != 0 ? .5 : 0;
        }
        hints[ArenaStyle.Discover] = new ArenaPlay(ArenaStyle.Discover, generators.Select(c => c.Id), null, Offer,
            cards.Where(c => (CardRoleClassifier.Classify(c.Id).Auto & AutoRole.Draw) != 0).Select(c => c.Id));
        // Keep even an off-style pairing possible. Centers reflect the shipped catalog.
        double Weight(double delta, double range = .25) => 1 + range * Math.Max(-1, Math.Min(1, delta));
        fit = new[] { 1.0, Weight((early - 6.5) / 2), Weight((late - early + 2) / 3.0),
            Weight(((tribe?.Count() ?? 0) - 6.5) / 1.5, .35), Weight((discover - 2) / 1.0),
            synergy.HasValue ? Weight((synergy.Value - .58) / .12, .35) : 1 };
    }
}
