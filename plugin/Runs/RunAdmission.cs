using System;
using System.Collections.Generic;
using System.Linq;

// Strict content admission: a start deck, boss, bucket or treasure is offered only when every card it names is playable
// (implemented by the engine and, in the plugin, known to the client). Blocked entries stay in the data with the cards
// that block them, so the report is the engine work list. A run is ready when every round can find a boss and every
// offer the reward schedule makes can show its options.
public sealed class RunBlocked
{
    public string Kind, Id;
    public IReadOnlyList<string> Missing;
}

public sealed class RunAdmission
{
    // Each offer shows this many options (bundles or treasures).
    public const int OfferSize = 3;

    public RunDefinition Definition { get; private set; }
    public IReadOnlyCollection<string> Classes { get; private set; }
    public IReadOnlyCollection<string> Bosses { get; private set; }
    public IReadOnlyCollection<string> Buckets { get; private set; }
    public IReadOnlyCollection<string> PassiveTreasures { get; private set; }
    public IReadOnlyCollection<string> ActiveTreasures { get; private set; }
    public bool BonusChallengeAdmitted { get; private set; }
    public IReadOnlyList<string> MissingExtraCards { get; private set; }
    public IReadOnlyList<RunBlocked> Blocked { get; private set; }
    private IReadOnlyDictionary<string, IReadOnlyList<string>> pools;
    private Func<string, bool> playableCard, loadoutHero;

    public bool CanPlay(string id) => !string.IsNullOrEmpty(id) && playableCard(id);

    internal bool CanUse(RunLoadout loadout) => loadoutHero(loadout.HeroId)
        && (loadout.HeroPowerId == null || CanPlay(loadout.HeroPowerId))
        && (loadout.SignatureTreasureId == null || CanPlay(loadout.SignatureTreasureId))
        && (loadout.Deck == null || loadout.Deck.All(CanPlay));

    // The cards a bundle of this bucket draws from: its list, and for a class-pool bucket also every playable Wild collectible
    // card of its class (the classCards source given to Evaluate; none when it was not given).
    public IReadOnlyList<string> Pool(RunBucket bucket) =>
        pools.TryGetValue(bucket.Id, out var pool) ? pool : bucket.Cards;

    // playable: the engine implements the card and the client can show it. labelled: the client can show the card; used for
    // display-only cards (a loot bucket's title card), which never enter play.
    // classCards: the deckable Wild collectible card ids of a class (CardClass name; the shipped source is
    // RunClassCards.ClassCards), for class-pool buckets.
    public static RunAdmission Evaluate(RunDefinition definition, Func<string, bool> playable, Func<string, bool> labelled,
        Func<string, IEnumerable<string>> classCards = null)
    {
        if (definition == null) throw new ArgumentNullException(nameof(definition));
        if (playable == null) throw new ArgumentNullException(nameof(playable));
        if (labelled == null) throw new ArgumentNullException(nameof(labelled));
        var verdicts = new Dictionary<string, bool>(StringComparer.Ordinal);
        bool Playable(string id)
        {
            bool verdict;
            if (!verdicts.TryGetValue(id, out verdict)) verdicts[id] = verdict = playable(id);
            return verdict;
        }
        var blocked = new List<RunBlocked>();
        HashSet<string> Admit(string kind, IEnumerable<KeyValuePair<string, IEnumerable<string>>> entries, Func<string, string> label = null)
        {
            var admitted = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in entries)
            {
                string title = label == null ? null : label(entry.Key);
                var missing = entry.Value.Where(id => !Playable(id))
                    .Concat(title != null && !labelled(title) ? new[] { title } : new string[0])
                    .Distinct().OrderBy(id => id, StringComparer.Ordinal).ToList();
                if (missing.Count == 0) admitted.Add(entry.Key);
                else blocked.Add(new RunBlocked { Kind = kind, Id = entry.Key, Missing = missing });
            }
            return admitted;
        }
        KeyValuePair<string, IEnumerable<string>> Entry(string id, IEnumerable<string> cards) =>
            new KeyValuePair<string, IEnumerable<string>>(id, cards);

