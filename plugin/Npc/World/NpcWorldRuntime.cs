using System;
using System.Collections.Generic;
using System.Linq;

// WP4. Process-wide world state for the live plugin and the harness. Installs NpcWorldHooks; nothing else in the
// codebase mutates the hooks. Not installed => every seam behaves exactly as before (golden catalog only).
public static class NpcWorldRuntime
{
    public static NpcWorld World { get; private set; }
    public static IMatchmaker Matchmaker { get; private set; }
    public static NpcLegendField Legend { get; private set; }
    // The encounter of the match being started/played; set by LocalLadder.StartSelected, cleared on settle/abandon.
    public static NpcEncounter Active { get; private set; }
    // #37 Standard Casual queue; null when no Casual catalog loaded (Casual then plays legacy opponents, still unranked).
    public static CasualMatchmaker Casual { get; private set; }
    // Arena (#6) opponents: drafted decks met by run record; null when no Arena catalog loaded (Arena matches then refuse to start).
    public static ArenaMatchmaker Arena { get; private set; }
    // Classic Arena opponents: the Classic catalog's VAN_ drafts (npc-arena-classic-*); null without it, so Classic Arena
    // matches refuse to start while the run itself (draft, rewards) keeps working.
    public static ArenaMatchmaker ClassicArena { get; private set; }
    public const string ArenaReason = "arena";

    private static readonly object planGate = new object();
    private static readonly Dictionary<string, DeckPlan> plans = new Dictionary<string, DeckPlan>(StringComparer.Ordinal);
    public static LadderMatchmaker ClassicRanked { get; private set; }
    public static CasualMatchmaker ClassicCasual { get; private set; }
    public static LadderMatchmaker WildRanked { get; private set; }
    public static CasualMatchmaker WildCasual { get; private set; }
    private static Func<string, LocalDeck> classicResolver;
    private static Func<IReadOnlyList<PopulationDeck>> classicPopulation;
    private static Func<string, LocalDeck> wildResolver;
    private static Func<string, LocalDeck> deckResolver;
    private static bool clientSeams;

    // Client seam (set by InstallClientSeams): NPC id of the saved, unsettled match that plays this deck id, else null.
    // It pins that deck (served even if a later library un-admits it) and names it after the NPC while Active is unset.
    public static Func<string, string> PendingNpcForDeck { get; private set; }

    internal static bool HasClassicOpponents => ClassicRanked != null && ClassicCasual != null;
    internal static bool HasWildOpponents => WildRanked != null && WildCasual != null;

    public static bool Installed { get { return World != null; } }

    public static void Install(NpcWorld world, IMatchmaker matchmaker)
    {
        if (world == null) throw new ArgumentNullException(nameof(world));
        if (matchmaker == null) throw new ArgumentNullException(nameof(matchmaker));
        ClearClassic();
        World = world; Matchmaker = matchmaker; Active = null; Casual = null; Arena = null; ClassicArena = null;
        Legend = (matchmaker as LadderMatchmaker)?.Legend ?? new NpcLegendField(world);
        lock (planGate) plans.Clear();
        deckResolver = world.Catalogs.Decks.LocalDeckResolver(NameForDeck, true, IsReferencedDeck);
        NpcWorldHooks.ProfileForDeck = ProfileForDeck;
        NpcWorldHooks.PlanForId = PlanForId;
        NpcWorldHooks.DecoratePilot = DecoratePilot;
        NpcWorldHooks.MulliganFor = MulliganFor;
        // Lazy: built on first use by an inferred-prior brain only, so boot never depends on it.
        var population = new Lazy<IReadOnlyList<PopulationDeck>>(() => world.Catalogs.Decks.Population());
        NpcWorldHooks.Population = () => population.Value;
        NpcWorldHooks.ArenaPopulation = null;
    }

