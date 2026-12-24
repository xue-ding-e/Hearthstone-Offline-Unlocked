using System;
using System.Collections.Generic;
using System.Linq;

// What the next boss fight needs, read from a run between fights.
public sealed class RunEncounter
{
    public RunBoss Boss;
    public RunEncounterKind Kind;
    public RunDifficulty Difficulty;
    public int Mission, BossHealth, PlayerStartingMana, PlayerExtraDraws;
    public string PlayerHeroPower, Twist;
    public IReadOnlyList<RunDeckSlot> DeckSlots;
    public int LastDeckSlot;
    public int Round, PlayerHealth, BossStartingMana;
#if ENGINE_SOURCE
    internal Action<EncounterSpec> PrepareSpec;
#endif
    public string Class, Hero, ChapterId;
    public IReadOnlyList<string> Deck, Passives;
    public IReadOnlyList<string> PlayerBoard = Array.Empty<string>();
}

// The rules of a run: pure transitions over RunState, driven by an admitted RunDefinition. Only admitted content is ever
// offered or fought. Every random choice draws from StableSeed over (run seed, step, purpose), so the same seed and the
// same choices give the same run.
public sealed class RunEngine
{
    private const long BossDraw = 0x424F5353, OfferDraw = 0x4F464652, BundleDraw = 0x42554E44;

    public RunDefinition Definition { get; private set; }
    public RunDifficulty Difficulty { get; }
    public RunAdmission Admission { get; private set; }
    private readonly Action<string> report;
    // Developer builds only: a run starts before its content is complete, and a round without an admitted boss fights any
    // admitted boss. A full-catalog run can preview its final boss while that encounter is still under development.
    // Public builds never set it; there a run waits until every round and offer can be filled.
    public bool AllowIncomplete { get; private set; }

    public RunEngine(RunAdmission admission, bool allowIncomplete = false, Action<string> report = null, RunDifficulty difficulty = RunDifficulty.Normal)
    {
        Admission = admission ?? throw new ArgumentNullException(nameof(admission));
        this.report = report;
        Definition = admission.Definition;
        AllowIncomplete = allowIncomplete;
        if (!Definition.Difficulties().Contains(difficulty)) throw new ArgumentOutOfRangeException(nameof(difficulty));
        Difficulty = difficulty;
    }

    // The Round 1 boss a new run with this seed will face (identical to Start(cls, hero, seed).NextBoss), so the run screen
    // can preview the actual first opponent and its Health before the player picks a class.
    public string PreviewFirstBoss(long seed, string cls = null, string chapterId = null, IReadOnlyCollection<string> cleared = null)
    {
        Definition.RequireEnabled();
        if (!Admission.IsReady && !AllowIncomplete) throw new InvalidOperationException(Definition.Id + " is not ready: " + string.Join("; ", Admission.Problems()));
        return PickBoss(new RunState { Definition = Definition.Id, DefinitionVersion = Definition.Version, Class = cls, Seed = seed, Difficulty = Difficulty, ChapterId = chapterId ?? Definition.Chapters.FirstOrDefault()?.Id },
            preview: true, cleared: cleared);
    }

