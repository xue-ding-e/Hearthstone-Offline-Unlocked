using System;
using System.Linq;
using SabberStoneCore.CardSets.Client.Adventures.TombsOfTerror;
using SabberStoneCore.Config;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using static HK;

/// <summary>Tombs of Terror: the four Plague Lords — their hero cards (the phases) and their Hero Powers.</summary>
internal static class TombsPlagueLordTests
{
    private const string Warleader = "EX1_507";    // Murloc Warleader 3/3
    private const string Golem = "EX1_556";        // Harvest Golem: Deathrattle: Summon a 2/1 Damaged Golem

    [CardTest("ULD_172", "ULD_715", "ULD_715t", "ULD_718", "ULD_707")]
    private static void PlagueSpellsAffectBothBoards()
    {
        foreach (string spell in new[] { "ULD_172", "ULD_715", "ULD_718", "ULD_707" })
        {
            var game = H.NewGame();
            foreach (var owner in new[] { game.Player1, game.Player2 })
            {
                H.Summon(owner, Golem);
                H.Summon(owner, Yeti).Damage = 1;
            }
            H.Play(game, spell);
            foreach (var owner in new[] { game.Player1, game.Player2 })
            {
                if (spell == "ULD_172") H.Check(owner.BoardZone.Count == 2 && owner.BoardZone.All(m => m.Card.IsRace(Race.MURLOC)), "both boards transform into Murlocs");
                if (spell == "ULD_715") H.Check(owner.Hero.Weapon.Card.Id == "ULD_715t" && owner.Hero.Weapon.Poisonous && owner.Hero.Weapon.AttackDamage == 2 && owner.Hero.Weapon.Durability == 2, "both heroes equip a 2/2 Poisonous knife");
                if (spell == "ULD_718") H.Eq(0, owner.BoardZone.Count, "every minion dies after being silenced, including the Harvest Golem");
                if (spell == "ULD_707") H.Eq(Golem, owner.BoardZone.Single().Card.Id, "only the undamaged minion survives");
            }
        }
    }

    /// <summary>A run game against a Plague Lord with these later phases; the player's first turn, 10 Mana.</summary>
    private static Game LordGame(string hero, string power, int health, params TombsBossPhase[] phases)
    {
        string[] deck = Enumerable.Repeat(Yeti, 10).ToArray();
        var setup = new MatchSetup
        {
            PlayerHeroCardId = "HERO_08", PlayerStartHealth = 30, PlayerDeck = deck, PlayerDeckSlotCount = deck.Length,
            PlayerDeckSlots = Enumerable.Range(1, deck.Length).ToArray(),
            BossHeroCardId = hero, BossHeroPowerCardId = power, BossHealth = health, BossDeck = Enumerable.Repeat(Wisp, 10).ToArray(),
            TombsBossPhases = phases,
        };
        var game = new Game(new GameConfig
        {
            RandomSeed = 5, StartPlayer = 1, Shuffle = false, SkipMulligan = true, History = true, Logging = false,
            FillDecks = false, Player1HeroClass = CardClass.MAGE, Player2HeroClass = CardClass.SHAMAN,
            Player1Deck = deck.Select(H.Card).ToList(), Player2Deck = Enumerable.Repeat(H.Card(Wisp), 10).ToList(),
        });
        TombsTK.Setup(game, setup);
        game.StartGame();
        game.Player1.BaseMana = 10;
        game.Player1.UsedMana = 0;
        return game;
    }

    private static TombsBossPhase Phase(int health, string power) => new TombsBossPhase
    {
        HealthAtOrBelow = health, HeroPowerCardId = power, Deck = new[] { Raider, Raider, Raider }, ExtraCards = new[] { Fireball },
    };