    // The Casual catalog's decks must already be in World.Catalogs.Decks (CasualDeckCatalog.MergeInto): plans and
    // LocalDecks.Get resolve them there, served only while an encounter references them (admission "casual").
    public static void InstallCasual(CasualDeckCatalog catalog)
    {
        if (World == null) throw new InvalidOperationException("NpcWorldRuntime.Install must run first.");
        if (catalog == null) throw new ArgumentNullException(nameof(catalog));
        var missing = catalog.Decks.FirstOrDefault(d => !ReferenceEquals(World.Catalogs.Decks.Find(d.Id), d));
        if (missing != null) throw new InvalidOperationException("Casual deck not merged into the world library: " + missing.Id);
        Casual = new CasualMatchmaker(World, catalog, Legend);
    }

    // The Arena catalog's decks must already be in World.Catalogs.Decks (ArenaDeckCatalog.MergeInto), like Casual's.
    public static void InstallArena(ArenaDeckCatalog catalog)
    {
        if (World == null) throw new InvalidOperationException("NpcWorldRuntime.Install must run first.");
        if (catalog == null) throw new ArgumentNullException(nameof(catalog));
        var missing = catalog.Decks.FirstOrDefault(d => !ReferenceEquals(World.Catalogs.Decks.Find(d.Id), d));
        if (missing != null) throw new InvalidOperationException("Arena deck not merged into the world library: " + missing.Id);
        Arena = new ArenaMatchmaker(World, catalog);
        var population = catalog.Library.ArenaPopulation(); NpcWorldHooks.ArenaPopulation = () => population;
    }

    public static void InstallClassic(NpcDeckLibrary library, ArenaDeckCatalog arenaClassic = null)
    {
        if (World == null || library.ActiveMeta != "classic") throw new InvalidOperationException("Classic world requires a Classic library.");
        var errors = library.Validate();
        if (errors.Count != 0) throw new InvalidOperationException(string.Join("; ", errors));
        foreach (var entry in library.Decks)
        {
            if (!entry.IsClassic || entry.Sideboards.Count != 0 || !entry.Cards.All(c => LocalDecks.IsLegalClassicCard(c.Id)))
                throw new InvalidOperationException("Illegal Classic NPC deck: " + entry.Id);
            NpcDeckLibrary.ToLocalDeck(entry, entry.Name).Build();
        }

        // Stable identities and ratings keep saved head-to-head and Legend numbers meaningful across formats.
        // Each identity has a budget and competitive list in each of two classes, independent of the player's deck.
        var classes = library.Admitted.Select(d => d.Class).Distinct().OrderBy(c => c, StringComparer.Ordinal).ToArray();
        if (classes.Length != 9) throw new InvalidOperationException("Expected nine Classic NPC classes.");
        var identities = World.All.Select((npc, index) => {
            var preferred = npc.FavoriteClasses.FirstOrDefault(classes.Contains) ?? classes[index % classes.Length];
            var second = classes[(Array.IndexOf(classes, preferred) + 1 + index % (classes.Length - 1)) % classes.Length];
            var decks = library.Admitted.Where(d => d.Class == preferred || d.Class == second).Select(d => d.Id);
            return new NpcIdentity(npc.Id, npc.Version, npc.DisplayName, npc.Bio, npc.Notable, npc.HomeRating,
                npc.PersonalityId, npc.Taste, new[] { preferred, second }, decks, null, null, npc.CardBack, npc.SkillId);
        }).ToArray();
        var original = World.Catalogs;
        var catalogs = new NpcWorldCatalogs(library, original.Skills, original.Personalities, identities.Where(n => n.Notable), original.Names, original.Cosmetics);
        var world = new NpcWorld(World.WorldVersion, World.WorldSeed, catalogs, identities);
        var ranked = new LadderMatchmaker(world);
        var casualLibrary = new NpcDeckLibrary(library.Schema, library.LibraryVersion, library.ActiveMeta, library.Decks.Where(d => d.Admission == "casual"));
        var casual = new CasualMatchmaker(world, new CasualDeckCatalog(casualLibrary, null), ranked.Legend);
        var population = GoldenData.Copy(library.Decks.Select(d => new PopulationDeck(d.Id, LocalDecks.HeroClass(d.Hero), d.ExpandedCardIds()))
            .Concat(LocalDecks.ClassicStarters.Select(d => new PopulationDeck(d.Id, LocalDecks.HeroClass(d.Hero), d.CardIds))));
        ClassicRanked = ranked;
        ClassicCasual = casual;
        classicPopulation = () => population;
        // Drafts allow repeated cards. Keep them out of constructed validation, ladder, Casual and inference.
        ClassicArena = null;
        if (arenaClassic != null) {
            try {
                var playable = arenaClassic.Keep(deck => {
                    if (!deck.IsClassic || library.Find(deck.Id) != null || deck.Sideboards.Count != 0
                        || deck.Cards.Any(card => !LocalDecks.IsLegalClassicCard(card.Id))) return false;
                    try { NpcDeckLibrary.ToLocalDeck(deck, deck.Name).Build(); return true; }
                    catch (InvalidOperationException) { return false; }
                });
                var combined = playable.MergeInto(library);
                ClassicArena = new ArenaMatchmaker(world, playable);
                library = combined;
            } catch (Exception failure) when (!(failure is OutOfMemoryException)) {
                Say(DecorationLog, "Classic Arena unavailable: " + failure.Message);
            }
        }
        classicResolver = library.LocalDeckResolver(NameForDeck, true, IsReferencedDeck);
    }

