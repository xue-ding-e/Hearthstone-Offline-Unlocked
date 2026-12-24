using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Model.RandomPools;
using static HK;

/// <summary>The Dalaran Heist: the Hero Powers and cards of bosses 26-50.</summary>
internal static class HeistBossTestsB
{
    [CardTest("DALA_BOSS_48p", "DALA_BOSS_48t")]
    private static void VoidShiftRecallsEachBanishedMinionOnceOnItsOwnSide()
    {
        Game game = H.NewGame();
        var owner = game.Player1;
        var opponent = game.Player2;
        var enemy = H.Summon(opponent, "FP1_001"); // Zombie Chow heals the opposing hero on death.
        owner.Hero.Damage = 10;
        Use(game, "DALA_BOSS_48p", enemy);
        H.Check(owner.Hero.Health == 20 && opponent.BoardZone.IsEmpty, "banishment skips Deathrattles");
        var friendly = H.Summon(owner, Yeti);
        friendly.Damage = 2;
        Round(game);
        Use(game, "DALA_BOSS_48p", friendly);
        Round(game);
        Use(game, "DALA_BOSS_48p", H.Summon(owner, Raptor));
        foreach (var side in new[] { owner, opponent })
            while (!side.BoardZone.IsFull) H.Summon(side, Wisp);
        H.Play(game, "DALA_BOSS_48t");
        H.Check(owner.BoardZone.Select(m => m.Card.Id).SequenceEqual(new[] { Yeti, Raptor }) &&
            owner.BoardZone[0].Health == 5 && opponent.BoardZone.Single().Card.Id == enemy.Card.Id,
            "the spell clears two full boards and returns all three banished minions as fresh copies");
        Round(game);
        H.Play(game, "DALA_BOSS_48t");
        H.Check(owner.BoardZone.IsEmpty && opponent.BoardZone.IsEmpty && owner.Hero.Health == 25,
            "recalled minions leave the Void and can die normally");
    }

    [CardTest("DALA_BOSS_26p")]
    private static void ColdWaterFreezesTheFirstMinionThatAttacksEachTurn()
    {
        Game game = H.NewGame();
        Power(game, game.Player2, "DALA_BOSS_26p");
        Minion a = H.Summon(game.Player1, Yeti);
        Minion b = H.Summon(game.Player1, Yeti);
        H.Attack(game, a, game.Player2.Hero);
        H.Check(a.IsFrozen, "the first attacker is Frozen");
        H.Attack(game, b, game.Player2.Hero);
        H.Check(!b.IsFrozen, "not the second one this turn");
        Round(game);
        Minion c = H.Summon(game.Player1, Yeti);
        H.Attack(game, c, game.Player2.Hero);
        H.Check(c.IsFrozen, "a new turn: the first again");
    }

    [CardTest("DALA_BOSS_26px")]
    private static void ColdWaterHeroicFreezesEveryAttacker()
    {
        Game game = H.NewGame();
        Power(game, game.Player2, "DALA_BOSS_26px");
        Minion a = H.Summon(game.Player1, Yeti);
        Minion b = H.Summon(game.Player1, Yeti);
        Minion other = H.Summon(game.Player2, Yeti);
        H.Attack(game, a, game.Player2.Hero);
        H.Attack(game, b, other);
        H.Check(a.IsFrozen, "attacked the hero: Frozen");
        H.Check(!b.IsFrozen, "attacked a minion: not");
    }

    [CardTest("DALA_BOSS_27p")]
    private static void MasterpieceSpendsAllManaOnAMinionOfThatCost()
    {
        Game game = H.NewGame();
        var owner = game.Player1;
        var power = Power(game, owner, "DALA_BOSS_27p");
        owner.UsedMana = 9;
        owner.TemporaryMana = power.Cost + 2;
        int spentBefore = owner.TotalManaSpentThisGame;

        H.HeroPower(game);

        H.Eq(0, owner.RemainingMana, "all Mana spent");
        H.Eq(0, owner.TemporaryMana, "temporary Mana consumed");
        H.Eq(owner.BaseMana, owner.UsedMana, "only permanent Mana marked used");
        H.Eq(power.Cost + 3, owner.TotalManaSpentThisGame - spentBefore, "the power and effect both count their payment");
        var payment = game.HistoryFacts.Query.Payments().Single(p => p.ActionKind == HistoryPaymentKind.Other);
        H.Eq(power.Id, payment.EntityId, "effect payment attributed to Masterpiece");
        H.Eq(3, payment.Mana, "effect payment includes two temporary Mana");
        H.Eq(3, owner.BoardZone.Single().Card.Cost, "minion costs what the effect spent");
    }

