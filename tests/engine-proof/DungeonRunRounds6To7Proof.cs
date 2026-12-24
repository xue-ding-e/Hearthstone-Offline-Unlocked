using System.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static Core2026Proof;

// Dungeon Run round 6-7 bosses (data/runs/loot-v1.json) and the cards their decks need.
internal static class DungeonRunRounds6To7Proof
{
    private static void Check(bool value, string message) => Core2026Proof.Check(value, "dungeon run rounds 6-7: " + message);

    private static PlayerTask Power(Controller player) =>
        player.Options().FirstOrDefault(t => t.PlayerTaskType == PlayerTaskType.HERO_POWER);

    private static Game BossTurn(string boss, int seed = 11)
    {
        Game game = DungeonRunRound1Proof.Fight(boss, seed);
        End(game);
        game.Player2.BaseMana = 10; game.Player2.UsedMana = 0;
        return game;
    }

    private static void LavaChamberVolcano()
    {
        foreach (bool fullBurst in new[] { false, true })
        {
            Game game = BossTurn("LOOTA_BOSS_47h");
            var boss = game.Player2;
            var cryomancer = Summon(game.Player1, "CFM_671");
            var friendly = fullBurst ? Summon(boss, "CS2_182") : null;
            if (friendly != null) friendly.BaseHealth = 10;

            var volcano = Play(game, boss, "UNG_025");

            Check(game.Player1.Hero.Damage == 0 && boss.Hero.Damage == 0,
                $"Volcano spares both heroes (player: {game.Player1.Hero.Damage}, boss: {boss.Hero.Damage})");
            Check(cryomancer.IsDead && cryomancer.Damage == 5, "Volcano stops hitting a minion when it dies");
            Check(!fullBurst || friendly.Damage == 10, "Volcano distributes the rest of its 15 hits to the boss's minion");
            Check(boss.OverloadOwed == 2, "Volcano still incurs Overload (2)");
            SplitMissileHistory.Flat(game, 0, volcano, fullBurst ? 15 : 5);
        }
        Console.WriteLine("PASS Lava-Filled Chamber Volcano: only minions receive damage and history hits");
    }

    private static void Use(Game game)
    {
        var task = Power(game.Player2);
        Check(task != null && game.Process(task), "hero power accepted: " + game.Player2.Hero.HeroPower.Card.Id);
    }

    private static Game Reload(Game game) => Game.LoadSnapshot(game.SaveSnapshot());

    private static Game Boss(string hero, string[] deck, string[] board = null)
    {
        var config = new SabberStoneCore.Config.GameConfig {
            StartPlayer = 1, Player1HeroClass = CardClass.MAGE, Player2HeroCard = Cards.FromId(hero), Player2HeroClass = Cards.FromId(hero).Class,
            Player1Deck = Enumerable.Repeat("CS2_182", 20).Select(Cards.FromId).ToList(),
            Player2Deck = deck.Select(Cards.FromId).ToList(),
            Shuffle = false, SkipMulligan = true, History = true, RandomSeed = 11, SkipCoin = true, Player2StartingBoard = board,
        };
        var game = new Game(config);
        game.StartGame();
        return game;
    }

    private static readonly string[] TadDeck = { "LOOTA_102", "UNG_852", "OG_024", "EX1_250", "UNG_919", "EX1_543", "UNG_085", "NEW1_029", "EX1_110", "EX1_298" };