    public static void InstallWild(NpcDeckLibrary library)
    {
        if (World == null || library.ActiveMeta != "wild") throw new InvalidOperationException("Wild world requires a Wild library.");
        var errors = library.Validate();
        if (errors.Count != 0) throw new InvalidOperationException(string.Join("; ", errors));
        foreach (var entry in library.Decks)
        {
            if (!entry.IsWild || !entry.Cards.All(c => LocalDecks.IsLegalWildCard(c.Id)))
                throw new InvalidOperationException("Illegal Wild NPC deck: " + entry.Id);
            NpcDeckLibrary.ToLocalDeck(entry, entry.Name).Build();
        }
        var classes = library.Admitted.Select(d => d.Class).Distinct().OrderBy(c => c, StringComparer.Ordinal).ToArray();
        if (classes.Length < 2) throw new InvalidOperationException("Expected at least two Wild NPC classes.");
        var allWildHeroes = library.Decks.Select(d => d.Hero).Where(h => h != null).Distinct(StringComparer.Ordinal)
            .OrderBy(h => h, StringComparer.Ordinal).ToArray();
        var identities = World.All.Select((npc, index) => {
            var preferred = npc.FavoriteClasses.FirstOrDefault(classes.Contains) ?? classes[index % classes.Length];
            var second = classes[(Array.IndexOf(classes, preferred) + 1 + index % (classes.Length - 1)) % classes.Length];
            var pools = library.Admitted.Where(d => d.Class == preferred || d.Class == second).ToArray();
            var decks = pools.Select(d => d.Id);
            // Unlike Classic (intentionally base heroes), keep each NPC's Standard hero skins and, for skinned NPCs,
            // fill Wild-only classes (including Casual catalog classes) with a deterministic curated skin.
            var skins = npc.HeroSkins.ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
            var powers = npc.HeroSkinPowers.ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
            bool skinned = npc.HeroSkins.Values.Any(s => !string.IsNullOrEmpty(s));
            var cosmetics = World.Catalogs.Cosmetics;
            foreach (string hero in allWildHeroes)
            {
                if (skins.ContainsKey(hero)) continue;
                IReadOnlyList<string> options;
                if (!skinned || cosmetics?.HeroSkinsByHero == null
                    || !cosmetics.HeroSkinsByHero.TryGetValue(hero, out options) || options == null || options.Count == 0) continue;
                int skinSeed = StableSeed.Derive(World.WorldSeed, WildSkinTag, Hash(npc.Id ?? ""), Hash(hero));
                string skin = options[StableSeed.Index(skinSeed, options.Count)];
                skins[hero] = skin;
                string power;
                if (cosmetics.HeroSkinPowers != null && cosmetics.HeroSkinPowers.TryGetValue(skin, out power)) powers[skin] = power;
            }
            return new NpcIdentity(npc.Id, npc.Version, npc.DisplayName, npc.Bio, npc.Notable, npc.HomeRating,
                npc.PersonalityId, npc.Taste, new[] { preferred, second }, decks, skins, powers, npc.CardBack, npc.SkillId);
        }).ToArray();
        var original = World.Catalogs;
        var catalogs = new NpcWorldCatalogs(library, original.Skills, original.Personalities, identities.Where(n => n.Notable), original.Names, original.Cosmetics);
        var world = new NpcWorld(World.WorldVersion, World.WorldSeed, catalogs, identities);
        var ranked = new LadderMatchmaker(world);
        var casualDecks = library.Decks.Where(d => d.Admission == "casual").ToArray();
        var casualLibrary = new NpcDeckLibrary(library.Schema, library.LibraryVersion, library.ActiveMeta,
            casualDecks.Length != 0 ? casualDecks : library.Admitted);
        var casual = new CasualMatchmaker(world, new CasualDeckCatalog(casualLibrary, null), ranked.Legend);
        WildRanked = ranked;
        WildCasual = casual;
        wildResolver = library.LocalDeckResolver(NameForDeck, true, IsReferencedDeck);
    }

