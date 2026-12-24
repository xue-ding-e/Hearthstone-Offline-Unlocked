using HsSim;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static Core2026Proof;

// Brawl (EX1_407): picks one random interactable minion to survive, destroys all other interactable minions,
// leaves Untouchable/Dormant minions alone, and emits META_DATA(TARGET) naming every participating minion
// (including the survivor) inside the POWER block before any TO_BE_DESTROYED tag change so client BrawlSpell.FindSurvivor()
// identifies the survivor instead of stranding losing cards on board.
internal static class BrawlProof
{
    private static void Verify(bool condition, string message) => Core2026Proof.Check(condition, "BrawlProof: " + message);

    private static Game Fixture(int seed)
    {
        var game = new Game(new GameConfig {
            RandomSeed = seed, StartPlayer = 1, Shuffle = false, SkipMulligan = true,
            Player1HeroClass = CardClass.WARRIOR, Player2HeroClass = CardClass.PALADIN,
            History = true, Logging = false,
            Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList(),
            Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList(),
            FormatType = FormatType.FT_WILD
        });
        game.StartGame();
        game.Player1.BaseMana = 10;
        game.Player2.BaseMana = 10;
        return game;
    }

    private static List<IPowerHistoryEntry> PowerBlock(Game game, int sourceId)
    {
        var entries = new List<IPowerHistoryEntry>();
        int depth = 0;
        foreach (var entry in game.PowerHistory.Full)
        {
            if (depth == 0 && !(entry is PowerHistoryBlockStart start && start.BlockType == BlockType.POWER && start.Source == sourceId))
                continue;
            entries.Add(entry);
            if (entry is PowerHistoryBlockStart) depth++;
            if (entry is PowerHistoryBlockEnd && --depth == 0) return entries;
        }
        throw new Exception("BrawlProof: missing complete POWER block for entity " + sourceId);
    }