    [CardTest("DALA_BOSS_28p", "DALA_BOSS_28e")]
    private static void ScrollSavvyMakesDrawnSpellsFreeThatTurn()
    {
        Game game = H.NewGame();
        Power(game, game.Player2, "DALA_BOSS_28p");
        H.Top(game.Player2, Fireball);
        H.EndTurn(game);
        IPlayable ball = game.Player2.HandZone.Single();
        H.Eq(0, ball.Cost, "drawn this turn: (0)");
        H.EndTurn(game);
        H.EndTurn(game);
        H.Eq(4, ball.Cost, "a later turn: its own cost");
        H.Top(game.Player2, Yeti);
        H.EndTurn(game);
        H.EndTurn(game);
        H.Eq(4, game.Player2.HandZone.Last().Cost, "a minion is not a spell");
    }

    [CardTest("DALA_BOSS_29p", "GILA_500p2t")]
    private static void ExcavateDamagesAFriendlyElementalAndFindsSomething()
    {
        bool found = false;
        for (int seed = 1; seed <= 12; seed++)
        {
            Game game = H.NewGame(seed: seed);
            Minion tar = H.Summon(game.Player1, "UNG_928"); // Tar Creeper 1/5 Elemental
            var power = Power(game, game.Player1, "DALA_BOSS_29p");
            var yeti = H.Summon(game.Player1, Yeti);
            H.Check(H.CanPlay(game, power, tar) && !H.CanPlay(game, power, yeti), "offers the friendly Elemental only");
            H.HeroPower(game, tar);
            H.Eq(2, tar.Damage, "2 damage to it");
            if (game.Player1.HandZone.Count > 0) found = true;
        }
        H.Check(found, "sometimes something is inside");
        Game g2 = H.NewGame();
        H.Play(g2, "GILA_500p2t", g2.Player2.Hero);
        H.Eq(29, g2.Player2.Hero.Health, "A Small Rock: 1 damage");
    }

    [CardTest("DALA_BOSS_29p")]
    private static void ExcavateCanFindACardSharedWithShaman()
    {
        var game = H.NewGame(poolFormat: GenerationFormat.Wild);
        var owner = game.Player1;
        var shaman = MatchRandomPool.For(game, PoolDestination.Hand).All
            .Where(c => CardClassRules.IsClassCard(c, CardClass.SHAMAN)).ToArray();
        var roll = Enumerable.Range(1, 20000).Select(seed =>
        {
            var random = new Util.DeepCloneableRandom(seed);
            return (Seed: seed, Card: random.Next(6) == 3 ? shaman[random.Next(shaman.Length)] : null);
        }).First(pick => pick.Card != null && pick.Card.Class != CardClass.SHAMAN);
        var target = H.Summon(owner, "UNG_928");
        game.SetRandomSeed(roll.Seed);

        Use(game, "DALA_BOSS_29p", target);

        H.Eq(roll.Card.Id, owner.HandZone.Single().Card.Id, "Shaman reward includes cards shared with other classes");
    }

    [CardTest("DALA_BOSS_30p")]
    private static void ATaleOfKingsSummonsAnUnderbellyRat()
    {
        Game game = H.NewGame();
        Use(game, "DALA_BOSS_30p");
        H.Eq(1, OnBoard(game.Player1, "DALA_BOSS_30t"), "an Underbelly Rat");
    }

