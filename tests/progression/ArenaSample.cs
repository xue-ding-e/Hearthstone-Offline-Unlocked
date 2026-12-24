using SabberStoneCore.Model;

// Opt-in paired experiment. Preserve the actual offers so evaluators need no draft scoring code.
internal static class ArenaSample
{
    internal static void Write(string file, int samples, string variant)
    {
        if (samples < 1) throw new ArgumentOutOfRangeException(nameof(samples));
        if (variant != "base" && variant != "offers" && variant != "bot" && variant != "both")
            throw new ArgumentException("Expected base, offers, bot or both.");
        var rules = variant == "base" || variant == "bot" ? DraftRules.WithoutFocusedSupport() : DraftRules.Arena();
        var groups = rules.LegendaryGroups.OrderBy(g => g.Legendary, StringComparer.Ordinal).ToArray();
        using var output = new StreamWriter(file);
        output.WriteLine("group,hero,seed,replicate,skill,policy,offers,picks");
        foreach (var group in groups)
        {
            if ((variant == "offers" || variant == "bot") && DraftRules.Support(group.Legendary, Array.Empty<Card>()) == null)
                continue;
            var heroes = group.Hero == null ? rules.Heroes.ToArray() : new[] { group.Hero };
            var lines = new string[samples];
            Parallel.For(0, samples, new ParallelOptions { MaxDegreeOfParallelism = 6 }, i =>
            {
                string hero = heroes[i % heroes.Length];
                int seed, attempt = 0;
                do
                {
                    seed = StableSeed.Derive(0x415245, i, attempt++);
                } while (!rules.HeroOffers(seed).Contains(hero)
                    || !rules.Offers(seed, 1, hero, Array.Empty<string>()).Contains(group.Legendary));
                double skill = ArenaDeckGenerator.Skills[i % ArenaDeckGenerator.Skills.Length];
                foreach (string policy in new[] { "bot", "curve" })
                {
                    var deck = new List<string> { group.Legendary };
                    deck.AddRange(group.Cards);
                    var offers = new List<string>();
                    for (int slot = 2; slot <= rules.MaxSlot; slot++)
                    {
                        var cards = deck.Select(Cards.FromId).ToArray();
                        var ids = rules.Offers(seed, slot, hero, deck);
                        offers.AddRange(ids);
                        var choices = ids.Select(Cards.FromId).ToArray();
                        var pick = policy == "bot"
                            ? DraftBot.Pick(seed, slot, choices, cards, group, skill, variant == "bot" || variant == "both")
                            : choices.OrderBy(card => Math.Abs(card.Cost - (slot % 5 + 1)))
                                .ThenBy(card => card.Id, StringComparer.Ordinal).First();
                        deck.Add(pick.Id);
                    }
                    lines[i] += FormattableString.Invariant($"{group.Legendary},{hero},{seed},{i},{skill},{policy},{string.Join(" ", offers)},{string.Join(" ", deck)}") + "\n";
                }
            });
            foreach (string line in lines) output.Write(line);
            output.Flush();
        }
    }
}
