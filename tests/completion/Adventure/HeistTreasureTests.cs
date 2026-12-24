using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using static HK;

/// <summary>The Dalaran Heist: the passives (cast once at the start of a game), the treasures and the chapter twists.</summary>
internal static class HeistTreasureTests
{
    // ------------------------------------------------------------------ returning passives

    [CardTest("LOOTA_800")]
    private static void PotionOfVitalityDoublesStartingHealth()
    {
        Game game = H.NewGame();
        Passive(game, game.Player1, "LOOTA_800");
        H.Eq(60, game.Player1.Hero.Health, "30 → 60");
        H.Eq(60, game.Player1.Hero.BaseHealth, "its maximum too");
    }

    [CardTest("LOOTA_801")]
    private static void CrystalGemGivesAnExtraManaCrystal()
    {
        Game game = H.NewGame();
        game.Player1.BaseMana = 1;
        Passive(game, game.Player1, "LOOTA_801");
        H.Eq(2, game.Player1.BaseMana, "+1 Mana Crystal");
    }

    [CardTest("LOOTA_803", "LOOTA_803e")]
    private static void ScepterOfSummoningCapsMinionsAtFive()
    {
        Game game = H.NewGame();
        // Upstream 0.5.0: the minions in hand and deck at the start of the game.
        IPlayable big = H.Give(game.Player1, "EX1_543"), yeti = H.Give(game.Player1, Yeti), spell = H.Give(game.Player1, "CS2_032");
        Passive(game, game.Player1, "LOOTA_803");
        game.AuraUpdate();
        H.Eq(5, big.Cost, "a 9-Cost minion costs (5)");
        H.Eq(4, yeti.Cost, "a cheaper one is unchanged");
        H.Eq(7, spell.Cost, "a spell is unchanged");
    }

    [CardTest("LOOTA_804")]
    private static void SmallBackpacksDrawsTwo()
    {
        Game game = H.NewGame();
        Passive(game, game.Player1, "LOOTA_804");
        H.Eq(2, game.Player1.HandZone.Count, "two cards");
    }

    [CardTest("LOOTA_825", "LOOTA_825e")]
    private static void RobeOfTheMagiGivesSpellDamagePlusThree()
    {
        Game game = H.NewGame();
        Passive(game, game.Player1, "LOOTA_825");
        H.Play(game, Moonfire, game.Player2.Hero);
        H.Eq(26, game.Player2.Hero.Health, "1 + 3");
    }

    [CardTest("LOOTA_828", "LOOTA_828e", "LOOTA_828e2")]
    private static void CapturedFlagBuffsYourMinions()
    {
        Game game = H.NewGame();
        Passive(game, game.Player1, "LOOTA_828");
        Minion yeti = (Minion)H.Play(game, Yeti);
        H.Check(yeti.AttackDamage == 5 && yeti.Health == 6, "+1/+1 on the board");
        IPlayable inHand = H.Give(game.Player1, Raptor);
        game.AuraUpdate();
        H.Eq(3, ((Minion)inHand).AttackDamage, "upstream 0.5.0: minions in play only, not in hand");
        Minion enemy = H.Summon(game.Player2, Yeti);
        H.Eq(4, enemy.AttackDamage, "not the opponent's");
    }

    [CardTest("LOOTA_831", "LOOTA_831e")]
    private static void GlyphOfWardingTaxesEnemyMinions()
    {
        Game game = H.NewGame();
        // Upstream 0.5.0: the opponent's minions in hand and deck at the start of the game.
        IPlayable theirs = H.Give(game.Player2, Yeti), spell = H.Give(game.Player2, Fireball), mine = H.Give(game.Player1, Yeti);
        Passive(game, game.Player1, "LOOTA_831");
        game.AuraUpdate();
        H.Eq(5, theirs.Cost, "enemy minions cost (1) more");
        H.Eq(4, spell.Cost, "not their spells");
        H.Eq(4, mine.Cost, "not mine");
    }

    [CardTest("LOOTA_845")]
    private static void TotemOfTheDeadTriggersDeathrattlesTwice()
    {
        Game game = H.NewGame();
        Passive(game, game.Player1, "LOOTA_845");
        Minion plant = H.Summon(game.Player1, "EX1_556"); // Harvest Golem: Deathrattle: Summon a 2/1 Damaged Golem
        H.Kill(game, plant);
        H.Eq(2, OnBoard(game.Player1, "skele21"), "two Damaged Golems");
    }

