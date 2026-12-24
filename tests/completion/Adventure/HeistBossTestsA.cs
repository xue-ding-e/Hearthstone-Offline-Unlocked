using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.EffectSystem;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using static HK;

/// <summary>The Dalaran Heist: the Hero Powers and cards of bosses 01-25.</summary>
internal static class HeistBossTestsA
{
    [CardTest("DALA_BOSS_01p", "DALA_BOSS_01px")]
    private static void ChompDamagesAMinionWithLifesteal()
    {
        foreach ((string id, int dmg) in new[] { ("DALA_BOSS_01p", 1), ("DALA_BOSS_01px", 2) })
        {
            Game game = H.NewGame();
            Minion yeti = H.Summon(game.Player2, Yeti);
            Hurt(game.Player1.Hero, 10);
            var power = Power(game, game.Player1, id);
            H.Check(H.CanPlay(game, power, yeti) && !H.CanPlay(game, power, game.Player2.Hero), id + ": offers minions only");
            H.HeroPower(game, yeti);
            H.Eq(dmg, yeti.Damage, id + ": damage to the minion");
            H.Eq(20 + dmg, game.Player1.Hero.Health, id + ": Lifesteal heals the hero");
        }
    }

    [CardTest("DALA_BOSS_02p", "DALA_BOSS_02px")]
    private static void TheFeastHealsAfterASpell()
    {
        foreach ((string id, int heal) in new[] { ("DALA_BOSS_02p", 3), ("DALA_BOSS_02px", 5) })
        {
            Game game = H.NewGame();
            Power(game, game.Player1, id);
            Hurt(game.Player1.Hero, 10);
            H.Play(game, Moonfire, game.Player2.Hero);
            H.Eq(20 + heal, game.Player1.Hero.Health, id + ": healed after the spell");
            H.Summon(game.Player1, Wisp);
            H.Eq(20 + heal, game.Player1.Hero.Health, id + ": a minion is no spell");
        }
    }

    [CardTest("DALA_BOSS_03p", "DALA_BOSS_03px")]
    private static void PrestidigitationAddsAMagicalFeat()
    {
        string[] feats = { "DALA_BOSS_03t", "DALA_BOSS_03t2", "DALA_BOSS_03t3", "DALA_BOSS_03t4" };
        foreach (string id in new[] { "DALA_BOSS_03p", "DALA_BOSS_03px" })
        {
            Game game = H.NewGame();
            Use(game, id);
            H.Eq(1, game.Player1.HandZone.Count, id + ": one card");
            H.Check(feats.Contains(game.Player1.HandZone[0].Card.Id), id + ": a magical feat");
        }
    }

    [CardTest("DALA_BOSS_03t", "DALA_BOSS_03e")]
    private static void ReductomaraReducesSpellsInBothHandsAndDecks()
    {
        Game game = H.NewGame();
        IPlayable myBall = H.Give(game.Player1, Fireball);
        IPlayable myYeti = H.Give(game.Player1, Yeti);
        IPlayable theirBall = H.Give(game.Player2, Fireball);
        IPlayable deckBall = H.Top(game.Player2, Fireball);
        H.Play(game, "DALA_BOSS_03t");
        H.Eq(3, myBall.Cost, "my spell in hand");
        H.Eq(3, theirBall.Cost, "the opponent's spell in hand");
        H.Eq(3, deckBall.Cost, "a spell in a deck");
        H.Eq(4, myYeti.Cost, "a minion keeps its cost");
    }

    [CardTest("DALA_BOSS_03t2")]
    private static void BunnifitronusTransformsAMinionIntoACritter()
    {
        Game game = H.NewGame();
        H.Summon(game.Player2, Yeti);
        H.Play(game, "DALA_BOSS_03t2");
        H.Check(new[] { "EX1_tk28", "CS2_tk1", "hexfrog" }.Contains(game.Player2.BoardZone[0].Card.Id), "a critter");
    }

