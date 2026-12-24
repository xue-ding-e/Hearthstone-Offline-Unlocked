using System;
using System.Collections.Generic;
using System.Linq;

// A boss fight under way: its id (settled with ResolveRunFight) and what to stage.
public sealed class LocalRunFight
{
    public string Id;
    public RunEncounter Encounter;
}

// A bonus challenge fight under way (e.g. Hagatha Finale).
public sealed class LocalBonusFight
{
    public string Id;
    public EncounterSpec Spec;
}

internal readonly struct RunFightXp
{
    internal readonly string Hero, PetFamily;
    internal readonly int ClassXpBefore, ClassXpAfter, PetXpBefore, PetXpAfter;

    internal RunFightXp(string hero, int classXpBefore, int classXpAfter, string petFamily, int petXpBefore, int petXpAfter)
    {
        Hero = hero;
        ClassXpBefore = classXpBefore;
        ClassXpAfter = classXpAfter;
        PetFamily = petFamily;
        PetXpBefore = petXpBefore;
        PetXpAfter = petXpAfter;
    }
}

// Run modes on the save (plugin/Runs drives the rules; LocalProfile.cs stores LocalRunSlot). Each operation is one commit:
// the run, the fight marker, XP, the class tallies and the end-of-run reward move together or not at all. Run fights
// never touch the match ledger, ladder or quests. Full clears can grant Dungeon Run feats. Plugin-only half, like LocalProfileNpcWorld.cs: the
// test projects that link LocalProfile.cs do not compile plugin/Runs.
public sealed partial class LocalProfile
{

    // Gates are independent of profile deserialization: a paused slot still participates in every
    // snapshot, migration and rollback. The caller can never mutate or acknowledge it through a stale UI.
    private LocalRunSlot VisibleSlot(RunDefinition definition, RunDifficulty difficulty = RunDifficulty.Normal) => definition?.Enabled == true
        ? data.Runs?.FirstOrDefault(s => s.Definition == definition.Id && s.Difficulty == difficulty) : null;

    // Run feats follow the shipped definition of their mode (LocalProfileAchievements.cs): paused, or not shipped, hides them.
    // Asked while a save opens. Shipped run data that fails to load breaks the run modes (loudly, where they open), not the
    // save: the feats then stay as they were before the pause switch existed.
    static partial void QueryRunModePaused(string mode, ref bool paused)
    {
        IReadOnlyList<RunDefinition> catalog;
        try { catalog = RunCatalog.All; }
        catch (Exception) { paused = false; return; }
        paused = catalog.FirstOrDefault(d => d.Id == mode)?.Enabled != true;
    }

    private static IReadOnlyCollection<string> Cleared(LocalRunSlot slot) =>
        slot?.ChapterProgress.Where(row => row.Cleared).Select(row => row.ChapterId).ToArray();

    internal bool ChapterCleared(RunDefinition definition, string id, RunDifficulty difficulty = RunDifficulty.Normal) =>
        VisibleSlot(definition, difficulty)?.ChapterProgress.Any(row => row.ChapterId == id && row.Cleared) == true;

    internal IReadOnlyList<LocalRunChapterProgress> RunChapterProgress(RunDefinition definition, RunDifficulty difficulty) =>
        VisibleSlot(definition, difficulty)?.ChapterProgress.Select(row => row.Copy()).ToList() ?? new List<LocalRunChapterProgress>();

    internal long RunCounter(RunDefinition definition, RunDifficulty difficulty, string heroId, string counterId) =>
        VisibleSlot(definition, difficulty)?.Counters.FirstOrDefault(row => row.HeroId == heroId && row.CounterId == counterId)?.Value ?? 0;

    private static long RunProgress(RunDefinition definition, LocalRunSlot slot, string hero, string key)
    {
        if (slot == null) return 0;
        if (definition?.HeroChapterClearsCounterId != null && key == definition.HeroChapterClearsCounterId)
            return slot.ChapterProgress.Count(row => definition.Chapter(row.ChapterId)?.ExcludeFromHeroChapterClears != true
                && row.ClearLoadouts.Any(clear => clear.HeroId == hero));
        return slot.Counters.FirstOrDefault(row => row.HeroId == hero && row.CounterId == key)?.Value ?? 0;
    }

    internal long RunProgress(RunDefinition definition, RunDifficulty difficulty, string hero, string key) =>
        RunProgress(definition, VisibleSlot(definition, difficulty), hero, key);

    internal bool CanPlayRunScenario(RunDefinition definition, int scenario, RunDifficulty difficulty = RunDifficulty.Normal) =>
        CanPlayRunScenario(definition, scenario, VisibleSlot(definition, difficulty), RunOf(definition, difficulty),
            difficulty, Cleared(VisibleSlot(definition)));

