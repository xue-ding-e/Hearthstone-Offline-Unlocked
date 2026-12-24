using System;
using System.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using static HK;

/// <summary>Tombs of Terror: the Hero Powers and cards of bosses 01-27.</summary>
internal static class TombsBossTestsA
{
    private const string Axe = "CS2_106";          // Fiery War Axe
    private const string Tron = "GVG_085";         // Annoy-o-Tron, a Mech
    private const string Kobold = "DAL_614";       // Kobold Lackey: Battlecry: Deal 2 damage
    private const string Khartut = "ULD_208";      // Khartut Defender 3/4 Taunt, Reborn

    [CardTest("ULDA_BOSS_01p", "ULDA_BOSS_01px", "ULDA_BOSS_01e", "ULDA_BOSS_01ex")]
    private static void BoomBulletsSummonsABombAndBuffsTheOthers()
    {
        foreach ((string id, int attack) in new[] { ("ULDA_BOSS_01p", 1), ("ULDA_BOSS_01px", 2) })
        {
            Game game = H.NewGame();
            Minion mine = H.Summon(game.Player1, "BOT_031");
            Minion theirs = H.Summon(game.Player2, "BOT_031");
            Minion yeti = H.Summon(game.Player1, Yeti);
            Minion dormant = H.Summon(game.Player2, "BOT_031");
            dormant[GameTag.DORMANT] = 2;
            Use(game, id);
            H.Eq(2, OnBoard(game.Player1, "BOT_031"), id + ": a Goblin Bomb is summoned");
            H.Eq(attack, mine.AttackDamage, id + ": the other Goblin Bomb gains Attack");
            H.Eq(attack, theirs.AttackDamage, id + ": so does the opponent's");
            H.Eq(0, game.Player1.BoardZone.Last().AttackDamage, id + ": the new one does not");
            H.Eq(4, yeti.AttackDamage, id + ": another minion does not");
            H.Eq(0, dormant.AttackDamage, id + ": a Dormant bomb is untouched");
        }
    }

    [CardTest("ULDA_BOSS_02p", "ULDA_BOSS_02px")]
    private static void MummyRitualResurrectsARebornMinionWithOneHealth()
    {
        foreach (string id in new[] { "ULDA_BOSS_02p", "ULDA_BOSS_02px" })
        {
            Game game = H.NewGame();
            H.Kill(game, H.Summon(game.Player1, Yeti));
            Use(game, id);
            H.Eq(0, game.Player1.BoardZone.Count, id + ": a minion without Reborn is not resurrected");

            H.Kill(game, H.Summon(game.Player1, Khartut));
            H.Kill(game, game.Player1.BoardZone.Single()); // the Reborn copy
            H.Eq(0, game.Player1.BoardZone.Count, id + ": the board is empty again");
            Use(game, id);
            Minion back = game.Player1.BoardZone.Single();
            H.Eq(Khartut, back.Card.Id, id + ": the Reborn minion is back");
            H.Eq(1, back.Health, id + ": with 1 Health");
        }
    }

    [CardTest("ULDA_BOSS_03p", "ULDA_BOSS_03e")]
    private static void EvilPromotionBuffsEachLackeyMoreThanTheLast()
    {
        Game game = H.NewGame();
        Power(game, game.Player1, "ULDA_BOSS_03p");
        Minion yeti = (Minion)H.Play(game, Yeti);
        H.Check(yeti.AttackDamage == 4 && yeti.Health == 5, "a minion that is no Lackey gains nothing");
        Minion first = (Minion)H.Play(game, Kobold, game.Player2.Hero);
        H.Check(first.AttackDamage == 2 && first.Health == 2, "the first Lackey gets +1/+1");
        Minion second = (Minion)H.Play(game, Kobold, game.Player2.Hero);
        H.Check(second.AttackDamage == 3 && second.Health == 3, "the second gets +2/+2");
        H.Check(first.AttackDamage == 2 && first.Health == 2, "the first keeps what it got");
        H.Eq(3, game.Player1.Hero.HeroPower[GameTag.TAG_SCRIPT_DATA_NUM_1], "the number on the Hero Power went up");
    }

