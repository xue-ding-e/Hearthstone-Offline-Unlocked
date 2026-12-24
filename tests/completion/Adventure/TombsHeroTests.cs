using System;
using System.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using static HK;

/// <summary>Tombs of Terror: the explorers' Hero Powers and signature treasures.</summary>
internal static class TombsHeroTests
{
    private static readonly string[] Treasures =
    {
        "ULDA_001", "ULDA_004", "ULDA_006", "ULDA_008", "ULDA_012", "ULDA_013", "ULDA_034", "ULDA_035", "ULDA_036", "ULDA_040",
        "ULDA_041", "ULDA_043", "ULDA_044", "ULDA_110", "ULDA_111", "ULDA_112", "ULDA_113", "ULDA_114", "ULDA_115", "ULDA_118",
        "ULDA_202", "ULDA_301", "ULDA_306", "ULDA_307", "ULDA_403", "ULDA_406", "ULDA_407", "ULDA_503",
    };

    private const string Golem = "CS2_186"; // War Golem 7/7

    // ------------------------------------------------------------------ Reno Jackson

    [CardTest("ULDA_Reno_HP1")]
    private static void AmateurMageDealsOneDamageOrTwoWithCombo()
    {
        Game game = H.NewGame();
        Use(game, "ULDA_Reno_HP1", game.Player2.Hero);
        H.Eq(29, game.Player2.Hero.Health, "1 damage");
        game = H.NewGame();
        H.Play(game, Wisp);
        Use(game, "ULDA_Reno_HP1", game.Player2.Hero);
        H.Eq(28, game.Player2.Hero.Health, "Combo: 2 damage");
    }

    [CardTest("ULDA_Reno_HP2", "ULDA_Reno_HP2e")]
    private static void RelicologistBoostsTheNextSpellThisTurn()
    {
        Game game = H.NewGame();
        Use(game, "ULDA_Reno_HP2");
        H.Play(game, Moonfire, game.Player2.Hero);
        H.Eq(27, game.Player2.Hero.Health, "1 + 2");
        H.Play(game, Moonfire, game.Player2.Hero);
        H.Eq(26, game.Player2.Hero.Health, "only the next spell");

        game = H.NewGame();
        Use(game, "ULDA_Reno_HP2");
        Round(game);
        H.Play(game, Moonfire, game.Player2.Hero);
        H.Eq(29, game.Player2.Hero.Health, "only this turn");
    }

    [CardTest("ULDA_Reno_HP3")]
    private static void ArcaneCraftinessRepeatsItsVolleyWhenAMinionDies()
    {
        Game game = H.NewGame();
        Use(game, "ULDA_Reno_HP3");
        H.Eq(28, game.Player2.Hero.Health, "two missiles at the only enemy");
        for (int seed = 1; seed <= 6; seed++)
        {
            game = H.NewGame(seed: seed);
            for (int i = 0; i < 3; i++) H.Summon(game.Player2, Wisp);
            Use(game, "ULDA_Reno_HP3");
            int dead = 3 - game.Player2.BoardZone.Count, hits = 30 - game.Player2.Hero.Health + dead;
            H.Check(hits >= 2 && hits % 2 == 0, "missiles come in volleys of two (seed " + seed + "): " + hits);
            H.Check(dead == 0 || hits >= 4, "a volley that killed a minion was followed by another (seed " + seed + ")");
            H.Eq(30, game.Player1.Hero.Health, "enemies only");
        }
    }

    [CardTest("ULDA_203", "ULDA_203e")]
    private static void RenosLuckyHatGivesStatsAndSpellDamage()
    {
        Game game = H.NewGame();
        Minion yeti = H.Summon(game.Player1, Yeti);
        H.Play(game, "ULDA_203", yeti);
        H.Check(yeti.AttackDamage == 6 && yeti.Health == 7, "+2/+2");
        H.Play(game, Moonfire, game.Player2.Hero);
        H.Eq(27, game.Player2.Hero.Health, "Spell Damage +2");
    }

    [CardTest("ULDA_201")]
    private static void RenosCraftyLassoStealsACardAfterTheHeroAttacks()
    {
        Game game = H.NewGame();
        IPlayable theirs = H.Give(game.Player2, Fireball);
        H.Play(game, "ULDA_201");
        H.Attack(game, game.Player1.Hero, game.Player2.Hero);
        H.Check(game.Player1.HandZone.Single() == theirs && game.Player2.HandZone.Count == 0, "their card is in my hand");
    }