    [CardTest("DALA_BOSS_30h", "DALA_BOSS_30t", "DALA_831")]
    private static void TheEldestLivingRatInheritsItsUnderbellyHealth()
    {
        Game game = H.NewGame(hero2: "DALA_BOSS_30h");
        Passive(game, game.Player1, "DALA_831");
        var dormant = H.Summon(game.Player2, "DALA_BOSS_30t");
        dormant[GameTag.DORMANT] = 1;
        var silenced = H.Summon(game.Player2, "DALA_BOSS_30t");
        silenced.Silence();
        var heir = H.Summon(game.Player2, "DALA_BOSS_30t");
        var younger = H.Summon(game.Player2, "DALA_BOSS_30t");
        heir.Damage = 3;
        game.Player2.Hero.Damage = game.Player2.Hero.BaseHealth - 1;
        H.Play(game, Moonfire, game.Player2.Hero);
        H.Check(game.Player2.Hero.Health == 7 && OnBoard(game.Player2, "DALA_BOSS_30t") == 3 &&
            heir[GameTag.ZONE] == (int)Zone.REMOVEDFROMGAME && !game.Player2.GraveyardZone.Contains(heir),
            "the eldest eligible 1/10 rat succeeds the hero with its current 7 Health and does not die");
        H.Check(new[] { younger, silenced, dormant }.All(rat => rat.Zone == game.Player2.BoardZone), "other rats stay in play");
    }

    [CardTest("DALA_BOSS_31p", "DALA_BOSS_31px", "DALA_BOSS_31e", "DALA_BOSS_31ex")]
    private static void BlingItOnMakesAMinionGoldenThenBuffsIt()
    {
        foreach ((string id, int buff) in new[] { ("DALA_BOSS_31p", 4), ("DALA_BOSS_31px", 8) })
        {
            Game game = H.NewGame();
            Minion yeti = H.Summon(game.Player1, Yeti);
            Use(game, id, yeti);
            H.Eq(1, yeti[GameTag.PREMIUM], id + ": Golden");
            H.Eq(4, yeti.AttackDamage, id + ": no buff yet");
            Round(game);
            Power(game, game.Player1, id);
            H.HeroPower(game, yeti);
            H.Eq(4 + buff, yeti.AttackDamage, id + ": already Golden: +" + buff);
            H.Eq(5 + buff, yeti.Health, id + ": and Health");
        }
    }

    [CardTest("DALA_BOSS_32p", "DALA_BOSS_32e1", "DALA_BOSS_32e2", "DALA_BOSS_32e3", "DALA_BOSS_32e4")]
    private static void MakeoverGivesAFriendlyMinionARandomHaircut()
    {
        var seen = new System.Collections.Generic.HashSet<string>();
        for (int seed = 1; seed <= 40 && seen.Count < 4; seed++)
        {
            Game game = H.NewGame(seed: seed);
            Minion yeti = H.Summon(game.Player1, Yeti);
            Use(game, "DALA_BOSS_32p", yeti);
            var cut = yeti.AppliedEnchantments.Single(e => e.Card.Id.StartsWith("DALA_BOSS_32e"));
            seen.Add(cut.Card.Id);
            switch (cut.Card.Id)
            {
                case "DALA_BOSS_32e1": H.Check(yeti.HasStealth, "Nondescript Fade: Stealth"); break;
                case "DALA_BOSS_32e2": H.Check(yeti.HasTaunt, "Intrusive Pompadour: Taunt"); break;
                case "DALA_BOSS_32e3": H.Eq(7, yeti.Health, "Incredible Quiff: +2 Health"); break;
                case "DALA_BOSS_32e4": H.Eq(6, yeti.AttackDamage, "Aggressive Mohawk: +2 Attack"); break;
            }
        }
        H.Eq(4, seen.Count, "each of the four haircuts");
        Game g = H.NewGame();
        Minion enemy = H.Summon(g.Player2, Yeti);
        Minion friendly = H.Summon(g.Player1, Yeti);
        var power = Power(g, g.Player1, "DALA_BOSS_32p");
        H.Check(H.CanPlay(g, power, friendly) && !H.CanPlay(g, power, enemy), "offers the friendly minion only");
    }

