using System;
using System.Collections.Generic;
using System.Linq;

public sealed class ArenaPick
{
    public List<string> Offers = new List<string>();
    public int Index;
    public List<string> PackageCards = new List<string>();
    public bool ShouldSerializePackageCards() => PackageCards != null && PackageCards.Count != 0;
    internal ArenaPick Copy() => new ArenaPick { Offers = Offers.ToList(), Index = Index, PackageCards = PackageCards.ToList() };
}

public sealed class ArenaRun
{
    public string RunId;
    public ArenaMode Mode;
    public bool ShouldSerializeMode() => Mode != ArenaMode.Legacy;
    public long Seed;
    public int RulesVersion;
    public string GrindTier;
    public ArenaPhase Phase;
    public List<string> HeroOffers = new List<string>();
    public string Hero;
    public int HeroIndex = -1;
    public const int ExtraPicks = ArenaView.ExtraPicks;
    public List<ArenaPick> RedraftPicks = new List<ArenaPick>();
    public bool ShouldSerializeRedraftPicks() => RedraftPicks.Count != 0;
    private IEnumerable<string> InitialDraft() => Picks.SelectMany(pick => new[] { pick.Offers[pick.Index] }.Concat(pick.PackageCards));
    internal IEnumerable<string> DraftPool() => InitialDraft()
        .Concat(RedraftPicks.Select(pick => pick.Offers[pick.Index]));

    // Underground needs the whole pick ledger, since Deck is editable. Missing premiums are Normal.
    public List<int> DraftedPremiums = new List<int>();
    public bool ShouldSerializeDraftedPremiums() => DraftedPremiums.Any(premium => premium != 0);

    internal IEnumerable<(string Id, int Premium)> DraftedCopies() => Mode == ArenaMode.Underground
        ? Copies(DraftPool(), DraftedPremiums) : DeckCopies();

    internal IEnumerable<(string Id, int Premium)> DeckCopies() => Copies(Deck, DeckPremiums);

    private static IEnumerable<(string Id, int Premium)> Copies(IEnumerable<string> ids, List<int> premiums) =>
        ids.Select((id, index) => (id, index < premiums.Count ? premiums[index] : 0));

    internal void RecordDraftPremiums(IEnumerable<int> premiums)
    {
        int drafted = Deck.Count + RedraftPicks.Count;
        while (DraftedPremiums.Count < drafted) DraftedPremiums.Add(0);
        DraftedPremiums.AddRange(premiums);
    }

    internal IEnumerable<(string Id, int Premium)> CurrentRedraft() =>
        DraftedCopies().Skip(Deck.Count + (Losses - 1) * ExtraPicks);

    internal string PlayableRedraftCard()
    {
        if (RedraftPicks.Count == 0) return null;
        var initial = DraftedCopies().Take(Deck.Count).ToList();
        return DeckCopies().FirstOrDefault(copy => !initial.Remove(copy)).Id;
    }

    internal List<(string Id, int Premium)> Reserve()
    {
        var pool = DraftedCopies().ToList();
        foreach (var copy in DeckCopies()) pool.Remove(copy);
        return pool;
    }

    internal static int PremiumRank(int premium) => premium == 2 ? 3 : premium == 3 ? 2 : premium;

    public List<ArenaPick> Picks = new List<ArenaPick>();
    public List<string> Deck = new List<string>();
    // One premium per Deck copy, frozen at pick time (retail: gaining or dusting premium copies later never changes a drafted
    // Arena deck). Absent (empty) in runs drafted before premiums existed: those copies are Normal.
    public List<int> DeckPremiums = new List<int>();
    public bool ShouldSerializeDeckPremiums() => DeckPremiums != null && DeckPremiums.Any(premium => premium != 0);
    public bool PremiumsDisabled;
    public bool ShouldSerializePremiumsDisabled() => PremiumsDisabled;
    // The offer of the pick in progress, stored when it is generated: a later card-pool or rules change never rerolls it.
    public List<string> PendingOffers = new List<string>();
    public bool ShouldSerializePendingOffers() => PendingOffers != null && PendingOffers.Count != 0;
    public List<List<string>> PendingPackages = new List<List<string>>();
    public bool ShouldSerializePendingPackages() => PendingPackages != null && PendingPackages.Count != 0;
    public int Wins, Losses;
    public int EntryGold;
    public string EntryRequestId;
    public ArenaReward Reward;
    public bool Retired;