    [CardTest("ULDA_204")]
    private static void RenosMagicalTorchShufflesAStrongerCopyWithCombo()
    {
        Game game = H.NewGame();
        SetDeck(game.Player1);
        H.Play(game, "ULDA_204", game.Player2.Hero);
        H.Eq(26, game.Player2.Hero.Health, "4 damage");
        H.Eq(0, game.Player1.DeckZone.Count, "no Combo: no copy");
        H.Play(game, "ULDA_204", game.Player2.Hero);
        H.Eq(22, game.Player2.Hero.Health, "4 damage again");
        IPlayable copy = game.Player1.DeckZone.Single();
        H.Check(copy.Card.Id == "ULDA_204" && copy[GameTag.TAG_SCRIPT_DATA_NUM_1] == 6, "Combo: a copy that deals 2 more in the deck");
        Round(game);
        H.Play(game, game.Player1.HandZone.Single(c => c.Card.Id == "ULDA_204"), game.Player2.Hero);
        H.Eq(16, game.Player2.Hero.Health, "the copy deals 6");
    }

    [CardTest("ULDA_016", "ULDA_021", "ULDA_039")]
    private static void TombDiversTurnTheHeroPowerIntoATreasureCache()
    {
        foreach ((string id, int secrets) in new[] { ("ULDA_016", 6), ("ULDA_021", 3) })
        {
            Game game = H.NewGame();
            string before = game.Player1.Hero.HeroPower.Card.Id;
            game.Player1.NumSecretsPlayedThisGame = secrets - 1;
            H.Play(game, id);
            H.Eq(before, game.Player1.Hero.HeroPower.Card.Id, id + ": too few Secrets played");
            game.Player1.NumSecretsPlayedThisGame = secrets;
            H.Play(game, id);
            H.Eq("ULDA_039", game.Player1.Hero.HeroPower.Card.Id, id + ": the Hero Power is the Treasure Cache");
        }
        Game cache = H.NewGame();
        Use(cache, "ULDA_039");
        H.Check(cache.Player1.Choice != null && cache.Player1.Choice.Choices.Count == 3, "a Discover of three");
        H.Check(cache.Player1.Choice.Choices.All(c => Treasures.Contains(cache.IdEntityDic[c].Card.Id)), "Treasures");
        H.Choose(cache, 0);
        H.Check(Treasures.Contains(cache.Player1.HandZone.Single().Card.Id), "the Treasure is in hand");
    }

    [CardTest("ULDA_206")]
    private static void LeiFlamepawCastsYourSpellsAgainOnTheSameTarget()
    {
        Game game = H.NewGame();
        H.Summon(game.Player1, "ULDA_206");
        Minion a = H.Summon(game.Player2, Yeti), b = H.Summon(game.Player2, Yeti), weak = H.Summon(game.Player2, Wisp);
        H.Play(game, Moonfire, a);
        H.Check(a.Damage == 2 && b.Damage == 0, "cast again on the same target");
        H.Play(game, Moonfire, weak);
        H.Check(a.Damage == 2 && b.Damage == 0 && game.Player2.Hero.Health == 30, "a spell whose target died is not cast at something else");
        H.Play(game, Arcane);
        H.Check(a.Damage == 4 && b.Damage == 2, "a spell without a target is cast twice");
    }

    [CardTest("ULDA_207")]
    private static void TheGatlingWandImprovesWithEachSpellCast()
    {
        Game game = H.NewGame();
        H.Play(game, "ULDA_207");
        H.Eq(27, game.Player2.Hero.Health, "3 damage at first");

        game = H.NewGame();
        IPlayable wand = H.Give(game.Player1, "ULDA_207");
        H.Play(game, Moonfire, game.Player2.Hero);
        H.Play(game, Moonfire, game.Player2.Hero);
        H.Eq(5, wand[GameTag.TAG_SCRIPT_DATA_NUM_1], "its number follows the spells cast");
        Minion mine = H.Summon(game.Player1, Yeti), theirs = H.Summon(game.Player2, Golem);
        H.Play(game, wand);
        H.Eq(5, 28 - game.Player2.Hero.Health + theirs.Damage, "3 + 2 damage split among the enemies");
        H.Check(mine.Damage == 0 && game.Player1.Hero.Health == 30, "enemies only");
    }