    public RunState Start(string cls, string hero, long seed, IReadOnlyList<string> unlockedTreasures = null, string chapterId = null, RunLoadout loadout = null,
        LocalRunChapterProgress progress = null, IReadOnlyCollection<string> cleared = null,
        Func<string, string, long> unlockProgress = null, IReadOnlyList<string> starterDeck = null)
    {
        Definition.RequireEnabled();
        if (!Admission.IsReady && !AllowIncomplete) throw new InvalidOperationException(Definition.Id + " is not ready: " + string.Join("; ", Admission.Problems()));
        Definition.ScenarioFor(chapterId, Difficulty);
        RunClassStart start = Definition.ClassStart(cls) ?? throw new ArgumentException(Definition.Id + " has no class " + cls);
        string resolvedHero = Definition.UseExplicitStartHero ? hero : loadout?.HeroId ?? start.Hero ?? hero;
        if (string.IsNullOrEmpty(resolvedHero)) throw new ArgumentException("A run needs a hero card.");
        var chapter = Definition.Chapter(chapterId);
        if (Definition.ResolveStartingDeck != null)
            starterDeck = Definition.ResolveStartingDeck(chapter, start, resolvedHero, loadout, unlockProgress, starterDeck, Admission, seed, Difficulty);
        else
        if (loadout == null ? chapter?.Loadouts.Count > 0
            : (!Definition.UsesClientLoadouts && chapter?.Loadouts.Contains(loadout) != true) || loadout.HeroId != hero || (loadout.Difficulty.HasValue && loadout.Difficulty != Difficulty)
                || !Admission.CanUse(loadout))
            throw new InvalidOperationException("The selected run loadout is unavailable.");
        var state = new RunState {
            Definition = Definition.Id, DefinitionVersion = Definition.Version, ChapterId = chapterId, Class = cls, Hero = resolvedHero, Seed = seed,
            Status = RunStatus.Active, Difficulty = Difficulty, StarterDeckId = loadout?.StarterDeckId,
            SelectedHeroPowerId = loadout?.HeroPowerId, CurrentHeroPowerId = loadout?.HeroPowerId,
            SignatureTreasureId = loadout?.SignatureTreasureId,
            CheckpointBossId = progress?.CheckpointBossId, RemainingBossHealth = progress?.RemainingBossHealth,
            UnlockedTreasures = unlockedTreasures?.ToList() ?? new List<string>(),
        };
        foreach (string id in starterDeck ?? loadout?.Deck ?? start.Deck) state.AddCard(id);
        foreach (string id in start.StartingPassives ?? Array.Empty<string>()) state.AddCard(id, passive: true);
        if (state.SignatureTreasureId != null) state.AddCard(state.SignatureTreasureId);
        state.NextBoss = PickBoss(state, cleared: cleared);
        state.BossesFought.Add(state.NextBoss);
        return state;
    }

    // The player's Health for the next fight; an ended run keeps the Health of its last fight (a won run's final boss).
    public int PlayerHealth(RunState state)
    {
        var rounds = Definition.RoundsFor(state.ChapterId);
        int roundIndex = Math.Min(state.BossesDefeated, rounds.Count - 1);
        int explicitHealth = rounds[roundIndex].PlayerHealth;
        return checked((explicitHealth > 0 ? explicitHealth : Definition.BaseHealth + Definition.HealthPerWin * roundIndex)
            + state.StartingHealthBonus);
    }

    // The Health the next fight starts with once Start of Game has run (a doubling treasure applies), for the run screen.
    public int FightStartHealth(RunState state) =>
        PlayerHealth(state) << state.Passives.Count(Definition.DoubleStartingHealth.Contains);

    public RunEncounter NextEncounter(RunState state, Func<string, string, long> unlockProgress = null)
    {
        RequireBetweenFights(state);
        if (state.Offer != null) throw new InvalidOperationException("Choose the pending reward before the next fight.");
        RunTavern tavern = Definition.Tavern(state.ChapterId, state.PendingTavernId);
        if (state.PendingTavernId != null && tavern == null)
            throw new InvalidOperationException("The pending tavern is unavailable.");
        RunBoss boss = Definition.Boss(TavernHost(state, tavern) ?? state.NextBoss);
        if (boss == null || !Admission.Bosses.Contains(boss.Id)
            || tavern == null && IsFullCatalogFinal(state) && !boss.Rounds.Contains(state.Round))
            throw new InvalidOperationException(Definition.Name + ": the Round " + state.Round + " encounter is not available in this build.");
        if (boss.MirrorsPlayerDeck) boss = boss.WithDeck(state.Deck);
#if ENGINE_SOURCE
        if (boss.HeistDeck) boss = boss.WithDeck(HeistCatalog.Deck(boss, state, Definition, Admission));
#endif
        var encounter = new RunEncounter {
            Boss = boss, Round = state.Round, PlayerHealth = PlayerHealth(state), Difficulty = Difficulty,
            Kind = tavern == null ? RunEncounterKind.Boss : RunEncounterKind.Tavern,
            Mission = tavern?.Mission(Difficulty) ?? Definition.ScenarioFor(state.ChapterId, Difficulty),
            BossHealth = tavern == null ? EffectiveBossHealth(Definition, state, boss) : boss.Health,
            BossStartingMana = tavern == null ? Definition.RoundsFor(state.ChapterId)[state.Round - 1].BossStartingMana : 0,
            PlayerStartingMana = tavern == null ? state.NextBossBonusMana : 0,
            PlayerExtraDraws = tavern == null ? state.NextBossExtraDraws : 0,
            PlayerHeroPower = state.CurrentHeroPowerId,
            Twist = tavern == null ? Definition.Chapter(state.ChapterId)?.Twist : null,
            LastDeckSlot = state.NextDeckSlotId - 1,
            DeckSlots = state.VisibleSlots.Select(slot => slot.Copy()).ToList(),
            Class = state.Class, Hero = state.Hero, ChapterId = state.ChapterId, Deck = state.Deck,
            Passives = tavern == null ? state.Passives : Array.Empty<string>(),
            PlayerBoard = Definition.ClassStart(state.Class)?.StartingBoard ?? Array.Empty<string>(),
        };
        Definition.PrepareEncounter?.Invoke(encounter, state, Admission, unlockProgress);
        return encounter;
    }

