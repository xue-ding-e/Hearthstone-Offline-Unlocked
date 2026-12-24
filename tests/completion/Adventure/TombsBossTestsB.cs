using System;
using System.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using static HK;

/// <summary>Tombs of Terror: the Hero Powers and cards of bosses 28-54 (the Plague Lords are in TombsPlagueLordTests).</summary>
internal static class TombsBossTestsB
{
    private const string Axe = "CS2_106";          // Fiery War Axe
    private const string Khartut = "ULD_208";      // Khartut Defender 3/4 Taunt, Reborn
    private const string FreezingTrap = "EX1_611";

    [CardTest("ULDA_BOSS_28p")]
    private static void MightyWindstormSwapsAHandMinionWithABoardMinionForEachPlayer()
    {
        Game game = H.NewGame();
        H.Summon(game.Player1, Yeti);
        H.Give(game.Player1, Wisp);
        H.Summon(game.Player2, Raptor);
        H.Give(game.Player2, Fireball);
        Use(game, "ULDA_BOSS_28p");
        H.Eq(Wisp, game.Player1.BoardZone.Single().Card.Id, "my hand minion is on the board");
        H.Eq(Yeti, game.Player1.HandZone.Single().Card.Id, "my board minion is in my hand");
        H.Eq(Raptor, game.Player2.BoardZone.Single().Card.Id, "a player without a minion in hand swaps nothing");
        H.Eq(Fireball, game.Player2.HandZone.Single().Card.Id, "their hand is untouched");
    }

    [CardTest("ULDA_BOSS_29p")]
    private static void MotherOfSandSummonsADustDevilAfterAnOverload()
    {
        Game game = H.NewGame();
        Power(game, game.Player1, "ULDA_BOSS_29p");
        H.Play(game, Moonfire, game.Player2.Hero);
        H.Eq(0, game.Player1.BoardZone.Count, "no Overload");
        H.Play(game, Bolt, game.Player2.Hero);
        H.Eq(1, OnBoard(game.Player1, "EX1_243"), "a Dust Devil after the Overload");
    }

    [CardTest("ULDA_BOSS_30p")]
    private static void FireshaperSplitsTwoDamageAfterASpell()
    {
        Game game = H.NewGame();
        Power(game, game.Player1, "ULDA_BOSS_30p");
        Minion mine = H.Summon(game.Player1, Yeti), theirs = H.Summon(game.Player2, Yeti);
        H.Play(game, Moonfire, game.Player2.Hero);
        H.Eq(2, 29 - game.Player2.Hero.Health + theirs.Damage, "2 damage among the enemies");
        H.Check(mine.Damage == 0 && game.Player1.Hero.Health == 30, "not its own side");
    }

    [CardTest("ULDA_BOSS_31p", "ULDA_BOSS_31px", "ULDA_BOSS_31e1")]
    private static void PillagedRelicsGivesOneOfThreeBoons()
    {
        foreach (string id in new[] { "ULDA_BOSS_31p", "ULDA_BOSS_31px" })
            for (int seed = 1; seed <= 6; seed++)
            {
                Game game = H.NewGame(seed: seed);
                Minion yeti = H.Summon(game.Player1, Yeti);
                Use(game, id, yeti);
                bool stats = yeti.AttackDamage == 5 && yeti.Health == 6 && Has(yeti, "ULDA_BOSS_31e1");
                int boons = (stats ? 1 : 0) + (yeti.HasDivineShield ? 1 : 0) + (yeti.HasTaunt ? 1 : 0);
                H.Eq(1, boons, id + ": exactly one of +1/+1, Divine Shield and Taunt (seed " + seed + ")");
                H.Check(stats || (yeti.AttackDamage == 4 && yeti.Health == 5), id + ": stats only change with the +1/+1");
            }
    }