    private const long WildSkinTag = 0x57444c53;    // "WDLS"
    private static int Hash(string text)
    {
        unchecked { uint h = 2166136261; foreach (char c in text) h = (h ^ c) * 16777619; return (int)h; }
    }

    private static void ClearClassic()
    {
        ClassicRanked = null; ClassicCasual = null; classicResolver = null; classicPopulation = null; ClassicArena = null;
        WildRanked = null; WildCasual = null; wildResolver = null;
        NpcWorldHooks.ClassicPopulation = null;
    }

    // Tests and failed boot: back to the golden-only behaviour.
    public static void Uninstall()
    {
        ClearClassic();
        NpcWorldHooks.Reset();
        if (clientSeams)
        {
            LocalDecks.ExternalDecks = null;
            PlaytestQueue.WorldProfileResolver = null;
            clientSeams = false;
        }
        PendingNpcForDeck = null; DecorationLog = null; DifficultyLog = null; difficultyLogged = null;
        World = null; Matchmaker = null; Legend = null; Active = null; Casual = null; Arena = null; ClassicArena = null; deckResolver = null;
        lock (planGate) plans.Clear();
    }

    // The live client's seams on top of Install's hooks: S5 (LocalDecks.ExternalDecks) and S10 (playtest world ids).
    // The harness sets LocalDecks.ExternalDecks itself and never calls this.
    public static void InstallClientSeams(Func<string, string> pendingNpcForDeck)
    {
        if (World == null) throw new InvalidOperationException("NpcWorldRuntime.Install must run first.");
        PendingNpcForDeck = pendingNpcForDeck;
        LocalDecks.ExternalDecks = DeckForId;
        PlaytestQueue.WorldProfileResolver = PlaytestProfile;
        clientSeams = true;
    }

    // Seam S11 body (plugin NpcWorldBoot.TryInstall): generate, install hooks and client seams, then check that an admitted
    // library deck resolves through LocalDecks.Get and builds exactly as the native side will use it. Any failure
    // uninstalls everything, so ladder play keeps LocalDecks.NextOpponent and playtests keep the golden ids.
    public static bool TryInstallClient(Func<NpcWorld> generate, Func<string, string> pendingNpcForDeck, Action<string> log,
        CasualDeckCatalog casual = null, ArenaDeckCatalog arena = null)
    {
        try
        {
            if (generate == null) throw new ArgumentNullException(nameof(generate));
            var world = generate();
            Install(world, new LadderMatchmaker(world));
            InstallClientSeams(pendingNpcForDeck);
            DecorationLog = RateLimited(log);
            DifficultyLog = log;   // one line per match, never rate limited: the log must show every match's level
            // Prefer a library-only deck: golden decks also live in LocalDecks.NpcDecks and would not exercise the seam.
            var admitted = world.Catalogs.Decks.Admitted.ToList();
            var sample = admitted.FirstOrDefault(d => !LocalDecks.NpcDecks.Any(deck => deck.Id == d.Id)) ?? admitted.FirstOrDefault()
                ?? throw new InvalidOperationException("The NPC deck library has no admitted deck.");
            LocalDecks.Get(sample.Id).Build();
            if (casual != null) TryInstallCasual(casual, log);
            if (arena != null) TryInstallArena(arena, log);
            Say(log, "npc-world installed: " + Summary());
            return true;
        }
        catch (Exception failure)
        {
            try { Uninstall(); } catch (Exception) { }
            Say(log, "npc-world boot failed; using legacy opponents: " + failure);
            return false;
        }
    }