    // ------------------------------------------------------------------ Sir Finley

    [CardTest("ULDA_Finley_HP1", "ULDA_Finley_HP1t")]
    private static void NewRecruitsSummonsAnAmalgamExplorer()
    {
        Game game = H.NewGame();
        Use(game, "ULDA_Finley_HP1");
        Minion amalgam = game.Player1.BoardZone.Single();
        H.Check(amalgam.Card.Id == "ULDA_Finley_HP1t" && amalgam.AttackDamage == 2 && amalgam.Health == 1, "a 2/1 Amalgam Explorer");
        H.Check(amalgam.IsRace(Race.MURLOC) && amalgam.IsRace(Race.MECHANICAL) && amalgam.IsRace(Race.TOTEM), "of every minion type");
    }

    [CardTest("ULDA_Finley_HP2")]
    private static void BubbleBlowerDiscoversABattlecryMinionAndOverloads()
    {
        Game game = H.NewGame();
        Use(game, "ULDA_Finley_HP2");
        H.Check(game.Player1.Choice != null, "a Discover");
        H.Check(game.Player1.Choice.Choices.Select(c => game.IdEntityDic[c].Card).All(card => card.Type == CardType.MINION
            && card[GameTag.BATTLECRY] > 0 && (card.Class == CardClass.SHAMAN || card.Class == CardClass.PALADIN)),
            "Shaman or Paladin minions with Battlecry");
        H.Choose(game, 0);
        H.Eq(1, game.Player1.HandZone.Count, "the pick is in hand");
        H.Eq(1, game.Player1.OverloadOwed, "Overload: (1)");
    }

    [CardTest("ULDA_Finley_HP3")]
    private static void PowerUpGivesDivineShieldAndWindfury()
    {
        Game game = H.NewGame();
        Minion yeti = H.Summon(game.Player1, Yeti);
        Use(game, "ULDA_Finley_HP3", yeti);
        H.Check(yeti.HasDivineShield && yeti.HasWindfury, "Divine Shield and Windfury");
    }

    [CardTest("ULDA_502", "ULDA_502e")]
    private static void FinleysPithHelmetBuffsHealthAndGoesBackIntoTheDeck()
    {
        Game game = H.NewGame();
        SetDeck(game.Player1);
        Minion mine = H.Summon(game.Player1, Yeti), theirs = H.Summon(game.Player2, Yeti);
        H.Play(game, "ULDA_502");
        H.Check(mine.Health == 7 && mine.AttackDamage == 4, "+2 Health");
        H.Eq(5, theirs.Health, "friendly minions only");
        H.Eq("ULDA_502", game.Player1.DeckZone.Single().Card.Id, "the card is in the deck again");
    }

    [CardTest("ULDA_501")]
    private static void MaxwellGainsAttackForEachOtherMinion()
    {
        Game game = H.NewGame();
        Minion maxwell = H.Summon(game.Player1, "ULDA_501");
        H.Eq(3, maxwell.AttackDamage, "alone");
        H.Summon(game.Player1, Wisp);
        H.Summon(game.Player2, Wisp);
        H.Eq(7, maxwell.AttackDamage, "+2 for each other minion, either side's");
        H.Summon(game.Player2, "UNG_829t2");
        H.Eq(7, maxwell.AttackDamage, "an Untouchable permanent does not count");
        H.Check(maxwell.IsRush && maxwell[GameTag.REBORN] == 1, "Rush and Reborn");
    }

    [CardTest("ULDA_505", "ULDA_505e")]
    private static void TruesilverLanceGainsDurabilityWhenYouOverload()
    {
        Game game = H.NewGame();
        H.Play(game, "ULDA_505");
        Weapon lance = game.Player1.Hero.Weapon;
        int durability = lance.Durability;
        H.Play(game, Moonfire, game.Player2.Hero);
        H.Eq(durability, lance.Durability, "no Overload");
        H.Play(game, Bolt, game.Player2.Hero);
        H.Eq(durability + 2, lance.Durability, "+2 Durability after an Overload");
        Hurt(game.Player1.Hero, 10);
        H.Attack(game, game.Player1.Hero, game.Player2.Hero);
        H.Eq(20 + lance.AttackDamage, game.Player1.Hero.Health, "Lifesteal");
    }

