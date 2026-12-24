using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;

internal static class HeistHeroicBossTests
{
    [CardTest("TRL_318")]
    private static void MalacrassCopiesOpeningCardsExceptHimself()
    {
        var game = H.NewGame(deck1: new[] { "TRL_318", HK.Yeti, HK.Raptor, HK.Arcane, HK.Archer });
        H.Play(game, "TRL_318");
        H.Check(game.Player1.HandZone.Select(c => c.Card.Id).SequenceEqual(new[] { HK.Yeti, HK.Raptor }),
            "the two opening cards excluding Malacrass and the first turn draw");
    }

    [CardTest("DALA_BOSS_56t", "LOE_023")]
    private static void RivalAccompliceAndDarkPeddler()
    {
        var game = H.NewGame(p1: CardClass.WARLOCK);
        var accomplice = (Minion)H.Play(game, "DALA_BOSS_56t");
        H.Check(accomplice.Health == 4 && accomplice.AttackDamage == 4, "Rival Accomplice enters as a 4/4");
        H.Play(game, "LOE_023");
        var options = game.Player1.Choice.Choices.Select(id => game.IdEntityDic[id].Card).ToArray();
        H.Check(options.Length == 3 && options.All(c => c.Cost == 1), "three one-Cost Discover offers");
        H.Choose(game, 1);
        H.Eq(options[1].Id, game.Player1.HandZone.Single().Card.Id, "chosen one-Cost card goes to the hand");
    }

    [CardTest("DAL_377")]
    private static void NineLivesDiscoversAndTriggersAFriendlyDeathrattle()
    {
        var game = H.NewGame(p1: CardClass.HUNTER);
        var spell = H.Give(game.Player1, "DAL_377");
        H.Check(!H.CanPlay(game, spell), "requires a dead friendly Deathrattle minion");
        H.Kill(game, H.Summon(game.Player1, "EX1_096")); // Loot Hoarder draws a card.
        H.Play(game, spell);
        H.Choose(game);
        H.Check(game.Player1.HandZone.Any(c => c.Card.Id == "EX1_096") && game.Player1.HandZone.Count == 3,
            "gain the hoarder and draw again for its Deathrattle");
    }

    private static Game StartBolan(int seed, bool history, bool blockEscort = false)
    {
        var game = new Game(new GameConfig { StartPlayer = 2, Shuffle = false, SkipMulligan = true, History = history, FillDecks = false,
            RandomSeed = seed, Player1HeroClass = CardClass.MAGE, Player2HeroCard = H.Card("DALA_BOSS_75h"),
            Player1Deck = Enumerable.Repeat(H.Card(HK.Yeti), 30).ToList(), Player2Deck = new List<Card>() });
        HK.Power(game, game.Player2, "DALA_BOSS_75p");
        game.StartGame();
        H.Check(game.Player2.Hero.IsImmune && game.Player2.HandZone.Count == 0, "Bolan begins immune without a hand");
        if (blockEscort)
            while (!game.Player1.BoardZone.IsFull) H.Summon(game.Player1, HK.Yeti);
        game.Player2.BaseMana = 10;
        H.HeroPower(game);
        return game;
    }

    [CardTest("DALA_BOSS_75p", "DALA_BOSS_75e3")]
    private static void BolanWaitsForTheTurtleBeforeStartingTheEscort()
    {
        const string turtle = "CS2_119", escort = "DALA_BOSS_75e3";
        var game = Enumerable.Range(1, 60).Select(seed => StartBolan(seed, history: true, blockEscort: true))
            .First(g => HK.Has(g.Player2.Hero, escort));
        var bolan = game.Player2;
        var quest = bolan.Hero.AppliedEnchantments.Single(e => e.Card.Id == escort);
        H.Eq(0, bolan.BoardZone.Count, "hunters wait for the escort");

        for (int turn = 0; turn < quest[GameTag.TAG_SCRIPT_DATA_NUM_2]; turn++)
        {
            HK.Round(game);
            H.Eq(0, quest[GameTag.TAG_SCRIPT_DATA_NUM_1], "blocked turns do not count");
            H.Eq(0, bolan.BoardZone.Count, "blocked retries do not spawn hunters");
            H.Eq(State.RUNNING, game.State, "the player cannot win before the escort starts");
        }

        H.Kill(game, game.Player1.BoardZone[0]);
        HK.Round(game);
        var escorted = game.Player1.BoardZone.Single(m => m.Card.Id == turtle);
        H.Check(HK.Has(escorted, escort), "retry places and marks the turtle");
        H.Eq(2, bolan.BoardZone.Count, "the first hunters arrive with the turtle");
        H.Eq(0, quest[GameTag.TAG_SCRIPT_DATA_NUM_1], "the placement turn starts the escort");
        HK.Round(game);
        H.Eq(1, quest[GameTag.TAG_SCRIPT_DATA_NUM_1], "the next turn counts toward completion");
    }