    // Usable returns null for both obsolete and newer definitions. Keep an active chapter or unseen
    // banner from a newer build, or an unknown chapter at the same version, until its definition returns.
    // Older versions and retired or acknowledged runs can be replaced without losing the slot's clears.
    private static bool CanPlayRunScenario(RunDefinition definition, int scenario, LocalRunSlot slot, RunState run,
        RunDifficulty difficulty, IReadOnlyCollection<string> normalCleared)
    {
        LocalRunRecord stored = slot?.Run;
        if (stored?.ChapterId != null && (stored.Status == "Active" || (stored.Status != "Retired" && !stored.RunEndSeen))
            && (stored.DefinitionVersion > definition.Version || (stored.DefinitionVersion == definition.Version
                && !definition.Chapters.Any(chapter => chapter.Id == stored.ChapterId))))
            return false;
        return definition.CanPlay(scenario, run, Cleared(slot), difficulty, normalCleared);
    }

    // Only a compatible run can be continued. StartRun separately checks whether it can be replaced.
    internal RunState RunOf(RunDefinition definition, RunDifficulty difficulty = RunDifficulty.Normal)
    {
        var slot = VisibleSlot(definition, difficulty);
        RunState state = Usable(definition, slot);
        if (state != null) state.UnlockedTreasures = (slot.UnlockedTreasures ?? new List<string>()).ToList();
        return state;
    }

    internal bool RunFightUnderway(RunDefinition definition, RunDifficulty difficulty = RunDifficulty.Normal) =>
        VisibleSlot(definition, difficulty) is LocalRunSlot slot && (slot.FightId != null || slot.BonusFightId != null);

    internal bool BonusChallengeUnlocked(RunDefinition definition) =>
        definition?.IsBonusUnlocked(cls => VisibleSlot(definition)?.Wins.FirstOrDefault(w => w.Class == cls)?.Runs ?? 0) == true;

    internal bool BonusChallengeDefeated(RunDefinition definition) =>
        VisibleSlot(definition)?.BonusDefeated == true;

    internal bool BonusFightUnderway(RunDefinition definition) =>
        VisibleSlot(definition)?.BonusFightId != null;

    internal IReadOnlyList<string> UnlockedRunTreasures(RunDefinition definition, RunDifficulty difficulty = RunDifficulty.Normal) =>
        VisibleSlot(definition, difficulty)?.UnlockedTreasures.ToList() ?? new List<string>();

    internal IReadOnlyList<LocalRunClassWins> RunWins(RunDefinition definition, RunDifficulty difficulty = RunDifficulty.Normal) =>
        (VisibleSlot(definition, difficulty)?.Wins ?? new List<LocalRunClassWins>())
            .Select(w => new LocalRunClassWins { Class = w.Class, Bosses = w.Bosses, Runs = w.Runs }).ToList();

    // A new run. Refused while a ladder match or a run fight is pending, or while this mode's run is still active.
    internal RunState StartRun(RunEngine engine, string cls, string hero, long seed, int? scenario = null, RunLoadout loadout = null, IReadOnlyList<string> starterDeck = null) => CommitChange(next =>
    {
        RequireIdle(next);
        RunDefinition definition = engine.Definition;
        LocalRunSlot slot = Slot(next, definition, true, engine.Difficulty);
        RunState current = Usable(definition, slot);
        if (current?.Status == RunStatus.Active) throw new InvalidOperationException("A run of " + definition.Id + " is already active.");
        int mission = scenario ?? definition.FirstScenario(engine.Difficulty);
        var normal = next.Runs.FirstOrDefault(row => row.Definition == definition.Id && row.Difficulty == RunDifficulty.Normal);
        if (!CanPlayRunScenario(definition, mission, slot, current, engine.Difficulty, Cleared(normal)))
            throw new InvalidOperationException(definition.Id + ": this chapter is not available.");
        string chapterId = definition.ChapterFor(mission)?.Id;
        var progress = definition.Chapter(chapterId)?.PersistBossHealth == true
            ? slot.ChapterProgress.FirstOrDefault(row => row.ChapterId == chapterId) : null;
        Func<string, string, long> unlockProgress = (heroId, key) => RunProgress(definition, slot, heroId, key);
        RunState state = engine.Start(cls, hero, seed, slot.UnlockedTreasures, chapterId, loadout, progress,
            Cleared(slot), unlockProgress, starterDeck);
        MarkDebugRun(engine, state);
        slot.Run = ToRecord(state);
        return state;
    });

    // Marks the next boss fight as under way and returns what to stage; the match's result goes to ResolveRunFight.
    internal LocalRunFight BeginRunFight(RunEngine engine) => CommitChange(next =>
    {
        RequireIdle(next);
        LocalRunSlot slot = Slot(next, engine.Definition, false, engine.Difficulty);
        RunState state = Usable(engine.Definition, slot);
        if (state == null) throw new InvalidOperationException("No run of " + engine.Definition.Id + " to continue.");
        Func<string, string, long> unlockProgress = (heroId, key) => RunProgress(engine.Definition, slot, heroId, key);
        RunEncounter encounter = engine.NextEncounter(state, unlockProgress);
        slot.FightId = Guid.NewGuid().ToString();
        return new LocalRunFight { Id = slot.FightId, Encounter = encounter };
    });