    [CardTest("DALA_BOSS_03t3")]
    private static void PrestoLegendaroGivesEachPlayerAGoldenLegendary()
    {
        Game game = H.NewGame();
        H.Play(game, "DALA_BOSS_03t3");
        foreach (Controller p in new[] { game.Player1, game.Player2 })
        {
            H.Eq(1, p.HandZone.Count, "one card each");
            IPlayable card = p.HandZone[0];
            H.Check(card is Minion && card.Card.Rarity == Rarity.LEGENDARY, "a Legendary minion");
            H.Eq(1, card[GameTag.PREMIUM], "Golden");
        }
    }

    [CardTest("DALA_BOSS_03t4")]
    private static void YoggersPoggersShufflesThreeScrollsIntoEachDeck()
    {
        Game game = H.NewGame();
        SetDeck(game.Player1);
        SetDeck(game.Player2);
        H.Play(game, "DALA_BOSS_03t4");
        H.Eq(3, InDeck(game.Player1, "LOOT_106t"), "three for me");
        H.Eq(3, InDeck(game.Player2, "LOOT_106t"), "three for the opponent");
    }

    [CardTest("DALA_BOSS_04p")]
    private static void OpenWormholeSummonsFromBothDecksAndTheyFight()
    {
        Game game = H.NewGame();
        SetDeck(game.Player1, Yeti);
        SetDeck(game.Player2, Raider);
        Use(game, "DALA_BOSS_04p");
        Minion mine = game.Player1.BoardZone.Single();
        H.Eq(Yeti, mine.Card.Id, "my minion from my deck");
        H.Eq(0, game.Player2.BoardZone.Count, "theirs from their deck died in the fight");
        H.Eq(2, mine.Damage, "they fought");
        H.Eq(0, game.Player2.DeckZone.Count, "it left the opponent's deck");
    }

    [CardTest("DALA_BOSS_05p")]
    private static void ManaEchoesCastsASpellCastThisGame()
    {
        Game game = H.NewGame();
        Minion a = H.Summon(game.Player2, Yeti);
        H.Play(game, Arcane);
        H.Eq(1, a.Damage, "Arcane Explosion");
        Use(game, "DALA_BOSS_05p");
        H.Eq(2, a.Damage, "cast again by the Hero Power");
    }

    [CardTest("DALA_BOSS_05p", Wrath)]
    private static void ManaEchoesResolvesBothPossibleWrathModesAcrossSeeds()
    {
        var branches = new System.Collections.Generic.HashSet<int>();
        for (int seed = 1; seed <= 20 && branches.Count < 2; seed++)
        {
            var game = H.NewGame(p1: CardClass.DRUID, history: false);
            var target = H.Summon(game.Player2, Yeti);
            H.Play(game, Wrath, target, chooseOne: 1);
            target.Damage = 0;
            int hand = game.Player1.HandZone.Count;

            game.SetRandomSeed(seed);
            Use(game, "DALA_BOSS_05p");

            H.Check(target.Damage is 1 or 3, "replayed Wrath resolves a damage branch on a legal target");
            H.Eq(hand + (target.Damage == 1 ? 1 : 0), game.Player1.HandZone.Count, "only the one-damage branch draws");
            branches.Add(target.Damage);
        }
        H.Eq(2, branches.Count, "both branches exercised");
    }