    internal static string TavernHost(RunState state, RunTavern tavern)
    {
        if (tavern?.AlternateHostBossId != null
            && new Random(StableSeed.Derive(state.Seed, state.Round, 0x54415645)).Next(20) == 0
#if ENGINE_SOURCE
            && state.Deck.Count(id => SabberStoneCore.Model.Cards.FromId(id).IsRace(SabberStoneCore.Enums.Race.MECHANICAL)) >= 4
#endif
            ) return tavern.AlternateHostBossId;
        return tavern?.HostBossId;
    }

    internal static int EffectiveBossHealth(RunDefinition definition, RunState state, RunBoss boss, int defaultHealth = 0)
    {
        int health = state.CheckpointBossId == boss.Id && state.RemainingBossHealth.HasValue
            ? state.RemainingBossHealth.Value : BossHealth(definition, state.ChapterId, state.Round, boss, defaultHealth);
        return health > 0 ? Math.Max(1, health - state.PendingBossDamage) : 0;
    }

    internal static int BossHealth(RunDefinition definition, string chapterId, int round, RunBoss boss, int defaultHealth)
    {
        int roundHealth = definition.RoundsFor(chapterId)[round - 1].BossHealth;
        return boss.Health > 0 ? boss.Health : roundHealth > 0 ? roundHealth : defaultHealth;
    }

    private void ApplyEdits(RunState state, IReadOnlyList<RunDeckEdit> edits, bool consumeBossBonuses = false, bool keepBossDamage = false)
    {
        if (edits?.Count > 0)
        {
            var edited = state.Clone();
            if (consumeBossBonuses) ConsumeBossBonuses(edited, keepBossDamage);
            foreach (var edit in edits) ApplyEdit(edited, edit);
            state.DeckSlots = edited.DeckSlots;
            state.NextDeckSlotId = edited.NextDeckSlotId;
            state.CurrentHeroPowerId = edited.CurrentHeroPowerId;
            state.StartingHealthBonus = edited.StartingHealthBonus;
            state.NextBossBonusMana = edited.NextBossBonusMana;
            state.NextBossExtraDraws = edited.NextBossExtraDraws;
            state.PendingBossDamage = edited.PendingBossDamage;
        }
        else if (consumeBossBonuses) ConsumeBossBonuses(state, keepBossDamage);
    }

    private static void ConsumeBossBonuses(RunState state, bool keepBossDamage)
    {
        state.NextBossBonusMana = state.NextBossExtraDraws = 0;
        if (!keepBossDamage) state.PendingBossDamage = 0;
    }