    // Tad: no hand and no draws; Catch and Release pulls the deck minion costing his mana; undamaged, his 11th turn brings the
    // Sunken Chest, whose death gives the player Tad's Pole and ends the fight. Any damage to him (even before a reload)
    // means no Chest. He never plays a card.
    private static void Tad()
    {
        foreach (int damageOnTurn in new[] { 0, 4 })
        {
            Game tad = Boss("LOOTA_BOSS_22h", TadDeck);
            Check(tad.Player2.Hero.Health == 20 && tad.Player2.HandZone.Count == 0 && tad.Player2.DeckZone.Count == 10, "Tad: 20 Health, no hand");
            int fished = 0;
            for (int turn = 1; turn <= 10; turn++)
            {
                End(tad);
                if (turn == 5) tad = Reload(tad);
                Check(tad.Player2.HandZone.Count == 0 && tad.Player2.Hero.Damage == (damageOnTurn != 0 && turn > damageOnTurn ? 1 : 0),
                    "Tad: no draw on turn " + turn);
                Check(tad.Player2.BaseMana == turn, "Tad: " + turn + " mana");
                // The deck's costs follow the card data (37.0: Swamp King Dred costs 6, so turn 7 has nothing to fish).
                if (tad.Player2.DeckZone.Any(p => p is Minion && p.Cost == turn))
                {
                    Use(tad);
                    var caught = tad.Player2.BoardZone.Last();
                    Check(caught.Card.Cost == turn, "Catch and Release: the " + turn + "-cost minion (" + caught.Card.Id + ")");
                    fished++;
                }
                else Check(Power(tad.Player2) == null, "Catch and Release: nothing to fish on turn " + turn);
                foreach (var m in tad.Player2.BoardZone.ToList()) Kill(tad, m);
                End(tad);
                if (turn == damageOnTurn)
                {
                    tad.Player1.Hero.HeroPower.IsExhausted = false;
                    tad.Player1.BaseMana = 10; tad.Player1.UsedMana = 0;
                    var ping = tad.Player1.Options().First(t => t.PlayerTaskType == PlayerTaskType.HERO_POWER && t.Target == tad.Player2.Hero);
                    Check(tad.Process(ping), "the player pings Tad");
                }
            }
            End(tad);
            int costs = TadDeck.Select(id => Cards.FromId(id).Cost).Where(cost => cost >= 1 && cost <= 10).Distinct().Count();
            Check(fished == costs && tad.Player2.DeckZone.Count == TadDeck.Length - costs,
                "Tad: one minion fished per cost his mana reached (" + fished + " of " + costs + "), the rest stays in his deck");
            if (damageOnTurn != 0) { Check(Power(tad.Player2) == null, "a damaged Tad brings no Sunken Chest"); continue; }
            Use(tad);
            var chest = tad.Player2.BoardZone.Single();
            Check(chest.Card.Id == "LOOTA_103", "turn 11: the Sunken Chest");
            Check(Power(tad.Player2) == null, "only one Sunken Chest");
            End(tad);
            tad.Player1.BaseMana = 10; tad.Player1.UsedMana = 0;
            var breakChest = tad.Player1.Options().First(t => t.PlayerTaskType == PlayerTaskType.HERO_POWER && t.Target == chest);
            Check(tad.Process(breakChest), "the player breaks the Sunken Chest");
            Check(SabberStoneCore.Actions.RunDeckRules.Of(tad.Player1).SequenceEqual(new[] { "LOOTA_BOSS_22t" }),
                "Sunken Chest: Tad's Pole for the player's Dungeon Deck (" + string.Join(",", SabberStoneCore.Actions.RunDeckRules.Of(tad.Player1)) + ")");
            Check(tad.State == State.COMPLETE && tad.Player1.PlayState == PlayState.WON,
                "Sunken Chest: Tad loses (" + tad.State + ", " + tad.Player1.PlayState + ", Tad dead " + tad.Player2.Hero.IsDead + ")");
        }

        Game holds = Boss("LOOTA_BOSS_22h", TadDeck);
        End(holds);
        Add(holds.Player2, "CS2_120");
        holds.Player2.BaseMana = 10; holds.Player2.UsedMana = 0;
        Check(holds.Player2.Options().All(t => t.PlayerTaskType != PlayerTaskType.PLAY_CARD), "Tad plays no card even when given one");

        // "Will not draw anything": not from the player's cards either (Coldlight Oracle: each player draws two), and no fatigue.
        Game oracle = Boss("LOOTA_BOSS_22h", TadDeck);
        int tadDeck = oracle.Player2.DeckZone.Count;
        Play(oracle, oracle.Player1, "EX1_050");
        Check(oracle.Player2.HandZone.Count == 0 && oracle.Player2.DeckZone.Count == tadDeck && oracle.Player1.HandZone.Count >= 2,
            "Coldlight Oracle: the player draws, Tad draws nothing");

        Game crab = DungeonRunRound1Proof.Fight("LOOTA_BOSS_22h");
        End(crab);
        Summon(crab.Player2, "LOOTA_102");
        End(crab); End(crab);
        Check(crab.Player2.Hero.Damage == 5, "Starving Crab: 5 damage to its own hero at the start of its turn");

        Game pole = DungeonRunRound1Proof.Fight("LOOTA_BOSS_22h");
        Play(pole, pole.Player1, "LOOTA_BOSS_22t");
        int deck = pole.Player2.DeckZone.Count;
        End(pole);
        Check(pole.Player1.BoardZone.Count == 1 && pole.Player1.BoardZone[0].Card.Id == "CS2_120" && pole.Player2.DeckZone.Count == deck - 1,
            "Tad's Pole: a minion from the opponent's deck at the end of the turn");
    }