    [CardTest("ULDA_BOSS_67h", "ULDA_BOSS_67p2", "ULDA_BOSS_67p2e", "ULDA_BOSS_67p3", "ULDA_BOSS_67t")]
    private static void TekahnsPhasesCurseAndSummonTheOldGods()
    {
        var lastPhase = Phase(100, "ULDA_BOSS_67p3");
        lastPhase.Deck = lastPhase.Deck.Concat(new[] { "ULDA_BOSS_67t" }).ToArray();
        Game game = LordGame("ULDA_BOSS_67h", "ULDA_BOSS_67p1", 201, Phase(200, "ULDA_BOSS_67p2"), lastPhase);
        H.Play(game, Moonfire, game.Player2.Hero);
        H.Eq("ULDA_BOSS_67p2", game.Player2.Hero.HeroPower.Card.Id, "the curse phase starts at 200");
        H.EndTurn(game);
        game.Player2.BaseMana = 10;
        var victim = H.Summon(game.Player1, Yeti);
        H.HeroPower(game, victim);
        H.Check(Has(victim, "ULDA_BOSS_67p2e"), "Tekahn marks the enemy minion");
        H.EndTurn(game);
        H.Eq(0, victim.Damage, "the explorer has a turn to remove the cursed minion");
        H.EndTurn(game);
        H.Eq(25, game.Player1.Hero.Health, "the curse damages the heroes when the minion survives until Tekahn's turn");
        H.EndTurn(game);
        Hurt(game.Player2.Hero, game.Player2.Hero.Health - 101);
        H.Play(game, Moonfire, game.Player2.Hero);
        H.Eq("ULDA_BOSS_67p3", game.Player2.Hero.HeroPower.Card.Id, "the pyre phase starts at 100");
        H.Check(game.Player2.BoardZone.Select(m => m.Card.Id).OrderBy(id => id).SequenceEqual(
            new[] { "OG_042", "OG_133", "OG_134", "OG_280" }), "The Final Plague summons the four Old Gods");
        H.Eq(0, InDeck(game.Player2, "ULDA_BOSS_67t"), "the final plague was consumed from the new deck");
        int health = game.Player1.Hero.Health;
        H.Play(game, Yeti);
        H.Eq(health - 4, game.Player1.Hero.Health, "Soul Pyre charges the player the cost of the played card");
    }

    [CardTest("ULDA_BOSS_39h", "ULDA_801t")]
    private static void VeshKeepsUndrawnSurprisesWhenHisPhaseChanges()
    {
        Game game = LordGame("ULDA_BOSS_39h", "ULDA_BOSS_39p2", 201, Phase(200, "ULDA_BOSS_39p3"));
        SetDeck(game.Player2, "ULDA_801t", Wisp, "ULDA_801t");
        H.Play(game, Moonfire, game.Player2.Hero);
        H.Eq(2, InDeck(game.Player2, "ULDA_801t"), "the remaining surprises move to the new phase");
        H.Eq(0, InDeck(game.Player2, Wisp), "the previous phase's ordinary deck is replaced");
    }

    [CardTest("ULDA_Explorers", "ULDA_BOSS_67d")]
    private static void TheExplorersHandTheFirstTurnToTheirChosenHero()
    {
        var setup = new MatchSetup { ScenarioId = 3432, Chapter = 5, PlayerHeroCardId = "ULDA_Explorers",
            PlayerHeroPowerCardId = "ULDA_Reno_HP1", PlayerStartHealth = 200, PlayerDeck = Array.Empty<string>(),
            BossHeroCardId = "ULDA_BOSS_67h", BossHeroPowerCardId = "ULDA_BOSS_67p1", BossHealth = 300,
            TombsFinaleParty = new[] { new TombsFinaleExplorer { Hero = "ULDA_Reno", Powers = new[] { "ULDA_Reno_HP1", "ULDA_Reno_HP2" },
                Deck = Enumerable.Repeat(Yeti, 10).ToArray() } } };
        var game = new Game(new GameConfig { RandomSeed = 5, StartPlayer = 1, Shuffle = false, SkipMulligan = true,
            History = true, Player1HeroClass = CardClass.MAGE, Player2HeroClass = CardClass.WARLOCK,
            Player1Deck = new System.Collections.Generic.List<Card>(), Player2Deck = Enumerable.Repeat(H.Card(Wisp), 10).ToList() });
        TombsTK.Setup(game, setup);
        game.StartGame();
        H.Eq("ULDA_Explorers", game.Player1.Hero.Card.Id, "the explorer team starts the Sanctum");
        game = Game.LoadSnapshot(game.SaveSnapshot());
        H.Choose(game, 0);
        game = Game.LoadSnapshot(game.SaveSnapshot());
        H.Choose(game, 1);
        H.Eq("ULDA_Reno_HP2", game.Player1.Hero.HeroPower.Card.Id, "the chosen loadout takes over");
        H.Check(game.Player1.Hero.Health == 50 && InHand(game.Player1, Yeti) == 4, "the first explorer receives a fresh opening hand");
    }

