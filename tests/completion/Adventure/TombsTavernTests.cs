using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Tasks.PlayerTasks;
using SabberStoneCore.CardSets.Client.Adventures.TombsOfTerror;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.RandomPools;
using SabberStoneCore.Model.Entities;
using static HK;

/// <summary>Tombs of Terror: the chapter twists, and Bazaar Bob's tavern in a run game the adventure sets up.</summary>
internal static class TombsTavernTests
{
    private const string Golem = "CS2_186"; // War Golem 7/7
    private const string Frostbolt = "CS2_024";

    // Ten starter cards (slots 1-10) and one card added later (slot 11). All eleven stay in the deck until the host places minions.
    private static readonly string[] RunDeck = { Fireball, Moonfire, Frostbolt, Bolt, Yeti, Raptor, Wisp, Raider, Yeti, Raptor, Golem };

    private static readonly string[] TavernSpells =
    {
        "DALA_912", "DALA_902", "ULDA_911", "DALA_909", "DALA_904", "ULDA_912", "DALA_907", "DALA_905", "DALA_906", "DALA_903", "DALA_913", "DALA_908",
        "DALA_910", "DALA_914", "ULDA_601", "ULDA_604", "ULDA_038", "ULDA_605", "ULDA_603", "ULDA_019", "ULDA_602", "ULDA_608", "ULDA_606",
    };
    private static readonly string[] VipSpells = { "ULDA_504", "ULDA_024", "ULDA_607" };

    /// <summary>A tavern game with Bazaar Bob: the run deck, the player's first turn under way, enough gold for any spell.</summary>
    private static Game Tavern(int bossesDefeated = 3, bool vip = false, string hero = "HERO_08", string power = null,
        int seed = 11, bool gold = true, string[] runDeck = null)
    {
        runDeck ??= RunDeck;
        var setup = new MatchSetup
        {
            IsTavern = true, PlayerHeroCardId = hero, PlayerHeroPowerCardId = power, PlayerStartHealth = 20, PlayerDeck = runDeck,
            PlayerDeckSlotCount = runDeck.Length, PlayerDeckSlots = Enumerable.Range(1, runDeck.Length).ToArray(),
            BossHeroCardId = "ULDA_BOSS_99h", BossHeroPowerCardId = "CS2_034", BossHealth = 40, BossDeck = Enumerable.Repeat(Wisp, 5).ToArray(),
            BossesDefeated = bossesDefeated, TavernUpgraded = vip,
        };
        var game = new Game(new GameConfig
        {
            RandomSeed = seed, StartPlayer = 1, Shuffle = false, SkipMulligan = true, History = true, Logging = false,
            FillDecks = false, Player1HeroClass = CardClass.MAGE, Player2HeroClass = CardClass.MAGE,
            Player1Deck = runDeck.Select(H.Card).ToList(), Player2Deck = Enumerable.Repeat(H.Card(Wisp), 5).ToList(),
        });
        TombsTK.Setup(game, setup);
        game.StartGame();
        if (gold) game.Player1.BaseMana = 10;
        return game;
    }

    private static IPlayable Spell(Game game, string id)
    {
        IPlayable card = H.Give(game.Player1, id);
        game.Player1.UsedMana = 0;
        return card;
    }

    private static string Joined(Game game) => string.Join(" ", TombsTK.Edits(game));

    [CardTest("ULDA_034")]
    private static void AdventureCardsStayOutOfMatchPools()
    {
        H.Check(Cards.All.Where(c => c.Id.StartsWith("ULDA_", StringComparison.Ordinal)).All(c => !c.Collectible),
            "Arena's collectible eligibility rejects all Tombs definitions");
        foreach (var format in new[] { GenerationFormat.Standard, GenerationFormat.Wild })
            foreach (bool drafted in new[] { false, true })
            {
                Game game = H.NewGame(poolFormat: format, draftedDecks: drafted);
                var scope = format == GenerationFormat.Wild ? PoolScope.Wild : PoolScope.Standard;
                H.Check(OfflineCardPools.Candidates(game, game.Player1.HeroClass, new OfflinePoolFilter(scope),
                    H.Card(Fireball).AssetId).All(c => !c.Id.StartsWith("ULDA_", StringComparison.Ordinal)),
                    "definition-based Discover pools exclude Tombs cards");
                foreach (var destination in new[] { PoolDestination.Hand, PoolDestination.Deck, PoolDestination.Summon })
                    H.Check(MatchRandomPool.For(game, destination).All.All(c => !c.Id.StartsWith("ULDA_", StringComparison.Ordinal)),
                        "ordinary random generation and Discover exclude Tombs cards");
            }
    }