    public ArenaRun Copy() => new ArenaRun {
        RunId = RunId, Mode = Mode, Seed = Seed, RulesVersion = RulesVersion, GrindTier = GrindTier, Phase = Phase,
        HeroOffers = HeroOffers.ToList(), Hero = Hero, HeroIndex = HeroIndex,
        RedraftPicks = RedraftPicks.Select(pick => pick.Copy()).ToList(), DraftedPremiums = DraftedPremiums.ToList(),
        Picks = Picks.Select(pick => pick.Copy()).ToList(), Deck = Deck.ToList(), DeckPremiums = DeckPremiums?.ToList() ?? new List<int>(),
        PremiumsDisabled = PremiumsDisabled, PendingOffers = PendingOffers?.ToList() ?? new List<string>(),
        PendingPackages = PendingPackages.Select(package => package.ToList()).ToList(), Wins = Wins, Losses = Losses,
        EntryGold = EntryGold, EntryRequestId = EntryRequestId, Reward = CopyReward(Reward), Retired = Retired
    };

    internal static ArenaReward CopyReward(ArenaReward reward) => reward == null ? null : new ArenaReward {
        RunId = reward.RunId, Wins = reward.Wins, Gold = reward.Gold, Dust = reward.Dust, PackTypes = reward.PackTypes.ToList()
    };

    // Pure transition. The caller credits Reward and stores this returned record in the same profile commit.
    public ArenaRun SettleMatch(string result, string packType)
    {
        Validate();
        if (Phase != ArenaPhase.Ready) throw new InvalidOperationException("Arena run is not ready.");
        var next = Copy();
        if (result == "Won") next.Wins++;
        else if (IsLoss(result)) next.Losses++;
        else if (result != "Tied") throw new InvalidOperationException("Invalid Arena match result.");
        var rules = DraftRules.For(Mode, RulesVersion);
        if (next.Wins == rules.MaxWins || next.Losses == rules.MaxLosses) next.End(false, packType);
        else if (Mode == ArenaMode.Underground && next.Losses > Losses) next.Phase = ArenaPhase.RedraftPending;
        next.Validate();
        return next;
    }

    internal static bool IsLoss(string result) => result == "Lost" || result == "Conceded" || result == "Abandoned";

    internal void End(bool retired, string packType)
    {
        Retired = retired; Phase = ArenaPhase.RewardPending; PendingOffers.Clear(); PendingPackages.Clear();
        Reward = DraftRules.For(Mode, RulesVersion).Reward(RunId, Wins, GrindTier, packType);
    }

