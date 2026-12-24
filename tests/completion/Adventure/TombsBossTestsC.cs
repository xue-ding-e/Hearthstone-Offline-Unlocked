using System;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using static HK;

/// <summary>Tombs of Terror: the Hero Powers and cards of bosses 55-79 (Tekahn is in TombsPlagueLordTests).</summary>
internal static class TombsBossTestsC
{
    private const string Axe = "CS2_106";          // Fiery War Axe
    private const string Tron = "GVG_085";         // Annoy-o-Tron 1/2 Mech, Taunt, Divine Shield
    private const string Warleader = "EX1_507";    // Murloc Warleader 3/3

    [CardTest("ULDA_BOSS_55p")]
    private static void FishFoodHealsAllMurlocs()
    {
        Game game = H.NewGame();
        Minion mine = H.Summon(game.Player1, Warleader), theirs = H.Summon(game.Player2, Warleader), yeti = H.Summon(game.Player1, Yeti);
        Hurt(mine, 2); Hurt(theirs, 1); Hurt(yeti, 2);
        Use(game, "ULDA_BOSS_55p");
        H.Check(mine.Damage == 0 && theirs.Damage == 0, "Murlocs of both sides are healed");
        H.Eq(2, yeti.Damage, "another minion is not");
    }

    [CardTest("ULDA_BOSS_56p", "ULDA_BOSS_56e")]
    private static void SandySurpriseStealthsOneCostMinions()
    {
        Game game = H.NewGame();
        Power(game, game.Player1, "ULDA_BOSS_56p");
        Minion one = (Minion)H.Play(game, Raider), two = (Minion)H.Play(game, Raptor);
        H.Check(one.HasStealth && Has(one, "ULDA_BOSS_56e"), "a 1-Cost minion gets Stealth");
        H.Check(!two.HasStealth, "a 2-Cost minion does not");
    }

    [CardTest("ULDA_BOSS_57p", "ULDA_BOSS_57px", "ULDA_BOSS_57e")]
    private static void TitansBeastSetsAMinionToThreeThree()
    {
        foreach (string id in new[] { "ULDA_BOSS_57p", "ULDA_BOSS_57px" })
        {
            Game game = H.NewGame();
            Minion yeti = H.Summon(game.Player2, Yeti), wisp = H.Summon(game.Player1, Wisp);
            Use(game, id, yeti);
            H.Check(yeti.AttackDamage == 3 && yeti.Health == 3, id + ": a bigger minion becomes 3/3");
            Use(game, id, wisp);
            H.Check(wisp.AttackDamage == 3 && wisp.Health == 3, id + ": a smaller one too");
        }
    }

    [CardTest("ULDA_BOSS_59p", "ULDA_BOSS_59px")]
    private static void FoodChainHealsTheHeroWhenTheMinionDies()
    {
        foreach (string id in new[] { "ULDA_BOSS_59p", "ULDA_BOSS_59px" })
        {
            Game game = H.NewGame();
            Hurt(game.Player1.Hero, 10);
            Minion yeti = H.Summon(game.Player2, Yeti), raptor = H.Summon(game.Player2, Raptor);
            Use(game, id, yeti);
            H.Check(yeti.Damage == 2 && game.Player1.Hero.Health == 20, id + ": 2 damage, it lives: no healing");
            Use(game, id, raptor);
            H.Check(game.Player2.BoardZone.Count == 1 && game.Player1.Hero.Health == 25, id + ": it died: 5 Health");
        }
    }

    [CardTest("ULDA_BOSS_60p", "ULDA_BOSS_60px")]
    private static void ForbiddenPowerGrowsWithEachFriendlyDeath()
    {
        foreach (string id in new[] { "ULDA_BOSS_60p", "ULDA_BOSS_60px" })
        {
            Game game = H.NewGame();
            HeroPower power = Power(game, game.Player1, id);
            H.Kill(game, H.Summon(game.Player2, Wisp));
            H.Eq(1, power[GameTag.TAG_SCRIPT_DATA_NUM_1], id + ": an enemy minion's death does not count");
            H.Kill(game, H.Summon(game.Player1, Wisp));
            H.Kill(game, H.Summon(game.Player1, Wisp));
            H.Eq(3, power[GameTag.TAG_SCRIPT_DATA_NUM_1], id + ": +1 for each friendly minion that died");
            H.HeroPower(game);
            H.Eq(27, game.Player2.Hero.Health, id + ": that much damage to the only enemy");
        }
    }