        var pools = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach (RunBucket bucket in definition.Buckets)
        {
            if (bucket.ClassPool)
                pools[bucket.Id] = bucket.Cards.Concat((classCards?.Invoke(bucket.Class) ?? new string[0]).Where(Playable))
                    .Distinct(StringComparer.Ordinal).ToList();
            else if (definition.DistinctLootCards)
            {
                var playableCards = bucket.Cards.Where(Playable).Distinct(StringComparer.Ordinal).ToList();
                pools[bucket.Id] = playableCards.Count >= OfferSize ? (IReadOnlyList<string>)playableCards : bucket.Cards;
            }
        }

#if ENGINE_SOURCE
        foreach (RunBucket bucket in definition.Buckets.Where(b => b.SampleDistinct))
            pools[bucket.Id] = HeistCatalog.Bundle(bucket, Playable);
#endif
        var bucketIds = Admit("bucket", definition.Buckets.Where(b => !b.SampleDistinct).Select(b =>
            Entry(b.Id, definition.DistinctLootCards && pools.TryGetValue(b.Id, out var pool) ? pool : b.Cards)),
            id => definition.Bucket(id).Title);
        foreach (RunBucket bucket in definition.Buckets.Where(b => b.SampleDistinct))
        {
            if (labelled(bucket.Title) && pools.TryGetValue(bucket.Id, out var pool) && pool.Count >= OfferSize)
                bucketIds.Add(bucket.Id);
            else blocked.Add(new RunBlocked { Kind = "bucket", Id = bucket.Id,
                Missing = new[] { "title or three distinct playable cards" } });
        }

        var bonusCards = definition.BonusChallenge == null ? new List<string>()
            : definition.BonusChallenge.AllCards().Where(id => !Playable(id)).Distinct().OrderBy(id => id, StringComparer.Ordinal).ToList();
        if (definition.BonusChallenge != null && bonusCards.Count > 0)
            blocked.Add(new RunBlocked { Kind = "bonus", Id = "bonus", Missing = bonusCards });
        var extraMissing = (definition.ExtraCards ?? Array.Empty<string>())
            .Concat(definition.Rounds.Concat(definition.Chapters.SelectMany(c => c.Rounds ?? Array.Empty<RunRound>()))
                .SelectMany(r => r.DeckGrants ?? Array.Empty<string>()))
            .Concat(definition.Chapters.Select(c => c.Twist).Where(id => id != null))
            .Where(id => !Playable(id))
            .Distinct().OrderBy(id => id, StringComparer.Ordinal).ToList();
        if (extraMissing.Count > 0)
            blocked.Add(new RunBlocked { Kind = "extra", Id = "extra", Missing = extraMissing });

        // Campaigns can use data-only hero portraits. Their powers are admitted separately.
        bool cardPortraits = definition.UsesCardPortraits;
        bool classPortraits = definition.UsesClientLoadouts || cardPortraits;
        bool BossPortrait(RunBoss boss) => boss.HeistDeck || (cardPortraits && !boss.TavernHost);
        var classStarts = definition.Classes.Select(c => Entry(c.Class,
            c.AllCards().Where(id => !classPortraits || id != c.Hero)));
        var bossStarts = definition.Bosses.Select(b => Entry(b.Id,
            b.AllCards().Where(id => !BossPortrait(b) || id != b.Hero)));

