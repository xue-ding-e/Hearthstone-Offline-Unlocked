using System.Reflection;
using System.Text.Json;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Loader;
using SabberStoneCore.Model;
using SoloStone.Server.Core;
using SoloStone.Server.Protocol;

namespace SoloStone.Server.Rules;

public sealed record FormatConfig(MatchMode Mode, FormatType Format, GenerationFormat Pool, string DataVersion);

public sealed class RulesetCatalog : IRuleFactory
{
    private static readonly string Build = typeof(Game).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single(a => a.Key == "EngineSourceIdentity").Value!;
    private static readonly Lazy<bool> ClassicAvailable = new(() =>
        Cards.All.Count(c => Cards.IsFormatLegal(c, FormatType.FT_CLASSIC)) == 382);
    public IReadOnlyList<string> Supported { get; } = ClassicAvailable.Value
        ? [RulesetIdentity.Standard, RulesetIdentity.Wild, RulesetIdentity.Classic]
        : [RulesetIdentity.Standard, RulesetIdentity.Wild];

    // The embedded engine validates the pinned catalog before enabling Classic. Do not bundle a client cache.
    public static void UseLocalClassicCache()
    {
        const string variable = "SOLOSTONE_CLASSIC_MATCH_CACHE";
        if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable(variable))) return;
        var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string cache = Path.Combine(root, "SoloStoneMatchLab", "classic", "classic-v2.xml");
        if (File.Exists(cache)) Environment.SetEnvironmentVariable(variable, cache);
    }

    public static FormatConfig Format(MatchMode mode) => mode switch
    {
        MatchMode.StandardCasual or MatchMode.StandardRanked =>
            new(mode, FormatType.FT_STANDARD, GenerationFormat.Standard, "violet-hold-2026-09"),
        MatchMode.WildRanked => new(mode, FormatType.FT_WILD, GenerationFormat.Wild, "violet-hold-2026-09"),
        MatchMode.ClassicCasual when ClassicAvailable.Value =>
            new(mode, FormatType.FT_CLASSIC, GenerationFormat.Classic, "classic-2014"),
        _ => throw new MatchException("ruleset_unavailable")
    };

    public RulesetIdentity Identity(MatchMode mode) =>
        new(RulesetIdentity.IdFor(mode), Format(mode).DataVersion, Build, ProtocolConstants.CurrentVersion);

    // Cards.HeroClasses deliberately retains the nine-class legacy random pool.
    // Constructed decks, imports and bans must share the modern selectable classes instead.
    private static readonly IReadOnlySet<CardClass> ConstructedClasses = PoolRequirement.PlayableClasses
        .Select(name => Enum.Parse<CardClass>(name)).ToHashSet();

    internal static bool IsPlayableHero(Card card) => card.Type == CardType.HERO && ConstructedClasses.Contains(card.Class);

    public static Card Hero(MatchMode mode, string id)
    {
        if (string.IsNullOrEmpty(id) || !Cards.TryFromId(id, out var hero) || !IsPlayableHero(hero)
            || Cards.HeroCard(hero.Class).Id != hero.Id)
            throw new MatchException("invalid_hero");
        if (mode == MatchMode.ClassicCasual && hero.Class is CardClass.DEATHKNIGHT or CardClass.DEMONHUNTER)
            throw new MatchException("hero_not_in_format");
        return hero;
    }

    public static IEnumerable<string> Heroes(MatchMode mode) => ConstructedClasses
        .Where(cls => mode != MatchMode.ClassicCasual || cls is not (CardClass.DEATHKNIGHT or CardClass.DEMONHUNTER))
        .Select(cls => Cards.HeroCard(cls).Id).Order(StringComparer.Ordinal);

    private static bool Admitted(MatchMode mode, Card card)
    {
        if (!card.Implemented || !card.Collectible && !FabledRules.IsCompanion(card.Id)) return false;
        if (card[(GameTag)2931] > 0 && !DeckbuildingRules.HasSideboard(card.Id)) return false;
        if (mode == MatchMode.ClassicCasual) return Cards.IsFormatLegal(card, FormatType.FT_CLASSIC);
        if (card.Id.StartsWith("VAN_", StringComparison.Ordinal)) return false;
        return OfflinePoolPolicy.Load().IsStandard(card) || FabledRules.IsCompanion(card.Id)
            || mode == MatchMode.WildRanked && (WildCatalog.IsAdmitted(card.Id)
                || card.Set is CardSet.CORE or CardSet.EXPERT1 or CardSet.HOF or CardSet.LEGACY);
    }

    public static IEnumerable<Card> CardPool(MatchMode mode, string heroId, RoomRulesDto policy, string? sideboard = null)
    {
        var hero = Hero(mode, heroId);
        var format = Format(mode);
        if (policy.BannedHeroes?.Contains(heroId) == true) yield break;
        var banned = (policy.BannedCards ?? []).Select(IdentityOf).ToHashSet();
        foreach (var card in Cards.All)
        {
            if (!card.Collectible || FabledRules.IsCompanion(card.Id) || !Admitted(mode, card)
                || banned.Contains(card.Identity)) continue;
            if (sideboard == null)
            {
                if (!CardClassRules.IsAllowedInDeck(card, hero.Class)
                    || FabledRules.Bundle(card.Id).Any(id => banned.Contains(IdentityOf(id)))) continue;
            }
            else if (!DeckbuildingRules.Eligible(sideboard, card, format.Format)) continue;
            yield return card;
        }
    }

    public void ValidateDeck(MatchMode mode, PlayerSeatSetup player) => Validate(mode, player, true);

    public static void Validate(MatchMode mode, PlayerSeatSetup player, bool complete)
    {
        var format = Format(mode);
        var hero = Hero(mode, player.HeroId);
        if (player.DeckCardIds == null || player.DeckCardIds.Count > 40) throw new MatchException("invalid_deck");
        var cards = new List<Card>();
        foreach (string id in player.DeckCardIds)
        {
            if (string.IsNullOrWhiteSpace(id) || !Cards.TryFromId(id, out var card) || !card.Implemented
                || !card.Collectible && !FabledRules.IsCompanion(id)) throw new MatchException("unsupported_card");
            if (!Admitted(mode, card)) throw new MatchException("card_not_in_format");
            if (!CardClassRules.IsAllowedInDeck(card, hero.Class)) throw new MatchException("wrong_class");
            cards.Add(card);
        }
        int required = FabledRules.DeckSize(player.DeckCardIds);
        if (complete && player.DeckCardIds.Count != required)
            throw new MatchException("deck_must_have_" + required + "_cards");
        if (cards.GroupBy(c => c.Identity).Any(g => g.Count() > g.Min(c => c.MaxAllowedInDeck)))
            throw new MatchException("copy_limit");
        if (!RuneRules.IsLegalForClass(RuneRules.FromCards(cards), hero.Class)) throw new MatchException("rune_limit");
        if (FabledRules.DeckErrors(player.DeckCardIds).Any()) throw new MatchException("invalid_bundle");
        if (player.Sideboards != null)
        {
            foreach (var row in player.Sideboards)
            {
                if (!DeckbuildingRules.HasSideboard(row.Key) || row.Value == null
                    || row.Value.Length > DeckbuildingRules.SlotCount(row.Key)) throw new MatchException("invalid_sideboard");
                foreach (var id in row.Value)
                    if (string.IsNullOrWhiteSpace(id) || !Cards.TryFromId(id, out var card) || !Admitted(mode, card)
                        || !DeckbuildingRules.Eligible(row.Key, card, format.Format))
                        throw new MatchException("invalid_sideboard");
                if (row.Value.GroupBy(IdentityOf).Any(g => g.Count() > g.Min(id => Cards.FromId(id).MaxAllowedInDeck)))
                    throw new MatchException("copy_limit");
                if (row.Key == DeckbuildingRules.Beatrix && row.Value.Select(IdentityOf).Intersect(cards.Select(c => c.Identity)).Any())
                    throw new MatchException("invalid_sideboard");
            }
        }
        try { DeckbuildingRules.Validate(player.DeckCardIds, player.Sideboards, format.Format, complete); }
        catch (InvalidOperationException) { throw new MatchException("invalid_sideboard"); }
    }

    public IRuleEngine Create(MatchMode mode, long seed, PlayerSeatSetup first, PlayerSeatSetup second)
    {
        ValidateDeck(mode, first);
        ValidateDeck(mode, second);
        return new SabberStoneRuleEngine(Format(mode), seed, first, second);
    }

    // Use only the frozen, repository-owned decks. This has no dependency on an installed game.
    private readonly System.Collections.Concurrent.ConcurrentDictionary<MatchMode, IReadOnlyList<PresetDto>> presets = new();
    public IReadOnlyList<PresetDto> Presets(MatchMode mode) =>
        presets.GetOrAdd(mode, key => LoadPresets(key).ToList().AsReadOnly());

    // Use the engine's reprint identity both in the picker and when admitting a submitted 30-card list.
    private static int IdentityOf(string id) => Cards.TryFromId(id, out var card)
        ? card.Identity : throw new MatchException("unsupported_card");

    private Func<string, IReadOnlyList<string>, string?> Restriction(MatchMode mode, RoomRulesDto rules)
    {
        var banned = rules.BannedCards!.Select(IdentityOf).ToHashSet();
        var decks = rules.BannedDecks!.Count == 0 ? [] : Presets(mode)
            .Where(d => rules.BannedDecks.Contains(d.Id))
            .Select(d => (d.HeroId, List: d.Cards.Select(IdentityOf).Order().ToArray())).ToArray();
        return (hero, list) =>
        {
            if (rules.BannedHeroes!.Contains(hero)) return "banned_hero";
            if (banned.Count != 0 && list.Any(id => banned.Contains(IdentityOf(id)))) return "banned_card";
            if (decks.Length == 0) return null;
            var ids = list.Select(IdentityOf).Order().ToArray();
            return decks.Any(d => d.HeroId == hero && d.List.SequenceEqual(ids)) ? "banned_deck" : null;
        };
    }

    public void CheckBans(MatchMode mode, RoomRulesDto rules, PlayerSeatSetup player)
    {
        string? error = Restriction(mode, rules)(player.HeroId, player.DeckCardIds);
        if (error != null) throw new MatchException(error);
        if (player.Sideboards?.Count > 0 && rules.BannedCards!.Count > 0)
        {
            var banned = rules.BannedCards.Select(IdentityOf).ToHashSet();
            if (player.Sideboards.Values.SelectMany(ids => ids).Any(id => banned.Contains(IdentityOf(id))))
                throw new MatchException("banned_card");
        }
    }

    public IReadOnlyList<PresetDto> Eligible(MatchMode mode, RoomRulesDto rules)
    {
        var restriction = Restriction(mode, rules);
        var banned = rules.BannedCards!.Select(IdentityOf).ToHashSet();
        return Presets(mode).Where(d => restriction(d.HeroId, d.Cards) == null
            && d.Sideboards?.Values.SelectMany(s => s).Any(id => banned.Contains(IdentityOf(id))) != true).ToArray();
    }

    public void ValidateBans(MatchMode mode, RoomRulesDto rules)
    {
        if (rules.BannedCards!.Any(id => !Cards.TryFromId(id, out _))) throw new MatchException("unknown_banned_card");
        if (rules.BannedHeroes!.Any(id => !Cards.TryFromId(id, out var card) || !IsPlayableHero(card)
            || Cards.HeroCard(card.Class).Id != id))
            throw new MatchException("unknown_banned_hero");
        // A platform file can list decks from several formats. Unknown ids are rejected at host startup.
        if (rules.BanPick && Eligible(mode, rules).Count < 4) throw new MatchException("not_enough_decks");
        if (rules.HeroBanPick && Heroes(mode).Except(rules.BannedHeroes!).Count() < 4)
            throw new MatchException("not_enough_heroes");
    }

    private IEnumerable<PresetDto> LoadPresets(MatchMode mode)
    {
        _ = Format(mode);
        string[] resources = mode switch
        {
            MatchMode.WildRanked => ["wild-decks-v1"],
            MatchMode.ClassicCasual => ["classic-decks-v1"],
            _ => ["decks-v1", "casual-decks-v1"]
        };
        foreach (string file in resources)
        {
            using var stream = typeof(RulesetCatalog).Assembly.GetManifestResourceStream("Decks." + file)
                ?? throw new InvalidDataException("Missing deck library " + file);
            using var json = JsonDocument.Parse(stream);
            foreach (var d in json.RootElement.GetProperty("decks").EnumerateArray())
            {
                string Text(string name) => d.GetProperty(name).GetString()!;
                string[] Expand(JsonElement entry) => entry.GetProperty("cards").EnumerateArray().SelectMany(row =>
                    Enumerable.Repeat(row.GetProperty("id").GetString()!, row.GetProperty("count").GetInt32())).ToArray();
                var ids = Expand(d);
                var side = d.TryGetProperty("sideboards", out var boards) && boards.ValueKind == JsonValueKind.Array
                    ? boards.EnumerateArray().ToDictionary(row => row.GetProperty("owner").GetString()!, Expand) : null;
                var deck = new PresetDto(Text("id"), Text("name"), Text("hero"), Array.AsReadOnly(ids), side);
                try { ValidateDeck(mode, DeckDraftEditor.Player(deck)); }
                catch (MatchException) { continue; } // Only presets supported by this rules snapshot.
                yield return deck;
            }
        }
    }
}
