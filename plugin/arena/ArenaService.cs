using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using EngineCard = SabberStoneCore.Model.Card;

public sealed class ArenaService : IArenaService, IArenaRedraft
{
    private readonly LocalProfile profile;
    private readonly Func<bool> opponentsAvailable;

    public ArenaMode Mode { get; }

    public ArenaService(LocalProfile profile, Func<bool> opponentsAvailable, ArenaMode mode = ArenaMode.Regular)
    {
        this.profile = profile ?? throw new ArgumentNullException(nameof(profile));
        this.opponentsAvailable = opponentsAvailable ?? throw new ArgumentNullException(nameof(opponentsAvailable));
        if (!Enum.IsDefined(typeof(ArenaMode), mode)) throw new ArgumentOutOfRangeException(nameof(mode));
        Mode = mode;
    }

    // Classic drafts from the installed Classic (VAN_) pool: the selector UI and the service gate share this answer.
    internal static bool ClassicArenaAvailable => ClassicCompatibility.Enabled && LocalDecks.ClassicCards.Value.Length != 0;
    internal static string ClassicAvailabilityError => ClassicCompatibility.Enabled
        ? "Classic cards are unavailable on this client." : ClassicCompatibility.UnavailableReason ?? "Classic is unavailable on this client.";

    public ArenaView View()
    {
        var run = profile.GetArenaRun(Mode);
        var mode = run?.Mode ?? Mode;
        var rules = DraftRules.For(mode, run?.RulesVersion ?? DraftRules.CurrentVersion);
        bool drafting = run?.Phase == ArenaPhase.Drafting || run?.Phase == ArenaPhase.Redrafting;
        var reserve = mode == ArenaMode.Underground ? run?.Reserve() : null;
        var currentRedraft = run?.Phase == ArenaPhase.Redrafting || run?.Phase == ArenaPhase.Editing
            ? run.CurrentRedraft().ToList() : null;
        return new ArenaView {
            UndergroundUnlocked = profile.UndergroundUnlocked,
            PremiumsDisabled = run?.PremiumsDisabled == true,
            Rating = mode == ArenaMode.Regular ? profile.RegularArenaRating :
                mode == ArenaMode.Underground ? profile.UndergroundArenaRating : (double?)null,
            Reserve = reserve?.Select(copy => copy.Id).ToList() ?? new List<string>(),
            ReservePremiums = reserve?.Select(copy => run.PremiumsDisabled ? 0 : copy.Premium).ToList() ?? new List<int>(),
            CurrentRedraft = currentRedraft?.Select(copy => copy.Id).ToList() ?? new List<string>(),
            CurrentRedraftPremiums = currentRedraft?.Select(copy => run.PremiumsDisabled ? 0 : copy.Premium).ToList() ?? new List<int>(),
            RedraftSlot = run?.Phase == ArenaPhase.Redrafting ? run.RedraftPicks.Count % ArenaRun.ExtraPicks + 1 : 0,
            Mode = mode, Phase = run?.Phase ?? ArenaPhase.None, RunId = run?.RunId, Wins = run?.Wins ?? 0, Losses = run?.Losses ?? 0,
            MaxWins = rules.MaxWins, MaxLosses = rules.MaxLosses, MaxSlot = rules.MaxSlot,
            Slot = run == null || run.Hero == null ? 0 : run.Picks.Count + (run.Phase == ArenaPhase.Drafting ? 1 : 0),
            HeroCardId = run?.Hero, HeroOffers = run?.HeroOffers.ToList() ?? new List<string>(),
            Offers = drafting ? run.PendingOffers.ToList() : new List<string>(),
            OfferPackages = run?.PendingPackages ?? new List<List<string>>(),
            OfferPremiums = drafting
                ? run.PendingOffers.Select(id => NextCopyPremium(run, id)).ToList() : new List<int>(),
            OfferPackagePremiums = run?.PendingPackages.Select(package => package.Select(id => NextCopyPremium(run, id)).ToList()).ToList()
                ?? new List<List<int>>(),
            Deck = run?.Deck.ToList() ?? new List<string>(),
            DeckPremiums = PaddedPremiums(run), Reward = ArenaRun.CopyReward(run?.Reward),
            EntryCost = rules.EntryGold, GoldBalance = profile.Gold,
            // Preview only: the generic Standard pack art (Classic runs: the Classic pack). The paid set is chosen when the
            // run ends (by missing copies; a Classic run always pays Classic packs), so no set is promised.
            RewardTable = rules.RewardTable(run?.GrindTier ?? profile.GrindTier.Id, rules.ModePreviewPackType).Select(ArenaRun.CopyReward).ToList()
        };
    }

