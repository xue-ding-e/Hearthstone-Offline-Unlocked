using SabberStoneCore.Enums;
using SabberStoneCore.Identity;
using SabberStoneCore.Model;

internal static partial class RunServiceTests
{
    private static RunDefinition Heist(bool enabled)
    {
        using var stream = typeof(RunCatalog).Assembly.GetManifestResourceStream("SoloStone.Runs.dalaran-heist-v1.json");
        var json = System.Text.Json.Nodes.JsonNode.Parse(stream);
        json["enabled"] = enabled;
        return RunDefinition.Parse(json.ToJsonString());
    }

    private static void Check(bool success, string label)
    {
        if (!success) throw new InvalidOperationException(label);
    }

    private static void Reject(Action action)
    {
        try { action(); }
        catch (InvalidOperationException) { return; }
        throw new InvalidOperationException("Run operation should have been rejected.");
    }

    private static bool Playable(string id) => Cards.TryFromId(id, out var card) && card.Implemented;
    private static bool Labelled(string id) => Cards.TryFromId(id, out _);
    private static RunEngine Engine(RunDefinition definition, RunDifficulty difficulty = RunDifficulty.Normal)
    {
        var admission = RunAdmission.Evaluate(definition, Playable, Labelled, RunClassCards.ClassCards);
        Check(admission.IsReady, string.Join(Environment.NewLine, admission.Report()));
        return new RunEngine(admission, difficulty: difficulty);
    }

    private static RunState Win(LocalProfile profile, RunEngine engine) =>
        profile.ResolveRunFight(engine, profile.BeginRunFight(engine).Id, RunFightResult.Won);

    private static RunState TakeRewards(LocalProfile profile, RunEngine engine, RunState run)
    {
        while (run.Offer != null) run = profile.ChooseRunReward(engine, 0);
        return run;
    }

    internal static void Run()
    {
        var catalog = RunCatalog.All;
        var definition = Heist(true);
        var shipped = catalog.Select(entry => entry.Id == definition.Id ? definition : entry).ToArray();
        RunCatalog.TestOverride = shipped;
        var engine = Engine(definition);
        Check(definition.Bosses.Count == 77 && definition.Buckets.Count == 108 && engine.Admission.Buckets.Count == 108,
            "75 bosses, two tavern hosts and 12 admitted bundles per class.");
        var policy = OfflinePoolPolicy.Load();
        foreach (var cls in definition.Classes)
        {
            var random = HeistCatalog.RandomStart(cls.Class, new Random(7), Playable).Select(Cards.FromId).ToArray();
            Check(random.Length == 10 && random.Count(card => card.Class.ToString() == cls.Class) == 6
                && random.Count(card => card.Class == CardClass.NEUTRAL) == 4 && random.Distinct(CardIdentity.Comparer).Count() == 10
                && random.All(card => Cards.IsFormatLegal(card, FormatType.FT_WILD) && policy.AllowsCard(card)
                    && !GenerationBans.DraftExcluded(card)), "Random starter eligibility for " + cls.Class);
            var run = engine.Start(cls.Class, cls.Hero, 6, chapterId: definition.Chapters[0].Id);
            engine.ResolveFight(run, RunFightResult.Won);
            engine.Choose(run, 0);
            Check(run.Offer.Kind == RunRewardKind.Loot && run.Offer.Options.Count == 3 && run.Offer.Options.All(option =>
                option.Cards.Count == 3 && option.Cards.Select(Cards.FromId).Distinct(CardIdentity.Comparer).Count() == 3),
                "Three distinct cards in each loot bundle for " + cls.Class);
        }

        string directory = Path.Combine(Path.GetTempPath(), "solostone-heist-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            Chapters(Path.Combine(directory, "chapters.xml"), definition);
            PauseResume(Path.Combine(directory, "pause.xml"), shipped, definition);
        }
        finally
        {
            RunCatalog.TestOverride = null;
            Directory.Delete(directory, recursive: true);
        }
        Console.WriteLine("PASS Heist V27 adventure integration");
    }

