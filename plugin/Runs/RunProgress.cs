using System.Collections.Generic;
using System.Linq;

public enum RunDifficulty { Normal = 0, Heroic = 1 }

public sealed class LocalRunChapterProgress
{
    public string ChapterId;
    public bool Cleared;
    public List<LocalRunClearLoadout> ClearLoadouts = new List<LocalRunClearLoadout>();
    public string CheckpointBossId;
    public int? RemainingBossHealth;

    internal LocalRunChapterProgress Copy() => new LocalRunChapterProgress {
        ChapterId = ChapterId, Cleared = Cleared, CheckpointBossId = CheckpointBossId,
        RemainingBossHealth = RemainingBossHealth, ClearLoadouts = ClearLoadouts.Select(row => row.Copy()).ToList()
    };
}

public sealed class LocalRunClearLoadout
{
    public string HeroId, HeroPowerId, StarterDeckId, SignatureTreasureId;

    internal (string, string, string, string) Key => (HeroId, HeroPowerId, StarterDeckId, SignatureTreasureId);
    internal LocalRunClearLoadout Copy() => (LocalRunClearLoadout)MemberwiseClone();
}

public sealed class LocalRunCounter
{
    public string HeroId, CounterId;
    public long Value;

    internal LocalRunCounter Copy() => (LocalRunCounter)MemberwiseClone();
}

public sealed class RunDeckSlot
{
    public int SlotId;
    public string CardId;
    public bool IsPassive;
    public List<string> EnchantmentIds = new List<string>();

    internal RunDeckSlot Copy() => new RunDeckSlot {
        SlotId = SlotId, CardId = CardId, IsPassive = IsPassive, EnchantmentIds = EnchantmentIds.ToList()
    };
}