    [CardTest("DALA_BOSS_05p")]
    private static void ManaEchoesSamplesCompletedPlayerRepeatAndEffectCasts()
    {
        const string counterspell = "EX1_287", intellect = "CS2_023";
        string[] candidates = { counterspell, Arcane, Arcane, intellect };
        var seeds = Enumerable.Range(1, 100).GroupBy(seed => new Util.DeepCloneableRandom(seed).Next(candidates.Length))
            .Select(group => group.First()).ToArray();
        H.Eq(candidates.Length, seeds.Length, "exercise every cast index");

        foreach (int seed in seeds)
        {
            var game = H.NewGame();
            var owner = game.Player1;
            var opponent = game.Player2;
            H.EndTurn(game);
            H.Play(game, counterspell);
            H.EndTurn(game);
            var countered = H.Play(game, Fireball, opponent.Hero);
            H.Play(game, "BOT_411"); // Electra Stormsurge repeats the next spell.
            var repeated = H.Play(game, Arcane);
            var effect = Entity.FromCard(owner, H.Card(intellect));
            new EffectContext(game, owner.Id, owner.Hero.Id).CastSpell(effect.Id, HistoryCastKind.Effect);

            var casts = game.HistoryFacts.Query.Casts().ToArray();
            H.Check(casts.Any(cast => cast.EntityId == countered.Id && cast.Outcome == HistoryCastOutcome.Countered),
                "Fireball was countered");
            H.Check(casts.Any(cast => cast.EntityId == repeated.Id && cast.CasterKind == HistoryCastKind.Repeat
                && cast.Outcome == HistoryCastOutcome.Completed), "Electra's repeat completed");
            H.Check(casts.Any(cast => cast.EntityId == effect.Id && cast.CasterKind == HistoryCastKind.Effect
                && cast.Outcome == HistoryCastOutcome.Completed), "Arcane Intellect completed as an effect");

            int index = new Util.DeepCloneableRandom(seed).Next(candidates.Length);
            owner.UsedMana = 0;
            game.SetRandomSeed(seed);
            Use(game, "DALA_BOSS_05p");
            var echoed = game.HistoryFacts.Query.Casts().Skip(casts.Length)
                .Single(cast => cast.Outcome == HistoryCastOutcome.Completed);
            H.Eq(H.Card(candidates[index]).AssetId, echoed.DbfId, "one candidate per completed cast");
        }
    }

    [CardTest("DALA_BOSS_06p", "DALA_BOSS_06px")]
    private static void ArmorUpGivesArmor()
    {
        foreach ((string id, int armor) in new[] { ("DALA_BOSS_06p", 2), ("DALA_BOSS_06px", 4) })
        {
            Game game = H.NewGame();
            Use(game, id);
            H.Eq(armor, game.Player1.Hero.Armor, id);
        }
    }

    [CardTest("DALA_BOSS_06dk")]
    private static void ScourgelordDazzikEquipsShadowmourne()
    {
        Game game = H.NewGame();
        H.Play(game, "DALA_BOSS_06dk");
        H.Eq("DALA_BOSS_06dk", game.Player1.Hero.Card.Id, "the new hero");
        H.Check(game.Player1.Hero.Weapon != null && game.Player1.Hero.Weapon.Card.Id == "ICC_834w", "Shadowmourne");
        H.Eq(4, game.Player1.Hero.Weapon.AttackDamage, "4 Attack");
        H.Eq(3, game.Player1.Hero.Weapon.Durability, "3 Durability");
    }

    [CardTest("DALA_BOSS_07p", "DALA_BOSS_07p2", "DALA_BOSS_07e")]
    private static void BelnaaraTakesFlightAfterFifteenDamageAndLandsTwoTurnsLater()
    {
        foreach (bool history in new[] { true, false })
        {
            Game game = H.NewGame(history: history);
            Power(game, game.Player2, "DALA_BOSS_07p");
            H.Play(game, Fireball, game.Player2.Hero);
            H.Eq("DALA_BOSS_07p", game.Player2.Hero.HeroPower.Card.Id, "6 of 15: still on the ground");
            H.Play(game, Fireball, game.Player2.Hero);
            game.Player1.UsedMana = 0;
            H.Play(game, Fireball, game.Player2.Hero);
            H.Eq("DALA_BOSS_07p2", game.Player2.Hero.HeroPower.Card.Id, "15 damage: flying");
            H.Check(Has(game.Player2.Hero, "DALA_BOSS_07e") && game.Player2.Hero.IsImmune, "Immune while flying");
            int before = game.Player2.Hero.Health;
            H.Play(game, "CS2_062"); // Hellfire: 3 damage to ALL characters
            H.Eq(before, game.Player2.Hero.Health, "no damage while flying");
            H.Eq(27, game.Player1.Hero.Health, "the other hero is hit");
            H.EndTurn(game); // her turn 1
            H.EndTurn(game);
            H.Eq("DALA_BOSS_07p2", game.Player2.Hero.HeroPower.Card.Id, "one turn left");
            H.EndTurn(game); // her turn 2: lands
            H.Eq("DALA_BOSS_07p", game.Player2.Hero.HeroPower.Card.Id, "landed");
            H.Check(!Has(game.Player2.Hero, "DALA_BOSS_07e") && !game.Player2.Hero.IsImmune
                && game.Player2.Hero[GameTag.CANT_ATTACK] == 0 && game.Player2.Hero[GameTag.HERO_FLYING] == 0,
                "landing removes all flight effects");
        }
    }