    // A staging failure rolls back only the marker created by that start.
    internal void CancelRunFight(RunDefinition definition, string fightId, RunDifficulty difficulty = RunDifficulty.Normal) => CommitChange(next =>
    {
        var slot = Slot(next, definition, false, difficulty);
        if (slot != null && slot.FightId == fightId) slot.FightId = null;
        return 0;
    });

    // The fight's result: the run moves on (or ends), the marker clears and a win counts for the run's class. A won run
    // that completes the mode's every-class set grants its card backs (owned at once, presented later in the client). A run
    // that ends here with at least one boss defeated pays its end-of-run reward in this same commit.
    internal RunState ResolveRunFight(RunEngine engine, string fightId, RunFightResult result, IReadOnlyList<string> deckAdditions = null) =>
        ResolveRunFight(engine, fightId, result, out _, deckAdditions);

    internal RunState ResolveRunFight(RunEngine engine, string fightId, RunFightResult result, out RunFightXp xp,
        IReadOnlyList<string> deckAdditions = null, IReadOnlyList<string> passiveRemovals = null, bool conceded = false, bool debugFight = false,
        int? remainingBossHealth = null, IReadOnlyList<RunDeckEdit> edits = null,
        IReadOnlyDictionary<string, long> counterDeltas = null)
    {
        var settled = CommitChange(next =>
        {
            LocalRunSlot slot = Slot(next, engine.Definition, false, engine.Difficulty);
            if (slot == null || slot.FightId == null || slot.FightId != fightId) throw new InvalidOperationException("No matching run fight.");
            RunState state = Usable(engine.Definition, slot) ?? throw new InvalidOperationException("The run under way no longer fits its definition.");
            state.UnlockedTreasures = slot.UnlockedTreasures.ToList();
            int round = state.Round;
            bool bossFight = state.PendingTavernId == null;
            string bossId = state.NextBoss;
            var chapter = engine.Definition.Chapter(state.ChapterId);
            bool excludedChapter = chapter?.ExcludeFromHeroChapterClears == true;
            // Non-combat outcomes and excluded chapters award no hero unlock counters when the campaign opts in.
            if (engine.Definition.SuppressNonCombatCounters
                && (!bossFight || excludedChapter || result == RunFightResult.Escaped || result == RunFightResult.Tied))
                counterDeltas = null;
            bool awardXp = bossFight && result != RunFightResult.Escaped
                && (!engine.Definition.ExcludeTiesFromXp || result != RunFightResult.Tied);
            engine.ResolveFight(state, result, deckAdditions, passiveRemovals, edits, Cleared(slot));
            if (bossFight && engine.Definition.Chapter(state.ChapterId)?.Checkpoints(bossId) == true)
            {
                if (result == RunFightResult.Won)
                {
                    var row = ProgressFor(slot, state.ChapterId);
                    if (row.CheckpointBossId == bossId)
                    {
                        row.CheckpointBossId = null;
                        row.RemainingBossHealth = null;
                    }
                }
                else if (result != RunFightResult.Interrupted && remainingBossHealth is int hp
                    && (engine.Definition.ClampCheckpointHealth || hp > 0 && hp <= engine.Definition.Boss(bossId).Health))
                {
                    var row = ProgressFor(slot, state.ChapterId);
                    row.CheckpointBossId = bossId;
                    row.RemainingBossHealth = engine.Definition.ClampCheckpointHealth
                        ? Math.Max(1, Math.Min(row.RemainingBossHealth ?? engine.Definition.Boss(bossId).Health, hp)) : hp;
                }
                LoadCheckpoint(state, slot);
            }
            if (result != RunFightResult.Interrupted)
            {
                MarkDebugRun(engine, state, debugFight);
                if (counterDeltas != null)
                    foreach (var delta in counterDeltas)
                    {
                        AddRunCounter(slot, state.Hero, delta.Key, delta.Value);
                    }
            }
            if (bossFight && result == RunFightResult.Won)
            {
                foreach (string unlocked in state.UnlockedTreasures)
                    if (!slot.UnlockedTreasures.Contains(unlocked)) slot.UnlockedTreasures.Add(unlocked);
                LocalRunClassWins wins = slot.Wins.FirstOrDefault(w => w.Class == state.Class);
                if (wins == null) slot.Wins.Add(wins = new LocalRunClassWins { Class = state.Class });
                wins.Bosses++;
                if (!excludedChapter && engine.Definition.BossWinCounterId != null)
                    AddRunCounter(slot, state.Hero, engine.Definition.BossWinCounterId, 1);
                if (state.Status == RunStatus.Won)
                {
                    if (state.ChapterId != null)
                    {
                        var row = ProgressFor(slot, state.ChapterId);
                        row.Cleared = true;
                        row.CheckpointBossId = null;
                        row.RemainingBossHealth = null;
                        LoadCheckpoint(state, slot);
                        var loadout = new LocalRunClearLoadout { HeroId = state.Hero, HeroPowerId = state.SelectedHeroPowerId,
                            StarterDeckId = state.StarterDeckId, SignatureTreasureId = state.SignatureTreasureId };
                        if (!row.ClearLoadouts.Any(clear => clear.Key == loadout.Key)) row.ClearLoadouts.Add(loadout);
                    }
                    wins.Runs++;
                    if (state.DebugRun) wins.DebugRuns++;
                    if (!excludedChapter && engine.Definition.ChapterClearCounterId != null)
                        AddRunCounter(slot, state.Hero, engine.Definition.ChapterClearCounterId, 1);
                    foreach (int back in engine.Definition.EarnedCardBacks(cls => slot.Wins.FirstOrDefault(w => w.Class == cls)?.Runs ?? 0))
                        if (!slot.CardBacks.Contains(back))
                        {
                            slot.CardBacks.Add(back);
                            slot.UnshownCardBacks.Add(back);
                            if (!next.OwnedCardBacks.Contains(back)) next.OwnedCardBacks.Add(back);
                        }
                }
            }
            slot.FightId = null;
            slot.Run = ToRecord(state);
            if (state.Status == RunStatus.Won && slot.Definition == DungeonRunAchievements.Mode && !state.DebugRun)
                GrantDungeonRunFeats(next, UnclaimedDungeonRunFeats(next, slot));
            if (state.Status == RunStatus.Won && slot.Definition == MonsterHuntAchievements.Mode && !state.DebugRun)
                GrantMonsterHuntFeats(next, UnclaimedMonsterHuntFeats(next, slot));
            if (state.Status == RunStatus.Won && SoloBrawlAchievements.IsMode(slot.Definition) && !state.DebugRun)
                GrantSoloBrawlFeats(next, UnclaimedSoloBrawlFeats(next));
            if (state.Status != RunStatus.Active) PayRunReward(next, slot, state, engine.Definition);
            // Commit grants Core and class rewards from this updated snapshot before saving it.
            return (State: state, Xp: awardXp
                ? AwardRunFightXp(next, state.Hero, state.Class, round, result, conceded) : default);
        });
        xp = settled.Xp;
        return settled.State;
    }

