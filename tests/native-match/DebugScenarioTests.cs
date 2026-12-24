using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using PegasusGame;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using EngineZone = SabberStoneCore.Enums.Zone;
using NativeOption = PegasusGame.Option;

// DebugScenario (plugin/Npc/DebugScenario.cs): parsing, one-shot consumption, exact staging of the NPC's first draw behind
// a hidden transport entity, mana, and the central "a scenario match never settles" gate.
internal static partial class Program
{
    private static void DebugScenarioTests()
    {
        DebugScenarioParsing();
        DebugScenarioMatch();
        DebugScenarioStartOfGame();
        DebugScenarioBoardStats();
        DebugScenarioSummonStats();
        DebugScenarioHandMods();
        DebugScenarioManaRawAndClear();
        DebugScenarioBossMatch();
        RunEncounterMatch();
        RejectedScenarioDropsItsEncounter();
        DebugScenarioNpcPlayNext();
        Console.WriteLine("PASS debug scenario: validation, one-shot file, hidden NPC first draw, mana, no settlement, boss match, run encounter");
    }

    // Dungeon Run's Giant Rat deck (data/runs/loot-v1.json, from https://hearthstone.wiki.gg/wiki/Giant_Rat_(boss)).
    private const string GiantRatDeck = "EX1_549,DS1_175,CS2_237,EX1_537,CS2_171,CS2_169,EX1_076,CS2_120,CS2_203,CS2_201";
    // Dungeon Run's Mage start deck (data/runs/loot-v1.json).
    private const string MageRunDeck = "EX1_277,NEW1_012,NEW1_021,CS2_024,EX1_608,CS2_117,EX1_289,CS2_182,CS2_029,CS2_028";

    private static string SortedIds(IEnumerable<string> ids) => string.Join(",", ids.OrderBy(id => id, StringComparer.Ordinal));
    private static IEnumerable<string> Dealt(SabberStoneCore.Model.Entities.Controller player) =>
        player.DeckZone.Select(card => card.Card.Id).Concat(player.HandZone.Select(card => card.Card.Id).Where(id => id != "GAME_005"));

    [GroupProof("armor-combat-freeze", ProofKind.Native)]
    private static void ArmorCombatFreezeHistory()
    {
        using var catalog = JsonDocument.Parse(File.ReadAllText("data/runs/loot-v1.json"));
        var boss = catalog.RootElement.GetProperty("bosses").EnumerateArray()
            .Single(row => row.GetProperty("id").GetString() == "overseer-mogark");
        string bossHero = boss.GetProperty("hero").GetString();
        string bossDeck = string.Join(",", boss.GetProperty("deck").EnumerateArray().SelectMany(row =>
            Enumerable.Repeat(row.GetProperty("id").GetString(), row.GetProperty("count").GetInt32())));
        int mission = catalog.RootElement.GetProperty("client").GetProperty("scenario").GetInt32();
        string setup = "humanBoard=CS2_033\nheroAttack=human\nattackArmor=6\nnpcHand=CS2_106\nnpcMana=3";
        foreach (bool isBoss in new[] { true, false })
        {
            var run = new Capture();
            var match = new NativeMatch(run.Send, "mage", "warrior", 4242) {
                StartingPlayer = 1,
                DebugScenario = DebugScenario.Parse(isBoss ? setup + $"\nnpcHero={bossHero}\nnpcDeck={bossDeck}\nmissionId={mission}" : setup),
            };
            match.Start();
            match.SendChoices(run.Last<EntityChoices>(17).Id, new List<int>());
            var game = match.Game;
            var hero = game.Player2.Hero;
            var elemental = game.Player1.BoardZone.Single();
            Check(hero.Card.Id == (isBoss ? bossHero : "HERO_01") && hero.Armor == 6 && hero.Weapon == null,
                "armored hero starts without a weapon");
            var openingHistory = run.HistorySnapshots().SelectMany(packet => packet.List).ToArray();
            if (isBoss)
            {
                var create = openingHistory.First(entry => entry.HasCreateGame).CreateGame;
                Check(create.Players.Single(player => player.Id == game.Player2.PlayerId).Entity.Tags
                    .Any(tag => tag.Name == (int)GameTag.HERO_ENTITY && tag.Value == hero.Id), "mission links the NPC hero in CreateGame");
            }
            string portrait = match.PresentationCardId(hero.Id, hero.Card.Id, game.Player2.Id);
            Check(openingHistory.Any(entry => entry.HasFullEntity && entry.FullEntity.Entity == hero.Id && entry.FullEntity.Name == portrait),
                "NPC portrait is the attacked hero entity");

            var options = run.Last<AllOptions>(14);
            int option = options.Options.FindIndex(o => o.MainOption?.Id == elemental.Id && o.MainOption.Targets.Any(t => t.Id == hero.Id));
            Check(option >= 0, "native Water Elemental attack offered");
            int cursor = run.Packets.Count;
            match.SendOption(options.Id, option, hero.Id, -1, 0);
            var tags = run.HistorySnapshots(cursor).SelectMany(packet => packet.List)
                .Where(entry => entry.HasTagChange && entry.TagChange.Entity == hero.Id).Select(entry => entry.TagChange).ToList();
            Check(tags.Any(tag => tag.Tag == (int)GameTag.ARMOR && tag.Value == 3)
                && tags.Count(tag => tag.Tag == (int)GameTag.FROZEN && tag.Value == 1) == 1
                && !tags.Any(tag => tag.Tag == (int)GameTag.DAMAGE), hero.Card.Id + ": armor-only hit freezes the correct native actor");

            InvokeProcess(match, EndTurnTask.Any(game.Player1));
            FlushHistory(match);
            var axe = game.Player2.Options().First(t => t.PlayerTaskType == PlayerTaskType.PLAY_CARD && t.Source.Card.Id == "CS2_106");
            InvokeProcess(match, axe);
            FlushHistory(match);
            Check(hero.Weapon?.Id == axe.Source.Id && hero.IsFrozen && !game.Player2.Options().Any(t => t.PlayerTaskType == PlayerTaskType.HERO_ATTACK),
                "equipping Fiery War Axe preserves Freeze and prevents the attack");
            Check(ReplayNativeEntityTags(run.HistorySnapshots().SelectMany(packet => packet.List), hero.Id)
                .GetValueOrDefault((int)GameTag.FROZEN) == 1, "equipping preserves the native actor's Frozen tag");
            cursor = run.Packets.Count;
            InvokeProcess(match, EndTurnTask.Any(game.Player2));
            FlushHistory(match);
            Check(run.HistorySnapshots(cursor).SelectMany(packet => packet.List).Any(entry => entry.HasTagChange
                && entry.TagChange.Entity == hero.Id && entry.TagChange.Tag == (int)GameTag.FROZEN && entry.TagChange.Value == 0),
                "the hero thaws on the wire after its missed attack turn");
            Console.WriteLine("PASS native armor combat Freeze: " + hero.Card.Id);
        }
    }

    // A run mode's boss fight, as Dungeon Run stages round 1: the player's run deck at 15 Health going first, the boss with its
    // own deck, no Coin and two early crystals (round 8's rule, here to see it applied), on the boss's mission.
    private static void RunEncounterMatch()
    {
        var encounter = new EncounterSpec {
            PlayerHero = "HERO_08", PlayerDeck = MageRunDeck.Split(','), PlayerStartingHealth = 15,
            NpcHero = "LOOTA_BOSS_18h", NpcDeck = GiantRatDeck.Split(','), NpcName = "Giant Rat", NpcCoin = false, NpcStartingMana = 2,
            FirstPlayer = 1, MissionId = 2663,
            PlayerLoadout = new[] { "LOOTA_801" }, NpcBoard = new[] { "LOOTA_BOSS_20t" },
            PlayerHand = new[] { "LOOTA_BOSS_49t2", "LOOTA_BOSS_49t2" },
        };
        var run = new Capture();
        double now = 0;
        var userUi = new List<UserUI>();
        var match = new NativeMatch(run.Send, "mage", "warrior", 4242) {
            Encounter = encounter, NpcClock = () => now += 0.1, NativeNpcIdle = () => true,
            NativeNpcUserUI = packet => { userUi.Add(packet); return true; }, BotTrace = _ => { },
        };
        Check(ReferenceEquals(match.ActiveEncounter, encounter), "before Start the match reports the encounter it will use");
        match.Start();
        var game = match.Game;
        Check(ReferenceEquals(match.ActiveEncounter, encounter) && game.FirstPlayer == game.Player1, "the encounter puts the player first");
        Check(game.Player1.Hero.Card.Id == "HERO_08" && game.Player1.Hero.Health == 15 && game.Player1.Hero.BaseHealth == 15,
            "the player starts at the run's 15 Health");
        Check(SortedIds(Dealt(game.Player1)) == SortedIds(MageRunDeck.Split(',')), "the player plays the run deck, not the picked deck");
        Check(game.Player2.Hero.Card.Id == "LOOTA_BOSS_18h" && game.Player2.Hero.Health == 10
            && SortedIds(Dealt(game.Player2)) == SortedIds(GiantRatDeck.Split(',')), "the boss with its own Health and deck");
        Check(game.Player2.HandZone.Count == 4 && game.Player2.HandZone.All(card => card.Card.Id != "GAME_005"),
            "the boss keeps its fourth card and gets no Coin");
        Check(game.Player2.BaseMana == 2 && match.OpponentName == "Giant Rat", "the boss's early crystals and name");
        Check(game.Player1.SetasideZone.Any(card => card.Card.Id == "LOOTA_801") && game.Player1.BaseMana == 0,
            "the loadout waits until after mulligan");
        Check(game.Player2.BoardZone.Single().Card.Id == "LOOTA_BOSS_20t", "the encounter stages the boss board before mulligan");
        var create = run.HistorySnapshots().SelectMany(h => h.List).Select(h => h.CreateGame).First(c => c != null);
        var aiPlayer = create.Players.Single(p => p.Id == game.Player2.PlayerId);
        Check(aiPlayer.GameAccountId.Lo == 0 && aiPlayer.Entity.Tags.Any(tag => tag.Name == (int)GameTag.HERO_ENTITY),
            "a mission encounter gives the client's mission entity its AI player");

        // The boss is not a ladder opponent: it keeps its opening hand instead of the "no plan" full mulligan.
        var offered = run.Packets.Where(p => p.Id == 17).Select(p => p.Message).OfType<EntityChoices>()
            .Where(c => c.PlayerId == game.Player2.PlayerId).Select(c => c.Entities).First();
        Check(offered.OrderBy(id => id).SequenceEqual(game.Player2.HandZone.Select(card => card.Id).OrderBy(id => id)),
            "the boss keeps every card of its opening hand");

        // Boss Hero Powers get a neutral place in the AI's order (an untargeted one used to sort below every card).
        Check(LocalBot.IsBossHeroPower(SabberStoneCore.Model.Cards.FromId("LOOTA_BOSS_18p"))
            && !LocalBot.IsBossHeroPower(SabberStoneCore.Model.Cards.FromId("HERO_08bp")), "boss Hero Powers are told apart from class ones");
        match.SendChoices(run.Last<EntityChoices>(17).Id, new List<int>());
        Check(game.Player1.BaseMana == 2 && game.Player1.HandZone.Count(card => card.Card.Id == "LOOTA_BOSS_49t2") == 2,
            "the loadout and starting hand resolve after mulligan");
        var options = run.Last<AllOptions>(14);
        int endTurn = options.Options.FindIndex(option => option.Type_ == NativeOption.Type.END_TURN);
        match.SendOption(options.Id, endTurn, 0, -1, 0);
        var ratRace = game.Player2.Options().FirstOrDefault(task => task.PlayerTaskType == SabberStoneCore.Tasks.PlayerTasks.PlayerTaskType.HERO_POWER);
        Check(ratRace != null && LocalBot.Score(ratRace) == 10 && LocalBot.Score(ratRace) > LocalBot.Score(SabberStoneCore.Tasks.PlayerTasks.EndTurnTask.Any(game.Player2)),
            "Rat Race is ordered with the boss's plays, not below them");

        var bossCards = game.Player2.HandZone.Concat(game.Player2.BoardZone).Select(card => card.Id).ToHashSet();
        match.NpcRunner.SliceMilliseconds = 1;
        match.NpcRunner.IdleSliceMilliseconds = 1;
        match.NpcRunner.MaxIdleSliceMilliseconds = 1;
        bool thinkingHover = false;
        for (int frame = 0; frame < 1000 && match.NpcRunner.Active && !thinkingHover; frame++)
        {
            int packetCursor = userUi.Count;
            now += 50;
            match.TickNpc();
            thinkingHover = match.NpcRunner.State == NpcTurnState.Thinking && userUi.Skip(packetCursor).Any(packet =>
                packet.PlayerId == game.Player2.PlayerId && packet.HasMouseInfo && bossCards.Contains(packet.MouseInfo.OverCard));
        }
        Check(thinkingHover, "boss focuses its own card during Thinking");
        int beforeStop = userUi.Count;
        match.StopNpc();
        Check(userUi.Count == beforeStop + 1 && userUi.All(packet => packet.HasMouseInfo) && userUi.Last().MouseInfo.OverCard == 0,
            "boss sends hover only and clears focus on stop");
    }