    // Treasure Vault: seven Treasure Coffers, no deck and no draws (so no fatigue); each Coffer gives the player an active
    // treasure; Doors Are Closing (5) ends the game, which the player wins.
    private static void Vault()
    {
        string[] coffers = Enumerable.Repeat("LOOTA_BOSS_52t", 7).ToArray();
        Game vault = Boss("LOOTA_BOSS_52h", new string[0], coffers);
        Check(vault.Player2.Hero.Health == 60 && vault.Player2.BoardZone.Count(m => m.Card.Id == "LOOTA_BOSS_52t") == 7
            && vault.Player2.HandZone.Count == 0, "Treasure Vault: 60 Health, seven Coffers, no hand");
        Kill(vault, vault.Player2.BoardZone[0]);
        Kill(vault, vault.Player2.BoardZone[0]);
        var added = SabberStoneCore.Actions.RunDeckRules.Of(vault.Player1);
        Check(added.Count == 2 && added.All(SabberStoneCore.CardSets.Client.Adventures.DungeonRunCards.ActiveTreasures.Contains),
            "Treasure Coffer: an active treasure for the player's Dungeon Deck each");
        for (int turn = 1; turn <= 5; turn++)
        {
            End(vault);
            if (turn == 3) vault = Reload(vault);
            Check(vault.Player2.Hero.Damage == 0 && vault.Player2.HandZone.Count == 0, "Treasure Vault: no draw, no fatigue on turn " + turn);
            Check((Power(vault.Player2) != null) == (turn == 5), "Doors Are Closing: " + (turn == 5 ? "usable at 5 mana" : "not yet"));
            if (turn < 5) End(vault);
        }
        Use(vault);
        Check(vault.State == State.COMPLETE && vault.Player1.PlayState == PlayState.WON, "Doors Are Closing: the player wins");
    }

