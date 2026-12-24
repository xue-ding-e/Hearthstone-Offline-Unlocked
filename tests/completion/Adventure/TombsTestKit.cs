using System;
using System.Collections.Generic;
using SabberStoneCore.Actions;
using SabberStoneCore.CardSets.Client.Adventures.SharedAdventure;
using System.Linq;
using SabberStoneCore.CardSets.Client.Adventures.TombsOfTerror;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;

/// <summary>Tombs of Terror test helpers: a game of a run, set up as the adventure sets it up.</summary>
internal static class TombsTK
{
    /// <summary>A run game on the player's first turn with 10 Mana: the run deck (slots 1..n), an opponent with a deck of Wisps.
    /// Cards the adventure draws at the start of a game are in hand.</summary>
    internal static Game Run(IEnumerable<string> deck = null, string boss = "ULDA_BOSS_07h", string power = "ULDA_BOSS_07p", int bossHealth = 30,
        int bossesDefeated = 0, int chapter = 1, bool tavernUpgraded = false, IEnumerable<string> passives = null, string twist = null, int seed = 5, bool skipMulligan = true, string hero = "HERO_08")
    {
        string[] cards = (deck ?? Enumerable.Repeat(HK.Yeti, 10)).ToArray();
        string[] buffs = (passives ?? Enumerable.Empty<string>()).ToArray();
        var setup = new MatchSetup
        {
            PlayerHeroCardId = hero, PlayerStartHealth = 30, PlayerDeck = cards, PlayerDeckSlotCount = cards.Length + buffs.Length,
            PlayerDeckSlots = Enumerable.Range(1, cards.Length).ToArray(),
            PlayerPassives = buffs, PlayerPassiveSlots = Enumerable.Range(cards.Length + 1, buffs.Length).ToArray(),
            BossHeroCardId = boss, BossHeroPowerCardId = power, BossHealth = bossHealth, BossDeck = Enumerable.Repeat(HK.Wisp, 10).ToArray(),
            BossesDefeated = bossesDefeated, Chapter = chapter, TavernUpgraded = tavernUpgraded, PlotTwistCardId = twist,
        };
        var game = new Game(new GameConfig
        {
            RandomSeed = seed, StartPlayer = 1, Shuffle = false, SkipMulligan = skipMulligan, History = true, Logging = false,
            FillDecks = false, Player1HeroClass = CardClass.MAGE, Player2HeroClass = CardClass.SHAMAN,
            Player1Deck = cards.Select(H.Card).ToList(), Player2Deck = Enumerable.Repeat(H.Card(HK.Wisp), 10).ToList(),
        });
        TombsTK.Setup(game, setup);
        game.StartGame();
        game.Player1.BaseMana = 10;
        game.Player1.UsedMana = 0;
        return game;
    }

    /// <summary>What the game changes about the run so far, as "Kind/Slot/CardId/Amount".</summary>
    internal static string[] Edits(Game game) =>
        RunDeckRules.EditsOf(game.Player1).Select(e => e.Kind + "/" + e.Slot + "/" + e.Card?.Id + "/0").ToArray();

    internal static int Slot(IPlayable card) => RunDeckRules.Slot(card.Game.Player1, card);

    internal static void Setup(Game game, MatchSetup setup)
    {
        static void SetHero(Controller owner, string hero, string power, int health)
        {
            owner.AddHeroAndPower(H.Card(hero), power == null ? null : H.Card(power));
            owner.Hero.BaseHealth = health;
            AdventureHeroPowers.Activate(owner);
        }
        SetHero(game.Player1, setup.PlayerHeroCardId, setup.PlayerHeroPowerCardId, setup.PlayerStartHealth);
        SetHero(game.Player2, setup.BossHeroCardId, setup.BossHeroPowerCardId, setup.BossHealth);
        if (setup.PlayerDeckSlots != null)
            RunDeckRules.InitializeSlots(game.Player1, game.Player1.DeckZone.Reverse()
                .Zip(setup.PlayerDeckSlots, (card, slot) => (card, slot)).ToArray(), setup.PlayerDeckSlotCount);
        TombsRules.InstallRun(game, setup.BossesDefeated, setup.TavernUpgraded);
        TombsBossPhases.Install(game.Player2, setup.TombsBossPhases);
        if (setup.TombsFinaleParty != null) TombsFinale.Initialize(game, setup.TombsFinaleParty);
        if (setup.PlotTwistCardId != null) StartOfGameRules.AddLoadout(game.Player1, new[] { setup.PlotTwistCardId });
        StartOfGameRules.AddLoadout(game.Player1, setup.PlayerPassives);
    }

    /// <summary>The player's hand card of this id (the first one).</summary>
    internal static IPlayable Held(Controller p, string id) => p.HandZone.First(c => c.Card.Id == id);
}

internal sealed class MatchSetup
{
    internal string PlayerHeroCardId, PlayerHeroPowerCardId, BossHeroCardId, BossHeroPowerCardId, PlotTwistCardId;
    internal int PlayerStartHealth, BossHealth, BossesDefeated, PlayerDeckSlotCount, Chapter, ScenarioId;
    internal bool TavernUpgraded, IsTavern;
    internal string[] PlayerDeck, PlayerPassives, BossDeck;
    internal int[] PlayerDeckSlots, PlayerPassiveSlots;
    internal TombsBossPhase[] TombsBossPhases;
    internal TombsFinaleExplorer[] TombsFinaleParty;
}
