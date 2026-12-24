using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Model.Zones;
using static HK;

/// <summary>The Dalaran Heist: the Hero Powers and cards of bosses 51-74 and the boss-deck cards of other sets.</summary>
internal static class HeistBossTestsC
{
    [CardTest("DALA_BOSS_43p")]
    private static void NorroaShortensOnlyTheOpponentsTurn()
    {
        Game game = H.NewGame();
        Power(game, game.Player2, "DALA_BOSS_43p");
        H.Eq(30, game.Player1.TimeOut, "25 playable seconds plus animation allowance");
        H.Eq(75, game.Player2.TimeOut, "the boss keeps her normal clock");
        Power(game, game.Player2, "CS2_034");
        H.Eq(75, game.Player1.TimeOut, "replacing the passive restores normal turns");
    }

    [CardTest("DALA_BOSS_60p", "DALA_BOSS_60px", "DALA_504")]
    private static void KhadgarsElementalsEachCopyAFriendlySpell()
    {
        foreach (string power in new[] { "DALA_BOSS_60p", "DALA_BOSS_60px" })
        {
            Game game = H.NewGame();
            Use(game, power);
            H.Eq(1, OnBoard(game.Player1, "DALA_504"), "hero power summons the elemental");
            H.Summon(game.Player1, "DALA_504");
            H.Play(game, Moonfire, game.Player2.Hero);
            H.Eq(27, game.Player2.Hero.Health, "two elementals add two casts");
            H.EndTurn(game);
            H.Play(game, Moonfire, game.Player1.Hero);
            H.Eq(29, game.Player1.Hero.Health, "the opponent's spell is not copied");
        }
    }

    [CardTest("DALA_BOSS_51p", "DALA_BOSS_51t")]
    private static void TinkerSummonsASquirrelBombThatExplodesNextTurn()
    {
        Game game = H.NewGame();
        Use(game, "DALA_BOSS_51p");
        Minion bomb = game.Player1.BoardZone.Single();
        H.Eq("DALA_BOSS_51t", bomb.Card.Id, "a Squirrel Bomb");
        Minion enemy = H.Summon(game.Player2, Yeti);
        Minion friend = H.Summon(game.Player1, Yeti);
        H.EndTurn(game);
        H.Check(!bomb.IsDead, "not on the opponent's turn");
        H.EndTurn(game);
        H.Check(bomb.IsDead, "destroyed at the start of my turn");
        H.Eq(2, enemy.Damage, "2 damage to enemy minions");
        H.Eq(28, game.Player2.Hero.Health, "and the enemy hero");
        H.Eq(0, friend.Damage, "not my minions");
    }

    [CardTest("DALA_BOSS_51t2")]
    private static void ThoriumChickenPunishesEachCardTheOpponentPlays()
    {
        Game game = H.NewGame();
        H.Summon(game.Player2, "DALA_BOSS_51t2");
        H.Play(game, Wisp);
        H.Eq(27, game.Player1.Hero.Health, "3 damage to their hero");
        H.Play(game, Coin);
        H.Eq(24, game.Player1.Hero.Health, "after each card");
        H.EndTurn(game);
        H.Play(game, Wisp);
        H.Eq(24, game.Player1.Hero.Health, "not when its owner plays");
    }

    [CardTest("DALA_BOSS_52p", "DALA_BOSS_52px", "DALA_BOSS_52e", "DALA_BOSS_52ex")]
    private static void HoldTheGatesGivesHealthAndTaunt()
    {
        foreach ((string id, int hp) in new[] { ("DALA_BOSS_52p", 2), ("DALA_BOSS_52px", 4) })
        {
            Game game = H.NewGame();
            Minion yeti = H.Summon(game.Player2, Yeti);
            Use(game, id, yeti);
            H.Eq(5 + hp, yeti.Health, id + ": +" + hp + " Health");
            H.Check(yeti.HasTaunt, id + ": Taunt");
        }
    }