    [CardTest("ULDA_BOSS_61p", "ULDA_BOSS_61px")]
    private static void ChainLightningJumpsUntilAMinionDies()
    {
        foreach (string id in new[] { "ULDA_BOSS_61p", "ULDA_BOSS_61px" })
        {
            Game game = H.NewGame();
            Minion yeti = H.Summon(game.Player2, Yeti), wisp = H.Summon(game.Player2, Wisp);
            Use(game, id, yeti);
            H.Eq(1, yeti.Damage, id + ": 1 damage to the chosen minion");
            H.Check(game.Player2.BoardZone.Single() == yeti, id + ": the jump killed its neighbour and the lightning ended");

            game = H.NewGame();
            Minion alone = H.Summon(game.Player2, Yeti);
            Use(game, id, alone);
            H.Eq(1, alone.Damage, id + ": without a neighbour it hits once");
        }
    }

    [CardTest("ULDA_BOSS_62p")]
    private static void MirageGivesAnIllusionThatDiscardsWhenPlayed()
    {
        // 0: the copy that discards is played; 1: the other one is played; 2: neither is played.
        for (int scenario = 0; scenario < 3; scenario++)
        {
            Game game = H.NewGame();
            IPlayable original = H.Give(game.Player1, Fireball);
            H.EndTurn(game);
            Use(game, "ULDA_BOSS_62p");
            HeroPower mirage = game.Player2.Hero.HeroPower;
            H.Eq(2, InHand(game.Player1, Fireball), "the opponent holds the card and its illusion");
            var pair = PayloadRules.Entries(mirage).Single();
            int cursed = pair[PayloadRules.Value];
            int copyId = game.Player1.HandZone.Single(c => c.Card.Id == Fireball && c != original).Id;
            H.Check(pair[PayloadRules.Link] == original.Id && pair[PayloadRules.Recipient] == copyId
                && (cursed == original.Id || cursed == copyId), "the private pair records the two cards and one curse");
            H.Check(PayloadRules.IsStored(pair) && !PayloadRules.SharedWith(pair, game.Player1.PlayerId)
                && !PayloadRules.SharedWith(pair, game.Player2.PlayerId), "neither viewer can see the Mirage payload");
            bool PairTag(GameTag tag) => tag is GameTag.TAG_SCRIPT_DATA_ENT_1 or GameTag.TAG_SCRIPT_DATA_ENT_2
                or GameTag.TAG_SCRIPT_DATA_NUM_1 or PayloadRules.Link or PayloadRules.Recipient or PayloadRules.Value;
            var rows = game.PowerHistory.Full;
            H.Check(!rows.OfType<PowerHistoryTagChange>().Any(row => (row.EntityId == mirage.Id || row.EntityId == pair.Id)
                && PairTag(row.Tag) && row.Value != 0), "history deltas do not reveal the pair or curse");
            var snapshots = rows.OfType<PowerHistoryFullEntity>().Select(row => row.Entity)
                .Concat(rows.OfType<PowerHistoryShowEntity>().Select(row => row.Entity));
            H.Check(!snapshots.Any(entity => (entity.Id == mirage.Id || entity.Id == pair.Id)
                && entity.Tags.Any(tag => PairTag(tag.Key) && tag.Value != 0)), "history snapshots do not reveal the pair or curse");
            game = Game.LoadSnapshot(game.SaveSnapshot());
            H.EndTurn(game);
            int held = game.Player1.HandZone.Count; // the two and the turn's draw
            if (scenario == 0)
            {
                H.Play(game, game.Player1.HandZone.First(c => c.Id == cursed), game.Player2.Hero);
                H.Eq(held - 2, game.Player1.HandZone.Count, "playing the illusion discards a card");
                H.EndTurn(game);
                H.Eq(0, InHand(game.Player1, Fireball), "no copy is left after the turn");
            }
            else if (scenario == 1)
            {
                H.Play(game, game.Player1.HandZone.First(c => c.Card.Id == Fireball && c.Id != cursed), game.Player2.Hero);
                H.Eq(held - 1, game.Player1.HandZone.Count, "the other copy plays as a normal card");
                H.EndTurn(game);
                H.Eq(0, InHand(game.Player1, Fireball), "the illusion disappears at the end of the turn");
                H.Eq(held - 2, game.Player1.HandZone.Count, "nothing else was lost");
            }
            else
            {
                H.EndTurn(game);
                H.Check(game.Player1.HandZone.Count(c => c.Card.Id == Fireball) == 1 && game.Player1.HandZone.Any(c => c.Id == original.Id),
                    "neither was played: the card is back to normal and the copy is gone");
            }
        }
    }