    // A broken Casual catalog never blocks ranked play: a deck that collided with a ranked id or does not build is dropped
    // alone; with none left, Casual falls back to legacy opponents (still unranked).
    internal static void TryInstallCasual(CasualDeckCatalog casual, Action<string> log)
    {
        try
        {
            InstallCasual(casual.Keep(deck => {
                if (!ReferenceEquals(World.Catalogs.Decks.Find(deck.Id), deck)) { Say(log, "npc-world casual deck dropped (id taken): " + deck.Id); return false; }
                try { NpcDeckLibrary.ToLocalDeck(deck, deck.Name).Build(); return true; }
                catch (Exception error) { Say(log, "npc-world casual deck dropped: " + deck.Id + ": " + error.Message); return false; }
            }));
        }
        catch (Exception failure) { Casual = null; Say(log, "npc-world casual queue unavailable: " + failure.Message); }
    }

    // A broken Arena catalog never blocks ranked or Casual play: a deck that collided or does not build is dropped alone; with too
    // few left, Arena matches are unavailable (the run itself, draft and rewards need no opponent catalog).
    internal static void TryInstallArena(ArenaDeckCatalog arena, Action<string> log)
    {
        try
        {
            InstallArena(arena.Keep(deck => {
                if (!ReferenceEquals(World.Catalogs.Decks.Find(deck.Id), deck)) { Say(log, "npc-world arena deck dropped (id taken): " + deck.Id); return false; }
                try { NpcDeckLibrary.ToLocalDeck(deck, deck.Name).Build(); return true; }
                catch (Exception error) { Say(log, "npc-world arena deck dropped: " + deck.Id + ": " + error.Message); return false; }
            }));
        }
        catch (Exception failure) { Arena = null; Say(log, "npc-world arena queue unavailable: " + failure.Message); }
    }

    // One boot line: NPC count, admitted decks, Legend field size (match index 0).
    public static string Summary()
    {
        var world = World;
        if (world == null) return "not installed";
        var decks = world.Catalogs.Decks;
        return world.All.Count + " NPCs (" + world.All.Count(n => n.Notable) + " notables), decks admitted "
            + decks.Admitted.Count() + "/" + decks.Decks.Count + ", Legend field " + (Legend?.Field(0).Count ?? 0)
            + ", casual decks " + (Casual?.Catalog.Decks.Count ?? 0) + ", arena decks " + (Arena?.Catalog.Decks.Count ?? 0);
    }

    private static void Say(Action<string> log, string message)
    {
        try { log?.Invoke(message); } catch (Exception) { }
    }

    // Host log wrapper for the world seams (hook failures can repeat every frame or every lookup): each distinct message
    // is written at most perMessage times, then one "suppressed" line; after total lines one final cap line, then nothing.
    public static Action<string> RateLimited(Action<string> sink, int perMessage = 3, int total = 200)
    {
        if (sink == null) return null;
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        int written = 0;
        return message =>
        {
            string line = null;
            lock (seen)
            {
                string key = message == null ? "" : message.Length > 200 ? message.Substring(0, 200) : message;
                int count;
                seen.TryGetValue(key, out count);
                seen[key] = ++count;
                if (written > total) return;
                if (written == total) line = "npc-world log cap reached (" + total + " lines); further messages suppressed";
                else if (count <= perMessage) line = message;
                else if (count == perMessage + 1) line = "(repeated; further copies suppressed) " + message;
                if (line != null) written++;
            }
            if (line != null) Say(sink, line);
        };
    }

    // Experimental Options switch (NativeDeckInferenceOption; null in the harness): the NPC reads the player's deck by fair
    // inference for matches begun while it returns true. Off, Begin keeps the encounter object itself: the shipping search.
    public static Func<bool> InferredReplyPrior { get; set; }

