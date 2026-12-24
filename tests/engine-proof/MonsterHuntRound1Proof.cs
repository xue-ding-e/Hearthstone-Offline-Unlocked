using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Decisions;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static class MonsterHuntRound1Proof
{
    private static void Check(bool value, string message) => Core2026Proof.Check(value, "Monster Hunt Round 1: " + message);
    private static List<Card> Deck(IEnumerable<string> cards) => cards.Select(Cards.FromId).ToList();
    private static string[] Strings(JsonElement element) => element.EnumerateArray().Select(value => value.GetString()).ToArray();

    [GroupProof("monster-hunt-round-one")]
    internal static void Run()
    {
        VerifyPowers();
        VerifyBossPairings(1, 1, 12);
    }

    internal static void VerifyBossPairings(int firstRound, int lastRound, int expected, bool auditFairView = false)
    {
        if (NpcWorldJson.Parser == null) NpcWorldJson.Parser = text => MiniJSON.Json.Deserialize(text);
        Check(RunBossPilot.Shipped != null, "the shipped boss skill catalog is available");
        using var content = JsonDocument.Parse(File.ReadAllText("data/runs/gil-v1.json"));
        var root = content.RootElement;
        var health = root.GetProperty("playerHealth");
        var rules = root.GetProperty("fight");
        var outcomes = new List<string>();
        foreach (var boss in root.GetProperty("bosses").EnumerateArray())
        {
            int debut = boss.GetProperty("rounds").EnumerateArray().Min(n => n.GetInt32());
            if (debut < firstRound || debut > lastRound) continue;
            var round = root.GetProperty("rounds")[debut - 1];
            string bossId = boss.GetProperty("id").GetString();
            var bossDeck = boss.GetProperty("deck").EnumerateArray().SelectMany(row =>
                Enumerable.Repeat(row.GetProperty("id").GetString(), row.GetProperty("count").GetInt32())).ToArray();
            foreach (var hunter in root.GetProperty("classes").EnumerateArray())
            {
                if (boss.TryGetProperty("classes", out var eligible) &&
                    !Strings(eligible).Contains(hunter.GetProperty("class").GetString())) continue;
                string fighter = hunter.GetProperty("hero").GetString();
                var hunterDeck = Strings(hunter.GetProperty("deck"));
                bool mirror = boss.TryGetProperty("mirrorsPlayerDeck", out var mirrorDeck) && mirrorDeck.GetBoolean();
                string weapon = boss.TryGetProperty("startingWeapon", out var startingWeapon) ? startingWeapon.GetString() : null;
                var config = new GameConfig {
                    Player1HeroCard = Cards.FromId(fighter), Player2HeroCard = Cards.FromId(boss.GetProperty("hero").GetString()),
                    Player1Deck = Deck(hunterDeck), Player2Deck = Deck(mirror ? hunterDeck : bossDeck), Player2StartingWeapon = weapon,
                    Player1StartingBoard = hunter.TryGetProperty("startingBoard", out var board) ? Strings(board) : null,
                    Player1StartingHand = boss.TryGetProperty("playerHand", out var hand) ? Strings(hand) : null,
                    Player2StartingBoard = boss.TryGetProperty("board", out var enemyBoard) ? Strings(enemyBoard) : null,
                    Player1RunBossesDefeated = debut - 1,
                    Player1StartingHealth = health.GetProperty("base").GetInt32() + (debut - 1) * health.GetProperty("perWin").GetInt32(),
                    Player2StartingMana = round.TryGetProperty("bossStartingMana", out var mana) ? mana.GetInt32() : 0,
                    StartPlayer = rules.GetProperty("playerFirst").GetBoolean() ? 1 : -1,
                    SkipCoin = !rules.GetProperty("bossCoin").GetBoolean(), SkipMulligan = false,
                    Shuffle = true, RandomSeed = 171, History = false, Logging = false,
                    FormatType = FormatType.FT_WILD, PoolFormat = GenerationFormat.Wild, EnableCorpses = true,
                };
                var game = new Game(config);
                var encounter = new EncounterSpec {
                    NpcHero = config.Player2HeroCard.Id, NpcDeck = mirror ? hunterDeck : bossDeck,
                    NpcStartingWeapon = weapon, PlayerBossesDefeated = debut - 1
                };
                PlayFight(game, encounter, bossId + "/" + fighter, auditFairView);
                outcomes.Add(bossId + "/" + fighter + "=" + game.Player1.PlayState + " (" + game.Turn + " turns)");
            }
        }
        Check(outcomes.Count == expected, "the band fights every eligible boss and hunter pairing");
        string band = firstRound == lastRound ? "Round " + firstRound : $"Rounds {firstRound}–{lastRound}";
        Console.WriteLine($"PASS Monster Hunt {band}: " + string.Join(", ", outcomes));
    }

    [GroupProof("monster-hunt-round-one-mechanics")]
    private static void VerifyPowers()
    {
        var wolf = BossFirst("GILA_BOSS_20h", new[] { "CS2_182" });
        var yeti = (Minion)wolf.Player2.HandZone.Single(card => card.Card.Id == "CS2_182");
        UsePower(wolf);
        Check(yeti.AttackDamage == 5 && yeti.Health == 6 && yeti.Zone == wolf.Player2.HandZone &&
            yeti.AppliedEnchantments.Any(e => e.Card.Id == "GILA_BOSS_20e"),
            "Guttural Howl gives the minion in the Wolf's hand +1/+1");
        Console.WriteLine("PASS M7 mechanic GILA_BOSS_20e: Howling attaches the +1/+1 to the Wolf's hand minion");

        var rottooth = BossFirst("GILA_BOSS_21h");
        UsePower(rottooth);
        Check(rottooth.Player2.Hero.AttackDamage == 2 && rottooth.Player2.Hero.AppliedEnchantments.Any(e => e.Card.Id == "GILA_BOSS_21e") &&
            rottooth.Player2.Options().Any(task => task.PlayerTaskType == PlayerTaskType.HERO_ATTACK),
            "Fading Bite grants an immediate hero attack");
        Check(rottooth.Process(HeroAttackTask.Any(rottooth.Player2, rottooth.Player1.Hero)) && rottooth.Player1.Hero.Health == 28,
            "Fading Bite deals two combat damage");
        Check(rottooth.Process(EndTurnTask.Any(rottooth.Player2)) && rottooth.Player2.Hero.AttackDamage == 0,
            "Fading Bite expires at turn end");
        Console.WriteLine("PASS M7 mechanic GILA_BOSS_21e: Fangs permits the hero attack and expires at end of turn");

        var gobbles = BossFirst("GILA_BOSS_65h", board: new[] { "DS1_178", "CS2_172", "CS2_182" });
        int hand = gobbles.Player2.HandZone.Count;
        gobbles.Player1.BoardZone.Single().Destroy();
        gobbles.Player2.BoardZone.Single(minion => minion.Card.Id == "CS2_182").Destroy();
        gobbles.DeathProcessingAndAuraUpdate();
        Check(gobbles.Player2.HandZone.Count == hand && gobbles.Player2.Hero.HeroPower.IsPassiveHeroPower,
            "Starving ignores enemy Beasts and friendly non-Beasts");
        foreach (var minion in gobbles.Player2.BoardZone.ToArray()) minion.Destroy();
        gobbles.DeathProcessingAndAuraUpdate();
        Check(gobbles.Player2.HandZone.Count == hand + 2, "Starving draws once per friendly Beast in a death batch");
    }

    private static Game BossFirst(string boss, string[] hand = null, string[] board = null)
    {
        var game = new Game(new GameConfig {
            Player1HeroClass = CardClass.WARRIOR, Player2HeroCard = Cards.FromId(boss),
            Player1Deck = Deck(Enumerable.Repeat("CS2_182", 12)), Player2Deck = Deck(Enumerable.Repeat("CS2_029", 12)),
            Player1StartingBoard = new[] { "DS1_178" }, Player2StartingBoard = board, Player2StartingHand = hand,
            StartPlayer = 2, SkipCoin = true, Shuffle = false, History = true,
        });
        game.StartGame();
        return game;
    }

    private static void UsePower(Game game)
    {
        game.Player2.BaseMana = 2;
        var power = game.Player2.Options().Single(task => task.PlayerTaskType == PlayerTaskType.HERO_POWER);
        Check(game.Process(power), "boss Hero Power accepted");
    }

    internal static void PlayFight(Game game, EncounterSpec encounter, string label, bool auditFairView = false,
        Func<Controller, PlayerTask, PlayerTask> hunterAction = null)
    {
        const int actionLimit = 300;
        game.StartGame();
        foreach (var player in new[] { game.Player1, game.Player2 })
            if (player.Choice?.ChoiceType == ChoiceType.MULLIGAN)
                Check(game.Process(ChooseTask.Mulligan(player, new List<int>())), label + " mulligan accepted");
        if (game.Step == Step.BEGIN_MULLIGAN) game.MainBegin();

        var pilot = RunBossPilot.Create(encounter, 171, "medium", null, out var profile);
        var host = (IGoldenPilotHost)pilot;
        if (auditFairView)
        {
            var view = host.Options.FairViewFactory(game, game.Player2.PlayerId, 171, DeckStyle.Value).FingerprintGame;
            Check(view.Player1.HandZone.Count == game.Player1.HandZone.Count && view.Player1.HandZone.All(card => card is Unknown)
                && view.Player1.DeckZone.Count == game.Player1.DeckZone.Count && view.Player1.DeckZone.All(card => card is Unknown),
                label + " starting hand and deck are hidden from the shipped boss pilot");
        }
        var budget = BotBudget.ForStars(0).WithoutClock();
        var playerOptions = BotDriver.ForBoss();
        int bossDecisions = 0, hunterDecisions = 0;
        for (int step = 0; step < actionLimit && game.State == State.RUNNING; step++)
        {
            var actor = game.Player1.Choice != null ? game.Player1 : game.Player2.Choice != null ? game.Player2 : game.CurrentPlayer;
            var (task, trace) = actor == game.Player2
                ? DungeonRunBossAiProof.DecideBoss(game, pilot, host, profile, ref bossDecisions)
                : BotDriver.Decide(game, actor.PlayerId, DeckStyle.Value,
                    view => PilotDecision.From(BotSearch.Choose(view, budget)), ref hunterDecisions, playerOptions);
            Check(task != null && (actor != game.Player2 || trace.Kind != "fallback"),
                label + " selected an action on turn " + game.Turn + " (" + trace.FallbackReason + ")");
            if (actor == game.Player1 && hunterAction != null) task = hunterAction(actor, task);
            if (task is ChooseTask choose)
            {
                var pending = game.GetPendingDecisions().Single(d => d.ControllerId == actor.Id);
                Check(game.TryAnswer(new DecisionAnswer(pending.Id, pending.ControllerId, choose.Choices.ToArray()), out string error),
                    label + " choice accepted: " + error);
            }
            else Check(game.Process(task), label + " action accepted on turn " + game.Turn);
        }
        Check(game.State == State.COMPLETE && bossDecisions > 0,
            $"{label} did not finish within {actionLimit} actions ({game.State}, {game.Step}, turn {game.Turn}, {bossDecisions} boss decisions)");
    }
}