    [CardTest("ULDA_Explorers", "ULDA_Brann_HP3")]
    private static void DinoTrackingWaitsForTheNextExplorerAfterTekahnKillsBrann()
    {
        var deck = Enumerable.Repeat(Yeti, 10).ToArray();
        var setup = new MatchSetup { ScenarioId = 3432, Chapter = 5, PlayerHeroCardId = "ULDA_Explorers",
            PlayerHeroPowerCardId = "ULDA_Reno_HP1", PlayerStartHealth = 200, PlayerDeck = Array.Empty<string>(),
            BossHeroCardId = "ULDA_BOSS_67h", BossHeroPowerCardId = "ULDA_BOSS_67p1", BossHealth = 300,
            TombsFinaleParty = new[] {
                new TombsFinaleExplorer { Hero = "ULDA_Brann", Powers = new[] { "ULDA_Brann_HP3" }, Deck = deck },
                new TombsFinaleExplorer { Hero = "ULDA_Finley", Powers = new[] { "ULDA_Finley_HP1" }, Deck = deck }
            } };
        var game = new Game(new GameConfig { RandomSeed = 5, StartPlayer = 1, Shuffle = false, SkipMulligan = true,
            Player1HeroClass = CardClass.HUNTER, Player2HeroClass = CardClass.WARLOCK,
            Player1Deck = new System.Collections.Generic.List<Card>(), Player2Deck = deck.Select(H.Card).ToList() });
        TombsTK.Setup(game, setup);
        game.StartGame();
        H.Choose(game);
        var player = game.Player1;
        H.Eq("ULDA_Brann_HP3", player.Hero.HeroPower.Card.Id, "first explorer has Dino Tracking");
        H.EndTurn(game);
        game.Player2.BaseMana = 10;
        Hurt(player.Hero, 44);
        H.Play(game, Fireball, player.Hero);
        H.Check(player.Hero.IsImmune && player.Hero.Health == 1 && player.Choice == null, "Brann is rescued during Tekahn's turn");
        int deckCount = player.DeckZone.Count, handCount = player.HandZone.Count;
        H.EndTurn(game);
        H.Eq("ULDA_Finley", game.IdEntityDic[player.Choice.Choices.Single()].Card.Id, "Finley is the only offer");
        H.Eq(deckCount, player.DeckZone.Count, "Brann's deck was not drawn");
        H.Eq(handCount, player.HandZone.Count, "the relay turn drew no card while the choice was pending");
        H.Choose(game);
        H.Eq("ULDA_Finley", player.Hero.Card.Id, "Finley takes over");
        H.Check(player.Choice == null && game.Step == Step.MAIN_ACTION, "relay turn is ready to play");
    }

    [CardTest("ULDA_BOSS_67h", "ULDA_BOSS_67p3")]
    private static void TekahnDoubleCrossingCapsHealthAndSoulPyreEndsRelay()
    {
        var phase = Phase(100, "ULDA_BOSS_67p3");
        phase.Deck = Enumerable.Repeat(Yeti, 15).Append("ULDA_BOSS_67t").ToArray();
        Game game = LordGame("ULDA_BOSS_67h", "ULDA_BOSS_67p1", 300, Phase(200, "ULDA_BOSS_67p2"), phase);
        TombsFinale.Initialize(game, new[]
        {
            new TombsFinaleExplorer { Hero = "ULDA_Finley", Powers = new[] { "ULDA_Finley_HP1" }, Deck = new[] { Wisp } }
        });
        game.Player1.Hero.IsImmune = false;
        Hurt(game.Player2.Hero, 207);
        TombsBossPhases.Advance(game);
        H.Eq(93, game.Player2.Hero.Health, "double crossing preserves health");
        H.Eq(100, game.Player2.Hero.BaseHealth, "double crossing applies deepest cap");
        H.Eq(9, game.Player2.HandZone.Count, "Tekahn refills to nine");
        H.Eq("ULDA_BOSS_67p3", game.Player2.Hero.HeroPower.Card.Id, "no intermediate power");
        Hurt(game.Player1.Hero, 27);
        H.Play(game, Yeti);
        H.Eq(TombsFinaleOutcome.Loss, TombsFinale.Settle(game), "Soul Pyre bypasses an unused explorer");
        H.Check(game.Player1.Hero.Health <= 0, "explorer stays dead");
    }

