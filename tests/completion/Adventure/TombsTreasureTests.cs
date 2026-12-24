using SabberStoneCore.Actions;
using SabberStoneCore.Kettle;
using System;
using System.Linq;
using SabberStoneCore.CardSets.Client.Adventures.TombsOfTerror;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static HK;

/// <summary>Tombs of Terror: the passives (cast once at the start of a game) and the treasures.</summary>
internal static class TombsTreasureTests
{
    private const string Golem = "CS2_186";        // War Golem 7/7
    private const string Harvest = "EX1_556";      // Harvest Golem: Deathrattle
    private const string Mukla = "EX1_014";        // King Mukla, a Legendary minion
    private const string Stonehill = "UNG_072";    // Stonehill Defender: Battlecry: Discover a Taunt minion
    private const string Axe = "CS2_106";          // Fiery War Axe

    private static bool Legendary(Card card) => card.Rarity == Rarity.LEGENDARY || card[GameTag.ELITE] > 0;

    // ------------------------------------------------------------------ passives

    [CardTest("LOOTA_824", "LOOTA_824e")]
    private static void KhadgarsScryingOrbMakesSpellsCheaper()
    {
        foreach (int orbs in new[] { 1, 2 })
        {
            Game game = TombsTK.Run(Enumerable.Repeat(Fireball, 10), passives: Enumerable.Repeat("LOOTA_824", orbs), hero: "ULDA_Reno");
            var opening = TombsTK.Held(game.Player1, Fireball);
            var generated = H.Give(game.Player1, Fireball);
            var yeti = H.Give(game.Player1, Yeti);
            var theirs = H.Give(game.Player2, Fireball);
            game.AuraUpdate();
            H.Eq(H.Card(Fireball).Cost - orbs, opening.Cost, "the opening spell receives each orb's discount once");
            H.Eq(opening.Cost, generated.Cost, "spells generated later receive the same discount");
            H.Eq(H.Card(Yeti).Cost, yeti.Cost, "minions keep their cost");
            H.Eq(H.Card(Fireball).Cost, theirs.Cost, "opposing spells keep their cost");
        }
    }

    [CardTest("ULDA_005", "ULDA_005e")]
    private static void MummyMagicGivesDeathrattleMinionsReborn()
    {
        Game game = H.NewGame();
        Passive(game, game.Player1, "ULDA_005");
        Minion golem = (Minion)H.Play(game, Harvest), yeti = (Minion)H.Play(game, Yeti);
        H.Eq(1, golem[GameTag.REBORN], "a Deathrattle minion has Reborn");
        H.Eq(0, yeti[GameTag.REBORN], "another minion has not");
        H.Kill(game, golem);
        H.Eq(1, OnBoard(game.Player1, Harvest), "it comes back");
    }

    [CardTest("ULDA_007", "ULDA_007e2")]
    private static void CrookAndFlailPutsADeckMinionIntoPlayAfterASpell()
    {
        Game game = H.NewGame();
        Passive(game, game.Player1, "ULDA_007");
        SetDeck(game.Player1, Fireball, Yeti);
        H.Play(game, Wisp);
        H.Eq(2, game.Player1.DeckZone.Count, "a minion is no spell");
        H.Play(game, Moonfire, game.Player2.Hero);
        H.Eq(1, OnBoard(game.Player1, Yeti), "the deck's minion is on the board");
        H.Eq(Fireball, game.Player1.DeckZone.Single().Card.Id, "the spell stays in the deck");
    }

    [CardTest("ULDA_009", "ULDA_009e")]
    private static void UnlockedPotentialSetsAttackToHealth()
    {
        Game game = H.NewGame();
        SetDeck(game.Player1, Yeti, Raptor);
        var inHand = (Minion)H.Give(game.Player1, Raider);
        var theirs = (Minion)H.Give(game.Player2, Yeti);
        var sleeping = H.Summon(game.Player1, Yeti);
        sleeping[GameTag.DORMANT] = 2;
        Passive(game, game.Player1, "ULDA_009");
        foreach (Minion m in game.Player1.DeckZone.OfType<Minion>())
            H.Eq(m.Health, m.AttackDamage, "a deck minion's Attack is its Health: " + m.Card.Id);
        H.Eq(1, inHand.AttackDamage, "and a hand minion's (2/1 becomes 1/1)");
        H.Eq(4, theirs.AttackDamage, "not the opponent's");
        H.Eq(4, sleeping.AttackDamage, "the Dormant minion is untouched");
        Minion later = H.Summon(game.Player1, Raptor);
        H.Eq(3, later.AttackDamage, "a minion made later is not changed");
    }

    [CardTest("ULDA_011")]
    private static void VipMembershipIsTheRunsBusiness()
    {
        Game game = H.NewGame();
        Passive(game, game.Player1, "ULDA_011");
        H.Check(game.Player1.AppliedEnchantments == null || game.Player1.AppliedEnchantments.Count == 0, "nothing changes in a game");
        H.Check(!TombsRules.TavernUpgraded(game), "outside a run no tavern is upgraded");
        H.Check(TombsRules.TavernUpgraded(TombsTK.Run(tavernUpgraded: true)), "the run tells the game about an upgraded tavern");
    }