    [CardTest("DALA_BOSS_08p", "DALA_BOSS_08px")]
    private static void AppleTossRepeatsWhileItKills()
    {
        Game game = H.NewGame();
        Minion w1 = H.Summon(game.Player2, Wisp);
        Minion w2 = H.Summon(game.Player2, Raider);
        Minion yeti = H.Summon(game.Player2, Yeti);
        Minion cart = H.Summon(game.Player2, "DALA_833t");
        Use(game, "DALA_BOSS_08p");
        H.Check(w1.IsDead && w2.IsDead, "both 1-Health minions die, one after the other");
        H.Eq(1, yeti.Damage, "then the lowest Health enemy left survives the hit");
        H.Check(cart.Zone == game.Player2.BoardZone && cart.Damage == 0, "Apple Toss skips the cart");

        game = H.NewGame();
        yeti = H.Summon(game.Player2, Yeti);
        Use(game, "DALA_BOSS_08px");
        H.Eq(2, yeti.Damage, "Heroic: 2 damage");
    }

    [CardTest("DALA_BOSS_09p", "DALA_BOSS_09px")]
    private static void RepeatHistorySummonsAFriendlyMinionThatDied()
    {
        Game game = H.NewGame();
        H.Kill(game, H.Summon(game.Player1, Raptor));
        Use(game, "DALA_BOSS_09p");
        H.Eq(1, OnBoard(game.Player1, Raptor), "died this turn: back");

        game = H.NewGame();
        H.Kill(game, H.Summon(game.Player1, Raptor));
        Round(game);
        Use(game, "DALA_BOSS_09p");
        H.Eq(0, game.Player1.BoardZone.Count, "Normal: only this turn");
        Use(game, "DALA_BOSS_09px");
        H.Eq(1, OnBoard(game.Player1, Raptor), "Heroic: this game");
    }

    [CardTest("DALA_BOSS_09p", "DALA_BOSS_09px")]
    private static void RepeatHistoryUsesTheCapturedSoldierDefinitionAndTier()
    {
        const string soldierId = "CATA_565t";
        foreach (string power in new[] { "DALA_BOSS_09p", "DALA_BOSS_09px" })
        {
            var game = H.NewGame(history: false);
            var owner = game.Player1;
            owner[HeraldRules.Progress] = 4;
            var dead = H.Summon(owner, soldierId);
            H.Eq(4, HeraldRules.SoldierFactor(dead), "fixture summons a fully upgraded Soldier");
            H.Kill(game, dead);
            dead.Card = H.Card(Wisp); // The physical entity's current definition differs from its death fact.
            owner[HeraldRules.Progress] = 0;
            if (power == "DALA_BOSS_09px") Round(game);

            Use(game, power);

            var revived = owner.BoardZone.Single();
            H.Eq(soldierId, revived.Card.Id, "summoned the definition at death");
            H.Eq(4, HeraldRules.SoldierFactor(revived), "restored the captured Herald tier");
            H.Eq(dead.Id, revived[GameTag.CREATOR], "death actor remains the creator");
        }
    }