    [CardTest("DALA_BOSS_33p")]
    private static void MadeOfCoinsAddsACoinWheneverTheHeroTakesDamage()
    {
        Game game = H.NewGame();
        Power(game, game.Player2, "DALA_BOSS_33p");
        H.Play(game, Moonfire, game.Player2.Hero);
        H.Play(game, Moonfire, game.Player2.Hero);
        H.Eq(2, InHand(game.Player2, Coin), "a Coin each time");
        H.Play(game, Moonfire, game.Player1.Hero);
        H.Eq(2, InHand(game.Player2, Coin), "not for the other hero");
    }

    [CardTest("DALA_BOSS_34p")]
    private static void MerryGoRoundRotatesTheMinionsAtTheEndOfTheTurn()
    {
        Game game = H.NewGame();
        Power(game, game.Player1, "DALA_BOSS_34p");
        Minion myLeft = H.Summon(game.Player1, Wisp);
        Minion myRight = H.Summon(game.Player1, Yeti);
        Minion theirLeft = H.Summon(game.Player2, Raider);
        Minion theirRight = H.Summon(game.Player2, Raptor);
        H.EndTurn(game);
        H.Eq(game.Player2, myLeft.Controller, "my left-most goes over");
        H.Eq(game.Player1, theirRight.Controller, "their right-most comes over");
        H.Eq(game.Player1, myRight.Controller, "the others stay");
        H.Eq(game.Player2, theirLeft.Controller, "the others stay");
        H.Eq(2, game.Player1.BoardZone.Count, "two each");
        H.Eq(2, game.Player2.BoardZone.Count, "two each");
    }

    [CardTest("DALA_BOSS_34p")]
    private static void MerryGoRoundPreservesControlHistoryAndPlayProvenance()
    {
        var game = H.NewGame();
        var mine = (Minion)H.Play(game, Wisp);
        H.EndTurn(game);
        var theirs = (Minion)H.Play(game, Raptor);
        H.EndTurn(game);
        var power = Power(game, game.Player1, "DALA_BOSS_34p");
        var history = game.HistoryFacts.Query;
        var minions = new[] { mine, theirs };
        var plays = history.Plays().ToDictionary(f => f.EntityId);
        var summons = history.Summons().ToDictionary(f => f.EntityId);

        H.EndTurn(game);

        H.Eq(summons.Count, history.Summons().Count(), "rotation creates no summon facts");
        H.Check(!history.Events<MinionLeftPlayFact>().Any(f => minions.Any(m => m.Id == f.EntityId)),
            "rotating minions do not leave play");
        var changes = history.ControlChanges().ToDictionary(f => f.EntityId);
        H.Eq(2, changes.Count, "both rotations record a control change");
        H.Kill(game, minions);
        foreach (var minion in minions)
        {
            var change = changes[minion.Id];
            var death = history.Deaths().Single(f => f.EntityId == minion.Id);
            H.Check(change.FromControllerId == minion.Controller.Opponent.Id && change.ToControllerId == minion.Controller.Id
                && change.SourceId == power.Id, "control history records the old owner, new owner, and source");
            H.Eq(summons[minion.Id].Incarnation, change.FromIncarnation, "transfer starts with the original incarnation");
            H.Eq(change.ToIncarnation, death.Incarnation, "transfer ends with the new incarnation");
            H.Eq(plays[minion.Id].PlayId, death.FromPlayId, "death retains the original play");
        }
    }

    [CardTest("DALA_BOSS_34p", "DALA_833t")]
    private static void CarouselRotatesPastCartsAndIsSilentWithOnlyCarts()
    {
        var game = H.NewGame();
        Power(game, game.Player1, "DALA_BOSS_34p");
        var myCart = H.Summon(game.Player1, "DALA_833t");
        var mine = H.Summon(game.Player1, Wisp);
        var theirs = H.Summon(game.Player2, Yeti);
        var theirCart = H.Summon(game.Player2, "DALA_833t");
        H.Check(myCart.Untouchable && theirCart.Untouchable, "printed Untouchable carts");
        H.EndTurn(game);
        H.Check(mine.Controller == game.Player2 && theirs.Controller == game.Player1, "ordinary minions rotate");
        H.Check(myCart.Controller == game.Player1 && theirCart.Controller == game.Player2, "carts stay on their side");

        game = H.NewGame();
        var power = Power(game, game.Player1, "DALA_BOSS_34p");
        H.Summon(game.Player1, "DALA_833t");
        H.Summon(game.Player2, "DALA_833t");
        int start = game.PowerHistory.Full.Count;
        H.EndTurn(game);
        H.Check(!game.PowerHistory.Full.Skip(start).OfType<PowerHistoryBlockStart>().Any(b =>
            b.Source == power.Id && b.BlockType == BlockType.TRIGGER),
            "Merry Go Round never triggers with only carts");
    }