    // ------------------------------------------------------------------ the twists

    [CardTest("ULDA_801", "ULDA_801t")]
    private static void PlagueOfMurlocsShufflesSurprisesIntoBothDecks()
    {
        for (int fight = 1; fight <= 8; fight++)
        {
            Game game = TombsTK.Run(twist: "ULDA_801", bossesDefeated: fight - 1, skipMulligan: false);
            if (fight == 8) game = Game.LoadSnapshot(game.SaveSnapshot());
            int Surprises(Controller player) => game.IdEntityDic.Values.Count(p => p.Card.Id == "ULDA_801t" && p.Controller == player);
            foreach (var player in new[] { game.Player1, game.Player2 })
            {
                H.Eq(0, Surprises(game.Player1) + Surprises(game.Player2), "no Surprises while a mulligan is pending");
                H.Check(game.Process(ChooseTask.Mulligan(player, new List<int>())), "exchange all opening cards");
                H.Eq(0, InHand(player, "ULDA_801t"), "no Surprises in the replacement hand");
            }
            game.MainBegin();
            H.Eq(fight, Surprises(game.Player1), "one batch for the explorer in fight " + fight);
            H.Eq(fight, Surprises(game.Player2), "one batch for the boss in fight " + fight);
        }
    }

    [CardTest("ULDA_801t")]
    private static void SurpriseWaitsThroughBothMulligans()
    {
        const string surprise = "ULDA_801t";
        var deck = new[] { surprise, Yeti, Yeti, Yeti, Yeti, Yeti }.Select(H.Card).ToList();
        var game = new Game(new GameConfig {
            StartPlayer = 1, Shuffle = false, FillDecks = false, SkipMulligan = false, History = true, RandomSeed = 5,
            Player1HeroClass = CardClass.MAGE, Player2HeroClass = CardClass.MAGE,
            Player1Deck = deck.ToList(), Player2Deck = deck.ToList(),
        });
        game.StartGame();
        foreach (var player in new[] { game.Player1, game.Player2 })
        {
            H.Eq(1, InDeck(player, surprise), "the opening deal leaves Surprise in the deck");
            H.Eq(0, player.BoardZone.Count, "no opening summons");
            H.Eq(player == game.FirstPlayer ? 3 : 4, InHand(player, Yeti), "full opening hand");
            SetDeck(player, surprise, Raptor);
        }
        foreach (var player in new[] { game.Player1, game.Player2 })
        {
            int replaced = player.HandZone.First(c => c.Card.Id == Yeti).Id;
            var keep = player.HandZone.Where(c => c.Id != replaced).Select(c => c.Id).ToList();
            H.Check(game.Process(ChooseTask.Mulligan(player, keep)), "mulligan accepted");
            H.Eq(1, InHand(player, Raptor), "the eligible replacement behind Surprise is dealt");
            H.Eq(0, InHand(player, surprise), "no Surprise in the replacement hand");
        }
        H.Eq(1, InDeck(game.Player2, surprise), "the second seat's Surprise waits for gameplay");
        H.Eq(0, game.Player2.BoardZone.Count, "no summons from exchanging a card");
    }