    [CardTest("DALA_BOSS_53p", "DALA_BOSS_53px", "DALA_BOSS_53e")]
    private static void BoogieWoogieResummonsTheMinion()
    {
        foreach (string id in new[] { "DALA_BOSS_53p", "DALA_BOSS_53px" })
        {
            Game game = H.NewGame();
            Minion raptor = H.Summon(game.Player1, Raptor);
            Minion enemy = H.Summon(game.Player2, Yeti);
            var power = Power(game, game.Player1, id);
            H.Check(H.CanPlay(game, power, raptor) && !H.CanPlay(game, power, enemy), id + ": offers the friendly minion only");
            H.HeroPower(game, raptor);
            H.Kill(game, raptor);
            Minion again = game.Player1.BoardZone.Single();
            H.Eq(Raptor, again.Card.Id, id + ": resummoned");
            H.Check(!Has(again, "DALA_BOSS_53e"), id + ": once");
        }
    }

    [CardTest("DALA_BOSS_54p")]
    private static void SpellLockOverloadsSpellsForTheirCost()
    {
        Game game = H.NewGame();
        Power(game, game.Player2, "DALA_BOSS_54p");
        H.Play(game, Fireball, game.Player2.Hero);
        H.Eq(4, game.Player1.OverloadOwed, "my 4-Cost spell: Overload (4)");
        H.Play(game, Coin);
        H.Eq(4, game.Player1.OverloadOwed, "a 0-Cost spell: nothing");
        H.EndTurn(game);
        H.Play(game, Moonfire, game.Player1.Hero);
        H.Eq(0, game.Player2.OverloadOwed, "Moonfire costs (0)");
        H.Play(game, "CS2_024", game.Player1.Hero); // Frostbolt (2)
        H.Eq(2, game.Player2.OverloadOwed, "the boss's own spells too");
    }

    [CardTest("DALA_BOSS_55p", "DALA_BOSS_55px", "DALA_503")]
    private static void RaiseTheAlarmSummonsKirinTorGuards()
    {
        foreach (string id in new[] { "DALA_BOSS_55p", "DALA_BOSS_55px" })
        {
            Game game = H.NewGame();
            Use(game, id);
            Minion first = game.Player1.BoardZone.Single();
            H.Eq("DALA_503", first.Card.Id, id + ": a Kirin Tor Guard");
            H.Eq(1, first.AttackDamage, id + ": 1 Attack alone");
            Round(game);
            Power(game, game.Player1, id);
            H.HeroPower(game);
            H.Eq(2, first.AttackDamage, id + ": +1 for the other Guard");
            H.Eq(2, game.Player1.BoardZone[1].AttackDamage, id + ": both");
            H.Summon(game.Player2, "DALA_503");
            H.Eq(2, first.AttackDamage, id + ": enemy Guards don't count");
            H.Summon(game.Player1, "DALA_833t");
            H.Eq(2, first.AttackDamage, id + ": a cart does not count");
            var untouchable = H.Summon(game.Player1, "DALA_503");
            untouchable[GameTag.DORMANT] = 1;
            game.AuraUpdate();
            H.Eq(2, first.AttackDamage, id + ": an Untouchable Guard does not count");
        }
    }

    [CardTest("DALA_BOSS_56p", "DALA_BOSS_56e")]
    private static void BriberySummonsFromTheOpponentsDeckAndGivesItBack()
    {
        Game game = H.NewGame();
        SetDeck(game.Player2, Raptor);
        Use(game, "DALA_BOSS_56p");
        Minion bribed = game.Player1.BoardZone.Single();
        H.Eq(Raptor, bribed.Card.Id, "their minion, on my side");
        H.Eq(0, game.Player2.DeckZone.Count, "it left their deck");
        H.Kill(game, bribed);
        H.Eq(1, InHand(game.Player2, Raptor), "it dies: back to the opponent's hand");
    }

    [CardTest("DALA_BOSS_57p")]
    private static void GreedIsGoodBuysTheFirstCardEachTurnForACoin()
    {
        Game game = H.NewGame();
        Power(game, game.Player2, "DALA_BOSS_57p");
        H.Play(game, Wisp);
        H.Eq(1, InHand(game.Player2, Wisp), "a copy for the boss");
        H.Eq(1, InHand(game.Player1, "GVG_028t"), "a Coin for the player");
        H.Play(game, Raptor);
        H.Eq(0, InHand(game.Player2, Raptor), "only the first card each turn");
        Round(game);
        H.Play(game, game.Player1.HandZone.First(c => c.Card.Id == "GVG_028t"));
        H.Eq(0, InHand(game.Player1, "GVG_028t"), "Gallywix's Coin isn't bought");
        H.Play(game, Raptor);
        H.Eq(1, InHand(game.Player2, Raptor), "a new turn: the first card again");
    }