    [CardTest("DALA_BOSS_35p", "DALA_BOSS_35px")]
    private static void HealingHandsHealsFriendlyMinionsAtTheStartOfTheTurn()
    {
        Game game = H.NewGame();
        Power(game, game.Player2, "DALA_BOSS_35p");
        Minion m = H.Summon(game.Player2, Yeti);
        Hurt(m, 4);
        H.EndTurn(game);
        H.Eq(2, m.Damage, "Normal: restore 2");

        game = H.NewGame();
        Power(game, game.Player2, "DALA_BOSS_35px");
        m = H.Summon(game.Player2, Yeti);
        var dormant = H.Summon(game.Player2, Yeti);
        dormant[GameTag.DORMANT] = 1;
        Minion enemy = H.Summon(game.Player1, Yeti);
        Hurt(m, 4);
        Hurt(dormant, 4);
        Hurt(enemy, 4);
        H.EndTurn(game);
        H.Eq(0, m.Damage, "Heroic: full Health");
        H.Eq(4, enemy.Damage, "friendly minions only");
        H.Eq(4, dormant.Damage, "Heroic Healing Hands skips the Dormant minion");
    }

    [CardTest("DALA_BOSS_36p", "DALA_BOSS_36px")]
    private static void ImportPetBuildsABeast()
    {
        foreach (string id in new[] { "DALA_BOSS_36p", "DALA_BOSS_36px" })
        {
            Game game = H.NewGame(p1: CardClass.HUNTER);
            Use(game, id);
            H.Choose(game);
            H.Choose(game);
            H.Eq(1, game.Player1.HandZone.Count, id + ": the beast in hand");
            H.Check(game.Player1.HandZone[0].Card.IsRace(Race.BEAST), id + ": a Beast");
        }
    }

    [CardTest("DALA_BOSS_37p", "DALA_BOSS_37px")]
    private static void TalesOfFortuneShufflesOldTreasures()
    {
        foreach ((string id, int n) in new[] { ("DALA_BOSS_37p", 1), ("DALA_BOSS_37px", 3) })
        {
            Game game = H.NewGame();
            SetDeck(game.Player1);
            Use(game, id);
            H.Eq(n, game.Player1.DeckZone.Count, id + ": treasures in the deck");
            H.Check(game.Player1.DeckZone.All(c => c.Card.Id.StartsWith("LOOT")), id + ": old Treasures");
            H.Eq(n, game.Player1.DeckZone.Select(c => c.Card.Id).Distinct().Count(), id + ": different ones");
        }
    }

    [CardTest("DALA_BOSS_38p", "DALA_BOSS_38px")]
    private static void PortalPartyAddsAPortal()
    {
        string[] portals = { "KAR_073", "GVG_003", "KAR_077", "KAR_091", "DALA_BOSS_38t", "KAR_075", "KAR_076" };
        foreach (string id in new[] { "DALA_BOSS_38p", "DALA_BOSS_38px" })
        {
            Game game = H.NewGame();
            Use(game, id);
            H.Check(portals.Contains(game.Player1.HandZone.Single().Card.Id), id + ": a Portal");
        }
    }

    [CardTest("DALA_BOSS_38t")]
    private static void PartyPortalSummonsAPartygoer()
    {
        string[] goers = { "KARA_13_20", "GIL_805", "KARA_13_22", "DAL_721", "BRM_019", "CFM_659" };
        Game game = H.NewGame();
        H.Play(game, "DALA_BOSS_38t");
        H.Check(goers.Contains(game.Player1.BoardZone.Single().Card.Id), "a Partygoer");
    }