    // Discarded picks still spend their original tier budgets. Collection changes affect only future picks.
    private int NextCopyPremium(ArenaRun run, string id)
    {
        if (run.PremiumsDisabled) return 0;
        int usedSignature = 0, usedGolden = 0;
        bool first = true;
        foreach (var copy in run.DraftedCopies())
            if (copy.Id == id)
            {
                first = false;
                if (copy.Premium == 3) usedSignature++;
                else if (copy.Premium == 1) usedGolden++;
            }
        var card = KnownCard(id);
        return ArenaRun.NextPremium(first, usedSignature, usedGolden, card != null && card.Rarity == Rarity.LEGENDARY ? 1 : 2,
            profile.OwnedCount(id, 2), profile.OwnedCount(id, 3), profile.OwnedCount(id, 1));
    }

    // Legacy copies and decks with disabled premiums show Normal. Keep the saved pick-time premiums intact.
    internal static List<int> PaddedPremiums(ArenaRun run) => run == null ? new List<int>()
        : run.DeckCopies().Select(copy => run.PremiumsDisabled ? 0 : copy.Premium).ToList();

    // Per-copy premium entries for the drafted deck (match entry and the frozen achievement context), pick order, legacy picks Normal.
    internal static List<LocalDeckCard> PremiumEntries(ArenaRun run) => run == null ? new List<LocalDeckCard>()
        : run.Deck.Zip(PaddedPremiums(run), (id, premium) => new LocalDeckCard { Id = id, Premium = premium }).ToList();

    private static EngineCard KnownCard(string id) { try { return Cards.FromId(id); } catch (KeyNotFoundException) { return null; } }

    private ArenaView Error(string error) { var view = View(); view.Error = error; return view; }
    private ArenaView Change(Action<LocalProfileData> change)
    {
        try { profile.CommitChange(next => { change(next); return true; }); return View(); }
        catch (Exception error) { return Error(error.Message); }
    }

    public ArenaView Begin(string requestId)
    {
        if (!ArenaRun.ValidRequest(requestId)) return Error("Invalid entry request id.");
        if (profile.ArenaRequestSeen(requestId)) {
            // A retry of the entry that started the current run is the same call; any other seen id is spent (its run is gone).
            var current = profile.GetArenaRun(Mode);
            return current != null && current.EntryRequestId == requestId ? View() : Error("Entry request already used.");
        }
        if (Mode == ArenaMode.Legacy) return Error("This Arena mode is unavailable.");
        // Classic drafts need the installed Classic (VAN_) card pool; without it a saved Classic run stays loadable but no new one starts.
        if (Mode == ArenaMode.Classic && !ClassicArenaAvailable) return Error(ClassicAvailabilityError);
        if (profile.GetArenaRun(Mode) != null) return Error("An Arena run is already active.");
        if (profile.Pending != null) return Error("A match is pending.");
        if (profile.HasPendingRewardPresentation || profile.PackRevealPending) return Error("A reward presentation is pending.");
        if (!opponentsAvailable()) return Error("Arena opponents are unavailable.");
        var rules = DraftRules.For(Mode);
        if (profile.Gold < rules.EntryGold) return Error("Arena costs " + rules.EntryGold + " gold. You have " + profile.Gold + " gold.");
        return Change(next => {
            if (next.ArenaEntryRequestIds.Contains(requestId)) throw new InvalidOperationException("Entry request already used.");
            if (next.GetArenaRun(Mode) != null) throw new InvalidOperationException("An Arena run is already active.");
            if (!profile.InfiniteGold && next.GoldBalance < rules.EntryGold)
                throw new InvalidOperationException("Arena costs " + rules.EntryGold + " gold.");
            if (next.ArenaEntryRequestIds.Count >= LocalProfile.MaximumArenaRequests) throw new InvalidOperationException("Arena entry receipt limit reached.");
            string id = Guid.NewGuid().ToString("D");
            long seed = BitConverter.ToInt64(Guid.NewGuid().ToByteArray(), 0);
            if (!profile.InfiniteGold) next.GoldBalance = checked(next.GoldBalance - rules.EntryGold);
            next.SetArenaRun(Mode, new ArenaRun { RunId = id, Mode = Mode, Seed = seed, RulesVersion = rules.Version, GrindTier = next.GrindTier,
                Phase = ArenaPhase.ChoosingHero, HeroOffers = rules.HeroOffers(seed).ToList(), EntryGold = rules.EntryGold, EntryRequestId = requestId });
            next.ArenaEntryRequestIds.Add(requestId);
        });
    }