    [CardTest("DALA_BOSS_58p", "DALA_BOSS_58e")]
    private static void BlastPowderDestroysTheMinionWhenItTakesDamage()
    {
        Game game = H.NewGame();
        Minion yeti = H.Summon(game.Player2, Yeti);
        Use(game, "DALA_BOSS_58p", yeti);
        H.Check(Has(yeti, "DALA_BOSS_58e"), "coated");
        H.Play(game, Moonfire, yeti);
        H.Check(yeti.IsDead, "1 damage destroys it");
    }

    [CardTest("DALA_BOSS_58t", "DALA_BOSS_58t2")]
    private static void TheWiresHurtTheirOwnerWhileTouching()
    {
        Game game = H.NewGame();
        H.Summon(game.Player1, "DALA_BOSS_58t");
        H.Summon(game.Player1, "DALA_BOSS_58t2");
        Round(game);
        H.Eq(25, game.Player1.Hero.Health, "touching: 5 damage at the start of my turn");

        game = H.NewGame();
        H.Summon(game.Player1, "DALA_BOSS_58t");
        H.Summon(game.Player1, Wisp);
        H.Summon(game.Player1, "DALA_BOSS_58t2");
        Round(game);
        H.Eq(30, game.Player1.Hero.Health, "apart: nothing");
    }

    [CardTest("DALA_BOSS_59p", "DALA_BOSS_59px", "DALA_BOSS_59t3")]
    private static void BlackmailReplacesACardWithExtortionThatReturnsIt()
    {
        foreach (string id in new[] { "DALA_BOSS_59p", "DALA_BOSS_59px" })
        {
            Game game = H.NewGame();
            IPlayable ball = H.Give(game.Player2, Fireball);
            Use(game, id);
            IPlayable ext = game.Player2.HandZone.Single();
            H.Eq("DALA_BOSS_59t3", ext.Card.Id, id + ": an Extortion in its place");
            H.Eq(Zone.SETASIDE, ball.Zone.Type, id + ": the card is kept aside");
            H.Eq(19, PayloadRules.ReferenceBuilderType(ext.Card), "Extortion names an entity in native card text");
            H.Check(!PayloadRules.MasksReference(ext.Card) && PayloadRules.ReferencesEntity(ext.Card, GameTag.TAG_SCRIPT_DATA_NUM_1),
                "native projection treats tag 2 as a visible entity reference");
            H.Check(PayloadRules.IsStored(ball) && PayloadRules.SharedWith(ball, game.Player2.PlayerId)
                && !PayloadRules.SharedWith(ball, game.Player1.PlayerId), "only Extortion's owner can see the stored card");
            H.EndTurn(game);
            H.Play(game, ext);
            H.Check(game.Player2.HandZone.Contains(ball), id + ": Extortion returns the same card");
            H.Check(!PayloadRules.IsStored(ball), "the returned card resumes ordinary hand visibility");
        }
    }

    [CardTest("DALA_BOSS_59p", "DALA_BOSS_59t3")]
    private static void BlackmailAdmitsExtortionOnceAtTheStolenCardsPosition()
    {
        var game = H.NewGame();
        var victim = game.Player2;
        var hand = Enumerable.Range(0, 10).Select(_ => H.Give(victim, Fireball)).ToArray();
        victim.PendingQuestRewards.Enqueue((Raptor, victim.Hero.Id));
        const int position = 3;
        game.SetRandomSeed(Enumerable.Range(1, 60).First(seed => new Util.DeepCloneableRandom(seed).Next(hand.Length) == position));
        int entries = 0;
        game.TriggerManager.ZoneTrigger += sender =>
        {
            if (sender is IPlayable card && card.Card.Id == "DALA_BOSS_59t3" && card.Zone == victim.HandZone)
            {
                entries++;
                H.Eq(position, card.ZonePosition, "hand-entry observers see the intended position");
            }
        };

        Use(game, "DALA_BOSS_59p");

        var extortion = victim.HandZone[position];
        H.Eq("DALA_BOSS_59t3", extortion.Card.Id, "Extortion occupies the stolen slot");
        H.Eq(hand[position].Id, extortion[GameTag.TAG_SCRIPT_DATA_NUM_1], "Extortion points to the original");
        H.Eq(Zone.SETASIDE, hand[position].Zone.Type, "the original is held aside");
        H.Eq(1, entries, "Extortion triggers hand-entry processing once");
        H.Eq(1, victim.PendingQuestRewards.Count, "the transient vacancy does not admit a reward");
        H.Check(victim.HandZone.Where((_, i) => i != position).SequenceEqual(hand.Where((_, i) => i != position)),
            "other hand positions stay intact");
    }

