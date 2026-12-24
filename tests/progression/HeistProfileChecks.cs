using SabberStoneCore.Model;

internal static class HeistProfileChecks
{
    internal static void Run(string dir)
    {
        var definition = RunCatalog.ForAdventure(438);
        var admission = RunAdmission.Evaluate(definition, id => Cards.FromId(id).Implemented,
            id => Cards.FromId(id) != null, RunClassCards.ClassCards);
        var normal = new RunEngine(admission);
        var heroic = new RunEngine(admission, difficulty: RunDifficulty.Heroic);
        var goals = new (string First, long FirstGoal, string Second, long SecondGoal)[] {
            ("choose-one", 15, "hero-attack", 25), ("secrets", 15, "beasts", 50),
            ("elementals", 25, "frozen-minions", 25), ("weapons", 10, "shields-lost", 25),
            ("health-restored", 50, "spells", 50), ("pirates", 25, "draws", 100),
            ("totems", 25, "overload", 25), ("hero-powers", 25, "demons", 50),
            ("minion-hits", 100, "armor", 50),
        };
        var thresholds = goals.SelectMany(goal => new[] { goal.FirstGoal, goal.SecondGoal }).ToArray();
        var values = new Dictionary<int, long[]>();
        string path = Path.Combine(dir, "heist-progress.xml");
        int normalKey = definition.ServerKeyFor(RunDifficulty.Normal);
        int heroicKey = definition.ServerKeyFor(RunDifficulty.Heroic);
        Check(normalKey == 55 && heroicKey == 344 && definition.SuppressNonCombatCounters, "Heist server save routing");

        void Project(LocalProfile profile, int key, IReadOnlyList<long> expected)
        {
            var difficulty = RunCatalog.DifficultyForKey(definition, key);
            definition.PopulateClientSaveData(values, difficulty, false,
                (hero, counter) => profile.RunProgress(definition, difficulty, hero, counter), null, null);
            Check(values.Count == 18 && expected.Select((amount, i) => values[314 + i].Single() == amount).All(equal => equal),
                "Heist progress projection for key " + key);
        }

        void Lose(LocalProfile profile, RunEngine engine, RunClassStart start, IReadOnlyDictionary<string, long> deltas)
        {
            profile.StartRun(engine, start.Class, start.Hero, 717);
            var fight = profile.BeginRunFight(engine);
            profile.ResolveRunFight(engine, fight.Id, RunFightResult.Lost, out _, counterDeltas: deltas);
            profile.MarkRunEndSeen(engine);
        }

        IReadOnlyDictionary<string, long> Deltas(int i, long below) => new Dictionary<string, long> {
            [goals[i].First] = goals[i].FirstGoal - below, [goals[i].Second] = goals[i].SecondGoal - below,
            // These counters belong to other heroes and must never appear under their subkeys.
            [goals[(i + 1) % goals.Length].First] = 900,
        };

        using (var profile = new LocalProfile(path))
        {
            Project(profile, normalKey, new long[18]);
            Project(profile, heroicKey, new long[18]);

            var druid = definition.ClassStart("DRUID");
            var state = profile.StartRun(normal, druid.Class, druid.Hero, 717);
            bool testedTavern = false;
            while (state.Status == RunStatus.Active)
            {
                if (state.Offer != null) state = profile.ChooseRunReward(normal, 0);
                else
                {
                    var fight = profile.BeginRunFight(normal);
                    bool tavern = fight.Encounter.Kind == RunEncounterKind.Tavern;
                    state = profile.ResolveRunFight(normal, fight.Id, RunFightResult.Won, out _,
                        counterDeltas: tavern ? Deltas(0, 0) : null);
                    testedTavern |= tavern;
                }
            }
            Check(testedTavern && state.Status == RunStatus.Won, "Heist clears Normal bank through a tavern");
            profile.MarkRunEndSeen(normal);
            Project(profile, normalKey, new long[18]);

            for (int i = 0; i < goals.Length; i++)
                Lose(profile, normal, definition.Classes[i], Deltas(i, 1));
            Project(profile, normalKey, thresholds.Select(n => n - 1).ToArray());
            Project(profile, heroicKey, new long[18]);
            for (int i = 0; i < goals.Length; i++)
            {
                var start = definition.Classes[i];
                Lose(profile, normal, start, new Dictionary<string, long> { [goals[i].First] = 1, [goals[i].Second] = 1 });
                Lose(profile, heroic, start, Deltas(i, 0));
            }
            Project(profile, normalKey, thresholds);
            Project(profile, heroicKey, thresholds);

            Lose(profile, heroic, druid, new Dictionary<string, long> { [goals[0].First] = 2 });
            Project(profile, heroicKey, thresholds.Select((n, i) => n + (i == 0 ? 2 : 0)).ToArray());
            Project(profile, normalKey, thresholds);
        }

        using (var reloaded = new LocalProfile(path))
        {
            Project(reloaded, normalKey, thresholds);
            Project(reloaded, heroicKey, thresholds.Select((n, i) => n + (i == 0 ? 2 : 0)).ToArray());
        }
        Console.WriteLine("PASS Heist Hero Power counters persist separately in Normal and Heroic");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