    private void ApplyEdit(RunState edited, RunDeckEdit edit)
    {
        if (edit == null) throw new ArgumentException("Missing run deck edit.");
        var slot = edit.SlotId == 0 ? null : edited.DeckSlots.FirstOrDefault(card => card.SlotId == edit.SlotId);
        switch (edit.Kind)
        {
            case RunDeckEditKind.Add when edit.SlotId == 0 || edit.SlotId >= edited.NextDeckSlotId:
                if (edit.SlotId != 0) edited.NextDeckSlotId = edit.SlotId;
                if (Admission.CanPlay(edit.CardId)) edited.AddCard(edit.CardId, edit.IsPassive);
                else
                {
                    if (edit.SlotId == 0) throw new ArgumentException("Invalid run deck addition.");
                    edited.NextDeckSlotId = checked(edit.SlotId + 1);
                    report?.Invoke("Run deck addition refused: " + edit.CardId);
                }
                break;
            case RunDeckEditKind.Remove when slot != null:
                edited.DeckSlots.Remove(slot);
                break;
            case RunDeckEditKind.Enchant when slot != null && !slot.IsPassive && Admission.CanPlay(edit.CardId):
                slot.EnchantmentIds.Add(edit.CardId);
                break;
            case RunDeckEditKind.HeroPower when Admission.CanPlay(edit.CardId):
                edited.CurrentHeroPowerId = edit.CardId;
                break;
            case RunDeckEditKind.StartingHealth when edit.Amount > 0:
                edited.StartingHealthBonus = checked(edited.StartingHealthBonus + edit.Amount);
                break;
            case RunDeckEditKind.NextBossMana when edit.Amount > 0:
                edited.NextBossBonusMana = Math.Min(10, checked(edited.NextBossBonusMana + edit.Amount));
                break;
            case RunDeckEditKind.NextBossDraws when edit.Amount > 0:
                edited.NextBossExtraDraws = Math.Min(10, checked(edited.NextBossExtraDraws + edit.Amount));
                break;
            case RunDeckEditKind.BossDamage when edit.Amount > 0:
                edited.PendingBossDamage = checked(edited.PendingBossDamage + edit.Amount);
                break;
            default:
                throw new ArgumentException("Invalid run deck edit: " + edit.Kind);
        }
    }