    [CardTest("LOOTA_846")]
    private static void BattleTotemTriggersBattlecriesTwice()
    {
        Game game = H.NewGame();
        Passive(game, game.Player1, "LOOTA_846");
        H.Play(game, Archer, game.Player2.Hero);
        H.Eq(28, game.Player2.Hero.Health, "the Battlecry twice");
        H.Play(game, Archer, game.Player2.Hero);
        H.Eq(26, game.Player2.Hero.Health, "for the rest of the game");
    }

    [CardTest("GILA_506", "GILA_506e")]
    private static void FirstAidKitHealsFriendsAtTheEndOfTheTurn()
    {
        Game game = H.NewGame();
        Passive(game, game.Player1, "GILA_506");
        Hurt(game.Player1.Hero, 5);
        Minion yeti = H.Summon(game.Player1, Yeti);
        Hurt(yeti, 3);
        Minion enemy = H.Summon(game.Player2, Yeti);
        Hurt(enemy, 3);
        H.EndTurn(game);
        H.Eq(27, game.Player1.Hero.Health, "the hero +2");
        H.Eq(1, yeti.Damage, "friendly minions +2");
        H.Eq(3, enemy.Damage, "not enemies");
    }

    [CardTest("GILA_813", "GILA_813e")]
    private static void ExpediteMakesMinionsCheaper()
    {
        Game game = H.NewGame();
        Passive(game, game.Player1, "GILA_813");
        IPlayable yeti = H.Give(game.Player1, Yeti), ball = H.Give(game.Player1, Fireball);
        game.AuraUpdate();
        H.Eq(3, yeti.Cost, "minions cost (1) less");
        H.Eq(4, ball.Cost, "not spells");
    }

    // ------------------------------------------------------------------ new passives

    [CardTest("DALA_728", "DALA_728e")]
    private static void RecyclingGivesArmorWhenAFriendlyMinionDies()
    {
        Game game = H.NewGame();
        Passive(game, game.Player1, "DALA_728");
        H.Kill(game, H.Summon(game.Player1, Wisp));
        H.Eq(2, game.Player1.Hero.Armor, "2 Armor");
        H.Kill(game, H.Summon(game.Player2, Wisp));
        H.Eq(2, game.Player1.Hero.Armor, "not for an enemy minion");
    }

    [CardTest("DALA_731", "DALA_731e", "DALA_731e2")]
    private static void RocketBackpacksGiveRush()
    {
        Game game = H.NewGame();
        Passive(game, game.Player1, "DALA_731");
        Minion yeti = (Minion)H.Play(game, Yeti);
        H.Check(yeti.IsRush, "Rush");
        Minion enemy = H.Summon(game.Player2, Wisp);
        H.Attack(game, yeti, enemy);
        H.Check(enemy.IsDead, "it attacks a minion at once");
    }

    [CardTest("DALA_733", "DALA_733e", "DALA_733e2")]
    private static void EmeraldGogglesDiscountTheLeftmostCard()
    {
        Game game = H.NewGame();
        Passive(game, game.Player1, "DALA_733");
        IPlayable left = H.Give(game.Player1, Fireball), right = H.Give(game.Player1, Yeti);
        game.AuraUpdate();
        H.Eq(2, left.Cost, "the left-most costs (2) less");
        H.Eq(4, right.Cost, "not the others");
        H.Play(game, left, game.Player2.Hero);
        game.AuraUpdate();
        H.Eq(2, right.Cost, "the next left-most");
    }

    [CardTest("DALA_736", "DALA_736e")]
    private static void StargazingAllowsTwoCheaperHeroPowers()
    {
        Game game = H.NewGame(p1: CardClass.MAGE);
        Power(game, game.Player1, "CS2_034"); // Fireblast (2)
        Passive(game, game.Player1, "DALA_736");
        H.Eq(1, game.Player1.Hero.HeroPower.Cost, "costs (1) less");
        H.HeroPower(game, game.Player2.Hero);
        H.HeroPower(game, game.Player2.Hero);
        H.Eq(28, game.Player2.Hero.Health, "used twice");
        H.Check(!game.Player1.Options().Any(o => o is SabberStoneCore.Tasks.PlayerTasks.HeroPowerTask), "not a third time");
        Round(game);
        H.HeroPower(game, game.Player2.Hero);
        H.HeroPower(game, game.Player2.Hero);
        H.Eq(26, game.Player2.Hero.Health, "twice again next turn");
    }