    // Validate the stored draft history without rechecking today's card pool or reward table.
    internal void Validate()
    {
        var rules = DraftRules.For(Mode, RulesVersion);
        if (!Guid.TryParseExact(RunId, "D", out _) || !ValidRequest(EntryRequestId) || !GrindTiers.IsKnown(GrindTier)
            || EntryGold <= 0 || HeroOffers == null || Picks == null || Deck == null || PendingOffers == null || PendingPackages == null
            || DeckPremiums == null || (DeckPremiums.Count != 0 && DeckPremiums.Count != Deck.Count)
            || DeckPremiums.Any(premium => premium < 0 || premium > 3)
            || !ValidOffer(HeroOffers, rules.OfferSize) || Picks.Count > rules.MaxSlot || Deck.Count > rules.DeckSize
            || Wins < 0 || Wins > rules.MaxWins || Losses < 0 || Losses > rules.MaxLosses
            || Wins == rules.MaxWins && Losses == rules.MaxLosses
            || Retired && (Wins == rules.MaxWins || Losses == rules.MaxLosses)
            || Phase == ArenaPhase.None || !Enum.IsDefined(typeof(ArenaPhase), Phase)) Invalid();
        if (Hero == null) {
            if (HeroIndex != -1 || Picks.Count != 0 || Deck.Count != 0
                || Phase != ArenaPhase.ChoosingHero && Phase != ArenaPhase.RewardPending) Invalid();
        } else if (HeroIndex < 0 || HeroIndex >= rules.OfferSize || Hero != HeroOffers[HeroIndex]
            || Phase == ArenaPhase.ChoosingHero) Invalid();
        var drafted = new List<string>();
        for (int i = 0; i < Picks.Count; i++) {
            var pick = Picks[i];
            if (pick == null || pick.Index < 0 || pick.Index >= rules.OfferSize || !ValidOffer(pick.Offers, rules.OfferSize)) Invalid();
            string chosen = pick.Offers[pick.Index];
            bool packaged = i == 0 && rules.LegendaryPackageSize > 0;
            if (packaged ? !rules.MatchesStaticPackage(chosen, Hero, pick.PackageCards) : pick.PackageCards?.Count != 0) Invalid();
            drafted.Add(chosen);
            drafted.AddRange(pick.PackageCards);
        }
        if (RedraftPicks == null || RedraftPicks.Count > 2 * ExtraPicks || DraftedPremiums == null
            || DraftedPremiums.Count != 0 && (Mode != ArenaMode.Underground
                || DraftedPremiums.Count != drafted.Count + RedraftPicks.Count
                || DraftedPremiums.Any(premium => premium < 0 || premium > 3))) Invalid();
        bool redraft = Phase == ArenaPhase.RedraftPending || Phase == ArenaPhase.Redrafting || Phase == ArenaPhase.Editing;
        if (redraft || RedraftPicks.Count != 0) {
            if (Mode != ArenaMode.Underground || Losses == 0 || drafted.Count != rules.DeckSize || Deck.Count != rules.DeckSize) Invalid();
            foreach (var pick in RedraftPicks)
                if (pick == null || pick.Index < 0 || pick.Index >= rules.OfferSize || !ValidOffer(pick.Offers, rules.OfferSize)
                    || pick.PackageCards?.Count != 0) Invalid();
        } else if (!Deck.SequenceEqual(drafted)) Invalid();
        if (Mode == ArenaMode.Underground) {
            if (EntryGold != rules.EntryGold || Reserve().Count != RedraftPicks.Count) Invalid();
            int due = Math.Min(Losses, rules.MaxLosses - 1) * ExtraPicks;
            int missing = due - RedraftPicks.Count;
            if (missing < 0 || missing > ExtraPicks || Phase == ArenaPhase.RedraftPending && missing != ExtraPicks
                || Phase == ArenaPhase.Redrafting && missing == 0 || Phase == ArenaPhase.Editing && RedraftPicks.Count == 0
                || !Retired && Phase != ArenaPhase.Redrafting
                    && Phase != ArenaPhase.RedraftPending && missing != 0) Invalid();
        }
        bool complete = Deck.Count == rules.DeckSize;
        if (Phase == ArenaPhase.Drafting) {
            if (Hero == null || complete || !ValidOffer(PendingOffers, rules.OfferSize)) Invalid();
            int packageSize = Picks.Count == 0 ? rules.LegendaryPackageSize : 0;
            if (PendingPackages.Count != (packageSize == 0 ? 0 : rules.OfferSize)) Invalid();
            for (int i = 0; i < PendingPackages.Count; i++)
                if (!rules.MatchesStaticPackage(PendingOffers[i], Hero, PendingPackages[i])) Invalid();
        } else if (Phase == ArenaPhase.Redrafting) {
            if (PendingPackages.Count != 0 || !ValidOffer(PendingOffers, rules.OfferSize)) Invalid();
        } else if (PendingOffers.Count != 0 || PendingPackages.Count != 0) Invalid();
        if ((Phase == ArenaPhase.Ready || Phase == ArenaPhase.RewardPending && !Retired) && !complete
            || Phase != ArenaPhase.RewardPending && (Reward != null || Retired || Wins == rules.MaxWins || Losses == rules.MaxLosses)
            || !complete && (Wins != 0 || Losses != 0)) Invalid();
        if (Phase == ArenaPhase.RewardPending) {
            if (!Retired && Wins != rules.MaxWins && Losses != rules.MaxLosses) Invalid();
            ValidateReward(Reward, RunId, Wins, rules);
        }
    }