    // Regression: a debug scenario rejected at Start used to keep its npcDeck while its hero was reset. Now the whole
    // encounter it staged is dropped and the ladder opponent plays its own hero and deck.
    private static void RejectedScenarioDropsItsEncounter()
    {
        // The NPC goes first (three opening cards), so four npcOpeningHand cards do not fit: Validate rejects the scenario.
        const string launchId = "2a5a5623-2a7d-475f-b574-0f197cd538e1";
        var scenario = DebugScenario.Parse("npcHero=LOOTA_BOSS_18h\nnpcDeck=" + GiantRatDeck
            + "\nnpcOpeningHand=CS2_182,CS2_182,CS2_182,CS2_182\nhumanSeat=second\nmissionId=2663"
            + "\nrunId=" + RunA + "\nsandboxLaunchId=" + launchId);
        var run = new Capture();
        var match = new NativeMatch(run.Send, "mage", "warrior", 4242) { DebugScenario = scenario, StartingPlayer = 2, BotTrace = _ => { } };
        Check(match.ActiveEncounter.MissionId == 2663, "debug scenario asks to stage the run mission");
        match.PrepareStart();
        Check(match.ActiveEncounter == null && run.Packets.Count == 0, "staging already sees the rejection and sends no early packets");
        match.Start();
        var npc = match.Game.Player2;
        var ladder = LocalDecks.Get("warrior");
        Check(match.DebugScenario == null && match.ActiveEncounter == null, "the rejected scenario and its encounter are dropped");
        Check(match.SandboxLaunchId == launchId && match.SandboxLaunchRunId == RunA,
            "sandbox ownership survives opening validation failure");
        Console.WriteLine("PASS sandbox ownership survives opening validation failure");
        Check(npc.Hero.Card.Id == ladder.Hero && Dealt(npc).All(ladder.CardIds.Contains) && Dealt(npc).Count() == ladder.CardIds.Count,
            "the ladder opponent keeps its own hero and deck: " + npc.Hero.Card.Id);
    }

    // npcHero + npcDeck + missionId: the NPC is the boss with the boss's deck, and CreateGame has what the client's mission entity
    // reads (GenericDungeonMissionEntity.GetOpposingHeroCardID): an AI player with an empty game account and a HERO_ENTITY.
    private static void DebugScenarioBossMatch()
    {
        static string Sorted(IEnumerable<string> ids) => string.Join(",", ids.OrderBy(id => id, StringComparer.Ordinal));
        foreach (bool mission in new[] { true, false })
        {
            var scenario = DebugScenario.Parse("npcHero=LOOTA_BOSS_18h\nnpcDeck=" + GiantRatDeck + (mission ? "\nmissionId=2663" : ""));
            var run = new Capture();
            var match = new NativeMatch(run.Send, "mage", "warrior", 4242) { DebugScenario = scenario, BotTrace = _ => { } };
            match.Start();
            var npc = match.Game.Player2;
            Check(npc.Hero.Card.Id == "LOOTA_BOSS_18h" && npc.Hero.Health == 10 && npc.Hero.HeroPower.Card.Id == "LOOTA_BOSS_18p",
                "the NPC is Giant Rat with Rat Race");
            var dealt = npc.DeckZone.Select(card => card.Card.Id).Concat(npc.HandZone.Select(card => card.Card.Id).Where(id => id != "GAME_005"));
            Check(Sorted(dealt) == Sorted(GiantRatDeck.Split(',')), "npcDeck replaces the ladder deck card for card: " + Sorted(dealt));
            match.SendChoices(run.Last<EntityChoices>(17).Id, new List<int>());
            Check(match.DebugScenarioApplied != null && match.DebugScenarioApplied.Contains("npcDeck=10 cards"),
                "npcDeck is reported as applied: " + match.DebugScenarioApplied);

            var histories = run.HistorySnapshots().ToList();
            var create = histories.SelectMany(h => h.List).Select(h => h.CreateGame).First(c => c != null);
            var aiPlayer = create.Players.Single(p => p.Id == npc.PlayerId);
            var heroTag = aiPlayer.Entity.Tags.Where(tag => tag.Name == (int)GameTag.HERO_ENTITY).ToList();
            if (mission)
            {
                Check(aiPlayer.GameAccountId.Hi == 0 && aiPlayer.GameAccountId.Lo == 0, "a mission's AI player has an empty game account");
                Check(heroTag.Count == 1 && histories.SelectMany(h => h.List).Any(h => h.HasFullEntity
                    && h.FullEntity.Entity == heroTag[0].Value && h.FullEntity.Name == "LOOTA_BOSS_18h"),
                    "a mission's CreateGame names the boss as the AI player's HERO_ENTITY");
            }
            else Check(aiPlayer.GameAccountId.Lo != 0, "contrast: without a mission the NPC keeps its own game account");
        }
    }

    private static void RejectsScenario(string text, string reason, Func<string, bool> known = null)
    {
        try { DebugScenario.Parse(text, known); }
        catch (ArgumentException) { return; }
        throw new Exception("scenario accepted but must be rejected: " + reason);
    }