    [CardTest("DALA_BOSS_59t", "DALA_BOSS_59e")]
    private static void LotusBruiserGrowsWhenAnExtortionIsPlayed()
    {
        Game game = H.NewGame();
        Minion bruiser = H.Summon(game.Player2, "DALA_BOSS_59t");
        H.Play(game, "DALA_BOSS_59t3");
        H.Eq(4, bruiser.AttackDamage, "+2 Attack");
        H.Eq(5, bruiser.Health, "+2 Health");
        H.Play(game, Coin);
        H.Eq(4, bruiser.AttackDamage, "only an Extortion");
    }

    [CardTest("DALA_BOSS_59t2")]
    private static void FruitSlasherHitsAnEnemyAndWithComboAllOthers()
    {
        Game game = H.NewGame(p1: CardClass.ROGUE);
        Minion a = H.Summon(game.Player2, Yeti), b = H.Summon(game.Player2, Yeti);
        H.Play(game, "DALA_BOSS_59t2", a);
        H.Eq(4, a.Damage, "4 damage to an enemy");
        H.Eq(0, b.Damage, "no Combo: only it");

        game = H.NewGame(p1: CardClass.ROGUE);
        a = H.Summon(game.Player2, Yeti); b = H.Summon(game.Player2, Yeti);
        H.Play(game, Coin);
        H.Play(game, "DALA_BOSS_59t2", a);
        H.Eq(4, a.Damage, "Combo: 4 to it");
        H.Eq(1, b.Damage, "and 1 to all other enemies");
        H.Eq(29, game.Player2.Hero.Health, "the enemy hero too");
    }

    [CardTest("DALA_BOSS_61p")]
    private static void WebGrabMakesTheOpponentSummonAMinionFromHand()
    {
        Game game = H.NewGame();
        IPlayable yeti = H.Give(game.Player2, Yeti);
        H.Give(game.Player2, Fireball);
        Use(game, "DALA_BOSS_61p");
        H.Check(game.Player2.BoardZone.Contains((Minion)yeti), "their minion from their hand");
        H.Eq(1, game.Player2.HandZone.Count, "a spell stays");
    }

    [CardTest("DALA_BOSS_61t")]
    private static void PhaseSpiderCantAttackWhileAMinionIsOpposite()
    {
        Game game = H.NewGame();
        Minion spider = H.Summon(game.Player1, "DALA_BOSS_61t");
        H.Check(spider.CanAttack, "nothing opposite: it can attack");
        H.Summon(game.Player2, Wisp);
        game.AuraUpdate();
        H.Check(!spider.CanAttack, "a minion opposite: it can't");
        H.Check(spider.IsImmune, "Immune");
    }

    [CardTest("DALA_BOSS_61t")]
    private static void PhaseSpiderChecksThePhysicalSlotAcrossALocation()
    {
        var game = H.NewGame();
        H.Summon(game.Player1, Yeti);
        var spider = H.Summon(game.Player1, "DALA_BOSS_61t");
        H.EndTurn(game);
        H.Play(game, "JAIL_877");
        var opposite = H.Summon(game.Player2, Wisp);
        H.Check(game.Player2.BoardZone.GetSlot(0) is BoardObject && game.Player2.BoardZone.GetSlot(1) == opposite,
            "Location precedes the opposite minion");
        H.Check(spider[GameTag.CANT_ATTACK] != 0, "minion in matching physical slot blocks the Spider");
        opposite[GameTag.DORMANT] = 1;
        H.Summon(game.Player2, Yeti);
        game.AuraUpdate();
        H.Eq(0, spider[GameTag.CANT_ATTACK], "Untouchable opposite and adjacent ordinary minion do not block");
    }

