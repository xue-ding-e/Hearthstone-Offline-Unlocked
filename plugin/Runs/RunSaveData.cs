using System;
using System.Collections.Generic;
using System.Linq;

public sealed class RunClassWinCount
{
    public string Class;
    public int Bosses, Runs;
}

// What the client wrote to the run mode's server save key, as a run operation.
public enum RunWriteKind { Ignore, ChooseLoot, ChooseTreasure, RunEndSeen, Retire, SelectHeroPower, SelectDeck, SelectMission, SelectClass, SelectTreasure }

public sealed class RunWrite
{
    public RunWriteKind Kind;
    // 0-based option for a choice (the client writes 1-based).
    public int Index, Value;
}

public sealed class RunSelection
{
    public int Mission, Class, HeroPower, StarterDeck, SignatureTreasure;

    internal RunLoadout Resolve(RunChapter chapter, RunDifficulty difficulty, string hero, int heroClass,
        Func<string, int> dbf, RunAdmission admission)
    {
        if (chapter?.Loadouts.Count == 0 || chapter == null) return null;
        if (Mission != 0 && Mission != chapter.Mission(difficulty) || Class != 0 && Class != heroClass)
            throw new InvalidOperationException("Run selection belongs to another chapter or class.");
        var candidates = chapter.Loadouts.Where(loadout => loadout.HeroId == hero
            && (loadout.Difficulty == null || loadout.Difficulty == difficulty)
            && (HeroPower == 0 || RunSaveData.CardValue(loadout.HeroPowerId, dbf) == HeroPower)
            && (StarterDeck == 0 || RunSaveData.DeckValue(loadout.StarterDeckId) == StarterDeck)
            && (SignatureTreasure == 0 || RunSaveData.CardValue(loadout.SignatureTreasureId, dbf) == SignatureTreasure)
            && admission.CanUse(loadout)).ToList();
        if (candidates.Count != 1) throw new InvalidOperationException("Choose an available hero power, starter deck and treasure.");
        return candidates[0];
    }
}

public static class AdventureMissionRules
{
    public static int Kept(int mission, int missionAdventure, int missionMode, int adventure, int mode) =>
        mission > 0 && missionAdventure == adventure && missionMode == mode ? mission : 0;

    public static int ForPlay(int selected, int shown) => selected != 0 ? selected : shown;
}

// The run as the client's Dungeon Crawl display reads it: subkeys of the run mode's server save key (client enum
// GameSaveKeySubkeyId), and the meaning of the subkeys the client writes back. No client types: card and class ids come
// in through functions, so the CI suite `runs` checks the whole projection.
public static class RunSaveData
{
    public const int BossesDefeated = 13, DeckCardList = 14, DeckClass = 15, BossesFoughtList = 18, NextBossFight = 19,
        LootOptionA = 23, LootOptionB = 24, LootOptionC = 25, TreasureOption = 26, IsRunActive = 81, BossLostTo = 100,
        ChosenLoot = 101, ChosenTreasure = 102, NextBossHealth = 123, HeroHealth = 130, SeenRunComplete = 168,
        HeroId = 155, HeroPowerId = 156, FirstTavern = 227, SecondTavern = 228, TotalBossWins = 248, TotalRunWins = 249, ScenarioOverride = 266,
        PowerWingWins = 299, DeckWingWins = 304, HeroWingWins = 309, EnchantSlots = 368, Enchantments = 369,
        Food = 370, ScenarioId = 375, CurrentHeroPower = 376, FinalBossHealth = 439,
        TreasureWingWins = 478, HeroCardDbId = 817, IsRunRetired = 662;
    public const int SelectHeroPower = 236, SelectDeck = 237, SelectMission = 238, SelectClass = 239, SelectTreasure = 443;

    private static readonly int[] ClearKeys = { PowerWingWins, DeckWingWins, HeroWingWins, TreasureWingWins };
    internal static long CardValue(string id, Func<string, int> dbf) => id == null ? 0 : dbf(id);
    internal static int DeckValue(string id) => int.TryParse(id, System.Globalization.NumberStyles.None,
        System.Globalization.CultureInfo.InvariantCulture, out int value) ? value : 0;