    internal static void Run()
    {
        // 1. Multi-seed random survivor, Untouchable exclusion, TARGET metadata covering survivor + losers, TO_BE_DESTROYED only on losers.
        var survivorSlots = new HashSet<int>();
        for (int seed = 1; seed <= 12; seed++)
        {
            var g = Fixture(seed);
            var p1 = g.Player1; var p2 = g.Player2;
            var m0 = Summon(p1, "CS2_182");
            var m1 = Summon(p1, "CS2_120");
            var sleeper = Summon(p1, "TIME_046");
            Verify(sleeper.IsDormant && sleeper.Untouchable, "Cyborg Patriarch is Dormant/Untouchable");
            var m2 = Summon(p2, "CS2_182");
            var portal = Summon(p2, "UNG_829t2");
            Verify(portal.Untouchable && !portal.IsDormant, "Nether Portal is Untouchable");
            var participants = new[] { m0, m1, m2 };

            int randomCalls = 0;
            EventHandler<bool> onRandom = (_, happened) => { if (happened) randomCalls++; };
            g.RandomHappenedEvent += onRandom;
            long drawsBefore = g.Random.CaptureState().DrawCount;

            var brawl = Play(g, p1, "EX1_407");
            g.RandomHappenedEvent -= onRandom;
            Verify(randomCalls == 1 && g.Random.CaptureState().DrawCount == drawsBefore + 1, "Brawl consumes exactly one RNG draw and notifies random listener once");

            var alive = participants.Where(m => m.Zone.Type == Zone.PLAY).ToArray();
            var dead = participants.Where(m => m.Zone.Type == Zone.GRAVEYARD).ToArray();
            Verify(alive.Length == 1 && dead.Length == 2, "exactly one interactable minion survives and the other two die");
            Verify(sleeper.Zone.Type == Zone.PLAY && portal.Zone.Type == Zone.PLAY, "Dormant minion and Nether Portal survive untouched");
            var survivor = alive[0];
            survivorSlots.Add(Array.IndexOf(participants, survivor));

            var power = PowerBlock(g, brawl.Id);
            var targetMeta = power.OfType<PowerHistoryMetaData>().Where(m => m.Type == MetaDataType.TARGET).ToArray();
            Verify(targetMeta.Length == 1, "Brawl POWER block emits exactly one META_DATA(TARGET)");
            Verify(targetMeta[0].Data == brawl.Id, "META_DATA(TARGET).Data matches Brawl source entity ID");
            Verify(targetMeta[0].Info.SequenceEqual(participants.Select(m => m.Id)),
                "META_DATA(TARGET).Info lists all interactable minions (survivor + losers) in board order, excluding Untouchables");

            var destroyedTags = power.OfType<PowerHistoryTagChange>()
                .Where(tc => tc.Tag == GameTag.TO_BE_DESTROYED && tc.Value == 1)
                .Select(tc => tc.EntityId).ToArray();
            Verify(destroyedTags.Length == 2 && destroyedTags.ToHashSet().SetEquals(dead.Select(m => m.Id)),
                "TO_BE_DESTROYED=1 is emitted only on the losing minions");
            Verify(!destroyedTags.Contains(survivor.Id), "survivor does not receive TO_BE_DESTROYED=1");

            int targetIndex = power.IndexOf(targetMeta[0]);
            int firstTagIndex = power.FindIndex(e => e is PowerHistoryTagChange);
            Verify(firstTagIndex > targetIndex, "META_DATA(TARGET) precedes every TAG_CHANGE in Brawl's POWER block");

            var deaths = g.HistoryFacts.Query.Deaths().Where(d => d.SourceId == brawl.Id).ToArray();
            Verify(deaths.Length == 2 && deaths.All(d => d.Cause == HistoryDeathCause.Destroy)
                && deaths.Select(d => d.EntityId).ToHashSet().SetEquals(dead.Select(m => m.Id)),
                "HistoryFacts records every loser death with Brawl as source and cause Destroy");

            if (seed == 1)
            {
                var cloned = g.CloneExact(history: true);
                var snapped = Game.LoadSnapshotWithPools(g.SaveSnapshot(), g.OfflinePools);
                Verify(Canonical.State(g) == Canonical.State(cloned) && g.Random.CaptureState().Equals(cloned.Random.CaptureState()), "exact clone parity after Brawl");
                Verify(Canonical.State(g) == Canonical.State(snapped) && g.Random.CaptureState().Equals(snapped.Random.CaptureState()), "snapshot parity after Brawl");
            }
        }
        Verify(survivorSlots.Count == 3, "Brawl survivor varies across all 3 interactable slots over 12 seeds");

        // 2. Opponent cast also emits TARGET covering survivor + losers.
        {
            var g = Fixture(5);
            var p1 = g.Player1; var p2 = g.Player2;
            var mine = Summon(p1, "CS2_182");
            var theirs = Summon(p2, "CS2_120");
            Verify(g.Process(EndTurnTask.Any(p1)), "pass to opponent");
            var brawl = Play(g, p2, "EX1_407");
            var power = PowerBlock(g, brawl.Id);
            var targetMeta = power.OfType<PowerHistoryMetaData>().Single(m => m.Type == MetaDataType.TARGET);
            Verify(targetMeta.Data == brawl.Id && targetMeta.Info.SequenceEqual(new[] { theirs.Id, mine.Id }),
                "opponent Brawl emits TARGET for both boards starting with caster's board");
            var destroyed = power.OfType<PowerHistoryTagChange>()
                .Where(tc => tc.Tag == GameTag.TO_BE_DESTROYED && tc.Value == 1)
                .Select(tc => tc.EntityId).ToArray();
            var survivor = mine.Zone.Type == Zone.PLAY ? mine : theirs;
            var loser = survivor == mine ? theirs : mine;
            Verify(destroyed.SequenceEqual(new[] { loser.Id }) && survivor.Zone.Type == Zone.PLAY && loser.Zone.Type == Zone.GRAVEYARD,
                "opponent Brawl marks only the loser TO_BE_DESTROYED=1");
        }

        // 3. Edge case: only 1 interactable minion (+ 1 Dormant minion satisfying REQ_MINIMUM_TOTAL_MINIONS=2): no TARGET, no destroys, no RNG.
        {
            var g = Fixture(7);
            var p1 = g.Player1;
            var lone = Summon(p1, "CS2_182");
            var sleeper = Summon(p1, "TIME_046");
            int randomCalls = 0;
            g.RandomHappenedEvent += (_, happened) => { if (happened) randomCalls++; };
            var brawl = Play(g, p1, "EX1_407");
            Verify(randomCalls == 0, "Brawl with 1 interactable minion draws no RNG");
            Verify(lone.Zone.Type == Zone.PLAY && sleeper.Zone.Type == Zone.PLAY, "lone interactable minion and Dormant minion both survive");
            var power = PowerBlock(g, brawl.Id);
            Verify(!power.OfType<PowerHistoryMetaData>().Any(m => m.Type == MetaDataType.TARGET),
                "Brawl with <2 interactable minions emits no TARGET metadata");
        }

        Console.WriteLine("PASS BrawlProof: survivor selection, Untouchable exclusion, TARGET metadata, opponent cast, 1-minion fizzle, clone/snapshot");
    }
}