    public ArenaView Choose(int slot, int index)
    {
        var run = profile.GetArenaRun(Mode);
        if (run == null) return Error("No Arena run.");
        var rules = DraftRules.For(run.Mode, run.RulesVersion);
        if (index < 0 || index >= rules.OfferSize) return Error("Invalid choice index.");
        int expected = run.Hero == null ? 0 : run.Picks.Count + 1;
        if (expected > 0 && slot == expected - 1 && (slot == 0 ? run.HeroIndex : run.Picks[slot - 1].Index) == index) return View();
        if (slot != expected || run.Phase != ArenaPhase.ChoosingHero && run.Phase != ArenaPhase.Drafting)
            return Error("Invalid choice slot.");
        return Change(next => {
            var current = next.FindArenaRun(run.RunId);
            // The profile commit works from its current snapshot. A concurrent choice must never use a stale slot.
            if (current?.RunId != run.RunId || current.Phase != run.Phase || current.Picks.Count != run.Picks.Count)
                throw new InvalidOperationException("Invalid choice slot.");
            // The offer shown is the stored one; the rules generate an offer only when it is first created (next pick below).
            if (slot == 0) {
                current.HeroIndex = index; current.Hero = current.HeroOffers[index]; current.Phase = ArenaPhase.Drafting;
                current.PendingOffers = rules.Offers(current.Seed, 1, current.Hero, current.Deck).ToList();
                if (rules.LegendaryPackageSize > 0)
                    current.PendingPackages = current.PendingOffers.Select(id => rules.PackageFor(id).ToList()).ToList();
            } else {
                var packages = current.PendingPackages;
                var pick = new ArenaPick { Offers = current.PendingOffers, Index = index,
                    PackageCards = packages.Count == 0 ? new List<string>() : packages[index] };
                var cards = new[] { pick.Offers[index] }.Concat(pick.PackageCards).ToList();
                // Packages contain distinct ids. Read each copy's premium before adding the pick to the deck.
                var premiums = cards.Select(id => NextCopyPremium(current, id)).ToList();
                if (Mode == ArenaMode.Underground) current.RecordDraftPremiums(premiums);
                while (current.DeckPremiums.Count < current.Deck.Count) current.DeckPremiums.Add(0);
                current.Picks.Add(pick);
                current.Deck.AddRange(cards);
                current.DeckPremiums.AddRange(premiums);
                current.PendingPackages = new List<List<string>>();
                if (current.Deck.Count == rules.DeckSize) { current.Phase = ArenaPhase.Ready; current.PendingOffers = new List<string>(); }
                else current.PendingOffers = rules.Offers(current.Seed, current.Picks.Count + 1, current.Hero, current.Deck).ToList();
            }
        });
    }

    public ArenaView BeginRedraft()
    {
        if (Mode != ArenaMode.Underground) return Error("Redrafting requires Underground.");
        return Change(next => {
            var run = next.UndergroundArenaRun;
            if (run?.Phase != ArenaPhase.RedraftPending || next.Pending != null)
                throw new InvalidOperationException("No redraft is due.");
            run.Phase = ArenaPhase.Redrafting;
            run.PendingOffers = DraftRules.For(Mode, run.RulesVersion).RedraftOffers(run).ToList();
        });
    }

    public ArenaView Redraft(int slot, int index)
    {
        if (Mode != ArenaMode.Underground) return Error("Redrafting requires Underground.");
        return Change(next => {
            var run = next.UndergroundArenaRun;
            if (run?.Phase != ArenaPhase.Redrafting || slot != run.RedraftPicks.Count % ArenaRun.ExtraPicks + 1
                || index < 0 || index >= run.PendingOffers.Count || next.Pending != null)
                throw new InvalidOperationException("Invalid redraft choice.");
            int premium = NextCopyPremium(run, run.PendingOffers[index]);
            run.RecordDraftPremiums(new[] { premium });
            run.RedraftPicks.Add(new ArenaPick { Offers = run.PendingOffers, Index = index });
            if (slot == ArenaRun.ExtraPicks) {
                run.Phase = ArenaPhase.Editing;
                run.PendingOffers = new List<string>();
            } else run.PendingOffers = DraftRules.For(Mode, run.RulesVersion).RedraftOffers(run).ToList();
        });
    }