    public static void Begin(NpcEncounter encounter)
    {
        if (encounter == null) throw new ArgumentNullException(nameof(encounter));
        NpcWorldHooks.ClassicPopulation = encounter.Deck?.IsClassic == true ? classicPopulation : null;
        bool inferred = InferredReplyPrior?.Invoke() == true;
        // Broken inference lists must not refuse the match: it runs the shipping prior, and NPC_REPLY_PRIOR says so.
        try { if (InferredReplyPrior != null) DeckInference.NewMatch(inferred); }
        catch (Exception error)
        {
            inferred = false;
            Say(DecorationLog, "npc deck inference unavailable; class prior for this match: " + error.GetType().Name + ": " + error.Message);
        }
        // Arena: the opponent's deck was drafted, so the NPC predicts its hand from the drafted decks, not constructed lists.
        // Only an Arena encounter (Reason "arena") gets it; every other match keeps its own prior and the same encounter object.
        // A Classic Arena deck is not in the modern drafted-deck table, so it keeps the class prior (never a Wild-card prior).
        Active = encounter.Reason == ArenaReason && encounter.Deck?.IsClassic != true && ArenaReplyTable.DeckCount() > 0
            ? encounter.WithReplyPrior(ReplyPrior.Arena)
            : inferred && encounter.Reason != ArenaReason ? encounter.WithReplyPrior(ReplyPrior.Inferred) : encounter;
        // One line per match: a start begins the same encounter twice (deck resolve, then the start itself).
        if (ReferenceEquals(encounter, difficultyLogged)) return;
        difficultyLogged = encounter;
        Say(DifficultyLog, "NPC_DIFFICULTY level=" + (encounter.Difficulty ?? NpcDifficultyIds.Hard) + " position=" + encounter.DifficultyPosition
            + " npc=" + encounter.Npc?.Id + " deck=" + encounter.Deck?.Id + " core=" + NpcDifficultyShaper.IsCoreDeck(encounter.Deck)
            + " skill=" + encounter.Skill?.Id + " planNodes=" + encounter.Profile?.Budget.PlanNodes + " rating=" + encounter.Rating.ToString("F0", System.Globalization.CultureInfo.InvariantCulture));
    }

    public static void End() { Active = null; NpcWorldHooks.ClassicPopulation = null; }

    // Legend number of a rating at the given match count; null while no world is installed.
    public static int? LegendNumber(double rating, int matchIndex) =>
        Legend == null ? (int?)null : Legend.LegendNumber(rating, matchIndex);

    // An NPC opponent's Legend number, counting a Legend player (playerRating) beside it; null while no world is installed.
    public static int? OpponentLegendNumber(double rating, int matchIndex, double? playerRating) =>
        Legend == null ? (int?)null : Legend.OpponentLegendNumber(rating, matchIndex, playerRating);

    // Hook bodies (NpcWorldHooks.*). Only the Active encounter's deck resolves to a world profile.
    internal static NpcProfile ProfileForDeck(string deckId)
    {
        var active = Active;
        return active != null && active.Profile != null && active.Deck != null && active.Deck.Id == deckId ? active.Profile : null;
    }

    // "auto:<deckId>" resolves to the derived plan (overlaid by the deck's hand-written plan when it has one);
    // a non-auto id that some library deck declares as its hand-written PlanId resolves to the derived plan too.
    internal static DeckPlan PlanForId(string planId)
    {
        var world = World;
        if (world == null || planId == null) return null;
        lock (planGate)
        {
            DeckPlan plan;
            if (plans.TryGetValue(planId, out plan)) return plan;
            NpcDeckEntry deck; bool auto = AutoDeckPlan.IsAutoPlanId(planId);
            if (auto) {
                var id = planId.Substring(AutoDeckPlan.Prefix.Length);
                deck = world.Catalogs.Decks.Find(id) ?? ClassicRanked?.World.Catalogs.Decks.Find(id)
                    ?? WildRanked?.World.Catalogs.Decks.Find(id) ?? ClassicArena?.Catalog.Library.Find(id);
            }
            else deck = world.Catalogs.Decks.Decks.FirstOrDefault(d => d.PlanId == planId);
            if (deck == null) return null;
            plan = AutoDeckPlan.Derive(deck);
            // Static catalog only (DeckPlans.All): ForId would call back into this hook.
            var handWritten = auto && deck.PlanId != null ? DeckPlans.All.SingleOrDefault(p => p.Id == deck.PlanId) : null;
            if (handWritten != null) plan = AutoDeckPlan.Overlay(plan, handWritten);
            plans[planId] = plan;
            return plan;
        }
    }