    [CardTest("DALA_BOSS_62p", "DALA_BOSS_62e")]
    private static void DarkenLowersAllAttackUntilTheNextTurn()
    {
        Game game = H.NewGame();
        Minion mine = H.Summon(game.Player1, Yeti), theirs = H.Summon(game.Player2, Yeti);
        Use(game, "DALA_BOSS_62p");
        H.Eq(2, mine.AttackDamage, "-2 Attack on all minions");
        H.Eq(2, theirs.AttackDamage, "both sides");
        H.EndTurn(game);
        H.Eq(2, theirs.AttackDamage, "through the opponent's turn");
        H.EndTurn(game);
        H.Eq(4, mine.AttackDamage, "gone at the start of my next turn");
        H.Eq(4, theirs.AttackDamage, "on both sides");
    }

    [CardTest("DALA_BOSS_62px", "DALA_BOSS_62ex")]
    private static void DarkenHeroicLowersTheOpponentsMinions()
    {
        Game game = H.NewGame();
        Power(game, game.Player2, "DALA_BOSS_62px");
        var yeti = (Minion)H.Play(game, Yeti);
        H.Eq(3, yeti.AttackDamage, "the opponent's minion: -1 Attack");
        H.EndTurn(game);
        var own = (Minion)H.Play(game, Yeti);
        H.Eq(4, own.AttackDamage, "not the boss's own");
    }

    [CardTest("DALA_BOSS_63p", "DALA_BOSS_63px")]
    private static void BullyHitsADamagedMinion()
    {
        foreach ((string id, int dmg) in new[] { ("DALA_BOSS_63p", 2), ("DALA_BOSS_63px", 4) })
        {
            Game game = H.NewGame();
            Minion fresh = H.Summon(game.Player2, Yeti), hurt = H.Summon(game.Player2, "EX1_016"); // Sylvanas 5/5
            Hurt(hurt, 1);
            var power = Power(game, game.Player1, id);
            H.Check(H.CanPlay(game, power, hurt) && !H.CanPlay(game, power, fresh), id + ": offers the damaged minion only");
            H.HeroPower(game, hurt);
            H.Eq(1 + dmg, hurt.Damage, id + ": " + dmg + " damage");
        }
    }

    [CardTest("DALA_BOSS_64p", "DALA_BOSS_64e")]
    private static void InvestReturnsAMinionWithPlusFour()
    {
        Game game = H.NewGame();
        Minion raptor = H.Summon(game.Player1, Raptor);
        Use(game, "DALA_BOSS_64p", raptor);
        var back = (Minion)game.Player1.HandZone.Single();
        H.Check(back.AttackDamage == 7 && back.Health == 6, "in hand with +4/+4");
    }

    [CardTest("DALA_BOSS_64px")]
    private static void InvestHeroicAlsoCopiesIt()
    {
        Game game = H.NewGame();
        Minion raptor = H.Summon(game.Player1, Raptor);
        Use(game, "DALA_BOSS_64px", raptor);
        H.Eq(2, InHand(game.Player1, Raptor), "the minion and a copy");
        H.Check(game.Player1.HandZone.All(c => ((Minion)c).AttackDamage == 7), "both +4/+4");
    }

    [CardTest("DALA_BOSS_65p")]
    private static void ImperviousCapsDamageAtThree()
    {
        Game game = H.NewGame();
        Power(game, game.Player2, "DALA_BOSS_65p");
        H.Play(game, Fireball, game.Player2.Hero);
        H.Eq(27, game.Player2.Hero.Health, "6 damage: only 3");
        H.Play(game, Moonfire, game.Player2.Hero);
        H.Eq(26, game.Player2.Hero.Health, "a small hit is unchanged");
    }

    [CardTest("DALA_BOSS_66p")]
    private static void NextSwapsTheLeftmostCardOfEachHandWithTheDeck()
    {
        Game game = H.NewGame();
        SetDeck(game.Player1, Fireball);
        SetDeck(game.Player2, Raptor);
        IPlayable mine = H.Give(game.Player1, Yeti);
        IPlayable theirs = H.Give(game.Player2, Wisp);
        Use(game, "DALA_BOSS_66p");
        H.Eq(Fireball, game.Player1.HandZone.Single().Card.Id, "mine: the deck card");
        H.Eq(Yeti, game.Player1.DeckZone.Single().Card.Id, "my left-most card into the deck");
        H.Eq(Raptor, game.Player2.HandZone.Single().Card.Id, "theirs too");
        H.Eq(Wisp, game.Player2.DeckZone.Single().Card.Id, "their left-most into their deck");
    }

