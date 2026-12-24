using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.CardSets.Client.Adventures.TombsOfTerror;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Tasks.PlayerTasks;

internal static class TombsRunTests
{
    private static readonly string[] Starter = Enumerable.Repeat("CS2_182", 10).ToArray();
    private static readonly string[] Returning = {
        "DALA_705", "DALA_712", "DALA_728", "DALA_731", "DALA_737", "DALA_739", "DALA_746", "DALA_747",
        "DALA_902", "DALA_903", "DALA_904", "DALA_905", "DALA_906", "DALA_907", "DALA_908", "DALA_909",
        "DALA_910", "DALA_912", "DALA_913", "DALA_914"
    };

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void Reject(Action action, string message)
    {
        try { action(); }
        catch (InvalidOperationException) { return; }
        throw new Exception(message);
    }

    private static bool Knows(string id) => Cards.TryFromId(id, out _);
    private static bool Playable(string id) => Cards.TryFromId(id, out var card) && card.Implemented;

    private static LocalProfile Open(string path) => new LocalProfile(path);

    internal static void Run()
    {
        NpcWorldJson.Parser = EmbeddedJson.Parse;
        var definition = ShippedRuns.Enabled("tombs-of-terror");
        RunCatalog.TestOverride = new[] { definition }; // Only Tombs ships in this catalog.
        var admission = RunAdmission.Evaluate(definition, Playable, Knows, RunClassCards.ClassCards);
        Check(admission.IsReady, string.Join("\n", admission.Problems()));
        Check(Returning.All(id => admission.CanPlay(id) && definition.ExtraCards.Contains(id)), "all twenty returning cards admit with only Tombs installed");
        var missing = RunAdmission.Evaluate(definition, id => id != "DALA_705" && Playable(id), Knows);
        Check(!missing.IsReady && missing.MissingExtraCards.Contains("DALA_705"), "missing returning card blocks admission");
        foreach (var explorer in TombsCampaign.Explorers)
        {
            var random = TombsCampaign.RandomStart(explorer, admission, new Random(41));
            Check(random.Length == 10 && random.Count(id => Cards.FromId(id).Class == CardClass.NEUTRAL) == 4, "random starter split");
            CheckPool(random);
            // Live client DeckIds (e.g. Reno 2605) are validated against GameDbf in ResolveDynamicLoadout and must not fail hardcoded range checks.
            var built = TombsCampaign.BuildLoadout(explorer.Hero, RunDifficulty.Normal, 2605, Starter, explorer.Powers[0], explorer.Treasures[0]);
            Check(built.HeroId == explorer.Hero && built.StarterDeckId == "2605"
                && built.HeroPowerId == explorer.Powers[0] && built.SignatureTreasureId == explorer.Treasures[0],
                "Tombs BuildLoadout accepts real client DeckId for " + explorer.Hero);
            var builtRandom = TombsCampaign.BuildLoadout(explorer.Hero, RunDifficulty.Normal, 2608, new[] { explorer.RandomMarker }, null, null);
            Check(builtRandom.HeroPowerId == explorer.Powers[0] && builtRandom.SignatureTreasureId == explorer.Treasures[0],
                "Tombs BuildLoadout accepts random starter marker for " + explorer.Hero);
            Reject(() => TombsCampaign.BuildLoadout(explorer.Hero, RunDifficulty.Normal, 0, Starter, null, null),
                "Tombs BuildLoadout rejects non-positive deck id");
            Reject(() => TombsCampaign.BuildLoadout(explorer.Hero, RunDifficulty.Normal, 2605, Starter.Take(9).ToArray(), null, null),
                "Tombs BuildLoadout rejects short non-random starter deck");
        }
        CheckPool(TombsCampaign.Fallback("ULDA_BOSS_24h", 25, admission, new Random(41)));
        CheckReturningCards(definition, admission);

        string path = Path.Combine(Path.GetTempPath(), "tombs-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        try
        {
            foreach (RunDifficulty difficulty in definition.Difficulties())
                CheckWings(Path.Combine(path, "main.xml"), definition, admission, difficulty);
            CheckPause(Path.Combine(path, "pause.xml"), definition, admission);
            CheckUnlocksAndEscape(Path.Combine(path, "unlocks.xml"), definition, admission);
            CheckCountersAndPhaseOneResume(definition, admission);
        }
        finally
        {
            RunCatalog.TestOverride = null;
            Directory.Delete(path, true);
        }
        Console.WriteLine("PASS Tombs: eight wing clears, sixteen boundary ties and reloads, both relays, campaign pause and unlocks");
    }

    private static void CheckReturningCards(RunDefinition definition, RunAdmission admission)
    {
        var engine = new RunEngine(admission, difficulty: RunDifficulty.Heroic);
        var explorer = TombsCampaign.Explorers[0];
        var chapter = definition.Chapters[2];
        RunState Run(int seed) => engine.Start(explorer.Class, explorer.Hero, seed, chapterId: chapter.Id,
            loadout: new RunLoadout { HeroId = explorer.Hero, HeroPowerId = explorer.Powers[0], SignatureTreasureId = explorer.Treasures[0] },
            starterDeck: Starter);
        var passives = Returning.Where(definition.PassiveTreasures.Contains).ToArray();
        foreach (string id in passives)
        {
            var run = Run(42);
            run.AddCard(id, passive: true);
            var game = GameFor(engine.NextEncounter(run).ToSpec(definition));
            Check(game.Player1.SetasideZone.Any(card => card.Card.Id == id && card[StartOfGameRules.Loadout] != 0),
                "returning passive staged and resolved: " + id);
        }

        var tavern = Returning.Where(id => id.StartsWith("DALA_9", StringComparison.Ordinal)).ToHashSet();
        var dealt = new HashSet<string>();
        var bossCards = new HashSet<string>();
        for (int seed = 0; seed < 150 && (!tavern.IsSubsetOf(dealt) || bossCards.Count < 2); seed++)
        {
            var run = Run(seed);
            var bossDeck = definition.OrdinaryBossDeck("ULDA_BOSS_58h", 5, "heroic", admission, new Random(seed));
            bossCards.UnionWith(bossDeck.Where(id => id == "DALA_705" || id == "DALA_712"));
            if (tavern.IsSubsetOf(dealt)) continue;
            run.PendingTavernId = "second-visit";
            run.AddCard("ULDA_011", passive: true);
            var bob = GameFor(engine.NextEncounter(run).ToSpec(definition), seed);
            dealt.UnionWith(bob.Player1.HandZone.Select(card => card.Card.Id));
        }
        Check(passives.Length == 6 && tavern.Count == 12 && tavern.IsSubsetOf(dealt)
            && bossCards.SetEquals(new[] { "DALA_705", "DALA_712" }), "missing returning cards in Tombs pools: " + string.Join(", ", tavern.Except(dealt)
                .Concat(new[] { "DALA_705", "DALA_712" }.Except(bossCards))));
        var returningFight = Run(42);
        returningFight.NextBoss = "ulda-boss-41h";
        var returningSpec = engine.NextEncounter(returningFight).ToSpec(definition);
        returningSpec.NpcStartingHealth = 15;
        var fight = GameFor(returningSpec);
        fight.Player1.BaseMana = 10;
        foreach (string id in new[] { "DALA_705", "DALA_712" })
        {
            var card = Generic.DrawCard(fight.Player1, Cards.FromId(id));
            Check(fight.Process(fight.Player1.Options().OfType<PlayCardTask>().First(option => option.Source == card)),
                "returning boss card works in a Tombs fight: " + id);
        }
        Check(fight.Player1.BoardZone.Any(card => card.Card.Id == "DALA_705") && fight.Player2.Hero.Health <= 0,
            "returning minion joins the board and Orb damage defeats the boss");
    }

    private static void CheckPool(IEnumerable<string> ids)
    {
        var cards = ids.Select(Cards.FromId).ToArray();
        Check(cards.Length > 0 && cards.Distinct(SabberStoneCore.Identity.CardIdentity.Comparer).Count() == cards.Length
            && cards.All(c => Cards.IsFormatLegal(c, FormatType.FT_WILD) && OfflinePoolPolicy.Load().AllowsCard(c)
                && !GenerationBans.DraftExcluded(c)), "generated deck is unique, Wild legal, available and draft eligible");
    }

    private static RunState Start(LocalProfile profile, RunEngine engine, RunChapter chapter, TombsCampaign.Explorer explorer,
        string power = null, string treasure = null) =>
        profile.StartRun(engine, explorer.Class, explorer.Hero, 42, chapter.Mission(engine.Difficulty),
            new RunLoadout { HeroId = explorer.Hero, HeroPowerId = power ?? explorer.Powers[0],
                SignatureTreasureId = treasure ?? explorer.Treasures[0], StarterDeckId = explorer.FirstDeck.ToString() }, Starter);

    private static void EnterLord(LocalProfile profile, RunEngine engine, RunChapter chapter, int explorerIndex)
    {
        Start(profile, engine, chapter, TombsCampaign.Explorers[explorerIndex]);
        for (int level = 1; level <= 7; level++)
        {
            LocalRunFight fight = profile.BeginRunFight(engine);
            Check(fight.Encounter.Kind == RunEncounterKind.Boss && fight.Encounter.Round == level, "ordinary boss at corresponding tier");
            var spec = fight.Encounter.ToSpec(engine.Definition);
            Check(spec.NpcDeck.Count > 0 && spec.NpcStartingHealth == engine.Definition.OrdinaryBossHealthOverride(level, engine.Difficulty), "ordinary boss deck and health");
            if (level == 1) Check(GameFor(spec).Player2.Hero.HeroPower.Card.Id == spec.NpcHeroPower, "battle stages selected boss power");
            var run = profile.ResolveRunFight(engine, fight.Id, RunFightResult.Won);
            while (run.Offer != null)
            {
                Check(run.Offer.Options.Count == 3, "three options in each reward");
                if (run.Offer.Kind == RunRewardKind.Loot)
                    Check(run.Offer.Options.All(option => option.Cards.Distinct().Count() == 3), "three distinct cards in each loot bundle");
                run = profile.ChooseRunReward(engine, 0);
            }
            if (level == 3 || level == 5)
            {
                var visit = profile.BeginRunFight(engine);
                Check(visit.Encounter.Kind == RunEncounterKind.Tavern, "scheduled tavern");
                var game = GameFor(visit.Encounter.ToSpec(engine.Definition));
                Check(game.Player1.HandZone.Count >= 5 && game.Player2.BoardZone.Count >= 4, "Bob deals spells and guests");
                run = profile.ResolveRunFight(engine, visit.Id, RunFightResult.Won, out var xp);
                Check(run.BossesDefeated == level && run.Offer == null && xp.Hero == null, "tavern pays no boss win, loot or XP");
            }
        }
    }

    private static void CheckWings(string path, RunDefinition definition, RunAdmission admission, RunDifficulty difficulty)
    {
        var engine = new RunEngine(admission, difficulty: difficulty);
        var finale = definition.Chapters.Last();
        for (int i = 0; i < 4; i++)
        {
            var chapter = definition.Chapters[i];
            using (var profile = Open(path))
            {
                Check(!profile.CanPlayRunScenario(definition, finale.Mission(difficulty), difficulty), "finale needs four same-difficulty clears");
                if (i > 0)
                {
                    var earlier = definition.Chapters[0];
                    var own = new HashSet<string>(chapter.BossesByRound[0]);
                    var cleared = profile.RunChapterProgress(definition, difficulty).Where(row => row.Cleared).Select(row => row.ChapterId).ToArray();
                    Check(Enumerable.Range(1, 80).Select(seed => engine.PreviewFirstBoss(seed, chapterId: chapter.Id, cleared: cleared))
                        .Any(id => earlier.BossesByRound[0].Contains(id) && !own.Contains(id)), "beaten wing shares ordinary bosses by tier");
                }
                EnterLord(profile, engine, chapter, i);
            }
            foreach (int hp in new[] { 200, 100 })
            {
                using (var profile = Open(path))
                {
                    var before = profile.BeginRunFight(engine);
                    var run = profile.ResolveRunFight(engine, before.Id, RunFightResult.Tied, out _, remainingBossHealth: hp,
                        counterDeltas: new Dictionary<string, long> { ["combos"] = 100 });
                    Check(run.Status == RunStatus.Active && run.NextBoss == chapter.PersistentBossId && run.BossesDefeated == 7
                        && run.Offer == null, "exact boundary tie retries the Lord with no rewards");
                }
                using (var profile = Open(path))
                {
                    var retry = profile.BeginRunFight(engine);
                    var spec = retry.Encounter.ToSpec(definition);
                    Check(spec.NpcStartingHealth == hp && spec.BossPhase == (hp == 200 ? 1 : 2)
                        && spec.NpcHero.EndsWith(hp == 200 ? "h2" : "h3"), "reload starts in the reached phase");
                    var game = GameFor(spec);
                    Check(game.Player2.Hero.Health == hp && game.Player2.Hero.HeroPower.Card.Id == spec.NpcHeroPower
                        && game.Player2.Hero.BaseHealth == hp, "phase hero, power, and cap apply");
                    Check(profile.RunCounter(definition, difficulty, retry.Encounter.Hero, "combos") == 0, "tie does not earn counters");
                    profile.CancelRunFight(definition, retry.Id, difficulty);
                }
            }
            using (var profile = Open(path))
            {
                var retry = profile.BeginRunFight(engine);
                profile.ResolveRunFight(engine, retry.Id, RunFightResult.Won);
                Check(profile.ChapterCleared(definition, chapter.Id, difficulty), "wing cleared");
                profile.MarkRunEndSeen(engine);
            }
        }
        using var reloaded = Open(path);
        Check(reloaded.CanPlayRunScenario(definition, finale.Mission(difficulty), difficulty), "four wing clears unlock the Sanctum");
        reloaded.StartRun(engine, "MAGE", TombsCampaign.Team, 52, finale.Mission(difficulty));
        var match = reloaded.BeginRunFight(engine);
        var finalSpec = match.Encounter.ToSpec(definition);
        var relay = GameFor(finalSpec);
        Check(relay.Player2.Hero.Health == 300 && relay.Player2.Hero.HeroPower.Cost == (difficulty == RunDifficulty.Heroic ? 0 : 2), "fresh Tekahn and difficulty cost");
        var player = relay.Player1;
        Check(player.Choice?.Choices.Count == 4, "choose any of four explorers");
        Check(relay.Process(ChooseTask.Pick(player, player.Choice.Choices[0])), "choose first explorer");
        Check(player.Hero.Health == 50 && player.HandZone.Count == 4, "first explorer starts at 50 with four cards");
        var usedExplorers = new HashSet<string> { player.Hero.Card.Id };
        for (int remaining = 3; remaining > 0; remaining--)
        {
            Generic.DamageCharFunc(relay.Player2.Hero, player.Hero, 60, false);
            relay.DeathProcessingAndAuraUpdate();
            Check(player.Choice?.Choices.Count == remaining && player.Hero.IsImmune, "fallen explorer gives way to remaining team");
            Check(relay.Process(ChooseTask.Pick(player, player.Choice.Choices[0])) && usedExplorers.Add(player.Hero.Card.Id)
                && player.Hero.Health == 50, "each successor is fresh and enters once");
        }
        relay.Player2.Hero.Damage = 210;
        TombsBossPhases.Advance(relay);
        Check(relay.Player2.Hero.Health == 90 && relay.Player2.Hero.BaseHealth == 100
            && relay.Player2.Hero.HeroPower.Card.Id == "ULDA_BOSS_67p3"
            && (difficulty != RunDifficulty.Heroic || relay.Player2.Hero.HeroPower.Cost == 0), "double crossing enters deepest phase with correct health and cost");
        Generic.DamageCharFunc(relay.Player2.Hero, player.Hero, 60, false);
        relay.DeathProcessingAndAuraUpdate();
        Check(relay.State == State.COMPLETE && TombsFinale.Settle(relay) == TombsFinaleOutcome.Loss, "the fourth defeat ends the relay");
        reloaded.ResolveRunFight(engine, match.Id, RunFightResult.Tied, out _, remainingBossHealth: 90);
        var fresh = reloaded.BeginRunFight(engine);
        Check(fresh.Encounter.BossHealth == 300, "Tekahn tie replays fresh");
        reloaded.ResolveRunFight(engine, fresh.Id, RunFightResult.Won);
        Check(reloaded.ChapterCleared(definition, finale.Id, difficulty), "finale clear saved");
    }

    private static void CheckPause(string path, RunDefinition definition, RunAdmission admission)
    {
        var normal = new RunEngine(admission);
        var heroic = new RunEngine(admission, difficulty: RunDifficulty.Heroic);
        var chapter = definition.Chapters[0];
        using (var profile = Open(path))
        {
            EnterLord(profile, normal, chapter, 0);
            var fight = profile.BeginRunFight(normal);
            var crossing = GameFor(fight.Encounter.ToSpec(definition));
            crossing.Player2.Hero.Damage = 220;
            TombsBossPhases.Advance(crossing);
            Check(crossing.Player2.Hero.Health == 80 && crossing.Player2.Hero.BaseHealth == 100
                && crossing.Player2.Hero.HeroPower.Card.Id == TombsCampaign.BossPower("ULDA_BOSS_39h3", false).Id,
                "double crossing selects deepest power in battle");
            profile.ResolveRunFight(normal, fight.Id, RunFightResult.Lost, out _, remainingBossHealth: crossing.Player2.Hero.Health);
            profile.MarkRunEndSeen(normal);
            Start(profile, heroic, chapter, TombsCampaign.Explorers[0]);
            profile.ResolveRunFight(heroic, profile.BeginRunFight(heroic).Id, RunFightResult.Won);
        }
        var original = File.ReadAllText(path);
        var pausedDefinition = ShippedRuns.Paused(definition);
        var pausedEngine = new RunEngine(RunAdmission.Evaluate(pausedDefinition, Playable, Knows), difficulty: RunDifficulty.Heroic);
        RunCatalog.TestOverride = new[] { pausedDefinition };
        try
        {
            using var paused = Open(path);
            Check(pausedDefinition.Entry(null) == RunTarget.None && paused.RunOf(pausedDefinition, RunDifficulty.Heroic) == null
                && paused.RunChapterProgress(pausedDefinition, RunDifficulty.Normal).Count == 0
                && paused.UnshownRunRewards(pausedDefinition).Count == 0, "paused state is hidden");
            Reject(() => paused.BeginRunFight(pausedEngine), "paused fight accepted");
            Reject(() => paused.ChooseRunReward(pausedEngine, 0), "paused reward choice accepted");
            Reject(() => paused.RetireRun(pausedEngine), "paused retire accepted");
            Check(RunCatalog.WritesPausedRun(new[] { pausedDefinition.Client.HeroicServerKey }), "paused client writes refused");
            Check(File.ReadAllText(path) == original, "pause leaves save intact");
        }
        finally { RunCatalog.TestOverride = new[] { definition }; }
        using var resumed = Open(path);
        Check(resumed.RunOf(definition, RunDifficulty.Heroic).Offer?.Options.Count == 3
            && resumed.RunChapterProgress(definition, RunDifficulty.Heroic).Count == 0
            && resumed.RunChapterProgress(definition, RunDifficulty.Normal).Single().RemainingBossHealth == 80
            && resumed.UnshownRunRewards(definition).Count > 0, "resume restores split progress, offer, and receipt");
        resumed.ChooseRunReward(heroic, 0);
        resumed.RetireRun(heroic);
        Check(resumed.RunOf(definition, RunDifficulty.Heroic).Status == RunStatus.Retired, "retire uses shared run lifecycle");
    }

    private static void CheckUnlocksAndEscape(string path, RunDefinition definition, RunAdmission admission)
    {
        var engine = new RunEngine(admission);
        var chapter = definition.Chapters[0];
        var reno = TombsCampaign.Explorers[0];
        int baseHealth;
        using (var profile = Open(path))
        {
            Reject(() => Start(profile, engine, chapter, reno, power: reno.Powers[1]), "unearned power accepted");
            Reject(() => Start(profile, engine, chapter, reno, treasure: reno.Treasures[1]), "unearned treasure accepted");
            Start(profile, engine, chapter, reno);
            var run = profile.ResolveRunFight(engine, profile.BeginRunFight(engine).Id, RunFightResult.Escaped, out var xp,
                counterDeltas: new Dictionary<string, long> { ["combos"] = 100 });
            Check(run.BossesDefeated == 0 && run.Offer == null && run.TavernFromEscape && xp.Hero == null, "escape schedules Bob and pays nothing");
            var visit = profile.BeginRunFight(engine);
            baseHealth = engine.PlayerHealth(profile.RunOf(definition));
            var afterFood = profile.ResolveRunFight(engine, visit.Id, RunFightResult.Won, out _,
                edits: new[] { new RunDeckEdit { Kind = RunDeckEditKind.StartingHealth, Amount = 5 } },
                counterDeltas: new Dictionary<string, long> { ["combos"] = 100 });
            Check(afterFood.StartingHealthBonus == 5 && engine.PlayerHealth(afterFood) == baseHealth + 5, "Good Food starting health persists");
            Check(profile.RunCounter(definition, RunDifficulty.Normal, reno.Hero, "combos") == 0, "escape and tavern give no unlock progress");
            // Second Hearthstone escape in the same run must reopen Bazaar Bob instead of losing the run.
            var secondEscape = profile.ResolveRunFight(engine, profile.BeginRunFight(engine).Id, RunFightResult.Escaped, out var secondXp,
                counterDeltas: new Dictionary<string, long> { ["combos"] = 100 });
            Check(secondEscape.Status == RunStatus.Active && secondEscape.PendingTavernId != null && secondEscape.TavernFromEscape
                && secondEscape.StartingHealthBonus == 5 && secondXp.Hero == null, "repeat escape reopens Bob and preserves Good Food health");
            var secondVisit = profile.BeginRunFight(engine);
            profile.ResolveRunFight(engine, secondVisit.Id, RunFightResult.Won, out _,
                counterDeltas: new Dictionary<string, long> { ["combos"] = 100 });
            Check(profile.RunCounter(definition, RunDifficulty.Normal, reno.Hero, "combos") == 0, "repeat escape tavern gives no unlock progress");
        }
        using (var reloaded = Open(path))
        {
            var persisted = reloaded.RunOf(definition);
            Check(persisted.StartingHealthBonus == 5 && engine.NextEncounter(persisted).PlayerHealth == baseHealth + 5,
                "Good Food starting health survives profile reload");
            reloaded.ResolveRunFight(engine, reloaded.BeginRunFight(engine).Id, RunFightResult.Lost, out _,
                counterDeltas: new Dictionary<string, long> { ["combos"] = 30, [TombsCampaign.LordDamage] = 50 });
            reloaded.MarkRunEndSeen(engine);
            var earned = Start(reloaded, engine, chapter, reno, reno.Powers[1], reno.Treasures[2]);
            Check(earned.CurrentHeroPowerId == reno.Powers[1] && earned.Deck.Contains(reno.Treasures[2]), "earned power and treasure can start");
        }
    }

    private static void CheckCountersAndPhaseOneResume(RunDefinition definition, RunAdmission admission)
    {
        // Brann: unarmed hero attack must not count as a weapon attack; armed attack must count once.
        var brannGame = new Game(new GameConfig {
            Player1HeroCard = Cards.FromId("ULDA_Brann"), Player2HeroCard = Cards.FromId("ULDA_BOSS_24h"),
            Player1HeroPower = Cards.FromId("ULDA_Brann_HP1"), Player2HeroPower = Cards.FromId("ULDA_BOSS_24p"),
            Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 10).ToList(),
            Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 10).ToList(),
            Player1StartingHealth = 30, Player2StartingHealth = 50,
            StartPlayer = 1, ForceFirstPlayer = true, SkipMulligan = true, Shuffle = false, History = true, RandomSeed = 41,
        });
        brannGame.StartGame();
        TombsRules.InstallRun(brannGame, 0);
        brannGame.Player1.BaseMana = 10; brannGame.Player1.UsedMana = 0;
        var claw = SabberStoneCore.Model.Entities.Entity.FromCard(brannGame.Player1, Cards.FromId("CS2_005"), zone: brannGame.Player1.HandZone);
        Check(brannGame.Process(PlayCardTask.Any(brannGame.Player1, claw)), "play Claw");
        Check(brannGame.Process(HeroAttackTask.Any(brannGame.Player1, brannGame.Player2.Hero)), "unarmed hero attack");
        Check(TombsCampaign.Counters(brannGame, 50, RunFightResult.Won)["weapon-attacks"] == 0, "unarmed hero attack must not count as weapon attack");
        Check(brannGame.Process(EndTurnTask.Any(brannGame.Player1)) && brannGame.Process(EndTurnTask.Any(brannGame.Player2)), "next turn");
        brannGame.Player1.BaseMana = 10; brannGame.Player1.UsedMana = 0;
        byte[] brannBaseline = brannGame.SaveSnapshot();
        var knife = SabberStoneCore.Model.Entities.Entity.FromCard(brannGame.Player1, Cards.FromId("CS2_082"), zone: brannGame.Player1.HandZone);
        Check(brannGame.Process(PlayCardTask.Any(brannGame.Player1, knife)), "equip Wicked Knife");
        Check(brannGame.Process(HeroAttackTask.Any(brannGame.Player1, brannGame.Player2.Hero)), "armed hero attack");
        Check(TombsCampaign.Counters(brannGame, 50, RunFightResult.Won)["weapon-attacks"] == 1, "armed hero attack counts once");
        Check(TombsCampaign.Counters(brannGame.CloneExact(), 50, RunFightResult.Won)["weapon-attacks"] == 1, "weapon attack survives CloneExact");
        Check(TombsCampaign.Counters(Game.LoadSnapshot(brannGame.SaveSnapshot()), 50, RunFightResult.Won)["weapon-attacks"] == 1, "weapon attack survives snapshot round-trip");
        var restoreInPlace = typeof(Game).GetMethod("RestoreSnapshotInPlace", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Missing Game.RestoreSnapshotInPlace");
        restoreInPlace.Invoke(brannGame, new object[] { brannBaseline });
        Check(TombsCampaign.Counters(brannGame, 50, RunFightResult.Won)["weapon-attacks"] == 0, "weapon attack resets on in-place rewind");

        // Reno: inactive Amateur Mage / Magical Torch do not count; active Amateur Mage, Magical Torch and SI:7 Agent each count once.
        var renoGame = new Game(new GameConfig {
            Player1HeroCard = Cards.FromId("ULDA_Reno"), Player2HeroCard = Cards.FromId("ULDA_BOSS_24h"),
            Player1HeroPower = Cards.FromId("ULDA_Reno_HP1"), Player2HeroPower = Cards.FromId("ULDA_BOSS_24p"),
            Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 10).ToList(),
            Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 10).ToList(),
            Player1StartingHealth = 30, Player2StartingHealth = 50,
            StartPlayer = 1, ForceFirstPlayer = true, SkipMulligan = true, Shuffle = false, History = true, RandomSeed = 42,
        });
        renoGame.StartGame();
        TombsRules.InstallRun(renoGame, 0);
        renoGame.Player1.BaseMana = 10; renoGame.Player1.UsedMana = 0;
        Check(renoGame.Process(HeroPowerTask.Any(renoGame.Player1, renoGame.Player2.Hero)), "inactive Amateur Mage");
        Check(TombsCampaign.Counters(renoGame, 50, RunFightResult.Won)["combos"] == 0, "inactive Amateur Mage does not count");
        var torch1 = SabberStoneCore.Model.Entities.Entity.FromCard(renoGame.Player1, Cards.FromId("ULDA_204"), zone: renoGame.Player1.HandZone);
        // Next turn so Combo resets cleanly before testing active Combo activations.
        Check(renoGame.Process(EndTurnTask.Any(renoGame.Player1)) && renoGame.Process(EndTurnTask.Any(renoGame.Player2)), "turn 2");
        renoGame.Player1.BaseMana = 10; renoGame.Player1.UsedMana = 0;
        Check(renoGame.Process(PlayCardTask.Any(renoGame.Player1, torch1, renoGame.Player2.Hero)), "inactive Magical Torch");
        Check(TombsCampaign.Counters(renoGame, 50, RunFightResult.Won)["combos"] == 0, "inactive Magical Torch does not count");
        byte[] renoBaseline = renoGame.SaveSnapshot();
        Check(renoGame.Process(HeroPowerTask.Any(renoGame.Player1, renoGame.Player2.Hero)), "active Amateur Mage");
        Check(TombsCampaign.Counters(renoGame, 50, RunFightResult.Won)["combos"] == 1, "active Amateur Mage counts once");
        var torch2 = SabberStoneCore.Model.Entities.Entity.FromCard(renoGame.Player1, Cards.FromId("ULDA_204"), zone: renoGame.Player1.HandZone);
        Check(renoGame.Process(PlayCardTask.Any(renoGame.Player1, torch2, renoGame.Player2.Hero)), "active Magical Torch");
        Check(TombsCampaign.Counters(renoGame, 50, RunFightResult.Won)["combos"] == 2, "active Magical Torch counts once");
        var si7 = SabberStoneCore.Model.Entities.Entity.FromCard(renoGame.Player1, Cards.FromId("EX1_134"), zone: renoGame.Player1.HandZone);
        Check(renoGame.Process(PlayCardTask.Any(renoGame.Player1, si7, renoGame.Player2.Hero)), "active SI:7 Agent");
        Check(TombsCampaign.Counters(renoGame, 50, RunFightResult.Won)["combos"] == 3, "standard Combo card counts once alongside extra combos");
        Check(TombsCampaign.Counters(renoGame.CloneExact(), 50, RunFightResult.Won)["combos"] == 3, "combos survive CloneExact");
        Check(TombsCampaign.Counters(Game.LoadSnapshot(renoGame.SaveSnapshot()), 50, RunFightResult.Won)["combos"] == 3, "combos survive snapshot round-trip");
        restoreInPlace.Invoke(renoGame, new object[] { renoBaseline });
        Check(TombsCampaign.Counters(renoGame, 50, RunFightResult.Won)["combos"] == 0, "combos reset on in-place rewind");

        // Phase-one Plague Lord resume at 250 HP must keep BaseHealth=300 and set Damage=50.
        var engine = new RunEngine(admission);
        var chapter = definition.Chapters[0];
        var reno = TombsCampaign.Explorers[0];
        var state = engine.Start(reno.Class, reno.Hero, 42, chapterId: chapter.Id,
            loadout: new RunLoadout { HeroId = reno.Hero, HeroPowerId = reno.Powers[0], SignatureTreasureId = reno.Treasures[0], StarterDeckId = reno.FirstDeck.ToString() },
            starterDeck: Starter);
        state.BossesDefeated = 7;
        state.NextBoss = chapter.PersistentBossId;
        state.CheckpointBossId = chapter.PersistentBossId;
        state.RemainingBossHealth = 250;
        var lordSpec = engine.NextEncounter(state).ToSpec(definition);
        var lordGame = GameFor(lordSpec);
        Check(lordGame.Player2.Hero.BaseHealth == 300 && lordGame.Player2.Hero.Damage == 50 && lordGame.Player2.Hero.Health == 250,
            $"expected 300 max / 50 dmg / 250 hp, got {lordGame.Player2.Hero.BaseHealth}/{lordGame.Player2.Hero.Damage}/{lordGame.Player2.Hero.Health}");

        // Escaped, HeroPowerChoice, PlagueLordDamage, and NextBossBonus must survive CloneExact, Snapshot round-trip, and rewind.
        var factsGame = GameFor(lordSpec);
        byte[] factsBaseline = factsGame.SaveSnapshot();
        TombsRules.SetHeroPower(factsGame.Player1, Cards.FromId("ULDA_Reno_HP2"));
        TombsRules.AddPlagueLordDamage(factsGame, 12);
        TombsRules.AddNextBossBonus(factsGame.Player1, Cards.FromId("ULDA_504"));
        Check(TombsRules.EscapeToTavern(factsGame.Player1), "escape records on run");
        int expectedEscapeHp = factsGame.Player2.Hero.Health;
        foreach (var copy in new[] { factsGame.CloneExact(), Game.LoadSnapshot(factsGame.SaveSnapshot()) })
        {
            Check(TombsRules.Escaped(copy) && TombsRules.EscapeHealth(copy) == expectedEscapeHp
                && TombsRules.HeroPowerChoice(copy.Player1)?.Id == "ULDA_Reno_HP2"
                && TombsRules.PlagueLordDamage(copy) == 12
                && TombsRules.NextBossBonus(copy).SingleOrDefault()?.Id == "ULDA_504",
                "Tombs run facts survive clone and snapshot round-trip");
        }
        restoreInPlace.Invoke(factsGame, new object[] { factsBaseline });
        Check(!TombsRules.Escaped(factsGame) && TombsRules.EscapeHealth(factsGame) == -1
            && TombsRules.HeroPowerChoice(factsGame.Player1) == null
            && TombsRules.PlagueLordDamage(factsGame) == 0
            && TombsRules.NextBossBonus(factsGame).Count == 0,
            "Tombs run facts reset on in-place rewind");
    }

    private static Game GameFor(EncounterSpec spec, int seed = 41)
    {
        var game = new Game(new GameConfig {
            Player1HeroCard = Cards.FromId(spec.PlayerHero), Player2HeroCard = Cards.FromId(spec.NpcHero),
            Player1HeroPower = Cards.FromId(spec.PlayerHeroPower), Player2HeroPower = Cards.FromId(spec.NpcHeroPower),
            Player1Deck = spec.PlayerDeck.Select(Cards.FromId).ToList(), Player2Deck = spec.NpcDeck.Select(Cards.FromId).ToList(),
            Player1StartingHealth = spec.PlayerStartingHealth, Player2StartingHealth = spec.NpcStartingHealth,
            Player1SkipOpeningDraws = spec.PlayerHasNoDeck, Player2SkipOpeningDraws = spec.NpcHasNoDeck,
            Player1Loadout = spec.PlayerLoadout, Player1RunSlotIds = spec.PlayerDeckSlotIds?.ToArray(),
            Player1RunPassiveSlotIds = spec.PlayerPassiveSlotIds?.ToArray(),
            PreOpeningSetup = spec.PreOpeningSetup, OpeningChoice = spec.OpeningChoice,
            StartPlayer = 1, ForceFirstPlayer = true, SkipMulligan = true, Shuffle = true, History = true, RandomSeed = seed,
        });
        game.StartGame();
        return game;
    }
}