    private static void DebugScenarioParsing()
    {
        var scenario = DebugScenario.Parse("# comment\r\nnpcDeckTop=EDR_260t, EDR_260t\r\nhumanDeckTop=CS2_182\nnpcMana=10\nhumanMana=3\nnpcHand=CS2_182\n");
        Check(scenario.NpcDeckTop.SequenceEqual(new[] { "EDR_260t", "EDR_260t" }) && scenario.HumanDeckTop.SequenceEqual(new[] { "CS2_182" })
            && scenario.NpcMana == 10 && scenario.HumanMana == 3 && scenario.NpcHand.Count == 1 && scenario.HumanHand.Count == 0,
            "scenario fields parse");
        foreach (string key in new[] { "humanStartOfGame", "npcStartOfGame" })
        {
            string text = key + "=JAIL_509,JAIL_509,JAIL_509";
            var start = DebugScenario.Parse(text);
            Check((key == "humanStartOfGame" ? start.HumanStartOfGame : start.NpcStartOfGame).Count == 3
                && start.Canonical() == text && DebugScenario.Parse(start.Canonical()).Canonical() == text,
                key + " accepts three sources and round-trips");
            RejectsScenario(key + "=JAIL_509\n" + key + "=JAIL_509", "duplicate Start of Game key");
            RejectsScenario(key + "=NOPE_000", "unknown Start of Game card");
            RejectsScenario(key + "=JAIL_509", "no native client definition", _ => false);
            RejectsScenario(key + "=" + string.Join(",", Enumerable.Repeat("JAIL_509", 4)), "Start of Game limit");
            try { DebugScenario.Parse(key + "=CS2_182"); throw new Exception("non-Start of Game card accepted"); }
            catch (ArgumentException error) {
                Check(error.Message.Contains(key) && error.Message.Contains("CS2_182") && error.Message.Contains("no Start of Game effect"),
                    "Start of Game rejection names the key, card and missing effect");
            }
        }
        foreach (string mode in new[] { "human", "npc", "human-godfrey", "npc-godfrey" })
        {
            var burn = DebugScenario.Parse("overdraw=" + mode);
            Check(burn.Overdraw == mode && burn.Canonical() == "overdraw=" + mode, "overdraw scenario roundtrip");
            var (match, _) = AnimationMatch();
            burn.Apply(match.Game);
            var player = mode.StartsWith("npc") ? match.Game.Player2 : match.Game.Player1;
            Check(player.HandZone.Count == 10 && (player.AppliedEnchantments?.Any(e => e.Card.Id == "JAIL_509e") == true) == mode.EndsWith("godfrey"),
                "overdraw scenario fills selected hand and optionally enables actual retention effect");
        }
        var opening = DebugScenario.Parse("humanOpeningHand=CATA_489,CS2_182\nnpcOpeningHand=CATA_134");
        Check(DebugScenario.Parse(opening.Canonical()).HumanOpeningHand.SequenceEqual(new[] { "CATA_489", "CS2_182" }), "opening override roundtrip");
        RejectsScenario("humanOpeningHand=" + string.Join(",", Enumerable.Repeat("CS2_182", 5)), "opening maximum");
        RejectsScenario("npcOpeningHand=NOPE_000", "opening card identity");
        var pet = DebugScenario.Parse("npcPet=PET_4_3");
        Check(pet.NpcPet == "PET_4_3" && pet.Canonical() == "npcPet=PET_4_3" && DebugScenario.Parse("npcMana=3").NpcPet == null, "npcPet scenario roundtrip");
        RejectsScenario("npcPet=CS2_182", "npcPet must be a pet card");
        RejectsScenario("npcPet=PET_4_3,PET_4_1", "npcPet takes one pet");
        RejectsScenario("humanOpeningHand=GAME_005", "opening override cannot forge Coin");
        var tooMany = new NativeMatch((_, __) => { }, "mage", "priest", 183) {
            StartingPlayer = 1, DebugScenario = DebugScenario.Parse("humanOpeningHand=CATA_489,CATA_489,CATA_489,CATA_489")
        };
        tooMany.Start();
        Check(tooMany.DebugScenario == null && !tooMany.Game.Player1.HandZone.Any(c => c.Card.Id == "CATA_489"),
            "opening override with too few slots is rejected before any transform");
        tooMany.StopNpc();
        RejectsScenario("overdraw=both", "unsupported overdraw mode");
        string canonical = scenario.Canonical();
        Check(DebugScenario.Parse(canonical).Canonical() == canonical && !canonical.Contains("\r"), "canonical text round-trips");
        // Every card the task names exists in the card db (they are the scenarios the coordinator stages).
        Check(DebugScenario.Parse("humanDeckTop=FIR_959,JAIL_500,EDR_031\nnpcDeckTop=EDR_260t").HumanDeckTop.Count == 3,
            "Fyrakk / Slice and Dice / Ohn'ahra ids are valid");
        RejectsScenario("", "empty");
        RejectsScenario("# only a comment", "comment only");
        RejectsScenario("npcDeckTop", "no equals");
        RejectsScenario("npcDeckTop=", "no value");
        RejectsScenario("npcDecktop=EDR_260t", "unknown key");
        RejectsScenario("npcDeckTop=EDR_260t\nnpcDeckTop=EDR_260t", "duplicate key");
        RejectsScenario("npcBoard=CS2_029", "spell cannot be staged on board");
        RejectsScenario("npcBoard=" + string.Join(",", Enumerable.Repeat("EDR_260", 8)), "board limit");
        Check(DebugScenario.Parse("npcBoard=EDR_260\nhumanBoard=CS2_182").Canonical().Contains("npcBoard=EDR_260"), "board scenario round trip");
        // npcBoardStats / humanBoardStats: ATTACK,HEALTH for every minion the board key summons (capture-only).
        var stats = DebugScenario.Parse("humanBoard=DINO_401,EDR_031\nhumanBoardStats=999, 999\nnpcBoard=EDR_260\nnpcBoardStats=0,1");
        Check(stats.HumanBoardStats.Attack == 999 && stats.HumanBoardStats.Health == 999 && stats.NpcBoardStats.Attack == 0
            && stats.NpcBoardStats.Health == 1, "board stats parse (0 attack, 1 health, spaces trimmed)");
        string statsText = stats.Canonical();
        Check(statsText == "npcBoard=EDR_260\nhumanBoard=DINO_401,EDR_031\nnpcBoardStats=0,1\nhumanBoardStats=999,999"
            && DebugScenario.Parse(statsText).Canonical() == statsText, "board stats canonical text round-trips: " + statsText);
        Check(DebugScenario.Parse("humanBoard=CS2_182\nhumanBoardStats=999,999").NpcBoardStats == null, "stats are per side");
        foreach (string bad in new[] { "999", "999,999,1", "1000,5", "5,1000", "5,0", "-1,5", "5,-1", "a,5", "5,", ",5", "5.5,5", "999/999", "+5,5", "5;5", "1e3,5", "0999,5", "5,0999" })
            RejectsScenario("humanBoard=CS2_182\nhumanBoardStats=" + bad, "board stats '" + bad + "'");
        RejectsScenario("humanBoardStats=999,999", "stats without their board key");
        RejectsScenario("humanBoard=CS2_182\nnpcBoardStats=9,9", "stats for the other side's missing board");
        RejectsScenario("humanBoard=CS2_182\nhumanBoardStats=9,9\nhumanBoardStats=9,9", "duplicate stats key");
        try { DebugScenario.Parse("humanBoard=CS2_182\nhumanBoardStats=5,1000"); throw new Exception("health 1000 accepted"); }
        catch (ArgumentException error) { Check(error.Message.Contains("humanBoardStats") && error.Message.Contains("health") && error.Message.Contains("1000"), "stats error names key, field and value: " + error.Message); }
        try { DebugScenario.Parse("humanBoardStats=9,9"); throw new Exception("stats without board accepted"); }
        catch (ArgumentException error) { Check(error.Message.Contains("needs humanBoard"), "stats error names the missing board key: " + error.Message); }
        // npcSummonStats: CARDID,ATK,HEALTH up to 9999 (the board-stats keys stay at 999), final-stage egg tokens stage on npcBoard.
        var rule = DebugScenario.Parse("npcBoard=DINO_410t5,DINO_410t5\nnpcSummonStats=DINO_410t, 9999, 9999");
        Check(rule.NpcSummonStats.CardId == "DINO_410t" && rule.NpcSummonStats.Attack == 9999 && rule.NpcSummonStats.Health == 9999
            && rule.NpcBoard.SequenceEqual(new[] { "DINO_410t5", "DINO_410t5" }), "summon stats and a final-stage egg token parse");
        string ruleText = rule.Canonical();
        Check(ruleText == "npcBoard=DINO_410t5,DINO_410t5\nnpcSummonStats=DINO_410t,9999,9999" && DebugScenario.Parse(ruleText).Canonical() == ruleText,
            "summon stats canonical text round-trips: " + ruleText);
        Check(DebugScenario.Parse("npcSummonStats=DINO_410t,0,1").NpcSummonStats.Attack == 0, "summon stats alone, 0 attack");
        foreach (string bad in new[] { "DINO_410t", "DINO_410t,9999", "DINO_410t,9999,9999,1", "DINO_410t,10000,5", "DINO_410t,5,10000", "DINO_410t,5,0",
            "DINO_410t,05000,5", "DINO_410t,-1,5", "DINO_410t,a,5", "DINO_410t,5.5,5", "DINO_410t;x,5,5", "NOPE_000,5,5", "CS2_029,5,5", "HERO_08,5,5", ",5,5", "DINO_410t/9,5,5" })
            RejectsScenario("npcSummonStats=" + bad, "summon stats '" + bad + "'");
        RejectsScenario("npcSummonStats=DINO_410t,5,5\nnpcSummonStats=DINO_410t,5,5", "duplicate summon stats");
        RejectsScenario("npcSummonStats=DINO_410t,5,5", "client has no definition", id => false);
        RejectsScenario("humanBoard=CS2_182\nhumanBoardStats=1000,5", "board stats keep their 999 limit");
        // humanHandMods: CARDID,COST,ATK,HEALTH,PREMIUM groups for cards humanHand places.
        const string hand = "humanHand=CORE_CS2_189,CORE_EX1_383,CORE_CS2_023,CORE_CS2_029\n";
        const string mods = "humanHandMods=CORE_CS2_189,99,0,1,golden,CORE_EX1_383,0,1,1,signature,CORE_CS2_023,42,-,-,golden,CORE_CS2_029,0,-,-,golden";
        var gag = DebugScenario.Parse(hand + mods);
        Check(gag.HumanHandMods.Count == 4 && gag.HumanHandMods[0].Cost == 99 && gag.HumanHandMods[0].Attack == 0 && gag.HumanHandMods[0].Health == 1
            && gag.HumanHandMods[0].Premium == 1 && gag.HumanHandMods[1].Premium == 3 && gag.HumanHandMods[2].Attack == null
            && gag.HumanHandMods[2].Cost == 42 && gag.HumanHandMods[3].Cost == 0, "hand mods parse (0 cost, 0 attack, - for unchanged)");
        string gagText = gag.Canonical();
        Check(gagText == hand + mods && DebugScenario.Parse(gagText).Canonical() == gagText, "hand mods canonical text round-trips: " + gagText);
        Check(DebugScenario.Parse("humanHand=CORE_CS2_189\nhumanHandMods=CORE_CS2_189,-,9999,9999,diamond").HumanHandMods[0].Premium == 2, "diamond, 9999 stats");
        foreach (string bad in new[] { "CORE_CS2_189,99,0,1", "CORE_CS2_189,99,0,1,golden,CORE_EX1_383", "CORE_CS2_189,100,0,1,golden", "CORE_CS2_189,-1,0,1,golden",
            "CORE_CS2_189,99,10000,1,golden", "CORE_CS2_189,99,0,0,golden", "CORE_CS2_189,99,0,10000,golden", "CORE_CS2_189,99,0,1,platinum", "CORE_CS2_189,99,0,1,Golden",
            "CORE_CS2_189,99,0,1,", "CORE_CS2_189,-,-,-,-", "CORE_CS2_189,ab,0,1,golden", "CORE_CS2_189,099999,0,1,golden", "CORE_CS2_029,0,1,1,golden",
            "CORE_CS2_189,99,0,1,golden,CORE_CS2_189,5,0,1,golden", "CORE_EX1_383,1,-,-,-", "NOPE_000,1,-,-,-" })
            RejectsScenario("humanHand=CORE_CS2_189,CORE_CS2_029\nhumanHandMods=" + bad, "hand mods '" + bad + "'");
        RejectsScenario("humanHandMods=CORE_CS2_189,99,0,1,golden", "hand mods without humanHand");
        RejectsScenario("humanHand=CORE_CS2_189\nhumanHandMods=CORE_CS2_189,99,0,1,golden", "client has no definition", id => id != "CORE_CS2_189");
        // humanHandHealth: cards humanHand places cost Health this turn (a Herald Soldier's gift, #80).
        const string paid = "humanHand=TIME_034\nhumanHandHealth=TIME_034\nhumanSeat=first";
        var health = DebugScenario.Parse(paid);
        Check(health.HumanHandHealth.SequenceEqual(new[] { "TIME_034" }) && health.Canonical() == paid
            && DebugScenario.Parse(health.Canonical()).Canonical() == paid, "hand Health cost parses and round-trips: " + health.Canonical());
        RejectsScenario("humanHand=TIME_034\nhumanHandHealth=TIME_034", "hand Health cost without humanSeat=first");
        RejectsScenario("humanHand=TIME_034\nhumanHandHealth=TIME_034\nhumanSeat=second", "hand Health cost on the second seat");
        RejectsScenario("humanHandHealth=TIME_034\nhumanSeat=first", "hand Health cost without humanHand");
        RejectsScenario("humanHand=TIME_034,TIME_034\nhumanHandHealth=TIME_034,TIME_034\nhumanSeat=first", "hand Health cost listed twice");
        const string wing = "humanHand=TIME_034\nhumanHandHealthWing=TIME_034\nhumanSeat=first";
        var wingHealth = DebugScenario.Parse(wing);
        Check(wingHealth.HumanHandHealthWing.SequenceEqual(new[] { "TIME_034" }) && wingHealth.HumanHandHealth.Count == 0
            && wingHealth.Canonical() == wing, "Wing Health cost parses and round-trips: " + wingHealth.Canonical());
        RejectsScenario("humanHand=TIME_034\nhumanHandHealthWing=TIME_034", "Wing Health cost without humanSeat=first");
        RejectsScenario("humanHand=TIME_034\nhumanHandHealth=TIME_034\nhumanHandHealthWing=TIME_034\nhumanSeat=first", "one card under both Health keys");
        // humanHandClear / humanManaRaw / npcManaRaw.
        var raw = DebugScenario.Parse("humanSeat=first\nhumanHandClear=1\nhumanManaRaw=32, 333\nnpcManaRaw=6,777");
        Check(raw.HumanHandClear && raw.HumanManaRaw.Current == 32 && raw.HumanManaRaw.Max == 333 && raw.NpcManaRaw.Max == 777, "raw mana and clear parse");
        string rawText = raw.Canonical();
        Check(rawText == "humanHandClear=1\nhumanManaRaw=32,333\nnpcManaRaw=6,777\nhumanSeat=first" && DebugScenario.Parse(rawText).Canonical() == rawText,
            "raw mana canonical text round-trips: " + rawText);
        Check(!DebugScenario.Parse("humanMana=3").HumanHandClear, "humanHandClear defaults off");
        foreach (string bad in new[] { "humanManaRaw=32", "humanManaRaw=32,333,1", "humanManaRaw=334,333", "humanManaRaw=1,1000", "humanManaRaw=1000,1000", "humanManaRaw=-1,5",
            "humanManaRaw=a,5", "humanManaRaw=0033,333", "humanManaRaw=5.5,9", "humanManaRaw=5/9" })
            RejectsScenario("humanSeat=first\n" + bad, "raw mana '" + bad + "'");
        RejectsScenario("humanManaRaw=32,333", "raw mana without humanSeat");
        RejectsScenario("humanSeat=second\nhumanManaRaw=32,333", "raw mana with the human second");
        RejectsScenario("humanSeat=first\nhumanManaRaw=32,333\nhumanMana=5", "raw mana beside humanMana");
        RejectsScenario("humanSeat=first\nnpcManaRaw=6,777\nnpcMana=5", "raw mana beside npcMana");
        RejectsScenario("humanHandClear=2", "clear takes 0 or 1");
        RejectsScenario("humanSeat=first\nnpcManaRaw=11,777", "NPC raw mana above 10 current sends a negative RESOURCES_USED at its refill");
        Check(DebugScenario.Parse("humanSeat=first\nnpcManaRaw=10,777").NpcManaRaw.Current == 10, "NPC raw mana current 10 is fine");
        RejectsScenario("humanHandClear=1\nhumanOpeningHand=CATA_489", "clear wipes the opening-hand override");
        Check(DebugScenario.Parse("humanHandClear=0\nhumanOpeningHand=CATA_489").HumanOpeningHand.Count == 1, "opening hand without clear is fine");
        RejectsScenario("npcDeckTop=NOPE_000", "unknown card id");
        RejectsScenario("npcDeckTop=EDR_260t,", "empty id");
        RejectsScenario("npcDeckTop=EDR_260t;rm", "bad id characters");
        RejectsScenario("npcDeckTop=HERO_08", "hero card is not playable");
        RejectsScenario("npcDeckTop=EDR_260t\nnpcMana=0", "mana 0");
        RejectsScenario("npcMana=11", "mana 11");
        RejectsScenario("humanMana=ten", "mana text");
        RejectsScenario("npcDeckTop=" + string.Join(",", Enumerable.Repeat("EDR_260t", DebugScenario.MaxDeckTop + 1)), "too many deck cards");
        RejectsScenario("npcHand=" + string.Join(",", Enumerable.Repeat("CS2_182", DebugScenario.MaxHand + 1)), "too many hand cards");
        RejectsScenario("npcDeckTop=EDR_260t", "client has no definition", id => false);
        RejectsScenario("runId=not a run id\nnpcMana=5", "bad run id");
        RejectsScenario("runId=0b5e3a7e-2f64-4a43-8c3f-4f8b8d2f9a10", "run id only");
        var bound = DebugScenario.Parse("runId=0b5e3a7e-2f64-4a43-8c3f-4f8b8d2f9a10\nnpcMana=5");
        Check(bound.BoundRunId == "0b5e3a7e-2f64-4a43-8c3f-4f8b8d2f9a10" && bound.Canonical() == "npcMana=5",
            "runId binds the file to a launch and stays out of the recorded canonical text");
    }