    [CardTest("DALA_BOSS_10p", "DALA_BOSS_10px")]
    private static void StreetSmartsDrawsWhenACoinIsPlayed()
    {
        Game game = H.NewGame();
        Power(game, game.Player1, "DALA_BOSS_10p");
        H.Play(game, Coin);
        H.Eq(1, game.Player1.HandZone.Count, "my Coin: draw");
        H.EndTurn(game);
        H.Play(game, Coin);
        H.Eq(1, game.Player1.HandZone.Count, "Normal: not the opponent's Coin");

        game = H.NewGame();
        Power(game, game.Player1, "DALA_BOSS_10px");
        H.EndTurn(game);
        int theirs = game.Player2.HandZone.Count;
        H.Play(game, Coin);
        H.Eq(1, game.Player1.HandZone.Count, "Heroic: either player's Coin");
        H.Eq(theirs, game.Player2.HandZone.Count, "the boss draws, not the Coin's player");
    }

    [CardTest("DALA_BOSS_11p", "DALA_BOSS_11px", "DALA_BOSS_11e", "DALA_BOSS_11ex")]
    private static void BackstabberBuffsSummonedStealthMinions()
    {
        foreach ((string id, int atk) in new[] { ("DALA_BOSS_11p", 1), ("DALA_BOSS_11px", 2) })
        {
            Game game = H.NewGame();
            Power(game, game.Player1, id);
            var worgen = (Minion)H.Play(game, Worgen);
            H.Eq(2 + atk, worgen.AttackDamage, id + ": a Stealth minion");
            var wisp = (Minion)H.Play(game, Wisp);
            H.Eq(1, wisp.AttackDamage, id + ": not one without Stealth");
        }
    }

    [CardTest("DALA_BOSS_12p", "DALA_BOSS_12px")]
    private static void ForbiddenLoveDestroysOneMinionOnEachSide()
    {
        foreach (string id in new[] { "DALA_BOSS_12p", "DALA_BOSS_12px" })
        {
            Game game = H.NewGame();
            H.Summon(game.Player1, Yeti); H.Summon(game.Player1, Yeti);
            H.Summon(game.Player2, Yeti); H.Summon(game.Player2, Yeti);
            Use(game, id);
            H.Eq(1, game.Player1.BoardZone.Count, id + ": one of mine");
            H.Eq(1, game.Player2.BoardZone.Count, id + ": one of theirs");
        }
    }

    [CardTest("DALA_BOSS_13p")]
    private static void SliceAndDiceHitsThreeMinionsForOneToThree()
    {
        Game game = H.NewGame();
        var all = new[] { H.Summon(game.Player1, Yeti), H.Summon(game.Player2, Yeti), H.Summon(game.Player2, Yeti) };
        var cart = H.Summon(game.Player1, "DALA_833t");
        Use(game, "DALA_BOSS_13p");
        H.Eq(3, all.Count(m => m.Damage > 0), "three different minions");
        H.Check(all.All(m => m.Damage <= 3), "1-3 each");
        H.Check(cart.Zone == game.Player1.BoardZone && cart.Damage == 0, "Slice and Dice skips the cart");
    }

    [CardTest("DALA_BOSS_14p", "DALA_BOSS_14px", "DALA_BOSS_14t")]
    private static void OrderUpSummonsKindWaitressesWhoMisdirectAttacks()
    {
        Game game = H.NewGame();
        Use(game, "DALA_BOSS_14p");
        H.Eq(1, OnBoard(game.Player1, "DALA_BOSS_14t"), "one Waitress");
        game = H.NewGame();
        Use(game, "DALA_BOSS_14px");
        H.Eq(2, OnBoard(game.Player1, "DALA_BOSS_14t"), "Heroic: two");

        // Enemies attacking her: half of the time someone else on her side is hit (seeded: count both outcomes).
        int redirected = 0, hit = 0;
        for (int seed = 1; seed <= 24; seed++)
        {
            game = H.NewGame(seed: seed);
            H.Summon(game.Player2, "DALA_BOSS_14t");
            Minion waitress = game.Player2.BoardZone[0];
            H.EndTurn(game); H.EndTurn(game);
            Minion attacker = H.Summon(game.Player1, Raider);
            H.Attack(game, attacker, waitress);
            if (waitress.Damage > 0) hit++; else redirected++;
        }
        H.Check(redirected > 0 && hit > 0, "both outcomes happen: " + redirected + " / " + hit);
    }