    [CardTest("ULDA_Explorers", "ULDA_BOSS_67h")]
    private static void AFinaleTieDoesNotRescueEitherSide()
    {
        Game game = LordGame("ULDA_BOSS_67h", "ULDA_BOSS_67p1", 300);
        TombsFinale.Initialize(game, new[]
        {
            new TombsFinaleExplorer { Hero = "ULDA_Finley", Powers = new[] { "ULDA_Finley_HP1" }, Deck = new[] { Wisp } }
        });
        foreach (var owner in new[] { game.Player1, game.Player2 })
        {
            owner.Hero.IsImmune = false;
            owner.Hero.Damage = owner.Hero.BaseHealth;
            owner.Hero.ToBeDestroyed = true;
        }
        game.DeathProcessingAndAuraUpdate();
        H.Eq(TombsFinaleOutcome.Tie, TombsFinale.Settle(game), "simultaneous lethal is a tie");
        H.Check(game.Player1.Choice == null, "tie does not offer a substitute explorer");
    }

    [CardTest("ULDA_BOSS_67p1", "ULDA_031", "ULDA_032")]
    private static void AwakenTheFlameTransformsTheGolemAndItReturnsOnDeath()
    {
        var game = H.NewGame();
        Power(game, game.Player1, "ULDA_BOSS_67p1");
        var golem = H.Summon(game.Player1, "ULDA_031");
        var other = H.Summon(game.Player1, Yeti);
        H.HeroPower(game, golem);
        H.Kill(game, game.Player1.BoardZone.Single(m => m.Card.Id == "ULDA_032"));
        H.Eq(3, other.Damage, "the ignited golem damages other minions");
        H.Eq(1, game.Player1.BoardZone.Count(m => m.Card.Id == "ULDA_031"), "a sleeping golem replaces it");
    }

    [CardTest("ULDA_033", "ULDA_BOSS_67e2", "ULD_168e2", "ULD_168e3")]
    private static void RakanishuEmpowersPresentAndFutureLackeys()
    {
        var game = H.NewGame();
        var lackey = H.Summon(game.Player1, "DAL_614");
        var enemy = H.Summon(game.Player2, "DAL_614");
        var rakanishu = H.Play(game, "ULDA_033");
        var watcher = game.Player1.AppliedEnchantments.Single(e => e.Creator == rakanishu);
        var show = game.PowerHistory.Last.OfType<PowerHistoryShowEntity>().Single(e => e.Entity.Id == watcher.Id).Entity;
        H.Eq(CardType.ENCHANTMENT, H.Card(show.Name).Type, "the watcher has a registered enchantment definition");
        H.Eq((int)CardType.ENCHANTMENT, show.Tags[GameTag.CARDTYPE], "the watcher is shown as an enchantment");
        var next = H.Summon(game.Player1, "DAL_614");
        H.Check(lackey.AttackDamage == 4 && lackey.Health == 4 && next.AttackDamage == 4 && next.Health == 4,
            "Rakanishu empowers current and later friendly Lackeys");
        H.Eq(1, enemy.AttackDamage, "the opposing Lackey is unaffected");
        var handLackey = (Minion)H.Give(game.Player1, "DAL_614");
        H.Eq(4, handLackey.AttackDamage, "generated Lackey");
        var shuffled = (Minion)Entity.FromCard(game.Player1, H.Card("DAL_614"));
        Generic.ShuffleIntoDeck(game.Player1, game.Player1.Hero, shuffled);
        Generic.Draw(game.Player1, shuffled);
        H.Eq(4, shuffled.AttackDamage, "shuffled and drawn Lackey");
        H.EndTurn(game);
        H.Play(game, "ULD_168");
        H.Eq(4, enemy.AttackDamage, "collectible Tekahn still empowers his own side");
        H.Eq(4, H.Give(game.Player1, "DAL_614")[GameTag.ATK], "Rakanishu still watches arrivals after Tekahn is played");
        var tekahnLackey = (Minion)H.Give(game.Player2, "DAL_614");
        game.AuraUpdate();
        H.Eq(4, tekahnLackey.AttackDamage, "Tekahn still empowers later Lackeys");
    }