    [CardTest("DALA_737", "DALA_737e")]
    private static void ResourcefulnessEquipsAnUpgradedWeapon()
    {
        Game game = H.NewGame();
        Passive(game, game.Player1, "DALA_737");
        Weapon w = game.Player1.Hero.Weapon;
        H.Check(w != null, "a weapon");
        H.Eq(w.Card.ATK + 1, w.AttackDamage, "+1 Attack");
        H.Eq(w.Card[GameTag.DURABILITY] + 1, w.Durability, "+1 Durability");
    }

    [CardTest("DALA_738")]
    private static void APrincesRingGivesADeathKnightHeroPower()
    {
        string[] dk = { "ICC_831p", "ICC_828p", "ICC_833h", "ICC_832p", "ICC_834h", "ICC_830p", "ICC_481p", "ICC_829p", "ICC_827p" };
        Game game = H.NewGame();
        Passive(game, game.Player1, "DALA_738");
        H.Check(dk.Contains(game.Player1.Hero.HeroPower.Card.Id), "a Death Knight Hero Power: " + game.Player1.Hero.HeroPower.Card.Id);
    }

    [CardTest("DALA_739")]
    private static void BookOfWondersShufflesTenScrolls()
    {
        Game game = H.NewGame();
        SetDeck(game.Player1);
        Passive(game, game.Player1, "DALA_739");
        H.Eq(10, InDeck(game.Player1, "LOOT_106t"), "ten Scrolls of Wonder");
    }

    [CardTest("DALA_741", "DALA_741e", "DALA_741e2")]
    private static void TogwagglesDiceRandomizesCostsAtTheEndOfTheTurn()
    {
        bool changed = false;
        for (int seed = 1; seed <= 10 && !changed; seed++)
        {
            Game game = H.NewGame(seed: seed);
            Passive(game, game.Player1, "DALA_741");
            var cards = Enumerable.Range(0, 5).Select(_ => H.Give(game.Player1, Yeti)).ToList();
            H.EndTurn(game);
            H.Check(cards.All(c => c.Cost >= 0), "never below (0)");
            if (cards.Any(c => c.Cost != 4)) changed = true;
        }
        H.Check(changed, "costs change");
    }

    [CardTest("DALA_743")]
    private static void DrBoomsRemoteSummonsThreeBoomBots()
    {
        Game game = H.NewGame();
        Passive(game, game.Player1, "DALA_743");
        H.Eq(3, OnBoard(game.Player1, "GVG_110t"), "three Boom Bots");
    }

    [CardTest("DALA_744", "DALA_744e", "DALA_744e2")]
    private static void HagathasEmbraceBuffsAMinionInHandEachTurn()
    {
        Game game = H.NewGame();
        Passive(game, game.Player1, "DALA_744");
        var yeti = (Minion)H.Give(game.Player1, Yeti);
        H.Give(game.Player1, Fireball);
        Round(game);
        H.Check(yeti.AttackDamage == 5 && yeti.Health == 6, "+1/+1 at the start of my turn");
    }

    [CardTest("DALA_745")]
    private static void TheHandOfRafaamCursesTheOpponent()
    {
        Game game = H.NewGame();
        Passive(game, game.Player1, "DALA_745");
        H.Eq(2, InHand(game.Player2, "LOE_007t"), "two 'Cursed!' cards");
    }

    [CardTest("DALA_746", "DALA_746e", "GBL_001e")]
    private static void ElixirOfVigorShufflesCheapCopies()
    {
        Game game = H.NewGame();
        SetDeck(game.Player1);
        Passive(game, game.Player1, "DALA_746");
        H.Play(game, Yeti);
        H.Eq(2, InDeck(game.Player1, Yeti), "two copies");
        H.Check(game.Player1.DeckZone.All(c => c.Cost == 1), "they cost (1)");
        H.Play(game, Coin);
        H.Eq(2, game.Player1.DeckZone.Count, "not for a spell");
    }

    [CardTest("DALA_748", "DALA_748e")]
    private static void ElixirOfVileMakesSpellsCostHealth()
    {
        Game game = H.NewGame();
        Passive(game, game.Player1, "DALA_748");
        H.Play(game, Fireball, game.Player2.Hero);
        H.Eq(26, game.Player1.Hero.Health, "4 Health instead of Mana");
        H.Eq(10, game.Player1.RemainingMana, "no Mana spent");
    }

