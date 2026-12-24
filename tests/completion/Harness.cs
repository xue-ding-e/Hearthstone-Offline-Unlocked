using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Model.RandomPools;
using SabberStoneCore.Tasks.PlayerTasks;

/// <summary>Marks a scenario that proves the listed cards. The runner finds every such method by reflection.</summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
internal sealed class CardTestAttribute : Attribute
{
    public string[] Ids { get; }
    public CardTestAttribute(params string[] ids) { Ids = ids; }
}

/// <summary>Shared scenario helpers. A scenario builds its own game, so scenarios never share state.</summary>
internal static class H
{
    public const string Filler = "CS2_182";       // Chillwind Yeti 4/5, no text
    public const string Dummy = "CS2_168";        // Murloc Raider 2/1, no text

    public static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    public static void Eq<T>(T expected, T actual, string what)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new Exception($"{what}: expected {expected}, got {actual}");
    }

    /// <summary>
    /// A game on player 1's turn with 10 mana each, empty hands and boards, heroes at 30, unshuffled decks.
    /// Decks default to 30 Chillwind Yetis; pass card IDs (top of the deck first) to script the draws.
    /// </summary>
    public static Game NewGame(CardClass p1 = CardClass.MAGE, CardClass p2 = CardClass.WARRIOR, int seed = 7,
        IEnumerable<string> deck1 = null, IEnumerable<string> deck2 = null, bool enableCorpses = false,
        string hero2 = null, GenerationFormat poolFormat = GenerationFormat.Standard, bool draftedDecks = false, bool history = true)
    {
        // With Shuffle off the engine keeps the list order: the first ID is the first draw.
        List<Card> Deck(IEnumerable<string> ids) => (ids ?? Enumerable.Repeat(Filler, 30)).Select(Card).ToList();
        var game = new Game(new GameConfig
        {
            StartPlayer = 1,
            Player1HeroClass = p1,
            Player2HeroClass = p2,
            Player2HeroCard = hero2 == null ? null : Card(hero2),
            PoolFormat = poolFormat,
            FormatType = poolFormat == GenerationFormat.Wild ? FormatType.FT_WILD : FormatType.FT_STANDARD,
            DraftedDecks = draftedDecks,
            Player1Deck = Deck(deck1),
            Player2Deck = Deck(deck2),
            FillDecks = false,
            EnableCorpses = enableCorpses,
            Shuffle = false,
            History = history,
            Logging = false,
            SkipMulligan = true,
            RandomSeed = seed
        });
        game.StartGame();
        foreach (Controller player in new[] { game.Player1, game.Player2 })
        {
            foreach (IPlayable card in player.HandZone.ToArray()) player.HandZone.Remove(card);
            player.BaseMana = 10;
            player.UsedMana = 0;
        }
        return game;
    }

    public static Card Card(string id) => Cards.FromId(id) ?? throw new Exception("unknown card " + id);

    public static bool InClass(Game game, Card card, CardClass cardClass)
    {
        var pool = MatchRandomPool.For(game, PoolDestination.Hand);
        return pool.Legacy ? card.Class == cardClass : pool.InClass(card, cardClass);
    }

    /// <summary>Puts a new copy of the card into the player's hand.</summary>
    public static IPlayable Give(Controller player, string id) => Entity.FromCard(player, Card(id), zone: player.HandZone);

    /// <summary>Puts a new copy of the card on top of the player's deck (it is the next draw).</summary>
    public static IPlayable Top(Controller player, string id)
    {
        IPlayable entity = Entity.FromCard(player, Card(id));
        player.DeckZone.Add(entity);
        return entity;
    }

    /// <summary>Summons a minion straight onto the board (no Battlecry), ready to attack.</summary>
    public static Minion Summon(Controller player, string id)
    {
        var minion = (Minion)Entity.FromCard(player, Card(id), zone: player.BoardZone);
        minion.IsExhausted = false;
        player.Game.AuraUpdate();
        return minion;
    }

    /// <summary>Plays a card from hand and fails the scenario when the engine rejects the play.</summary>
    public static void Play(Game game, IPlayable card, ICharacter target = null, int chooseOne = 0, int position = -1)
    {
        Controller player = card.Controller;
        Check(game.CurrentPlayer == player, "not the turn of the card's owner: " + card.Card.Id);
        Check(game.Process(PlayCardTask.Any(player, card, target, position, chooseOne)),
            "engine rejected the play of " + card.Card.Id);
    }

    /// <summary>Gives the card to the current player and plays it.</summary>
    public static IPlayable Play(Game game, string id, ICharacter target = null, int chooseOne = 0, int position = -1)
    {
        IPlayable card = Give(game.CurrentPlayer, id);
        Play(game, card, target, chooseOne, position);
        return card;
    }

    /// <summary>True when the current player may play this card (optionally on this target).</summary>
    public static bool CanPlay(Game game, IPlayable card, ICharacter target = null)
    {
        Controller player = game.CurrentPlayer;
        var options = player.Options();
        if (card is HeroPower)
            return options.OfType<HeroPowerTask>().Any(option => (option.Source ?? player.Hero.HeroPower) == card
                && (target == null || option.Target == target));
        return options.OfType<PlayCardTask>().Any(option => option.Source == card
            && (target == null || option.Target == target));
    }

    public static void Attack(Game game, ICharacter attacker, ICharacter defender)
    {
        Controller player = attacker.Controller;
        PlayerTask task = attacker is Hero
            ? HeroAttackTask.Any(player, defender)
            : (PlayerTask)MinionAttackTask.Any(player, (IPlayable)attacker, defender);
        Check(game.Process(task), "engine rejected the attack of " + attacker.Card.Id);
    }

    public static void HeroPower(Game game, ICharacter target = null, int chooseOne = 0) =>
        Check(game.Process(HeroPowerTask.Any(game.CurrentPlayer, target, chooseOne)), "engine rejected the hero power");

    public static void EndTurn(Game game) =>
        Check(game.Process(EndTurnTask.Any(game.CurrentPlayer)), "engine rejected end of turn");

    /// <summary>Answers the pending choice (Discover, Adapt, ...) with the offered card at this index.</summary>
    public static void Choose(Game game, int index = 0)
    {
        Controller player = game.Player1.Choice != null ? game.Player1 : game.Player2;
        Check(player.Choice != null, "no pending choice");
        int pick = player.Choice.Choices[index];
        if (game.Process(ChooseTask.Pick(player, pick))) return;
        // A suspended effect recipe (Dredge, a mid-effect target) takes its answer through the decision API.
        var pending = game.GetPendingDecisions().FirstOrDefault(d => d.ControllerId == player.Id
            && d.Kind != SabberStoneCore.Model.Decisions.DecisionKind.Options);
        Check(pending != null, "engine rejected the choice");
        Check(game.TryAnswer(new SabberStoneCore.Model.Decisions.DecisionAnswer(pending.Id, pending.ControllerId, new[] { pick }), out string error),
            "engine rejected the choice: " + error);
    }

    /// <summary>Deals lethal damage directly (no damage triggers) and runs death processing, so Deathrattle and Reborn happen.</summary>
    public static void Kill(Game game, params Minion[] minions)
    {
        foreach (Minion minion in minions) minion.Damage = minion.BaseHealth;
        game.DeathProcessingAndAuraUpdate();
    }

    /// <summary>The copy and the original keep playing the same way: an exact clone must not throw.</summary>
    public static void CloneCheck(Game game) => Check(game.CloneExact() != null, "clone failed");
}