    [CardTest("DALA_BOSS_66p")]
    private static void NextSwapsAtFullDeckAndHandCapacity()
    {
        var game = H.NewGame();
        foreach (var owner in new[] { game.Player1, game.Player2 })
        {
            SetDeck(owner, Enumerable.Repeat(Yeti, DeckZone.DeckMaximumCapcity).ToArray());
            for (int i = 0; i < owner.HandZone.Capacity; i++) H.Give(owner, Wisp);
            owner.PendingQuestRewards.Enqueue((Raptor, owner.Hero.Id));
        }
        var owners = new[] { game.Player1, game.Player2 };
        var outgoing = owners.Select(owner => owner.HandZone[0]).ToArray();
        var originalDecks = owners.Select(owner => owner.DeckZone.ToArray()).ToArray();

        Use(game, "DALA_BOSS_66p");

        for (int i = 0; i < owners.Length; i++)
        {
            var owner = owners[i];
            H.Check(owner.DeckZone.IsFull && owner.DeckZone.Contains(outgoing[i]), "the outgoing hand entity fills the reserved deck slot");
            var drawn = owner.HandZone.Intersect(originalDecks[i]).Single();
            H.Check(owner.HandZone.IsFull && !owner.DeckZone.Contains(drawn), "one original deck entity fills the reserved hand slot");
            H.Eq(HistoryHandEntryKind.Draw, game.HistoryFacts.Query.LatestHandEntry(drawn.Id).EntryKind, "replacement resolves as a draw");
            H.Eq(1, owner.PendingQuestRewards.Count, "the transient vacancy does not admit a reward");
        }
    }

    [CardTest("DALA_BOSS_67p")]
    private static void ArcaneRunesAddsAnArcaneSpell()
    {
        string[] runes = { "AT_004", "CFM_623", "EX1_277", "CS2_023", "CS2_025" };
        Game game = H.NewGame();
        Use(game, "DALA_BOSS_67p");
        H.Check(runes.Contains(game.Player1.HandZone.Single().Card.Id), "an Arcane spell");
    }

    [CardTest("DALA_BOSS_68p", "DALA_BOSS_68px")]
    private static void PortalsSummonAMinionAfterASpell()
    {
        Game game = H.NewGame();
        Power(game, game.Player1, "DALA_BOSS_68p");
        H.Play(game, Fireball, game.Player2.Hero);
        H.Eq(1, game.Player1.BoardZone.Single().Card.Cost, "Mini Portal: a 1-Cost minion");

        game = H.NewGame();
        Power(game, game.Player1, "DALA_BOSS_68px");
        H.Play(game, Fireball, game.Player2.Hero);
        H.Eq(4, game.Player1.BoardZone.Single().Card.Cost, "Mega Portal: the spell's cost");
    }

    [CardTest("DALA_BOSS_69p", "DALA_BOSS_69px")]
    private static void DragonwrathGivesTheHeroSpellDamage()
    {
        foreach (string id in new[] { "DALA_BOSS_69p", "DALA_BOSS_69px" })
        {
            Game game = H.NewGame();
            Use(game, id);
            H.Play(game, Moonfire, game.Player2.Hero);
            H.Eq(28, game.Player2.Hero.Health, id + ": Spell Damage +1");
            game.Player1.Hero.HeroPower.IsExhausted = false;
            H.HeroPower(game);
            H.Eq(2, game.Player1.Hero.HeroPower[GameTag.TAG_SCRIPT_DATA_NUM_1], id + ": +2 currently");
            H.Play(game, Moonfire, game.Player2.Hero);
            H.Eq(25, game.Player2.Hero.Health, id + ": Spell Damage +2");
        }
    }