    [CardTest("ULDA_801t")]
    private static void SurpriseScalesOnTheSharedTurnCounter()
    {
        foreach (var (turn, count, maxCost) in new[] { (1,1,0), (2,1,0), (3,1,1), (4,1,1), (10,1,4), (11,2,5), (12,2,5), (20,2,9), (21,3,10), (31,4,15) })
        {
            bool sawHigherCost = false;
            for (int seed = 0; seed < 24; seed++)
            {
                var game = H.NewGame(seed: seed);
                game.Turn = turn;
                var owner = seed % 2 == 0 ? game.Player1 : game.Player2;
                SetDeck(owner, "ULDA_801t", Yeti);
                Generic.Draw(owner);
                H.Eq(count, owner.BoardZone.Count, "quantity at turn " + turn);
                H.Check(owner.BoardZone.All(m => m.IsRace(Race.MURLOC) && m.Card.Cost <= maxCost), "cost ceiling at turn " + turn);
                if (maxCost == 0) H.Eq(1, OnBoard(owner, "LOEA10_3"), "the first draw summons Tinyfin");
                sawHigherCost |= owner.BoardZone.Any(m => m.Card.Cost > 0);
                H.Eq(0, InHand(owner, "ULDA_801t"), "the drawn spell leaves the hand");
                H.Eq(0, owner.Opponent.BoardZone.Count, "only the drawing seat summons");
            }
            if (maxCost > 0) H.Check(sawHigherCost, "higher-cost Murlocs enter the pool at turn " + turn);
        }
        var crowded = H.NewGame();
        crowded.Turn = 31;
        for (int i = 0; i < 6; i++) H.Summon(crowded.Player1, Wisp);
        SetDeck(crowded.Player1, "ULDA_801t", "ULDA_801t", Yeti);
        Generic.Draw(crowded.Player1);
        Generic.Draw(crowded.Player1);
        H.Eq(7, crowded.Player1.BoardZone.Count, "only the available slot is filled");
        H.Eq(0, InHand(crowded.Player1, "ULDA_801t"), "full board still resolves the spell");
    }

    [CardTest("DALA_BOSS_28p", "ULDA_030")]
    private static void OpeningSpellsWaitForARealDraw()
    {
        var deck = new[] { "ULDA_030", Fireball, Fireball, Fireball, Fireball, Fireball, Fireball }.Select(H.Card).ToList();
        var game = new Game(new GameConfig {
            StartPlayer = 1, Shuffle = false, FillDecks = false, SkipMulligan = false, History = true,
            Player1HeroClass = CardClass.MAGE, Player2HeroClass = CardClass.MAGE,
            Player1Deck = deck.ToList(), Player2Deck = deck.ToList(),
        });
        Power(game, game.Player1, "DALA_BOSS_28p");
        game.StartGame();
        H.Eq(0, game.Player1.GraveyardZone.Count, "Sand Trap burns no cards during the opening deal");
        H.Eq(1, InHand(game.Player1, "ULDA_030"), "the dealt trap stays in hand");
        H.Check(game.Player1.HandZone.All(card => !Has(card, "DALA_BOSS_28e")), "Scroll Savvy skips the initial deal");
        H.Check(game.Process(ChooseTask.Mulligan(game.Player1, new List<int>())), "replace the spell hand");
        H.Check(game.Player1.HandZone.All(card => !Has(card, "DALA_BOSS_28e")), "Scroll Savvy skips replacements");
        H.Check(game.Process(ChooseTask.Mulligan(game.Player2, game.Player2.HandZone.Select(p => p.Id).ToList())), "keep the second seat's cards");
        SetDeck(game.Player1, Fireball, "ULDA_030", Yeti, Yeti);
        game.MainBegin();
        H.Eq(1, game.Player1.HandZone.Count(card => Has(card, "DALA_BOSS_28e") && card.Cost == 0), "only the turn draw becomes free");
        Generic.Draw(game.Player1);
        H.Eq(2, game.Player1.GraveyardZone.Count(card => card.Card.Id == Yeti), "a real Sand Trap draw removes the next two cards");
    }

    [CardTest("ULDA_802", "ULDA_802e")]
    private static void PlagueOfMadnessMakesTheRightMostMinionAttackAtTheEndOfEachTurn()
    {
        Game game = H.NewGame();
        Passive(game, game.Player1, "ULDA_802");
        Minion wisp = H.Summon(game.Player1, Wisp), yeti = H.Summon(game.Player1, Yeti);
        H.EndTurn(game);
        H.Eq(26, game.Player2.Hero.Health, "my right-most minion attacked the only enemy");
        Minion raptor = H.Summon(game.Player2, Raptor);
        H.EndTurn(game);
        bool heroHit = game.Player1.Hero.Health == 27, wispHit = !game.Player1.BoardZone.Contains(wisp), yetiHit = yeti.Damage == 3;
        H.Eq(1, (heroHit ? 1 : 0) + (wispHit ? 1 : 0) + (yetiHit ? 1 : 0), "at the end of the opponent's turn its minion attacked one enemy");
        H.Check(raptor.Damage > 0 || heroHit, "and took the blow back from a minion");
    }