    // npcPlayNext: the NPC plays the listed cards first, through its normal play path, then the AI carries on; an impossible card warns.
    private static void DebugScenarioNpcPlayNext()
    {
        var parsed = DebugScenario.Parse("npcHand=CS2_182,CS2_189\nnpcPlayNext=CS2_182, CS2_189@self");
        Check(parsed.NpcPlayNext.Select(p => p.ToString()).SequenceEqual(new[] { "CS2_182", "CS2_189@self" })
            && parsed.Canonical() == "npcHand=CS2_182,CS2_189\nnpcPlayNext=CS2_182,CS2_189@self", "npcPlayNext parses and round-trips");
        RejectsScenario("npcPlayNext=CS2_189@moon", "unknown target");
        RejectsScenario("npcPlayNext=NOPE_000", "unknown card");
        RejectsScenario("npcPlayNext=CS2_182", "no client definition", id => false);
        RejectsScenario("npcPlayNext=" + string.Join(",", Enumerable.Repeat("CS2_182", DebugScenario.MaxHand + 1)), "too many plays");
        RejectsScenario("npcPlayNext=HERO_08", "hero portrait is not playable");

        foreach (bool profile in new[] { false, true })
        {
            string path = profile ? "profile path" : "plain path";
            NativeMatch Stage(string scenarioText, out List<string> logs, out Capture run, IMatchRecorder recorder = null)
            {
                run = new Capture();
                var log = logs = new List<string>();
                var match = profile
                    ? new NativeMatch(run.Send, "mage", "showcase-demon-hunter-outcast", 7) { DebugScenario = DebugScenario.Parse(scenarioText), DebugScenarioLog = log.Add, BotTrace = _ => { }, SynchronousNpc = true }
                    : new NativeMatch(run.Send, "mage", "warrior", 4242) { DebugScenario = DebugScenario.Parse(scenarioText), DebugScenarioLog = log.Add };
                if (recorder != null) match.Recorder = recorder;
                match.Start();
                match.SendChoices(run.Last<EntityChoices>(17).Id, new List<int>());
                return match;
            }
            List<string> Played(List<string> logs) => logs.Where(l => l.Contains("npcPlayNext played")).ToList();

            // Both plays, in order, through the NPC's own path; Archer@self hurts its own hero.
            var journal = new DecisionKinds();
            var match = Stage("npcMana=10\nhumanMana=10\nnpcHand=CS2_182,CS2_189\nnpcPlayNext=CS2_182,CS2_189@self", out var logs, out var run, journal);
            var game = match.Game;
            SendEndTurn(match, run);
            Check(game.Turn >= 3 && game.State != State.COMPLETE, path + ": the NPC turn ran");
            var plays = Played(logs);
            Check(plays.Count == 2 && plays[0].EndsWith("CS2_182") && plays[1].EndsWith("CS2_189@self"), path + ": both scripted plays ran in order: " + string.Join(" | ", logs));
            Check(!logs.Any(l => l.Contains("warning")), path + ": no warning when both plays are legal");
            Check(game.Player2.Hero.Damage == 1, path + ": Elven Archer hit its own hero (target self)");
            Check(game.Player2.BoardZone.Any(m => m.Card.Id == "CS2_182"), path + ": Chillwind Yeti was played to the NPC's board");
            Check(journal.Kinds.Count(k => k == "npc-play-next-scenario") == 2, path + ": each scripted play wrote its decision row: " + string.Join(",", journal.Kinds));
            run.SerializeAll();

            // npcSkin swaps the NPC's class (the way to get a Druid NPC); the scripted play still goes through.
            match = Stage("npcSkin=HERO_06\nnpcMana=10\nhumanMana=10\nnpcHand=EDR_519\nnpcPlayNext=EDR_519", out logs, out run);
            game = match.Game;
            Check(game.Player2.Hero.Card.Id == "HERO_06" && game.Player2.HeroClass == CardClass.DRUID, path + ": npcSkin=HERO_06 makes the NPC a Druid");
            SendEndTurn(match, run);
            Check(Played(logs).Count == 1 && game.State != State.COMPLETE, path + ": the Druid NPC played the scripted Wisprider: " + string.Join(" | ", logs));

            // Targets: hero, enemy (human's first legal minion), friend (NPC's first legal minion), and the default (human hero first).
            foreach (string target in new[] { "hero", "enemy", "friend", null })
            {
                match = Stage("npcMana=10\nhumanMana=10\n" + (target == "friend" ? "npcBoard" : "humanBoard") + "=CS2_182\nnpcHand=CS2_189\nnpcPlayNext=CS2_189" + (target == null ? "" : "@" + target), out logs, out run);
                game = match.Game;
                SendEndTurn(match, run);
                string name = path + " target " + (target ?? "default");
                Check(Played(logs).Count == 1 && !logs.Any(l => l.Contains("warning")), name + ": played once: " + string.Join(" | ", logs));
                // The catalog AI keeps playing after the scripted step and may finish the Yeti off or hit faces itself, so on that path
                // the check is "no undamaged Yeti left" / "the hero took damage"; the plain bot's turn is not that aggressive, so it is exact.
                if (target == "enemy") Check(!game.Player1.BoardZone.Any(m => m.Card.Id == "CS2_182" && m.Damage == 0) && (profile || game.Player1.BoardZone.Count == 1), name + ": the human's Yeti was hit");
                else if (target == "friend") Check(!game.Player2.BoardZone.Any(m => m.Card.Id == "CS2_182" && m.Damage == 0), name + ": the NPC's own Yeti was hit; npc board " + string.Join(",", game.Player2.BoardZone.Select(m => m.Card.Id + ":" + m.Damage)) + " | " + string.Join(" | ", logs));
                else Check(game.Player1.Hero.Damage >= 1 && (profile || game.Player1.BoardZone.All(m => m.Damage == 0)), name + ": the human hero was hit, not the minion beside it");
            }

            // Mana: the second Yeti cannot be paid on turn 1 (5 crystals, 4+4), stays queued with ONE warning, and is played on the next NPC turn.
            match = Stage("npcMana=5\nhumanMana=10\nnpcHand=CS2_182,CS2_182\nnpcPlayNext=CS2_182,CS2_182", out logs, out run);
            game = match.Game;
            SendEndTurn(match, run);
            Check(Played(logs).Count == 1 && logs.Count(l => l.Contains("warning")) == 1 && logs.Any(l => l.Contains("stays queued")), path + ": unaffordable step warns once and stays queued: " + string.Join(" | ", logs));
            SendEndTurn(match, run);
            Check(Played(logs).Count == 2 && game.Player2.BoardZone.Count(m => m.Card.Id == "CS2_182") == 2, path + ": the queued step was played on the next NPC turn: " + string.Join(" | ", logs));

            // A card that is not in hand blocks the head and warns (once per turn); nothing is played by the key.
            match = Stage("npcMana=3\nhumanMana=10\nnpcHand=CS2_182\nnpcPlayNext=CS2_189,CS2_182", out logs, out run);
            SendEndTurn(match, run);
            Check(Played(logs).Count == 0 && logs.Count(l => l.Contains("warning")) == 1 && logs.Any(l => l.Contains("not in the NPC's hand")), path + ": missing card warns with its own reason: " + string.Join(" | ", logs));

            // A Discover as step 1: step 2 waits for the choice (a pending choice consumes nothing), then plays.
            match = Stage("npcMana=10\nhumanMana=10\nnpcHand=DS1_184,CS2_182\nnpcPlayNext=DS1_184,CS2_182", out logs, out run);
            game = match.Game;
            SendEndTurn(match, run);
            plays = Played(logs);
            Check(plays.Count == 2 && plays[0].EndsWith("DS1_184") && plays[1].EndsWith("CS2_182") && game.Player2.Choice == null
                && game.Player2.BoardZone.Any(m => m.Card.Id == "CS2_182"), path + ": the step after a Discover played once the choice was resolved: " + string.Join(" | ", logs));

            // Key absent: nothing is offered and nothing is logged.
            match = Stage("npcMana=10\nhumanMana=10\nnpcHand=CS2_182", out logs, out run);
            Check(match.DebugScenario.NextNpcPlay(match.Game, match.Game.Player2.Options(), logs.Add) == null && !logs.Any(l => l.Contains("npcPlayNext")),
                path + ": no npcPlayNext key, no scripted decision");
            SendEndTurn(match, run);
            Check(!logs.Any(l => l.Contains("npcPlayNext")), path + ": no npcPlayNext lines without the key");
        }
    }