    // George and Karl: Karl takes over when George falls (the game goes on), and the game ends when both have. Tag Team swaps
    // them while both stand, each keeping his own Damage (through snapshots too). Divinity: Divine Shield for every minion.
    private static void GeorgeAndKarl()
    {
        Game duo = DungeonRunRound1Proof.Fight("LOOTA_BOSS_15h");
        Check(duo.Player2.Hero.Health == 30, "George: 30 Health");
        Play(duo, duo.Player1, "EX1_279", duo.Player2.Hero);
        Play(duo, duo.Player1, "EX1_279", duo.Player2.Hero);
        Play(duo, duo.Player1, "EX1_279", duo.Player2.Hero);
        Check(duo.State == State.RUNNING && duo.Player2.Hero.Card.Id == "LOOTA_BOSS_32h" && duo.Player2.Hero.Damage == 0
            && duo.Player2.Hero.HeroPower.Card.Id == "AT_132_PALADIN", "George defeated: Karl takes over, unhurt, with The Silver Hand");
        Check(duo[GameTag.MISSION_EVENT] == 103, "George defeated: mission event 103 (Karl takes over)");
        duo = Reload(duo);
        End(duo);
        Add(duo.Player2, "LOOTA_BOSS_110");
        duo.Player2.BaseMana = 10; duo.Player2.UsedMana = 0;
        Check(duo.Player2.Options().All(t => t.PlayerTaskType != PlayerTaskType.PLAY_CARD || t.Source.Card.Id != "LOOTA_BOSS_110"),
            "Tag Team: no swap once George is down");
        End(duo);
        Play(duo, duo.Player1, "EX1_279", duo.Player2.Hero);
        Play(duo, duo.Player1, "EX1_279", duo.Player2.Hero);
        Play(duo, duo.Player1, "EX1_279", duo.Player2.Hero);
        Check(duo.State == State.COMPLETE && duo.Player1.PlayState == PlayState.WON, "Karl defeated too: the player wins");

        Game tag = DungeonRunRound1Proof.Fight("LOOTA_BOSS_15h");
        Play(tag, tag.Player1, "CS2_029", tag.Player2.Hero);
        End(tag);
        var gauntlet = (Weapon)Play(tag, tag.Player2, "LOOT_044");
        tag.Player2.Hero.Armor = 4;
        int beforeSwap = tag.PowerHistory.Full.Count;
        Play(tag, tag.Player2, "LOOTA_BOSS_110");
        Check(tag.Player2.Hero.Weapon == gauntlet && gauntlet.AttackDamage == 0
            && tag.PowerHistory.Full.Skip(beforeSwap).OfType<SabberStoneCore.Kettle.PowerHistoryTagChange>()
                .Where(t => t.EntityId == gauntlet.Id && t.Tag == GameTag.ATK).Select(t => t.Value).SequenceEqual(new[] { 0 }),
            "Tag Team publishes the equipped Gauntlet's change from George's four Armor to Karl's zero");
        Check(tag.Player2.Hero.Card.Id == "LOOTA_BOSS_32h" && tag.Player2.Hero.Damage == 0, "Tag Team: Karl in, unhurt");
        Check(tag[GameTag.MISSION_EVENT] == 102, "Tag Team: mission event 102 (Karl tagged in: his line, the name banner)");
        var karlCreated = tag.PowerHistory.Full.OfType<SabberStoneCore.Kettle.PowerHistoryFullEntity>()
            .LastOrDefault(f => f.Entity.Id == tag.Player2.Hero.Id);
        Check(karlCreated != null && karlCreated.Entity.Tags.TryGetValue(GameTag.ZONE, out int karlZone) && karlZone == (int)Zone.PLAY,
            "Tag Team: the incoming hero is created in play (the client's hero swap spell needs its zone)");
        tag = Reload(tag);
        End(tag);
        Play(tag, tag.Player1, "CS2_029", tag.Player2.Hero);
        Play(tag, tag.Player1, "CS2_029", tag.Player2.Hero);
        End(tag);
        Play(tag, tag.Player2, "LOOTA_BOSS_110");
        Check(tag.Player2.Hero.Card.Id == "LOOTA_BOSS_15h" && tag.Player2.Hero.Damage == 6, "Tag Team: George back with his 6 Damage (" + tag.Player2.Hero.Card.Id + " " + tag.Player2.Hero.Damage + ")");
        Check(tag[GameTag.MISSION_EVENT] == 101, "Tag Team: mission event 101 (George tagged in)");
        int georgeId = tag.Player2.Hero.Id;
        var georgeHistory = tag.PowerHistory.Full.SkipWhile(e => !(e is SabberStoneCore.Kettle.PowerHistoryFullEntity f && f.Entity.Id == georgeId)).ToList();
        Check(georgeHistory.Count != 0 && ((SabberStoneCore.Kettle.PowerHistoryFullEntity)georgeHistory[0]).Entity.Tags.TryGetValue(GameTag.DAMAGE, out int kept) && kept == 6
            && !georgeHistory.OfType<SabberStoneCore.Kettle.PowerHistoryTagChange>().Any(t => t.EntityId == georgeId && t.Tag == GameTag.DAMAGE),
            "Tag Team: George comes back created with his 6 Damage, not hit for it");
        Play(tag, tag.Player2, "LOOTA_BOSS_110");
        Check(tag.Player2.Hero.Card.Id == "LOOTA_BOSS_32h" && tag.Player2.Hero.Damage == 12, "Tag Team: Karl back with his 12 Damage");

        Game divinity = BossTurn("LOOTA_BOSS_15h");
        var a = Summon(divinity.Player2, "CS2_120");
        var b = Summon(divinity.Player2, "CS2_182");
        Use(divinity);
        Check(a.HasDivineShield && b.HasDivineShield, "Divinity: Divine Shield for every friendly minion");
    }

