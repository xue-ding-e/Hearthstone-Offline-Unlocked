using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Model.RandomPools;
using static HK;

/// <summary>The Dalaran Heist: the player heroes' Hero Powers (two per class).</summary>
internal static class HeistHeroPowerTests
{
    [CardTest("DALA_Druid_HP1")]
    private static void LifebloomRestoresAMinionToFullHealth()
    {
        Game game = H.NewGame();
        Minion yeti = H.Summon(game.Player1, Yeti);
        Hurt(yeti, 4);
        Use(game, "DALA_Druid_HP1", yeti);
        H.Eq(0, yeti.Damage, "full Health");
    }

    [CardTest("DALA_Druid_HP2", "DALA_Druid_HP2e")]
    private static void TouchOfBarkGivesPlusOnePlusOne()
    {
        Game game = H.NewGame();
        Minion yeti = H.Summon(game.Player2, Yeti);
        Use(game, "DALA_Druid_HP2", yeti);
        H.Check(yeti.AttackDamage == 5 && yeti.Health == 6, "+1/+1, any minion");
    }

    [CardTest("DALA_Hunter_HP1", "DALA_Hunter_HP1e")]
    private static void OpportunistGivesPlusTwoAttackThisTurn()
    {
        Game game = H.NewGame();
        Minion yeti = H.Summon(game.Player1, Yeti);
        Use(game, "DALA_Hunter_HP1", yeti);
        H.Eq(6, yeti.AttackDamage, "+2 Attack");
        H.EndTurn(game);
        H.Eq(4, yeti.AttackDamage, "this turn only");
    }

    [CardTest("DALA_Mage_HP1", "DALA_Mage_HP1e")]
    private static void BurningWitReducesARandomCardByTwo()
    {
        Game game = H.NewGame();
        IPlayable ball = H.Give(game.Player1, Fireball);
        Use(game, "DALA_Mage_HP1");
        H.Eq(2, ball.Cost, "(2) less");
        game = H.NewGame();
        Use(game, "DALA_Mage_HP1");
        H.Eq(0, game.Player1.HandZone.Count, "an empty hand: nothing");
    }

    [CardTest("DALA_Mage_HP2")]
    private static void FrostburnFreezesThenDamagesAFrozenCharacter()
    {
        Game game = H.NewGame();
        Minion yeti = H.Summon(game.Player2, Yeti);
        Use(game, "DALA_Mage_HP2", yeti);
        H.Check(yeti.IsFrozen && yeti.Damage == 0, "Freeze");
        Power(game, game.Player1, "DALA_Mage_HP2");
        H.HeroPower(game, yeti);
        H.Eq(2, yeti.Damage, "already Frozen: 2 damage");
    }

    [CardTest("DALA_Paladin_HP1")]
    private static void BackupAddsThreeRecruits()
    {
        Game game = H.NewGame();
        Use(game, "DALA_Paladin_HP1");
        H.Eq(3, InHand(game.Player1, "CS2_101t"), "three Silver Hand Recruits");
    }

    [CardTest("DALA_Paladin_HP2")]
    private static void BoonOfLightGivesAFriendlyMinionDivineShield()
    {
        Game game = H.NewGame();
        Minion yeti = H.Summon(game.Player1, Yeti);
        Minion enemy = H.Summon(game.Player2, Yeti);
        var power = Power(game, game.Player1, "DALA_Paladin_HP2");
        H.Check(H.CanPlay(game, power, yeti) && !H.CanPlay(game, power, enemy), "offers the friendly minion only");
        H.HeroPower(game, yeti);
        H.Check(yeti.HasDivineShield, "Divine Shield");
    }

    [CardTest("DALA_Priest_HP1", "DALA_Priest_HP1e")]
    private static void DistortSwapsAttackAndHealth()
    {
        Game game = H.NewGame();
        Minion raptor = H.Summon(game.Player2, Raptor);
        Use(game, "DALA_Priest_HP1", raptor);
        H.Check(raptor.AttackDamage == 2 && raptor.Health == 3, "3/2 becomes 2/3");
    }

    [CardTest("DALA_Priest_HP2", "DALA_Priest_HP2e")]
    private static void SootheLowersAttackUntilTheNextTurn()
    {
        Game game = H.NewGame();
        Minion yeti = H.Summon(game.Player2, Yeti);
        Use(game, "DALA_Priest_HP2", yeti);
        H.Eq(2, yeti.AttackDamage, "-2 Attack");
        H.EndTurn(game);
        H.Eq(2, yeti.AttackDamage, "through the opponent's turn");
        H.EndTurn(game);
        H.Eq(4, yeti.AttackDamage, "gone at the start of my next turn");
    }

    [CardTest("DALA_Rogue_HP1")]
    private static void YoinkAddsACardFromAnotherClass()
    {
        Game game = H.NewGame(p1: CardClass.ROGUE);
        Use(game, "DALA_Rogue_HP1");
        Card card = game.Player1.HandZone.Single().Card;
        H.Check(card.Class != CardClass.ROGUE && card.Class != CardClass.NEUTRAL, "another class: " + card.Class);
    }