    [CardTest("ULDA_BOSS_32p")]
    private static void WhisperingSentinelSummonsAWispWithLifesteal()
    {
        Game game = H.NewGame();
        Use(game, "ULDA_BOSS_32p");
        Minion wisp = game.Player1.BoardZone.Single();
        H.Eq(Wisp, wisp.Card.Id, "a Wisp");
        H.Eq(1, wisp[GameTag.LIFESTEAL], "with Lifesteal");
        Hurt(game.Player1.Hero, 5);
        wisp.IsExhausted = false;
        H.Attack(game, wisp, game.Player2.Hero);
        H.Eq(26, game.Player1.Hero.Health, "its damage heals the hero");
    }

    [CardTest("ULDA_BOSS_33p")]
    private static void OutOfControlDamagesTheCentreMostMinions()
    {
        Game game = H.NewGame();
        Minion a = H.Summon(game.Player1, Yeti), b = H.Summon(game.Player1, Yeti), c = H.Summon(game.Player1, Yeti);
        Minion d = H.Summon(game.Player2, Yeti), e = H.Summon(game.Player2, Yeti);
        Use(game, "ULDA_BOSS_33p");
        H.Check(a.Damage == 0 && b.Damage == 1 && c.Damage == 0, "the middle one of three");
        H.Check(d.Damage == 1 && e.Damage == 1, "the middle two of two");
    }

    [CardTest("ULDA_BOSS_34p")]
    private static void TombBoominSplitsFourDamageAmongAllCharacters()
    {
        Game game = H.NewGame();
        Minion mine = H.Summon(game.Player1, Yeti), theirs = H.Summon(game.Player2, Yeti);
        Use(game, "ULDA_BOSS_34p");
        H.Eq(4, 60 - game.Player1.Hero.Health - game.Player2.Hero.Health + mine.Damage + theirs.Damage, "4 damage in all");
    }

    [CardTest("ULDA_BOSS_35p")]
    private static void VengefulConstructDestroysAWeakMinionAndItsNeighbours()
    {
        Game game = H.NewGame();
        Minion left = H.Summon(game.Player2, Yeti), weak = H.Summon(game.Player2, Wisp), right = H.Summon(game.Player2, Raptor),
            far = H.Summon(game.Player2, Yeti);
        HeroPower power = Power(game, game.Player1, "ULDA_BOSS_35p");
        H.Check(power.ValidPlayTargets.Contains(weak) && power.ValidPlayTargets.Contains(right), "a minion with 2 or less Health can be chosen");
        H.Check(!power.ValidPlayTargets.Contains(left) && !power.ValidPlayTargets.Contains(game.Player2.Hero), "nothing else");
        H.HeroPower(game, weak);
        H.Check(game.Player2.BoardZone.Single() == far, "it and its neighbours are destroyed, the rest is not");
    }

    [CardTest("ULDA_BOSS_36p", "ULDA_BOSS_36px", "ULDA_BOSS_36e", "ULDA_BOSS_36ex")]
    private static void MadnessIncarnateAttacksThreeDifferentEnemyMinions()
    {
        foreach ((string id, int attack) in new[] { ("ULDA_BOSS_36p", 1), ("ULDA_BOSS_36px", 3) })
        {
            Game game = H.NewGame();
            for (int i = 0; i < 4; i++) H.Summon(game.Player2, Wisp);
            Use(game, id);
            H.Eq(1, game.Player2.BoardZone.Count, id + ": three different minions were attacked and died");
            H.Eq(27, game.Player1.Hero.Health, id + ": each hit back");
            H.Eq(attack, game.Player1.Hero.AttackDamage, id + ": the Attack lasts this turn");
            H.EndTurn(game);
            H.Eq(0, game.Player1.Hero.AttackDamage, id + ": and no longer");
        }
    }