    [CardTest("ULDA_BOSS_63p")]
    private static void PlaguebringerMakesSpellsCheaperWithOverload()
    {
        Game game = H.NewGame();
        Power(game, game.Player1, "ULDA_BOSS_63p");
        IPlayable ball = H.Give(game.Player1, Fireball), yeti = H.Give(game.Player1, Yeti);
        game.AuraUpdate();
        H.Eq(H.Card(Fireball).Cost - 2, ball.Cost, "spells cost (2) less");
        H.Eq(H.Card(Yeti).Cost, yeti.Cost, "minions do not");
        H.Play(game, ball, game.Player2.Hero);
        H.Eq(1, game.Player1.OverloadOwed, "the spell Overloads (1)");
        H.Play(game, yeti);
        H.Eq(1, game.Player1.OverloadOwed, "a minion does not");
    }

    [CardTest("ULDA_BOSS_65p", "ULDA_BOSS_65px")]
    private static void OgreSizedThiefStealsACardFromTheOpponentsDeck()
    {
        foreach (string id in new[] { "ULDA_BOSS_65p", "ULDA_BOSS_65px" })
        {
            Game game = H.NewGame();
            SetDeck(game.Player2, Fireball);
            IPlayable theirs = game.Player2.DeckZone.Single();
            Use(game, id);
            H.Check(game.Player1.HandZone.Single() == theirs && theirs.Controller == game.Player1, id + ": their card is in my hand");
            H.Eq(0, game.Player2.DeckZone.Count, id + ": it left their deck");
        }
    }

    private static int Boons(Minion m) =>
        (m.HasTaunt ? 1 : 0) + (m.IsRush ? 1 : 0) + (m[GameTag.WINDFURY] > 0 ? 1 : 0) + (m.HasDivineShield ? 1 : 0);

    [CardTest("ULDA_BOSS_66p", "ULDA_BOSS_66px", "ULDA_026")]
    private static void SiamatSummonsAServantWithOneOrAllOfFourKeywords()
    {
        for (int seed = 1; seed <= 6; seed++)
        {
            Game game = H.NewGame(seed: seed);
            Use(game, "ULDA_BOSS_66p");
            Minion servant = game.Player1.BoardZone.Single();
            H.Check(servant.Card.Id == "ULDA_026" && servant.AttackDamage == 1 && servant.Health == 4, "a 1/4 servant");
            H.Eq(1, Boons(servant), "exactly one of Taunt, Rush, Windfury and Divine Shield (seed " + seed + ")");
        }
        Game heroic = H.NewGame();
        Use(heroic, "ULDA_BOSS_66px");
        H.Eq(4, Boons(heroic.Player1.BoardZone.Single()), "the Heroic servant has all four");
    }

    [CardTest("ULDA_BOSS_68p")]
    private static void UpgradedFaunaDealsDamageForEachBeast()
    {
        Game game = H.NewGame();
        Minion yeti = H.Summon(game.Player2, Yeti), mine = H.Summon(game.Player1, Yeti);
        HeroPower power = Power(game, game.Player1, "ULDA_BOSS_68p");
        H.Check(power.ValidPlayTargets.Contains(yeti) && !power.ValidPlayTargets.Contains(mine), "an enemy minion");
        H.HeroPower(game, yeti);
        H.Eq(0, yeti.Damage, "no Beast: no damage");
        H.Summon(game.Player1, Raptor);
        H.Summon(game.Player1, Raptor);
        H.Summon(game.Player2, Raptor);
        Use(game, "ULDA_BOSS_68p", yeti);
        H.Eq(2, yeti.Damage, "1 for each Beast I control");
    }

    [CardTest("ULDA_BOSS_69p")]
    private static void MistressOfMagicCopiesEachPlayersFirstSpellOfTheTurn()
    {
        Game game = H.NewGame();
        Power(game, game.Player1, "ULDA_BOSS_69p");
        H.Play(game, Moonfire, game.Player2.Hero);
        H.Eq(Moonfire, game.Player1.HandZone.Single().Card.Id, "a copy of my first spell");
        H.Play(game, game.Player1.HandZone[0], game.Player2.Hero);
        H.Eq(0, game.Player1.HandZone.Count, "not of the second");
        H.EndTurn(game);
        int held = game.Player2.HandZone.Count;
        H.Play(game, Moonfire, game.Player1.Hero);
        H.Eq(held + 1, game.Player2.HandZone.Count, "the opponent's first spell is copied for them");
        H.Eq(1, InHand(game.Player2, Moonfire), "the copy");
        H.EndTurn(game);
        held = game.Player1.HandZone.Count;
        H.Play(game, Moonfire, game.Player2.Hero);
        H.Eq(held + 1, game.Player1.HandZone.Count, "and mine again on a new turn");
    }