    private static void PauseResume(string path, IReadOnlyList<RunDefinition> shipped, RunDefinition definition)
    {
        var normal = Engine(definition);
        var heroic = Engine(definition, RunDifficulty.Heroic);
        var first = definition.Chapters[0];
        string receipt;
        string boss;
        int slotId;
        string offer;
        using (var profile = new LocalProfile(path))
        {
            PlayChapter(profile, normal, first);
            receipt = profile.UnshownRunRewards(definition).Single().Id;
            profile.MarkRunEndSeen(normal);
            profile.StartRun(heroic, "MAGE", "DALA_Rakanishu", 113);
            var heroicOffer = Win(profile, heroic);
            Check(heroicOffer.Offer != null, "Heroic offer is pending.");
            offer = string.Join(",", heroicOffer.Offer.Options.SelectMany(option => option.Cards));
            boss = heroicOffer.NextBoss;
            slotId = heroicOffer.DeckSlots[2].SlotId;
        }

        var paused = Heist(false);
        var pausedEngine = Engine(paused, RunDifficulty.Heroic);
        string beforePause = File.ReadAllText(path);
        RunCatalog.TestOverride = shipped.Select(entry => entry.Id == paused.Id ? paused : entry).ToArray();
        try
        {
            using var profile = new LocalProfile(path);
            Check(RunCatalog.All.Any(d => d.Id == "loot" && d.Enabled)
                && profile.RunOf(paused, RunDifficulty.Heroic) == null && !profile.ChapterCleared(paused, first.Id)
                && profile.UnshownRunRewards(paused).Count == 0
                && !profile.CanPlayRunScenario(paused, first.HeroicScenario, RunDifficulty.Heroic)
                && RunCatalog.WritesPausedRun(new[] { paused.Client.HeroicServerKey }), "Only Heist is paused.");
            Reject(() => profile.ChooseRunReward(pausedEngine, 0));
            Reject(() => profile.StartRun(pausedEngine, "MAGE", "DALA_Rakanishu", 11));
            Reject(() => profile.MarkRunRewardsShown(paused, new[] { receipt }));
            Check(File.ReadAllText(path) == beforePause, "Paused operations preserve saved run and receipt.");
        }
        finally { RunCatalog.TestOverride = shipped; }

        using (var profile = new LocalProfile(path))
        {
            var resumed = profile.RunOf(definition, RunDifficulty.Heroic);
            Check(resumed.NextBoss == boss && resumed.DeckSlots[2].SlotId == slotId
                && string.Join(",", resumed.Offer.Options.SelectMany(option => option.Cards)) == offer
                && profile.RunOf(definition).Status == RunStatus.Won
                && profile.UnshownRunRewards(definition).Single().Id == receipt, "Both slots and unshown receipt survive pause.");
            resumed = TakeRewards(profile, heroic, resumed);
            for (int i = 2; i <= 3; i++) resumed = TakeRewards(profile, heroic, Win(profile, heroic));
            Check(resumed.PendingTavernId != null, "Heroic tavern reached after resuming.");
        }

        int baseHealth;
        using (var profile = new LocalProfile(path))
        {
            var run = profile.RunOf(definition, RunDifficulty.Heroic);
            baseHealth = heroic.PlayerHealth(run);
            var visit = profile.BeginRunFight(heroic);
            Check(visit.Encounter.Kind == RunEncounterKind.Tavern && visit.Encounter.Mission == 3359, "Pending Heroic tavern reopens.");
            var edited = profile.ResolveRunFight(heroic, visit.Id, RunFightResult.Won, out _, edits: new[] {
                new RunDeckEdit { Kind = RunDeckEditKind.Remove, SlotId = run.DeckSlots[0].SlotId },
                new RunDeckEdit { Kind = RunDeckEditKind.Enchant, SlotId = slotId, CardId = "DALA_914e" },
                new RunDeckEdit { Kind = RunDeckEditKind.Add, CardId = "CS2_182" },
                new RunDeckEdit { Kind = RunDeckEditKind.StartingHealth, Amount = 5 },
                new RunDeckEdit { Kind = RunDeckEditKind.NextBossMana, Amount = 1 },
            });
            Check(edited.NextBoss == run.NextBoss && edited.BossesDefeated == run.BossesDefeated
                && edited.StartingHealthBonus == 5
                && edited.DeckSlots.Last().SlotId == run.NextDeckSlotId, "Tavern consumes a visit and preserves next boss.");
        }

        using (var profile = new LocalProfile(path))
        {
            var run = profile.RunOf(definition, RunDifficulty.Heroic);
            Check(run.DeckSlots.Single(slot => slot.SlotId == slotId).EnchantmentIds.SequenceEqual(new[] { "DALA_914e" })
                && run.CompletedTavernIds.Count == 1 && run.StartingHealthBonus == 5
                && heroic.NextEncounter(run).PlayerHealth == heroic.PlayerHealth(run)
                && heroic.PlayerHealth(run) == baseHealth + 5
                && heroic.NextEncounter(run).PlayerStartingMana == 1, "Tavern slot edits and Good Food health survive reload.");
            Check(profile.RetireRun(heroic).Status == RunStatus.Retired
                && profile.UnshownRunRewards(definition, RunDifficulty.Heroic).Count == 1, "Retire persists and awards a Heroic receipt.");
            profile.MarkRunRewardsShown(definition, new[] { receipt });
            Check(profile.UnshownRunRewards(definition).Count == 0, "Original receipt acknowledges once.");
        }
    }
}