    [CardTest("ULDA_BOSS_04p", "ULDA_BOSS_04px")]
    private static void BelchSummonsAMinionThatDiedThisGame()
    {
        foreach (string id in new[] { "ULDA_BOSS_04p", "ULDA_BOSS_04px" })
        {
            Game game = H.NewGame();
            Use(game, id);
            H.Eq(0, game.Player1.BoardZone.Count, id + ": nothing has died yet");
            H.Kill(game, H.Summon(game.Player2, Raptor));
            Use(game, id);
            H.Eq(Raptor, game.Player1.BoardZone.Single().Card.Id, id + ": the dead minion, for the Hero Power's side");
        }
    }

    [CardTest("ULDA_BOSS_05p", "ULDA_BOSS_05e")]
    private static void VenomousStingerDestroysTheMinionWhenItTakesDamage()
    {
        Game game = H.NewGame();
        Minion yeti = H.Summon(game.Player2, Yeti), other = H.Summon(game.Player2, Yeti);
        Use(game, "ULDA_BOSS_05p", yeti);
        H.Check(Has(yeti, "ULDA_BOSS_05e") && game.Player2.BoardZone.Count == 2, "stung, still alive");
        H.Play(game, Arcane);
        H.Eq(1, game.Player2.BoardZone.Count, "the stung minion died of 1 damage");
        H.Check(game.Player2.BoardZone.Single() == other && other.Damage == 1, "the other only took the damage");
    }

    [CardTest("ULDA_BOSS_06p")]
    private static void ConfiscatedGoodsEquipsAWeaponAfterTheHeroKillsAMinion()
    {
        Game game = H.NewGame();
        Power(game, game.Player1, "ULDA_BOSS_06p");
        IPlayable axe = H.Play(game, Axe);
        Minion yeti = H.Summon(game.Player2, Yeti);
        H.Attack(game, game.Player1.Hero, yeti);
        H.Check(game.Player1.Hero.Weapon == axe, "the minion survived: no new weapon");

        game = H.NewGame();
        Power(game, game.Player1, "ULDA_BOSS_06p");
        axe = H.Play(game, Axe);
        H.Attack(game, game.Player1.Hero, H.Summon(game.Player2, Wisp));
        H.Check(game.Player1.Hero.Weapon != null && game.Player1.Hero.Weapon != axe, "a new weapon after the kill");
    }

    [CardTest("ULDA_BOSS_07p", "ULDA_BOSS_07e")]
    private static void DruidOfTheRatBuffsYourMinions()
    {
        Game game = H.NewGame();
        Minion a = H.Summon(game.Player1, Yeti), b = H.Summon(game.Player1, Wisp), enemy = H.Summon(game.Player2, Yeti);
        Use(game, "ULDA_BOSS_07p");
        H.Check(a.AttackDamage == 5 && a.Health == 6 && b.AttackDamage == 2 && b.Health == 2, "+1/+1 each");
        H.Check(enemy.AttackDamage == 4 && enemy.Health == 5, "not the opponent's");
    }

    [CardTest("ULDA_BOSS_08p", "ULDA_BOSS_08px", "ULDA_030")]
    private static void SandSurgeShufflesASandTrapThatSwallowsTwoCards()
    {
        foreach (string id in new[] { "ULDA_BOSS_08p", "ULDA_BOSS_08px" })
        {
            Game game = H.NewGame();
            Use(game, id);
            H.Eq(1, InDeck(game.Player2, "ULDA_030"), id + ": a Sand Trap in the opponent's deck");
            H.Eq(0, InDeck(game.Player1, "ULDA_030"), id + ": not in mine");
        }
        Game trap = H.NewGame();
        SetDeck(trap.Player2, "ULDA_030", Yeti, Wisp, Raider);
        H.EndTurn(trap);
        H.Eq(0, InHand(trap.Player2, "ULDA_030") + InDeck(trap.Player2, "ULDA_030"), "the Sand Trap was cast when drawn");
        H.Eq(0, InHand(trap.Player2, Yeti) + InDeck(trap.Player2, Yeti), "the top card was swallowed");
        H.Eq(0, InHand(trap.Player2, Wisp) + InDeck(trap.Player2, Wisp), "and the next one");
        H.Eq(1, InHand(trap.Player2, Raider) + InDeck(trap.Player2, Raider), "the third card is still there");
    }

    [CardTest("ULDA_BOSS_09p")]
    private static void ArmorRepairsGainsMoreBelowTenArmor()
    {
        Game game = H.NewGame();
        Use(game, "ULDA_BOSS_09p");
        H.Eq(4, game.Player1.Hero.Armor, "less than 10 Armor: 4");
        game.Player1.Hero.Armor = 10;
        Use(game, "ULDA_BOSS_09p");
        H.Eq(12, game.Player1.Hero.Armor, "10 Armor: 2");
    }