    [CardTest("ULDA_BOSS_41p", "ULDA_BOSS_41px")]
    private static void RunningWildDrawsAMinionAndCopiesABeast()
    {
        foreach (string id in new[] { "ULDA_BOSS_41p", "ULDA_BOSS_41px" })
        {
            Game game = H.NewGame();
            SetDeck(game.Player1, Fireball, Raptor);
            Use(game, id);
            H.Eq(2, InHand(game.Player1, Raptor), id + ": the Beast and another copy");
            H.Eq(1, InDeck(game.Player1, Fireball), id + ": the spell stays in the deck");

            game = H.NewGame();
            SetDeck(game.Player1, Fireball, Yeti);
            Use(game, id);
            H.Eq(1, game.Player1.HandZone.Count, id + ": a minion that is no Beast is only drawn");
            H.Eq(Yeti, game.Player1.HandZone[0].Card.Id, id + ": the minion");
        }
    }

    [CardTest("ULDA_BOSS_42p", "ULDA_BOSS_42px", "ULDA_BOSS_42e", "ULDA_BOSS_42e3")]
    private static void SandShapinShufflesACopyThatIsSummonedWhenDrawn()
    {
        foreach (string id in new[] { "ULDA_BOSS_42p", "ULDA_BOSS_42px" })
        {
            Game game = H.NewGame();
            Minion theirs = H.Summon(game.Player2, Raptor), mine = H.Summon(game.Player1, Yeti);
            SetDeck(game.Player1);
            HeroPower power = Power(game, game.Player1, id);
            H.Check(power.ValidPlayTargets.Contains(theirs) && !power.ValidPlayTargets.Contains(mine), id + ": an enemy minion");
            H.HeroPower(game, theirs);
            IPlayable copy = game.Player1.DeckZone.Single();
            H.Check(copy.Card.Id == Raptor && Has(copy, "ULDA_BOSS_42e"), id + ": a copy in my deck");
            H.Eq(1, game.Player2.BoardZone.Count, id + ": the original stays");
            Round(game);
            Minion summoned = game.Player1.BoardZone.Single(m => m.Card.Id == Raptor);
            H.Check(summoned.IsRush && Has(summoned, "ULDA_BOSS_42e3"), id + ": summoned when drawn, with Rush");
            H.Eq(0, InHand(game.Player1, Raptor), id + ": it did not stay in hand");
        }
    }

    [CardTest("ULDA_BOSS_43p", "ULDA_BOSS_43px", "ULDA_BOSS_43e1")]
    private static void SpoilTheEndingCopiesASpellFromTheOpponentsHand()
    {
        foreach (string id in new[] { "ULDA_BOSS_43p", "ULDA_BOSS_43px" })
        {
            Game game = H.NewGame();
            H.Give(game.Player2, Yeti);
            Use(game, id);
            H.Eq(0, game.Player1.HandZone.Count, id + ": no spell to copy");
            H.Give(game.Player2, Fireball);
            Use(game, id);
            IPlayable copy = game.Player1.HandZone.Single();
            H.Eq(Fireball, copy.Card.Id, id + ": the spell");
            H.Eq(H.Card(Fireball).Cost - 2, copy.Cost, id + ": it costs (2) less");
        }
    }

    [CardTest("ULDA_BOSS_44p", "ULDA_BOSS_44px")]
    private static void TricksAndTrapsPlaysASecretFromHandOrDeck()
    {
        foreach (string id in new[] { "ULDA_BOSS_44p", "ULDA_BOSS_44px" })
        {
            Game game = H.NewGame(p1: CardClass.HUNTER);
            SetDeck(game.Player1, Yeti, FreezingTrap);
            Use(game, id);
            H.Eq(FreezingTrap, game.Player1.SecretZone.Single().Card.Id, id + ": the Secret from the deck is in play");
            H.Eq(0, InDeck(game.Player1, FreezingTrap), id + ": it left the deck");
            H.Eq(10 - game.Player1.Hero.HeroPower.Cost, game.Player1.RemainingMana, id + ": only the Hero Power was paid");
            H.Give(game.Player1, "EX1_610"); // Explosive Trap
            Use(game, id);
            H.Eq(2, game.Player1.SecretZone.Count, id + ": and one from the hand");
            H.Eq(0, game.Player1.HandZone.Count, id + ": it left the hand");
        }
    }

