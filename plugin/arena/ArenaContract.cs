using System.Collections.Generic;

// The native Draft screens use this service to read Arena state and commit each move to the profile.
// A call refused in its current phase changes nothing and returns Error.
public enum ArenaMode { Legacy, Regular, Classic, Underground }

public enum ArenaPhase
{
    None,          // no run: Begin may start one
    ChoosingHero,  // entry paid, 3 hero offers shown (slot 0)
    Drafting,      // hero chosen, card picks in progress (first pick: legendaries)
    Ready,         // 30 cards drafted, between matches
    RedraftPending, // a non-final Underground loss
    Redrafting,     // five extra choices
    Editing,        // confirm 30 cards from the drafted pool
    RewardPending, // run ended: reward already paid into the save, presentation not yet acknowledged
}

public sealed class ArenaReward
{
    public string RunId;
    public int Wins;
    public int Gold;                 // paid, pace-scaled
    public int Dust;                 // paid, pace-scaled
    public List<string> PackTypes = new List<string>(); // paid unopened packs, one entry per pack (e.g. "STANDARD")
}

public sealed class ArenaView
{
    public const int ExtraPicks = 5;
    public int RedraftSlot;
    public List<string> Reserve = new List<string>(); // all unused cards, including previous discards
    public List<int> ReservePremiums = new List<int>();
    public List<string> CurrentRedraft = new List<string>(); // only picks made after the current loss
    public List<int> CurrentRedraftPremiums = new List<int>();
    public double? Rating;
    public bool UndergroundUnlocked;
    public bool PremiumsDisabled;
    public ArenaMode Mode;
    public ArenaPhase Phase;
    public string RunId;             // null when Phase == None
    public int Wins, Losses;
    public int MaxWins = 12, MaxLosses = 3;
    public int Slot;                 // 0 = hero choice; pending card pick while Drafting; MaxSlot when Ready
    public int MaxSlot = 30;
    public string HeroCardId;        // chosen hero (e.g. "HERO_08"), null before the hero pick
    public List<string> HeroOffers = new List<string>();  // 3 hero card ids while ChoosingHero
    public List<string> Offers = new List<string>();      // 3 card ids for the current pick while Drafting
    public List<List<string>> OfferPackages = new List<List<string>>(); // companion ids in offer order, when picks include packages
    public List<int> OfferPremiums = new List<int>();     // per current draft or redraft offer
    public List<List<int>> OfferPackagePremiums = new List<List<int>>(); // aligned with OfferPackages
    public List<string> Deck = new List<string>();        // playable cards in their saved order
    public List<int> DeckPremiums = new List<int>();      // per Deck copy: the premium shown in the deck and match
    public ArenaReward Reward;       // set while RewardPending
    public List<ArenaReward> RewardTable = new List<ArenaReward>(); // reward per win count 0..MaxWins at the current pace (preview)
    public int EntryCost;
    public long GoldBalance;
    public string Error;             // null on success; a short reason when the call was refused
}

public interface IArenaRedraft
{
    ArenaView BeginRedraft();
    ArenaView Redraft(int slot, int index);
    ArenaView SaveDeck(IReadOnlyList<string> cards, IReadOnlyList<int> premiums = null);
}

public interface IArenaService
{
    ArenaView View();
    ArenaView Begin(string requestId);           // pays the entry; idempotent per requestId
    ArenaView Choose(int slot, int index);       // slot must equal View().Slot; index 0..2; a repeat of the last choice is a no-op
    ArenaView DisablePremiums();                // show Normal cards for the rest of the run
    ArenaView Retire();                          // ends the run now, pays the reward for the wins so far
    ArenaView AcknowledgeReward(string runId);   // closes the reward presentation; Phase -> None
    bool StartMatch(out string error);           // Ready only: starts a real match with the drafted deck against an Arena NPC
}

internal static class ArenaServiceRegistry
{
    internal static IArenaService Current = null; // set when a save is bound, like CraftingLedgerRegistry
}