    [CardTest("ULDA_BOSS_10p")]
    private static void WellEquippedAddsARogueSpellOrWeapon()
    {
        Game game = H.NewGame();
        Use(game, "ULDA_BOSS_10p");
        Card card = game.Player1.HandZone.Single().Card;
        H.Check(card.Class == CardClass.ROGUE && (card.Type == CardType.SPELL || card.Type == CardType.WEAPON), "a Rogue spell or weapon: " + card.Id);
    }

    [CardTest("ULDA_BOSS_11p")]
    private static void UnstableWeaponryDamagesAnEnemyAfterAMechIsSummoned()
    {
        Game game = H.NewGame();
        Power(game, game.Player1, "ULDA_BOSS_11p");
        H.Play(game, Yeti);
        H.Eq(30, game.Player2.Hero.Health, "no Mech");
        H.Play(game, Tron);
        H.Eq(28, game.Player2.Hero.Health, "2 damage to the only enemy");
        H.Eq(30, game.Player1.Hero.Health, "never to its own side");
    }

    [CardTest("ULDA_BOSS_12p", "ULDA_BOSS_12px", "ULDA_BOSS_12e")]
    private static void BrickByBrickDiscoversACheaperElemental()
    {
        foreach (string id in new[] { "ULDA_BOSS_12p", "ULDA_BOSS_12px" })
        {
            Game game = H.NewGame();
            Use(game, id);
            H.Check(game.Player1.Choice != null, id + ": a Discover");
            H.Check(game.Player1.Choice.Choices.All(c => game.IdEntityDic[c].Card.IsRace(Race.ELEMENTAL) && game.IdEntityDic[c].Card.Type == CardType.MINION),
                id + ": Elementals only");
            H.Choose(game, 0);
            IPlayable picked = game.Player1.HandZone.Single();
            H.Eq(Math.Max(0, picked.Card.Cost - 2), picked.Cost, id + ": it costs (2) less");
        }
    }

    [CardTest("ULDA_BOSS_13p", "ULDA_BOSS_13e")]
    private static void SnakeshotSummonsAPoisonousSnake()
    {
        Game game = H.NewGame();
        Use(game, "ULDA_BOSS_13p");
        Minion snake = game.Player1.BoardZone.Single();
        H.Eq("EX1_554t", snake.Card.Id, "a Snake");
        H.Check(snake.AttackDamage == 1 && snake.Health == 1 && snake[GameTag.POISONOUS] == 1 && Has(snake, "ULDA_BOSS_13e"), "1/1 with Poisonous");
    }

    [CardTest("ULDA_BOSS_14p")]
    private static void SwordDanceShufflesADestroyedWeaponBackWithItsEnchantments()
    {
        Game game = H.NewGame();
        Power(game, game.Player1, "ULDA_BOSS_14p");
        SetDeck(game.Player1);
        H.Play(game, Axe);
        H.Play(game, "CS2_074"); // Deadly Poison: +2 Attack
        int buffed = game.Player1.Hero.Weapon.AttackDamage;
        H.Eq(H.Card(Axe).ATK + 2, buffed, "the weapon is enchanted");
        game.Player1.Hero.RemoveWeapon();
        game.DeathProcessingAndAuraUpdate();
        var back = (Weapon)game.Player1.DeckZone.Single();
        H.Eq(Axe, back.Card.Id, "the weapon is back in the deck");
        H.Eq(buffed, back.AttackDamage, "with its enchantment");
        H.Eq(0, back.Damage, "as a new weapon");
    }

    [CardTest("ULDA_BOSS_15p", "ULDA_BOSS_15px", "ULDA_BOSS_15e")]
    private static void PuffertrooperGivesMurlocsRush()
    {
        foreach (string id in new[] { "ULDA_BOSS_15p", "ULDA_BOSS_15px" })
        {
            Game game = H.NewGame();
            Minion murloc = H.Summon(game.Player1, Raider), yeti = H.Summon(game.Player1, Yeti), theirs = H.Summon(game.Player2, Raider);
            Use(game, id);
            H.Check(murloc.IsRush && Has(murloc, "ULDA_BOSS_15e"), id + ": my Murloc has Rush");
            H.Check(!yeti.IsRush, id + ": another minion has not");
            H.Check(!theirs.IsRush, id + ": nor the opponent's Murloc");
        }
    }