    [CardTest("ULDA_BOSS_70p", "ULDA_BOSS_70px", "ULDA_BOSS_70e")]
    private static void LordOfTheSunGivesSpellDamageThisTurn()
    {
        foreach (string id in new[] { "ULDA_BOSS_70p", "ULDA_BOSS_70px" })
        {
            Game game = H.NewGame();
            Use(game, id);
            H.Play(game, Moonfire, game.Player2.Hero);
            H.Eq(26, game.Player2.Hero.Health, id + ": 1 + 3");
            Round(game);
            H.Play(game, Moonfire, game.Player2.Hero);
            H.Eq(25, game.Player2.Hero.Health, id + ": only this turn");
        }
    }

    [CardTest("ULDA_BOSS_71p", "ULDA_BOSS_71px")]
    private static void LordOfLifeHealsAMinionToFull()
    {
        foreach (string id in new[] { "ULDA_BOSS_71p", "ULDA_BOSS_71px" })
        {
            Game game = H.NewGame();
            Minion yeti = H.Summon(game.Player1, Yeti);
            Hurt(yeti, 4);
            Use(game, id, yeti);
            H.Eq(0, yeti.Damage, id);
        }
    }

    [CardTest("ULDA_BOSS_72p", "ULDA_BOSS_72e", "ULDA_BOSS_72ex")]
    private static void LordOfDestructionCursesAnEnemyMinionToHurtItsOwner()
    {
        Game game = H.NewGame();
        Minion yeti = H.Summon(game.Player2, Yeti), mine = H.Summon(game.Player1, Yeti);
        Use(game, "ULDA_BOSS_72p");
        H.Check(Has(yeti, "ULDA_BOSS_72e") && !Has(mine, "ULDA_BOSS_72e"), "an enemy minion is cursed");
        H.EndTurn(game);
        H.Check(game.Player2.Hero.Health == 30 && game.Player1.Hero.Health == 30, "nothing at the end of the other player's turn");
        H.EndTurn(game);
        H.Eq(28, game.Player2.Hero.Health, "2 damage to its owner at the end of their turn");
        H.Eq(30, game.Player1.Hero.Health, "not to the one who cursed it");
        Generic.AddEnchantmentBlock(game, H.Card("ULDA_BOSS_72ex"), game.Player1.Hero.HeroPower, yeti);
        Round(game);
        H.Eq(22, game.Player2.Hero.Health, "curses stack: 2 + 4 at the end of their next turn");
    }

    [CardTest("ULDA_BOSS_73p", "ULDA_BOSS_73e")]
    private static void ShockwaveGivesYourMinionsRush()
    {
        Game game = H.NewGame();
        Power(game, game.Player1, "ULDA_BOSS_73p");
        Minion mine = (Minion)H.Play(game, Yeti), theirs = H.Summon(game.Player2, Yeti);
        game.AuraUpdate();
        H.Check(mine.IsRush, "my minion has Rush");
        H.Check(!theirs.IsRush, "the opponent's has not");
        H.Attack(game, mine, theirs);
        H.Eq(4, theirs.Damage, "it can attack a minion at once");
    }

    [CardTest("ULDA_BOSS_74p", "ULDA_BOSS_74px")]
    private static void BurstOfLightDamagesEnemyMinionsWithLifesteal()
    {
        foreach (string id in new[] { "ULDA_BOSS_74p", "ULDA_BOSS_74px" })
        {
            Game game = H.NewGame();
            Hurt(game.Player1.Hero, 10);
            Minion a = H.Summon(game.Player2, Yeti), b = H.Summon(game.Player2, Yeti), mine = H.Summon(game.Player1, Yeti);
            Use(game, id);
            H.Check(a.Damage == 1 && b.Damage == 1 && mine.Damage == 0, id + ": 1 damage to each enemy minion");
            H.Eq(22, game.Player1.Hero.Health, id + ": Lifesteal heals for the damage dealt");
        }
    }