    // Wraps the golden pilot with the encounter's skill. Elite tiers (no mistakes, no softmax) keep the plain pilot.
    // SkilledPilot rebuilds its own variants (no-reply, no-lethal) from the inner GoldenPilot, so no extra pilot is built
    // here (a ReplyK=0 GoldenPilot throws in CardFrequencies). Live 2026-10-25: a decorator that cannot run must never
    // drop the NPC to the legacy LocalBot; GuardedSkilledPilot falls back to the undecorated pilot instead.
    internal static IGoldenPilot DecoratePilot(NpcProfile profile, IGoldenPilot pilot)
    {
        var active = Active;
        if (active == null || active.Skill == null || active.Profile == null || profile == null || profile.Id != active.Profile.Id) return pilot;
        var skill = active.Skill;
        if (skill.Mistakes.Count == 0 && skill.Temperature <= 0) return pilot;
        var inner = pilot as IFrameSlicedGoldenPilot;
        if (inner == null) return pilot;
        IFrameSlicedGoldenPilot skilled;
        try { skilled = new SkilledPilot(inner, null, skill, active.MatchSeed); }
        catch (Exception error)
        {
            Say(DecorationLog, "npc=" + profile.Id + " skill decorator unavailable; plain golden pilot: " + error.GetType().Name + ": " + error.Message);
            return pilot;
        }
        return new GuardedSkilledPilot(profile.Id, skilled, inner, DecorationLog);
    }

    // Host log for DecoratePilot fallbacks (the live plugin sets it at boot; null in the harness).
    public static Action<string> DecorationLog { get; set; }
    // Host log for the NPC_DIFFICULTY line every Begin writes (the live plugin sets it at boot; null in the harness).
    public static Action<string> DifficultyLog { get; set; }
    private static NpcEncounter difficultyLogged;

    internal static MulliganPolicy MulliganFor(NpcProfile profile, DeckPlan plan)
    {
        var active = Active;
        if (active == null || active.Skill == null || active.Profile == null || profile == null || profile.Id != active.Profile.Id) return null;
        return profile.Arena != null || active.Skill.Chance(MistakeKind.GreedyMulligan) > 0
            ? new SkilledMulligan(plan, active.Skill, active.MatchSeed, profile.Arena) : null;
    }

    // Milestone "Challengers: band" grants (IMilestoneContext.ChallengersFor): notable NPC ids of the reached band,
    // strongest first, at most ChallengersPerMilestone. Milestone ids: "floor:<league>-<n>" or "legend".
    public const int ChallengersPerMilestone = 3;
    public static IReadOnlyList<string> ChallengersFor(string milestoneId)
    {
        var world = World;
        LadderBand band;
        if (world == null || !TryBand(milestoneId, out band)) return Array.AsReadOnly(new string[0]);
        return Array.AsReadOnly(world.All.Where(npc => npc.Notable && NpcWorld.BandForRating(npc.HomeRating) == band)
            .OrderByDescending(npc => npc.HomeRating).ThenBy(npc => npc.Id, StringComparer.Ordinal)
            .Take(ChallengersPerMilestone).Select(npc => npc.Id).ToArray());
    }

    private static bool TryBand(string milestoneId, out LadderBand band)
    {
        band = LadderBand.Bronze;
        if (milestoneId == "legend") { band = LadderBand.Legend; return true; }
        const string prefix = "floor:";
        if (milestoneId == null || !milestoneId.StartsWith(prefix, StringComparison.Ordinal)) return false;
        int dash = milestoneId.IndexOf('-', prefix.Length);
        string league = dash < 0 ? milestoneId.Substring(prefix.Length) : milestoneId.Substring(prefix.Length, dash - prefix.Length);
        return Enum.TryParse(league, true, out band) && Enum.IsDefined(typeof(LadderBand), band) && band != LadderBand.Legend;
    }