    public ArenaView SaveDeck(IReadOnlyList<string> cards, IReadOnlyList<int> premiums = null)
    {
        if (Mode != ArenaMode.Underground) return Error("Editing requires Underground.");
        return Change(next => {
            var run = next.UndergroundArenaRun;
            if (run == null || run.Phase != ArenaPhase.Editing && run.Phase != ArenaPhase.Ready
                || run.RedraftPicks.Count == 0 || cards == null || cards.Count != DraftRules.For(Mode, run.RulesVersion).DeckSize
                || premiums != null && premiums.Count != cards.Count || next.Pending != null)
                throw new InvalidOperationException("Choose 30 cards from this run's draft pool.");
            var pool = run.DraftedCopies().OrderByDescending(copy => ArenaRun.PremiumRank(copy.Premium)).ToList();
            var chosen = new List<int>(cards.Count);
            for (int i = 0; i < cards.Count; i++) {
                int index = pool.FindIndex(copy => copy.Id == cards[i]
                    && (premiums == null || copy.Premium == premiums[i]));
                if (index < 0) throw new InvalidOperationException("Choose 30 cards from this run's draft pool.");
                chosen.Add(pool[index].Premium);
                pool.RemoveAt(index);
            }
            run.Deck = cards.ToList();
            run.DeckPremiums = chosen;
            run.Phase = ArenaPhase.Ready;
        });
    }

    public ArenaView DisablePremiums()
    {
        var run = profile.GetArenaRun(Mode);
        if (run == null || run.Phase == ArenaPhase.RewardPending) return Error("No active Arena draft or deck.");
        if (run.PremiumsDisabled) return View();
        return Change(next => {
            var current = next.FindArenaRun(run.RunId);
            if (current == null || current.Phase == ArenaPhase.RewardPending || next.Pending?.ArenaRunId == current.RunId)
                throw new InvalidOperationException("No editable Arena draft or deck.");
            current.PremiumsDisabled = true;
        });
    }

    public ArenaView Retire()
    {
        var run = profile.GetArenaRun(Mode);
        if (run == null) return Error("No Arena run.");
        if (run.Phase == ArenaPhase.RewardPending) return View();
        if (profile.Pending != null) return Error("A match is pending.");
        return Change(next => {
            var current = next.FindArenaRun(run.RunId);
            if (current == null || current.Phase == ArenaPhase.RewardPending) throw new InvalidOperationException("No matching active Arena run.");
            if (next.Pending != null) throw new InvalidOperationException("A match is pending.");
            current.End(true, LocalProfile.ArenaRewardPack(next, current));
            LocalProfile.PayArenaReward(next, current);
        });
    }

    public ArenaView AcknowledgeReward(string runId)
    {
        var run = profile.GetArenaRun(Mode);
        if (run?.RunId != runId && profile.ArenaReceiptSeen(runId, Mode)) return View();
        if (run?.Phase != ArenaPhase.RewardPending || run.RunId != runId) return Error("No matching Arena reward.");
        return Change(next => {
            var current = next.FindArenaRun(runId);
            if (current?.Phase != ArenaPhase.RewardPending) throw new InvalidOperationException("No matching Arena reward.");
            next.SetArenaRun(current.Mode, null);
        });
    }

    // Ready only. The plugin binds MatchStarter (LocalLadder.StartArenaMatch): it builds the drafted deck, picks the Arena NPC and
    // stages the native match. Builds without the plugin (unit tests) have none, so the start is refused with a reason.
    public bool StartMatch(out string error)
    {
        var run = profile.GetArenaRun(Mode);
        if (run == null || run.Phase != ArenaPhase.Ready) { error = "No Ready Arena run."; return false; }
        if (profile.Pending != null) { error = "A match is pending."; return false; }
        if (profile.HasPendingRewardPresentation || profile.PackRevealPending) { error = "A reward presentation is pending."; return false; }
        var starter = ArenaMatchHook.MatchStarter;
        if (starter == null) { error = "Arena matches are not available here."; return false; }
        return starter(run, out error);
    }
}

internal delegate bool ArenaMatchStarter(ArenaRun run, out string error);