    [CardTest("ULDA_014", "ULDA_014e")]
    private static void DisksOfLegendCopiesLegendaryMinionsYouPlay()
    {
        Game game = H.NewGame();
        Passive(game, game.Player1, "ULDA_014");
        H.Play(game, Yeti);
        H.Eq(1, game.Player1.BoardZone.Count, "a minion that is not Legendary");
        H.Play(game, Mukla);
        H.Eq(2, OnBoard(game.Player1, Mukla), "a Legendary minion and its copy");
    }

    [CardTest("ULDA_042", "ULDA_042e", "ULDA_042e2")]
    private static void DarklightTorchRefreshesTheHeroPowerAfterAnEvenCostCard()
    {
        Game game = H.NewGame();
        Passive(game, game.Player1, "ULDA_042");
        HeroPower power = game.Player1.Hero.HeroPower;
        int cost = power.Cost;
        H.HeroPower(game, game.Player2.Hero);
        H.Check(power.IsExhausted, "used");
        H.Play(game, Raider);
        H.Check(power.IsExhausted, "an odd-Cost card does nothing");
        int before = game.Player1.RemainingMana;
        H.Play(game, Raptor);
        H.Check(!power.IsExhausted, "an even-Cost card refreshes it");
        H.Eq(0, power.Cost, "it costs (0) this turn");
        H.HeroPower(game, game.Player2.Hero);
        H.Eq(before - H.Card(Raptor).Cost, game.Player1.RemainingMana, "the second use was free");
        Round(game);
        H.Eq(cost, power.Cost, "this turn only");
    }

    [CardTest("ULDA_045", "ULDA_045t")]
    private static void PrimordialBulwarkBlocksLethalDamageOnce()
    {
        Game game = H.NewGame();
        Passive(game, game.Player1, "ULDA_045");
        H.Eq("ULDA_045t", game.Player1.SecretZone.Single().Card.Id, "its Secret is in play");
        Hurt(game.Player1.Hero, 25);
        H.Play(game, Moonfire, game.Player1.Hero);
        H.Check(game.Player1.Hero.Health == 4 && game.Player1.SecretZone.Count == 1, "damage that is not lethal is taken");
        H.Play(game, Fireball, game.Player1.Hero);
        H.Eq(4, game.Player1.Hero.Health, "lethal damage is blocked, on my own turn too");
        H.Eq(10, game.Player2.Hero.Health, "20 damage to the enemy hero");
        H.Eq(0, game.Player1.SecretZone.Count, "once");
    }

    [CardTest("ULDA_046", "ULDA_046e", "ULDA_046e2")]
    private static void BandOfBeesMakesCheapMinionsPoisonous()
    {
        Game game = H.NewGame();
        Passive(game, game.Player1, "ULDA_046");
        Minion cheap = (Minion)H.Play(game, Raptor), dear = (Minion)H.Play(game, Yeti), theirs = H.Summon(game.Player2, Raptor);
        game.AuraUpdate();
        H.Check(cheap.Poisonous, "a minion that costs (2) has Poisonous");
        H.Check(!dear.Poisonous && !theirs.Poisonous, "a costlier one and the opponent's have not");
    }

    [CardTest("ULDA_101", "ULDA_101e", "ULDA_101e2")]
    private static void BandOfScarabsWeakensEnemyMinions()
    {
        Game game = H.NewGame();
        Passive(game, game.Player1, "ULDA_101");
        Minion theirs = H.Summon(game.Player2, Yeti), mine = H.Summon(game.Player1, Yeti);
        H.Eq(3, theirs.AttackDamage, "enemy minions have -1 Attack");
        H.Eq(4, mine.AttackDamage, "mine do not");
    }

    [CardTest("ULDA_102", "ULDA_102e")]
    private static void DisksOfSwiftnessMakesTheOpponentPassTwoTurns()
    {
        Game game = H.NewGame();
        Passive(game, game.Player1, "ULDA_102");
        IPlayable tradeable = H.Give(game.Player2, "SW_072");
        IPlayable preparable = H.Give(game.Player2, "JAIL_457");
        for (int turn = 1; turn <= 2; turn++)
        {
            Minion idle = H.Summon(game.Player2, Raptor);
            H.EndTurn(game);
            IPlayable card = H.Give(game.Player2, Wisp);
            Minion freshlySummoned = H.Summon(game.Player2, Raptor);
            freshlySummoned.IsExhausted = false;
            H.Check(!freshlySummoned.CanAttack, "an attack-ready minion summoned during the locked turn is blocked");
            game.AuraUpdate();
            H.Check(!H.CanPlay(game, card), "turn " + turn + ": the opponent can play no card");
            H.Check(!game.Player2.Hero.HeroPower.IsPlayable, "turn " + turn + ": nor use its Hero Power");
            H.Check(game.Player2.Options().Single() is EndTurnTask, "turn " + turn + ": it can only end its turn");
            int mana = game.Player2.RemainingMana, deckCount = game.Player2.DeckZone.Count;
            H.Check(!game.Process(TradeCardTask.Any(game.Player2, tradeable)), "direct Trade is rejected");
            H.Check(!game.Process(PrepareCardTask.Any(game.Player2, preparable)), "direct Prepare is rejected");
            H.Check(game.Player2.RemainingMana == mana && game.Player2.DeckZone.Count == deckCount
                && game.Player2.HandZone.Contains(tradeable) && preparable[GameTag.PREPARED] == 0, "rejected actions leave state intact");
            Generic.CreateChoiceCards(game.Player2, game.Player2.Hero, null, ChoiceType.GENERAL, ChoiceAction.HAND,
                new[] { H.Card(Wisp) }, null);
            H.Check(game.Player2.Options().Single() is ChooseTask, "mandatory choice remains available");
            H.Check(game.Process(game.Player2.Options().Single()), "mandatory choice resolves during lock");
            if (turn == 1)
            {
                var copy = game.CloneExact();
                H.Check(copy.Process(ConcedeTask.Any(copy.Player2)), "concede remains legal during lock");
            }
            H.Kill(game, idle);
            H.EndTurn(game);
        }
        H.EndTurn(game);
        IPlayable free = H.Give(game.Player2, Wisp);
        game.AuraUpdate();
        H.Check(H.CanPlay(game, free) && game.Player2.Hero.HeroPower.IsPlayable, "its third turn is its own");
        H.Check(game.Player2.Options().Any(o => o is TradeCardTask && o.Source == tradeable)
            && game.Player2.Options().Any(o => o is PrepareCardTask && o.Source == preparable), "Trade and Prepare return when the lock expires");
    }