    [CardTest("DALA_BOSS_39p", "DALA_BOSS_39e")]
    private static void ForTheLightBuffsMinionsInHand()
    {
        Game game = H.NewGame();
        IPlayable a = H.Give(game.Player1, Yeti);
        IPlayable b = H.Give(game.Player1, Wisp);
        IPlayable spell = H.Give(game.Player1, Fireball);
        Use(game, "DALA_BOSS_39p");
        H.Check(((Minion)a).AttackDamage == 5 && ((Minion)a).Health == 6, "+1/+1");
        H.Check(((Minion)b).AttackDamage == 2 && ((Minion)b).Health == 2, "each minion in hand");
        H.Check(!Has(spell, "DALA_BOSS_39e"), "not a spell");
    }

    [CardTest("DALA_BOSS_40p", "DALA_BOSS_40px")]
    private static void ImmolationAuraDamagesMinionsThatAttackTheHero()
    {
        foreach ((string id, int dmg) in new[] { ("DALA_BOSS_40p", 2), ("DALA_BOSS_40px", 3) })
        {
            Game game = H.NewGame();
            Power(game, game.Player2, id);
            Minion a = H.Summon(game.Player1, Yeti);
            Minion b = H.Summon(game.Player1, Yeti);
            Minion target = H.Summon(game.Player2, Wisp);
            H.Attack(game, a, game.Player2.Hero);
            H.Eq(dmg, a.Damage, id + ": attacked the hero");
            H.Attack(game, b, target);
            H.Eq(1, b.Damage, id + ": a minion attack is not hit");
        }
    }

    [CardTest("DALA_BOSS_41p", "DALA_BOSS_41px")]
    private static void SummonCompanionSummonsAnimalCompanions()
    {
        string[] companions = { "NEW1_034", "NEW1_032", "NEW1_033" };
        Game game = H.NewGame();
        Use(game, "DALA_BOSS_41p");
        H.Check(companions.Contains(game.Player1.BoardZone.Single().Card.Id), "an Animal Companion");
        game = H.NewGame();
        Use(game, "DALA_BOSS_41px");
        H.Eq(2, game.Player1.BoardZone.Count, "Heroic: two");
        H.Eq(2, game.Player1.BoardZone.Select(m => m.Card.Id).Distinct().Count(), "different ones");
    }

    [CardTest("DALA_BOSS_42p", "DALA_BOSS_42px")]
    private static void PogoshuffleShufflesThreeCopies()
    {
        Game game = H.NewGame();
        SetDeck(game.Player1);
        Minion enemy = H.Summon(game.Player2, Raptor);
        Use(game, "DALA_BOSS_42p", enemy);
        H.Eq(3, InDeck(game.Player1, Raptor), "three copies in my deck");
        H.Eq(1, game.Player2.BoardZone.Count, "the minion stays");

        game = H.NewGame();
        SetDeck(game.Player1);
        Minion mine = H.Summon(game.Player1, Raptor);
        Use(game, "DALA_BOSS_42px", mine);
        H.Eq(2, InDeck(game.Player1, Raptor), "Heroic: three, then one drawn");
        H.Eq(1, InHand(game.Player1, Raptor), "drawn");
    }

    [CardTest("DALA_BOSS_44p", "DALA_BOSS_44px", "DALA_BOSS_44e", "DALA_BOSS_44ex")]
    private static void DarkTidingsBuffsADeckMinionAndPutsItOnTop()
    {
        foreach ((string id, int buff) in new[] { ("DALA_BOSS_44p", 2), ("DALA_BOSS_44px", 4) })
        {
            Game game = H.NewGame();
            SetDeck(game.Player1, Fireball, Yeti, Fireball);
            int historyStart = game.PowerHistory.Full.Count;
            Use(game, id);
            IPlayable top = game.Player1.DeckZone.TopCard;
            H.Eq(Yeti, top.Card.Id, id + ": the minion is on top");
            var reveal = game.PowerHistory.Full.Skip(historyStart).OfType<PowerHistoryBlockStart>()
                .Single(block => block.BlockType == BlockType.REVEAL_CARD);
            H.Eq(game.Player1.Hero.HeroPower.Id, reveal.Source, id + ": the power reveals the card");
            H.Eq(top.Id, reveal.Target, id + ": reveal targets the selected deck minion");
            H.Check(game.PowerHistory.Full.Skip(historyStart).OfType<PowerHistoryShowEntity>()
                .Any(show => show.Entity.Id == top.Id && show.Entity.Tags.TryGetValue(GameTag.REVEALED, out int flag) && flag == 1),
                id + ": reveal shows the minion to the client");
            H.Eq(4 + buff, ((Minion)top).AttackDamage, id + ": +" + buff + " Attack");
            H.Eq(5 + buff, ((Minion)top).Health, id + ": and Health");
        }
    }

