using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.CardSets.Client.Adventures.SharedAdventure;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.SimpleTasks;
using static HK;
using EditKind = SabberStoneCore.Actions.RunDeckRules.EditKind;

/// <summary>The Dalaran Heist: Bob's Tavern — its hosts and the tavern spells, in a run game the adventure sets up.</summary>
internal static class HeistTavernTests
{
    // All ten run cards remain available to the host until it places the player's minions.
    private static readonly string[] RunDeck = { Fireball, Moonfire, "CS2_024", Bolt, Yeti, Raptor, Wisp, Raider, Yeti, Raptor };

    /// <summary>A tavern game with run slots assigned and the player's first turn under way.</summary>
    private static Game Tavern(string host = "DALA_BOSS_99h", int seed = 11, string[] runDeck = null)
    {
        var game = new Game(new GameConfig
        {
            RandomSeed = seed, StartPlayer = 1, Shuffle = false, SkipMulligan = true, History = true, Logging = false,
            FillDecks = false, Player1HeroClass = CardClass.MAGE,
            Player1Deck = (runDeck ?? RunDeck).Select(H.Card).ToList(),
            Player2Deck = Enumerable.Repeat(H.Card(Wisp), 5).ToList(),
        });
        game.Player2.AddHeroAndPower(H.Card(host), H.Card("CS2_034"));
        AdventureHeroPowers.Activate(game.Player2);
        var owner = game.Player1;
        RunDeckRules.InitializeSlots(owner, owner.DeckZone.Reverse()
            .Select((card, index) => (card, index + 1)).ToArray());
        game.StartGame();
        return game;
    }

    private static IPlayable Spell(Game game, string id)
    {
        IPlayable card = H.Give(game.Player1, id);
        game.Player1.UsedMana = 0;
        return card;
    }

    private static bool HasUpgrade(IPlayable card, string enchantment) =>
        RunDeckRules.EditsOf(card.Game.Player1).Any(e => e.Kind == EditKind.AddEnchantment
            && e.Slot == Slot(card) && e.Card.Id == enchantment);

    private static int Slot(IPlayable card) => RunDeckRules.Slot(card.Game.Player1, card);

    [CardTest("DALA_BOSS_99h")]
    private static void BartenderBobSetsTheTavernAndLetsThePlayerWin()
    {
        Game game = Tavern();
        Controller p = game.Player1;
        H.Eq(4, p.BoardZone.Count, "four minions of the player's deck on the board");
        H.Check(p.BoardZone.All(m => Slot(m) > 0 && !m.CanAttack), "run-deck minions that can't attack");
        H.Eq(4, game.Player2.BoardZone.Count, "four random minions on Bob's side");
        H.Eq(5, p.HandZone.Count, "only five cards in hand");
        H.Check(p.HandZone.All(c => c is Spell && c[GameTag.CREATOR] == game.Player2.Hero.Id
            && c[GameTag.COIN_MANA_GEM] == 1), "all five are tavern spells from the host");
        H.Eq(5, p.HandZone.Select(c => c.Card.Id).Distinct().Count(), "five different spells");
        H.Eq(0, game.Player2.HandZone.Count, "the host gets no opening hand or Coin");
        H.Eq(RunDeck.Length, p.DeckZone.Count + p.BoardZone.Count, "all original run cards remain in the deck or tavern display");
        H.Eq(2, p.BaseMana, "2 gold");
        H.EndTurn(game);
        H.Check(game.State == State.COMPLETE && p.PlayState == PlayState.WON, "Bob leaves: the player wins");
    }

    [CardTest("DALA_707", "DALA_BOSS_99h")]
    private static void TavernDoesNotDrawLoyalHenchmanAtStartOfGame()
    {
        var game = Tavern(runDeck: RunDeck.Append("DALA_707").ToArray());
        var owner = game.Player1;
        H.Eq(5, owner.HandZone.Count, "Loyal Henchman does not add a sixth card");
        H.Check(owner.HandZone.All(card => card is Spell && card[GameTag.CREATOR] == game.Player2.Hero.Id
            && card[GameTag.COIN_MANA_GEM] == 1), "only the five spells from the host are dealt");
        H.Check(owner.DeckZone.Any(card => card.Card.Id == "DALA_707" && Slot(card) > 0),
            "Loyal Henchman remains in its run deck slot when Bob samples other minions");
    }