    // ------------------------------------------------------------------ treasures

    [CardTest("DALA_702", "DALA_702e")]
    private static void GnomishArmyKnifeGivesSevenKeywords()
    {
        Game game = H.NewGame();
        Minion yeti = H.Summon(game.Player1, Yeti);
        H.Play(game, "DALA_702", yeti);
        H.Check(yeti.HasCharge && yeti.HasWindfury && yeti.HasDivineShield && yeti.HasLifeSteal && yeti.Poisonous
            && yeti.HasTaunt && yeti.HasStealth, "Charge, Windfury, Divine Shield, Lifesteal, Poisonous, Taunt and Stealth");
    }

    [CardTest("DALA_703", "GBL_009e")]
    private static void TheMuscleAddsThreeFreeCards()
    {
        Game game = H.NewGame();
        H.Play(game, "DALA_703");
        H.Eq(3, game.Player1.HandZone.Count, "three cards");
        H.Check(game.Player1.HandZone.All(c => c.Cost == 0), "they cost (0)");
    }

    [CardTest("DALA_705")]
    private static void GrimmerPatronCopiesItselfAtTheEndOfTheTurn()
    {
        Game game = H.NewGame();
        H.Play(game, "DALA_705");
        H.EndTurn(game);
        H.Eq(2, OnBoard(game.Player1, "DALA_705"), "a copy");
    }

    [CardTest("DALA_706")]
    private static void EvilPropagandaTakesAllEnemyMinions()
    {
        Game game = H.NewGame();
        H.Summon(game.Player2, Yeti); H.Summon(game.Player2, Wisp);
        H.Play(game, "DALA_706");
        H.Eq(2, game.Player1.BoardZone.Count, "both are mine");
        H.Eq(0, game.Player2.BoardZone.Count, "none left");
    }

    [CardTest("DALA_707")]
    private static void LoyalHenchmanDrawsItselfAtStartupFromDeepInTheDeck()
    {
        foreach (int precedingCards in new[] { 0, 8 })
        {
            var game = new Game(new GameConfig
            {
                StartPlayer = 1, Shuffle = false, SkipMulligan = true, FillDecks = false, History = true,
                Player1HeroClass = CardClass.MAGE, Player2HeroClass = CardClass.WARRIOR,
                Player1Deck = Enumerable.Repeat(H.Card(Yeti), precedingCards).Append(H.Card("DALA_707"))
                    .Concat(Enumerable.Repeat(H.Card(Yeti), 10)).ToList(),
                Player2Deck = Enumerable.Repeat(H.Card(Yeti), 10).ToList()
            });
            var henchman = game.Player1.DeckZone.Single(card => card.Card.Id == "DALA_707");
            game.StartGame();
            H.Eq(game.Player1.HandZone, henchman.Zone, "the original Henchman reaches the opening hand");
            H.Eq(precedingCards == 0 ? 4 : 5, game.Player1.HandZone.Count,
                "Henchman adds a draw only when the opening deal leaves it in the deck");
        }
    }

    [CardTest("DALA_707", "DALA_707e")]
    private static void LoyalHenchmanGrowsInHand()
    {
        Game game = H.NewGame();
        var hench = (Minion)H.Give(game.Player1, "DALA_707");
        Round(game);
        H.Check(hench.AttackDamage == 2 && hench.Health == 2, "+1/+1 each turn in hand");
        H.Check(hench.HasTaunt, "Taunt");
    }

    [CardTest("DALA_708")]
    private static void UntoldSplendorShufflesFiveTreasures()
    {
        Game game = H.NewGame();
        SetDeck(game.Player1);
        H.Play(game, "DALA_708");
        H.Eq(5, game.Player1.DeckZone.Count, "five treasures");
        H.Check(game.Player1.DeckZone.All(c => c.Card.Id.StartsWith("DALA_7") && c.Card.Id != "DALA_708"), "Heist treasures");
    }

    [CardTest("DALA_709")]
    private static void GoldenCandleReplacesAllOtherCardsWithLegendaries()
    {
        foreach (bool history in new[] { true, false })
        {
            Game game = H.NewGame(history: history);
            H.Summon(game.Player2, Yeti);
            H.Give(game.Player2, Fireball);
            H.Give(game.Player1, Fireball);
            H.Play(game, "DALA_709");
            foreach (var owner in new[] { game.Player1, game.Player2 })
                foreach (IPlayable p in owner.HandZone.Concat(owner.BoardZone).Concat(owner.DeckZone).Where(p => p.Card.Id != "DALA_709"))
                {
                    H.Check(p.Card.Rarity == Rarity.LEGENDARY && p.Card.Type == CardType.MINION, "a Legendary minion: " + p.Card.Id);
                    H.Eq(1, p[GameTag.PREMIUM], "every replacement is golden");
                }
            H.Eq("DALA_709", game.Player1.BoardZone.Single().Card.Id, "the Candle keeps its original identity");
        }
    }