    [CardTest("ULDA_103", "ULDA_103e", "ULDA_103e2")]
    private static void AlchemistsStoneDiscountsTheHandAfterAnOddCostCard()
    {
        Game game = H.NewGame();
        Passive(game, game.Player1, "ULDA_103");
        IPlayable ball = H.Give(game.Player1, Fireball), yeti = H.Give(game.Player1, Yeti);
        H.Play(game, Raptor);
        H.Eq(H.Card(Fireball).Cost, ball.Cost, "an even-Cost card does nothing");
        H.Play(game, Raider);
        H.Check(ball.Cost == H.Card(Fireball).Cost - 1 && yeti.Cost == H.Card(Yeti).Cost - 1, "an odd-Cost card: the hand costs (1) less");
    }

    [CardTest("ULDA_116", "ULDA_116e")]
    private static void EverChangingElixirTransformsAFriendlyMinionAtTheEndOfTheTurn()
    {
        Game game = H.NewGame();
        Passive(game, game.Player1, "ULDA_116");
        H.Summon(game.Player1, Raptor);
        Minion theirs = H.Summon(game.Player2, Raptor);
        H.EndTurn(game);
        H.Eq(H.Card(Raptor).Cost + 1, game.Player1.BoardZone.Single().Card.Cost, "into a minion that costs (1) more");
        H.Check(game.Player2.BoardZone.Single() == theirs, "the opponent's minion is left alone");
    }

    [CardTest("ULDA_117", "ULDA_117e")]
    private static void ScrollOfNonsenseStartsAtTenSpellDamageAndFades()
    {
        Game game = H.NewGame();
        Passive(game, game.Player1, "ULDA_117");
        H.Play(game, Moonfire, game.Player2.Hero);
        H.Eq(19, game.Player2.Hero.Health, "1 + 10");
        Round(game);
        H.Play(game, Moonfire, game.Player2.Hero);
        H.Eq(9, game.Player2.Hero.Health, "1 + 9 after one of my turns");
    }

    [CardTest("ULDA_205", "ULDA_205e")]
    private static void LuckySpadeAddsTwoCheaperCopiesOfADiscoveredCard()
    {
        Game game = H.NewGame();
        Passive(game, game.Player1, "ULDA_205");
        H.Play(game, Stonehill);
        H.Choose(game, 0);
        H.Eq(3, game.Player1.HandZone.Count, "the card and two copies");
        Card card = game.Player1.HandZone[0].Card;
        H.Check(game.Player1.HandZone.All(c => c.Card.Id == card.Id), "the same card");
        H.Check(game.Player1.HandZone.All(c => c.Cost == Math.Max(0, card.Cost - 2)), "they all cost (2) less");
    }

    [CardTest("ULDA_208", "ULDA_208e", "ULDA_208e2")]
    private static void TitanicRingGivesHealthAndTaunt()
    {
        Game game = H.NewGame();
        Passive(game, game.Player1, "ULDA_208");
        Minion mine = (Minion)H.Play(game, Yeti), theirs = H.Summon(game.Player2, Yeti);
        game.AuraUpdate();
        H.Check(mine.Health == 6 && mine.AttackDamage == 4 && mine.HasTaunt, "+1 Health and Taunt");
        H.Check(theirs.Health == 5 && !theirs.HasTaunt, "not the opponent's");
    }

    [CardTest("ULDA_508", "ULDA_508e", "ULDA_508e2")]
    private static void RobesOfDiminishingMakesADrawnSpellFreeThisTurn()
    {
        Game game = H.NewGame();
        Passive(game, game.Player1, "ULDA_508");
        SetDeck(game.Player1, Fireball, Yeti);
        Round(game);
        IPlayable ball = TombsTK.Held(game.Player1, Fireball);
        H.Eq(0, ball.Cost, "the spell drawn this turn costs (0)");
        Round(game);
        H.Eq(H.Card(Fireball).Cost, ball.Cost, "this turn only");
        H.Eq(H.Card(Yeti).Cost, TombsTK.Held(game.Player1, Yeti).Cost, "a minion drawn keeps its Cost");
    }

    // ------------------------------------------------------------------ treasures