    // deckAdditions: cards the fight added to the run deck ("Add it to your Dungeon Deck"), kept only with a win.
    // passiveRemovals: passive treasures consumed during the fight (kept removed only with a win).
    public void ResolveFight(RunState state, RunFightResult result, IReadOnlyList<string> deckAdditions = null,
        IReadOnlyList<string> passiveRemovals = null, IReadOnlyList<RunDeckEdit> edits = null, IReadOnlyCollection<string> cleared = null)
    {
        RequireBetweenFights(state);
        if (state.Offer != null) throw new InvalidOperationException("No fight is pending while a reward is offered.");
        if (result == RunFightResult.Interrupted) return;
        if (!Enum.IsDefined(typeof(RunFightResult), result)) throw new ArgumentOutOfRangeException(nameof(result));
        RunChapter chapter = Definition.Chapter(state.ChapterId);
        if (state.PendingTavernId != null)
        {
            RunTavern tavern = Definition.Tavern(state.ChapterId, state.PendingTavernId)
                ?? throw new InvalidOperationException("Unknown pending tavern.");
            ApplyEdits(state, edits);
            if ((!tavern.OnEscape || !Definition.AllowRepeatEscapeTaverns) && !state.CompletedTavernIds.Contains(tavern.Id))
                state.CompletedTavernIds.Add(tavern.Id);
            if (state.TavernFromEscape && tavern.ReplaceBossOnEscape
                && (!Definition.PreserveCheckpointBossOnEscape || chapter?.Checkpoints(state.NextBoss) != true))
                ReplaceBoss(state, cleared, preserveCheckpoint: false);
            state.PendingTavernId = null;
            state.TavernFromEscape = false;
            return;
        }

        RunTavern escape = result == RunFightResult.Escaped
            ? chapter?.Taverns.FirstOrDefault(t => t.OnEscape && (Definition.AllowRepeatEscapeTaverns || !state.CompletedTavernIds.Contains(t.Id))) : null;
        if (result == RunFightResult.Escaped && escape == null && Definition.LoseOnEscapeWithoutTavern)
        {
            // Escaping a chapter with no escape tavern ends the attempt without a win, tavern, or fight XP.
            state.Status = RunStatus.Lost;
            state.LostTo = state.NextBoss;
            state.NextBoss = null;
            return;
        }
        if (result == RunFightResult.Escaped && escape == null)
            throw new InvalidOperationException("No escape tavern is available.");
        bool keepBossDamage = Definition.RetainBossDamageUntilPersistent
            && chapter?.PersistentBossId != null && !chapter.Checkpoints(state.NextBoss);
        ApplyEdits(state, result == RunFightResult.Won || result == RunFightResult.Escaped ? edits : null,
            consumeBossBonuses: true, keepBossDamage: keepBossDamage);
        switch (result)
        {
            case RunFightResult.Escaped:
                state.PendingTavernId = escape.Id;
                state.TavernFromEscape = true;
                return;
            case RunFightResult.Tied:
                // A tie is fought again against another boss of the same round, when there is one.
                if (chapter?.Checkpoints(state.NextBoss) != true) ReplaceBoss(state, cleared);
                return;
            case RunFightResult.Lost:
                state.Status = RunStatus.Lost;
                state.LostTo = state.NextBoss;
                state.NextBoss = null;
                return;
            case RunFightResult.Won:
                string defeatedId = state.NextBoss;
                state.BossesDefeated++;
                state.Defeated.Add(defeatedId);
                if (state.CheckpointBossId == defeatedId)
                {
                    state.CheckpointBossId = null;
                    state.RemainingBossHealth = null;
                }
                if (deckAdditions != null)
                    foreach (string id in deckAdditions)
                    {
                        if (Admission.CanPlay(id)) state.AddCard(id);
                        else report?.Invoke("Run deck addition refused: " + id);
                    }
                if (passiveRemovals != null)
                    foreach (string id in passiveRemovals)
                    {
                        var slot = state.DeckSlots.FirstOrDefault(card => card.IsPassive && card.CardId == id);
                        if (slot != null) state.DeckSlots.Remove(slot);
                    }
                RunBoss defeated = Definition.Boss(defeatedId);
                if (defeated?.TreasureDrop != null && !state.UnlockedTreasures.Contains(defeated.TreasureDrop))
                    state.UnlockedTreasures.Add(defeated.TreasureDrop);
                var rounds = Definition.RoundsFor(state.ChapterId);
                RunRound clearedRound = rounds[state.BossesDefeated - 1];
                if (clearedRound.DeckGrants != null)
                    foreach (string granted in clearedRound.DeckGrants)
                    {
                        if (!Admission.CanPlay(granted)) { report?.Invoke("Run deck grant refused: " + granted); continue; }
                        if (!Definition.SingletonBundles || !state.Deck.Contains(granted)) state.AddCard(granted);
                    }
                state.NextBoss = null;
                if (state.BossesDefeated == rounds.Count)
                {
                    state.Status = RunStatus.Won;
                    return;
                }
                // The next boss is chosen with the win, so the client has it while the rewards are chosen and reveals it after.
                state.NextBoss = PickBoss(state, cleared: cleared);
                state.BossesFought.Add(state.NextBoss);
                state.PendingRewards = clearedRound.Rewards.ToList();
                Advance(state);
                return;
            default:
                throw new ArgumentOutOfRangeException(nameof(result));
        }
    }

    // index is 0-based (the client's PLAYER_CHOSEN_* values are 1-based; the save-data bridge converts).
    public void Choose(RunState state, int index)
    {
        RequireBetweenFights(state);
        RunOffer offer = state.Offer ?? throw new InvalidOperationException("No reward is offered.");
        if (index < 0 || index >= offer.Options.Count) throw new ArgumentOutOfRangeException(nameof(index));
        RunOption option = offer.Options[index];
        if (offer.Kind == RunRewardKind.PassiveTreasure)
            foreach (string id in option.Cards) state.AddCard(id, passive: true);
        else
        {
            if (offer.Kind == RunRewardKind.Loot)
            {
                string bucketId = option.BucketId;
                if (bucketId == null)
                {
                    // Pending offers from older saves have the title, but no bucket ID.
                    var matches = Definition.Buckets.Where(b => b.Class == state.Class && b.Title == option.Title).Take(2).ToList();
                    if (matches.Count == 1) bucketId = matches[0].Id;
                }
                if (bucketId != null && !state.ChosenBuckets.Contains(bucketId)) state.ChosenBuckets.Add(bucketId);
            }
            foreach (string id in option.Cards) state.AddCard(id);
        }
        state.Offer = null;
        Advance(state);
    }