    [CardTest("DALA_Rogue_HP1")]
    private static void YoinkFindsMulticlassCardsOutsideTheCurrentHeroClass()
    {
        var game = H.NewGame(p1: CardClass.ROGUE, poolFormat: GenerationFormat.Wild);
        var owner = game.Player1;
        var eligible = MatchRandomPool.For(game, PoolDestination.Hand, controller: owner).All
            .Where(c => c.Class != CardClass.INVALID && !CardClassRules.IsAllowedInDeck(c, CardClass.ROGUE)).ToArray();
        int seed = Enumerable.Range(1, 20000).First(seed =>
            eligible[new Util.DeepCloneableRandom(seed).Next(eligible.Length)].Class == CardClass.NEUTRAL);
        var expected = eligible[new Util.DeepCloneableRandom(seed).Next(eligible.Length)];
        game.SetRandomSeed(seed);

        Use(game, "DALA_Rogue_HP1");

        H.Eq(expected.Id, owner.HandZone.Single().Card.Id,
            "Yoink can roll a multiclass card that omits Rogue and has a neutral class field");
    }

    [CardTest("DALA_Rogue_HP2")]
    private static void CutlessDamagesAnUndamagedMinion()
    {
        Game game = H.NewGame();
        Minion fresh = H.Summon(game.Player2, Yeti), hurt = H.Summon(game.Player2, Yeti);
        Hurt(hurt, 1);
        var power = Power(game, game.Player1, "DALA_Rogue_HP2");
        H.Check(H.CanPlay(game, power, fresh) && !H.CanPlay(game, power, hurt), "offers the undamaged minion only");
        H.HeroPower(game, fresh);
        H.Eq(2, fresh.Damage, "2 damage");
    }

    [CardTest("DALA_Shaman_HP1")]
    private static void EvolutionTransformsIntoOneCostingOneMore()
    {
        Game game = H.NewGame();
        Minion raptor = H.Summon(game.Player1, Raptor);
        Use(game, "DALA_Shaman_HP1", raptor);
        H.Eq(3, game.Player1.BoardZone.Single().Card.Cost, "a 3-Cost minion from a 2-Cost one");
    }

    [CardTest("DALA_Shaman_HP2")]
    private static void RefreshDrawsAndOverloads()
    {
        Game game = H.NewGame();
        Use(game, "DALA_Shaman_HP2");
        H.Eq(1, game.Player1.HandZone.Count, "a card");
        H.Eq(1, game.Player1.OverloadOwed, "Overload: (1)");
    }

    [CardTest("DALA_Warlock_HP1")]
    private static void PainSplitHurtsBothSides()
    {
        Game game = H.NewGame();
        Use(game, "DALA_Warlock_HP1", game.Player2.Hero);
        H.Eq(28, game.Player1.Hero.Health, "take 2");
        H.Eq(28, game.Player2.Hero.Health, "deal 2");
    }

    [CardTest("DALA_Warlock_HP2")]
    private static void ThePactSummonsAnImp()
    {
        Game game = H.NewGame();
        Use(game, "DALA_Warlock_HP2");
        H.Eq(28, game.Player1.Hero.Health, "take 2");
        Minion imp = game.Player1.BoardZone.Single();
        H.Check(imp.AttackDamage == 2 && imp.Health == 2, "a 2/2 Imp");
    }

    [CardTest("DALA_Warrior_HP1", "DALA_Warrior_HP1e")]
    private static void InvigoratingBrewDamagesAndBuffs()
    {
        Game game = H.NewGame();
        Minion yeti = H.Summon(game.Player1, Yeti);
        Use(game, "DALA_Warrior_HP1", yeti);
        H.Eq(1, yeti.Damage, "1 damage");
        H.Eq(6, yeti.AttackDamage, "+2 Attack");
    }

    [CardTest("DALA_Warrior_HP2", "DALA_Warrior_HP2t")]
    private static void UndermineShufflesExplosivesThatHurtWhenDrawn()
    {
        Game game = H.NewGame();
        SetDeck(game.Player2);
        Use(game, "DALA_Warrior_HP2");
        H.Eq(2, InDeck(game.Player2, "DALA_Warrior_HP2t"), "two Explosives in the opponent's deck");
        Generic.InsertIntoDeck(game.Player2, Entity.FromCard(game.Player2, H.Card(Yeti)), position: 0);

        H.EndTurn(game);

        H.Eq(24, game.Player2.Hero.Health, "both Explosives cast for 3 damage each");
        H.Eq(Yeti, game.Player2.HandZone.Single().Card.Id, "replacement draws chain to the ordinary card");
        H.Eq(2, game.Player2.GraveyardZone.Count(c => c.Card.Id == "DALA_Warrior_HP2t"), "both spells retire");
        H.Eq(2, game.HistoryFacts.Query.Casts().Count(c => c.DbfId == H.Card("DALA_Warrior_HP2t").AssetId
            && c.CasterKind == HistoryCastKind.Drawn && c.Outcome == HistoryCastOutcome.Completed), "both casts recorded as drawn");
    }
}