    private sealed class DecisionKinds : IMatchRecorder
    {
        internal readonly List<string> Kinds = new List<string>();
        internal readonly List<(int Index, int Seed, string Action)> Decisions = new();
        public bool Enabled => true;
        public void OnMulligan(int playerId, IReadOnlyList<int> kept) { }
        public void OnDecision(GoldenContext context, GoldenDecision trace, string lethal, bool reuse, int nodes, double ms, double slice)
        {
            Kinds.Add(trace.DriverKind);
            Decisions.Add((context.DecisionIndex, context.ArtificialSeed, trace.Action.ToString()));
        }
        public void OnHumanAction(int turn, string action, int index, IReadOnlyList<int> choices, bool conceded) { }
        public void OnEmote(int playerId, string emote, int eventIndex) { }
        public void OnConcession(int playerId, int turn) { }
        public void OnResult(string result, int turns) { }
        public void OnPostAction(long sequence, string hash) { }
    }

    private const string RunA = "0b5e3a7e-2f64-4a43-8c3f-4f8b8d2f9a10", RunB = "1c6f4b8f-3a75-4b54-9d40-5a9c9e3ab021";

    private static void DebugScenarioStartOfGame()
    {
        foreach (bool npc in new[] { false, true })
        {
            string key = npc ? "npcStartOfGame" : "humanStartOfGame";
            string text = key + "=JAIL_509\nhumanDeckTop=CS2_182,CS2_187\nnpcDeckTop=CS2_182,CS2_187";
            NativeMatch Start(out Capture capture)
            {
                capture = new Capture();
                var match = new NativeMatch(capture.Send, "mage", "warrior", 4242) {
                    StartingPlayer = 1, DebugScenario = DebugScenario.Parse(text)
                };
                match.Start();
                Check(match.Game.Player1.Hero[(GameTag)4717] == 0 && match.Game.Player2.Hero[(GameTag)4717] == 0,
                    key + " waits for mulligans");
                match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());
                return match;
            }
            var match = Start(out var run);
            var owner = npc ? match.Game.Player2 : match.Game.Player1;
            var source = owner.DeckZone.Single(c => c.Card.Id == "JAIL_509");
            Check(match.DebugScenarioApplied.Contains(key + "=JAIL_509 (fires)"), key + " logs eligibility");
            Check(owner.Hero[(GameTag)4717] == 1 && owner.AppliedEnchantments.Any(e => e.Card.Id == "JAIL_509e"),
                key + " resolves Godfrey's real hero tag and player effect");
            Check(owner.Opponent.Hero[(GameTag)4717] == 0, key + " affects only its owner");
            Check(source.Zone == owner.DeckZone && owner.DeckZone[0] == source,
                key + " source stays at deck bottom");
            Check(match.Game.PowerHistory.Full.OfType<SabberStoneCore.Kettle.PowerHistoryBlockStart>()
                .Any(b => b.BlockType == BlockType.TRIGGER && b.Source == source.Id),
                key + " resolves in a TRIGGER sourced by the staged entity");
            Check(match.Game.Player1.HandZone.Last().Card.Id == "CS2_182"
                && match.Game.Player1.DeckZone.TopCard.Card.Id == "CS2_187", "humanDeckTop draw order stays intact");
            var twin = Start(out var twinRun);
            Check(EngineIdentity(match.Game) == EngineIdentity(twin.Game), key + " stages deterministically from serialized text");
            if (npc)
            {
                var history = SogHistory(run);
                int reveal = history.FindIndex(x => x.HasShowEntity && x.ShowEntity.Entity == source.Id);
                Check(reveal >= 0 && history.Take(reveal).Any(x => x.HasFullEntity && x.FullEntity.Entity == source.Id),
                    "staged NPC source is created before its reveal");
                Check(history.Take(reveal).Where(x => SnapshotEntity(x) == source.Id)
                    .All(x => string.IsNullOrEmpty(SnapshotName(x))), "staged NPC identity stays hidden before reveal");
                SogAssertPresentation(match, run, new[] { source.Id });
                var firstDraw = owner.DeckZone.TopCard;
                Check(firstDraw.Card.Id == "CS2_182", "NPC first draw remains its staged deck top");
                SendEndTurn(match, run);
                Check(firstDraw.Zone != owner.DeckZone && source.Zone == owner.DeckZone,
                    "NPC drew its deck top and left Godfrey in deck");
            }
            run.SerializeAll(); twinRun.SerializeAll();
        }

        var baselineRun = new Capture();
        var baseline = new NativeMatch(baselineRun.Send, "mage", "warrior", 4242) { StartingPlayer = 1 };
        baseline.Start();
        baseline.SendChoices(baselineRun.Last<EntityChoices>(17).Id, new List<int>());
        Check(baseline.Game.Player1.Hero[(GameTag)4717] == 0 && baseline.Game.Player2.Hero[(GameTag)4717] == 0,
            "match without Start of Game keys has no Godfrey tag");

        var pendingRun = new Capture();
        var pending = new NativeMatch(pendingRun.Send, "mage", "warrior", 4242) { StartingPlayer = 1 };
        pending.Start();
        var player = pending.Game.Player1;
        var handSource = SabberStoneCore.Model.Entities.Entity.FromCard(player, Cards.FromId("JAIL_509"), zone: player.HandZone);
        try { SabberStoneCore.Actions.StartOfGameRules.Stage(handSource); throw new Exception("hand source accepted"); }
        catch (ArgumentException) { }
        var ordinary = SabberStoneCore.Model.Entities.Entity.FromCard(player, Cards.FromId("CS2_029"), zone: player.DeckZone);
        try { SabberStoneCore.Actions.StartOfGameRules.Stage(ordinary); throw new Exception("non-Start of Game source accepted"); }
        catch (ArgumentException) { }
        player.DeckZone.Add(player.HandZone.Remove(handSource), 0);
        Check(SabberStoneCore.Actions.StartOfGameRules.Stage(handSource)
            && SabberStoneCore.Actions.StartOfGameRules.Stage(handSource), "staging preserves an already eligible source");
        handSource[SabberStoneCore.Actions.StartOfGameRules.Pending] = -1;
        Check(!SabberStoneCore.Actions.StartOfGameRules.Stage(handSource), "staging does not rearm a resolved source");
        var ineligible = DebugScenario.Parse("humanStartOfGame=EDR_845");
        Check(ineligible.Apply(pending.Game).Contains("humanStartOfGame=EDR_845 (not eligible)"), "ineligible source is logged");
        var hamuul = player.DeckZone.Single(c => c.Card.Id == "EDR_845");
        Check(hamuul.NativeTags[SabberStoneCore.Actions.StartOfGameRules.Pending] == -1, "non-Nature spell disqualifies staged Hamuul");
        foreach (var spell in player.DeckZone.Where(c => c.Card.Type == CardType.SPELL).ToArray())
            player.SetasideZone.Add(player.DeckZone.Remove(spell));
        Check(!SabberStoneCore.Actions.StartOfGameRules.Stage(hamuul), "staging preserves captured ineligibility after deck changes");