    [CardTest("ULDA_001")]
    private static void AmakirAddsTwoFreeHealingSpellsAfterAttacking()
    {
        Game game = H.NewGame();
        Minion amakir = H.Summon(game.Player1, "ULDA_001");
        H.Attack(game, amakir, game.Player2.Hero);
        H.Eq(2, game.Player1.HandZone.Count, "two cards");
        H.Check(game.Player1.HandZone.All(c => c is Spell && c.Card.Text.Contains("Restore") && c.Cost == 0), "healing spells that cost (0)");
    }

    [CardTest("ULDA_004", "ULDA_004e")]
    private static void CanopicJarsGivesADeathrattleThatSummonsALegendary()
    {
        Game game = H.NewGame();
        Minion wisp = H.Summon(game.Player1, Wisp), theirs = H.Summon(game.Player2, Wisp);
        H.Play(game, "ULDA_004");
        H.Check(Has(wisp, "ULDA_004e") && !Has(theirs, "ULDA_004e"), "my minions only");
        H.Kill(game, wisp);
        Minion legend = game.Player1.BoardZone.Single();
        H.Check(Legendary(legend.Card), "a Legendary minion in its place: " + legend.Card.Id);
    }

    [CardTest("ULDA_006")]
    private static void BookOfTheDeadCostsLessForEachDeadMinion()
    {
        Game game = H.NewGame();
        IPlayable book = H.Give(game.Player1, "ULDA_006");
        game.AuraUpdate();
        H.Eq(12, book.Cost, "its Cost");
        H.Kill(game, H.Summon(game.Player1, Wisp));
        H.Kill(game, H.Summon(game.Player2, Wisp));
        H.Kill(game, H.Summon(game.Player2, Wisp));
        game.AuraUpdate();
        H.Eq(9, book.Cost, "(1) less for each minion that died, either side's");
        Minion theirs = H.Summon(game.Player2, Golem), mine = H.Summon(game.Player1, Golem);
        H.Play(game, book);
        H.Check(game.Player2.Hero.Health == 23 && theirs.Health <= 0 || game.Player2.BoardZone.Count == 0, "7 damage to all enemies");
        H.Eq(23, game.Player2.Hero.Health, "the enemy hero");
        H.Check(mine.Damage == 0 && game.Player1.Hero.Health == 30, "not my side");
    }

    [CardTest("ULDA_008", "ULDA_008t")]
    private static void StaffOfScalesSummonsThreeAncientSnakes()
    {
        Game game = H.NewGame();
        H.Play(game, "ULDA_008");
        H.Eq(3, OnBoard(game.Player1, "ULDA_008t"), "three Snakes");
        H.Check(game.Player1.BoardZone.All(m => m.AttackDamage == 1 && m.Health == 1 && m.IsRush && m.Poisonous && m[GameTag.REBORN] == 1),
            "1/1 with Rush, Poisonous and Reborn");
    }

    [CardTest("ULDA_012")]
    private static void StoneFoxStatueAddsTwoFreeCopies()
    {
        Game game = H.NewGame();
        Minion yeti = H.Summon(game.Player2, Yeti);
        H.Play(game, "ULDA_012", yeti);
        H.Eq(2, InHand(game.Player1, Yeti), "two copies of the chosen minion");
        H.Check(game.Player1.HandZone.All(c => c.Cost == 0), "that cost (0)");
        H.Check(game.Player2.BoardZone.Contains(yeti), "the minion itself stays");
    }

    [CardTest("ULDA_013")]
    private static void ZephryssLampGrantsAWish()
    {
        Game game = H.NewGame();
        game.Player1.BaseMana = 4;
        Hurt(game.Player2.Hero, 24);
        H.Play(game, "ULDA_013");
        var offers = game.Player1.Choice.Choices.Select(id => game.IdEntityDic[id]).ToArray();
        H.Check(offers.Length == 3 && offers.Any(p => p.Card.IsSameCardAs(H.Card(Fireball))),
            "the wish offers lethal Fireball despite duplicate cards in the deck");
        int selected = offers[0].Id;
        game = Game.LoadSnapshot(game.SaveSnapshot());
        H.Choose(game, 0);
        H.Eq(selected, game.Player1.HandZone.Single().Id, "the private wish survives reload and delivers the selected card");
    }

    [CardTest("ULDA_034")]
    private static void RunawayGyrocopterExplodesAndGoesBackIntoTheDeck()
    {
        Game game = H.NewGame();
        SetDeck(game.Player1);
        Minion gyro = H.Summon(game.Player1, "ULDA_034"), mine = H.Summon(game.Player1, Golem);
        Minion theirs = H.Summon(game.Player2, Golem);
        H.Check(gyro.IsRush, "Rush");
        H.Kill(game, gyro);
        H.Check(theirs.Damage == 5 && mine.Damage == 0, "5 damage to the enemy minions");
        H.Eq("ULDA_034", game.Player1.DeckZone.Single().Card.Id, "it is in the deck again");
    }