    [CardTest("DALA_BOSS_15p")]
    private static void BlessingOfEluneDoublesAllHealing()
    {
        Game game = H.NewGame();
        Power(game, game.Player2, "DALA_BOSS_15p");
        Hurt(game.Player1.Hero, 10);
        H.Play(game, "CS2_007", game.Player1.Hero); // Healing Touch: 8
        H.Eq(30, game.Player1.Hero.Health, "both players' healing is doubled (16, capped at 30)");
        Minion yeti = H.Summon(game.Player1, Yeti);
        Hurt(yeti, 4);
        H.Play(game, "EX1_621"); // Circle of Healing: 4 → 8
        H.Eq(0, yeti.Damage, "restored to full");
        Hurt(game.Player1.Hero, 10);
        H.Play(game, "AT_055", game.Player1.Hero); // Flash Heal: 5
        H.Eq(30, game.Player1.Hero.Health, "5 doubled to 10");
    }

    [CardTest("DALA_BOSS_16p", "DALA_BOSS_16px", "DALA_BOSS_16e")]
    private static void EquivalentExchangeSwapsACardInEachHand()
    {
        foreach (string id in new[] { "DALA_BOSS_16p", "DALA_BOSS_16px" })
        {
            Game game = H.NewGame();
            var mine = Enumerable.Range(0, 10).Select(_ => H.Give(game.Player1, Wrath)).ToArray();
            var theirs = Enumerable.Range(0, 10).Select(_ => H.Give(game.Player2, Yeti)).ToArray();
            foreach (var card in mine)
            {
                Generic.AddEnchantmentBlock(game, H.Card("DALA_914e"), game.Player1.Hero, card);
                TemporaryRules.Make(card);
            }
            foreach (var card in theirs) card.Cost = 1;
            int sentCost = mine[0].Cost;
            foreach (var player in new[] { game.Player1, game.Player2 })
                player.PendingQuestRewards.Enqueue((Raptor, player.Hero.Id));

            Use(game, id);

            H.Eq(10, game.Player1.HandZone.Count, id + ": caster keeps a full hand");
            H.Eq(10, game.Player2.HandZone.Count, id + ": opponent keeps a full hand");
            var received = game.Player1.HandZone.Intersect(theirs).Single();
            var sent = game.Player2.HandZone.Intersect(mine).Single();
            H.Eq(game.Player1, received.Controller, id + ": caster controls the received card");
            H.Eq(game.Player2, sent.Controller, id + ": opponent controls the received card");
            H.Eq(1, received.Cost, "received card retains its effective cost");
            H.Eq(sentCost, sent.Cost, "sent card retains its effective cost");
            H.Check(TemporaryRules.IsTemporary(sent) && Has(sent, "GBL_999e"), "the sent card keeps Temporary");
            H.Check(Has(received, "DALA_BOSS_16e") && Has(sent, "DALA_BOSS_16e"), "both physical cards are marked");
            H.Eq(game.Player2, sent.AppliedEnchantments.Single(e => e.Card.Id == "DALA_914e").Controller,
                "existing enchantment follows the transferred card");
            H.Check(sent.ChooseOnePlayables.Length == 2 && sent.ChooseOnePlayables.All(option =>
                option.Controller == game.Player2 && option.Zone == game.Player2.SetasideZone),
                "Choose One options move with their parent");
            var transfers = game.HistoryFacts.Query.Transfers().ToArray();
            H.Eq(2, transfers.Length, "one transfer fact per swapped card");
            foreach (var card in new[] { sent, received })
            {
                var transfer = transfers.Single(f => f.EntityId == card.Id);
                H.Check(transfer.FromControllerId == card.Controller.Opponent.Id && transfer.ControllerId == card.Controller.Id
                    && transfer.FromZone == Zone.HAND, "transfer fact records both owners and the original hand");
            }
            foreach (var player in new[] { game.Player1, game.Player2 })
                H.Eq(1, player.PendingQuestRewards.Count, "queued reward waits for a real hand vacancy");
        }
    }