    [CardTest("DALA_BOSS_45p", "DALA_BOSS_45px")]
    private static void RayOfSufferingGrowsEachUse()
    {
        foreach (string id in new[] { "DALA_BOSS_45p", "DALA_BOSS_45px" })
        {
            Game game = H.NewGame();
            Use(game, id);
            H.Eq(29, game.Player2.Hero.Health, id + ": 1 damage");
            game.Player1.Hero.HeroPower.IsExhausted = false;
            H.HeroPower(game);
            H.Eq(27, game.Player2.Hero.Health, id + ": then 2");
        }
    }

    [CardTest("DALA_BOSS_46p", "DALA_BOSS_46px")]
    private static void ProtectiveBubbleGivesDivineShield()
    {
        Game game = H.NewGame();
        Minion yeti = H.Summon(game.Player1, Yeti);
        Use(game, "DALA_BOSS_46p", yeti);
        H.Check(yeti.HasDivineShield, "Divine Shield");
        game = H.NewGame();
        Minion a = H.Summon(game.Player1, Yeti), b = H.Summon(game.Player1, Wisp), e = H.Summon(game.Player2, Wisp);
        Use(game, "DALA_BOSS_46px");
        H.Check(a.HasDivineShield && b.HasDivineShield && !e.HasDivineShield, "Heroic: all of your minions");
    }

    [CardTest("DALA_BOSS_47p", "DALA_BOSS_47px", "DALA_BOSS_47t")]
    private static void LavaBelchSummonsAMoltenRockThatBurnsEveryone()
    {
        foreach (string id in new[] { "DALA_BOSS_47p", "DALA_BOSS_47px" })
        {
            Game game = H.NewGame();
            Use(game, id);
            Minion rock = game.Player1.BoardZone.Single();
            H.Eq("DALA_BOSS_47t", rock.Card.Id, id + ": a Molten Rock");
            Minion enemy = H.Summon(game.Player2, Yeti);
            H.EndTurn(game);
            H.Eq(29, game.Player1.Hero.Health, id + ": 1 damage to all characters at the end of the turn");
            H.Eq(29, game.Player2.Hero.Health, id + ": both heroes");
            H.Eq(1, enemy.Damage, id + ": minions too");
            H.Eq(1, rock.Damage, id + ": itself too");
        }
    }

    [CardTest("DALA_BOSS_49p", "DALA_BOSS_49px")]
    private static void UncontrollableEnergyDamagesAllEnemiesAfterASpell()
    {
        foreach ((string id, int dmg) in new[] { ("DALA_BOSS_49p", 1), ("DALA_BOSS_49px", 2) })
        {
            Game game = H.NewGame();
            Power(game, game.Player1, id);
            Minion enemy = H.Summon(game.Player2, Yeti);
            Minion mine = H.Summon(game.Player1, Yeti);
            H.Play(game, Coin);
            H.Eq(dmg, enemy.Damage, id + ": enemy minions");
            H.Eq(30 - dmg, game.Player2.Hero.Health, id + ": the enemy hero");
            H.Eq(0, mine.Damage, id + ": not mine");
        }
    }

    [CardTest("DALA_BOSS_50p", "DALA_BOSS_50px")]
    private static void SandBreathHitsARandomEnemy()
    {
        foreach ((string id, int dmg) in new[] { ("DALA_BOSS_50p", 2), ("DALA_BOSS_50px", 4) })
        {
            Game game = H.NewGame();
            Use(game, id);
            H.Eq(30 - dmg, game.Player2.Hero.Health, id + ": the only enemy");
            H.Eq(30, game.Player1.Hero.Health, id + ": never my own hero");
        }
    }
}