    [CardTest("ULDA_015", "ULDA_020")]
    private static void ScoutsShootARandomEnemyMinionAtTheEndOfTheTurn()
    {
        foreach ((string id, int damage) in new[] { ("ULDA_015", 4), ("ULDA_020", 6) })
        {
            Game game = H.NewGame();
            Minion scout = H.Summon(game.Player1, id), mine = H.Summon(game.Player1, Golem), theirs = H.Summon(game.Player2, Golem);
            H.Check(scout.HasCharge && scout.HasWindfury, id + ": Charge and Windfury");
            H.EndTurn(game);
            H.Eq(damage, theirs.Damage, id + ": damage to an enemy minion");
            H.Check(mine.Damage == 0 && game.Player2.Hero.Health == 30, id + ": nothing else");
        }
    }

    [CardTest("ULDA_507")]
    private static void KarlTheLostBringsSixRecruitsAndFortifiesEveryone()
    {
        Game game = H.NewGame();
        H.Play(game, "ULDA_507");
        H.Eq(7, game.Player1.BoardZone.Count, "Karl and six Recruits");
        H.Eq(6, OnBoard(game.Player1, "CS2_101t"), "Silver Hand Recruits");
        H.Check(game.Player1.BoardZone.All(m => m.HasTaunt && m.HasDivineShield), "all with Taunt and Divine Shield");
    }

    [CardTest("ULDA_010")]
    private static void ScalesOfJusticeTurnsAllMinionsIntoMurlocsAndFillsTheHand()
    {
        Game game = H.NewGame();
        H.Summon(game.Player1, Yeti);
        H.Summon(game.Player2, Golem);
        H.Play(game, "ULDA_010");
        foreach (Minion m in game.Player1.BoardZone.Concat(game.Player2.BoardZone))
            H.Check(m.IsRace(Race.MURLOC) && m.AttackDamage == 1 && m.Health == 1, "a 1/1 Murloc: " + m.Card.Id);
        H.Eq(2, game.Player1.BoardZone.Count + game.Player2.BoardZone.Count, "the same number of minions");
        H.Eq(10, game.Player1.HandZone.Count, "a full hand");
        H.Check(game.Player1.HandZone.All(c => c is Minion && c.Card.IsRace(Race.MURLOC) && c.Cost == 0), "Murlocs that cost (0)");
    }

    // ------------------------------------------------------------------ Elise Starseeker

    [CardTest("ULDA_Elise_HP1", "ULDA_Elise_HP1a", "ULDA_Elise_HP1b")]
    private static void ElisesMightChoosesArmorOrAttack()
    {
        Game game = H.NewGame();
        Power(game, game.Player1, "ULDA_Elise_HP1");
        H.HeroPower(game, null, 1);
        H.Check(game.Player1.Hero.Armor == 2 && game.Player1.Hero.AttackDamage == 0, "Defensive Posture: 2 Armor");

        game = H.NewGame();
        Power(game, game.Player1, "ULDA_Elise_HP1");
        H.HeroPower(game, null, 2);
        H.Check(game.Player1.Hero.Armor == 0 && game.Player1.Hero.AttackDamage == 2, "Offensive Posture: +2 Attack");
        H.Attack(game, game.Player1.Hero, game.Player2.Hero);
        H.Eq(28, game.Player2.Hero.Health, "the hero can attack with it");
        Round(game);
        H.Eq(0, game.Player1.Hero.AttackDamage, "this turn only");
    }

    [CardTest("ULDA_Elise_HP2")]
    private static void DruidicTeachingDrawsWhenTheTargetIsAtFullHealth()
    {
        Game game = H.NewGame();
        Hurt(game.Player1.Hero, 5);
        Use(game, "ULDA_Elise_HP2", game.Player1.Hero);
        H.Check(game.Player1.Hero.Health == 27 && game.Player1.HandZone.Count == 0, "2 Health; still damaged: no card");
        Minion yeti = H.Summon(game.Player1, Yeti);
        Hurt(yeti, 1);
        Use(game, "ULDA_Elise_HP2", yeti);
        H.Check(yeti.Damage == 0 && game.Player1.HandZone.Count == 1, "at full Health after it: a card");
    }