    // Per-class boss and run wins (the crowns of the class picker).
    public static readonly IReadOnlyDictionary<string, int[]> ClassWinSubkeys = new Dictionary<string, int[]> {
        { "PALADIN", new[] { 82, 83 } }, { "WARRIOR", new[] { 84, 85 } }, { "DRUID", new[] { 86, 87 } }, { "ROGUE", new[] { 88, 89 } },
        { "SHAMAN", new[] { 90, 91 } }, { "PRIEST", new[] { 92, 93 } }, { "WARLOCK", new[] { 94, 95 } }, { "HUNTER", new[] { 96, 97 } },
        { "MAGE", new[] { 98, 99 } }, { "DEMONHUNTER", new[] { 668, 669 } },
    };

    // Every subkey this projection owns, so a value it no longer sends is cleared, never left stale in the client.
    public static IEnumerable<int> Owned() => new[] { BossesDefeated, DeckCardList, DeckClass, BossesFoughtList, NextBossFight,
        LootOptionA, LootOptionB, LootOptionC, TreasureOption, IsRunActive, BossLostTo, ChosenLoot, ChosenTreasure, NextBossHealth,
        HeroHealth, SeenRunComplete, ScenarioId, HeroCardDbId, IsRunRetired, HeroId, HeroPowerId, FirstTavern, SecondTavern,
        ScenarioOverride, EnchantSlots, Enchantments, Food, CurrentHeroPower, FinalBossHealth }
        .Concat(ClearKeys.SelectMany(key => Enumerable.Range(key, 5))).Concat(ClassWinSubkeys.Values.SelectMany(v => v));