    [CardTest("DALA_712")]
    private static void OrbOfTheUntoldSplitsTwentyDamage()
    {
        Game game = H.NewGame();
        Minion a = H.Summon(game.Player2, "EX1_543"), b = H.Summon(game.Player2, "EX1_543"); // 8/8 each
        H.Play(game, "DALA_712");
        H.Eq(20, a.Damage + b.Damage + (30 - game.Player2.Hero.Health), "20 damage in all");
    }

    [CardTest("DALA_713")]
    private static void ElderTaggawagHitsEnemiesAndReturnsToTheDeck()
    {
        Game game = H.NewGame();
        SetDeck(game.Player1);
        Minion enemy = H.Summon(game.Player2, Yeti);
        var tag = (Minion)H.Play(game, "DALA_713");
        H.Eq(4, enemy.Damage, "4 damage to enemy minions");
        H.Kill(game, tag);
        H.Eq(1, InDeck(game.Player1, "DALA_713"), "Deathrattle: back in the deck");
    }

    [CardTest("DALA_714", "DALA_714a", "DALA_714b", "DALA_714c")]
    private static void TheCandlesTwinspellsThreeTimes()
    {
        Game game = H.NewGame();
        Minion big = H.Summon(game.Player2, "EX1_543");
        foreach (string next in new[] { "DALA_714a", "DALA_714b", "DALA_714c" })
        {
            IPlayable card = game.Player1.HandZone.LastOrDefault() ?? H.Give(game.Player1, "DALA_714");
            game.Player1.UsedMana = 0;
            H.Play(game, card);
            H.Eq(next, game.Player1.HandZone.Last().Card.Id, "a copy with one Twinspell less");
        }
        game.Player1.UsedMana = 0;
        H.Play(game, game.Player1.HandZone.Single());
        H.Eq(0, game.Player1.HandZone.Count, "the last copy is gone");
        H.Check(big.IsDead || big.Damage == 12, "3 damage four times");
    }

    [CardTest("DALA_715", "DALA_715e")]
    private static void OverpoweredReplaysCardsThisTurn()
    {
        Game game = H.NewGame();
        H.Play(game, "DALA_715");
        H.Play(game, Moonfire, game.Player2.Hero);
        H.Eq(58, game.Player1.Hero.Health + game.Player2.Hero.Health, "a spell cast again (a random target)");
        H.Play(game, Wisp);
        H.Eq(2, OnBoard(game.Player1, Wisp), "a minion played again");
        Round(game);
        H.Play(game, Wisp);
        H.Eq(3, OnBoard(game.Player1, Wisp), "this turn only");
    }

    [CardTest("DALA_715", "DALA_715e")]
    private static void OverpoweredReplaysHeroesWithoutTheirBattlecryAndReplaysLocations()
    {
        var game = H.NewGame();
        var owner = game.Player1;
        H.Play(game, "DALA_715");
        owner.UsedMana = 0;
        var jaina = H.Play(game, "ICC_833");
        H.Check(owner.Hero.Id != jaina.Id && owner.Hero.Card.Id == jaina.Card.Id, "the replayed hero replaces the played hero");
        H.Eq(1, owner.BoardZone.Count, "only the original hero's Battlecry summons a Water Elemental");

        owner.UsedMana = 0;
        var location = H.Play(game, "CORE_REV_990");
        var locations = owner.BoardZone.GetLocations();
        H.Eq(2, locations.Count(l => l.Card.Id == location.Card.Id), "both the played and replayed locations enter play");
    }