    [CardTest("DALA_BOSS_70p", "DALA_BOSS_70px", "DALA_BOSS_70e")]
    private static void BombardmentHitsMinionsThenReloads()
    {
        Game game = H.NewGame();
        Minion mine = H.Summon(game.Player1, Yeti), theirs = H.Summon(game.Player2, Yeti);
        Use(game, "DALA_BOSS_70p");
        H.Check(mine.Damage == 2 && theirs.Damage == 2, "Normal: 2 damage to all minions");
        H.Check(Has(game.Player1, "DALA_BOSS_70e"), "reloading");
        Round(game);
        game.Player1.Hero.HeroPower.IsExhausted = false;
        H.Check(!H.CanPlay(game, game.Player1.Hero.HeroPower) && !game.Player1.Options().Any(o => o is SabberStoneCore.Tasks.PlayerTasks.HeroPowerTask), "disabled while reloading");
        Round(game);
        Round(game);
        H.Check(!Has(game.Player1, "DALA_BOSS_70e") && H.CanPlay(game, game.Player1.Hero.HeroPower),
            "reloaded and playable after two more turns");

        game = H.NewGame();
        mine = H.Summon(game.Player1, Yeti); theirs = H.Summon(game.Player2, Yeti);
        Use(game, "DALA_BOSS_70px");
        H.Check(mine.Damage == 0 && theirs.Damage == 3, "Heroic: 3 to enemy minions");
    }

    [CardTest("DALA_BOSS_71p", "DALA_BOSS_71px")]
    private static void SummonProtectorsSummonsTauntTreants()
    {
        foreach ((string id, int n) in new[] { ("DALA_BOSS_71p", 1), ("DALA_BOSS_71px", 2) })
        {
            Game game = H.NewGame();
            Use(game, id);
            H.Eq(n, OnBoard(game.Player1, "EX1_573t"), id);
            H.Check(game.Player1.BoardZone.All(m => m.HasTaunt && m.AttackDamage == 2 && m.Health == 2), id + ": 2/2 Taunt");
        }
    }

    [CardTest("DALA_BOSS_72p")]
    private static void SteelskinPreventsSelfDamage()
    {
        Game game = H.NewGame();
        Power(game, game.Player1, "DALA_BOSS_72p");
        H.Play(game, "CS2_062"); // Hellfire: 3 to all characters
        H.Eq(30, game.Player1.Hero.Health, "my own spell can't hurt me");
        H.Eq(27, game.Player2.Hero.Health, "the enemy hero is hit");
        H.EndTurn(game);
        H.Play(game, Moonfire, game.Player1.Hero);
        H.Eq(29, game.Player1.Hero.Health, "the opponent can");
    }

    [CardTest("DALA_BOSS_73p", "DALA_BOSS_73px", "DALA_BOSS_73e", "DALA_BOSS_73ex")]
    private static void EarthmothersRageGivesWindfury()
    {
        Game game = H.NewGame();
        Minion yeti = H.Summon(game.Player1, Yeti);
        Use(game, "DALA_BOSS_73p", yeti);
        H.Check(yeti.HasWindfury, "Windfury");
        game = H.NewGame();
        yeti = H.Summon(game.Player1, Yeti);
        Use(game, "DALA_BOSS_73px", yeti);
        H.Check(yeti[GameTag.MEGA_WINDFURY] == 1, "Mega-Windfury");
        H.Attack(game, yeti, game.Player2.Hero);
        H.Attack(game, yeti, game.Player2.Hero);
        H.Attack(game, yeti, game.Player2.Hero);
        H.Attack(game, yeti, game.Player2.Hero);
        H.Eq(14, game.Player2.Hero.Health, "four attacks");
    }

    [CardTest("DALA_BOSS_74p", "DALA_BOSS_74px")]
    private static void SoulWeaveDiscardsForAMinionOfTheSameCost()
    {
        foreach (string id in new[] { "DALA_BOSS_74p", "DALA_BOSS_74px" })
        {
            Game game = H.NewGame();
            H.Give(game.Player1, Fireball);
            Use(game, id);
            H.Eq(0, game.Player1.HandZone.Count, id + ": discarded");
            H.Eq(4, game.Player1.BoardZone.Single().Card.Cost, id + ": a 4-Cost minion");
        }
    }

    [CardTest("DALA_501")]
    private static void CheerfulSpiritCopiesDrawnSpellsIntoTheDeck()
    {
        Game game = H.NewGame();
        SetDeck(game.Player1, Fireball, Yeti);
        H.Summon(game.Player1, "DALA_501");
        Round(game);
        H.Eq(1, InDeck(game.Player1, Fireball), "a copy of the drawn spell in the deck");

        game = H.NewGame();
        SetDeck(game.Player1, Yeti);
        H.Summon(game.Player1, "DALA_501");
        Round(game);
        H.Eq(0, game.Player1.DeckZone.Count, "a drawn minion: no copy");
    }

