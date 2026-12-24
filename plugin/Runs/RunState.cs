using System.Collections.Generic;
using System.Linq;

public enum RunStatus { Active, Won, Lost, Retired }

// How a boss fight ended, as the run sees it. Interrupted: the game closed mid-fight; the same boss is fought again.
public enum RunFightResult { Won, Lost, Tied, Interrupted, Escaped }

public enum RunEncounterKind { Boss, Tavern }

public enum RunDeckEditKind { Add, Remove, Enchant, StartingHealth, HeroPower, NextBossMana, NextBossDraws, BossDamage }

public sealed class RunDeckEdit
{
    public RunDeckEditKind Kind;
    public int SlotId, Amount;
    public string CardId;
    public bool IsPassive;
}

public sealed class RunOption
{
    // Loot: the bucket's title card and its cards. Treasures: the treasure card alone, no title.
    public string BucketId;
    public string Title;
    public List<string> Cards = new List<string>();

    public RunOption Clone() => new RunOption { BucketId = BucketId, Title = Title, Cards = Cards.ToList() };
}

public sealed class RunOffer
{
    public RunRewardKind Kind;
    public List<RunOption> Options = new List<RunOption>();

    public RunOffer Clone() => new RunOffer { Kind = Kind, Options = Options.Select(o => o.Clone()).ToList() };
}

// One run in progress or finished. Mutated only by RunEngine; plain fields so the profile can store it.
public sealed class RunState
{
    public string Definition, ChapterId;
    public int DefinitionVersion;
    public RunDifficulty Difficulty;
    public string Class, Hero;
    public long Seed;
    // Random draws taken so far: each draw derives its own seed from (Seed, Step), so a run replays exactly.
    public int Step;
    public RunStatus Status;
    public List<RunDeckSlot> DeckSlots = new List<RunDeckSlot>();
    public int NextDeckSlotId = 1;
    public string StarterDeckId, SelectedHeroPowerId, CurrentHeroPowerId, SignatureTreasureId;
    public int StartingHealthBonus, NextBossBonusMana, NextBossExtraDraws, PendingBossDamage;
    public string PendingTavernId;
    public bool TavernFromEscape;
    public List<string> CompletedTavernIds = new List<string>();
    public IReadOnlyList<string> Deck => DeckSlots.Where(slot => !slot.IsPassive).Select(slot => slot.CardId).ToList();
    public IReadOnlyList<string> Passives => DeckSlots.Where(slot => slot.IsPassive).Select(slot => slot.CardId).ToList();
    internal IEnumerable<RunDeckSlot> VisibleSlots => DeckSlots.OrderBy(slot => slot.IsPassive);
    internal string CheckpointBossId;
    internal int? RemainingBossHealth;

    public void AddCard(string cardId, bool passive = false)
    {
        int id = NextDeckSlotId;
        NextDeckSlotId = checked(id + 1);
        DeckSlots.Add(new RunDeckSlot { SlotId = id, CardId = cardId, IsPassive = passive });
    }

    public List<string> ChosenBuckets = new List<string>();
    public List<string> UnlockedTreasures = new List<string>();
    public List<string> BossesFought = new List<string>();
    // The bosses beaten, in order (a tie is fought but not beaten).
    public List<string> Defeated = new List<string>();
    public int BossesDefeated;
    public string NextBoss, LostTo;
    // Rewards still to offer after the last win (the current offer is not in it).
    public List<RunRewardKind> PendingRewards = new List<RunRewardKind>();
    public RunOffer Offer;
    public bool RunEndSeen;
    public bool DebugRun;

    public int Round => BossesDefeated + 1;
    internal bool OnDisplay => Status == RunStatus.Active || (Status != RunStatus.Retired && !RunEndSeen);

    public RunState Clone() => new RunState {
        Definition = Definition, ChapterId = ChapterId, DefinitionVersion = DefinitionVersion, Class = Class, Hero = Hero, Seed = Seed, Step = Step,
        Status = Status, Difficulty = Difficulty, UnlockedTreasures = UnlockedTreasures.ToList(),
        CheckpointBossId = CheckpointBossId, RemainingBossHealth = RemainingBossHealth,
        DeckSlots = this.DeckSlots.Select(slot => slot.Copy()).ToList(),
        NextDeckSlotId = this.NextDeckSlotId, StarterDeckId = this.StarterDeckId,
        SelectedHeroPowerId = this.SelectedHeroPowerId, CurrentHeroPowerId = this.CurrentHeroPowerId,
        SignatureTreasureId = this.SignatureTreasureId, StartingHealthBonus = this.StartingHealthBonus,
        NextBossBonusMana = this.NextBossBonusMana, NextBossExtraDraws = this.NextBossExtraDraws,
        PendingBossDamage = this.PendingBossDamage, PendingTavernId = this.PendingTavernId,
        TavernFromEscape = this.TavernFromEscape,
        CompletedTavernIds = this.CompletedTavernIds.ToList(),
        BossesFought = BossesFought.ToList(), Defeated = Defeated.ToList(),
        ChosenBuckets = ChosenBuckets.ToList(),
        BossesDefeated = BossesDefeated, NextBoss = NextBoss, LostTo = LostTo, PendingRewards = PendingRewards.ToList(),
        Offer = Offer?.Clone(), RunEndSeen = RunEndSeen, DebugRun = DebugRun,
    };
}