    [CardTest("ULDA_BOSS_16p", "ULDA_BOSS_16e")]
    private static void UnderWrapsGivesPlayedMinionsReborn()
    {
        Game game = H.NewGame();
        Power(game, game.Player1, "ULDA_BOSS_16p");
        Minion summoned = H.Summon(game.Player1, Wisp);
        H.Eq(0, summoned[GameTag.REBORN], "a minion that was not played");
        Minion yeti = (Minion)H.Play(game, Yeti);
        H.Check(yeti[GameTag.REBORN] == 1 && Has(yeti, "ULDA_BOSS_16e"), "the played minion has Reborn");
        H.Kill(game, yeti);
        Minion again = game.Player1.BoardZone.Single(m => m.Card.Id == Yeti);
        H.Eq(1, again.Health, "it came back with 1 Health");
    }

    [CardTest("ULDA_BOSS_17p", "ULDA_BOSS_17px", "ULDA_BOSS_17e")]
    private static void SpreadingTheCurseSummonsALeperGnomeWithRush()
    {
        foreach (string id in new[] { "ULDA_BOSS_17p", "ULDA_BOSS_17px" })
        {
            Game game = H.NewGame();
            Use(game, id);
            Minion gnome = game.Player1.BoardZone.Single();
            H.Eq("EX1_029", gnome.Card.Id, id + ": a Leper Gnome");
            H.Check(gnome.IsRush && Has(gnome, "ULDA_BOSS_17e"), id + ": with Rush");
        }
    }

    [CardTest("ULDA_BOSS_18p", "ULDA_BOSS_18px", "ULDA_BOSS_18e")]
    private static void PlaguedHordeGivesADeathrattleThatHitsTheEnemyHero()
    {
        foreach (string id in new[] { "ULDA_BOSS_18p", "ULDA_BOSS_18px" })
        {
            Game game = H.NewGame();
            Minion mine = H.Summon(game.Player1, Wisp), theirs = H.Summon(game.Player2, Wisp);
            Use(game, id, mine);
            H.Check(Has(mine, "ULDA_BOSS_18e"), id + ": enchanted");
            H.Kill(game, mine);
            H.Eq(28, game.Player2.Hero.Health, id + ": my minion's Deathrattle hits the opponent");
            Use(game, id, theirs);
            H.Kill(game, theirs);
            H.Eq(28, game.Player1.Hero.Health, id + ": an enemy minion's hits me");
        }
    }

    [CardTest("ULDA_BOSS_19p", "ULDA_BOSS_19px")]
    private static void TitanRitualSummonsTwoMoguCultists()
    {
        foreach (string id in new[] { "ULDA_BOSS_19p", "ULDA_BOSS_19px" })
        {
            Game game = H.NewGame();
            Use(game, id);
            H.Eq(2, OnBoard(game.Player1, "ULD_705"), id);
            H.Check(game.Player1.BoardZone.All(m => m.AttackDamage == 1 && m.Health == 1), id + ": 1/1");
        }
    }

    [CardTest("ULDA_BOSS_20p")]
    private static void SpectralSwordsmanStealthsTheHeroWhileItHoldsAWeapon()
    {
        Game game = H.NewGame();
        Power(game, game.Player1, "ULDA_BOSS_20p");
        H.Check(!game.Player1.Hero.HasStealth, "no weapon: no Stealth");
        H.Play(game, Axe);
        game.AuraUpdate();
        H.Check(game.Player1.Hero.HasStealth, "a weapon: Stealthed");
        H.Check(!game.Player2.Hero.HasStealth, "not the opponent");
        game.Player1.Hero.RemoveWeapon();
        game.DeathProcessingAndAuraUpdate();
        H.Check(!game.Player1.Hero.HasStealth, "the weapon is gone: no Stealth");
    }

    [CardTest("ULDA_BOSS_21p", "ULDA_BOSS_21e")]
    private static void StakingAClaimBuffsAllMinionsWhenADiscoverCardIsPlayed()
    {
        Game game = H.NewGame();
        Power(game, game.Player1, "ULDA_BOSS_21p");
        Minion mine = H.Summon(game.Player1, Yeti), theirs = H.Summon(game.Player2, Yeti);
        H.Play(game, Wisp);
        H.Eq(4, mine.AttackDamage, "a card without Discover");
        H.Play(game, "UNG_072"); // Stonehill Defender: Battlecry: Discover a Taunt minion
        H.Choose(game, 0);
        H.Check(mine.AttackDamage == 5 && mine.Health == 6, "my minion +1/+1");
        H.Check(theirs.AttackDamage == 5 && theirs.Health == 6, "the opponent's too");
    }