    [CardTest("DALA_BOSS_98h")]
    private static void BartendotronOnlyOffersMechs()
    {
        Game game = Tavern("DALA_BOSS_98h");
        H.Check(game.Player2.BoardZone.Count == 4 && game.Player2.BoardZone.All(m => m.Card.IsRace(Race.MECHANICAL)), "four Mechs");
    }

    [CardTest("DALA_901")]
    private static void RecruitAddsAnEnemyMinionToTheRunDeck()
    {
        Game game = Tavern();
        Minion enemy = game.Player2.BoardZone[0];
        H.Play(game, Spell(game, "DALA_901"), enemy);
        H.Check(game.Player1.DeckZone.Contains(enemy), "it is in my deck");
        H.Eq(11, Slot(enemy), "the next run slot");
        H.Check(RunDeckRules.EditsOf(game.Player1).Contains((EditKind.AddCard, 11, enemy.Card)), "recorded for the run");
    }

    [CardTest("DALA_902")]
    private static void DismissRemovesAFriendlyMinionFromTheRunDeck()
    {
        Game game = Tavern();
        Minion mine = game.Player1.BoardZone[0];
        int slot = Slot(mine);
        H.Play(game, Spell(game, "DALA_902"), mine);
        H.Eq(Zone.SETASIDE, mine.Zone.Type, "out of play, not dead");
        H.Check(RunDeckRules.EditsOf(game.Player1).Contains((EditKind.RemoveCard, slot, mine.Card)), "removed from the run");
    }

    [CardTest("DALA_903", "DALA_903e")]
    private static void TakeAChanceMakesARunCardFree()
    {
        foreach (string target in new[] { Yeti, Fireball, "JAIL_877" })
        {
            Game game = Tavern(runDeck: new[] { Wisp, Moonfire, target });
            H.Play(game, Spell(game, "DALA_903"));
            var buffed = game.Player1.DeckZone.Concat<IPlayable>(game.Player1.BoardZone).Single(c => Has(c, "DALA_903e"));
            H.Eq(target, buffed.Card.Id, "only the positive-cost card is eligible");
            H.Eq(0, buffed.Cost, "costs (0)");
            H.Check(HasUpgrade(buffed, "DALA_903e"), "for the run");

            H.Play(game, Spell(game, "DALA_903"));
            H.Eq(1, RunDeckRules.EditsOf(game.Player1).Count, "every run card already costs zero");
        }
    }

    [CardTest("DALA_904")]
    private static void GoodFoodRaisesStartingHealth()
    {
        Game game = Tavern();
        H.Play(game, Spell(game, "DALA_904"));
        H.Eq(5, AdventureTavernRules.StartingHealthBonus(game.Player1), "+5 starting Health for the run");
    }

    [CardTest("DALA_905", "DALA_905e")]
    private static void RightHandManMarksAMinionForTheOpeningHand()
    {
        Game game = Tavern();
        Minion mine = game.Player1.BoardZone[0];
        H.Play(game, Spell(game, "DALA_905"), mine);
        H.Check(HasUpgrade(mine, "DALA_905e"), "its run enchantment");
    }

    [CardTest("DALA_906", "DALA_906e")]
    private static void RoundOfDrinksRecruitsEveryEnemyMinionWithABuff()
    {
        Game game = Tavern();
        var enemies = game.Player2.BoardZone.ToList();
        H.Play(game, Spell(game, "DALA_906"));
        H.Eq(0, game.Player2.BoardZone.Count, "all taken");
        H.Check(enemies.All(m => game.Player1.DeckZone.Contains(m) && Has(m, "DALA_906e")), "in my deck with +1/+1");
        H.Eq(4, RunDeckRules.EditsOf(game.Player1).Count(e => e.Kind == EditKind.AddCard), "four new run cards");
        H.Check(enemies.All(m => HasUpgrade(m, "DALA_906e")), "each buffed for the run");
    }

