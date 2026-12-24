#if !SOLOSTONE_RELEASE
using System;
using System.Collections.Generic;
using System.Linq;

// Live spike only. No profile, no persistence, no match launch.
internal sealed class ArenaStubService : IArenaService
{
    private readonly Func<string, IEnumerable<string>> pool;
    private readonly Func<string, IEnumerable<(string Id, IReadOnlyList<string> Cards)>> firstOffer;
    private readonly int maxSlot;
    private ArenaView current;
    private string beginId;
    private int lastSlot = -1, lastIndex = -1;
    internal ArenaStubService(Func<string, IEnumerable<string>> pool,
        Func<string, IEnumerable<(string Id, IReadOnlyList<string> Cards)>> firstOffer = null)
    {
        this.pool = pool;
        this.firstOffer = firstOffer;
        maxSlot = firstOffer == null ? 30 : 27;
        current = new ArenaView { EntryCost = 150, GoldBalance = 1000, MaxSlot = maxSlot };
    }
    public ArenaView View() => Copy();
    public ArenaView Begin(string requestId)
    {
        if (current.Phase != ArenaPhase.None) return requestId == beginId ? Copy() : Copy("Finish the current run first.");
        if (string.IsNullOrEmpty(requestId)) return Copy("Entry request id required.");
        if (current.GoldBalance < 150) return Copy("Arena costs 150 gold. You have " + current.GoldBalance + " gold.");
        beginId = requestId;
        current = new ArenaView { Phase = ArenaPhase.ChoosingHero, EntryCost = 150, GoldBalance = current.GoldBalance - 150, MaxSlot = maxSlot,
            RunId = "stub-" + requestId, HeroOffers = new List<string> { "HERO_01", "HERO_08", "HERO_06" } };
        lastSlot = lastIndex = -1;
        return Copy();
    }
    public ArenaView Choose(int slot, int index)
    {
        if (slot == lastSlot && index == lastIndex) return Copy();
        if (slot != current.Slot || index < 0 || index > 2) return Copy("Stale choice.");
        if (current.Phase != ArenaPhase.ChoosingHero && current.Phase != ArenaPhase.Drafting) return Copy("No choice pending.");
        string hero = current.Phase == ArenaPhase.ChoosingHero ? current.HeroOffers[index] : current.HeroCardId;
        string[] cards = pool(hero).Distinct(StringComparer.Ordinal).OrderBy(id => id, StringComparer.Ordinal).ToArray();
        if (cards.Length < 3) return Copy("Stub needs at least three active cards.");
        var groups = slot == 0 ? firstOffer?.Invoke(hero).ToArray() : null;
        if (groups != null && (groups.Length != 3 || groups.Any(group => group.Cards.Count != 3)))
            return Copy("Stub needs three legendary groups with three support cards each.");
        if (current.Phase == ArenaPhase.ChoosingHero)
        {
            current.HeroCardId = hero;
            current.HeroOffers.Clear();
        }
        else
        {
            current.Deck.Add(current.Offers[index]);
            if (current.OfferPackages.Count != 0) current.Deck.AddRange(current.OfferPackages[index]);
        }
        lastSlot = slot; lastIndex = index;
        current.Phase = current.Deck.Count == 30 ? ArenaPhase.Ready : ArenaPhase.Drafting;
        current.Slot = current.Phase == ArenaPhase.Ready ? maxSlot : current.Slot + 1;
        current.Offers = current.Phase == ArenaPhase.Ready ? new List<string>()
            : groups?.Select(group => group.Id).ToList()
                ?? Enumerable.Range(0, 3).Select(i => cards[((current.Slot - 1) * 3 + i) % cards.Length]).ToList();
        current.OfferPackages = groups?.Select(group => group.Cards.ToList()).ToList() ?? new List<List<string>>();
        return Copy();
    }
    public ArenaView DisablePremiums() => Copy(current.Phase == ArenaPhase.None || current.Phase == ArenaPhase.RewardPending
        ? "No active Arena draft or deck." : null);
    public ArenaView Retire()
    {
        if (current.Phase == ArenaPhase.None) return Copy("No active run.");
        if (current.Phase == ArenaPhase.RewardPending) return Copy();
        if (current.Phase == ArenaPhase.Drafting) current.Slot--;
        current.Phase = ArenaPhase.RewardPending;
        current.HeroOffers.Clear(); current.Offers.Clear(); current.OfferPackages.Clear();
        current.Reward = new ArenaReward { RunId = current.RunId, Wins = current.Wins, Gold = 100, Dust = 10,
            PackTypes = new List<string> { "STANDARD" } };
        current.GoldBalance += current.Reward.Gold;
        return Copy();
    }
    public ArenaView AcknowledgeReward(string runId)
    {
        if (current.Phase != ArenaPhase.RewardPending || runId != current.RunId) return Copy("No matching reward.");
        current = new ArenaView { EntryCost = 150, GoldBalance = current.GoldBalance, MaxSlot = maxSlot };
        return Copy();
    }
    public bool StartMatch(out string error) { error = "stub"; return false; }
    private ArenaView Copy(string error = null) => new ArenaView { Phase = current.Phase, RunId = current.RunId,
        Slot = current.Slot, MaxSlot = current.MaxSlot, HeroCardId = current.HeroCardId, Wins = current.Wins, Losses = current.Losses,
        EntryCost = current.EntryCost, GoldBalance = current.GoldBalance, Error = error,
        RewardTable = Enumerable.Range(0, 13).Select(wins => new ArenaReward { Wins = wins, Gold = 75 * wins, Dust = 28 * wins,
            PackTypes = Enumerable.Repeat("STANDARD", 1 + wins / 3).ToList() }).ToList(),
        HeroOffers = new List<string>(current.HeroOffers), Offers = new List<string>(current.Offers), Deck = new List<string>(current.Deck),
        OfferPackages = current.OfferPackages.Select(package => package.ToList()).ToList(),
        Reward = current.Reward == null ? null : new ArenaReward { RunId = current.Reward.RunId, Wins = current.Reward.Wins,
            Gold = current.Reward.Gold, Dust = current.Reward.Dust, PackTypes = new List<string>(current.Reward.PackTypes) } };
}
#endif
