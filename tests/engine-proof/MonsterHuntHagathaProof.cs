using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Decisions;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static MonsterHuntRounds4To5Proof;

internal static class MonsterHuntHagathaProof
{
    private static void Check(bool success, string description) =>
        Core2026Proof.Check(success, "Monster Hunt Final Challenge: " + description);

    [GroupProof("monster-hunt-hagatha")]
    internal static void Run()
    {
        var game = new Game(new GameConfig {
            Player1HeroCard = Cards.FromId("GILA_400h"), Player1StartingHealth = 30,
            Player2HeroCard = Cards.FromId("GILA_BOSS_61h"), Player2StartingMana = 2,
            Player1StartingHand = new[] { "GILA_900h2", "GILA_600h2", "GILA_500h4" },
            Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 12).ToList(),
            Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 40).ToList(),
            Player1StartingBoard = new[] { "CS2_182" }, Player2StartingBoard = new[] { "CS2_182" },
            StartPlayer = 1, SkipCoin = true, SkipMulligan = true, Shuffle = false, History = true,
        });
        game.StartGame();
        Check(game.Player1.Hero.BaseHealth == 30 && game.Player2.Hero.Health == 100
            && game.Player1.HandZone.Count(c => c is Hero) == 3, "the native encounter starts with Shaw and three hunter cards");
        Check(Offers(game).SequenceEqual(new[] { "LOOTA_801", "GILA_415", "GILA_506" }), "Shaw gets his fixed opening choices");
        game = Game.LoadSnapshotWithPools(game.SaveSnapshot(), game.OfflinePools);
        Pick(game, "GILA_415");
        Check(game.Player1.HandZone.All(c => c.Card.Id != "GILA_415"), "the opening choice activates as a passive");
        VerifyTemporalLoopAfterHeroSwap(Game.LoadSnapshotWithPools(game.SaveSnapshot(), game.OfflinePools));
        game.Player1.BaseMana = 10;
        int held = game.Player1.HandZone.Count;
        Play(game, "EX1_096");
        Check(game.Player1.HandZone.Count == held + 1, "Shaw's Lunar Signet draws through a played Loot Hoarder");
        // Clear the extra minion and restore enough Health for consecutive hero-card tests.
        game.Player1.BoardZone.Single(m => m.Card.Id == "EX1_096").Destroy();
        game.DeathProcessingAndAuraUpdate();
        game.Player1.Hero.Damage = 6;

        Swap(game, "GILA_900h2", "GILA_900p", new[] { "GILA_913", "GILA_813", "LOOTA_825" }, "GILA_813",
            "EX1_277");
        Check(game.Player1.BoardZone.Single().Health == 2 && game.Player2.BoardZone.Single().Health == 2,
            "Toki deals three to each side, and the passive choice is settled before the damage");
        Swap(game, "GILA_600h2", "GILA_600p", new[] { "GILA_603", "GILA_607", "GILA_805" }, "GILA_805",
            "EX1_407");
        Check(game.Player1.BoardZone.Single().Card.Id == "GILA_601" && game.Player2.BoardZone.IsEmpty,
            "Darius deals five and summons his Cannon after the damage");

        var big = (Minion)Entity.FromCard(game.Player2, Cards.FromId("CS2_182"), zone: game.Player2.BoardZone);
        big[GameTag.HEALTH] = 12;
        Swap(game, "GILA_500h4", "GILA_500p2", new[] { "GILA_513", "GILA_511", "LOOTA_832" }, "LOOTA_832",
            "GVG_114");
        Check(big.Damage == 8 && game.Player1.BoardZone.Single().Card.Id == "GILA_601", "Tess deals eight and leaves the Cannon intact");
        game.Player1.BaseMana = 10;
        game.Player1.UsedMana = 0;
        Play(game, "CS2_182");
        Check(game.Player1.BoardZone.Single(m => m.Card.Id == "CS2_182").HasStealth,
            "Tess's reused cloak activates immediately for new minions");

        End(game);
        game.Player2.BaseMana = 10;
        held = game.Player2.HandZone.Count;
        Play(game, "CS2_231");
        Check(game.Player2.HandZone.Count == held + 1 && game.Player2.HandZone.Any(c =>
            c.Card.Type == CardType.SPELL && c.Card.Class == CardClass.SHAMAN), "Bewitch adds a Shaman spell after Hagatha plays a minion");
        Play(game, "GILA_BOSS_61t");
        var dagger = game.Player2.Hero.Weapon;
        int durability = dagger.Durability;
        Play(game, "GILA_BOSS_61t3");
        var late = (Minion)Entity.FromCard(game.Player1, Cards.FromId("CS2_182"), zone: game.Player1.BoardZone);
        Check(dagger.Durability == durability + 1 && dagger.AppliedEnchantments.Any(e => e.Card.Id == "GILA_BOSS_61te") &&
            game.Player1.BoardZone.Count == 3, "Fog marks existing minions and grows Ritual Dagger");
        Console.WriteLine("PASS M7 mechanic GILA_BOSS_61te: Hagatha's cast adds Spooky and one durability to Ritual Dagger");
        End(game);
        Check(game.Player1.BoardZone.Count == 3, "Fog waits through the hunter turn");
        End(game);
        Check(game.Player1.BoardZone.Count == 2 && late.Zone == game.Player1.BoardZone
            && game.Player1.BoardZone.First().Card.Id == "GILA_601", "Fog destroys the marked enemy at Hagatha's next turn");
    }

    private static void VerifyTemporalLoopAfterHeroSwap(Game game)
    {
        Swap(game, "GILA_900h2", "GILA_900p", new[] { "GILA_913", "GILA_813", "LOOTA_825" }, "GILA_813", "EX1_277");
        int turn = game.Turn;
        game.Player1.UsedMana = 0;
        Check(game.Process(HeroPowerTask.Any(game.Player1)), "Toki can restart the turn after swapping in");
        var reset = game.PowerHistory.Last.OfType<PowerHistoryBlockStart>().Single(block => block.BlockType == BlockType.GAME_RESET);
        Check(game.Turn == turn && game.Player1.Hero.Card.Id == "GILA_400h"
            && (reset.Source == game.Id || game.IdEntityDic.ContainsKey(reset.Source)),
            "the restart restores Shaw and cites a source in the restored timeline");

        game = Game.LoadSnapshotWithPools(game.SaveSnapshot(), game.OfflinePools);
        Swap(game, "GILA_900h2", "GILA_900p", new[] { "GILA_913", "GILA_813", "LOOTA_825" }, "GILA_813", "EX1_277");
        var toki = game.Player1;
        toki.UsedMana = 0;
        Check(!toki.Options().Any(task => task.PlayerTaskType == PlayerTaskType.HERO_POWER)
            && !game.Process(HeroPowerTask.Any(toki, skipPrePhase: true)), "a fresh Toki power cannot restart that turn again");
        End(game);
        End(game);
        game.Player1.BaseMana = 10;
        Check(game.Player1.Options().Any(task => task.PlayerTaskType == PlayerTaskType.HERO_POWER),
            "Temporal Loop is offered on the next turn");
        Check(game.Process(HeroPowerTask.Any(game.Player1)), "Temporal Loop resolves again on the next turn");
    }

    private static void Swap(Game game, string heroId, string powerId, string[] passives, string pick, string packageCard)
    {
        var player = game.Player1;
        var previous = player.Hero;
        int oldArmor = previous.Armor;
        int oldHealth = previous.Health;
        int deck = player.DeckZone.Count;
        player.BaseMana = 10;
        player.UsedMana = 0;
        var hero = player.HandZone.Single(c => c.Card.Id == heroId);
        Check(game.Process(player.Options().Single(task => task.PlayerTaskType == PlayerTaskType.PLAY_CARD && task.Source.Id == hero.Id)),
            heroId + " enters its passive choice");
        Check(Offers(game).SequenceEqual(passives) && player.Hero.Card.Id == heroId && player.Hero.HeroPower.Card.Id == powerId
            && player.Hero.Armor == oldArmor + 5 && player.DeckZone.Count == deck,
            heroId + " installs its hero in PLAY before pausing on the passive Battlecry choice");
        if (heroId == "GILA_900h2")
        {
            var restored = Game.LoadSnapshotWithPools(game.SaveSnapshot(), game.OfflinePools);
            Pick(restored, pick);
            Check(restored.Player1.Hero.Card.Id == heroId && restored.Player1.DeckZone.Count == deck + 12,
                $"a snapshot taken in the passive choice resumes the hero change exactly once (hero {restored.Player1.Hero.Card.Id}, deck {restored.Player1.DeckZone.Count}, expected {deck + 12})");
        }
        Pick(game, pick);
        Check(player.Hero.Card.Id == heroId && player.Hero.HeroPower.Card.Id == powerId && player.Hero.Health == oldHealth
            && player.Hero.Armor == oldArmor + 5 && player.DeckZone.Count == deck + 12
            && player.DeckZone.Any(c => c.Card.Id == packageCard),
            heroId + " carries Health, adds armor, installs its power, and shuffles 12 cards");
    }

    private static IEnumerable<string> Offers(Game game) =>
        game.Player1.Choice.Choices.Select(id => game.IdEntityDic[id].Card.Id);

    private static void Pick(Game game, string id)
    {
        var pending = game.GetPendingDecisions().Single(d => d.ControllerId == game.Player1.Id);
        int choice = game.Player1.Choice.Choices.Single(i => game.IdEntityDic[i].Card.Id == id);
        Check(game.TryAnswer(new DecisionAnswer(pending.Id, pending.ControllerId, new[] { choice }), out var error),
            "passive pick accepted: " + error);
    }
}