    [CardTest("DALA_907")]
    private static void RecruitAVeteranAddsADiscoveredLegendary()
    {
        Game game = Tavern();
        int deck = game.Player1.DeckZone.Count, hand = game.Player1.HandZone.Count;
        H.Play(game, Spell(game, "DALA_907"));
        H.Check(game.Player1.Choice.Choices.All(id => game.IdEntityDic[id].Card.Rarity == Rarity.LEGENDARY), "Legendary minions");
        H.Choose(game);
        H.Eq(deck + 1, game.Player1.DeckZone.Count, "into the deck");
        H.Check(RunDeckRules.EditsOf(game.Player1).Any(e => e.Kind == EditKind.AddCard && e.Slot == 11), "a new run card");
        H.Eq(hand, game.Player1.HandZone.Count, "not into the hand");
    }

    [CardTest("DALA_908", "DALA_908e")]
    private static void TellAStoryBuffsForTheRun()
    {
        Game game = Tavern();
        Minion mine = game.Player1.BoardZone[0];
        int atk = mine.AttackDamage;
        H.Play(game, Spell(game, "DALA_908"), mine);
        H.Eq(atk + 2, mine.AttackDamage, "+2/+2 now");
        H.Check(HasUpgrade(mine, "DALA_908e"), "and for the run");
    }

    [CardTest("DALA_909")]
    private static void YoureAllFiredDismissesEveryFriendlyMinion()
    {
        Game game = Tavern();
        H.Play(game, Spell(game, "DALA_909"));
        H.Eq(0, game.Player1.BoardZone.Count, "all gone");
        H.Eq(4, RunDeckRules.EditsOf(game.Player1).Count(e => e.Kind == EditKind.RemoveCard), "four removed from the run");
    }

    [CardTest("DALA_910")]
    private static void TheGangsAllHereAddsThreeCopiesWithTheirBuffs()
    {
        Game game = Tavern();
        Minion mine = game.Player1.BoardZone[0];
        H.Play(game, Spell(game, "DALA_908"), mine);
        H.Play(game, Spell(game, "DALA_910"), mine);
        var copies = game.Player1.DeckZone.Where(c => Slot(c) > 10).ToList();
        H.Eq(3, copies.Count, "three new run cards");
        H.Check(copies.All(c => c.Card.IsSameCardAs(mine.Card) && Has(c, "DALA_908e")), "copies keep the run buff");
        H.Check(copies.All(copy => HasUpgrade(copy, "DALA_908e")), "recorded on the copies");
    }

    [CardTest("DALA_911")]
    private static void KindleRemovesAChosenDeckSpell()
    {
        Game game = Tavern();
        int spells = game.Player1.DeckZone.Count(c => c is Spell);
        H.Play(game, Spell(game, "DALA_911"));
        H.Check(game.Player1.Choice.Choices.Count <= 4, "up to four");
        H.Choose(game);
        H.Eq(spells - 1, game.Player1.DeckZone.Count(c => c is Spell), "one spell removed");
        H.Eq(1, RunDeckRules.EditsOf(game.Player1).Count(e => e.Kind == EditKind.RemoveCard), "from the run");
    }

    [CardTest("DALA_912")]
    private static void BroodRefillsTheTavern()
    {
        Game game = Tavern();
        var before = game.Player2.BoardZone.ToList();
        var cart = H.Summon(game.Player2, "DALA_833t");
        H.Play(game, Spell(game, "DALA_912"));
        H.Eq(4, game.Player2.BoardZone.Count - 1, "Bob has four new minions alongside the cart");
        H.Check(game.Player2.BoardZone.All(m => !before.Contains(m)), "new ones");
        H.Check(cart.Zone == game.Player2.BoardZone, "Brood leaves the cart in play");
        H.Check(game.Player1.BoardZone.Count > 0 && game.Player1.BoardZone.All(m => Slot(m) > 0), "my deck's minions again");
    }

    [CardTest("DALA_913", "DALA_913e")]
    private static void TallTalesBuffsButCostsMore()
    {
        Game game = Tavern();
        Minion mine = game.Player1.BoardZone[0];
        int atk = mine.AttackDamage, cost = mine.Cost;
        H.Play(game, Spell(game, "DALA_913"), mine);
        H.Eq(atk + 4, mine.AttackDamage, "+4/+4");
        H.Eq(cost + 2, mine.Cost, "costs (2) more");
        H.Check(HasUpgrade(mine, "DALA_913e"), "for the run");
    }