    [CardTest("ULDA_BOSS_37h", "ULDA_BOSS_37h2", "ULDA_BOSS_37h3", "ULDA_BOSS_38h", "ULDA_BOSS_38h2", "ULDA_BOSS_38h3",
        "ULDA_BOSS_39h", "ULDA_BOSS_39h2", "ULDA_BOSS_39h3", "ULDA_BOSS_40h", "ULDA_BOSS_40h2", "ULDA_BOSS_40h3")]
    private static void APlagueLordChangesPhaseWhenDamageTakesItBelowAThreshold()
    {
        foreach (string lord in new[] { "ULDA_BOSS_37h", "ULDA_BOSS_38h", "ULDA_BOSS_39h", "ULDA_BOSS_40h" })
            foreach (string hero in new[] { lord, lord + "2", lord + "3" })
            {
                Game game = LordGame(hero, "ULDA_BOSS_37p3", 300, Phase(200, "ULDA_BOSS_40p3"), Phase(100, "ULDA_BOSS_37p1"));
                Controller boss = game.Player2;
                H.Eq(300, boss.Hero.Health, hero + ": the Health the run gave it");
                Hurt(boss.Hero, 90);
                H.Play(game, Fireball, boss.Hero);
                H.Eq("ULDA_BOSS_37p3", boss.Hero.HeroPower.Card.Id, hero + ": above 200 Health nothing changes");
                H.Eq(0, TombsBossPhases.PhasesEntered(game), hero + ": no phase entered");
                H.Play(game, Fireball, boss.Hero);
                H.Eq(198, boss.Hero.Health, hero + ": the damage is taken");
                H.Eq("ULDA_BOSS_40p3", boss.Hero.HeroPower.Card.Id, hero + ": at 200 or less the next phase's Hero Power");
                H.Eq(200, boss.Hero.BaseHealth, "phase two maximum Health");
                H.Eq(1, TombsBossPhases.PhasesEntered(game), hero + ": one phase entered");
                H.Eq(1, InHand(boss, Fireball), hero + ": the phase's extra card is drawn");
                H.Check(boss.DeckZone.Count == 3 && InDeck(boss, Raider) == 3, hero + ": the deck is the phase's deck");
                Hurt(boss.Hero, 95);
                game.Player1.UsedMana = 0;
                H.Play(game, Fireball, boss.Hero);
                H.Eq("ULDA_BOSS_37p1", boss.Hero.HeroPower.Card.Id, hero + ": at 100 or less the last phase");
                H.Eq(100, boss.Hero.BaseHealth, "phase three maximum Health");
                H.Eq(2, TombsBossPhases.PhasesEntered(game), hero + ": two phases entered");
            }
    }

    // ------------------------------------------------------------------ Vesh, Plague Lord of Murlocs

    [CardTest("ULDA_BOSS_39p1")]
    private static void MadeOfMurlocsIsImmuneAndLosesHealthWhenAMurlocDies()
    {
        Game game = LordGame("ULDA_BOSS_39h", "ULDA_BOSS_39p1", 300, Phase(200, "ULDA_BOSS_39p2"));
        Controller boss = game.Player2;
        game.AuraUpdate();
        H.Check(boss.Hero.IsImmune, "Immune");
        H.Play(game, Fireball, H.Summon(boss, Yeti));
        H.Eq(300, boss.Hero.Health, "a minion that is no Murloc");
        H.Kill(game, H.Summon(boss, Raider));
        H.Eq(297, boss.Hero.Health, "its Murloc died: 3 Health lost");
        H.Kill(game, H.Summon(game.Player1, Raider));
        H.Eq(294, boss.Hero.Health, "the opponent's Murloc counts too");
        Hurt(boss.Hero, 93);
        H.Kill(game, H.Summon(boss, Raider));
        H.Eq(198, boss.Hero.Health, "the loss that crosses the threshold");
        H.Eq("ULDA_BOSS_39p2", boss.Hero.HeroPower.Card.Id, "it enters the next phase");
        game.AuraUpdate();
        H.Check(!boss.Hero.IsImmune, "and is no longer Immune");
        H.Kill(game, H.Summon(boss, Raider));
        H.Eq(198, boss.Hero.Health, "the replaced Hero Power no longer works");
    }

    [CardTest("ULDA_BOSS_39p2", "ULDA_BOSS_39px2")]
    private static void AshesAnewTurnsAMurlocIntoAScalyGolem()
    {
        foreach ((string id, bool anySide) in new[] { ("ULDA_BOSS_39p2", false), ("ULDA_BOSS_39px2", true) })
        {
            Game game = H.NewGame();
            H.Summon(game.Player1, Yeti);
            Minion theirs = H.Summon(game.Player2, Raider);
            Use(game, id);
            if (anySide)
            {
                H.Check(game.Player2.BoardZone.Count == 0 && OnBoard(game.Player1, "ULDA_BOSS_39m") == 1, id + ": any Murloc will do");
                continue;
            }
            H.Check(game.Player2.BoardZone.Single() == theirs && OnBoard(game.Player1, "ULDA_BOSS_39m") == 0, id + ": without a friendly Murloc nothing happens");
            H.Summon(game.Player1, Raider);
            Use(game, id);
            H.Eq(0, OnBoard(game.Player1, Raider), id + ": the friendly Murloc is destroyed");
            Minion golem = game.Player1.BoardZone.Single(m => m.Card.Id == "ULDA_BOSS_39m");
            H.Check(golem.Health == 4 && golem.HasTaunt, id + ": a Scaly Golem with Taunt");
        }
    }