    [CardTest("ULDA_Elise_HP3")]
    private static void StarseekerAddsAMoonfireAfterEverySecondSpellOfATurn()
    {
        Game game = H.NewGame();
        Power(game, game.Player1, "ULDA_Elise_HP3");
        H.Check(game.Player1.Hero.HeroPower.IsPassiveHeroPower, "a Passive Hero Power");
        H.Play(game, Arcane);
        H.Eq(0, game.Player1.HandZone.Count, "one spell");
        H.Play(game, Arcane);
        H.Eq(Moonfire, game.Player1.HandZone.Single().Card.Id, "two spells: a Moonfire");
        H.Play(game, game.Player1.HandZone[0], game.Player2.Hero);
        H.Eq(0, game.Player1.HandZone.Count, "three");
        H.Play(game, Arcane);
        H.Eq(1, InHand(game.Player1, Moonfire), "four: another");
        Round(game);
        int held = game.Player1.HandZone.Count;
        H.Play(game, Arcane);
        H.Eq(held, game.Player1.HandZone.Count, "the count starts over each turn");
    }

    [CardTest("ULDA_303", "ULDA_303e")]
    private static void StarseekersToolsDiscoversACheaperMinionAndSpell()
    {
        Game game = H.NewGame(p1: CardClass.DRUID);
        H.Play(game, "ULDA_303");
        H.Check(game.Player1.Choice.Choices.All(c => game.IdEntityDic[c].Card.Type == CardType.MINION), "first a minion");
        H.Choose(game, 0);
        H.Check(game.Player1.Choice != null && game.Player1.Choice.Choices.All(c => game.IdEntityDic[c].Card.Type == CardType.SPELL), "then a spell");
        H.Choose(game, 0);
        H.Eq(2, game.Player1.HandZone.Count, "both are in hand");
        H.Check(game.Player1.HandZone[0] is Minion && game.Player1.HandZone[1] is Spell, "a minion and a spell");
        foreach (IPlayable card in game.Player1.HandZone)
            H.Eq(Math.Max(0, card.Card.Cost - 2), card.Cost, "it costs (2) less: " + card.Card.Id);
    }

    [CardTest("ULDA_305")]
    private static void ElisesMacheteSummonsTwoRushTreantsAfterTheHeroAttacks()
    {
        Game game = H.NewGame();
        H.Play(game, "ULDA_305");
        H.Attack(game, game.Player1.Hero, game.Player2.Hero);
        H.Eq(2, game.Player1.BoardZone.Count, "two minions");
        H.Check(game.Player1.BoardZone.All(m => m.Card.Name == "Treant" && m.AttackDamage == 2 && m.Health == 2 && m.IsRush), "2/2 Treants with Rush");
    }

    [CardTest("ULDA_003")]
    private static void AddarahShufflesAllEnemyMinionsIntoYourDeck()
    {
        Game game = H.NewGame();
        SetDeck(game.Player1);
        H.Summon(game.Player2, Yeti);
        H.Summon(game.Player2, Raptor);
        Minion mine = H.Summon(game.Player1, Wisp);
        H.Play(game, "ULDA_003");
        H.Eq(0, game.Player2.BoardZone.Count, "no enemy minion is left");
        H.Check(InDeck(game.Player1, Yeti) == 1 && InDeck(game.Player1, Raptor) == 1, "they are in my deck");
        H.Check(game.Player1.BoardZone.Contains(mine), "my own minions stay");
    }

    [CardTest("ULDA_017", "ULDA_022")]
    private static void NavigatorsCopyTheSpellsYouCastOnThem()
    {
        foreach (string id in new[] { "ULDA_017", "ULDA_022" })
        {
            Game game = H.NewGame();
            Minion navigator = H.Summon(game.Player1, id), other = H.Summon(game.Player1, Yeti);
            H.Play(game, Moonfire, other);
            H.Eq(0, game.Player1.HandZone.Count, id + ": a spell on another minion");
            H.Play(game, Moonfire, navigator);
            H.Eq(2, InHand(game.Player1, Moonfire), id + ": two copies of the spell cast on it");
        }
    }