internal static class ArenaMatchHook
{
    internal static ArenaMatchStarter MatchStarter;   // set by the plugin when a save is bound
}

public sealed partial class LocalProfile
{
    internal const int MaximumArenaRequests = MaximumRecords;
    private const int MaximumArenaReceipts = 20;
    // A resumed results screen returns directly to DRAFT, without visiting the mode picker.
    internal ArenaMode ArenaModeOnStartup
    {
        get {
            var mode = data.FindArenaRun(PendingRewardPresentation?.ArenaRunId)?.Mode;
            return mode == null || mode == ArenaMode.Legacy ? ArenaMode.Regular : mode.Value;
        }
    }

    public ArenaRun ArenaRun => GetArenaRun(ArenaMode.Regular);
    public ArenaRun GetArenaRun(ArenaMode mode) => data.GetArenaRun(mode)?.Copy();
    public ArenaRun FindArenaRun(string runId) => data.FindArenaRun(runId)?.Copy();
    internal ArenaRun FindArenaRunByDeckKey(string key) => data.FindArenaRunByDeckKey(key)?.Copy();
    public double UndergroundArenaRating => data.UndergroundArenaRating;
    public bool UndergroundUnlocked => true;
    public double RegularArenaRating => data.RegularArenaRating;
    public int RegularArenaLifetimeWins => data.RegularArenaLifetimeWins;
    internal bool ArenaRequestSeen(string id) => data.ArenaEntryRequestIds.Contains(id);
    internal bool ArenaReceiptSeen(string id, ArenaMode mode) => data.ArenaReceipts.Any(row => row.RunId == id
        && (row.Mode == mode || mode == ArenaMode.Regular && row.Mode == ArenaMode.Legacy));

    // The pack set a run pays into: Regular/Legacy weight the Standard sets by missing copies; Classic pays Classic packs only.
    internal static string ArenaRewardPack(LocalProfileData next, ArenaRun run) =>
        run.Mode == ArenaMode.Classic ? FairPackRules.Classic
        : RewardPackSet(next, new LocalMatchRecord { Id = run.RunId, Seed = unchecked((int)run.Seed) });

    // The match receipt, run progress and any terminal payout share one profile commit.
    private static ArenaRun SettleArenaMatch(LocalProfileData next, ArenaRun run, string result)
    {
        string pack = ArenaRewardPack(next, run);
        var settled = run.SettleMatch(result, pack);
        next.SetArenaRun(settled.Mode, settled);
        if (settled.Phase == ArenaPhase.RewardPending) PayArenaReward(next, settled);
        return settled;
    }

    internal static void PayArenaReward(LocalProfileData next, ArenaRun run)
    {
        if (run.Phase != ArenaPhase.RewardPending || run.Reward == null || next.ArenaReceipts.Any(row => row.RunId == run.RunId))
            throw new InvalidOperationException("Arena reward already paid or not due.");
        next.GoldBalance = checked(next.GoldBalance + run.Reward.Gold);
        next.DustBalance = checked(next.DustBalance + run.Reward.Dust);
        foreach (string pack in run.Reward.PackTypes) AddPacks(next, pack, 1);
        next.ArenaReceipts.Add(new ArenaReceipt { RunId = run.RunId, Mode = run.Mode, EntryRequestId = run.EntryRequestId,
            RulesVersion = run.RulesVersion, GrindTier = run.GrindTier, Wins = run.Wins, Losses = run.Losses,
            Reward = ArenaRun.CopyReward(run.Reward), Retired = run.Retired });
        if (next.ArenaReceipts.Count > MaximumArenaReceipts) {
            int shown = next.ArenaReceipts.FindIndex(row => next.FindArenaRun(row.RunId)?.Phase != ArenaPhase.RewardPending);
            next.ArenaReceipts.RemoveAt(shown);
        }
    }