    [CardTest("ULDA_803", "ULDA_803e", "ULDA_803e2")]
    private static void PlagueOfWrathGivesDamagedMinionsAttack()
    {
        Game game = H.NewGame();
        Passive(game, game.Player1, "ULDA_803");
        Minion mine = H.Summon(game.Player1, Yeti), theirs = H.Summon(game.Player2, Yeti);
        H.Play(game, Moonfire, mine);
        H.Check(mine.AttackDamage == 5 && Has(mine, "ULDA_803e2"), "my damaged minion gains +1 Attack");
        H.Play(game, Moonfire, theirs);
        H.Play(game, Moonfire, theirs);
        H.Eq(6, theirs.AttackDamage, "the opponent's too, each time");
        H.Play(game, Moonfire, game.Player2.Hero);
        H.Eq(0, game.Player2.Hero.AttackDamage, "a hero is no minion");
    }

    [CardTest("ULDA_804", "ULDA_804t")]
    private static void PlagueOfDeathGivesEachPlayerAnEternalTomb()
    {
        Game game = H.NewGame();
        Passive(game, game.Player1, "ULDA_804");
        Minion tomb = game.Player1.BoardZone.Single(m => m.Card.Id == "ULDA_804t");
        H.Eq(1, game.Player2.BoardZone.Count(m => m.Card.Id == "ULDA_804t"), "the opponent has one too");
        int shown = tomb[GameTag.ALTERNATE_MOUSE_OVER_CARD];
        Card prisoner = Cards.FromAssetId(shown);
        H.Check(prisoner?.Type == CardType.MINION && prisoner[GameTag.DEATHRATTLE] != 0, "the preview names a Deathrattle minion");
        H.Eq(prisoner.Cost, tomb[GameTag.TAG_SCRIPT_DATA_NUM_1], "the counter equals the previewed card's cost");
        H.Kill(game, H.Summon(game.Player2, Wisp));
        H.Eq(prisoner.Cost, tomb[GameTag.TAG_SCRIPT_DATA_NUM_1], "an enemy death does not count");
        for (int i = 1; i < prisoner.Cost; i++) H.Kill(game, H.Summon(game.Player1, Wisp));
        H.Eq(1, tomb[GameTag.TAG_SCRIPT_DATA_NUM_1], "one death remaining");
        H.Eq(1, game.Player1.BoardZone.Count(), "nothing summoned yet");
        H.Kill(game, H.Summon(game.Player1, Wisp));
        Minion risen = game.Player1.BoardZone.Single(m => m != tomb);
        H.Eq(shown, risen.Card.AssetId, "the final death summons the previewed card");
        Card next = Cards.FromAssetId(tomb[GameTag.ALTERNATE_MOUSE_OVER_CARD]);
        H.Check(next[GameTag.DEATHRATTLE] != 0 && next.Cost == tomb[GameTag.TAG_SCRIPT_DATA_NUM_1], "the tomb rearms for its next prisoner");
    }

    // ------------------------------------------------------------------ the tavern

    [CardTest("ULDA_BOSS_99h")]
    private static void BazaarBobSetsTheTavernAndLetsThePlayerWin()
    {
        Game game = Tavern(bossesDefeated: 3, gold: false);
        Controller p = game.Player1;
        H.Eq(4, p.BoardZone.Count, "four minions of the player's deck on the board");
        H.Check(p.BoardZone.All(m => TombsTK.Slot(m) > 0 && !m.CanAttack), "run-deck minions that can't attack");
        H.Eq(4, game.Player2.BoardZone.Count, "four random minions on Bob's side");
        var spells = p.HandZone.Select(c => c.Card.Id).ToList();
        H.Check(spells.Count == 5 && spells.Distinct().Count() == 5 && spells.All(TavernSpells.Contains), "five different tavern spells: " + string.Join(" ", spells));
        H.Eq(2, p.BaseMana, "2 gold after the third boss");
        H.Eq(3, Tavern(bossesDefeated: 5, gold: false).Player1.BaseMana, "3 gold after the fifth");

        Game vip = Tavern(bossesDefeated: 3, vip: true, gold: false);
        H.Eq(7, vip.Player2.BoardZone.Count, "VIP Membership: seven minions on Bob's side");
        H.Eq(7, vip.Player1.BoardZone.Count, "and seven of mine");
        var better = vip.Player1.HandZone.Select(c => c.Card.Id).ToList();
        H.Check(better.Count == 9 && better.Distinct().Count() == 9 && better.All(id => TavernSpells.Contains(id) || VipSpells.Contains(id)), "nine spells: " + string.Join(" ", better));
        H.Check(vip.Player1.BaseMana == 6 || vip.Player1.BaseMana == 7, "6 or 7 gold");

        H.EndTurn(game);
        H.Check(game.State == State.COMPLETE && p.PlayState == PlayState.WON, "Bob leaves: the player wins");
    }