    [CardTest("ULDA_BOSS_45p")]
    private static void ReliquarysRelicsCopiesTheOpponentsSpells()
    {
        Game game = H.NewGame();
        Power(game, game.Player2, "ULDA_BOSS_45p");
        H.Play(game, Moonfire, game.Player2.Hero);
        H.Eq(Moonfire, game.Player2.HandZone.Single().Card.Id, "a copy of the spell I cast");
        H.Play(game, Wisp);
        H.Eq(1, game.Player2.HandZone.Count, "a minion is no spell");
        H.Eq(0, game.Player1.HandZone.Count, "nothing for the caster");
    }

    [CardTest("ULDA_BOSS_46p")]
    private static void MawOfTheDesertDestroysTheLowestHealthMinion()
    {
        Game game = H.NewGame();
        Minion mine = H.Summon(game.Player1, Yeti), weak = H.Summon(game.Player2, Raptor), theirs = H.Summon(game.Player2, Yeti);
        Use(game, "ULDA_BOSS_46p");
        H.Check(game.Player2.BoardZone.Single() == theirs && game.Player1.BoardZone.Single() == mine, "only the 2-Health minion died");
        Use(game, "ULDA_BOSS_46p");
        H.Eq(1, game.Player1.BoardZone.Count + game.Player2.BoardZone.Count, "a tie: one of them");
    }

    [CardTest("ULDA_BOSS_47p", "ULDA_BOSS_47e")]
    private static void WhatsInTheJarSummonsAOneOneCopy()
    {
        Game game = H.NewGame();
        Minion yeti = H.Summon(game.Player2, Yeti);
        Use(game, "ULDA_BOSS_47p", yeti);
        Minion copy = game.Player1.BoardZone.Single();
        H.Eq(Yeti, copy.Card.Id, "a copy for the Hero Power's side");
        H.Check(copy.AttackDamage == 1 && copy.Health == 1 && Has(copy, "ULDA_BOSS_47e"), "1/1");
        H.Check(yeti.AttackDamage == 4 && yeti.Health == 5, "the original is unchanged");
    }

    [CardTest("ULDA_BOSS_48p")]
    private static void ArenaExpertSummonsFromBothDecksAndTheyFight()
    {
        Game game = H.NewGame();
        SetDeck(game.Player1, Yeti);
        SetDeck(game.Player2, Raider);
        Use(game, "ULDA_BOSS_48p");
        Minion mine = game.Player1.BoardZone.Single();
        H.Eq(Yeti, mine.Card.Id, "my minion from my deck");
        H.Eq(0, game.Player2.BoardZone.Count, "theirs died in the fight");
        H.Eq(2, mine.Damage, "they fought");
        H.Eq(0, game.Player2.DeckZone.Count, "it left the opponent's deck");
    }

    [CardTest("ULDA_BOSS_49p", "ULDA_BOSS_49px")]
    private static void DemonEmissarySummonsACheapDemon()
    {
        foreach ((string id, int most) in new[] { ("ULDA_BOSS_49p", 3), ("ULDA_BOSS_49px", 5) })
            for (int seed = 1; seed <= 4; seed++)
            {
                Game game = H.NewGame(seed: seed);
                Use(game, id);
                Card demon = game.Player1.BoardZone.Single().Card;
                H.Check(demon.IsRace(Race.DEMON) && demon.Cost <= most, id + ": a Demon that costs (" + most + ") or less: " + demon.Id);
            }
    }