    [CardTest("ULDA_034")]
    private static void GyrocopterHidesBeforeEnteringDeckOnBothSeats()
    {
        foreach (bool second in new[] { false, true })
        {
            Game game = H.NewGame();
            if (second) H.EndTurn(game);
            Controller owner = game.CurrentPlayer;
            SetDeck(owner);
            var gyro = H.Summon(owner, "ULDA_034");
            game.PowerHistory.Last.Clear();
            H.Kill(game, gyro);
            var rows = game.PowerHistory.Last;
            int grave = rows.FindIndex(row => row is PowerHistoryTagChange tag
                && tag.EntityId == gyro.Id && tag.Tag == GameTag.ZONE && tag.Value == (int)Zone.GRAVEYARD);
            int hide = rows.FindIndex(row => row is PowerHistoryHideEntity h && h.EntityID == gyro.Id && h.Zone == Zone.DECK);
            int deck = rows.FindIndex(row => row is PowerHistoryTagChange tag
                && tag.EntityId == gyro.Id && tag.Tag == GameTag.ZONE && tag.Value == (int)Zone.DECK);
            H.Check(grave >= 0 && hide > grave && deck > hide, "death, hide, then deck on the same actor");
            H.Check(rows.Take(hide).Skip(grave).Any(row => row is PowerHistoryTagChange tag
                && tag.EntityId == gyro.Id && tag.Tag == GameTag.ZONE_POSITION && tag.Value == 0), "slot reset precedes deck hide");
            H.Eq(1, rows.OfType<PowerHistoryHideEntity>().Count(h => h.EntityID == gyro.Id && h.Zone == Zone.DECK), "one deck hide");
            Generic.Draw(owner, gyro);
            owner.BaseMana = 10;
            owner.UsedMana = 0;
            H.Play(game, gyro);
            H.Check(gyro.Zone == owner.BoardZone, "the original actor redraws and replays");
            while (!owner.DeckZone.IsFull) Entity.FromCard(owner, H.Card(Wisp), zone: owner.DeckZone);
            H.Kill(game, gyro);
            H.Check(gyro.Zone == owner.GraveyardZone, "full deck leaves the actor in graveyard");
        }
    }

    [CardTest("ULDA_035", "ULDA_035ts", "ULDA_035e")]
    private static void MysticalMirageGivesANewHandForTheTurn()
    {
        Game game = H.NewGame();
        IPlayable kept = H.Give(game.Player1, Fireball);
        game.Player1.UsedMana = 6;
        H.Play(game, "ULDA_035");
        H.Eq(0, game.Player1.UsedMana, "the Mana Crystals are refreshed");
        H.Eq(10, game.Player1.HandZone.Count, "a full new hand");
        H.Check(game.Player1.HandZone.All(c => c.Card.Id == Yeti), "copies of cards that started in the deck");
        H.Check(!game.Player1.HandZone.Contains(kept), "the old hand is aside");
        H.Play(game, game.Player1.HandZone[0]);
        H.EndTurn(game);
        H.Eq(2, game.Player1.HandZone.Count, "after the turn the old hand is back");
        H.Check(game.Player1.HandZone.Contains(kept) && InHand(game.Player1, "ULDA_035ts") == 1, "with the Mirage's second cast");
        H.EndTurn(game);
        IPlayable again = TombsTK.Held(game.Player1, "ULDA_035ts");
        int held = game.Player1.HandZone.Count;
        H.Play(game, again);
        H.Eq(10, game.Player1.HandZone.Count, "the second cast deals a new hand too");
        H.EndTurn(game);
        H.Eq(held - 1, game.Player1.HandZone.Count, "and gives the old one back, without a third Mirage");
    }

    [CardTest("ULDA_036", "ULDA_036ts", "ULDA_036t")]
    private static void LocustsFillTheBoardAndAttackTheChosenEnemy()
    {
        Game game = H.NewGame();
        H.Play(game, "ULDA_036", game.Player2.Hero);
        H.Eq(7, OnBoard(game.Player1, "ULDA_036t"), "a board full of Locusts");
        H.Eq(30 - 14, game.Player2.Hero.Health, "each attacked the enemy hero");
        H.Eq(1, InHand(game.Player1, "ULDA_036ts"), "Twinspell");

        game = H.NewGame();
        Minion yeti = H.Summon(game.Player2, Yeti);
        H.Play(game, "ULDA_036ts", yeti);
        H.Check(!game.Player2.BoardZone.Contains(yeti), "the Locusts killed the chosen minion");
        H.Eq(4, game.Player1.BoardZone.Count, "three died attacking it; the rest did not attack anything else");
        H.Eq(30, game.Player2.Hero.Health, "the hero was not attacked");
        H.Eq(0, game.Player1.HandZone.Count, "the copy has no Twinspell");
    }

    [CardTest("ULDA_040")]
    private static void SackOfLampsFillsTheHandWithLamps()
    {
        Game game = H.NewGame();
        H.Play(game, "ULDA_040");
        H.Check(game.Player1.HandZone.Count == 10 && game.Player1.HandZone.All(c => c.Card.Id == "ULDA_013"), "ten Zephrys's Lamps");
    }

    [CardTest("ULDA_041", "ULDA_041ts", "ULDA_041e", "ULDA_041e2")]
    private static void StaffOfAmmunaeGivesWindfuryAndImmuneThisTurn()
    {
        foreach (string id in new[] { "ULDA_041", "ULDA_041ts" })
        {
            Game game = H.NewGame();
            Minion mine = H.Summon(game.Player1, Yeti), theirs = H.Summon(game.Player2, Yeti);
            H.Play(game, id);
            game.AuraUpdate();
            H.Check(mine.HasWindfury && mine.IsImmune, id + ": my minions have Windfury and Immune");
            H.Check(!theirs.HasWindfury && !theirs.IsImmune, id + ": the opponent's have not");
            H.Attack(game, mine, theirs);
            H.Eq(0, mine.Damage, id + ": Immune while attacking");
            H.Eq(id == "ULDA_041" ? 1 : 0, InHand(game.Player1, "ULDA_041ts"), id + ": Twinspell");
            H.EndTurn(game);
            game.AuraUpdate();
            H.Check(!mine.HasWindfury && !mine.IsImmune, id + ": this turn only");
        }
    }