    [GroupProof("dungeon-run-rounds6-7")]
    internal static void Run()
    {
        GeorgeAndKarl();
        Tad();
        Vault();
        foreach (var (hero, health) in new[] { ("LOOTA_BOSS_23h", 50), ("LOOTA_BOSS_53h", 50), ("LOOTA_BOSS_21h", 40), ("LOOTA_BOSS_36h", 20),
                     ("LOOTA_BOSS_43h", 40), ("LOOTA_BOSS_47h", 50), ("LOOTA_BOSS_24h", 50), ("LOOTA_BOSS_48h", 40), ("LOOTA_BOSS_38h", 50) })
            Check(DungeonRunRound1Proof.Fight(hero).Player2.Hero.Health == health, hero + ": " + health + " Health");

        // Bristlesnarl, Hunter's Call: every card in the boss's hand costs (1) less.
        Game bristle = BossTurn("LOOTA_BOSS_23h");
        var costs = bristle.Player2.HandZone.Select(p => p.Cost).ToArray();
        Use(bristle);
        Check(bristle.Player2.HandZone.Select(p => p.Cost).SequenceEqual(costs.Select(c => System.Math.Max(0, c - 1))),
            "Hunter's Call: the hand costs (1) less");

        // Chronomancer Inara, Stolen Time: 3 Mana Crystals gone, and the boss takes the next turn too (one more crystal).
        foreach (Game inara in new[] { BossTurn("LOOTA_BOSS_53h"), Reload(BossTurn("LOOTA_BOSS_53h")) })
        {
            Use(inara);
            Check(inara.Player2.BaseMana == 7 && inara.Player2.RemainingMana == 0, "Stolen Time: 3 crystals destroyed");
            End(inara);
            Check(inara.CurrentPlayer == inara.Player2 && inara.Player2.BaseMana == 8, "Stolen Time: an extra turn");
            End(inara);
            Check(inara.CurrentPlayer == inara.Player1, "after the extra turn the player's turn");
        }

        Game discounted = BossTurn("LOOTA_BOSS_53h");
        discounted.Player2.Hero.HeroPower.Cost = 2;
        Use(discounted);
        Check(discounted.Player2.BaseMana == 7 && discounted.Player2.UsedMana == 0 && discounted.Player2.RemainingMana == 7,
            "discounted Stolen Time loses two spent crystals and one unspent crystal");

        // Gnosh the Greatworm, Swallow Whole: the highest-Attack minion of either side dies; one of a tie at random;
        // swallowing a Poisonous minion kills Gnosh.
        Game gnosh = BossTurn("LOOTA_BOSS_21h");
        var yeti = Summon(gnosh.Player1, "CS2_182"); var raptor = Summon(gnosh.Player2, "CS2_120");
        Use(gnosh);
        Check(yeti.IsDead && !raptor.IsDead, "Swallow Whole: the 4-Attack Yeti");
        for (int seed = 0; seed < 4; seed++)
        {
            Game tie = BossTurn("LOOTA_BOSS_21h", seed);
            Summon(tie.Player1, "CS2_182"); Summon(tie.Player2, "CS2_182");
            Use(tie);
            Check(tie.Player1.BoardZone.Count + tie.Player2.BoardZone.Count == 1, "Swallow Whole: one of a tie");
        }
        Game cobra = BossTurn("LOOTA_BOSS_21h");
        Summon(cobra.Player1, "EX1_170");
        Use(cobra);
        Check(cobra.Player2.Hero.IsDead && cobra.Player1.PlayState == PlayState.WON, "Swallow Whole: a Poisonous minion kills Gnosh");
        Game empty = BossTurn("LOOTA_BOSS_21h");
        Check(Power(empty.Player2) == null, "Swallow Whole: not with no minion in play");

        // Ixlid, Sprouting Spore: a 1/1 Poisonous Deadly Spore that also destroys a hero it damages.
        foreach (Game ixlid in new[] { BossTurn("LOOTA_BOSS_36h"), Reload(BossTurn("LOOTA_BOSS_36h")) })
        {
            Use(ixlid);
            var spore = ixlid.Player2.BoardZone.Single();
            Check(spore.Card.Id == "LOOTA_105" && spore.Poisonous && spore.AttackDamage == 1, "Sprouting Spore: a Deadly Spore");
            var target = Summon(ixlid.Player1, "CS2_182");
            Attack(ixlid, spore, target);
            Check(target.IsDead, "Deadly Spore: Poisonous");
        }
        Game deadly = BossTurn("LOOTA_BOSS_36h");
        Use(deadly);
        Attack(deadly, deadly.Player2.BoardZone.Single(), deadly.Player1.Hero);
        Check(deadly.Player1.Hero.IsDead && deadly.Player1.PlayState == PlayState.LOST, "Deadly Spore: Poisonous to heroes");

        // Jeeru, Three Wee Wishes: each player draws 3.
        Game jeeru = BossTurn("LOOTA_BOSS_43h");
        int mine = jeeru.Player1.HandZone.Count, boss = jeeru.Player2.HandZone.Count;
        Use(jeeru);
        Check(jeeru.Player1.HandZone.Count == mine + 3 && jeeru.Player2.HandZone.Count == boss + 3, "Three Wee Wishes: 3 each");

        // Lava-Filled Chamber, The Floor is Lava: each minion played (either side) takes 2 damage; a summoned one does not.
        foreach (Game lava in new[] { DungeonRunRound1Proof.Fight("LOOTA_BOSS_47h"), Reload(DungeonRunRound1Proof.Fight("LOOTA_BOSS_47h")) })
        {
            var played = (Minion)Play(lava, lava.Player1, "CS2_182");
            var summoned = Summon(lava.Player1, "CS2_182");
            Check(played.Damage == 2 && summoned.Damage == 0, "The Floor is Lava: the player's played minion");
            End(lava);
            var own = (Minion)Play(lava, lava.Player2, "CS2_120");
            Check(own.Damage == 2, "The Floor is Lava: the boss's own minion");
            lava.Player2.UsedMana = 0;
            Check(Power(lava.Player2) == null, "The Floor is Lava is never used");
        }

        LavaChamberVolcano();

        // The Mothergloop, Gloop: minions in the boss's hand get +1/+1.
        Game gloop = BossTurn("LOOTA_BOSS_24h");
        var raptors = gloop.Player2.HandZone.OfType<Minion>().ToList();
        Check(raptors.Count > 0, "the Mothergloop holds minions");
        Use(gloop);
        Check(raptors.All(m => m.AttackDamage == 3 && m.Health == 4), "Gloop: +1/+1 in hand");

        // Trapped Room, Alarm: a revealed Secret of the boss's summons a 3/3 Sawblade.
        foreach (Game trap in new[] { BossTurn("LOOTA_BOSS_48h"), Reload(BossTurn("LOOTA_BOSS_48h")) })
        {
            Play(trap, trap.Player2, "EX1_287");
            End(trap);
            Play(trap, trap.Player1, "CS2_029", trap.Player2.Hero);
            Check(trap.Player2.Hero.Damage == 0 && trap.Player2.BoardZone.Count(m => m.Card.Id == "LOOTA_BOSS_48t"
                && m.AttackDamage == 3 && m.Health == 3) == 1, "Alarm: Counterspell revealed, a Sawblade");
        }

        // Voodoomaster Vex, Totem of Chaos: Battlecries and Deathrattles trigger twice, both players.
        foreach (Game vex in new[] { DungeonRunRound1Proof.Fight("LOOTA_BOSS_38h"), Reload(DungeonRunRound1Proof.Fight("LOOTA_BOSS_38h")) })
        {
            int hand = vex.Player1.HandZone.Count;
            Play(vex, vex.Player1, "EX1_015");
            Check(vex.Player1.HandZone.Count == hand + 2, "Totem of Chaos: Battlecry twice");
            var hoarder = Summon(vex.Player2, "EX1_096");
            hand = vex.Player2.HandZone.Count;
            Kill(vex, hoarder);
            Check(vex.Player2.HandZone.Count == hand + 2, "Totem of Chaos: Deathrattle twice");
        }

        DeckCards();
    }