    [CardTest("ULDA_BOSS_22p", "ULDA_BOSS_22px")]
    private static void PowerOfWrathDamagesDamagedMinions()
    {
        foreach ((string id, int damage) in new[] { ("ULDA_BOSS_22p", 1), ("ULDA_BOSS_22px", 2) })
        {
            Game game = H.NewGame();
            Minion mine = H.Summon(game.Player1, Yeti), whole = H.Summon(game.Player2, Yeti), theirs = H.Summon(game.Player2, Yeti);
            Hurt(mine, 1);
            Hurt(theirs, 2);
            Use(game, id);
            H.Eq(1 + damage, mine.Damage, id + ": my damaged minion");
            H.Eq(2 + damage, theirs.Damage, id + ": the opponent's damaged minion");
            H.Eq(0, whole.Damage, id + ": an undamaged minion");
        }
    }

    [CardTest("ULDA_BOSS_23p", "ULDA_BOSS_23e")]
    private static void HatchingTimeMakesBeastsInHandCheaper()
    {
        Game game = H.NewGame();
        IPlayable beast = H.Give(game.Player1, Raptor), yeti = H.Give(game.Player1, Yeti);
        Use(game, "ULDA_BOSS_23p");
        H.Eq(H.Card(Raptor).Cost - 1, beast.Cost, "a Beast costs (1) less");
        H.Eq(H.Card(Yeti).Cost, yeti.Cost, "another minion does not");
    }

    [CardTest("ULDA_BOSS_24p", "ULDA_BOSS_24px")]
    private static void CorruptedOasisAddsTwoTreants()
    {
        foreach (string id in new[] { "ULDA_BOSS_24p", "ULDA_BOSS_24px" })
        {
            Game game = H.NewGame();
            Use(game, id);
            H.Eq(2, game.Player1.HandZone.Count, id + ": two cards");
            H.Check(game.Player1.HandZone.All(c => c is Minion m && m.Card.Name == "Treant" && m.AttackDamage == 2 && m.Health == 2), id + ": 2/2 Treants");
        }
    }

    [CardTest("ULDA_BOSS_25p")]
    private static void BeetleStampedeSummonsAPlatedBeetle()
    {
        Game game = H.NewGame();
        Use(game, "ULDA_BOSS_25p");
        H.Eq("LOOT_413", game.Player1.BoardZone.Single().Card.Id, "a Plated Beetle");
    }

    [CardTest("ULDA_BOSS_26p")]
    private static void GatlingWandSplitsTwoDamageAmongEnemyMinions()
    {
        Game game = H.NewGame();
        Minion a = H.Summon(game.Player2, Yeti), b = H.Summon(game.Player2, Yeti), mine = H.Summon(game.Player1, Yeti);
        Use(game, "ULDA_BOSS_26p");
        H.Eq(2, a.Damage + b.Damage, "2 damage among the enemy minions");
        H.Check(mine.Damage == 0 && game.Player2.Hero.Health == 30 && game.Player1.Hero.Health == 30, "nothing else is hit");
    }

    [CardTest("ULDA_BOSS_27p", "ULDA_BOSS_27px", "ULDA_BOSS_27e")]
    private static void RetiredTreasureHunterCopiesACardFromTheOpponentsHand()
    {
        foreach ((string id, int less) in new[] { ("ULDA_BOSS_27p", 0), ("ULDA_BOSS_27px", 2) })
        {
            Game game = H.NewGame();
            Use(game, id);
            H.Eq(0, game.Player1.HandZone.Count, id + ": an empty hand has nothing to copy");
            H.Give(game.Player2, Fireball);
            Use(game, id);
            IPlayable copy = game.Player1.HandZone.Single();
            H.Eq(Fireball, copy.Card.Id, id + ": a copy of the opponent's card");
            H.Eq(H.Card(Fireball).Cost - less, copy.Cost, id + ": its Cost");
            H.Eq(1, InHand(game.Player2, Fireball), id + ": the opponent keeps theirs");
        }
    }
}