    [CardTest("ULDA_043", "ULDA_043e")]
    private static void PhaorisBladeGrowsWhenTheHeroKillsAMinion()
    {
        Game game = H.NewGame();
        H.Play(game, "ULDA_043");
        Weapon blade = game.Player1.Hero.Weapon;
        int attack = blade.AttackDamage, durability = blade.Durability;
        Minion big = H.Summon(game.Player2, Golem), small = H.Summon(game.Player2, Wisp);
        game.AuraUpdate();
        H.Check(blade.IsWindfury, "Windfury");
        H.Attack(game, game.Player1.Hero, big);
        H.Eq(attack, blade.AttackDamage, "the minion survived: nothing");
        H.Attack(game, game.Player1.Hero, small);
        H.Eq(attack + 2, blade.AttackDamage, "a kill: +2 Attack");
        H.Eq(durability - 2 + 1, blade.Durability, "and +1 Durability");
    }

    [CardTest("ULDA_044", "ULDA_044e")]
    private static void BladeOfTheBurningSunBuffsTheDeckAndReturnsToTheHand()
    {
        Game game = H.NewGame();
        SetDeck(game.Player1, Yeti, Fireball);
        H.Play(game, "ULDA_044");
        H.Eq(6, game.Player1.DeckZone.OfType<Minion>().Single().AttackDamage, "deck minions +2 Attack");
        H.Play(game, Axe);
        H.Eq("ULDA_044", game.Player1.HandZone.Single().Card.Id, "destroyed (replaced by another weapon): it returns to the hand");
    }

    [CardTest("ULDA_110")]
    private static void CrawlingClawStealsACardWhenItDies()
    {
        Game game = H.NewGame();
        Minion claw = H.Summon(game.Player1, "ULDA_110");
        IPlayable theirs = H.Give(game.Player2, Fireball);
        H.Check(claw.IsRush && claw[GameTag.REBORN] == 1, "Rush and Reborn");
        H.Kill(game, claw);
        H.Check(game.Player1.HandZone.Single() == theirs && theirs.Controller == game.Player1, "their card is mine");
        H.Eq(1, OnBoard(game.Player1, "ULDA_110"), "Reborn");
    }

    [CardTest("ULDA_111")]
    private static void HearthstoneLeavesTheFightForATavern()
    {
        Game outside = H.NewGame();
        H.Play(outside, "ULDA_111");
        H.Check(outside.State != State.COMPLETE, "outside a run it does nothing");

        Game game = TombsTK.Run(new[] { Yeti, Yeti, "ULDA_111", Yeti, Yeti, Yeti, Yeti, Yeti, Yeti, Yeti }, bossHealth: 30);
        IPlayable stone = TombsTK.Held(game.Player1, "ULDA_111");
        H.Check(stone != null, "the adventure draws it at the start of the game");
        H.EndTurn(game);
        var copy = Generic.Copy(game.Player2, game.Player2.Hero, stone, Zone.HAND);
        int playerHealth = game.Player1.Hero.Health;
        H.Play(game, copy);
        H.Check(game.State == State.RUNNING && game.Player1.Hero.Health == playerHealth
            && !TombsRules.Escaped(game) && TombsRules.EscapeHealth(game) == -1, "the boss's copy cannot make the player escape");
        H.EndTurn(game);
        Hurt(game.Player2.Hero, 12);
        H.Play(game, stone);
        H.Check(game.State == State.COMPLETE && game.Player1.PlayState == PlayState.WON, "the fight is over, the player is out of it");
        string[] edits = TombsTK.Edits(game);
        H.Check(TombsRules.Escaped(game) && TombsRules.EscapeHealth(game) == 18, "the run is told, with the opponent's Health then: " + string.Join(" ", edits));
        H.Check(edits.Contains("RemoveCard/3/ULDA_111/0"), "and the card leaves the Adventure deck: " + string.Join(" ", edits));
    }

    [CardTest("ULDA_112")]
    private static void BobsBouncerBrawlsAndCopiesTheChosenSurvivor()
    {
        Game alone = H.NewGame();
        Minion only = H.Summon(alone.Player1, Yeti);
        H.Check(!H.CanPlay(alone, H.Give(alone.Player1, "ULDA_112"), only), "it needs two minions on the board");
        int copied = 0;
        for (int seed = 1; seed <= 8; seed++)
        {
            Game game = H.NewGame(seed: seed);
            Minion chosen = H.Summon(game.Player1, Yeti);
            H.Summon(game.Player2, Wisp);
            H.Play(game, "ULDA_112", chosen);
            int total = game.Player1.BoardZone.Count + game.Player2.BoardZone.Count;
            if (game.Player1.BoardZone.Contains(chosen))
            {
                copied++;
                H.Check(game.Player1.BoardZone.Count == 7 && game.Player1.BoardZone.All(m => m.Card.Id == Yeti) && game.Player2.BoardZone.Count == 0,
                    "the chosen minion survived: a board full of copies (seed " + seed + ")");
            }
            else H.Eq(1, total, "another minion survived: it alone is left (seed " + seed + ")");
        }
        H.Check(copied > 0 && copied < 8, "both outcomes happen: " + copied);
    }

