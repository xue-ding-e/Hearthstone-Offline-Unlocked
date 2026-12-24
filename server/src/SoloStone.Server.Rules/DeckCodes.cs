using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SoloStone.Server.Core;
using SoloStone.Server.Protocol;

namespace SoloStone.Server.Rules;

// Read exactly the same version-1 deckstrings as the local deck editor, including pasted lists and sideboards.
public static class DeckCodes
{
    private static int Format(MatchMode mode) => mode switch
    {
        MatchMode.WildRanked => 1, MatchMode.ClassicCasual => 3, _ => 2
    };

    public static PresetDto Decode(MatchMode mode, string text)
    {
        if (string.IsNullOrEmpty(text) || text.Length > 65536) throw new MatchException("invalid_deck_code");
        var code = DeckCodeText.FindCode(text, out string name);
        var data = DeckCodeText.TryDecode(code) ?? throw new MatchException("invalid_deck_code");
        if (data.Format != Format(mode) && !(Format(mode) == 1 && data.Format == 2))
            throw new MatchException("deck_code_format");
        if (data.Cards.Sum(p => (long)p.qty) is < 1 or > 40 || data.Sideboards.Sum(p => (long)p.qty) > 12)
            throw new MatchException("invalid_deck_code");
        var card = Cards.FromAssetId(data.Hero);
        if (card == null || card.Type != CardType.HERO || !Cards.HeroClasses.Contains(card.Class))
            throw new MatchException("invalid_hero");
        string hero = Cards.HeroCard(card.Class).Id;
        var pool = RulesetCatalog.CardPool(mode, hero, new()).ToArray();
        var exact = pool.ToDictionary(c => c.Id);
        var aliases = pool.GroupBy(c => c.Identity).ToDictionary(g => g.Key, g => g.OrderBy(c => c.AssetId).First().Id);
        string Resolve(int id)
        {
            var found = Cards.FromAssetId(id) ?? throw new MatchException("unknown_deck_code_card");
            if (exact.ContainsKey(found.Id) || FabledRules.IsCompanion(found.Id)) return found.Id;
            if (aliases.TryGetValue(found.Identity, out var compatible)) return compatible;
            return found.Id; // The common validator returns the actual class / format rejection.
        }
        var ids = data.Cards.SelectMany(p => Enumerable.Repeat(Resolve(p.dbId), p.qty)).ToList();
        // Some clients include the companion DBFs, others leave them implicit.
        foreach (var companion in ids.SelectMany(FabledRules.Bundle).ToArray())
            if (!ids.Contains(companion)) ids.Add(companion);
        var side = data.Sideboards.GroupBy(p => Resolve(p.owner)).ToDictionary(g => g.Key,
            g => g.SelectMany(p => Enumerable.Repeat((Cards.FromAssetId(p.dbId)
                ?? throw new MatchException("unknown_deck_code_card")).Id, p.qty)).ToArray());
        var deck = new PresetDto("", string.IsNullOrWhiteSpace(name) ? "导入的套牌" : name.Trim(), hero, ids, side);
        RulesetCatalog.Validate(mode, new("editor", "editor", deck.HeroId, deck.Cards, deck.Sideboards), false);
        return deck;
    }

    public static string Encode(MatchMode mode, PresetDto deck)
    {
        RulesetCatalog.Validate(mode, new("editor", "editor", deck.HeroId, deck.Cards, deck.Sideboards), true);
        int Db(string id)
        {
            int dbf = Cards.FromId(id).AssetId;
            return dbf > 0 ? dbf : throw new MatchException("unknown_deck_code_card");
        }
        var rows = deck.Cards.Where(id => !FabledRules.IsCompanion(id)).GroupBy(Db).Select(g => (g.Key, g.Count()));
        var side = deck.Sideboards?.SelectMany(pair => pair.Value.GroupBy(Db).Select(g => (g.Key, g.Count(), Db(pair.Key))));
        return DeckCodeText.Write(Format(mode), Db(deck.HeroId), rows, side);
    }

    // The original client owns its localized collection UI. Desktop exports use the same comment-based
    // clipboard contract, so both clients can paste either plain Base64 or a complete annotated list.
    public static string Share(MatchMode mode, PresetDto deck)
    {
        string SingleLine(string value) => string.Concat(value.Where(ch => !char.IsControl(ch))).Trim();
        var name = SingleLine(deck.Name ?? "");
        if (name.Length == 0) name = "我的套牌";
        var fmt = mode switch { MatchMode.WildRanked => "狂野模式", MatchMode.ClassicCasual => "经典模式", _ => "标准模式" };
        var lines = new List<string> { "### " + name, "# 职业：" + HeroNames.Chinese(deck.HeroId), "# 模式：" + fmt, "#" };
        void Append(IEnumerable<string> ids, bool board)
        {
            foreach (var group in ids.GroupBy(id => id).OrderBy(g => Cards.FromId(g.Key).Cost)
                .ThenBy(g => Cards.FromId(g.Key).Name, StringComparer.Ordinal).ThenBy(g => g.Key, StringComparer.Ordinal))
            {
                var c = Cards.FromId(group.Key);
                lines.Add($"# {(board ? "  " : "")}{group.Count()}x ({c.Cost}) {SingleLine(c.Name ?? c.Id)}");
                if (!board && deck.Sideboards?.TryGetValue(group.Key, out var extras) == true) Append(extras, true);
            }
        }
        var code = Encode(mode, deck);
        Append(deck.Cards.Where(id => !FabledRules.IsCompanion(id)), false);
        lines.Add("#");
        lines.Add(code);
        lines.Add("#");
        lines.Add("# 想要使用这副套牌，请先复制到剪贴板，然后在游戏中创建一副新套牌。");
        return string.Join("\r\n", lines) + "\r\n";
    }

    public static string CodeLine(string text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > 65536) throw new MatchException("invalid_deck_code");
        string code = DeckCodeText.FindCode(text, out _);
        if (DeckCodeText.TryDecode(code) == null) throw new MatchException("invalid_deck_code");
        return code;
    }
}