    [CardTest("DALA_912")]
    private static void BroodPreservesTavernCapacity()
    {
        foreach (bool vip in new[] { false, true })
        {
            var game = Tavern(vip: vip);
            var before = game.Player2.BoardZone.Interactable;
            H.Play(game, Spell(game, "DALA_912"));
            int capacity = vip ? 7 : 4;
            H.Eq(capacity, game.Player1.BoardZone.Count, "Brood refills the player's display");
            H.Eq(capacity, game.Player2.BoardZone.Count, "Brood refills Bob's display");
            H.Check(before.All(m => m.Zone != game.Player2.BoardZone), "Brood rerolls Bob's minions");
        }
    }

    [CardTest("ULDA_911")]
    private static void KindleRemovesAChosenSpellFromTheRunDeck()
    {
        Game game = Tavern();
        H.Play(game, Spell(game, "ULDA_911"));
        H.Check(game.Player1.Choice != null && game.Player1.Choice.Choices.All(c => game.IdEntityDic[c] is Spell), "spells of the run deck");
        string picked = game.IdEntityDic[game.Player1.Choice.Choices[0]].Card.Id;
        int before = InDeck(game.Player1, picked);
        H.Choose(game, 0);
        H.Eq(before - 1, InDeck(game.Player1, picked), "the chosen spell left the deck");
        H.Check(TombsTK.Edits(game).Any(e => e.StartsWith("RemoveCard/") && e.Contains("/" + picked + "/")), "and the run: " + Joined(game));
    }

    [CardTest("ULDA_912")]
    private static void RecruitAddsBobsMinionToTheRunDeck()
    {
        Game game = Tavern();
        Minion theirs = game.Player2.BoardZone[0];
        H.Play(game, Spell(game, "ULDA_912"), theirs);
        H.Eq(3, game.Player2.BoardZone.Count, "it left Bob's side");
        H.Check(TombsTK.Edits(game).Contains("AddCard/12/" + theirs.Card.Id + "/0"), "it joined the run deck: " + Joined(game));
    }

    [CardTest("ULDA_601")]
    private static void HiringReplacementsSwapsAMinionForADiscoveredOne()
    {
        Game game = Tavern();
        Minion leaving = game.Player1.BoardZone[0];
        int slot = TombsTK.Slot(leaving);
        H.Play(game, Spell(game, "ULDA_601"), leaving);
        H.Check(game.Player1.Choice != null && game.Player1.Choice.Choices.All(c => game.IdEntityDic[c] is Minion), "a Discover of minions");
        H.Check(game.Player1.BoardZone.Contains(leaving), "nothing changes before the pick");
        string picked = game.IdEntityDic[game.Player1.Choice.Choices[0]].Card.Id;
        H.Choose(game, 0);
        H.Check(!game.Player1.BoardZone.Contains(leaving), "the chosen minion is gone");
        string[] edits = TombsTK.Edits(game);
        H.Check(edits.Contains("RemoveCard/" + slot + "/" + leaving.Card.Id + "/0") && edits.Contains("AddCard/12/" + picked + "/0"), "replaced in the run deck: " + Joined(game));
    }

    [CardTest("ULDA_602")]
    private static void StudyBreakAddsASpellThatStartsInHand()
    {
        Game game = Tavern();
        H.Play(game, Spell(game, "ULDA_602"));
        H.Check(game.Player1.Choice.Choices.All(c => game.IdEntityDic[c] is Spell), "a Discover of spells");
        string picked = game.IdEntityDic[game.Player1.Choice.Choices[0]].Card.Id;
        H.Choose(game, 0);
        string[] edits = TombsTK.Edits(game);
        H.Check(edits.Contains("AddCard/12/" + picked + "/0") && edits.Contains("AddEnchantment/12/DALA_905e/0"), "added, always in the starting hand: " + Joined(game));
    }