    [CardTest("ULDA_BOSS_39m", "ULDA_BOSS_39me")]
    private static void ScalyGolemBuffsAllMurlocsWhenItDies()
    {
        Game game = H.NewGame();
        Minion golem = H.Summon(game.Player1, "ULDA_BOSS_39m");
        Minion mine = H.Summon(game.Player1, Raider), theirs = H.Summon(game.Player2, Raider), yeti = H.Summon(game.Player1, Yeti);
        H.Kill(game, golem);
        H.Check(mine.AttackDamage == 3 && mine.Health == 2 && Has(mine, "ULDA_BOSS_39me"), "my Murloc +1/+1");
        H.Check(theirs.AttackDamage == 3 && theirs.Health == 2, "the opponent's too");
        H.Check(yeti.AttackDamage == 4 && yeti.Health == 5, "another minion gains nothing");
    }

    [CardTest("ULDA_BOSS_39p3", "ULDA_BOSS_39px3")]
    private static void MurnadoGetsCheaperWithMurlocDeathsAndShufflesAllMinionsAway()
    {
        foreach (string id in new[] { "ULDA_BOSS_39p3", "ULDA_BOSS_39px3" })
        {
            Game game = H.NewGame();
            HeroPower power = Power(game, game.Player1, id);
            int full = power.Cost;
            H.Eq(H.Card(id).Cost, full, id + ": its printed Cost");
            H.Kill(game, H.Summon(game.Player1, Yeti));
            H.Eq(full, power.Cost, id + ": a minion that is no Murloc");
            for (int i = 0; i < 3; i++) H.Kill(game, H.Summon(game.Player1, Raider));
            for (int i = 0; i < 3; i++) H.Kill(game, H.Summon(game.Player2, Raider));
            H.Eq(full - 6, power.Cost, id + ": (1) less for each Murloc that died");
            SetDeck(game.Player1);
            H.Summon(game.Player1, Yeti);
            H.Summon(game.Player2, Raptor);
            H.HeroPower(game);
            H.Eq(0, game.Player1.BoardZone.Count + game.Player2.BoardZone.Count, id + ": no minion is left");
            H.Check(InDeck(game.Player1, Yeti) == 1 && InDeck(game.Player1, Raptor) == 1, id + ": they are in its deck");
            H.Eq(full, power.Cost, id + ": the Cost starts over");
        }
    }

    // ------------------------------------------------------------------ K'zrath, Plague Lord of Madness

    [CardTest("ULDA_BOSS_38p2", "ULDA_BOSS_38p2e1")]
    private static void SystematicBetrayalRotatesTheMinionsAndBuffsTheOnesThatSwitchSides()
    {
        Game game = H.NewGame();
        Minion a = H.Summon(game.Player1, Yeti), b = H.Summon(game.Player1, Raptor);
        Minion c = H.Summon(game.Player2, Wisp), d = H.Summon(game.Player2, Raider);
        var mine = H.Summon(game.Player1, "UNG_829t2");
        var theirs = H.Summon(game.Player2, "UNG_829t2");
        game.Player2.BoardZone.Remove(theirs);
        game.Player2.BoardZone.Add(theirs, 0);
        Use(game, "ULDA_BOSS_38p2");
        H.Check(game.Player1.BoardZone.Interactable.SequenceEqual(new[] { c, a }) && mine.Controller == game.Player1,
            "the opponent's left-most minion comes to my left end");
        H.Check(game.Player2.BoardZone.Interactable.SequenceEqual(new[] { d, b }) && theirs.Controller == game.Player2,
            "my right-most minion goes to their right end");
        H.Check(b.AttackDamage == 4 && b.Health == 3 && c.AttackDamage == 2 && c.Health == 2, "those two gain +1/+1");
        H.Check(a.AttackDamage == 4 && a.Health == 5 && d.AttackDamage == 2 && d.Health == 1, "the others do not");
        H.Check(b.Controller == game.Player2 && c.Controller == game.Player1, "they changed sides");
    }