    [CardTest("DALA_502", "DALA_502e")]
    private static void InfuriatedBankerGrowsWhenACoinIsPlayed()
    {
        Game game = H.NewGame();
        Minion banker = H.Summon(game.Player1, "DALA_502");
        H.Play(game, Coin);
        H.Eq(2, banker.AttackDamage, "+1 Attack");
        H.EndTurn(game);
        H.Play(game, Coin);
        H.Eq(3, banker.Health, "either player's Coin");
    }

    [CardTest("KARA_00_08")]
    private static void ArchmagesApprenticeShufflesCastSpells()
    {
        Game game = H.NewGame();
        SetDeck(game.Player1);
        H.Summon(game.Player1, "KARA_00_08");
        H.Play(game, Moonfire, game.Player2.Hero);
        H.Eq(1, InDeck(game.Player1, Moonfire), "a copy in my deck");
    }

    [CardTest("LOOTA_109", "LOOTA_109e")]
    private static void GluttonousTroggGrowsOnEnemySpells()
    {
        Game game = H.NewGame();
        Minion trogg = H.Summon(game.Player2, "LOOTA_109");
        H.Play(game, Coin);
        H.Eq(4, trogg.AttackDamage, "+1/+1 for an enemy spell");
        H.EndTurn(game);
        H.Play(game, Coin);
        H.Eq(4, trogg.AttackDamage, "not its owner's");
    }

    [CardTest("ICCA01_009")]
    private static void NeedyHunterAddsACoinWhenItAttacks()
    {
        Game game = H.NewGame();
        Minion hunter = H.Summon(game.Player1, "ICCA01_009");
        H.Attack(game, hunter, game.Player2.Hero);
        H.Eq(1, InHand(game.Player1, Coin), "a Coin");
    }

    [CardTest("ICCA01_010")]
    private static void AFKayCantAttack()
    {
        Game game = H.NewGame();
        Minion kay = H.Summon(game.Player1, "ICCA01_010");
        H.Check(!kay.CanAttack, "can't attack");
    }

    [CardTest("ICCA01_011")]
    private static void WarlockOnFireBurnsAtTheEndOfTheTurn()
    {
        Game game = H.NewGame();
        Minion w = H.Summon(game.Player1, "ICCA01_011");
        H.EndTurn(game);
        H.Check(w.IsDead, "1 damage at the end of my turn (7/1)");
    }

    [CardTest("LOOTA_BOSS_26p3")]
    private static void BeamOfDeathDestroysDamagedEnemyMinions()
    {
        Game game = H.NewGame();
        Minion hurt = H.Summon(game.Player2, Yeti), fine = H.Summon(game.Player2, Yeti), mine = H.Summon(game.Player1, Yeti);
        var untouchable = H.Summon(game.Player2, Yeti);
        untouchable[GameTag.DORMANT] = 1;
        Hurt(hurt, 1); Hurt(mine, 1);
        Hurt(untouchable, 1);
        H.Play(game, "LOOTA_BOSS_26p3");
        H.Check(hurt.IsDead && !fine.IsDead && !mine.IsDead, "damaged enemy minions only");
        H.Check(untouchable.Zone == game.Player2.BoardZone && !untouchable.IsDead, "skips damaged Untouchable minion");
    }

    [CardTest("LOOTA_BOSS_26p5")]
    private static void BeamOfFearShufflesAnEnemyMinionIntoItsDeck()
    {
        for (int seed = 1; seed <= 8; seed++)
        {
            Game game = H.NewGame(seed: seed);
            SetDeck(game.Player2);
            var cart = H.Summon(game.Player2, "DALA_833t");
            var raptor = H.Summon(game.Player2, Raptor);
            H.Play(game, "LOOTA_BOSS_26p5");
            H.Eq(cart, game.Player2.BoardZone.Single(), "Untouchable cart stays on board");
            H.Check(raptor.Zone == game.Player2.DeckZone, "the only eligible minion goes into its owner's deck");
        }
    }
}
