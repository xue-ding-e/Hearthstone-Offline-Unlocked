using SabberStoneCore.Actions;
using SabberStoneCore.Model;
using SoloStone.Server.Core;
using SoloStone.Server.Protocol;

namespace SoloStone.Server.Rules;

// Edits produce new lists. An invalid edit leaves the prior draft, sideboards and revision intact.
public sealed class DeckDraftEditor : IDisposable
{
    private readonly RulesetCatalog catalog;
    private readonly byte[] key = DeckCommitments.CreateSecret();
    private readonly Guid editorId = Guid.NewGuid();
    private readonly RoomRulesDto rules;
    public MatchMode Mode { get; }
    public PresetDto Deck { get; private set; }
    public int Size => FabledRules.DeckSize(Deck.Cards);
    public long Revision { get; private set; }
    public DeckDigest Preview { get; private set; } = null!;
    public DeckDraftEditor(RulesetCatalog catalog, MatchMode mode, RoomRulesDto rules, PresetDto initial)
    {
        this.catalog = catalog;
        this.rules = RoomPolicy.Normalize(rules);
        Mode = mode;
        Deck = initial;
        Commit(initial);
    }

    public IEnumerable<Card> Pool(string? owner = null) => RulesetCatalog.CardPool(Mode, Deck.HeroId, rules, owner);

    public static PlayerSeatSetup Player(PresetDto deck) => new("editor", "editor", deck.HeroId, deck.Cards, deck.Sideboards);

    private void Commit(PresetDto candidate)
    {
        var player = Player(candidate);
        RulesetCatalog.Validate(Mode, player, false);
        catalog.CheckBans(Mode, rules with { BannedDecks = [] }, player);
        var order = new List<DeckCard> { new(0, candidate.HeroId) };
        order.AddRange(candidate.Cards.Select((id, i) => new DeckCard(i + 1, id)));
        if (candidate.Sideboards != null)
            foreach (var row in candidate.Sideboards.OrderBy(r => r.Key, StringComparer.Ordinal))
            {
                order.Add(new(-1, row.Key));
                order.AddRange(row.Value.Select((id, i) => new DeckCard(-2 - i, id)));
            }
        Deck = candidate with
        {
            Cards = Array.AsReadOnly(candidate.Cards.ToArray()),
            Sideboards = candidate.Sideboards?.ToDictionary(k => k.Key, v => v.Value.ToArray())
        };
        Revision++;
        Preview = DeckCommitments.Create(editorId, RulesetIdentity.IdFor(Mode), Revision, 0, "draft",
            new(order, []), key).Proof.Digests[0];
    }

    public void ValidateForPlay()
    {
        var player = Player(Deck);
        catalog.ValidateDeck(Mode, player);
        catalog.CheckBans(Mode, rules, player);
    }

    public void Add(string id, string? owner = null)
    {
        if (owner != null)
        {
            var side = Sides();
            side[owner] = [.. side.GetValueOrDefault(owner) ?? [], id];
            Commit(Deck with { Sideboards = side });
            return;
        }
        if (FabledRules.IsCompanion(id)) throw new MatchException("invalid_bundle");
        var next = Deck.Cards.Concat([id]).Concat(FabledRules.Bundle(id)).ToArray();
        if (next.Length > Math.Max(30, FabledRules.DeckSize(next))) throw new MatchException("deck_full");
        Commit(Deck with { Cards = next });
    }

    public void Remove(int index, string? owner = null)
    {
        var side = Sides();
        if (owner != null)
        {
            var slots = side[owner].ToList();
            slots.RemoveAt(index);
            if (slots.Count == 0) side.Remove(owner);
            else side[owner] = slots.ToArray();
            Commit(Deck with { Sideboards = side });
            return;
        }
        var cards = Deck.Cards.ToList();
        string id = cards[index];
        if (FabledRules.IsCompanion(id)) id = cards.First(primary => FabledRules.Bundle(primary).Contains(id));
        cards.RemoveAt(Deck.Cards[index] == id ? index : cards.IndexOf(id));
        foreach (var companion in FabledRules.Bundle(id)) cards.Remove(companion);
        if (!cards.Contains(id)) side.Remove(id);
        Commit(Deck with { Cards = cards, Sideboards = side });
    }

    public void Move(int index, int destination)
    {
        if (index == destination) return;
        var list = Deck.Cards.ToList();
        string card = list[index];
        list.RemoveAt(index);
        list.Insert(destination, card);
        if (!list.SequenceEqual(Deck.Cards)) Commit(Deck with { Cards = list });
    }

    private Dictionary<string, string[]> Sides() => Deck.Sideboards?.ToDictionary(e => e.Key, e => e.Value) ?? new();
    public void Dispose() => Array.Clear(key);
}