    private static void AddRunCounter(LocalRunSlot slot, string hero, string key, long amount)
    {
        if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount));
        if (amount == 0) return;
        var counter = slot.Counters.FirstOrDefault(row => row.HeroId == hero && row.CounterId == key);
        if (counter == null) slot.Counters.Add(counter = new LocalRunCounter { HeroId = hero, CounterId = key });
        counter.Value = checked(counter.Value + amount);
    }

    internal LocalBonusFight BeginBonusFight(RunEngine engine) => CommitChange(next =>
    {
        RequireIdle(next);
        RunBonusChallenge bonus = engine.Definition.BonusChallenge ?? throw new InvalidOperationException(engine.Definition.Id + " has no bonus challenge.");
        if (!engine.Admission.IsReady && !engine.AllowIncomplete)
            throw new InvalidOperationException(engine.Definition.Id + " is not ready: " + string.Join("; ", engine.Admission.Problems()));
        if (!engine.Admission.BonusChallengeAdmitted && !engine.AllowIncomplete)
            throw new InvalidOperationException(engine.Definition.Id + " bonus challenge is not playable.");
        LocalRunSlot slot = Slot(next, engine.Definition, false, engine.Difficulty);
        if (slot == null || !engine.Definition.IsBonusUnlocked(cls => slot.Wins.FirstOrDefault(w => w.Class == cls)?.Runs ?? 0))
            throw new InvalidOperationException("The bonus challenge is not unlocked yet.");
        slot.BonusFightId = Guid.NewGuid().ToString();
        return new LocalBonusFight { Id = slot.BonusFightId, Spec = bonus.ToBonusSpec(engine.Definition) };
    });

    internal void CancelBonusFight(RunDefinition definition, string fightId) => CommitChange(next =>
    {
        var slot = Slot(next, definition, false);
        if (slot != null && slot.BonusFightId == fightId) slot.BonusFightId = null;
        return 0;
    });

    internal bool ResolveBonusFight(RunEngine engine, string fightId, RunFightResult result, bool conceded = false, bool debugFight = false) =>
        ResolveBonusFight(engine, fightId, result, out _, conceded, debugFight);

    internal bool ResolveBonusFight(RunEngine engine, string fightId, RunFightResult result, out RunFightXp xp,
        bool conceded = false, bool debugFight = false)
    {
        var settled = CommitChange(next =>
        {
            LocalRunSlot slot = Slot(next, engine.Definition, false, engine.Difficulty);
            if (slot == null || slot.BonusFightId == null || slot.BonusFightId != fightId)
                throw new InvalidOperationException("No matching bonus fight.");
            RunBonusChallenge bonus = engine.Definition.BonusChallenge ?? throw new InvalidOperationException(engine.Definition.Id + " has no bonus challenge.");
            slot.BonusFightId = null;
            bool isDebug = debugFight || (engine.AllowIncomplete && !engine.Admission.IsReady);
            if (result == RunFightResult.Won)
            {
                if (!slot.BonusDefeated)
                {
                    slot.BonusDefeated = true;
                    slot.BonusDebugWin = isDebug;
                }
                else if (!isDebug)
                    slot.BonusDebugWin = false;
                foreach (int back in engine.Definition.EarnedBonusCardBacks(true))
                    if (!slot.CardBacks.Contains(back))
                    {
                        slot.CardBacks.Add(back);
                        slot.UnshownCardBacks.Add(back);
                        if (!next.OwnedCardBacks.Contains(back)) next.OwnedCardBacks.Add(back);
                    }
                if (!isDebug && slot.Definition == MonsterHuntAchievements.Mode)
                    GrantMonsterHuntFeats(next, UnclaimedMonsterHuntFeats(next, slot));
            }
            return (Won: slot.BonusDefeated, Xp: AwardRunFightXp(next, bonus.Hero, bonus.HeroClass, engine.Definition.Rounds.Count, result, conceded));
        });
        xp = settled.Xp;
        return settled.Won;
    }

    private static RunFightXp AwardRunFightXp(LocalProfileData next, string hero, string heroClass, int round, RunFightResult result, bool conceded)
    {
        var award = RunRewardTable.Rewards().FightXp(round, result, conceded);
        GrindTier tier = GrindTiers.Find(next.GrindTier);
        string xpHero = next.ClassXp.Any(row => row.Hero == hero) ? hero : LocalCoreProgression.HeroForClass(heroClass);
        var progress = xpHero == null ? null : next.ClassXp.SingleOrDefault(row => row.Hero == xpHero);
        int classBefore = progress?.Xp ?? 0;
        if (progress != null) progress.Xp = checked(classBefore + tier.ClassXp(award.Hero));

        string family = LocalShop.Default.PetFamily(next.SelectedPet);
        var pet = next.PetProgress.SingleOrDefault(row => row.Pet == family);
        int petBefore = pet?.Xp ?? 0;
        if (pet != null)
        {
            int gain = PetXpPolicy.ScaleXp(GrindTiers.Scale(award.Pet, tier.ClassXpScale), PetXpPolicy.Current.PacingPercent);
            pet.Xp = LocalShop.PetXpAfter(petBefore, gain, LocalShop.Default.PetXpCap(family));
            pet.RunXp += pet.Xp - petBefore;
        }
        return new RunFightXp(xpHero ?? hero, classBefore, progress?.Xp ?? 0, pet?.Pet, petBefore, pet?.Xp ?? 0);
    }

    internal RunState ChooseRunReward(RunEngine engine, int index) => ChangeRun(engine, state =>
    {
        engine.Choose(state, index);
        MarkDebugRun(engine, state);
    });

    // A resumed run can be using a different admission check than the one it started with.
    private static void MarkDebugRun(RunEngine engine, RunState state, bool debugFight = false)
    {
        if (!state.DebugRun && (debugFight || engine.AllowIncomplete && !engine.Admission.IsReady))
            state.DebugRun = true;
    }

    internal RunState RetireRun(RunEngine engine) => ChangeRun(engine, engine.Retire, true);
    internal RunState MarkRunEndSeen(RunEngine engine) => ChangeRun(engine, engine.MarkRunEndSeen);

    // Card backs the mode granted that the client has not presented yet.
    internal IReadOnlyList<int> UnshownRunCardBacks(RunDefinition definition, RunDifficulty difficulty = RunDifficulty.Normal) =>
        VisibleSlot(definition, difficulty)?.UnshownCardBacks.ToList() ?? new List<int>();

    internal void MarkRunCardBacksShown(RunDefinition definition, IEnumerable<int> shownBacks, RunDifficulty difficulty = RunDifficulty.Normal) => CommitChange(next =>
    {
        LocalRunSlot slot = Slot(next, definition, false, difficulty);
        var shown = new HashSet<int>(shownBacks ?? Enumerable.Empty<int>());
        slot?.UnshownCardBacks.RemoveAll(back => shown.Contains(back));
        return 0;
    });

    // Run rewards the mode paid that the client has not presented yet (#27), oldest first. The grant already happened with
    // the run's end; a receipt that survives a reload (the game closed before its popup) is presented on the next launch.
    internal IReadOnlyList<LocalRunRewardReceipt> UnshownRunRewards(RunDefinition definition, RunDifficulty difficulty = RunDifficulty.Normal) =>
        (VisibleSlot(definition, difficulty)?.RunRewards ?? new List<LocalRunRewardReceipt>())
            .Where(receipt => receipt != null && !receipt.Shown).Select(Copy).ToList();

    // A chooser selection is only a highlighted adventure. Any visible mode can still owe a popup on that screen.
    internal RunDefinition NextRunReward(IEnumerable<RunDefinition> visible, RunDefinition selected, bool chooser,
        bool bonusChallenge, Func<int, bool> canDisplayCardBack, RunDifficulty difficulty = RunDifficulty.Normal)
    {
        foreach (var definition in visible)
        {
            if (!chooser && definition != selected) continue;
            if (UnshownRunRewards(definition, difficulty).Count == 0 && !UnshownRunCardBacks(definition, difficulty).Any(canDisplayCardBack)) continue;
            var run = RunOf(definition, difficulty);
            if (bonusChallenge || run == null || run.Status == RunStatus.Active || run.Status == RunStatus.Retired || run.RunEndSeen)
                return definition;
        }
        return null;
    }

    // Presentation bookkeeping only: flipping Shown never grants or credits anything again. Exactly the receipts this
    // batch presented flip (a receipt added while a popup was up stays unshown for its own), and the history cap trims
    // shown receipts, oldest first — never one still waiting for its popup.
    internal void MarkRunRewardsShown(RunDefinition definition, IEnumerable<string> shownIds, RunDifficulty difficulty = RunDifficulty.Normal) => CommitChange(next =>
    {
        LocalRunSlot slot = Slot(next, definition, false, difficulty);
        var shown = new HashSet<string>(shownIds ?? Enumerable.Empty<string>(), StringComparer.Ordinal);
        foreach (var receipt in slot?.RunRewards ?? new List<LocalRunRewardReceipt>())
            if (receipt != null && shown.Contains(receipt.Id)) receipt.Shown = true;
        TrimRunRewardReceipts(slot);
        return 0;
    });

    // #27: what a finished run paid, in the same commit as the run's own end. The table row is the run's bosses defeated,
    // the profile's grind tier of the day scales gold and dust (DraftRules' Arena convention), and the packs come from the
    // standard reward pack selection (the same missing-copy weighting as a great-win or Arena pack, drawn from the receipt
    // id and the run's seed). The receipt stores the paid amounts, so neither a retuned table nor a later pace change can
    // rewrite it; a boss-less run pays nothing and stores nothing (start-and-retire cannot farm the mode).
    private static void PayRunReward(LocalProfileData next, LocalRunSlot slot, RunState state, RunDefinition definition)
    {
        if (state.BossesDefeated <= 0) return;
        RunRewardTable table = RunRewardTable.Rewards();
        table.Pay(state.BossesDefeated, out int gold, out int dust, out int packs);
        GrindTier tier = GrindTiers.Find(next.GrindTier);
        string id = Guid.NewGuid().ToString("D");
        var receipt = new LocalRunRewardReceipt {
            Id = id, Definition = definition.Id, Class = state.Class, Status = state.Status.ToString(),
            BossesDefeated = state.BossesDefeated, TableVersion = table.Version, GrindTier = tier.Id,
            Gold = tier.Gold(gold), Dust = tier.Dust(dust),
            PackTypes = Enumerable.Repeat(RewardPackSet(next, new LocalMatchRecord { Id = id, Seed = unchecked((int)state.Seed) }), packs).ToList() };
        next.GoldBalance = checked(next.GoldBalance + receipt.Gold);
        next.DustBalance = checked(next.DustBalance + receipt.Dust);
        foreach (string pack in receipt.PackTypes) AddPacks(next, pack, 1);
        slot.RunRewards.Add(receipt);
        TrimRunRewardReceipts(slot);
    }

    // The history cap (Arena audit receipts: enough to present and audit, never an unbounded save) trims oldest-first and
    // only receipts the client has presented: an unshown one waits for its popup even past the cap (a save may hold the cap
    // of shown receipts plus the cap again waiting), and the trim runs again as receipts are marked shown. Unshown ones can
    // still pile up past the cap itself (runs ended without their popup ever showing); at twice the cap the save would no
    // longer load (ValidateRuns refuses it), so the oldest never-presented one is trimmed there too — its gold, dust and
    // packs were credited with the run's end, so only its audit record is dropped, never a grant.
    private static void TrimRunRewardReceipts(LocalRunSlot slot)
    {
        var receipts = slot?.RunRewards;
        if (receipts == null) return;
        for (int index = 0; index < receipts.Count && receipts.Count > MaximumRunRewardReceipts; index++)
            if (receipts[index].Shown) { receipts.RemoveAt(index); index--; }
        for (int index = 0; index < receipts.Count && receipts.Count > 2 * MaximumRunRewardReceipts; index++)
            if (!receipts[index].Shown) { receipts.RemoveAt(index); index--; }
    }

    internal IReadOnlyList<LocalRunFlag> RunClientFlags(RunDefinition definition, RunDifficulty difficulty = RunDifficulty.Normal) =>
        (VisibleSlot(definition, difficulty)?.ClientFlags ?? new List<LocalRunFlag>())
            .Select(f => new LocalRunFlag { Subkey = f.Subkey, Values = f.Values.ToList() }).ToList();

    // Keeps what the client wrote for the mode (voice lines and tutorials it has shown); an empty list removes the flag.
    internal void SetRunClientFlag(RunDefinition definition, int subkey, IList<long> values, RunDifficulty difficulty = RunDifficulty.Normal) => CommitChange(next =>
    {
        if (subkey <= 0 || values == null || values.Count > 512) throw new ArgumentException("Invalid run client flag.");
        LocalRunSlot slot = Slot(next, definition, true, difficulty);
        slot.ClientFlags.RemoveAll(f => f.Subkey == subkey);
        if (values.Count > 0) slot.ClientFlags.Add(new LocalRunFlag { Subkey = subkey, Values = values.ToList() });
        slot.ClientFlags.Sort((a, b) => a.Subkey.CompareTo(b.Subkey));
        return 0;
    });

    private RunState ChangeRun(RunEngine engine, Action<RunState> change, bool payEndReward = false) => CommitChange(next =>
    {
        LocalRunSlot slot = Slot(next, engine.Definition, false, engine.Difficulty);
        if (slot?.FightId != null || slot?.BonusFightId != null) throw new InvalidOperationException("A run fight is under way.");
        RunState state = Usable(engine.Definition, slot);
        if (state == null) throw new InvalidOperationException("No run of " + engine.Definition.Id + ".");
        state.UnlockedTreasures = slot.UnlockedTreasures.ToList();
        change(state);
        slot.Run = ToRecord(state);
        if (payEndReward && state.Status != RunStatus.Active) PayRunReward(next, slot, state, engine.Definition);
        return state;
    });

    private static void RequireIdle(LocalProfileData profile)
    {
        if (profile.Pending != null) throw new InvalidOperationException("A local match is already pending.");
        if (RunFightUnderway(profile)) throw new InvalidOperationException("A run fight is under way.");
    }

    private static LocalRunSlot Slot(LocalProfileData profile, RunDefinition definition, bool create, RunDifficulty difficulty = RunDifficulty.Normal)
    {
        definition.RequireEnabled();
        if (!definition.Difficulties().Contains(difficulty)) throw new ArgumentOutOfRangeException(nameof(difficulty));
        LocalRunSlot slot = profile.Runs.FirstOrDefault(s => s.Definition == definition.Id && s.Difficulty == difficulty);
        if (slot == null && create) profile.Runs.Add(slot = new LocalRunSlot { Definition = definition.Id, Difficulty = difficulty });
        return slot;
    }

    private static LocalRunChapterProgress ProgressFor(LocalRunSlot slot, string chapterId)
    {
        var row = slot.ChapterProgress.FirstOrDefault(progress => progress.ChapterId == chapterId);
        if (row == null) slot.ChapterProgress.Add(row = new LocalRunChapterProgress { ChapterId = chapterId });
        return row;
    }

    private static void LoadCheckpoint(RunState state, LocalRunSlot slot)
    {
        var row = slot.ChapterProgress.FirstOrDefault(progress => progress.ChapterId == state.ChapterId);
        state.CheckpointBossId = row?.CheckpointBossId;
        state.RemainingBossHealth = row?.RemainingBossHealth;
    }

    private static RunState Usable(RunDefinition definition, LocalRunSlot slot)
    {
        LocalRunRecord run = slot?.Run;
        if (run == null || !definition.Difficulties().Contains(slot.Difficulty)) return null;
        if (run.DefinitionVersion != definition.Version || definition.ClassStart(run.Class) == null) return null;
        if (definition.Chapters.Count == 0 ? run.ChapterId != null : !definition.Chapters.Any(c => c.Id == run.ChapterId)) return null;
        if (run.BossesFought.Concat(run.Defeated).Concat(new[] { run.NextBoss, run.LostTo }).Any(id => id != null && definition.Boss(id) == null)) return null;
        try
        {
            RunState state = ToState(definition, run);
            state.Difficulty = slot.Difficulty;
            if (state.PendingTavernId != null && definition.Tavern(state.ChapterId, state.PendingTavernId)?.OnEscape != state.TavernFromEscape)
                return null;
            if (definition.Chapter(state.ChapterId)?.PersistBossHealth == true)
            {
                LoadCheckpoint(state, slot);
                if (state.CheckpointBossId != null && (definition.Boss(state.CheckpointBossId) is not RunBoss checkpoint
                    || !definition.Chapter(state.ChapterId).Checkpoints(checkpoint.Id) || state.RemainingBossHealth > checkpoint.Health)) return null;
            }
            // An Active run that already defeated every boss of the mode cannot exist (the engine ends the run as Won on
            // the last boss): a corrupted save like that is not continued, so it cannot be retired for a full-clear payout.
            if (state.Status == RunStatus.Active && state.BossesDefeated >= definition.RoundsFor(state.ChapterId).Count) return null;
            return state;
        }
        catch (ArgumentException) { return null; }
    }

    private static RunState ToState(RunDefinition definition, LocalRunRecord run) => new RunState {
        Definition = definition.Id, DefinitionVersion = run.DefinitionVersion, ChapterId = run.ChapterId, Class = run.Class, Hero = run.Hero, Seed = run.Seed,
        Step = run.Step, Status = (RunStatus)Enum.Parse(typeof(RunStatus), run.Status),
        DeckSlots = run.DeckSlots.Select(slot => slot.Copy()).ToList(),
        NextDeckSlotId = run.NextDeckSlotId, StarterDeckId = run.StarterDeckId,
        SelectedHeroPowerId = run.SelectedHeroPowerId, CurrentHeroPowerId = run.CurrentHeroPowerId,
        SignatureTreasureId = run.SignatureTreasureId, StartingHealthBonus = run.StartingHealthBonus,
        NextBossBonusMana = run.NextBossBonusMana, NextBossExtraDraws = run.NextBossExtraDraws,
        PendingBossDamage = run.PendingBossDamage, PendingTavernId = run.PendingTavernId,
        TavernFromEscape = run.TavernFromEscape,
        CompletedTavernIds = run.CompletedTavernIds.ToList(),
        BossesFought = run.BossesFought.ToList(), Defeated = run.Defeated.ToList(), BossesDefeated = run.BossesDefeated,
        // Old saves only have the deck. Owning the guaranteed card is the closest evidence of a past pick.
        ChosenBuckets = run.ChosenBuckets?.ToList() ?? definition.Buckets
            .Where(b => b.Class == run.Class && b.ChosenWeight != RunDefinition.DefaultWeight
                && b.GuaranteedCard != null && run.DeckSlots.Any(card => !card.IsPassive && card.CardId == b.GuaranteedCard)).Select(b => b.Id).ToList(),
        NextBoss = run.NextBoss, LostTo = run.LostTo,
        PendingRewards = run.PendingRewards.Select(kind => (RunRewardKind)Enum.Parse(typeof(RunRewardKind), kind)).ToList(),
        Offer = run.Offer == null ? null : new RunOffer {
            Kind = (RunRewardKind)Enum.Parse(typeof(RunRewardKind), run.Offer.Kind),
            Options = run.Offer.Options.Select(o => new RunOption { BucketId = o.BucketId, Title = o.Title, Cards = o.Cards.ToList() }).ToList() },
        RunEndSeen = run.RunEndSeen, DebugRun = run.DebugRun,
    };

    private static LocalRunRecord ToRecord(RunState state) => new LocalRunRecord {
        DefinitionVersion = state.DefinitionVersion, ChapterId = state.ChapterId, Class = state.Class, Hero = state.Hero, Seed = state.Seed, Step = state.Step,
        Status = state.Status.ToString(),
        DeckSlots = state.DeckSlots.Select(slot => slot.Copy()).ToList(),
        NextDeckSlotId = state.NextDeckSlotId, StarterDeckId = state.StarterDeckId,
        SelectedHeroPowerId = state.SelectedHeroPowerId, CurrentHeroPowerId = state.CurrentHeroPowerId,
        SignatureTreasureId = state.SignatureTreasureId, StartingHealthBonus = state.StartingHealthBonus,
        NextBossBonusMana = state.NextBossBonusMana, NextBossExtraDraws = state.NextBossExtraDraws,
        PendingBossDamage = state.PendingBossDamage, PendingTavernId = state.PendingTavernId,
        TavernFromEscape = state.TavernFromEscape,
        CompletedTavernIds = state.CompletedTavernIds.ToList(),
        ChosenBuckets = state.ChosenBuckets.ToArray(),
        BossesFought = state.BossesFought.ToList(), Defeated = state.Defeated.ToList(), BossesDefeated = state.BossesDefeated, NextBoss = state.NextBoss, LostTo = state.LostTo,
        PendingRewards = state.PendingRewards.Select(kind => kind.ToString()).ToList(),
        Offer = state.Offer == null ? null : new LocalRunOffer { Kind = state.Offer.Kind.ToString(),
            Options = state.Offer.Options.Select(o => new LocalRunOption { BucketId = o.BucketId, Title = o.Title, Cards = o.Cards.ToList() }).ToList() },
        RunEndSeen = state.RunEndSeen, DebugRun = state.DebugRun,
    };
}