    [CardTest("DALA_716", "DALA_716t")]
    private static void FlyByShufflesAKadoomBot()
    {
        Game game = H.NewGame();
        SetDeck(game.Player2);
        H.Play(game, "DALA_716");
        H.Eq(1, InDeck(game.Player2, "DALA_716t"), "into the opponent's deck");
        Generic.InsertIntoDeck(game.Player2, Entity.FromCard(game.Player2, H.Card(Yeti)), position: 0);
        H.EndTurn(game);
        H.Check(game.Player2.Hero.IsDead, "drawn: 50 damage");
        H.Eq(1, InDeck(game.Player2, Yeti), "lethal damage stops the replacement draw");

        game = H.NewGame();
        game.Player2.Hero.Armor = 25;
        SetDeck(game.Player2, "DALA_716t", Yeti);
        H.EndTurn(game);
        H.Eq(5, game.Player2.Hero.Health, "armor lets the drawer survive");
        H.Eq(Yeti, game.Player2.HandZone.Single().Card.Id, "survivor draws a replacement");
        H.Eq(1, game.HistoryFacts.Query.Casts().Count(c => c.DbfId == H.Card("DALA_716t").AssetId
            && c.CasterKind == HistoryCastKind.Drawn && c.Outcome == HistoryCastOutcome.Completed), "Kadoom records a drawn cast");
    }

    [CardTest("DALA_720")]
    private static void SwampqueensCallTransformsYourMinionsIntoLegendaries()
    {
        Game game = H.NewGame();
        H.Summon(game.Player1, Wisp); H.Summon(game.Player1, Raptor);
        Minion enemy = H.Summon(game.Player2, Wisp);
        H.Play(game, "DALA_720");
        H.Check(game.Player1.BoardZone.All(m => m.Card.Rarity == Rarity.LEGENDARY), "Legendary minions");
        H.Eq(Wisp, enemy.Card.Id, "only mine");
    }

    [CardTest("DALA_722")]
    private static void AnnoyOHornFillsTheBoard()
    {
        Game game = H.NewGame();
        H.Summon(game.Player1, Wisp);
        H.Play(game, "DALA_722");
        H.Eq(7, game.Player1.BoardZone.Count, "a full board");
        H.Check(game.Player1.BoardZone.Skip(1).All(m => new[] { "BOT_911", "GVG_085", "OG_145" }.Contains(m.Card.Id)), "annoying minions");
    }

    [CardTest("DALA_723", "DALA_723e")]
    private static void HyperblasterMakesTheHeroImmuneWhileAttacking()
    {
        Game game = H.NewGame();
        H.Play(game, "DALA_723");
        Minion yeti = H.Summon(game.Player2, Yeti);
        H.Attack(game, game.Player1.Hero, yeti);
        H.Eq(30, game.Player1.Hero.Health, "Immune while attacking");
        H.Check(yeti.IsDead, "Poisonous");
        H.Check(!game.Player1.Hero.IsImmune, "not afterwards");
    }

    [CardTest("DALA_724", "DALA_724e")]
    private static void BigBoombaDestroysAllMinionsTwice()
    {
        Game game = H.NewGame();
        H.Summon(game.Player1, Yeti); H.Summon(game.Player2, Yeti);
        H.Play(game, "DALA_724");
        H.Eq(0, game.Player1.BoardZone.Count + game.Player2.BoardZone.Count, "all minions destroyed");
        H.EndTurn(game);
        H.Summon(game.Player2, Yeti);
        H.EndTurn(game);
        H.Eq(0, game.Player2.BoardZone.Count, "again at the start of my next turn");
        H.Summon(game.Player2, Yeti);
        Round(game);
        H.Eq(1, game.Player2.BoardZone.Count, "only once more");
    }

    [CardTest("DALA_725", "DALA_725e")]
    private static void BananaSplitBuffsAndCopies()
    {
        Game game = H.NewGame();
        Minion raptor = H.Summon(game.Player1, Raptor);
        H.Play(game, "DALA_725", raptor);
        H.Eq(3, OnBoard(game.Player1, Raptor), "two copies");
        H.Check(game.Player1.BoardZone.All(m => m.AttackDamage == 5 && m.Health == 4), "all +2/+2");
    }

    [CardTest("DALA_726")]
    private static void MasterSchemeUpgradesEachTurn()
    {
        Game game = H.NewGame();
        H.Summon(game.Player1, "CS2_142"); // Kobold Geomancer: Spell Damage +1.
        IPlayable scheme = H.Give(game.Player1, "DALA_726");
        Round(game);
        Round(game);
        int hand = game.Player1.HandZone.Count;
        H.Play(game, scheme, game.Player2.Hero);
        H.Eq(26, game.Player2.Hero.Health, "3 Scheme damage plus 1 Spell Damage");
        H.Eq(3, game.Player1.Hero.Armor, "3 Armor");
        H.Eq(3, OnBoard(game.Player1, "GVG_110t"), "3 Boom Bots");
        H.Eq(hand - 1 + 3, game.Player1.HandZone.Count, "3 cards drawn");
    }

