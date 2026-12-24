using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using PegasusGame;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using NativeOption = PegasusGame.Option;

internal static partial class Program
{
    private static void SandboxStageNative()
    {
        SandboxStageSuppressesPlayerTimer();
        using var fixture = new LikeMatchFixture(begin: true, PetFamilyWithNative(4));
        var packets = new Capture();
        var recorder = new DecisionKinds();
        var match = new NativeMatch(packets.Send, "mage", "showcase-demon-hunter-outcast", 7) {
            StartingPlayer = 1, SynchronousNpc = true, OpponentPetCard = PetFamilyWithNative(4), Recorder = recorder
        };
        match.Start();
        match.SendChoices(packets.Last<EntityChoices>(17).Id, new List<int>());
        var original = match.Game;
        int originalOptions = match.HumanOptionsId;
        int originalPackets = packets.Packets.Count;
        string pendingId = fixture.Profile.Pending.Id;
        byte[] pendingBytes = File.ReadAllBytes(fixture.Path);
        void Persist() => fixture.Profile.MarkSandboxStage(pendingId);

        foreach (var test in new[] {
            (Scenario: "humanCorpses=1", Message: "needs a Death Knight"),
            (Scenario: "humanSeat=second", Message: "Launch-only"),
            (Scenario: "npcPet=PET_4_3", Message: "Launch-only"),
            (Scenario: "missionId=2663", Message: "Launch-only"),
            (Scenario: "npcDeck=CS2_182", Message: "Launch-only"),
            (Scenario: "npcSkin=HERO_06", Message: "Launch-only"),
            (Scenario: "humanStartOfGame=JAIL_509", Message: "Launch-only") })
        {
            try
            {
                match.SandboxStage(DebugScenario.Parse(test.Scenario), Persist);
                throw new Exception("Sandbox accepted " + test.Scenario);
            }
            catch (InvalidOperationException failure) when (failure.Message.Contains(test.Message)) { }
            Check(ReferenceEquals(original, match.Game) && match.HumanOptionsId == originalOptions
                && packets.Packets.Count == originalPackets && match.DebugScenario == null
                && fixture.Profile.Pending.Id == pendingId && !fixture.Profile.Pending.DebugScenario
                && pendingBytes.SequenceEqual(File.ReadAllBytes(fixture.Path)),
                "rejection preserves live game, options, packets and save for " + test.Scenario);
        }

        const string stage = "humanMana=6\nhumanDeckTop=CS2_182\nhumanBoard=EX1_341\nhumanHeroDamage=7\nhumanHand=CS2_029";
        try
        {
            match.SandboxStage(DebugScenario.Parse(stage), () => throw new IOException("save failed"));
            throw new Exception("Sandbox ignored guard write failure");
        }
        catch (IOException failure) when (failure.Message == "save failed") { }
        Check(ReferenceEquals(original, match.Game) && match.HumanOptionsId == originalOptions
            && packets.Packets.Count == originalPackets && !fixture.Profile.Pending.DebugScenario,
            "failed guard write leaves the live game and pending match untouched");

        int[] Pets() => packets.HistorySnapshots().SelectMany(history => history.List)
            .Where(entry => entry.HasFullEntity && entry.FullEntity.Name?.StartsWith("PET_") == true)
            .Select(entry => entry.FullEntity.Entity).Distinct().OrderBy(id => id).ToArray();
        var pets = Pets();
        Check(pets.Length == 2, "both pet actors created");
        Check(match.ReceiveNativePetTreat(67) && !match.ReceiveNativePetTreat(67), "one starting treat before staging");
        int originalDeckCount = original.Player1.DeckZone.Count;

        string fullBoard = "humanHandClear=1\nhumanHand=EX1_166\nhumanBoard="
            + string.Join(",", Enumerable.Repeat("CS2_182", 7));
        var openingTypes = original.IdEntityDic.ToDictionary(pair => pair.Key, pair => pair.Value.Card.Type);
        match.SandboxStage(DebugScenario.Parse(fullBoard), Persist);
        var yetiIds = match.Game.Player1.BoardZone.Select(card => card.Id).ToHashSet();
        int fullBoardMax = match.Game.IdEntityDic.Max(pair => pair.Key);
        Check(yetiIds.Count == 7 && yetiIds.All(id => id > openingTypes.Keys.Max()), "full-board Yetis have fresh IDs");
        int resetCursor = packets.WirePackets.Count;
        match.SandboxStage(DebugScenario.Parse("humanHandClear=1\nhumanHand=EX1_166\nnpcBoard=CS2_182\noverdraw=human-godfrey"), Persist);
        var atlas = match.Game.Player1.AppliedEnchantments.Single(card => card.Card.Id == "JAIL_509e");
        Check(match.Game.Player1.BoardZone.Count == 0 && match.Game.Player2.BoardZone.Count == 1
            && atlas.Id > fullBoardMax, "0-vs-1 creates Godfrey's Atlas beyond the full-board registry");
        Check(openingTypes.All(pair => match.Game.IdEntityDic.TryGetValue(pair.Key, out var entity) && entity.Card.Type == pair.Value)
            && match.Game.IdEntityDic.All(pair => openingTypes.ContainsKey(pair.Key) || pair.Key > fullBoardMax && !pets.Contains(pair.Key)),
            "restaging preserves opening IDs and card types and gives all new entities fresh IDs below the pet range");
        var resetHistory = packets.HistorySnapshots(resetCursor).SelectMany(history => history.List).ToArray();
        int resetAt = Array.FindIndex(resetHistory, row => row.HasResetGame);
        Check(resetAt >= 0 && yetiIds.SetEquals(resetHistory.Take(resetAt)
            .Where(row => row.HasTagChange && yetiIds.Contains(row.TagChange.Entity)
                && row.TagChange.Tag == (int)GameTag.ZONE && row.TagChange.Value == (int)SabberStoneCore.Enums.Zone.REMOVEDFROMGAME)
            .Select(row => row.TagChange.Entity)), "wire retires all seven old Yetis before RESET_GAME");
        Check(resetHistory.Skip(resetAt).All(row => (!row.HasFullEntity || !yetiIds.Contains(row.FullEntity.Entity))
            && (!row.HasTagChange || row.TagChange.Tag != (int)GameTag.CARDTYPE || !yetiIds.Contains(row.TagChange.Entity))),
            "RESET_GAME never recycles a Yeti ID or changes its card type");
        Console.WriteLine("PASS sandbox entity IDs: full-board to 0-vs-1 retires seven minions and assigns a fresh enchantment ID");

        (int Index, int Seed, string Action) StageAndTakeNpcDecision()
        {
            int cursor = packets.WirePackets.Count;
            string applied = match.SandboxStage(DebugScenario.Parse(stage), Persist);
            var game = match.Game;
            Check(applied.Contains("humanHand=CS2_029") && fixture.Profile.Pending.DebugScenario,
                "the persisted guard precedes installed staging");
            Check(game.Step == Step.MAIN_ACTION && game.Player1.DeckZone.Count == originalDeckCount + 1
                && game.Player1.HandZone.Count == 5 && game.Player1.HandZone.Any(card => card.Card.Id == "CS2_182"),
                "stage runs one first draw from the staged deck top");
            Check(game.HistoryFacts.Query.Events<TurnStartedFact>().Count() == 1 && game.Player1.BaseMana == 6
                && game.Player1.Hero.Damage == 4, "stage starts the first turn and triggers Lightwell once");
            var tags = packets.HistorySnapshots(cursor).SelectMany(history => history.List)
                .Where(entry => entry.HasFullEntity && pets.Contains(entry.FullEntity.Entity))
                .SelectMany(entry => entry.FullEntity.Tags).ToArray();
            Check(Pets().SequenceEqual(pets) && tags.Any(tag => tag.Name == NativeMatch.PetTreatsGeneratedTag && tag.Value == 1)
                && tags.Any(tag => tag.Name == NativeMatch.PetTreatsFedTag && tag.Value == 0), "restage preserves both pet IDs and resets both treat tags");
            Check(match.ReceiveNativePetTreat(67) && !match.ReceiveNativePetTreat(67), "a fresh treat can be fed after restaging");
            int index = recorder.Decisions.Count;
            SendEndTurn(match, packets);
            Check(recorder.Decisions.Count > index, "NPC produced a decision after staging");
            return recorder.Decisions[index];
        }
        var first = StageAndTakeNpcDecision();
        Check(first.Index == 1 && StageAndTakeNpcDecision() == first, "identical stages repeat the first NPC decision, index and seed");

        Check(match.NpcPublicEventIndex > 0, "pre-stage actions used the NPC personality-roll index");
        var oldHumanTurn = typeof(NativeMatch).GetField("npcHumanTurn",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        object oldHistory = oldHumanTurn.GetValue(match);
        using var writer = new StringWriter();
        using var journal = new PlaytestRecord(writer, new Dictionary<string, object> { { "type", "header" } });
        match.Recorder = journal;
        const string npcCostStage = "npcHand=TLC_248\nnpcHandMods=TLC_248,10,-,-,-\nnpcPlayNext=TLC_248\nnpcMana=10";
        long sequenceBeforeStage = 0;
        foreach (string text in new[] { stage, npcCostStage })
        {
            long before = journal.LastSequence;
            match.SandboxStage(DebugScenario.Parse(text), Persist);
            Check(match.NpcPublicEventIndex == 0 && !ReferenceEquals(oldHistory, oldHumanTurn.GetValue(match)),
                "each stage resets the public roll index and human turn memory");
            oldHistory = oldHumanTurn.GetValue(match);
            Check(journal.LastSequence > Math.Max(before, sequenceBeforeStage), "journal sequence survives staging");
            sequenceBeforeStage = journal.LastSequence;
            SendEndTurn(match, packets);
        }
        Check(match.DebugScenario.ScriptedNpcPlaysRemaining == 0
            && match.Game.Player2.BoardZone.Any(card => card.Card.Id == "TLC_248"),
            "NPC spends ten mana on the staged 11-mana card and consumes npcPlayNext");
        journal.Dispose();
        var human = LocalDecks.Get("mage"); var npc = LocalDecks.Get("showcase-demon-hunter-outcast");
        var config = new GameConfig {
            Player1Name = "Player", Player2Name = npc.Opponent,
            Player1HeroCard = Cards.FromId(human.Hero), Player2HeroCard = Cards.FromId(npc.Hero),
            Player1HeroClass = Cards.FromId(human.Hero).Class, Player2HeroClass = Cards.FromId(npc.Hero).Class,
            Player1Deck = human.Build(), Player2Deck = npc.Build(),
            Player1Sideboards = human.Sideboards, Player2Sideboards = npc.Sideboards,
            RandomSeed = 7, StartPlayer = 1, FormatType = FormatType.FT_WILD, Shuffle = true,
            SkipMulligan = false, History = true, EnableCorpses = true
        };
        var stageRows = new List<string>();
        foreach (string line in writer.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            using var document = JsonDocument.Parse(line);
            var row = document.RootElement;
            if (row.GetProperty("type").GetString() != "sandbox-stage") continue;
            string canonical = row.GetProperty("scenario").GetString();
            stageRows.Add(canonical);
            var replay = new SabberStoneCore.Model.Game(config.Clone());
            replay.StartGame();
            DebugScenario.Parse(canonical).PrepareSandboxStage(replay, row.GetProperty("entityIdFloor").GetInt32());
            Check(row.GetProperty("fingerprint").GetString() == MatchRecorder.Fingerprint(replay)
                && row.GetProperty("rngState").GetString() == MatchRecorder.RandomState(replay),
                "replay of stage " + stageRows.Count + " matches state and RNG");
        }
        Check(stageRows.SequenceEqual(new[] { stage, npcCostStage }.Select(text => DebugScenario.Parse(text).Canonical())),
            "two successive stage events record their own canonical scenarios");

        const string costStage = "humanHand=TIME_034,CS2_029\nhumanHandHealth=TIME_034\nhumanHandHealthWing=CS2_029\nhumanManaRaw=32,333\nnpcManaRaw=6,777";
        var costs = DebugScenario.ParseSandboxStage(costStage, match.FirstPlayer);
        string appliedCosts = match.SandboxStage(costs, Persist);
        Check(match.FirstPlayer == 1 && costs.FirstPlayer == null && !costs.Canonical().Contains("humanSeat")
            && match.Game.Player1.RemainingMana == 32 && match.Game.Player2.BaseMana == 777
            && appliedCosts.Contains("humanHandHealth=TIME_034") && appliedCosts.Contains("humanHandHealthWing=CS2_029"),
            "restage applies raw mana and both Health-cost settings using the preserved first seat");
        foreach (string text in costStage.Split('\n').Skip(1))
        {
            try
            {
                DebugScenario.ParseSandboxStage("humanHand=TIME_034,CS2_029\n" + text, 2);
                throw new Exception("Restage accepted a first-seat prerequisite when human plays second: " + text);
            }
            catch (ArgumentException failure) when (failure.Message.Contains("needs humanSeat=first")) { }
        }
        try
        {
            DebugScenario.ParseSandboxStage(costStage + "\nhumanSeat=first", match.FirstPlayer);
            throw new Exception("Restage accepted an explicit seat equal to the preserved seat");
        }
        catch (InvalidOperationException failure) when (failure.Message.Contains("Launch-only")) { }

        foreach (bool mixedBoard in new[] { false, true })
        {
            string board = mixedBoard ? "\nhumanBoard=CS2_182,CATA_185,CORE_BT_156\nnpcBoard=CS2_182,CATA_185,CORE_BT_156"
                : "\nnpcBoard=CS2_182";
            match.SandboxStage(DebugScenario.Parse("humanHand=AT_001\nhumanMana=10" + board), Persist);
            int flameLance = match.Game.Player1.HandZone.Single(card => card.Card.Id == "AT_001").Id;
            var targets = packets.Last<AllOptions>(14).Options.Single(option => option.MainOption?.Id == flameLance)
                .MainOption.Targets.Select(target => target.Id).OrderBy(id => id);
            var yetis = match.Game.Player1.BoardZone.Concat(match.Game.Player2.BoardZone)
                .Where(card => card.Card.Id == "CS2_182").Select(card => card.Id).OrderBy(id => id);
            Check(targets.SequenceEqual(yetis), "Flame Lance permits exactly the staged Yetis");
        }

        match.SandboxStage(DebugScenario.Parse("humanBoard=CS2_171\nhumanBoardStats=6,10\nnpcBoard=CATA_185\nnpcBoardStats=0,1"), Persist);
        int killer = match.Game.Player1.BoardZone.Single().Id;
        int victim = match.Game.Player2.BoardZone.Single().Id;
        var attackOptions = packets.Last<AllOptions>(14);
        int attack = attackOptions.Options.FindIndex(option => option.Type_ == NativeOption.Type.POWER && option.MainOption?.Id == killer);
        Check(attack >= 0 && attackOptions.Options[attack].MainOption.Targets.Any(target => target.Id == victim),
            "staged Charge minion can attack the Elusive victim");
        match.SendOption(attackOptions.Id, attack, victim, -1, 0);
        Check(match.Game.Player2.BoardZone.Count == 0
            && match.Game.Player1.BoardZone.Any(card => card.Id == killer && card.Card.Id == "CATA_185"),
            "Faceless Replicator transforms the surviving combat killer");

        match.SandboxStage(DebugScenario.Parse("humanHandClear=1\nhumanHand=LOE_029\nhumanMana=10"), Persist);
        int scarab = match.Game.Player1.HandZone.Single(card => card.Card.Id == "LOE_029").Id;
        SendFixtureCard(match, packets, "LOE_029", 0);
        var choice = packets.Last<EntityChoices>(17);
        Check(choice.Source == scarab && choice.ChoiceType == (int)ChoiceType.GENERAL && choice.Entities.Count > 0,
            "Jeweled Scarab offers Discover from the played entity");
        int selected = choice.Entities[0];
        match.SendChoices(choice.Id, new List<int> { selected });
        Check(match.Game.Player1.HandZone.Any(card => card.Id == selected), "Discover delivers the selected entity to hand");

        bool failDelivery = false;
        var broken = new NativeMatch((id, message) => {
            if (failDelivery) throw new IOException("client send failed");
            packets.Send(id, message);
        }, "mage", "warrior", 7) { StartingPlayer = 1, SynchronousNpc = true };
        broken.Start();
        broken.SendChoices(packets.Last<EntityChoices>(17).Id, new List<int>());
        var previousGame = broken.Game;
        var committedStage = DebugScenario.Parse(stage);
        string receipt = null;
        try
        {
            failDelivery = true;
            broken.SandboxStage(committedStage, Persist, applied => receipt = applied);
            throw new Exception("Stage hid the transport failure");
        }
        catch (IOException failure) when (failure.Message == "client send failed") { }
        Check(receipt == broken.DebugScenarioApplied && receipt != null && broken.DebugScenario == committedStage
            && broken.Game != previousGame && fixture.Profile.Pending.DebugScenario,
            "delivery failure happens after the swap and committed stage receipt");
        Console.WriteLine("PASS native sandbox stage: reset, guard, delivery fault, two replay fingerprints, NPC history, cost override and pet actors");
    }

    private static void SandboxStageSuppressesPlayerTimer()
    {
        foreach (bool sandboxLaunch in new[] { false, true })
        {
            long now = 0;
            var packets = new Capture();
            var match = new NativeMatch(packets.Send, "mage", "warrior", 7) {
                StartingPlayer = 1, SynchronousNpc = true, PlayerTurnTimerEnabled = true,
                NativeHumanInputReady = () => true, TurnTimerClock = () => now,
                DebugScenario = sandboxLaunch ? DebugScenario.Parse("humanMana=6\nsandboxLaunchId=" + RunA) : null,
            };
            match.Start();
            match.SendChoices(packets.Last<EntityChoices>(17).Id, new List<int>());
            int cursor = 0;
            if (!sandboxLaunch)
            {
                match.TickTurnTimer();
                Check(match.PlayerTurnTimerEnabled && packets.HistorySnapshots().SelectMany(history => history.List)
                    .Any(row => row.HasTagChange && row.TagChange.Tag == (int)GameTag.TIMEOUT && row.TagChange.Value == 45),
                    "regular match arms the 45-second clock before staging");
                now = 26_000;
                match.TickTurnTimer();
                Check(packets.Last<PegasusGame.TurnTimer>(9).Show, "regular match shows the rope before staging");
                cursor = packets.WirePackets.Count;
                match.SandboxStage(DebugScenario.Parse("humanMana=6"), () => { });
                Check(!packets.Last<PegasusGame.TurnTimer>(9).Show, "staging clears the existing rope");
            }
            else Check(match.SandboxLaunchId == RunA, "sandbox launch receipt was captured");
            int options = match.HumanOptionsId;
            match.TickTurnTimer();
            now += 26_000;
            match.TickTurnTimer();
            now += 90_000;
            match.TickTurnTimer();
            Check(!match.PlayerTurnTimerEnabled && match.Game.Turn == 1 && match.Game.CurrentPlayer == match.Game.Player1
                && match.HumanOptionsId == options
                && !packets.Packets.Skip(cursor).Any(packet => packet.Message is PegasusGame.TurnTimer timer && timer.Show)
                && !packets.HistorySnapshots(cursor).SelectMany(history => history.List)
                    .Any(row => row.HasTagChange && row.TagChange.Tag == (int)GameTag.TIMEOUT && row.TagChange.Value == 45),
                "sandbox never arms a rope, sends timeout, or ends the player's turn");
        }
        Console.WriteLine("PASS sandbox timer: launch receipt and in-match staging both suppress start and expiry");
    }
}