    private static void ValidateArena(LocalProfileData next)
    {
        if (next.ArenaReceipts == null || next.ArenaEntryRequestIds == null || next.ArenaReceipts.Count > MaximumArenaReceipts
            || next.ArenaEntryRequestIds.Count > MaximumArenaRequests || next.ArenaEntryRequestIds.Any(id => !ArenaRun.ValidRequest(id))
            || next.ArenaEntryRequestIds.Distinct(StringComparer.Ordinal).Count() != next.ArenaEntryRequestIds.Count
            || next.ArenaReceipts.Any(row => row == null)
            || next.ArenaReceipts.Select(row => row.RunId).Distinct(StringComparer.Ordinal).Count() != next.ArenaReceipts.Count
            || next.ArenaReceipts.Select(row => row.EntryRequestId).Distinct(StringComparer.Ordinal).Count() != next.ArenaReceipts.Count) ArenaRun.Invalid();
        if (next.ArenaRun != null && next.ArenaRun.Mode != ArenaMode.Legacy && next.ArenaRun.Mode != ArenaMode.Regular
            || next.ClassicArenaRun != null && next.ClassicArenaRun.Mode != ArenaMode.Classic
            || next.UndergroundArenaRun != null && next.UndergroundArenaRun.Mode != ArenaMode.Underground) ArenaRun.Invalid();
        foreach (var row in next.ArenaReceipts) {
            var rules = DraftRules.For(row.Mode, row.RulesVersion);
            if (!Guid.TryParseExact(row.RunId, "D", out _) || !next.ArenaEntryRequestIds.Contains(row.EntryRequestId)
                || !GrindTiers.IsKnown(row.GrindTier) || row.Wins < 0 || row.Wins > rules.MaxWins || row.Losses < 0 || row.Losses > rules.MaxLosses
                || row.Wins == rules.MaxWins && row.Losses == rules.MaxLosses
                || row.Retired && (row.Wins == rules.MaxWins || row.Losses == rules.MaxLosses)
                || !row.Retired && row.Wins != rules.MaxWins && row.Losses != rules.MaxLosses) ArenaRun.Invalid();
            ArenaRun.ValidateReward(row.Reward, row.RunId, row.Wins, rules);
        }
        var undergroundHistory = next.Matches.Where(match => match.ArenaMode == ArenaMode.Underground && ArenaRules.IsArena(match.Mode))
            .ToLookup(match => match.ArenaRunId, StringComparer.Ordinal);
        var undergroundRules = DraftRules.For(ArenaMode.Underground);
        foreach (var history in undergroundHistory) {
            int wins = 0, losses = 0;
            foreach (var match in history) {
                if (wins == undergroundRules.MaxWins || losses == undergroundRules.MaxLosses) ArenaRun.Invalid();
                if (match.Result == "Won") wins++;
                if (ArenaRun.IsLoss(match.Result)) losses++;
                if (match.ArenaWins != wins || match.ArenaLosses != losses) ArenaRun.Invalid();
            }
        }
        var runIds = new HashSet<string>(StringComparer.Ordinal);
        var entryIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var run in next.ActiveArenaRuns()) {
            run.Validate();
            if (run.Mode == ArenaMode.Underground) {
                var last = undergroundHistory[run.RunId].LastOrDefault();
                if (run.Wins != (last?.ArenaWins ?? 0)
                    || run.Losses != (last?.ArenaLosses ?? 0)
                    || (run.Phase == ArenaPhase.RedraftPending || run.Phase == ArenaPhase.Redrafting || run.Phase == ArenaPhase.Editing)
                        && !ArenaRun.IsLoss(last?.Result)) ArenaRun.Invalid();
                if (next.Pending?.ArenaRunId == run.RunId && next.Pending.ArenaPlayableRedraftCardId != null
                    && next.Pending.ArenaPlayableRedraftCardId != run.PlayableRedraftCard()) ArenaRun.Invalid();
            }
            if (!runIds.Add(run.RunId) || !entryIds.Add(run.EntryRequestId)
                || !next.ArenaEntryRequestIds.Contains(run.EntryRequestId)) ArenaRun.Invalid();
            var receipt = next.ArenaReceipts.SingleOrDefault(row => row.RunId == run.RunId || row.EntryRequestId == run.EntryRequestId);
            if (run.Phase != ArenaPhase.RewardPending) { if (receipt != null) ArenaRun.Invalid(); }
            else if (receipt == null || receipt.RunId != run.RunId || receipt.EntryRequestId != run.EntryRequestId
                || receipt.Mode != run.Mode || receipt.Wins != run.Wins || receipt.Losses != run.Losses || receipt.Retired != run.Retired
                || receipt.GrindTier != run.GrindTier || receipt.RulesVersion != run.RulesVersion
                || receipt.Reward.Gold != run.Reward.Gold || receipt.Reward.Dust != run.Reward.Dust
                || !receipt.Reward.PackTypes.SequenceEqual(run.Reward.PackTypes)) ArenaRun.Invalid();
        }
    }
}