    [CardTest("ULDA_BOSS_50p")]
    private static void DesertWarfareAddsAHunterCardAfterTheHeroAttacks()
    {
        Game game = H.NewGame();
        Power(game, game.Player1, "ULDA_BOSS_50p");
        H.Play(game, Axe);
        H.Eq(0, game.Player1.HandZone.Count, "nothing before the attack");
        H.Attack(game, game.Player1.Hero, game.Player2.Hero);
        H.Eq(CardClass.HUNTER, game.Player1.HandZone.Single().Card.Class, "a Hunter card");
    }

    [CardTest("ULDA_BOSS_51p")]
    private static void TolvirNecromancyHealsRebornMinionsToFull()
    {
        Game game = H.NewGame();
        Power(game, game.Player1, "ULDA_BOSS_51p");
        foreach (Controller side in new[] { game.Player1, game.Player2 })
        {
            H.Kill(game, H.Summon(side, Khartut));
            Minion back = side.BoardZone.Single();
            H.Check(back.Health == back.BaseHealth && back.Damage == 0, "the Reborn minion is at full Health");
            Minion plain = H.Summon(side, Yeti);
            Hurt(plain, 2);
            game.DeathProcessingAndAuraUpdate();
            H.Eq(2, plain.Damage, "another minion is not healed");
        }
    }

    [CardTest("ULDA_BOSS_52p1", "ULDA_BOSS_52p2")]
    private static void LichsPhylacteryHealsLessForEachDeadMinionUntilItBreaks()
    {
        Game game = H.NewGame();
        Hurt(game.Player1.Hero, 25);
        Use(game, "ULDA_BOSS_52p1");
        H.Eq(25, game.Player1.Hero.Health, "restores 20");

        HeroPower power = Power(game, game.Player1, "ULDA_BOSS_52p1");
        H.Kill(game, H.Summon(game.Player2, Wisp));
        H.Eq(20, power[GameTag.TAG_SCRIPT_DATA_NUM_1], "an enemy minion's death does not count");
        H.Kill(game, H.Summon(game.Player1, Wisp));
        H.Eq(19, power[GameTag.TAG_SCRIPT_DATA_NUM_1], "one less for a friendly minion that died");
        Hurt(game.Player1.Hero, 20);
        H.HeroPower(game);
        H.Eq(24, game.Player1.Hero.Health, "restores 19 now");

        power = Power(game, game.Player1, "ULDA_BOSS_52p1");
        power[GameTag.TAG_SCRIPT_DATA_NUM_1] = 1;
        H.Kill(game, H.Summon(game.Player1, Wisp));
        H.Eq("ULDA_BOSS_52p2", game.Player1.Hero.HeroPower.Card.Id, "at 0 the phylactery is broken");

        SetDeck(game.Player1);
        int before = game.Player1.Hero.Health;
        Round(game);
        H.Eq(before - 2, game.Player1.Hero.Health, "the first fatigue damage is doubled");
    }

    [CardTest("ULDA_BOSS_53p", "ULDA_BOSS_53px")]
    private static void EvilConscriptionAddsALackey()
    {
        foreach (string id in new[] { "ULDA_BOSS_53p", "ULDA_BOSS_53px" })
        {
            Game game = H.NewGame();
            Use(game, id);
            H.Eq(1, game.Player1.HandZone.Single().Card[GameTag.MARK_OF_EVIL], id + ": a Lackey");
        }
    }

    [CardTest("ULDA_BOSS_54p", "ULDA_BOSS_54e")]
    private static void CavalryOfEvilDamagesAMinionAndGivesItCharge()
    {
        Game game = H.NewGame();
        Minion yeti = (Minion)H.Play(game, Yeti);
        H.Check(!yeti.HasCharge, "no Charge yet");
        Use(game, "ULDA_BOSS_54p", yeti);
        H.Check(yeti.Damage == 1 && yeti.HasCharge && Has(yeti, "ULDA_BOSS_54e"), "1 damage and Charge");
        H.Attack(game, yeti, game.Player2.Hero);
        H.Eq(26, game.Player2.Hero.Health, "it can attack at once");
    }
}