    [CardTest("ULDA_302")]
    private static void AcademicResearchGainsMoreManaForEachFriendlyDeath()
    {
        Game game = H.NewGame();
        IPlayable research = H.Give(game.Player1, "ULDA_302");
        H.Kill(game, H.Summon(game.Player2, Wisp));
        H.Eq(1, Math.Max(1, research[GameTag.TAG_SCRIPT_DATA_NUM_1]), "an enemy minion's death does not count");
        H.Kill(game, H.Summon(game.Player1, Wisp));
        H.Kill(game, H.Summon(game.Player1, Wisp));
        H.Eq(3, research[GameTag.TAG_SCRIPT_DATA_NUM_1], "+1 for each friendly minion that died");
        game.Player1.BaseMana = 4;
        game.Player1.UsedMana = 0;
        H.Play(game, research);
        H.Eq(7, game.Player1.BaseMana, "that many Mana Crystals");
    }

    [CardTest("ULDA_304")]
    private static void StaffOfRenewalResurrectsTheSevenMostExpensiveMinionsWithTaunt()
    {
        Game game = H.NewGame();
        foreach (string id in new[] { Wisp, Yeti, Wisp, Golem, Wisp, Raptor, Wisp, Wisp, Wisp }) H.Kill(game, H.Summon(game.Player1, id));
        H.Kill(game, H.Summon(game.Player2, Golem));
        H.Play(game, "ULDA_304");
        H.Eq(7, game.Player1.BoardZone.Count, "seven minions");
        H.Check(OnBoard(game.Player1, Golem) == 1 && OnBoard(game.Player1, Yeti) == 1 && OnBoard(game.Player1, Raptor) == 1 && OnBoard(game.Player1, Wisp) == 4,
            "the most expensive ones first, friendly ones only");
        H.Check(game.Player1.BoardZone.All(m => m.HasTaunt), "with Taunt");
    }

    // ------------------------------------------------------------------ Brann Bronzebeard

    [CardTest("ULDA_Brann_HP1")]
    private static void SpreadShotAlsoHitsTheEnemyHero()
    {
        Game game = H.NewGame();
        Minion yeti = H.Summon(game.Player2, Yeti);
        Use(game, "ULDA_Brann_HP1", yeti);
        H.Check(yeti.Damage == 1 && game.Player2.Hero.Health == 29, "1 damage to the target, then 1 to the enemy hero");
    }

    [CardTest("ULDA_Brann_HP2")]
    private static void WellEquippedEquipsAWeaponWithOneDurability()
    {
        for (int seed = 1; seed <= 4; seed++)
        {
            Game game = H.NewGame(seed: seed);
            Use(game, "ULDA_Brann_HP2");
            Weapon weapon = game.Player1.Hero.Weapon;
            H.Check(weapon != null && weapon.Durability == 1, "a weapon with 1 Durability (seed " + seed + ")");
        }
    }

    [CardTest("ULDA_Brann_HP3")]
    private static void DinoTrackingMakesTheTurnsDrawADiscover()
    {
        Game game = H.NewGame();
        HeroPower power = Power(game, game.Player1, "ULDA_Brann_HP3");
        H.Check(power.IsPassiveHeroPower && !power.IsPlayable, "a Passive Hero Power");
        SetDeck(game.Player1, Yeti, Wisp, Raptor, Fireball);
        Round(game);
        H.Check(game.Player1.Choice != null, "the turn's draw is a choice");
        H.Eq(0, game.Player1.HandZone.Count, "nothing was drawn yet");
        var offered = game.Player1.Choice.Choices.Select(c => game.IdEntityDic[c].Card.Id).ToList();
        H.Check(offered.Count == 3 && offered.All(id => new[] { Yeti, Wisp, Raptor, Fireball }.Contains(id)), "three cards of the deck");
        H.Choose(game, 0);
        H.Eq(offered[0], game.Player1.HandZone.Single().Card.Id, "the chosen card is drawn");
        H.Eq(3, game.Player1.DeckZone.Count, "the others stay in the deck");
    }