    public void Retire(RunState state)
    {
        RequireBetweenFights(state);
        state.Status = RunStatus.Retired;
        state.Offer = null;
        state.PendingRewards.Clear();
        state.PendingTavernId = null;
        state.TavernFromEscape = false;
        state.NextBoss = null;
    }

    public void MarkRunEndSeen(RunState state)
    {
        Definition.RequireEnabled();
        if (state.Status == RunStatus.Active) throw new InvalidOperationException("The run has not ended.");
        state.RunEndSeen = true;
    }

    private void RequireBetweenFights(RunState state)
    {
        Definition.RequireEnabled();
        if (state == null) throw new ArgumentNullException(nameof(state));
        if (state.Definition != Definition.Id || state.DefinitionVersion != Definition.Version)
            throw new InvalidOperationException("Run " + state.Definition + " v" + state.DefinitionVersion + " is not " + Definition.Id + " v" + Definition.Version);
        if (state.Difficulty != Difficulty) throw new InvalidOperationException("Run difficulty changed.");
        Definition.ScenarioFor(state.ChapterId, Difficulty);
        if (state.Status != RunStatus.Active) throw new InvalidOperationException("The run is over (" + state.Status + ").");
    }

    // Offers the next pending reward that has options; when none is left and no boss is chosen yet, picks the next boss.
    private void Advance(RunState state)
    {
        while (state.PendingRewards.Count > 0)
        {
            RunRewardKind kind = state.PendingRewards[0];
            state.PendingRewards.RemoveAt(0);
            RunOffer offer = BuildOffer(state, kind);
            if (offer.Options.Count == 0) continue;
            state.Offer = offer;
            return;
        }
        state.PendingTavernId = Definition.Chapter(state.ChapterId)?.Taverns
            .FirstOrDefault(t => !t.OnEscape && t.AfterRound == state.BossesDefeated && !state.CompletedTavernIds.Contains(t.Id))?.Id;
        if (state.NextBoss != null) return;
        state.NextBoss = PickBoss(state);
        state.BossesFought.Add(state.NextBoss);
    }