    [CardTest("ULDA_113", "ULDA_113e")]
    private static void CrustyEatsAMinionAndGainsDoubleItsStats()
    {
        Game game = H.NewGame();
        Minion yeti = H.Summon(game.Player2, Yeti);
        Minion crusty = (Minion)H.Play(game, "ULDA_113", yeti);
        H.Eq(0, game.Player2.BoardZone.Count, "the minion is destroyed");
        H.Check(crusty.AttackDamage == 3 + 8 && crusty.Health == 4 + 10, "3/4 + double of 4/5");
    }

    [CardTest("ULDA_114")]
    private static void AegisOfDeathProtectsUntilItBreaks()
    {
        Game game = H.NewGame();
        H.Play(game, "ULDA_114");
        Weapon aegis = game.Player1.Hero.Weapon;
        game.AuraUpdate();
        H.Check(game.Player1.Hero.IsImmune, "the hero is Immune");
        int durability = aegis.Durability;
        Round(game);
        H.Eq(durability - 1, aegis.Durability, "1 Durability at the start of my turn");
        aegis.Damage = aegis[GameTag.DURABILITY] - 1;
        Round(game);
        H.Check(game.Player1.Hero.Weapon == null, "it broke");
        H.Check(game.Player1.Hero.Health <= 0 || game.State == State.COMPLETE, "100 damage to its hero");
    }

    [CardTest("ULDA_115")]
    private static void GnomebliteratorAlsoHitsThePlagueLord()
    {
        Game outside = H.NewGame();
        H.Play(outside, "ULDA_115", outside.Player2.Hero);
        H.Eq(20, outside.Player2.Hero.Health, "10 damage");

        Game game = TombsTK.Run(bossHealth: 40);
        H.Play(game, "ULDA_115", game.Player2.Hero);
        H.Eq(30, game.Player2.Hero.Health, "10 damage to an ordinary boss");
        H.Check(TombsRules.PlagueLordDamage(game) == 10, "and 10 waiting for the Plague Lord: " + string.Join(" ", TombsTK.Edits(game)));

        Game lord = TombsTK.Run(boss: "ULDA_BOSS_40h", power: "ULDA_BOSS_40p3", bossHealth: 300);
        Minion yeti = H.Summon(lord.Player2, Golem);
        H.Play(lord, "ULDA_115", yeti);
        H.Eq(290, lord.Player2.Hero.Health, "fighting the Plague Lord: it takes the 10 at once");
        H.Eq(0, lord.Player2.BoardZone.Count, "besides the 10 to the target");
        H.Check(TombsRules.PlagueLordDamage(lord) == 0, "nothing is left waiting");
    }

    [CardTest("ULDA_118")]
    private static void FlexPlosionBlowsUpHalfOfEverything()
    {
        Game game = H.NewGame();
        for (int i = 0; i < 3; i++) H.Summon(game.Player2, Yeti);
        for (int i = 0; i < 4; i++) H.Give(game.Player2, Wisp);
        SetDeck(game.Player2, Enumerable.Repeat(Yeti, 9).ToArray());
        Minion mine = H.Summon(game.Player1, Yeti);
        H.Play(game, "ULDA_118");
        H.Eq(1, game.Player2.BoardZone.Count, "two of three minions (half, rounded up)");
        H.Eq(2, game.Player2.HandZone.Count, "two of four cards in hand");
        H.Eq(4, game.Player2.DeckZone.Count, "five of nine cards in the deck");
        H.Eq(5, game.Player2.BaseMana, "five of ten Mana Crystals");
        H.Eq(15, game.Player2.Hero.Health, "half its Health");
        H.Check(game.Player1.BoardZone.Contains(mine) && game.Player1.Hero.Health == 30, "nothing of mine");
    }

    [CardTest("ULDA_202")]
    private static void KodoHideWhipPutsASurvivingMinionIntoYourHand()
    {
        Game game = H.NewGame();
        H.Play(game, "ULDA_202");
        Minion yeti = H.Summon(game.Player2, Yeti);
        H.Attack(game, game.Player1.Hero, yeti);
        H.Check(game.Player1.HandZone.Single() == yeti && yeti.Controller == game.Player1, "the minion it attacked is in my hand");
        H.Eq(0, game.Player2.BoardZone.Count, "it left the board");
        H.Check(yeti.Damage == 0, "as a fresh card");

        game = H.NewGame();
        H.Play(game, "ULDA_202");
        H.Attack(game, game.Player1.Hero, H.Summon(game.Player2, Wisp));
        H.Eq(0, game.Player1.HandZone.Count, "a minion that died is not taken");
    }

    [CardTest("ULDA_301")]
    private static void MapOfUldumDiscoversAndGainsManaForEachBossDefeated()
    {
        Game outside = H.NewGame();
        outside.Player1.BaseMana = 5;
        H.Play(outside, "ULDA_301");
        H.Eq(6, outside.Player1.BaseMana, "outside a run: one Mana Crystal");
        H.Choose(outside, 0);
        H.Check(outside.Player1.HandZone.Count == 1 && outside.Player1.Choice == null, "and one Discover");

        Game game = TombsTK.Run(bossesDefeated: 3);
        game.Player1.BaseMana = 5;
        int held = game.Player1.HandZone.Count;
        H.Play(game, "ULDA_301");
        H.Eq(8, game.Player1.BaseMana, "three bosses defeated: three Mana Crystals");
        for (int i = 1; i <= 3; i++)
        {
            H.Check(game.Player1.Choice != null, "Discover " + i + " of three");
            H.Choose(game, 0);
        }
        H.Check(game.Player1.Choice == null && game.Player1.HandZone.Count == held + 3, "three cards discovered");
    }