        return new RunAdmission {
            Definition = definition,
            pools = pools,
            playableCard = playable,
            loadoutHero = id => definition.UsesClientLoadouts
                ? definition.Classes.Any(start => start.Hero == id) && labelled(id)
                : cardPortraits ? labelled(id) : !string.IsNullOrEmpty(id) && playable(id),
            Classes = Admit("class", classStarts, cls => classPortraits ? definition.ClassStart(cls).Hero : null),
            Bosses = Admit("boss", bossStarts,
                id => cardPortraits || definition.Boss(id).HeistDeck ? definition.Boss(id).Hero : null),
            Buckets = bucketIds,
            PassiveTreasures = Admit("passive", definition.PassiveTreasures.Select(t => Entry(t, new[] { t }))),
            ActiveTreasures = Admit("active", definition.ActiveTreasures.Select(t => Entry(t, new[] { t }))),
            BonusChallengeAdmitted = bonusCards.Count == 0,
            MissingExtraCards = extraMissing,
            Blocked = blocked,
        };
    }

    public bool IsReady => Problems().Count == 0;

    // Why the run cannot be offered yet; empty when it can.
    public IReadOnlyList<string> Problems()
    {
        var problems = new List<string>();
        foreach (RunClassStart start in Definition.Classes)
            if (!Classes.Contains(start.Class)) problems.Add("class " + start.Class + ": start deck is not playable");
        foreach (var chapter in Definition.Chapters.DefaultIfEmpty())
        {
            foreach (var round in chapter?.Rounds ?? Definition.Rounds)
                foreach (var start in Definition.Classes)
                    if (!Definition.BossesFor(chapter?.Id, round.Number).Any(b => Bosses.Contains(b.Id) && b.MatchesClass(start.Class)))
                        problems.Add("round " + round.Number + " (" + start.Class + "): no admitted boss");
            if (chapter == null) continue;
            foreach (var tavern in chapter.Taverns)
                if (!Bosses.Contains(tavern.HostBossId) || tavern.AlternateHostBossId != null && !Bosses.Contains(tavern.AlternateHostBossId)) problems.Add("tavern " + tavern.Id + ": no admitted host");
            foreach (var loadout in chapter.Loadouts)
                if (!CanUse(loadout)) problems.Add(chapter.Id + ": unavailable loadout for " + loadout.HeroId);
        }
        var schedules = Definition.Chapters.Select(c => c.Rounds ?? Definition.Rounds).DefaultIfEmpty(Definition.Rounds);
        var kinds = schedules.SelectMany(rounds => rounds).SelectMany(r => r.Rewards).Distinct().ToList();
        if (kinds.Contains(RunRewardKind.Loot))
            foreach (RunClassStart start in Definition.Classes)
            {
                int count = Definition.Buckets.Count(b => b.Class == start.Class && Buckets.Contains(b.Id));
                if (count < OfferSize) problems.Add("class " + start.Class + ": " + count + " admitted loot buckets, needs " + OfferSize);
            }
        // Only a picked, nonrepeatable treasure shrinks its pool. Reserve enough options for the last offer.
        int passiveOffers = schedules.Max(rounds => rounds.Sum(r => r.Rewards.Count(k => k == RunRewardKind.PassiveTreasure)));
        int activeOffers = schedules.Max(rounds => rounds.Sum(r => r.Rewards.Count(k => k == RunRewardKind.ActiveTreasure)));
        int nonrepeatable = PassiveTreasures.Count(id => !Definition.RepeatablePassives.Contains(id));
        int passiveNeeded = passiveOffers == 0 ? 0 : OfferSize + Math.Min(nonrepeatable, passiveOffers - 1);
        int activeNeeded = activeOffers == 0 ? 0 : OfferSize + activeOffers - 1;
        var locked = new HashSet<string>(Definition.LockedTreasures ?? Array.Empty<string>(), StringComparer.Ordinal);
        if (Definition.PassiveTreasuresByClass == null)
        {
            int unlocked = PassiveTreasures.Count(t => !locked.Contains(t));
            if (unlocked < passiveNeeded) problems.Add(unlocked + " admitted passive treasures, needs " + passiveNeeded);
        }
        else
            foreach (RunClassStart start in Definition.Classes)
            {
                int unlocked = Definition.PassiveTreasuresFor(start.Class).Count(t => PassiveTreasures.Contains(t) && !locked.Contains(t));
                if (unlocked < passiveNeeded) problems.Add("class " + start.Class + ": " + unlocked + " admitted passive treasures, needs " + passiveNeeded);
            }
        if (Definition.ActiveTreasuresByClass == null)
        {
            int unlocked = ActiveTreasures.Count(t => !locked.Contains(t));
            if (unlocked < activeNeeded) problems.Add(unlocked + " admitted active treasures, needs " + activeNeeded);
        }
        else
            foreach (RunClassStart start in Definition.Classes)
            {
                int unlocked = Definition.ActiveTreasuresFor(start.Class).Count(t => ActiveTreasures.Contains(t) && !locked.Contains(t));
                if (unlocked < activeNeeded) problems.Add("class " + start.Class + ": " + unlocked + " admitted active treasures, needs " + activeNeeded);
            }
        if (!BonusChallengeAdmitted) problems.Add("bonus challenge is not playable");
        if (MissingExtraCards.Count > 0) problems.Add("extra cards missing: " + string.Join(", ", MissingExtraCards));
        if (Definition.RequiresFullAdmission)
            foreach (var group in Blocked.Where(entry => entry.Kind == "boss" || entry.Kind == "bucket" ||
                (!Definition.UsesClientLoadouts && (entry.Kind == "passive" || entry.Kind == "active"))).GroupBy(entry => entry.Kind))
                problems.Add(group.Count() + " blocked " + group.Key + " entries");
        return problems;
    }

    // Human-readable coverage: admitted counts, then each blocked entry with the cards that block it.
    public IReadOnlyList<string> Report()
    {
        var lines = new List<string> {
            Definition.Id + " v" + Definition.Version + ": classes " + Classes.Count + "/" + Definition.Classes.Count
                + ", bosses " + Bosses.Count + "/" + Definition.Bosses.Count + ", buckets " + Buckets.Count + "/" + Definition.Buckets.Count
                + ", passive treasures " + PassiveTreasures.Count + "/" + Definition.PassiveTreasures.Count
                + ", active treasures " + ActiveTreasures.Count + "/" + Definition.ActiveTreasures.Count,
        };
        foreach (RunBlocked entry in Blocked)
            lines.Add("  blocked " + entry.Kind + " " + entry.Id + ": " + string.Join(", ", entry.Missing));
        foreach (string problem in Problems()) lines.Add("  not ready: " + problem);
        return lines;
    }
}