    [CardTest("ULDA_BOSS_75p", "ULDA_BOSS_75px")]
    private static void HuntTheWeakGainsBonusDamageUntilItKills()
    {
        foreach ((string id, int start) in new[] { ("ULDA_BOSS_75p", 1), ("ULDA_BOSS_75px", 2) })
        {
            Game game = H.NewGame();
            Minion big = H.Summon(game.Player2, "CS2_186"); // War Golem 7/7
            HeroPower power = Power(game, game.Player1, id);
            H.HeroPower(game, big);
            H.Eq(start, big.Damage, id + ": its damage");
            H.Eq(2 * start, power[GameTag.TAG_SCRIPT_DATA_NUM_1], id + ": bonus damage gained");
            Round(game);
            H.HeroPower(game, big);
            H.Eq(3 * start, big.Damage, id + ": the bonus counts");
            Round(game);
            H.HeroPower(game, H.Summon(game.Player2, Wisp));
            H.Eq(start, power[GameTag.TAG_SCRIPT_DATA_NUM_1], id + ": it died: all bonus damage is lost");
        }
    }

    [CardTest("ULDA_BOSS_76p", "ULDA_BOSS_76px")]
    private static void NobleChampionDamagesAnEnemyMinionByItsAttack()
    {
        foreach (string id in new[] { "ULDA_BOSS_76p", "ULDA_BOSS_76px" })
        {
            Game game = H.NewGame();
            Minion yeti = H.Summon(game.Player2, Yeti), mine = H.Summon(game.Player1, Yeti);
            Use(game, id);
            H.Eq(4, yeti.Damage, id + ": 4 damage to a 4-Attack minion");
            H.Eq(0, mine.Damage, id + ": an enemy minion only");
        }
    }

    [CardTest("ULDA_BOSS_77p", "ULDA_BOSS_77px", "ULDA_BOSS_77e")]
    private static void SnappingJawDoublesTheHerosAttackThisTurn()
    {
        foreach (string id in new[] { "ULDA_BOSS_77p", "ULDA_BOSS_77px" })
        {
            Game game = H.NewGame();
            H.Play(game, Axe);
            int attack = game.Player1.Hero.AttackDamage;
            H.Check(attack > 0, id + ": a weapon");
            Use(game, id);
            H.Eq(2 * attack, game.Player1.Hero.AttackDamage, id + ": doubled");
            H.Attack(game, game.Player1.Hero, game.Player2.Hero);
            H.Eq(30 - 2 * attack, game.Player2.Hero.Health, id + ": it hits for that much");
            Round(game);
            H.Eq(attack, game.Player1.Hero.AttackDamage, id + ": this turn only");
        }
    }

    [CardTest("ULDA_BOSS_78p")]
    private static void MassiveTentaclesDestroysEverythingAtEightMinions()
    {
        Game game = H.NewGame();
        for (int i = 0; i < 4; i++) H.Summon(game.Player1, Wisp);
        for (int i = 0; i < 3; i++) H.Summon(game.Player2, Wisp);
        Use(game, "ULDA_BOSS_78p");
        H.Eq(7, game.Player1.BoardZone.Count + game.Player2.BoardZone.Count, "7 minions: nothing");
        H.Summon(game.Player2, Wisp);
        Use(game, "ULDA_BOSS_78p");
        H.Eq(0, game.Player1.BoardZone.Count + game.Player2.BoardZone.Count, "8 minions: all destroyed");
    }

    [CardTest("ULDA_BOSS_79p", "ULDA_BOSS_79e")]
    private static void MechPilotMakesAMechAttackARandomEnemyMinion()
    {
        Game game = H.NewGame();
        Minion mech = H.Summon(game.Player1, Tron), yeti = H.Summon(game.Player1, Yeti), victim = H.Summon(game.Player2, Yeti);
        int attack = mech.AttackDamage;
        HeroPower power = Power(game, game.Player1, "ULDA_BOSS_79p");
        H.Check(power.ValidPlayTargets.Contains(mech) && !power.ValidPlayTargets.Contains(yeti), "a Mech only");
        H.HeroPower(game, mech);
        H.Eq(attack + 2, mech.AttackDamage, "+2 Attack this turn");
        H.Eq(attack + 2, victim.Damage, "it attacked the enemy minion");
        H.EndTurn(game);
        H.Eq(attack, mech.AttackDamage, "the Attack is gone after the turn");
    }
}