    // The cards the round 6-7 decks need: legacy (Wild) cards left empty, Karazhan and League of Explorers adventure cards,
    // and the Kobolds boss minions.
    private static void DeckCards()
    {
        // King of Beasts: +1 Attack per other friendly Beast.
        Game king = DungeonRunRound1Proof.Fight("LOOTA_BOSS_23h");
        Summon(king.Player1, "CS2_120"); Summon(king.Player1, "CS2_120"); Summon(king.Player1, "CS2_182");
        var beasts = (Minion)Play(king, king.Player1, "GVG_046");
        Check(beasts.AttackDamage == 4 && beasts.HasTaunt, "King of Beasts: +2 Attack for two Beasts");

        // Gahz'rilla: each time it takes damage its Attack doubles.
        Game gahz = DungeonRunRound1Proof.Fight("LOOTA_BOSS_23h");
        var rilla = Summon(gahz.Player1, "GVG_049");
        Play(gahz, gahz.Player1, "CS2_008", rilla);
        Play(gahz, gahz.Player1, "CS2_008", rilla);
        Check(rilla.AttackDamage == 24 && rilla.Health == 7, "Gahz'rilla: 6 -> 12 -> 24 Attack, got " + rilla.AttackDamage + "/" + rilla.Health);

        // Fel Reaver: each card the opponent plays removes the top 3 of its owner's deck (to the graveyard).
        Game reaver = DungeonRunRound1Proof.Fight("LOOTA_BOSS_43h");
        Summon(reaver.Player2, "GVG_016");
        int deck = reaver.Player2.DeckZone.Count, grave = reaver.Player2.GraveyardZone.Count;
        Play(reaver, reaver.Player1, "CS2_182");
        Check(reaver.Player2.DeckZone.Count == deck - 3 && reaver.Player2.GraveyardZone.Count == grave + 3, "Fel Reaver: 3 removed");
        int mine = reaver.Player1.DeckZone.Count;
        End(reaver);
        deck = reaver.Player2.DeckZone.Count;
        Play(reaver, reaver.Player2, "CS2_120");
        Check(reaver.Player2.DeckZone.Count == deck && reaver.Player1.DeckZone.Count == mine, "Fel Reaver: its owner's plays remove nothing");

        // Anubisath Sentinel: its Deathrattle gives another friendly minion +3/+3.
        Game anubis = DungeonRunRound1Proof.Fight("LOOTA_BOSS_21h");
        var sentinel = Summon(anubis.Player1, "LOE_061"); var yeti = Summon(anubis.Player1, "CS2_182");
        Kill(anubis, sentinel);
        Check(yeti.AttackDamage == 7 && yeti.Health == 8, "Anubisath Sentinel: +3/+3");

        // Animated Armor: its owner's hero takes at most 1 damage at a time.
        Game armor = DungeonRunRound1Proof.Fight("LOOTA_BOSS_53h");
        Summon(armor.Player1, "LOE_119");
        End(armor);
        Play(armor, armor.Player2, "CS2_029", armor.Player1.Hero);
        Check(armor.Player1.Hero.Damage == 1, "Animated Armor: Fireball deals 1");
        armor.Player1.Hero.Armor = 5;
        Play(armor, armor.Player2, "CS2_029", armor.Player1.Hero);
        Check(armor.Player1.Hero.Armor == 4 && armor.Player1.Hero.Damage == 1, "Animated Armor also caps damage to Armor");
        foreach (bool armorFirst in new[] { false, true })
        {
            Game redirected = DungeonRunRound1Proof.Fight("LOOTA_BOSS_53h");
            if (armorFirst) Summon(redirected.Player1, "LOE_119");
            var bolf = Summon(redirected.Player1, "AT_124");
            if (!armorFirst) Summon(redirected.Player1, "LOE_119");
            Play(redirected, redirected.Player1, "CS2_029", redirected.Player1.Hero);
            Check(bolf.Damage == 6 && redirected.Player1.Hero.Damage == 0, "Animated Armor does not cap a hit redirected to Bolf");
        }

        // Archmage's Insight: spells cost (0) for the rest of the turn.
        Game insight = DungeonRunRound1Proof.Fight("LOOTA_BOSS_53h");
        var fireball = Add(insight.Player1, "CS2_029");
        Play(insight, insight.Player1, "KARA_00_05");
        Check(fireball.Cost == 0, "Archmage's Insight: Fireball costs (0)");
        End(insight);
        Check(fireball.Cost == 4, "Archmage's Insight: until the end of the turn");

        // Astral Portal: a random Legendary minion.
        Game portal = DungeonRunRound1Proof.Fight("LOOTA_BOSS_53h");
        Play(portal, portal.Player1, "KARA_00_07");
        Check(portal.Player1.BoardZone.Count == 1 && portal.Player1.BoardZone[0].Card.Rarity == Rarity.LEGENDARY, "Astral Portal: a Legendary");

        // Archmage's Apprentice: each spell its owner casts is shuffled into the deck again.
        Game apprentice = DungeonRunRound1Proof.Fight("LOOTA_BOSS_53h");
        Summon(apprentice.Player1, "KARA_00_08");
        deck = apprentice.Player1.DeckZone.Count;
        Play(apprentice, apprentice.Player1, "CS2_029", apprentice.Player2.Hero);
        Check(apprentice.Player1.DeckZone.Count == deck + 1 && apprentice.Player1.DeckZone.Any(p => p.Card.Id == "CS2_029"),
            "Archmage's Apprentice: a Fireball shuffled in");

        // Looming Presence (heroic): 3 cards, 6 Armor.
        Game looming = DungeonRunRound1Proof.Fight("LOOTA_BOSS_53h");
        int hand = looming.Player1.HandZone.Count;
        Play(looming, looming.Player1, "LOEA_01H");
        Check(looming.Player1.HandZone.Count == hand + 3 && looming.Player1.Hero.Armor == 6, "Looming Presence (heroic): 3 cards, 6 Armor");

        // Growing Ooze: +1/+1 at the start of its owner's turns only.
        Game growing = DungeonRunRound1Proof.Fight("LOOTA_BOSS_24h");
        var ooze = Summon(growing.Player2, "ICCA07_004");
        End(growing);
        Check(ooze.AttackDamage == 2 && ooze.Health == 2, "Growing Ooze: +1/+1 at its owner's turn");
        End(growing);
        Check(ooze.AttackDamage == 2, "Growing Ooze: not at the opponent's turn");

        // Reverberating Ooze: surviving damage summons a copy; dying does not.
        Game reverb = DungeonRunRound1Proof.Fight("LOOTA_BOSS_24h");
        var reverberating = Summon(reverb.Player1, "LOOTA_104");
        Play(reverb, reverb.Player1, "CS2_008", reverberating);
        Check(reverb.Player1.BoardZone.Count(m => m.Card.Id == "LOOTA_104") == 2, "Reverberating Ooze: a copy after surviving");
        Play(reverb, reverb.Player1, "CS2_029", reverberating);
        Check(reverb.Player1.BoardZone.Count(m => m.Card.Id == "LOOTA_104") == 1, "Reverberating Ooze: no copy when it dies");

        // Shroomsayer: surviving damage destroys all minions, itself included.
        Game shroom = DungeonRunRound1Proof.Fight("LOOTA_BOSS_48h");
        var sayer = Summon(shroom.Player2, "LOOTA_107"); Summon(shroom.Player1, "CS2_182"); Summon(shroom.Player2, "CS2_120");
        Play(shroom, shroom.Player1, "CS2_008", sayer);
        Check(shroom.Player1.BoardZone.Count == 0 && shroom.Player2.BoardZone.Count == 0, "Shroomsayer: all minions destroyed");
    }
}