    [CardTest("ULDA_BOSS_38p1", "ULDA_BOSS_38px1")]
    private static void EvokePanicMakesTheLowestHealthMinionAttackANeighbour()
    {
        Game game = H.NewGame();
        Minion left = H.Summon(game.Player1, Yeti), weak = H.Summon(game.Player1, Wisp), right = H.Summon(game.Player1, Yeti);
        H.Summon(game.Player2, Yeti);
        Use(game, "ULDA_BOSS_38p1");
        H.Check(!game.Player1.BoardZone.Contains(weak), "the 1-Health minion attacked a neighbour and died");
        H.Eq(1, left.Damage + right.Damage, "one of its neighbours was hit");

        game = H.NewGame();
        Minion mine = H.Summon(game.Player1, Wisp);
        Minion theirYeti = H.Summon(game.Player2, Yeti), theirWeak = H.Summon(game.Player2, Raptor);
        Use(game, "ULDA_BOSS_38px1");
        H.Check(game.Player1.BoardZone.Single() == mine, "Heroic: my own minions are left alone");
        H.Check(!game.Player2.BoardZone.Contains(theirWeak) && theirYeti.Damage == 3, "the enemy's lowest-Health minion attacked its neighbour");
    }

    [CardTest("ULDA_BOSS_38p3", "ULDA_BOSS_38px3")]
    private static void MurmursOfMortalityPunishesTheEnemyWhenAFriendlyMinionDies()
    {
        Game game = H.NewGame();
        Power(game, game.Player1, "ULDA_BOSS_38p3");
        Minion yeti = H.Summon(game.Player2, Yeti);
        H.Kill(game, H.Summon(game.Player2, Wisp));
        H.Eq(5, yeti.Health, "an enemy minion's death does nothing");
        H.Kill(game, H.Summon(game.Player1, Wisp));
        H.Eq(1, yeti.Health, "a friendly minion died: an enemy minion is brought to 1 Health");

        game = H.NewGame();
        Power(game, game.Player1, "ULDA_BOSS_38px3");
        H.Summon(game.Player2, Yeti);
        H.Kill(game, H.Summon(game.Player1, Wisp));
        H.Eq(0, game.Player2.BoardZone.Count, "Heroic: an enemy minion is destroyed");
    }

    // ------------------------------------------------------------------ Xatma, Plague Lord of Death

    [CardTest("ULDA_BOSS_37p1")]
    private static void ForebodingFateTriggersAFriendlyDeathrattle()
    {
        Game game = H.NewGame();
        Minion golem = H.Summon(game.Player1, Golem), yeti = H.Summon(game.Player1, Yeti), theirs = H.Summon(game.Player2, Golem);
        HeroPower power = Power(game, game.Player1, "ULDA_BOSS_37p1");
        H.Check(power.ValidPlayTargets.Contains(golem), "a friendly minion with a Deathrattle");
        H.Check(!power.ValidPlayTargets.Contains(yeti) && !power.ValidPlayTargets.Contains(theirs), "nothing else");
        H.HeroPower(game, golem);
        H.Eq(1, OnBoard(game.Player1, "skele21"), "its Deathrattle summoned a Damaged Golem");
        H.Check(game.Player1.BoardZone.Contains(golem), "the minion itself lives");

        H.Play(game, "EX1_158");
        H.Check(power.ValidPlayTargets.Contains(yeti), "a minion with only a granted Deathrattle is eligible");
        power.IsExhausted = false;
        H.HeroPower(game, yeti);
        H.Eq(1, OnBoard(game.Player1, "EX1_158t"), "the granted Deathrattle summoned a Treant");
        H.Check(game.Player1.BoardZone.Contains(yeti), "activating the grant leaves its bearer alive");
    }

    [CardTest("ULDA_BOSS_37p2")]
    private static void DeathsEmbraceGivesRebornToEachPlayersFirstDeathOfATurn()
    {
        Game game = H.NewGame();
        Power(game, game.Player1, "ULDA_BOSS_37p2");
        H.Kill(game, H.Summon(game.Player1, Yeti));
        Minion back = game.Player1.BoardZone.Single();
        H.Check(back.Card.Id == Yeti && back.Health == 1, "my first minion to die this turn came back with 1 Health");
        H.Kill(game, back);
        H.Eq(0, game.Player1.BoardZone.Count, "my second did not");
        H.Kill(game, H.Summon(game.Player2, Raptor));
        H.Eq(1, OnBoard(game.Player2, Raptor), "the opponent's first came back too");
        Round(game);
        H.Kill(game, H.Summon(game.Player1, Raptor));
        H.Eq(1, OnBoard(game.Player1, Raptor), "a new turn: the first death comes back again");
    }