    [CardTest("ULDA_603", "ULDA_603e")]
    private static void FriendlySmithAddsAnUpgradedWeapon()
    {
        Game game = Tavern();
        H.Play(game, Spell(game, "ULDA_603"));
        H.Check(game.Player1.Choice.Choices.All(c => game.IdEntityDic[c] is Weapon), "a Discover of weapons");
        Card picked = game.IdEntityDic[game.Player1.Choice.Choices[0]].Card;
        H.Choose(game, 0);
        var weapon = (Weapon)game.Player1.DeckZone.Single(c => TombsTK.Slot(c) == 12);
        H.Eq(picked.Id, weapon.Card.Id, "the weapon is in the deck");
        H.Check(weapon.AttackDamage == picked.ATK + 2 && weapon.Durability == picked[GameTag.DURABILITY] + 2, "with +2/+2");
        H.Check(TombsTK.Edits(game).Contains("AddEnchantment/12/ULDA_603e/0"), "for the run: " + Joined(game));
    }

    [CardTest("ULDA_604")]
    private static void PartyOfFourTurnsBobsMinionsIntoOneMinionType()
    {
        Game game = Tavern();
        var untouchable = H.Summon(game.Player2, "UNG_829t2");
        var summonPool = MatchRandomPool.For(game, PoolDestination.Summon).All;
        H.Play(game, Spell(game, "ULDA_604"));
        var offered = game.Player1.Choice.Choices.Select(c => game.IdEntityDic[c].Card).ToList();
        H.Check(offered.All(c => c.Type == CardType.MINION && c.Races.Count == 1) && offered.Select(c => c.Races[0]).Distinct().Count() == offered.Count,
            "a Discover of minions of different types");
        H.Check(offered.All(summonPool.Contains), "each offer is drawn from the legal Summon pool");
        Race type = offered[0].Races[0];
        H.Choose(game, 0);
        H.Eq(5, game.Player2.BoardZone.Count, "Bob still has four minions and the permanent");
        H.Check(untouchable.Card.Id == "UNG_829t2" && game.Player2.BoardZone.Interactable.All(m => m.Card.IsRace(type)), "all of the chosen type: " + type);
    }

    [CardTest("ULDA_038")]
    private static void ExplorerRetrainingChoosesANewStartingHeroPower()
    {
        Game game = Tavern(hero: "ULDA_Reno", power: "ULDA_Reno_HP1");
        H.Play(game, Spell(game, "ULDA_038"));
        var offered = game.Player1.Choice.Choices.Select(c => game.IdEntityDic[c].Card.Id).OrderBy(id => id).ToList();
        H.Check(offered.SequenceEqual(new[] { "ULDA_Reno_HP2", "ULDA_Reno_HP3" }), "the explorer's other Hero Powers: " + string.Join(" ", offered));
        string picked = game.IdEntityDic[game.Player1.Choice.Choices[0]].Card.Id;
        H.Choose(game, 0);
        H.Check(TombsRules.HeroPowerChoice(game.Player1)?.Id == picked, "the run's Hero Power from now on: " + Joined(game));
    }

    [CardTest("ULDA_605", "ULDA_605e")]
    private static void FastFoodTakesAllOfBobsMinionsCheaper()
    {
        Game game = Tavern();
        var theirs = game.Player2.BoardZone.ToList();
        H.Play(game, Spell(game, "ULDA_605"));
        H.Eq(0, game.Player2.BoardZone.Count, "Bob's side is empty");
        string[] edits = TombsTK.Edits(game);
        H.Eq(4, edits.Count(e => e.StartsWith("AddCard/")), "four cards joined the run deck: " + Joined(game));
        H.Eq(4, edits.Count(e => e.EndsWith("/ULDA_605e/0")), "each (1) cheaper for the run");
        foreach (Minion m in theirs)
            H.Check(m.Zone == game.Player1.DeckZone && m.Cost == Math.Max(0, m.Card.Cost - 1), "in my deck, costing (1) less: " + m.Card.Id);
    }

    [CardTest("ULDA_606", "ULDA_606e")]
    private static void WorkWorkRemovesAMinionAndBuffsItsNeighbours()
    {
        Game game = Tavern();
        Minion left = game.Player1.BoardZone[0], middle = game.Player1.BoardZone[1], right = game.Player1.BoardZone[2], far = game.Player1.BoardZone[3];
        int slot = TombsTK.Slot(middle), attack = left.AttackDamage, health = right.Health, farAttack = far.AttackDamage;
        H.Play(game, Spell(game, "ULDA_606"), middle);
        H.Check(!game.Player1.BoardZone.Contains(middle), "the chosen minion is gone");
        H.Check(left.AttackDamage == attack + 2 && right.Health == health + 2, "its neighbours gain +2/+2");
        H.Eq(farAttack, far.AttackDamage, "nobody else");
        string[] edits = TombsTK.Edits(game);
        H.Check(edits.Contains("RemoveCard/" + slot + "/" + middle.Card.Id + "/0") && edits.Count(e => e.EndsWith("/ULDA_606e/0")) == 2, "for the run: " + Joined(game));
    }