    // Offers are three distinct card-id-shaped strings (no card lookup: a card retired later must not break a saved run).
    internal static bool ValidOffer(List<string> offers, int size) => offers != null && offers.Count == size
        && offers.All(id => id != null && id.Length > 0 && id.Length <= 64 && id.All(c => char.IsLetterOrDigit(c) || c == '_'))
        && offers.Distinct(StringComparer.Ordinal).Count() == offers.Count;

    // Retail Arena card quality (wiki Arena "Card quality", patch 7.1 note; the client's own DraftManager.GetDraftPremium /
    // IsBestValidPremium): drafted copies use the best premium version owned, tiers in Diamond > Signature > Golden order.
    // A tier whose owned copies reach the deck maximum (1 for a legendary, 2 otherwise) covers every drafted copy of the card
    // (Arena has no copy limit); a shorter tier covers only that many copies (per tier: a Signature copy never spends a Golden
    // one); a Diamond, of which a player can hold one, covers only the first copy. Copies beyond every budget are Normal.
    // The budget is spent per deck slot of that tier, as the client counts them, not per copy number: a Normal first copy
    // drafted before a premium copy was gained still leaves the premium budget whole.
    internal static int NextPremium(bool firstCopy, int usedSignature, int usedGolden, int maxCopies,
        int ownedDiamond, int ownedSignature, int ownedGolden)
    {
        if (firstCopy && ownedDiamond > 0) return 2;
        if (ownedSignature >= maxCopies || usedSignature < ownedSignature) return 3;
        if (ownedGolden >= maxCopies || usedGolden < ownedGolden) return 1;
        return 0;
    }

    // The whole-deck pattern for a collection that never changes mid-draft (tests, and the first copy of a card).
    internal static List<int> PremiumPlan(int copies, int maxCopies, int ownedDiamond, int ownedSignature, int ownedGolden)
    {
        var plan = new List<int>(copies);
        int usedSignature = 0, usedGolden = 0;
        for (int copy = 1; copy <= copies; copy++)
        {
            int premium = NextPremium(copy == 1, usedSignature, usedGolden, maxCopies, ownedDiamond, ownedSignature, ownedGolden);
            plan.Add(premium);
            if (premium == 3) usedSignature++;
            else if (premium == 1) usedGolden++;
        }
        return plan;
    }

    internal static bool ValidRequest(string id) => !string.IsNullOrWhiteSpace(id) && id.Length <= 128 && !id.Any(char.IsControl);
    internal static void Invalid() => throw new InvalidOperationException("Invalid Arena run record.");
    // A paid reward is a receipt: amounts are history (paid under the table and pace of their day), so only shape and bounds are checked.
    internal static void ValidateReward(ArenaReward reward, string runId, int wins, DraftRules rules)
    {
        if (reward == null || reward.PackTypes == null || reward.PackTypes.Count == 0 || reward.PackTypes.Count > 16
            || reward.PackTypes.Any(pack => string.IsNullOrEmpty(pack) || pack.Length > 64) || reward.RunId != runId || reward.Wins != wins
            || wins < 0 || wins > rules.MaxWins || reward.Gold < 0 || reward.Dust < 0 || reward.Gold > 10000000 || reward.Dust > 10000000) Invalid();
    }
}

public sealed class ArenaReceipt
{
    public string RunId;
    public ArenaMode Mode;
    public bool ShouldSerializeMode() => Mode != ArenaMode.Legacy;
    public string EntryRequestId;
    public int RulesVersion;
    public string GrindTier;
    public int Wins, Losses;
    public ArenaReward Reward;
    public bool Retired;
    internal ArenaReceipt Copy() => new ArenaReceipt { RunId = RunId, Mode = Mode, EntryRequestId = EntryRequestId,
        RulesVersion = RulesVersion, GrindTier = GrindTier, Wins = Wins, Losses = Losses,
        Reward = ArenaRun.CopyReward(Reward), Retired = Retired };
}