    [CardTest("ULDA_306")]
    private static void StolenTitanSecretsCopiesTheBosssHeroPowerForTheRun()
    {
        Game game = TombsTK.Run(boss: "ULDA_BOSS_09h", power: "ULDA_BOSS_09p");
        H.Play(game, "ULDA_306");
        H.Eq("ULDA_BOSS_09p", game.Player1.Hero.HeroPower.Card.Id, "the boss's Hero Power is mine");
        H.Eq("ULDA_BOSS_09p", game.Player2.Hero.HeroPower.Card.Id, "the boss keeps its own");
        H.Check(TombsRules.HeroPowerChoice(game.Player1)?.Id == "ULDA_BOSS_09p", "for the rest of the run: " + string.Join(" ", TombsTK.Edits(game)));
        game.Player1.UsedMana = 0;
        H.HeroPower(game);
        H.Eq(4, game.Player1.Hero.Armor, "and it works");
    }

    [CardTest("ULDA_307", "ULDA_307ts")]
    private static void BaubleOfBeetlesResurrectsTheFirstFourWithReborn()
    {
        foreach (string id in new[] { "ULDA_307", "ULDA_307ts" })
        {
            Game game = H.NewGame();
            foreach (string minion in new[] { Wisp, Raptor, Yeti, Raider, Golem }) H.Kill(game, H.Summon(game.Player1, minion));
            H.Kill(game, H.Summon(game.Player2, Golem));
            H.Play(game, id);
            H.Eq(4, game.Player1.BoardZone.Count, id + ": four minions");
            H.Check(OnBoard(game.Player1, Wisp) == 1 && OnBoard(game.Player1, Raptor) == 1 && OnBoard(game.Player1, Yeti) == 1 && OnBoard(game.Player1, Raider) == 1,
                id + ": the first four friendly minions that died");
            H.Check(game.Player1.BoardZone.All(m => m[GameTag.REBORN] == 1), id + ": with Reborn");
        }
    }

    [CardTest("ULDA_403", "ULDA_403e")]
    private static void AncientReflectionsFillsTheBoardWithOneOneCopies()
    {
        Game game = H.NewGame();
        Minion golem = H.Summon(game.Player2, Golem);
        H.Play(game, "ULDA_403", golem);
        H.Eq(7, game.Player1.BoardZone.Count, "a full board");
        H.Check(game.Player1.BoardZone.All(m => m.Card.Id == Golem && m.AttackDamage == 1 && m.Health == 1), "1/1 copies of it");
        H.Check(golem.AttackDamage == 7 && golem.Health == 7, "the original is unchanged");
    }

    [CardTest("ULDA_406", "ULDA_406e", "ULDA_406e2")]
    private static void MurkysBattleHornSummonsMurlocsNowAndNextTurn()
    {
        Game game = H.NewGame();
        H.Play(game, "ULDA_406");
        H.Eq(7, game.Player1.BoardZone.Count, "seven minions");
        H.Check(game.Player1.BoardZone.All(m => m.IsRace(Race.MURLOC) && m.IsRush), "Murlocs with Rush");
        foreach (Minion m in game.Player1.BoardZone.ToArray()) { m.Destroy(); }
        game.DeathProcessingAndAuraUpdate();
        foreach (Minion m in game.Player1.BoardZone.ToArray()) { m.Destroy(); }
        game.DeathProcessingAndAuraUpdate();
        H.Eq(0, game.Player1.BoardZone.Count, "cleared");
        Round(game);
        H.Check(game.Player1.BoardZone.Count == 7 && game.Player1.BoardZone.All(m => m.IsRace(Race.MURLOC) && m.IsRush), "again at the start of my next turn");
        H.Check(!Has(game.Player1, "ULDA_406e2"), "once");
    }

    [CardTest("ULDA_407")]
    private static void TrackingDeviceDrawsATwoThreeFourAndFiveCostCard()
    {
        Game game = H.NewGame();
        SetDeck(game.Player1, Wisp, Golem, "CS2_150", Yeti, "CS2_124", Raptor, Wisp);
        H.Play(game, "ULDA_407");
        var costs = game.Player1.HandZone.Select(c => c.Card.Cost).OrderBy(c => c).ToArray();
        H.Check(costs.SequenceEqual(new[] { 2, 3, 4, 5 }), "one card of each Cost 2 to 5: " + string.Join(",", costs));
        H.Eq(3, game.Player1.DeckZone.Count, "the others stay");
    }

    [CardTest("ULDA_503")]
    private static void AdvancedTargetingMonocleCastsEverySpellOfTheDeck()
    {
        Game game = H.NewGame();
        SetDeck(game.Player1, Arcane, Yeti, Arcane);
        Minion theirs = H.Summon(game.Player2, Golem);
        H.Play(game, "ULDA_503");
        H.Eq(2, theirs.Damage, "both Arcane Explosions were cast");
        H.Eq(3, game.Player1.DeckZone.Count, "copies: the deck keeps its cards");
    }
}