    // LocalDecks.Get seam (LocalDecks.ExternalDecks): admitted library decks by id, plus the Active or pending match's deck
    // whatever its admission, named for that encounter's NPC (the native name plate reads LocalDeck.Opponent).
    public static LocalDeck DeckForId(string deckId)
    {
        var resolver = deckResolver;
        return deckId == null ? null : resolver?.Invoke(deckId) ?? classicResolver?.Invoke(deckId) ?? wildResolver?.Invoke(deckId);
    }

    private static bool IsReferencedDeck(string deckId)
    {
        var active = Active;
        if (active != null && active.Deck != null && active.Deck.Id == deckId) return true;
        return PendingNpc(deckId) != null;
    }

    private static string NameForDeck(string deckId)
    {
        var active = Active;
        if (active != null && active.Deck != null && active.Deck.Id == deckId && active.Npc != null) return active.Npc.DisplayName;
        string npcId = PendingNpc(deckId);
        var world = World;
        return npcId == null || world == null ? null : world.Find(npcId)?.DisplayName;
    }

    private static string PendingNpc(string deckId)
    {
        var pending = PendingNpcForDeck;
        if (pending == null) return null;
        try { return pending(deckId); } catch (Exception) { return null; }
    }

    // Seam S10 body (PlaytestQueue.WorldProfileResolver): a world NPC (npc.n.* / npc.g.*) plays a playtest with its first
    // admitted deck, its skill tier and its personality, built exactly as the matchmaker builds a ladder encounter.
    public static bool IsPlaytestWorldId(string id) => id != null
        && (id.StartsWith("npc.n.", StringComparison.Ordinal) || id.StartsWith("npc.g.", StringComparison.Ordinal));

    public static NpcProfile PlaytestProfile(string npcId)
    {
        var world = World;
        if (world == null || !IsPlaytestWorldId(npcId)) return null;
        var npc = world.Find(npcId);
        if (npc == null) return null;
        var deck = npc.DeckIds.Select(id => world.Catalogs.Decks.Find(id)).FirstOrDefault(d => d != null && d.Admitted);
        SkillProfile skill; PersonalityArchetype personality;
        if (deck == null || !TryTraits(world, npc, out skill, out personality)) return null;
        return NpcEncounterProfiles.Build(npc, deck, personality, skill);
    }

    // S7 playtest path: the encounter around the knob's own profile object (so NpcCatalog.ForDeck returns exactly it),
    // against the NPC's drifted rating at this match index. Null when the profile is not a world NPC's (golden ids).
    public static NpcEncounter PlaytestEncounter(NpcProfile profile, int matchIndex, int matchSeed)
    {
        var world = World;
        if (world == null || profile == null || !IsPlaytestWorldId(profile.Id)) return null;
        var npc = world.Find(profile.Id);
        var deck = world.Catalogs.Decks.Find(profile.DeckId);
        SkillProfile skill; PersonalityArchetype personality;
        if (npc == null || deck == null || !deck.Admitted || !npc.DeckIds.Contains(deck.Id) || !TryTraits(world, npc, out skill, out personality))
            return null;
        double rating = Legend != null ? Legend.DriftedRating(npc, Math.Max(0, matchIndex)) : npc.HomeRating;
        return new NpcEncounter(npc, deck, skill, personality, profile, rating, matchSeed & int.MaxValue, "playtest");
    }

    // Tier/personality lookup as in LadderMatchmaker.Choose (generation always assigns SkillId; the rating fallback
    // goes through NpcPopulationRules.SkillFor because SkillCatalog.ForRating may still be WP2's stub).
    private static bool TryTraits(NpcWorld world, NpcIdentity npc, out SkillProfile skill, out PersonalityArchetype personality)
    {
        skill = npc.SkillId != null ? world.Catalogs.Skills.Find(npc.SkillId) : NpcPopulationRules.SkillFor(world.Catalogs.Skills, npc.HomeRating);
        personality = world.Catalogs.Personalities.Find(npc.PersonalityId);
        return skill != null && personality != null;
    }
}