    private RunOffer BuildOffer(RunState state, RunRewardKind kind)
    {
        var offer = new RunOffer { Kind = kind };
        Random random = Draw(state, OfferDraw);
        if (kind == RunRewardKind.Loot)
        {
            var buckets = Definition.Buckets.Where(b => b.Class == state.Class && Admission.Buckets.Contains(b.Id)).ToList();
            foreach (RunBucket bucket in TakeBuckets(buckets, state, random))
            {
                Random cards = Draw(state, BundleDraw);
                var option = new RunOption { BucketId = bucket.Id, Title = bucket.Title };
                IReadOnlyList<string> bundlePool = Admission.Pool(bucket);
                if (bucket.GuaranteedCard != null && !state.Deck.Contains(bucket.GuaranteedCard))
                {
                    option.Cards.Add(bucket.GuaranteedCard);
                    bundlePool = bundlePool.Where(id => id != bucket.GuaranteedCard).ToList();
                }
                var fresh = (bucket.ClassPool || Definition.SingletonBundles)
                    ? bundlePool.Where(id => !state.Deck.Contains(id) && !option.Cards.Contains(id)).Distinct(StringComparer.Ordinal).ToList()
                    : null;
                int needed = RunAdmission.OfferSize - option.Cards.Count;
                if (fresh != null && fresh.Count >= needed)
                    // A class-pool or singleton bundle: distinct cards the deck does not hold.
                    option.Cards.AddRange(Take(fresh, needed, cards));
                else if (Definition.SingletonBundles)
                {
                    if (fresh != null) option.Cards.AddRange(Take(fresh, fresh.Count, cards));
                    var remaining = bundlePool.Where(id => !option.Cards.Contains(id)).Distinct(StringComparer.Ordinal).ToList();
                    if (remaining.Count > 0) option.Cards.AddRange(Take(remaining, RunAdmission.OfferSize - option.Cards.Count, cards));
                    while (option.Cards.Count < RunAdmission.OfferSize) option.Cards.Add(bundlePool[cards.Next(bundlePool.Count)]);
                }
                else if (bucket.SampleDistinct || Definition.DistinctLootCards) option.Cards.AddRange(Take(bundlePool.ToList(), needed, cards));
                else
                    // A bundle draws with replacement: the same card can appear more than once.
                    while (option.Cards.Count < RunAdmission.OfferSize) option.Cards.Add(bundlePool[cards.Next(bundlePool.Count)]);
                offer.Options.Add(option);
            }
            return offer;
        }
        IEnumerable<string> pool = kind == RunRewardKind.PassiveTreasure
            ? Definition.PassiveTreasuresFor(state.Class).Where(t => Admission.PassiveTreasures.Contains(t) && IsTreasureUnlocked(state, t)
                && (Definition.RepeatablePassives.Contains(t) || !state.Passives.Contains(t)))
            : Definition.ActiveTreasuresFor(state.Class).Where(t => Admission.ActiveTreasures.Contains(t) && IsTreasureUnlocked(state, t) && !state.Deck.Contains(t));
        foreach (string treasure in Take(pool.ToList(), RunAdmission.OfferSize, random))
            offer.Options.Add(new RunOption { Cards = { treasure } });
        return offer;
    }

    private static List<RunBucket> TakeBuckets(List<RunBucket> buckets, RunState state, Random random)
    {
        var weights = buckets.Select(b => state.ChosenBuckets.Contains(b.Id) ? b.ChosenWeight : RunDefinition.DefaultWeight).ToList();
        if (weights.Distinct().Count() <= 1) return Take(buckets, RunAdmission.OfferSize, random);

        var picked = new List<RunBucket>();
        while (picked.Count < RunAdmission.OfferSize && buckets.Count > 0)
        {
            int roll = random.Next(weights.Sum());
            int index = 0;
            while (roll >= weights[index]) roll -= weights[index++];
            picked.Add(buckets[index]);
            buckets.RemoveAt(index);
            weights.RemoveAt(index);
        }
        return picked;
    }

    private bool IsTreasureUnlocked(RunState state, string id) =>
        !Definition.LockedTreasures.Contains(id) || state.UnlockedTreasures.Contains(id);

