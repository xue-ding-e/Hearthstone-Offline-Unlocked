using System.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Model.Entities;
using static HK;

internal static class HeistDeckTests
{
    [CardTest("ICCA01_007", "ICCA01_008")]
    private static void EagerRogueStillDealsDefendingDamage()
    {
        var game = H.NewGame();
        var rogue = H.Summon(game.Player1, "ICCA01_007");
        var tank = H.Summon(game.Player2, "ICCA01_008");
        H.Check(tank.AttackDamage == 2 && tank.Health == 3, "Terrible Tank has its printed stats");
        H.Attack(game, rogue, game.Player2.Hero);
        H.Eq(30, game.Player2.Hero.Health, "an attacking Eager Rogue deals no damage");
        H.EndTurn(game);
        H.Attack(game, tank, rogue);
        H.Check(rogue.Zone == game.Player1.GraveyardZone && tank.Zone == game.Player2.GraveyardZone,
            "the defending Rogue deals its full 3 Attack");
    }

    [CardTest("BRMA01_3")]
    private static void UnsilencedBouncersSurviveBrawl()
    {
        var game = H.NewGame();
        var guaranteed = H.Summon(game.Player2, "BRMA01_3");
        H.Summon(game.Player1, "BRMA01_3").Silence();
        H.Summon(game.Player1, Yeti);
        H.Play(game, "EX1_407");
        H.Check(game.Player2.BoardZone.Single() == guaranteed && game.Player1.BoardZone.IsEmpty, "only the unsilenced Bouncer survives");
    }

    [CardTest("NEW1_016", "DAL_731")]
    private static void ParrotDrawsAPirateAndDuelSummonsOnlyMinions()
    {
        var game = H.NewGame();
        SetDeck(game.Player1, Fireball, "NEW1_025", Yeti);
        SetDeck(game.Player2, Fireball, Raider);
        H.Play(game, "NEW1_016");
        H.Eq(1, InHand(game.Player1, "NEW1_025"), "the only Pirate is drawn");
        H.Play(game, "DAL_731");
        H.Check(game.Player1.BoardZone.Single(m => m.Card.Id == Yeti).Health == 3 &&
            game.Player2.GraveyardZone.Any(p => p.Card.Id == Raider) && game.Player2.BoardZone.IsEmpty &&
            InDeck(game.Player1, Fireball) == 1 && InDeck(game.Player2, Fireball) == 1, "summoned minions exchange combat damage and leave spells in both decks");
    }

    [CardTest("DAL_742")]
    private static void MegaWindfuryIsFriendlyAndEndsWithItsSource()
    {
        var game = H.NewGame();
        var friendly = H.Summon(game.Player1, "EX1_021");
        var enemy = H.Summon(game.Player2, "EX1_021");
        var tempest = H.Summon(game.Player1, "DAL_742");
        H.Check(friendly[GameTag.MEGA_WINDFURY] == 1 && enemy[GameTag.MEGA_WINDFURY] == 0 &&
            tempest[GameTag.MEGA_WINDFURY] == 0, "the aura applies only to friendly Windfury minions");
        for (int swing = 0; swing < 4; swing++) H.Attack(game, friendly, game.Player2.Hero);
        H.Eq(22, game.Player2.Hero.Health, "four Thrallmar Farseer attacks are allowed");
        H.Kill(game, tempest);
        H.Eq(0, friendly[GameTag.MEGA_WINDFURY], "removing the source restores regular Windfury");
    }

    [CardTest("GVG_054", "GVG_065", "GVG_088", "GVG_112", "DALA_BOSS_14t")]
    private static void OgresMayHitEitherEnemyCharacter()
    {
        foreach (string id in new[] { "GVG_054", "GVG_065", "GVG_088", "GVG_112", "DALA_BOSS_14t" })
        {
            bool hitMinion = false, hitHero = false;
            for (int seed = 1; seed <= 24 && !(hitMinion && hitHero); seed++)
            {
                var game = H.NewGame(seed: seed);
                var owner = game.Player1;
                var enemy = game.Player2;
                ICharacter attacker;
                if (id == "GVG_054")
                {
                    H.Play(game, id);
                    attacker = owner.Hero;
                }
                else if (id == "GVG_112")
                {
                    H.Summon(enemy, id);
                    attacker = H.Summon(owner, Raider);
                }
                else attacker = H.Summon(owner, id == "DALA_BOSS_14t" ? Raider : id);
                var intended = enemy.BoardZone.FirstOrDefault() ?? H.Summon(enemy, id == "DALA_BOSS_14t" ? id : Yeti);
                H.Attack(game, attacker, intended);
                hitMinion |= enemy.Hero.Health == 30;
                hitHero |= enemy.Hero.Health < 30;
            }
            H.Check(hitMinion && hitHero, "the intended and redirected hits both resolve for " + id);
        }
    }
}