    [CardTest("DALA_727", "DALA_727e")]
    private static void SowTheSeedsBuffsMinionsInTheDeck()
    {
        Game game = H.NewGame();
        SetDeck(game.Player1, Yeti, Fireball);
        H.Play(game, "DALA_727");
        var yeti = (Minion)game.Player1.DeckZone.First(c => c.Card.Id == Yeti);
        H.Check(yeti.AttackDamage == 7 && yeti.Health == 8, "+3/+3");
    }

    [CardTest("DALA_729")]
    private static void DagwikStealsACardAfterAttackingAHero()
    {
        Game game = H.NewGame();
        Minion dag = H.Summon(game.Player1, "DALA_729");
        var stolen = H.Give(game.Player2, Wrath);
        Generic.AddEnchantmentBlock(game, H.Card("DALA_914e"), game.Player2.Hero, stolen);
        TemporaryRules.Make(stolen);
        var attachments = stolen.AppliedEnchantments.ToArray();
        int cost = stolen.Cost;
        H.Check(dag.HasStealth, "Stealth");
        H.Attack(game, dag, game.Player2.Hero);
        H.Check(game.Player1.HandZone.Single() == stolen && stolen.Controller == game.Player1, "same card stolen");
        H.Eq(0, game.Player2.HandZone.Count, "gone from their hand");
        H.Eq(cost, stolen.Cost, "stolen card retains its effective cost");
        H.Check(TemporaryRules.IsTemporary(stolen) && attachments.All(e => e.Controller == game.Player1
            && stolen.AppliedEnchantments.Contains(e)), "Temporary and cost attachments move intact");
        H.Check(stolen.ChooseOnePlayables.Length == 2 && stolen.ChooseOnePlayables.All(option =>
            option.Controller == game.Player1 && option.Zone == game.Player1.SetasideZone), "Choose One options move too");
        var transfer = game.HistoryFacts.Query.Transfers().Single(f => f.EntityId == stolen.Id);
        H.Check(transfer.FromControllerId == game.Player2.Id && transfer.ControllerId == game.Player1.Id
            && transfer.FromZone == Zone.HAND && transfer.SourceId == dag.Id, "transfer fact names both owners and Dagwik");
    }

    [CardTest("DALA_730")]
    private static void MurgathaOverloadsTheOpponent()
    {
        Game game = H.NewGame();
        var overloaded = new System.Collections.Generic.List<Controller>();
        game.TriggerManager.OverloadTrigger += sender => overloaded.Add(sender.Controller);
        H.Summon(game.Player1, "DALA_730");
        H.Play(game, Wisp);
        H.Play(game, Coin);
        H.Eq(2, game.Player2.OverloadOwed, "one per card played");
        H.Eq(2, game.Player2.OverloadThisGame, "both crystals count toward cumulative Overload");
        H.Check(overloaded.SequenceEqual(new[] { game.Player2, game.Player2 }), "each trigger sees the affected opponent");
    }

    // ------------------------------------------------------------------ twists

    [CardTest("DALA_829", "DALA_829t")]
    private static void TheCoffersGivesTheOpponentACacheOfCash()
    {
        Game game = H.NewGame();
        Passive(game, game.Player1, "DALA_829");
        Minion cache = game.Player2.BoardZone.Single();
        H.Eq("DALA_829t", cache.Card.Id, "a Cache of Cash for the opponent");
        H.Kill(game, cache);
        H.Eq(2, InHand(game.Player1, Coin), "two Coins for me");
        H.Eq(2, InHand(game.Player2, Coin), "two for its owner");
    }

    [CardTest("DALA_830")]
    private static void TheFinaleDoesNothingInAGame()
    {
        Game game = H.NewGame();
        Passive(game, game.Player1, "DALA_830");
        H.Eq(0, game.Player1.BoardZone.Count + game.Player2.BoardZone.Count, "nothing in play");
    }

