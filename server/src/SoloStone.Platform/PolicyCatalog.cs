using SoloStone.Server.Protocol;
using SoloStone.Server.Core;
using SoloStone.Server.Rules;

namespace SoloStone.Platform;

public sealed record PolicyItem(string Id, string Name, string Group);
public sealed partial class PlatformService
{
    private readonly System.Collections.Concurrent.ConcurrentDictionary<(MatchMode, string), PolicyItem[]> items = new();

    // Operators can search the installed card sets. The same admission filter populates the player's deck editor.
    public IReadOnlyList<PolicyItem> Search(string id, string kind, string? query)
    {
        string[] supported;
        lock (gate) supported = Get(id).Settings.Rulesets;
        if (kind is not ("hero" or "card" or "deck") || query?.Length > 80) throw new MatchException("invalid_search");
        string text = query?.Trim() ?? "";
        var modes = Enum.GetValues<MatchMode>().Where(m => m != MatchMode.StandardRanked &&
            supported.Contains(RulesetIdentity.IdFor(m)));
        return modes.SelectMany(mode => items.GetOrAdd((mode, kind), key =>
        {
            string group = key.Item1 switch { MatchMode.WildRanked => "狂野", MatchMode.ClassicCasual => "经典", _ => "标准" };
            var heroes = RulesetCatalog.Heroes(key.Item1);
            return key.Item2 switch
            {
                "hero" => heroes.Select(hero => new PolicyItem(hero, HeroNames.Chinese(hero), group)).ToArray(),
                "deck" => catalog.Presets(key.Item1).Select(deck => new PolicyItem(deck.Id, HeroNames.Chinese(deck.HeroId) + " · " + deck.Name, group)).ToArray(),
                _ => heroes.SelectMany(hero => RulesetCatalog.CardPool(key.Item1, hero, new())).DistinctBy(card => card.Id)
                    .Select(card => new PolicyItem(card.Id, card.Name ?? card.Id, group)).ToArray()
            };
        })).Where(item => item.Id.Contains(text, StringComparison.OrdinalIgnoreCase) ||
            item.Name.Contains(text, StringComparison.OrdinalIgnoreCase) || item.Group.Contains(text, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(item => item.Id.Equals(text, StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(item => item.Name.StartsWith(text, StringComparison.OrdinalIgnoreCase))
            .ThenBy(item => item.Id, StringComparer.Ordinal).DistinctBy(item => item.Id).Take(64).ToArray();
    }
}