    [CardTest("DALA_BOSS_17p")]
    private static void TwinPathsCombinesChooseOne()
    {
        Game game = H.NewGame(p1: CardClass.DRUID);
        Power(game, game.Player1, "DALA_BOSS_17p");
        Minion yeti = H.Summon(game.Player2, Yeti);
        H.Top(game.Player1, Wisp);
        H.Play(game, Wrath, yeti, chooseOne: 1);
        H.Eq(4, yeti.Damage, "3 and 1 damage");
        H.Eq(1, game.Player1.HandZone.Count, "and the draw");
    }

    [CardTest("DALA_BOSS_18p", "DALA_BOSS_18px")]
    private static void TotemicSummonsSummonsAnyTotem()
    {
        foreach (string id in new[] { "DALA_BOSS_18p", "DALA_BOSS_18px" })
        {
            Game game = H.NewGame();
            Use(game, id);
            H.Check(game.Player1.BoardZone.Single().Card.IsRace(Race.TOTEM), id + ": a Totem");
        }
    }

    [CardTest("DALA_BOSS_19p", "DALA_BOSS_19px")]
    private static void LilEviscerateDealsOneOrTwoWithCombo()
    {
        foreach (string id in new[] { "DALA_BOSS_19p", "DALA_BOSS_19px" })
        {
            Game game = H.NewGame(p1: CardClass.ROGUE);
            Use(game, id, game.Player2.Hero);
            H.Eq(29, game.Player2.Hero.Health, id + ": 1 damage");
            game = H.NewGame(p1: CardClass.ROGUE);
            H.Play(game, Wisp);
            Use(game, id, game.Player2.Hero);
            H.Eq(28, game.Player2.Hero.Health, id + ": Combo: 2");
        }
    }

    [CardTest("DALA_BOSS_20p", "DALA_BOSS_20px")]
    private static void StormswellRepeatsOnlyOverloadSpells()
    {
        foreach (var (id, casts) in new[] { ("DALA_BOSS_20p", 2), ("DALA_BOSS_20px", 3) })
        {
            Game game = H.NewGame(p1: CardClass.SHAMAN);
            Power(game, game.Player1, id);
            H.Play(game, Bolt, game.Player2.Hero);
            H.Eq(30 - 3 * casts, game.Player2.Hero.Health, id + ": Lightning Bolt repeats");
            H.Play(game, Moonfire, game.Player2.Hero);
            H.Eq(29 - 3 * casts, game.Player2.Hero.Health, id + ": a spell without Overload once");
        }
    }

    [CardTest("DALA_BOSS_21p")]
    private static void PredictionPutsASecretIntoTheBattlefield()
    {
        Game game = H.NewGame();
        Use(game, "DALA_BOSS_21p");
        H.Eq(1, game.Player1.SecretZone.Count, "a Secret");
        H.Check(game.Player1.SecretZone[0].Card.IsSecret, "a real Secret");
        H.Eq(0, game.Player1.HandZone.Count, "not in hand");
    }