    [CardTest("ULDA_BOSS_37p3", "ULDA_BOSS_37px3", "ULDA_BOSS_37t")]
    private static void DeathsGazeDamagesAllMinionsAndRewardsAKill()
    {
        foreach (string id in new[] { "ULDA_BOSS_37p3", "ULDA_BOSS_37px3" })
        {
            Game game = H.NewGame();
            Minion mine = H.Summon(game.Player1, Yeti), theirs = H.Summon(game.Player2, Yeti);
            Use(game, id);
            H.Check(mine.Damage == 1 && theirs.Damage == 1, id + ": 1 damage to all minions");
            H.Eq(0, game.Player1.HandZone.Count, id + ": nothing died: no card");
            H.Summon(game.Player2, Wisp);
            Use(game, id);
            IPlayable demise = game.Player1.HandZone.Single();
            H.Eq("ULDA_BOSS_37t", demise.Card.Id, id + ": a minion died: an Untimely Demise");
            H.Play(game, demise);
            H.Eq(27, game.Player2.Hero.Health, id + ": 3 damage to the enemy hero");
            H.Eq(0, game.Player2.BoardZone.Count, id + ": and to the enemy minions");
            H.Check(mine.Damage == 2 && game.Player1.Hero.Health == 30, id + ": not to its own side");
        }
    }

    // ------------------------------------------------------------------ Icarax, Plague Lord of Wrath

    [CardTest("ULDA_BOSS_40p1", "ULDA_BOSS_40p1e1")]
    private static void CommandingScreamKeepsYourMinionsAliveThisTurn()
    {
        Game game = H.NewGame();
        Minion mine = H.Summon(game.Player1, Yeti), theirs = H.Summon(game.Player2, Yeti);
        Use(game, "ULDA_BOSS_40p1");
        H.Check(Has(mine, "ULDA_BOSS_40p1e1") && !Has(theirs, "ULDA_BOSS_40p1e1"), "my minions only");
        H.Play(game, Fireball, mine);
        H.Check(game.Player1.BoardZone.Contains(mine) && mine.Health == 1, "lethal damage leaves it at 1 Health");
        H.Play(game, Fireball, theirs);
        H.Eq(0, game.Player2.BoardZone.Count, "the opponent's minion dies as usual");
        Round(game);
        H.Play(game, Moonfire, mine);
        H.Eq(0, game.Player1.BoardZone.Count, "the next turn it can die again");
    }

    [CardTest("ULDA_BOSS_40p2", "ULDA_BOSS_40px2")]
    private static void WrathSmashDestroysADamagedMinionAndCostsMoreForEachOne()
    {
        foreach (string id in new[] { "ULDA_BOSS_40p2", "ULDA_BOSS_40px2" })
        {
            Game game = H.NewGame();
            Minion mine = H.Summon(game.Player1, Yeti), theirs = H.Summon(game.Player2, Yeti), whole = H.Summon(game.Player2, Yeti);
            HeroPower power = Power(game, game.Player1, id);
            game.AuraUpdate();
            int printed = H.Card(id).Cost;
            H.Eq(printed, power.Cost, id + ": no damaged minion");
            Hurt(mine, 1);
            Hurt(theirs, 1);
            game.AuraUpdate();
            H.Eq(printed + 2, power.Cost, id + ": (1) more for each damaged minion");
            H.Check(power.ValidPlayTargets.Contains(theirs) && power.ValidPlayTargets.Contains(mine) && !power.ValidPlayTargets.Contains(whole),
                id + ": a damaged minion only");
            H.HeroPower(game, theirs);
            H.Check(game.Player2.BoardZone.Single() == whole, id + ": it is destroyed");
            H.Eq(10 - printed - 2, game.Player1.RemainingMana, id + ": the higher Cost was paid");
        }
    }

    [CardTest("ULDA_BOSS_40p3", "ULDA_BOSS_40p3e")]
    private static void HandOfDefianceSwapsAttackAndHealth()
    {
        Game game = H.NewGame();
        Minion yeti = H.Summon(game.Player2, Yeti);
        Use(game, "ULDA_BOSS_40p3", yeti);
        H.Check(yeti.AttackDamage == 5 && yeti.Health == 4, "4/5 becomes 5/4");
        H.Check(Has(yeti, "ULDA_BOSS_40p3e"), "the swap is recorded on the minion");
    }
}
