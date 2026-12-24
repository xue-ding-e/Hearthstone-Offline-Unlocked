using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Tasks.PlayerTasks;

internal static class TurnLimitProof
{
    /// <summary>Retail turn limit: turn 89 is the last; at the start of turn 90 both heroes explode and the game is a draw.</summary>
    [GroupProof("turn-limit")]
    internal static void TurnLimit()
    {
        var game = new Game(new GameConfig { StartPlayer = 1, RandomSeed = 73, Shuffle = false, SkipMulligan = true,
            History = true, Logging = false, Player1HeroClass = CardClass.MAGE, Player2HeroClass = CardClass.MAGE,
            Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList(),
            Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList() });
        game.StartGame();
        // Survive fatigue to the limit: 45 fatigue draws cost 1035 Health.
        foreach (var owner in new[] { game.Player1, game.Player2 }) owner.Hero.Armor = 2000;
        while (game.Turn < Game.MaxTurns)
            Core2026Proof.Check(game.Process(EndTurnTask.Any(game.CurrentPlayer)), $"turn limit: end turn {game.Turn}");
        Core2026Proof.Check(game.Turn == Game.MaxTurns && game.State == State.RUNNING && game.Step == Step.MAIN_ACTION
            && game.CurrentPlayer == game.Player1, "turn limit: turn 89 starts for the first player");
        Core2026Proof.Check(game.CurrentPlayer.Options().Any(task => task.PlayerTaskType == PlayerTaskType.PLAY_CARD),
            "turn limit: turn 89 is playable");
        var lethal = game.CloneExact(history: true);
        lethal.Player2.Hero.Armor = 0;
        lethal.Player2.Hero.Damage = lethal.Player2.Hero.BaseHealth - 2;
        Core2026Proof.Summon(lethal.Player1, "EX1_249"); // Baron Geddon deals 2 at end of turn.
        Core2026Proof.Check(lethal.Process(EndTurnTask.Any(lethal.CurrentPlayer)), "turn limit: end turn 89 with lethal");
        Core2026Proof.Check(lethal.State == State.COMPLETE && lethal.Turn == Game.MaxTurns
            && lethal.Player1.PlayState == PlayState.WON && lethal.Player2.PlayState == PlayState.LOST,
            "turn limit: end-of-turn lethal ends at turn 89 with the winner intact");
        var second = game.Player2;
        second.BaseMana = 5; // below the cap, so a mana crystal gain would show
        int hand = second.HandZone.Count, deck = second.DeckZone.Count, fatigue = second.Hero.Fatigue,
            crystals = second.BaseMana;
        Core2026Proof.Check(game.Process(EndTurnTask.Any(game.CurrentPlayer)), "turn limit: end turn 89");
        Core2026Proof.Check(game.State == State.COMPLETE && game.Turn == Game.MaxTurns + 1,
            "turn limit: the game ends at the start of turn 90");
        Core2026Proof.Check(game.Player1.PlayState == PlayState.TIED && game.Player2.PlayState == PlayState.TIED,
            "turn limit: turn 90 is a draw");
        Core2026Proof.Check(second.HandZone.Count == hand && second.DeckZone.Count == deck && second.Hero.Fatigue == fatigue
            && second.BaseMana == crystals, "turn limit: turn 90 gains no mana crystal and draws no card");
        Console.WriteLine("PASS turn limit: turn 89 plays, turn 90 is a draw");
    }
}