    [CardTest("DALA_BOSS_22p", "DALA_BOSS_22px")]
    private static void ShhhSilences()
    {
        Game game = H.NewGame();
        Minion mine = H.Summon(game.Player1, "EX1_008");
        Minion theirs = H.Summon(game.Player2, "CS2_121"); // Frostwolf Grunt, Taunt
        Use(game, "DALA_BOSS_22p");
        H.Check(mine.IsSilenced && theirs.IsSilenced && !theirs.HasTaunt, "Silence ALL minions");

        game = H.NewGame();
        Power(game, game.Player2, "DALA_BOSS_22px");
        var grunt = (Minion)H.Play(game, "CS2_121");
        H.Check(grunt.IsSilenced && !grunt.HasTaunt, "Heroic: each summoned minion is Silenced");
    }

    [CardTest("DALA_BOSS_23p", "DALA_BOSS_23px")]
    private static void SharkbiteDestroysADamagedMinion()
    {
        Game game = H.NewGame();
        Minion hurt = H.Summon(game.Player2, Yeti);
        Minion fine = H.Summon(game.Player2, Yeti);
        Hurt(hurt, 1);
        Use(game, "DALA_BOSS_23p");
        H.Check(hurt.IsDead && !fine.IsDead, "only the damaged one");

        game = H.NewGame();
        Minion mine = H.Summon(game.Player1, Yeti);
        Hurt(mine, 1);
        Use(game, "DALA_BOSS_23px");
        H.Check(!mine.IsDead, "Heroic: an enemy minion only");
        Minion theirs = H.Summon(game.Player2, Yeti);
        Hurt(theirs, 1);
        Power(game, game.Player1, "DALA_BOSS_23px");
        H.HeroPower(game);
        H.Check(theirs.IsDead, "a damaged enemy minion");
    }

    [CardTest("DALA_BOSS_24p", "DALA_BOSS_24px", "DALA_BOSS_24e")]
    private static void ArhasCallDoublesTheNextBattlecry()
    {
        foreach (string id in new[] { "DALA_BOSS_24p", "DALA_BOSS_24px" })
        {
            Game game = H.NewGame();
            Use(game, id);
            H.Play(game, Archer, game.Player2.Hero);
            H.Eq(28, game.Player2.Hero.Health, id + ": the Battlecry twice");
            H.Play(game, Archer, game.Player2.Hero);
            H.Eq(27, game.Player2.Hero.Health, id + ": only the next one");
        }
    }

    [CardTest("DALA_BOSS_25p", "DALA_BOSS_25px", "DALA_BOSS_25e")]
    private static void AssemblySummonsAToyOfEachDrawnMinion()
    {
        Game game = H.NewGame();
        Power(game, game.Player2, "DALA_BOSS_25p");
        H.Top(game.Player2, Yeti);
        H.EndTurn(game);
        Minion toy = game.Player2.BoardZone.Single();
        H.Eq(Yeti, toy.Card.Id, "a copy of the drawn minion");
        H.Check(toy.AttackDamage == 1 && toy.Health == 1 && Has(toy, "DALA_BOSS_25e"), "1/1");
        H.Top(game.Player1, Raptor);
        H.EndTurn(game);
        H.Eq(1, OnBoard(game.Player1, Raptor), "Normal: the opponent's draw too");

        game = H.NewGame();
        Power(game, game.Player2, "DALA_BOSS_25px");
        H.Top(game.Player1, Raptor);
        H.Top(game.Player2, Yeti);
        H.EndTurn(game);
        H.Eq(1, OnBoard(game.Player2, Yeti), "Heroic: my draw");
        H.EndTurn(game);
        H.Eq(0, game.Player1.BoardZone.Count, "not the opponent's");
    }

    [CardTest("DALA_BOSS_25t", "DALA_BOSS_25e")]
    private static void HoardOfToysSummonsFiveOneOneCopies()
    {
        Game game = H.NewGame();
        H.Play(game, "DALA_BOSS_25t");
        H.Eq(5, game.Player1.BoardZone.Count, "five");
        H.Check(game.Player1.BoardZone.All(m => m.AttackDamage == 1 && m.Health == 1), "1/1 each");
    }
}