    // run: the stored run, or null before the first. previewFirstBoss: the upcoming Round 1 boss to display on the pre-run
    // screen when no active or unseen-ended run is shown. dbf: a card's database id; classId: a class's TAG_CLASS value;
    // health: a hero card's Health.
    public static IReadOnlyDictionary<int, long[]> Project(RunDefinition definition, RunState run, IEnumerable<RunClassWinCount> wins,
        int playerHealth, Func<string, int> dbf, Func<string, int> classId, Func<string, int> health, string previewFirstBoss = null, IEnumerable<LocalRunChapterProgress> progress = null,
        RunDifficulty difficulty = RunDifficulty.Normal, IReadOnlyList<string> chapterPreviews = null)
    {
        var values = Owned().ToDictionary(subkey => subkey, subkey => new long[0]);
        if (!definition.Enabled) return values;
        long[] Ids(IEnumerable<string> cards) => cards.Select(id => (long)dbf(id)).ToArray();
        long[] Heroes(IEnumerable<string> bosses) => Ids(bosses.Select(id => definition.Boss(id).Hero));
        var classWins = (wins ?? Enumerable.Empty<RunClassWinCount>()).ToList();
        if (definition.UsesClientLoadouts)
        {
            values[TotalBossWins] = new long[] { classWins.Sum(win => (long)win.Bosses) };
            values[TotalRunWins] = new long[] { classWins.Sum(win => (long)win.Runs) };
        }
        foreach (RunClassWinCount win in classWins)
            if (ClassWinSubkeys.TryGetValue(win.Class, out int[] keys))
            {
                values[keys[0]] = new long[] { win.Bosses };
                values[keys[1]] = new long[] { win.Runs };
            }
        var chapters = (progress ?? Enumerable.Empty<LocalRunChapterProgress>()).ToDictionary(row => row.ChapterId);
        foreach (var group in definition.Chapters.GroupBy(chapter => chapter.WingOffset))
        {
            var clears = group.Where(chapter => chapters.ContainsKey(chapter.Id))
                .SelectMany(chapter => chapters[chapter.Id].ClearLoadouts).ToList();
            long[] Distinct(IEnumerable<long> ids) => ids.Where(id => id > 0).Distinct().ToArray();
            int wing = group.Key;
            values[PowerWingWins + wing] = Distinct(clears.Select(row => CardValue(row.HeroPowerId, dbf)));
            values[DeckWingWins + wing] = Distinct(clears.Select(row => (long)DeckValue(row.StarterDeckId)));
            values[HeroWingWins + wing] = Distinct(clears.Select(row => CardValue(row.HeroId, dbf)));
            values[TreasureWingWins + wing] = Distinct(clears.Select(row => CardValue(row.SignatureTreasureId, dbf)));
        }
        var persistent = definition.Chapters.Where(chapter => chapter.PersistBossHealth).OrderBy(chapter => chapter.WingOffset).ToList();
        if (persistent.Count > 0)
        {
            var checkpointHealth = new long[persistent.Max(chapter => chapter.WingOffset) + 1];
            foreach (var chapter in persistent)
            {
                var finalBoss = definition.Boss(chapter.PersistentBossId) ?? definition.Bosses.FirstOrDefault(boss => !boss.TavernHost
                    && (chapter.BossIds == null || chapter.BossIds.Contains(boss.Id))
                    && boss.Rounds.Contains(definition.RoundsFor(chapter.Id).Count));
                checkpointHealth[chapter.WingOffset] = chapters.TryGetValue(chapter.Id, out var row) && row.RemainingBossHealth.HasValue
                    ? row.RemainingBossHealth.Value : finalBoss?.Health ?? 0;
            }
            values[FinalBossHealth] = checkpointHealth;
        }
        // An ended run shows once (the client's run-end sequence); after it was seen — or after a retire, which has no
        // run-end sequence — the display starts over, as with no run.
        if (run?.OnDisplay != true || run.Difficulty != difficulty) run = null;
        values[IsRunActive] = new long[] { run != null && run.Status == RunStatus.Active ? 1 : 0 };
        values[IsRunRetired] = new long[] { 0 };
        values[ChosenLoot] = new long[] { 0 };
        values[ChosenTreasure] = new long[] { 0 };
        if (run == null)
        {
            if (definition.Client.SkipHeroSelect && definition.Classes.Count == 1 && definition.Classes[0].Hero != null)
            {
                RunClassStart start = definition.Classes[0];
                int startHealth = definition.Rounds[0].PlayerHealth > 0 ? definition.Rounds[0].PlayerHealth : definition.BaseHealth;
                values[DeckClass] = new long[] { classId(start.Class) };
                values[HeroCardDbId] = values[HeroId] = new long[] { dbf(start.Hero) };
                values[HeroHealth] = new long[] { startHealth };
                values[DeckCardList] = Ids(start.Deck.Concat(start.StartingPassives ?? Array.Empty<string>()));
            }
            if (chapterPreviews != null)
            {
                values[NextBossFight] = chapterPreviews.Select(id => id == null ? 0L : dbf(definition.Boss(id).Hero)).ToArray();
                var chapter = definition.Chapters[0];
                values[NextBossHealth] = new long[] { definition.RoundsFor(chapter.Id)[0].BossHealth };
            }
            else if (previewFirstBoss != null)
            {
                RunBoss first = definition.Boss(previewFirstBoss);
                values[NextBossFight] = new long[] { dbf(first.Hero) };
                values[NextBossHealth] = new long[] { first.Health > 0 ? first.Health : health(first.Hero) };
            }
            return values;
        }

        values[DeckClass] = new long[] { classId(run.Class) };
        values[HeroCardDbId] = values[HeroId] = new long[] { dbf(run.Hero) };
        if (run.CurrentHeroPowerId != null)
            values[CurrentHeroPower] = values[HeroPowerId] = new[] { CardValue(run.CurrentHeroPowerId, dbf) };
        var slots = run.VisibleSlots.ToArray();
        var enchantments = slots.SelectMany((slot, index) => slot.EnchantmentIds.Select(id => (Position: index + 1, Id: id))).ToList();
        values[EnchantSlots] = enchantments.Select(enchantment => (long)enchantment.Position).ToArray();
        values[Enchantments] = Ids(enchantments.Select(enchantment => enchantment.Id));
        values[Food] = new long[] { run.StartingHealthBonus > 0 ? 1 : 0 };
        var chapterTaverns = definition.Chapter(run.ChapterId)?.Taverns.Where(tavern => !tavern.OnEscape)
            .OrderBy(tavern => tavern.AfterRound).Take(2).ToArray() ?? Array.Empty<RunTavern>();
        for (int i = 0; i < chapterTaverns.Length; i++)
            values[i == 0 ? FirstTavern : SecondTavern] = new long[] { run.CompletedTavernIds.Contains(chapterTaverns[i].Id) ? 1 : 0 };
        // The deck list shows the passive treasures with the cards, as the client itself does when one is chosen; the fights
        // keep them apart (RunEncounter.Passives become the loadout).
        values[DeckCardList] = Ids(slots.Select(slot => slot.CardId));
        // The hero portrait's Health, on the run and on its end screen.
        values[HeroHealth] = new long[] { playerHealth };
        values[BossesDefeated] = Heroes(run.Defeated);
        values[BossesFoughtList] = Heroes(run.BossesFought);
        values[ScenarioId] = new long[] { definition.ScenarioFor(run.ChapterId, run.Difficulty) };
        values[SeenRunComplete] = new long[] { run.RunEndSeen ? 1 : 0 };
        if (run.LostTo != null) values[BossLostTo] = new long[] { dbf(definition.Boss(run.LostTo).Hero) };
        if (run.Status == RunStatus.Active)
        {
            if (run.NextBoss != null)
            {
                RunTavern tavern = definition.Tavern(run.ChapterId, run.PendingTavernId);
                RunBoss boss = definition.Boss(RunEngine.TavernHost(run, tavern) ?? run.NextBoss);
                values[ScenarioOverride] = new long[] { tavern?.Mission(run.Difficulty) ?? 0 };
                values[NextBossFight] = Enumerable.Repeat((long)dbf(boss.Hero), definition.UsesClientLoadouts ? definition.Chapters.Count : 1).ToArray();
                values[NextBossHealth] = new long[] { tavern == null ? RunEngine.EffectiveBossHealth(definition, run, boss, health(boss.Hero))
                    : boss.Health > 0 ? boss.Health : health(boss.Hero) };
                if (tavern == null && boss.PhaseThresholds.Count == 0 && definition.OrdinaryBossHealthOverride != null)
                    values[NextBossHealth][0] = definition.OrdinaryBossHealthOverride(run.Round, difficulty);
                if (definition.BossPhaseHeroResolver != null)
                {
                    int hp = (int)values[NextBossHealth][0];
                    string shown = definition.BossPhaseHeroResolver(boss.Hero, RunEncounterSpec.PhaseAt(hp, boss.PhaseThresholds));
                    values[NextBossFight] = Enumerable.Repeat((long)dbf(shown), definition.Chapters.Count).ToArray();
                }
            }
            if (run.Offer != null && run.Offer.Kind == RunRewardKind.Loot)
            {
                int[] lootKeys = { LootOptionA, LootOptionB, LootOptionC };
                for (int i = 0; i < run.Offer.Options.Count && i < lootKeys.Length; i++)
                {
                    RunOption option = run.Offer.Options[i];
                    // [title card, cards...]: the client shows the title card's name over the bundle and adds the rest.
                    values[lootKeys[i]] = new long[] { option.Title == null ? 0 : dbf(option.Title) }.Concat(Ids(option.Cards)).ToArray();
                }
            }
            else if (run.Offer != null)
                values[TreasureOption] = Ids(run.Offer.Options.Select(o => o.Cards[0]));
        }
        return values;
    }