    [CardTest("DALA_BOSS_75h", "DALA_BOSS_75p", "DALA_BOSS_75e1", "DALA_BOSS_75e2", "DALA_BOSS_75e3", "DALA_BOSS_75e4", "DALA_BOSS_75e5")]
    private static void CommanderBolanCompletesEachQuestAndPenalizesAFailedEscort()
    {
        foreach (bool history in new[] { true, false })
            CompleteBolanQuests(history);
    }

    private static void CompleteBolanQuests(bool history)
    {
        var covered = new HashSet<string>();
        for (int seed = 1; seed <= 60 && covered.Count < 5; seed++)
        {
            var game = StartBolan(seed, history);
            var owner = game.Player2;
            var quest = owner.Hero.AppliedEnchantments.Single(e => e.Card.Id.StartsWith("DALA_BOSS_75e"));
            if (!covered.Add(quest.Card.Id)) continue;
            int goal = quest[GameTag.TAG_SCRIPT_DATA_NUM_2];
            H.Check(goal > 0, "visible quest goal for " + quest.Card.Id);
            var questTurns = (GameTag)34706;
            H.Eq(0, quest[questTurns], "new quest has zero elapsed turns");
            for (int turn = 0; turn <= 8 && game.State != State.COMPLETE; turn++)
            {
                foreach (var marked in owner.BoardZone.Where(m => m.AppliedEnchantments?.Any(e => e.Card == quest.Card) == true).ToArray())
                    H.Kill(game, marked);
                if (game.State == State.COMPLETE) break;
                H.EndTurn(game);
                H.EndTurn(game);
                if (turn == 0 && quest.Card.Id is "DALA_BOSS_75e2" or "DALA_BOSS_75e4" or "DALA_BOSS_75e5")
                {
                    H.Eq(1, quest[questTurns], "Bolan advances private quest turn tag 34706");
                    H.Check(!PowerHistoryBuilder.FullEntity(quest).Entity.Tags.ContainsKey(questTurns), "quest timer is private");
                }
            }
            H.Check(game.State == State.COMPLETE && game.Player1.PlayState == PlayState.WON, "player finishes " + quest.Card.Id);
            if (quest.Card.Id == "DALA_BOSS_75e3")
            {
                var failed = StartBolan(seed, history);
                H.Kill(failed, failed.Player1.BoardZone.Single(m => m.Card.Id == "CS2_119"));
                H.Eq(PlayState.LOST, failed.Player1.PlayState, "losing the escorted turtle ends the run");
            }
        }
        H.Eq(5, covered.Count, "all five Commander Bolan quests exercised");
    }

    [CardTest("DALA_BOSS_75p", "DALA_BOSS_75e2", "DALA_BOSS_75e5")]
    private static void BolanRetriesRequiredSummonsAndResetsReissuedQuests()
    {
        const GameTag turns = (GameTag)34706;
        foreach (var (questId, bossId, dueTurn, questIndex) in new[]
        {
            ("DALA_BOSS_75e2", "UNG_942t", 2, 1),
            ("DALA_BOSS_75e5", "NEW1_040", 1, 4)
        })
        {
            var game = Enumerable.Range(1, 60).Select(seed => StartBolan(seed, history: false))
                .First(g => HK.Has(g.Player2.Hero, questId));
            var owner = game.Player2;
            var quest = owner.Hero.AppliedEnchantments.Single(e => e.Card.Id == questId);
            while (!owner.BoardZone.IsFull) H.Summon(owner, HK.Yeti);

            for (int i = 0; i < dueTurn; i++) HK.Round(game);
            H.Eq(0, HK.OnBoard(owner, bossId), "full board blocks the scheduled summon");
            H.Eq(dueTurn - 1, quest[turns], "required summon remains pending");
            H.Kill(game, owner.BoardZone.First(m => m.Card.Id == HK.Yeti));

            HK.Round(game);
            H.Eq(1, HK.OnBoard(owner, bossId), "required summon retries into the open slot");
            H.Eq(dueTurn, quest[turns], "successful summon advances the timer");

            int seed = Enumerable.Range(1, 60).First(seed => new Util.DeepCloneableRandom(seed).Next(5) == questIndex);
            game.SetRandomSeed(seed);
            H.HeroPower(game);
            H.Eq(0, quest[turns], "reissued quest starts with a fresh timer");
        }
    }
}