        while (player.DeckZone.FreeSpace > 1)
            SabberStoneCore.Model.Entities.Entity.FromCard(player, Cards.FromId("CS2_182"), zone: player.DeckZone);
        var full = DebugScenario.Parse("humanDeckTop=CS2_182\nhumanStartOfGame=JAIL_509");
        int entities = pending.Game.IdEntityDic.Count;
        Check(full.Validate(pending.Game)?.Contains("Human deck") == true, "deck capacity includes both keys");
        try { full.Apply(pending.Game); throw new Exception("overfull deck accepted"); }
        catch (InvalidOperationException) { }
        Check(pending.Game.IdEntityDic.Count == entities, "capacity failure creates no entities");
        Console.WriteLine("PASS debug scenario Start of Game: both seats, real effects and TRIGGER, bottom order, eligibility, deterministic replay, baseline");
    }

    private static void DebugScenarioMatch()
    {
        const int seed = 4242;
        var scenario = DebugScenario.Parse("runId=" + RunA + "\nnpcDeckTop=EDR_260t,EDR_260t\nhumanDeckTop=CS2_182,CS2_187\nnpcHand=CS2_182\nnpcMana=10\nhumanMana=3");
        var normalRun = new Capture();
        var normal = new NativeMatch(normalRun.Send, "mage", "warrior", seed);
        normal.Start();
        var run = new Capture();
        var logs = new List<string>();
        var match = new NativeMatch(run.Send, "mage", "warrior", seed) { DebugScenario = scenario, DebugScenarioLog = logs.Add };
        match.Start();
        var game = match.Game;
        Check(match.DebugScenarioApplied == null && game.Player2.DeckZone.All(card => card.Card.Id != "EDR_260t"),
            "nothing is applied before the mulligans finish");
        int npcDeckBefore = game.Player2.DeckZone.Count, humanDeckBefore = game.Player1.DeckZone.Count;
        // Replace the whole hand: the mulligan draws from the deck top, which must still be the match's own cards.
        match.SendChoices(run.Last<EntityChoices>(17).Id, new List<int>());
        normal.SendChoices(normalRun.Last<EntityChoices>(17).Id, new List<int>());
        Check(match.DebugScenarioApplied != null && !match.DebugScenarioApplied.StartsWith("FAILED")
            && logs.Count == 1 && logs[0].StartsWith("DEBUG_SCENARIO applied ") && logs[0].Contains("npcDeckTop=EDR_260t,EDR_260t"),
            "applied once and logged: " + match.DebugScenarioApplied);
        Check(DebugScenario.LastOutcome.Status == "applied" && DebugScenario.LastOutcome.RunId == RunA
            && DebugScenario.LastOutcome.Detail == match.DebugScenarioApplied, "applied outcome matches the actual engine result");
        Check(game.Player1.HandZone.Select(card => card.Card.Id).Take(3).SequenceEqual(normal.Game.Player1.HandZone.Select(card => card.Card.Id).Take(3)),
            "the opening hand and mulligan are the match's normal ones");

        // Human turn 1: first listed card drawn, 3 crystals available.
        Check(game.Turn == 1 && game.Player1.BaseMana == 3 && game.Player1.RemainingMana == 3, "humanMana applied to the first turn");
        bool Created(int id) => !normal.Game.IdEntityDic.ContainsKey(id);
        Check(game.Player1.HandZone.Any(card => card.Card.Id == "CS2_182" && Created(card.Id))
            && game.Player1.DeckZone.TopCard.Card.Id == "CS2_187" && Created(game.Player1.DeckZone.TopCard.Id),
            "human's first draw is the first listed card; the second is next");
        Check(game.Player1.DeckZone.Count == humanDeckBefore + 2 - 1, "human deck holds the two new cards minus the turn-1 draw");
        var npcTop = game.Player2.DeckZone.Reverse().Take(2).ToArray();
        Check(npcTop.All(card => card.Card.Id == "EDR_260t" && Created(card.Id)) && game.Player2.DeckZone.Count == npcDeckBefore + 2,
            "the NPC's next two draws are the two new Illusions");
        Check(game.Player2.BaseMana == 9, "NPC mana is staged one below so its first turn begins at 10");
        var npcHandCard = game.Player2.HandZone.Single(card => card.Card.Id == "CS2_182" && Created(card.Id));

        // Transport: the NPC's new deck and hand entities exist for the client but their identity is hidden.
        var created = new HashSet<int>(npcTop.Select(card => card.Id)) { npcHandCard.Id };
        var history = NativeHistory(run);
        foreach (int id in created)
        {
            var entries = history.Where(entry => SnapshotEntity(entry) == id).ToList();
            Check(entries.Any(entry => entry.HasFullEntity) && entries.All(entry => string.IsNullOrEmpty(SnapshotName(entry))),
                "NPC scenario entity " + id + " is created hidden and never revealed before its draw");
        }
        foreach (var card in game.Player1.HandZone.Where(card => card.Card.Id == "CS2_182"))
            Check(history.Any(entry => SnapshotEntity(entry) == card.Id && SnapshotName(entry) == "CS2_182") || normal.Game.IdEntityDic.ContainsKey(card.Id),
                "human scenario card is visible to the human");
        run.SerializeAll();

        // NPC turn 2: its first draw is the first Illusion, at 10 crystals. Illusion's Topdeck summons it and draws again,
        // so the second Illusion follows at once; both stayed hidden until then.
        int cursor = run.Packets.Count;
        int first = npcTop[0].Id, second = npcTop[1].Id;
        SendEndTurn(match, run);
        Check(game.Turn >= 3 && game.Player2.BaseMana == 10, "NPC played its first turn with 10 crystals");
        Check(game.IdEntityDic[first].Zone.Type != EngineZone.DECK && game.IdEntityDic[second].Zone.Type != EngineZone.DECK,
            "the NPC's first draw was the first scenario Illusion (Topdeck chains into the second)");
        var later = History(run, cursor);
        Check(later.Any(entry => SnapshotEntity(entry) == first && SnapshotName(entry) == "EDR_260t"),
            "the first Illusion is revealed to the client when drawn");
        run.SerializeAll();
        Check(game.Player1.PlayState != PlayState.INVALID, "match still consistent");

        // Applied once: a second pass changes nothing.
        string once = match.DebugScenarioApplied;
        var deckCount = game.Player2.DeckZone.Count;
        typeof(NativeMatch).GetMethod("ApplyDebugScenario", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            .Invoke(match, null);
        Check(match.DebugScenarioApplied == once && game.Player2.DeckZone.Count == deckCount && logs.Count == 1, "scenario applies exactly once");
        // Room is validated BEFORE anything is changed or recorded: a full hand/deck makes Apply throw with the game untouched,
        // and a match whose scenario cannot fit drops it whole (no half-staged game, nothing in the playtest header).
        {
            var fitRun = new Capture();
            var fitLogs = new List<string>();
            var fit = new NativeMatch(fitRun.Send, "mage", "warrior", seed) { DebugScenario = scenario, DebugScenarioLog = fitLogs.Add };
            fit.Start();
            var fitGame = fit.Game;
            Check(fit.DebugScenario != null && fitLogs.Count == 0, "a scenario that fits is kept at start");
            while (fitGame.Player2.HandZone.FreeSpace > 1)
                SabberStoneCore.Model.Entities.Entity.FromCard(fitGame.Player2, Cards.FromId("CS2_182"), zone: fitGame.Player2.HandZone);
            string problem = scenario.Validate(fitGame);
            Check(problem != null && problem.Contains("NPC hand"), "validation names the full hand: " + problem);
            int deck2 = fitGame.Player2.DeckZone.Count, deck1 = fitGame.Player1.DeckZone.Count, entities = fitGame.IdEntityDic.Count;
            try { scenario.Apply(fitGame); throw new Exception("apply on a full hand must throw"); }
            catch (InvalidOperationException) { }
            Check(fitGame.Player2.DeckZone.Count == deck2 && fitGame.Player1.DeckZone.Count == deck1 && fitGame.IdEntityDic.Count == entities
                && fitGame.Player2.BaseMana != 9, "a failed apply changed nothing");
            typeof(NativeMatch).GetMethod("ValidateDebugScenario", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .Invoke(fit, null);
            Check(fit.DebugScenario == null && fitLogs.Single().StartsWith("DEBUG_SCENARIO aborted, nothing applied"), "an unfittable scenario is dropped whole");
            Check(DebugScenario.LastOutcome.Status == "aborted" && DebugScenario.LastOutcome.RunId == RunA
                && DebugScenario.LastOutcome.Detail == problem, "validation abort reason exposed without applying anything");
            fit.SendChoices(fitRun.Last<EntityChoices>(17).Id, new List<int>());
            Check(fit.DebugScenarioApplied == null && fitGame.Player2.DeckZone.All(card => card.Card.Id != "EDR_260t"), "a dropped scenario never applies");
        }

        {
            var failedRun = new Capture();
            var failed = new NativeMatch(failedRun.Send, "mage", "warrior", seed) { DebugScenario = scenario };
            failed.Start();
            while (failed.Game.Player2.HandZone.FreeSpace > 1)
                SabberStoneCore.Model.Entities.Entity.FromCard(failed.Game.Player2, Cards.FromId("CS2_182"), zone: failed.Game.Player2.HandZone);
            // Room changed after start validation: the Apply catch must expose an abort, never a false applied outcome.
            failed.SendChoices(failedRun.Last<EntityChoices>(17).Id, new List<int>());
            Check(failed.DebugScenarioApplied.StartsWith("FAILED") && DebugScenario.LastOutcome.Status == "aborted"
                && DebugScenario.LastOutcome.RunId == RunA && DebugScenario.LastOutcome.Detail.Contains("NPC hand"),
                "apply-time failure exposes its reason and launch, rather than reporting applied");
        }

        // Determinism (Replay re-applies the recorded scenario): same seed and scenario stage the same game.
        var twinRun = new Capture();
        var twin = new NativeMatch(twinRun.Send, "mage", "warrior", seed) { DebugScenario = scenario };
        twin.Start();
        twin.SendChoices(twinRun.Last<EntityChoices>(17).Id, new List<int>());
        var referenceRun = new Capture();
        var reference = new NativeMatch(referenceRun.Send, "mage", "warrior", seed) { DebugScenario = scenario };
        reference.Start();
        reference.SendChoices(referenceRun.Last<EntityChoices>(17).Id, new List<int>());
        Check(EngineIdentity(twin.Game) == EngineIdentity(reference.Game), "scenario staging is deterministic");
    }

    // The announcement hook (docs/agent-workflows/live-test-hooks.md, variant C): the recipe's exact boards and deck top.
    // Stat overrides must be what the native client holds at match start (HEALTH is max health, DAMAGE stays 0), and the two
    // player actions must run through the real native path (Dracorex attack option, End Turn, the NPC's turn) without a stall.
    private const string AnnouncementHook =
        "humanBoard=DINO_401,TIME_064,EDR_031\nhumanBoardStats=999,999\n"
        + "npcBoard=DINO_410,DINO_410,DINO_410,DINO_410,DINO_410,DINO_410,DINO_410\n"
        + "humanDeckTop=CORE_EX1_011,CATA_308,JAIL_307,CATA_308,JAIL_307,CATA_581,CATA_581\nhumanSeat=first";

    private static void DebugScenarioBoardStats()
    {
        AnnouncementHookMatch(null);              // the recipe verbatim: NPC bodies keep their printed 0/3
        AnnouncementHookMatch("npcBoardStats=0,1"); // plus the NPC-side tag path (not part of the recipe)
    }

    private static void AnnouncementHookMatch(string extra)
    {
        var run = new Capture();
        var logs = new List<string>();
        var scenario = DebugScenario.Parse(AnnouncementHook + (extra == null ? "" : "\n" + extra));
        var match = new NativeMatch(run.Send, "mage", "warrior", 4242) { DebugScenario = scenario, DebugScenarioLog = logs.Add, StartingPlayer = scenario.FirstPlayer };
        match.Start();
        match.SendChoices(run.Last<EntityChoices>(17).Id, new List<int>());
        var game = match.Game;
        Check(match.DebugScenarioApplied != null && !match.DebugScenarioApplied.StartsWith("FAILED")
            && match.DebugScenarioApplied.Contains("humanBoard=DINO_401,TIME_064,EDR_031 stats=999,999")
            && match.DebugScenarioApplied.Contains("npcBoard=DINO_410") == true
            && match.DebugScenarioApplied.Contains("stats=0,1") == (extra != null),
            "board stats applied and logged: " + match.DebugScenarioApplied);
        var history = NativeHistory(run);
        foreach (var minion in game.Player1.BoardZone.Concat(game.Player2.BoardZone))
        {
            bool human = minion.Controller == game.Player1;
            var tags = ReplayNativeEntityTags(history, minion.Id);
            int attack = tags.TryGetValue((int)GameTag.ATK, out int a) ? a : -1, health = tags.TryGetValue((int)GameTag.HEALTH, out int h) ? h : -1;
            int damage = tags.TryGetValue((int)GameTag.DAMAGE, out int d) ? d : 0;
            int expectAttack = human ? 999 : extra != null ? 0 : minion.Card.ATK, expectHealth = human ? 999 : extra != null ? 1 : minion.Card.Health;
            Check(attack == expectAttack && health == expectHealth && damage == 0,
                "the native client holds the staged stats at match start for " + minion.Card.Id + " (" + (human ? "human" : "NPC")
                + "): ATK " + attack + " HEALTH " + health + " DAMAGE " + damage);
            Check(tags.TryGetValue((int)GameTag.ZONE, out int zone) && zone == (int)EngineZone.PLAY, minion.Card.Id + " is on the client board");
            Check(((Minion)minion).AttackDamage == attack && ((Minion)minion).BaseHealth == health && ((Minion)minion).Health == health,
                "engine and client agree on " + minion.Card.Id);
        }
        Check(game.Player1.BoardZone.Count == 3 && game.Player2.BoardZone.Count == 7, "hook boards are staged");

        // Action 1: Dracorex attacks the first Egg of Khelos through a real native option.
        var dracorex = game.Player1.BoardZone.First(m => m.Card.Id == "DINO_401");
        var egg = game.Player2.BoardZone.First(m => m.Card.Id == "DINO_410");
        var options = run.Last<AllOptions>(14);
        int index = options.Options.FindIndex(option => option.Type_ == NativeOption.Type.POWER && option.MainOption?.Id == dracorex.Id);
        Check(index >= 0 && options.Options[index].MainOption.Targets.Any(target => target.Id == egg.Id),
            "Dracorex offers an attack on the egg at turn one");
        int cursor = run.Packets.Count;
        match.SendOption(options.Id, index, egg.Id, -1, 0);
        Check(egg.Zone.Type != EngineZone.PLAY && dracorex.Zone.Type == EngineZone.PLAY, "the egg died, Dracorex stands");
        Check(History(run, cursor).Any(entry => entry.HasTagChange && entry.TagChange.Entity == dracorex.Id), "the attack reached the client");
        // Action 2: End Turn. Ohn'ahra (doubled by Deios) plays six cards, then the NPC takes its turn.
        int deck = game.Player1.DeckZone.Count;
        SendEndTurn(match, run);
        // Six cards from Ohn'ahra (Deios doubles the end-of-turn effect) plus the human's turn-two draw after the NPC's turn.
        Check(deck - game.Player1.DeckZone.Count == 7, "Ohn'ahra played six staged cards and the human drew one, got " + (deck - game.Player1.DeckZone.Count));
        Check(game.Turn >= 3 && game.State != State.COMPLETE, "the NPC's turn ran and the human has the move again");
        foreach (var minion in game.Player1.BoardZone) Check(minion.Zone.Type == EngineZone.PLAY, minion.Card.Id + " survived every wave");
        Check(game.Player1.BoardZone.Count == 3, "the three 999/999 bodies survive");
        if (extra == null)
            Check(game.Player2.GraveyardZone.Count(c => c.Card.Id == "DINO_410t") == 7 && game.Player2.BoardZone.All(m => m.Card.Id != "DINO_410t"),
                "all seven hatched Khelos died to the Decimations through the native path");
        run.SerializeAll();
    }

    // Variant D, the reversal gag (docs/agent-workflows/live-test-hooks.md): seven final-stage eggs; Dracorex's attack kills them
    // and every hatched Khelos must reach the native client as 9999/9999 Taunt (a game-local summon handler, no card edit).
    private static void DebugScenarioSummonStats()
    {
        var run = new Capture();
        var scenario = DebugScenario.Parse("humanBoard=DINO_401,TIME_064,EDR_031\nhumanBoardStats=999,999\n"
            + "npcBoard=DINO_410t5,DINO_410t5,DINO_410t5,DINO_410t5,DINO_410t5,DINO_410t5,DINO_410t5\nnpcSummonStats=DINO_410t,9999,9999\nhumanSeat=first");
        var match = new NativeMatch(run.Send, "mage", "warrior", 4242) { DebugScenario = scenario, StartingPlayer = scenario.FirstPlayer };
        match.Start();
        match.SendChoices(run.Last<EntityChoices>(17).Id, new List<int>());
        var game = match.Game;
        Check(match.DebugScenarioApplied != null && !match.DebugScenarioApplied.StartsWith("FAILED")
            && match.DebugScenarioApplied.Contains("npcSummonStats=DINO_410t,9999,9999"), "summon rule applied: " + match.DebugScenarioApplied);
        Check(game.Player2.BoardZone.Count == 7 && game.Player2.BoardZone.All(m => m.Card.Id == "DINO_410t5" && ((Minion)m).AttackDamage == 0),
            "seven final-stage eggs stand, untouched by the rule until they die");
        var dracorex = game.Player1.BoardZone.First(m => m.Card.Id == "DINO_401");
        var egg = game.Player2.BoardZone.First();
        var options = run.Last<AllOptions>(14);
        int index = options.Options.FindIndex(option => option.Type_ == NativeOption.Type.POWER && option.MainOption?.Id == dracorex.Id);
        Check(index >= 0 && options.Options[index].MainOption.Targets.Any(target => target.Id == egg.Id), "Dracorex offers an attack on an egg");
        match.SendOption(options.Id, index, egg.Id, -1, 0);
        var history = NativeHistory(run);
        var khelos = game.Player2.BoardZone.ToList();
        Check(khelos.Count == 7 && khelos.All(m => m.Card.Id == "DINO_410t"), "every egg hatched a Khelos");
        foreach (var k in khelos)
        {
            var tags = ReplayNativeEntityTags(history, k.Id);
            int attack = tags.TryGetValue((int)GameTag.ATK, out int a) ? a : -1, health = tags.TryGetValue((int)GameTag.HEALTH, out int h) ? h : -1;
            int damage = tags.TryGetValue((int)GameTag.DAMAGE, out int d) ? d : 0;
            Check(attack == 9999 && health == 9999 && (damage == 0 || damage == 999) && tags.TryGetValue((int)GameTag.TAUNT, out int taunt) && taunt == 1
                && tags.TryGetValue((int)GameTag.ZONE, out int zone) && zone == (int)EngineZone.PLAY,
                "the native client holds Khelos " + k.Id + " as 9999/9999 Taunt: ATK " + attack + " HEALTH " + health + " DAMAGE " + damage);
            Check(((Minion)k).AttackDamage == 9999 && ((Minion)k).BaseHealth == 9999, "engine agrees on Khelos " + k.Id);
        }
        Check(khelos.Count(k => ((Minion)k).Damage == 999) == 1, "only the first hatch, born before the shockwave, took 999");
        Check(game.Player1.BoardZone.Count == 3 && game.Player1.BoardZone.All(m => m.Zone.Type == EngineZone.PLAY), "all three of ours stand");
        Check(game.State != State.COMPLETE, "no stall, the match goes on");
        run.SerializeAll();
    }

    // The gag hand of the variant D shot: modified cost, stats and premium finishes must be what the native client holds.
    private static void DebugScenarioHandMods()
    {
        var run = new Capture();
        var scenario = DebugScenario.Parse("humanBoard=DINO_401,TIME_064,EDR_031\nhumanBoardStats=999,999\n"
            + "npcBoard=DINO_410t5,DINO_410t5,DINO_410t5,DINO_410t5,DINO_410t5,DINO_410t5,DINO_410t5\nnpcSummonStats=DINO_410t,9999,9999\n"
            + "humanHand=CORE_CS2_189,CORE_EX1_383,CORE_CS2_023,CORE_CS2_029\n"
            + "humanHandMods=CORE_CS2_189,99,0,1,golden,CORE_EX1_383,0,1,1,signature,CORE_CS2_023,42,-,-,golden,CORE_CS2_029,0,-,-,golden\nhumanSeat=first");
        var match = new NativeMatch(run.Send, "mage", "warrior", 4242) { DebugScenario = scenario, StartingPlayer = scenario.FirstPlayer };
        match.Start();
        match.SendChoices(run.Last<EntityChoices>(17).Id, new List<int>());
        var game = match.Game;
        Check(match.DebugScenarioApplied != null && !match.DebugScenarioApplied.StartsWith("FAILED")
            && match.DebugScenarioApplied.Contains("humanHandMods=CORE_CS2_189,99,0,1,golden"), "hand mods applied: " + match.DebugScenarioApplied);
        // The entities the scenario placed (the Mage deck may also deal its own Fireball and Arcane Intellect, which stay untouched).
        var placed = scenario.StagedPremiums.Keys.Select(id => game.IdEntityDic[id]).ToList();
        Check(placed.Count == 4 && placed.All(card => card.Zone.Type == EngineZone.HAND), "four staged cards sit in the human hand");
        var expect = new Dictionary<string, (int Cost, int? Attack, int? Health, int Premium)> {
            ["CORE_CS2_189"] = (99, 0, 1, 1), ["CORE_EX1_383"] = (0, 1, 1, 3), ["CORE_CS2_023"] = (42, null, null, 1), ["CORE_CS2_029"] = (0, null, null, 1) };
        var history = NativeHistory(run);
        foreach (var card in placed)
        {
            var want = expect[card.Card.Id];
            var tags = ReplayNativeEntityTags(history, card.Id);
            int Tag(GameTag tag) => tags.TryGetValue((int)tag, out int value) ? value : -1;
            Check(Tag(GameTag.COST) == want.Cost && ((IPlayable)card).Cost == want.Cost, "the client holds " + card.Card.Id + " at cost " + want.Cost + ": " + Tag(GameTag.COST));
            if (want.Attack.HasValue)
                Check(Tag(GameTag.ATK) == want.Attack && Tag(GameTag.HEALTH) == want.Health, card.Card.Id + " stats " + Tag(GameTag.ATK) + "/" + Tag(GameTag.HEALTH));
            Check(Tag(GameTag.PREMIUM) == want.Premium, card.Card.Id + " premium tag " + Tag(GameTag.PREMIUM));
            Check(tags.GetValueOrDefault(1932) == 0 && tags.GetValueOrDefault(2589) == (want.Premium == 3 ? 1 : 0), card.Card.Id + " quality flags");
            Check(Tag(GameTag.ZONE) == (int)EngineZone.HAND, card.Card.Id + " is in the client hand");
        }
        // A finish the card lacks is resolved down (Diamond -> Signature -> Golden), never stored as asked.
        Check(NativeMatch.ResolvePremium(2, Cards.FromId("CORE_CS2_189")) == 1 && NativeMatch.ResolvePremium(3, Cards.FromId("CORE_CS2_029")) == 1,
            "ResolvePremium falls back to Golden for a card with no Diamond/Signature");
        {
            var fallbackRun = new Capture();
            var fallback = DebugScenario.Parse("humanHand=CORE_CS2_189,CORE_CS2_029,CORE_EX1_383\nhumanHandMods=CORE_CS2_189,-,-,-,diamond,CORE_CS2_029,-,-,-,signature,CORE_EX1_383,-,-,-,diamond");
            var fb = new NativeMatch(fallbackRun.Send, "mage", "warrior", 4242) { DebugScenario = fallback, StartingPlayer = 1 };
            fb.Start();
            fb.SendChoices(fallbackRun.Last<EntityChoices>(17).Id, new List<int>());
            var fbHistory = NativeHistory(fallbackRun);
            foreach (var pair in fallback.StagedPremiums)
            {
                var card = fb.Game.IdEntityDic[pair.Key];
                int shown = ReplayNativeEntityTags(fbHistory, pair.Key).GetValueOrDefault((int)GameTag.PREMIUM, -1);
                Check(shown == NativeMatch.ResolvePremium(pair.Value, card.Card) && (card.Card.Id == "CORE_EX1_383" ? shown == 3 : shown == 1),
                    "requested finish resolves against " + card.Card.Id + ": client shows premium " + shown);
            }
        }
        // Every finish asked for is one the pinned client data has; a missing one falls back (diamond, signature, golden).
        Check(LocalCardPremium.HasSignature("CORE_EX1_383", "violet-hold"), "Tirion has a Signature version");
        Check(!LocalCardPremium.HasDiamond("CORE_CS2_189", "violet-hold") && !LocalCardPremium.HasSignature("CORE_CS2_189", "violet-hold"),
            "Elven Archer has no Diamond or Signature: Golden is its best finish");
        // The cost holds through the turn-one recalculation and the opening draw already done by main-begin; and after a turn passes.
        SendEndTurn(match, run);
        foreach (var card in placed)
            Check(((IPlayable)card).Cost == expect[card.Card.Id].Cost || card.Zone.Type != EngineZone.HAND, card.Card.Id + " keeps its staged cost after a turn");
        run.SerializeAll();
    }

    // Mana counter gag and gag-only hand: what the client holds (RESOURCES / RESOURCES_USED / TEMP_RESOURCES, the hand zone) and
    // that our turn still works with a 32/333 counter.
    private static void DebugScenarioManaRawAndClear()
    {
        var run = new Capture();
        var scenario = DebugScenario.Parse("humanBoard=DINO_401,TIME_064,EDR_031\nhumanBoardStats=999,999\n"
            + "npcBoard=DINO_410t5,DINO_410t5,DINO_410t5,DINO_410t5,DINO_410t5,DINO_410t5,DINO_410t5\nnpcSummonStats=DINO_410t,9999,9999\n"
            + "humanHandClear=1\nhumanHand=CORE_CS2_189,CORE_EX1_383,CORE_CS2_023,CORE_CS2_029\n"
            + "humanHandMods=CORE_CS2_189,99,0,1,golden,CORE_EX1_383,0,1,1,signature,CORE_CS2_023,42,-,-,golden,CORE_CS2_029,0,-,-,golden\n"
            + "humanManaRaw=32,333\nnpcManaRaw=6,777\nhumanSeat=first");
        var logs = new List<string>();
        var match = new NativeMatch(run.Send, "mage", "warrior", 4242) { DebugScenario = scenario, DebugScenarioLog = logs.Add, StartingPlayer = scenario.FirstPlayer };
        match.Start();
        var game = match.Game;
        var dealt = game.Player1.HandZone.Select(card => card.Id).ToList();
        Check(dealt.Count == 3, "the first player is dealt three cards");
        match.SendChoices(run.Last<EntityChoices>(17).Id, new List<int>());
        Check(logs.Any(line => line.Contains("after main-begin humanManaRaw=32,333; npcManaRaw=6,777")), "raw mana logged: " + string.Join(" | ", logs));
        var history = NativeHistory(run);
        // Gag-only hand: the dealt cards are gone, the four gags and the turn-one draw remain.
        foreach (int id in dealt)
            Check(ReplayNativeEntityTags(history, id).GetValueOrDefault((int)GameTag.ZONE, -1) != (int)EngineZone.HAND && !game.Player1.HandZone.Any(card => card.Id == id),
                "dealt card " + id + " left the hand");
        Check(game.Player1.HandZone.Count == 5, "four gag cards plus the turn-one draw, got " + game.Player1.HandZone.Count);
        Check(scenario.StagedPremiums.Keys.All(id => game.Player1.HandZone.Any(card => card.Id == id)), "all four gags are in the hand");
        // The counter: the client holds the raw numbers.
        foreach (var (player, current, max) in new[] { (game.Player1, 32, 333), (game.Player2, 6, 777) })
        {
            var tags = ReplayNativeEntityTags(history, player.Id);
            int Tag(GameTag tag) => tags.GetValueOrDefault((int)tag, 0);
            Check(Tag(GameTag.RESOURCES) == max && Tag(GameTag.RESOURCES_USED) == max - current && Tag(GameTag.TEMP_RESOURCES) == 0,
                "the client holds " + current + "/" + max + " for player " + player.PlayerId + ": RESOURCES " + Tag(GameTag.RESOURCES)
                + " USED " + Tag(GameTag.RESOURCES_USED) + " TEMP " + Tag(GameTag.TEMP_RESOURCES));
            Check(player.RemainingMana == current && player.BaseMana == max, "engine agrees on player " + player.PlayerId);
        }
        // Our turn still works with the gag counter: options exist and Dracorex's attack resolves.
        Check(game.CurrentPlayer == game.Player1 && game.Turn == 1, "turn one is ours");
        var dracorex = game.Player1.BoardZone.First(m => m.Card.Id == "DINO_401");
        var egg = game.Player2.BoardZone.First();
        var options = run.Last<AllOptions>(14);
        int index = options.Options.FindIndex(option => option.Type_ == NativeOption.Type.POWER && option.MainOption?.Id == dracorex.Id);
        Check(index >= 0, "the attack option exists with a 32/333 counter");
        match.SendOption(options.Id, index, egg.Id, -1, 0);
        Check(game.Player1.RemainingMana == 32 && game.Player1.BaseMana == 333 && game.State != State.COMPLETE, "the counter survives the attack");
        var clock = System.Diagnostics.Stopwatch.StartNew();
        SendEndTurn(match, run);   // not needed for the shot (the coordinator concedes), but it must not hang or throw
        Check(clock.ElapsedMilliseconds < 20000 && game.Turn >= 2, "the NPC turn with a 6/777 counter finishes without a stall: " + clock.ElapsedMilliseconds + " ms");
        // Its turn-start refill clamps the NPC's counter to the engine cap; ours is untouched; the client never sees a negative RESOURCES_USED.
        Check(game.Player2.BaseMana == 10 && game.Player2.RemainingMana >= 0 && game.Player2.RemainingMana <= 10, "the NPC counter is clamped to 10: "
            + game.Player2.RemainingMana + "/" + game.Player2.BaseMana);
        Check(game.Player1.BaseMana == 333 && game.Player1.RemainingMana == 32, "our counter stays 32/333: " + game.Player1.RemainingMana + "/" + game.Player1.BaseMana);
        foreach (var packet in NativeHistory(run))
            if (packet.HasTagChange && packet.TagChange.Tag == (int)GameTag.RESOURCES_USED)
                Check(packet.TagChange.Value >= 0, "RESOURCES_USED never goes negative for entity " + packet.TagChange.Entity + ": " + packet.TagChange.Value);
        run.SerializeAll();
    }

}

// The one place the tests spell the account's data folder that OfflineGuard.ResolveLaunch validates (the guard holds it privately).
internal static class LabTestPaths
{
    internal const string LocalData = @"C:\Us" + @"ers\HSNative" + @"UIProbe\AppData\Local";
}