    public static int SlotAt(RunState run, int position)
    {
        if (run == null || position < 1 || position > run.DeckSlots.Count)
            throw new ArgumentOutOfRangeException(nameof(position));
        return run.VisibleSlots.ElementAt(position - 1).SlotId;
    }

    public static RunWrite Interpret(int subkey, IList<long> values)
    {
        long first = values != null && values.Count == 1 ? values[0] : 0;
        if (subkey == ChosenLoot && first > 0 && first <= int.MaxValue) return new RunWrite { Kind = RunWriteKind.ChooseLoot, Index = (int)first - 1 };
        if (subkey == ChosenTreasure && first > 0 && first <= int.MaxValue) return new RunWrite { Kind = RunWriteKind.ChooseTreasure, Index = (int)first - 1 };
        if (subkey == SeenRunComplete && first == 1) return new RunWrite { Kind = RunWriteKind.RunEndSeen };
        if (subkey == IsRunRetired && first == 1) return new RunWrite { Kind = RunWriteKind.Retire };
        var command = subkey == SelectHeroPower ? RunWriteKind.SelectHeroPower : subkey == SelectDeck ? RunWriteKind.SelectDeck
            : subkey == SelectMission ? RunWriteKind.SelectMission : subkey == SelectClass ? RunWriteKind.SelectClass
            : subkey == SelectTreasure ? RunWriteKind.SelectTreasure : RunWriteKind.Ignore;
        if (command != RunWriteKind.Ignore)
        {
            if (values == null || values.Count > 1 || first < 0 || first > int.MaxValue)
                throw new ArgumentException("Invalid adventure selection.");
            return new RunWrite { Kind = command, Value = (int)first };
        }
        return new RunWrite { Kind = RunWriteKind.Ignore };
    }
}