    [CardTest("DALA_914", "DALA_914e")]
    private static void TheUpperHandDiscountsAChosenDeckSpell()
    {
        Game game = Tavern();
        H.Play(game, Spell(game, "DALA_914"));
        H.Choose(game);
        var cheap = game.Player1.DeckZone.Single(c => Has(c, "DALA_914e"));
        H.Eq(System.Math.Max(0, cheap.Card.Cost - 3), cheap.Cost, "(3) less");
        H.Check(HasUpgrade(cheap, "DALA_914e"), "for the run");
    }

    [CardTest("DALA_721")]
    private static void DuplatransmogrifierReplacesTheRunDecksMinions()
    {
        Game game = Tavern();
        var owner = game.Player1;
        Minion chosen = owner.BoardZone.First(m => m.Card.Id is Yeti or Raptor);
        var duplicate = owner.DeckZone.Concat<IPlayable>(owner.BoardZone)
            .Single(p => p != chosen && p.Card.IsSameCardAs(chosen.Card));
        AdventureTavernRules.ApplyUpgrade(owner, owner.Hero, duplicate, H.Card("DALA_914e"), fromSetup: true);
        AdventureTavernRules.ApplyUpgrade(owner, owner.Hero, chosen, H.Card("DALA_913e"), fromSetup: true);
        H.Play(game, Spell(game, "DALA_908"), chosen);
        var stolen = owner.BoardZone.First(m => !m.Card.IsSameCardAs(chosen.Card));
        new ControlTask(EntityType.TARGET).Process(game, game.Player2, game.Player2.Hero, stolen);
        H.Check(stolen.Controller == game.Player2 && Slot(stolen) > 0, "stolen minion still belongs to the run");
        var run = game.IdEntityDic.Values.Where(p => Slot(p) > 0).ToArray();
        var replaced = run.Where(p => p is Minion && p != chosen).ToDictionary(Slot);
        var kept = run.Where(p => !replaced.ContainsKey(Slot(p))).ToDictionary(Slot);
        H.Check(replaced.ContainsKey(Slot(duplicate)) && replaced.ContainsKey(Slot(stolen)),
            "fixture covers both the differently upgraded duplicate and stolen minion");
        owner.BaseMana = 10;
        H.Play(game, Spell(game, "DALA_721"), chosen);
        var reloaded = Game.LoadSnapshot(game.SaveSnapshot());
        var edits = RunDeckRules.EditsOf(reloaded.Player1);
        H.Check(replaced.Keys.Order().SequenceEqual(edits.Where(e => e.Kind == EditKind.RemoveCard)
            .Select(e => e.Slot).Order()), "journal retires exactly the replaced slots");
        var adds = edits.Where(e => e.Kind == EditKind.AddCard).ToArray();
        H.Eq(replaced.Count, adds.Length, "one replacement per retired slot");
        H.Eq(adds.Length, adds.Select(e => e.Slot).Distinct().Count(), "replacement slots are unique");
        foreach (var add in adds)
        {
            H.Check(add.Slot > RunDeck.Length && add.Card.IsSameCardAs(chosen.Card), "new slot with chosen identity");
            H.Check(edits.Where(e => e.Slot == add.Slot && e.Kind == EditKind.AddEnchantment)
                .Select(e => e.Card.Id).Order().SequenceEqual(new[] { "DALA_908e", "DALA_913e" }),
                "each replacement journals the earned and previously saved upgrades");
            var copy = reloaded.Player1.SetasideZone.Single(p => Slot(p) == add.Slot);
            H.Eq(chosen.AttackDamage, ((Minion)copy).AttackDamage, "replacement keeps both buffs after reload");
            H.Eq(chosen.Health, ((Minion)copy).Health, "replacement keeps the chosen Health");
            H.Eq(chosen.Cost, copy.Cost, "replacement drops the old minion's discount");
        }
        foreach (var slot in kept)
            H.Eq(slot.Key, Slot(reloaded.IdEntityDic[slot.Value.Id]), "spells and the chosen physical minion keep their slots");
    }
}