    [CardTest("ULDA_401")]
    private static void OlFaithfulDamagesAllEnemiesAfterTheHeroAttacks()
    {
        Game game = H.NewGame();
        H.Play(game, "ULDA_401");
        int attack = game.Player1.Hero.AttackDamage;
        Minion theirs = H.Summon(game.Player2, Yeti), mine = H.Summon(game.Player1, Yeti);
        H.Attack(game, game.Player1.Hero, game.Player2.Hero);
        H.Eq(30 - attack - 1, game.Player2.Hero.Health, "the attack and 1 more");
        H.Check(theirs.Damage == 1 && mine.Damage == 0, "1 damage to the enemy minions");
    }

    [CardTest("ULDA_402", "ULDA_402e")]
    private static void BrannsSaddleMovesToAnotherBeastWhenItsBearerDies()
    {
        Game game = H.NewGame();
        Minion first = H.Summon(game.Player1, Raptor), second = H.Summon(game.Player1, Raptor), yeti = H.Summon(game.Player1, Yeti);
        Minion theirs = H.Summon(game.Player2, Raptor);
        IPlayable saddle = H.Give(game.Player1, "ULDA_402");
        H.Check(H.CanPlay(game, saddle, first) && !H.CanPlay(game, saddle, yeti) && !H.CanPlay(game, saddle, theirs), "a friendly Beast only");
        H.Play(game, saddle, first);
        H.Check(first.AttackDamage == 6 && first.Health == 5, "+3/+3");
        H.Kill(game, first);
        H.Check(second.AttackDamage == 6 && second.Health == 5 && Has(second, "ULDA_402e"), "the Saddle went to the other friendly Beast");
        H.Check(yeti.AttackDamage == 4 && theirs.AttackDamage == 3, "not to anything else");
    }

    [CardTest("ULDA_404")]
    private static void TitanForgedGrapnelDestroysTwoEnemyMinionsForArmor()
    {
        Game game = H.NewGame();
        H.Summon(game.Player2, Yeti);
        H.Summon(game.Player2, Raptor);
        H.Summon(game.Player2, Wisp);
        Minion mine = H.Summon(game.Player1, Yeti);
        H.Play(game, "ULDA_404");
        Minion left = game.Player2.BoardZone.Single();
        H.Eq(4 + 3 + 1 - left.AttackDamage, game.Player1.Hero.Armor, "Armor equal to the combined Attack of the two destroyed");
        H.Check(game.Player1.BoardZone.Contains(mine), "enemy minions only");
    }

    [CardTest("ULDA_018", "ULDA_018e", "ULDA_023", "ULDA_023e")]
    private static void ExcavatorsDrawThreeAndDiscountTheMinions()
    {
        foreach ((string id, int less) in new[] { ("ULDA_018", 2), ("ULDA_023", 5) })
        {
            Game game = H.NewGame();
            SetDeck(game.Player1, Yeti, Fireball, Golem, Wisp);
            H.Play(game, id);
            H.Eq(3, game.Player1.HandZone.Count, id + ": three cards");
            foreach (IPlayable card in game.Player1.HandZone)
                H.Eq(card is Minion ? Math.Max(0, card.Card.Cost - less) : card.Card.Cost, card.Cost, id + ": " + card.Card.Id);
            H.Eq(1, game.Player1.DeckZone.Count, id + ": the fourth stays");
        }
    }

    [CardTest("ULDA_002")]
    private static void FloSlatebrandAddsATreasureWhenPlayedAndWhenSheDies()
    {
        Game game = H.NewGame();
        Minion flo = (Minion)H.Play(game, "ULDA_002");
        H.Check(Treasures.Contains(game.Player1.HandZone.Single().Card.Id), "Battlecry: a Treasure");
        H.Kill(game, flo);
        H.Eq(2, game.Player1.HandZone.Count, "Deathrattle: another");
        H.Check(game.Player1.HandZone.All(c => Treasures.Contains(c.Card.Id)), "Treasures");
    }

    [CardTest("ULDA_405")]
    private static void BrannsEpicEggSummonsKingKrushWhenDamaged()
    {
        Game game = H.NewGame();
        Minion egg = H.Summon(game.Player1, "ULDA_405");
        H.Play(game, Moonfire, egg);
        H.Eq(1, OnBoard(game.Player1, "EX1_543"), "King Krush");
        H.Play(game, Moonfire, egg);
        H.Eq(2, OnBoard(game.Player1, "EX1_543"), "again each time it takes damage");
    }
}