    [CardTest("DALA_831", "DALA_831e", "DALA_831e2")]
    private static void StenchSwapsBothSidesOncePerMinion()
    {
        Game game = H.NewGame();
        var inHand = (Minion)H.Give(game.Player1, Yeti);
        var opponent = H.Summon(game.Player2, Raptor);
        Passive(game, game.Player1, "DALA_831");
        H.Check(inHand.AttackDamage == 5 && inHand.Health == 4 && opponent.AttackDamage == 2 && opponent.Health == 3,
            "hand and opposing board swap Attack and Health");
        H.Play(game, inHand);
        H.Check(inHand.AttackDamage == 5 && inHand.Health == 4, "a played minion keeps its swapped stats");
        var deck = (Minion)H.Top(game.Player2, Yeti);
        H.Check(deck.AttackDamage == 5 && deck.Health == 4, "a generated card in the other deck is swapped");
        var summoned = H.Summon(game.Player1, Raider);
        H.Check(summoned.AttackDamage == 1 && summoned.Health == 2 && Has(summoned, "DALA_831e2"), "later summons carry Stinky");
        SabberStoneCore.Actions.Generic.ChangeEntityBlock(game.Player1, summoned, H.Card(Yeti), true);
        H.Check(summoned.AttackDamage == 5 && summoned.Health == 4, "the transformed body has the new swapped stats");
    }

    [CardTest("DALA_831", "DALA_831e2")]
    private static void AZeroAttackEggDiesAfterEnteringPlayInTheUnderbelly()
    {
        Game game = H.NewGame();
        Passive(game, game.Player1, "DALA_831");
        var egg = (Minion)H.Give(game.Player1, "FP1_007");
        H.Check(egg.AttackDamage == 2 && egg.Health == 0 && egg.Zone == game.Player1.HandZone, "the hand keeps the 2/0 egg");
        H.Play(game, egg);
        H.Check(egg.Zone == game.Player1.GraveyardZone && OnBoard(game.Player1, "FP1_007t") == 1,
            "its zero Health kills it on the board and its Deathrattle hatches one Nerubian");
    }

    [CardTest("DALA_832", "DALA_832t")]
    private static void ThePrisonsReleaseTheirMinionAfterItsCostInTurns()
    {
        Game game = H.NewGame();
        Passive(game, game.Player1, "DALA_832");
        Minion prison = game.Player1.BoardZone.Single();
        H.Eq("DALA_832t", prison.Card.Id, "a Violet Prison");
        H.Eq("DALA_832t", game.Player2.BoardZone.Single().Card.Id, "each player");
        Card inside = Cards.FromAssetId(prison[GameTag.ALTERNATE_MOUSE_OVER_CARD]);
        for (int i = 0; i < System.Math.Max(1, inside.Cost); i++) Round(game);
        H.Eq(inside.Id, game.Player1.BoardZone.Single().Card.Id, "released after its Cost in turns");
    }

    [CardTest("DALA_832t")]
    private static void AReleasedRushMinionCanAttackMinionsImmediately()
    {
        Game game = H.NewGame();
        Passive(game, game.Player1, "DALA_832");
        Minion prison = game.Player1.BoardZone.Single();
        var rush = H.Card("GIL_803"); // Militia Commander
        prison[GameTag.ALTERNATE_MOUSE_OVER_CARD] = rush.AssetId;
        prison[GameTag.TAG_SCRIPT_DATA_NUM_1] = rush.Cost - 1;
        Round(game);
        H.Check(prison.Card.Id == rush.Id && !prison.IsExhausted && prison.AttackableByRush, "Rush can attack minions on release");
    }

    [CardTest("DALA_833", "DALA_833t", "DALA_833t2", "DALA_833t3", "DALA_833t4")]
    private static void TheCartsSummonThreeCartsEach()
    {
        var carts = new System.Collections.Generic.HashSet<string>();
        for (int seed = 1; seed <= 12 && carts.Count < 4; seed++)
        {
            Game game = H.NewGame(seed: seed);
            Passive(game, game.Player1, "DALA_833");
            foreach (var side in new[] { game.Player1, game.Player2 })
            {
                H.Eq(3, side.BoardZone.Count, "three carts per side");
                H.Check(side.BoardZone.All(cart => cart.Untouchable), "carts cannot be targeted");
                carts.UnionWith(side.BoardZone.Select(cart => cart.Card.Id));
                for (int i = 0; i < 4; i++) H.Summon(side, Wisp);
                H.Check(side.BoardZone.IsFull, "four minions fill the remaining slots");
            }
        }
        H.Check(carts.SetEquals(new[] { "DALA_833t", "DALA_833t2", "DALA_833t3", "DALA_833t4" }), "all four carts appear");
    }
}