    // A boss of the current round whose family was not fought yet this run; if every family was, any boss of the round
    // but the one just faced (a tie in a round with one boss faces it again).
    private string PickBoss(RunState state, bool preview = false, bool preserveCheckpoint = true, IReadOnlyCollection<string> cleared = null)
    {
        RunChapter chapter = Definition.Chapter(state.ChapterId);
        var roster = chapter?.BossIds;
        if (chapter?.BossesByRound != null)
        {
            roster = chapter.BossesByRound[state.Round - 1];
            if (state.Round < chapter.BossesByRound.Count && cleared != null)
                roster = roster.Concat(Definition.Chapters.Where(c => c != chapter && c.BossesByRound != null && cleared.Contains(c.Id))
                    .SelectMany(c => c.BossesByRound[state.Round - 1])).Distinct(StringComparer.Ordinal).ToArray();
        }
        var bosses = Definition.Bosses.Where(b => !b.TavernHost && (roster == null || roster.Contains(b.Id)));
        var round = Definition.BossesFor(state.ChapterId, state.Round, roster).Where(b => b.MatchesClass(state.Class) && Admission.Bosses.Contains(b.Id)).Select(b => b.Id).ToList();
        if (preserveCheckpoint && round.Contains(state.CheckpointBossId) && !state.Defeated.Contains(state.CheckpointBossId))
            return state.CheckpointBossId;
        if (round.Count == 0 && AllowIncomplete)
            round = bosses.Where(b => b.MatchesClass(state.Class)
                && (IsFullCatalogFinal(state) ? b.Rounds.Contains(state.Round) : Admission.Bosses.Contains(b.Id)))
                .Select(b => b.Id).ToList();
        var foughtFamilies = new HashSet<string>(state.BossesFought.Select(id => Definition.Boss(id)?.Family ?? id), StringComparer.Ordinal);
        var fresh = round.Where(id => !foughtFamilies.Contains(Definition.Boss(id).Family)).ToList();
        // A stage-specific roster may share bosses with later stages. Keep a complete distinct
        // assignment available, including mandatory slots, as each next boss is drawn.
        if (Definition.RoundsFor(state.ChapterId)[state.Round - 1].BossIds != null)
            fresh = fresh.Where(id => CanFillLaterRounds(state, foughtFamilies, id)).ToList();
        var candidates = fresh.Count > 0 ? fresh : round.Where(id => id != state.NextBoss).ToList();
        if (candidates.Count == 0) candidates = round;
        if (candidates.Count == 0)
        {
            if (preview) return null;
            throw new InvalidOperationException(Definition.Id + ": round " + state.Round + " has no admitted boss.");
        }
        var random = Draw(state, BossDraw);
        // Equal weights keep the plain uniform draw (the same picks as before weights existed).
        var weights = candidates.Select(id => Definition.Boss(id).Weight).ToList();
        if (weights.Distinct().Count() == 1) return candidates[random.Next(candidates.Count)];
        int roll = random.Next(weights.Sum());
        for (int i = 0; i < candidates.Count; i++)
        {
            if (roll < weights[i]) return candidates[i];
            roll -= weights[i];
        }
        return candidates[candidates.Count - 1];
    }

    private bool CanFillLaterRounds(RunState state, HashSet<string> fought, string candidate)
    {
        var assigned = new Dictionary<string, int>(StringComparer.Ordinal);
        var future = Definition.RoundsFor(state.ChapterId).Skip(state.Round).ToArray();
        var rosters = future.Select(round => Definition.BossesFor(state.ChapterId, round.Number)
            .Where(b => Admission.Bosses.Contains(b.Id) && (state.Class == null || b.MatchesClass(state.Class))
                && b.Family != Definition.Boss(candidate).Family && !fought.Contains(b.Family))
            .Select(b => b.Family).Distinct().ToArray()).ToArray();

        bool Assign(int index, HashSet<string> visited)
        {
            foreach (string family in rosters[index])
            {
                if (!visited.Add(family)) continue;
                if (assigned.TryGetValue(family, out int previous) && !Assign(previous, visited)) continue;
                assigned[family] = index;
                return true;
            }
            return false;
        }
        return Enumerable.Range(0, rosters.Length).All(index => Assign(index, new HashSet<string>(StringComparer.Ordinal)));
    }

    private void ReplaceBoss(RunState state, IReadOnlyCollection<string> cleared, bool preserveCheckpoint = true)
    {
        state.NextBoss = PickBoss(state, preserveCheckpoint: preserveCheckpoint, cleared: cleared);
        state.BossesFought.Add(state.NextBoss);
    }

    private bool IsFullCatalogFinal(RunState state) => Definition.RequiresFullAdmission && state.Round == Definition.RoundsFor(state.ChapterId).Count;

    private static Random Draw(RunState state, long purpose) => new Random(StableSeed.Derive(state.Seed, state.Step++, purpose));

    // Up to count distinct items in a random order (partial Fisher-Yates over a copy).
    internal static List<T> Take<T>(List<T> items, int count, Random random)
    {
        var copy = items.ToList();
        int take = Math.Min(count, copy.Count);
        for (int i = 0; i < take; i++)
        {
            int j = i + random.Next(copy.Count - i);
            T swap = copy[i]; copy[i] = copy[j]; copy[j] = swap;
        }
        return copy.Take(take).ToList();
    }
}