    [CardTest("ULDA_608")]
    private static void DoTheMathRemovesTheCheapCards()
    {
        Game game = Tavern();
        int cheap = RunDeck.Count(id => H.Card(id).Cost <= 2);
        H.Play(game, Spell(game, "ULDA_608"));
        H.Eq(cheap, TombsTK.Edits(game).Count(e => e.StartsWith("RemoveCard/")), "every card that costs (2) or less left the run: " + Joined(game));
        H.Check(game.Player1.DeckZone.Concat<IPlayable>(game.Player1.BoardZone).Where(c => TombsTK.Slot(c) > 0).All(c => c.Card.Cost > 2),
            "the costlier ones stay");
        H.Eq(RunDeck.Length - cheap, game.Player1.DeckZone.Concat<IPlayable>(game.Player1.BoardZone).Count(c => TombsTK.Slot(c) > 0), "all of them");
    }

    [CardTest("ULDA_608", "DALA_913", "ULDA_019")]
    private static void DoTheMathUsesTallTalesAndPackMuleCosts()
    {
        const string ArcaneIntellect = "CS2_023";
        var game = Tavern(vip: true, runDeck: RunDeck.Select(id => id == Bolt ? ArcaneIntellect : id).ToArray());
        var owner = game.Player1;
        var raised = owner.BoardZone.Interactable.First(m => m.Card.Id == Raptor);
        var reduced = owner.DeckZone.Single(card => card.Card.Id == ArcaneIntellect);
        int raisedSlot = TombsTK.Slot(raised), reducedSlot = TombsTK.Slot(reduced);
        H.Play(game, Spell(game, "DALA_913"), raised);
        H.Play(game, Spell(game, "ULDA_019"));
        H.Eq(3, raised.Cost, "Tall Tales keeps Raptor above the cutoff after Pack Mule");
        H.Eq(2, reduced.Cost, "Pack Mule lowers the other card to the cutoff");
        H.Play(game, Spell(game, "ULDA_608"));
        var edits = RunDeckRules.EditsOf(owner);
        H.Check(!edits.Any(e => e.Kind == RunDeckRules.EditKind.RemoveCard && e.Slot == raisedSlot),
            "the permanently increased cost saves that slot");
        H.Check(edits.Any(e => e.Kind == RunDeckRules.EditKind.RemoveCard && e.Slot == reducedSlot),
            "the permanently discounted slot is removed");
    }

    [CardTest("ULDA_019", "ULDA_019e", "ULDA_024", "ULDA_024e")]
    private static void PackMulesMakeTheRunDeckCheaper()
    {
        Game game = Tavern();
        H.Play(game, Spell(game, "ULDA_019"));
        string[] edits = TombsTK.Edits(game);
        H.Eq(10, edits.Count(e => e.EndsWith("/ULDA_019e/0")), "the ten starter cards: " + Joined(game));
        H.Check(!edits.Contains("AddEnchantment/11/ULDA_019e/0"), "not a card added later");
        IPlayable ball = game.Player1.DeckZone.First(c => c.Card.Id == Fireball);
        H.Eq(H.Card(Fireball).Cost - 1, ball.Cost, "they cost (1) less");

        Game vip = Tavern(vip: true);
        H.Play(vip, Spell(vip, "ULDA_024"));
        H.Eq(RunDeck.Length, TombsTK.Edits(vip).Count(e => e.EndsWith("/ULDA_024e/0")), "the upgraded Mule: every card of the run deck");
    }

    [CardTest("ULDA_504")]
    private static void TeaTimeIsABonusForTheNextBoss()
    {
        Game game = Tavern(vip: true);
        H.Play(game, Spell(game, "ULDA_504"));
        H.Check(TombsRules.NextBossBonus(game).Any(card => card.Id == "ULDA_504"), "the run is told: " + Joined(game));
    }
}
