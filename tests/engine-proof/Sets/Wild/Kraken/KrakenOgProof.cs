using HsSim;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using SabberStoneCore.Tasks.SimpleTasks;
using static Core2026Proof;

internal static class KrakenOgProof
{
    private static readonly HashSet<string> Covered = new(StringComparer.Ordinal);

    public static void Run()
    {
        Covered.Clear();
        Case("OG_081", Shatter);
        Case("OG_087", ServantOfYoggSaron);
        Case("OG_090", CabalistsTome);
        Case("OG_121", Chogall);
        Case("OG_123", ShifterZerus);
        CopiedZerus();
        Case("OG_134", YoggSaronHopesEnd);
        ShudderwockReplaysYogg();
        Case("OG_188", KlaxxiAmberWeaver);
        Case("OG_209", HallazealTheAscended);
        Case("OG_273", StandAgainstDarkness);
        Case("OG_283", CthunsChosen);
        Case("OG_284", TwilightGeomancer);
        Case("OG_293", DarkArakkoa);
        Case("OG_302", UsherOfSouls);
        Case("OG_311", ALightInTheDarkness);
        Case("OG_321", CrazedWorshipper);
        Case("OG_330", UndercityHuckster);
        Case("OG_334", HoodedAcolyte);
        Case("OG_339", SkeramCultist);
        Core2026Proof.Check(Covered.Count == 18, $"expected 18 OG proofs, got {Covered.Count}");
        Console.WriteLine("PASS Kraken OG proofs (18 cards, 3 seeds, clone/snapshot)");
    }

    private static void Case(string id, Action<Game, Controller, string> scenario)
    {
        var card = Cards.FromId(id);
        Core2026Proof.Check(card != null && card.Implemented, id + " must exist and be implemented");
        Core2026Proof.Check(Cards.IsFormatLegal(card, FormatType.FT_WILD), id + " must be Wild-legal");
        for (int seed = 1; seed <= 3; seed++)
        {
            var game = CreateGame(seed);
            scenario(game, game.Player1, id);
            VerifyCloneAndSnapshot(game, id + " seed=" + seed);
        }
        Covered.Add(id);
    }

    private static Game CreateGame(int seed, CardClass p1Class = CardClass.MAGE, CardClass p2Class = CardClass.WARRIOR)
    {
        var deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList();
        var game = new Game(new GameConfig
        {
            RandomSeed = seed,
            StartPlayer = 1,
            Shuffle = false,
            SkipMulligan = true,
            Player1HeroClass = p1Class,
            Player2HeroClass = p2Class,
            History = true,
            Logging = false,
            Player1Deck = deck.ToList(),
            Player2Deck = deck.ToList(),
            FormatType = FormatType.FT_WILD,
            PoolFormat = GenerationFormat.Wild
        });
        game.StartGame();
        foreach (var owner in new[] { game.Player1, game.Player2 })
        {
            foreach (var opening in owner.HandZone.ToArray())
            {
                owner.HandZone.Remove(opening);
                owner.SetasideZone.Add(opening);
            }
            owner.BaseMana = 10;
        }
        return game;
    }

    private static void VerifyCloneAndSnapshot(Game game, string label)
    {
        var clone = game.CloneExact(history: true);
        var restored = Game.LoadSnapshotWithPools(game.SaveSnapshot(), game.OfflinePools);
        Core2026Proof.Check(Canonical.State(game) == Canonical.State(clone), label + " clone mismatch");
        Core2026Proof.Check(Canonical.State(game) == Canonical.State(restored), label + " snapshot mismatch");
    }

    private static void Resume(Game game, Action<Game> continuation, string label)
    {
        foreach (var next in new[]
        {
            game.CloneExact(history: true),
            Game.LoadSnapshotWithPools(game.SaveSnapshot(), game.OfflinePools)
        })
        {
            Core2026Proof.Check(Canonical.State(game) == Canonical.State(next), label + " before continuation");
            continuation(next);
        }
    }

    private static void PlayCard(Game g, Controller p, IPlayable card, ICharacter target = null)
    {
        Core2026Proof.Check(g.Process(PlayCardTask.Any(p, card, target)), "play " + card.Card.Id);
    }

    private static void ToTurn(Game g, Controller p)
    {
        while (g.CurrentPlayer != p) End(g);
    }

    private static void SetCthun(Game g, Controller p, int atk, int hp)
    {
        if (atk > 6)
        {
            var boost = atk - 6;
            new RitualTask(boost).Process(g, p, p.Hero, null);
        }
        if (hp != atk)
        {
            var proxy = (Minion)g.IdEntityDic[p.ProxyCthun];
            proxy.BaseHealth = hp;
        }
    }

    private static (int Atk, int Hp, bool Taunt) ProxyStats(Game g, Controller p)
    {
        if (!p.SeenCthun) return (6, 6, false);
        var proxy = (Minion)g.IdEntityDic[p.ProxyCthun];
        (proxy.OngoingEffect as SabberStoneCore.Enchants.OngoingEnchant)?.Update();
        return (proxy.AttackDamage, proxy.Health, proxy[GameTag.TAUNT] == 1);
    }

    private static void Shatter(Game g, Controller p, string id)
    {
        var card = Add(p, id);
        Core2026Proof.Check(card.Cost == 2, "Shatter costs 2");
        var unfrozen = Summon(p.Opponent, "CS2_182");
        var frozen = Summon(p.Opponent, "CS2_182");
        frozen.IsFrozen = true;
        var elusiveFrozen = Summon(p.Opponent, "CS2_182");
        elusiveFrozen.IsFrozen = true;
        elusiveFrozen[GameTag.CANT_BE_TARGETED_BY_SPELLS] = 1;
        p.Opponent.Hero.IsFrozen = true;

        var targets = p.Options().OfType<PlayCardTask>()
            .Where(t => t.Source == card && t.Target != null)
            .Select(t => t.Target.Id)
            .ToHashSet();
        Core2026Proof.Check(targets.Contains(frozen.Id), "Shatter targets a Frozen minion");
        Core2026Proof.Check(!targets.Contains(unfrozen.Id), "Shatter cannot target unfrozen minion");
        Core2026Proof.Check(!targets.Contains(p.Opponent.Hero.Id), "Shatter cannot target Frozen hero");
        Core2026Proof.Check(!targets.Contains(elusiveFrozen.Id), "Shatter respects Elusive");

        Core2026Proof.Check(g.Process(PlayCardTask.Any(p, card, frozen)), "cast Shatter");
        Core2026Proof.Check(frozen.Zone == p.Opponent.GraveyardZone && unfrozen.Zone == p.Opponent.BoardZone,
            "Shatter destroys only the targeted Frozen minion");
    }

    private static void ServantOfYoggSaron(Game g, Controller p, string id)
    {
        var servant = Add(p, id);
        Core2026Proof.Check(servant.Cost == 5 && servant.Card.ATK == 5 && servant.Card.Health == 4,
            "Servant of Yogg-Saron is 5m 5/4");
        var before = g.HistoryFacts.Query.Casts()
            .Count(f => f.ControllerId == p.Id && f.CasterKind == HistoryCastKind.Effect && f.Outcome == HistoryCastOutcome.Started);
        Play(g, p, id);
        var casts = g.HistoryFacts.Query.Casts()
            .Where(f => f.ControllerId == p.Id && f.CasterKind == HistoryCastKind.Effect && f.Outcome == HistoryCastOutcome.Started)
            .ToArray();
        Core2026Proof.Check(casts.Length == before + 1, "Servant of Yogg-Saron casts exactly one automatic spell");
        var cast = casts.Last();
        Core2026Proof.Check(cast.DefinitionKnown && cast.CardType == CardType.SPELL,
            "Servant casts a named spell");
        var castDef = Cards.FromAssetId(cast.DbfId);
        Core2026Proof.Check(castDef != null && castDef.Cost <= 5,
            $"Servant spell must cost 5 or less (got {castDef?.Id} cost {castDef?.Cost})");
    }

    private static void CabalistsTome(Game g, Controller p, string id)
    {
        var tome = Add(p, id);
        Core2026Proof.Check(tome.Cost == 4, $"Cabalist's Tome costs 4 (got {tome.Cost})");
        var pool = RandomCardTask.GetCardList(tome, CardType.SPELL, CardClass.MAGE);
        PlayCard(g, p, tome);
        Core2026Proof.Check(p.HandZone.Count == 3, "Cabalist's Tome adds 3 cards");
        Core2026Proof.Check(p.HandZone.All(c => c.Card.Type == CardType.SPELL &&
            (c.Card.Class == CardClass.MAGE || c.Card[GameTag.MULTIPLE_CLASSES] != 0) &&
            pool.Contains(c.Card)),
            "Cabalist's Tome adds Mage spells from match pool");

        // Crowded hand cap check (9 cards + Tome = 9 after playing Tome, room for 1 -> ends at 10)
        p.UsedMana = 0;
        while (p.HandZone.Count < 9) Add(p, "CS2_182");
        var second = Add(p, id);
        PlayCard(g, p, second);
        Core2026Proof.Check(p.HandZone.Count == 10, "Cabalist's Tome caps at 10 cards in hand");
    }

    private static void Chogall(Game g, Controller p, string id)
    {
        var chogall = Add(p, id);
        Core2026Proof.Check(chogall.Cost == 7 && chogall.Card.ATK == 7 && chogall.Card.Health == 7,
            "Cho'gall is 7m 7/7");
        PlayCard(g, p, chogall);

        // Next spell costs Health instead of Mana
        var spell1 = Add(p, "CS2_029"); // Fireball (4m)
        var spell2 = Add(p, "CS2_029"); // Second Fireball (4m)
        var quote1 = CostRules.Quote(p, spell1);
        Core2026Proof.Check(quote1.Kind == SabberStoneCore.Model.Costs.CostPaymentKind.Health && quote1.Amount == 4,
            "Cho'gall makes next spell cost Health");
        int manaBefore = p.RemainingMana;
        int hpBefore = p.Hero.Health;
        Core2026Proof.Check(g.Process(PlayCardTask.Any(p, spell1, p.Opponent.Hero)), "cast Fireball for Health");
        Core2026Proof.Check(p.RemainingMana == manaBefore && p.Hero.Health == hpBefore - 4,
            "first spell spent Health instead of Mana");

        // Second spell same turn costs Mana again
        var quote2 = CostRules.Quote(p, spell2);
        Core2026Proof.Check(quote2.Kind == SabberStoneCore.Model.Costs.CostPaymentKind.Mana,
            "second spell after Cho'gall costs Mana again");

        // Lethal guard: cannot play 4-cost spell with <= 4 Health
        var lethalGame = CreateGame(1);
        var lp = lethalGame.Player1;
        Play(lethalGame, lp, id);
        lp.Hero.Damage = lp.Hero.BaseHealth - 4; // 4 Health remaining
        var fire = Add(lp, "CS2_029");
        Core2026Proof.Check(!lp.Options().OfType<PlayCardTask>().Any(t => t.Source == fire),
            "cannot pay Health cost equal to remaining Health");

        // Expiry at end of turn if unused + opponent unaffected
        var expireGame = CreateGame(2);
        var ep = expireGame.Player1;
        Play(expireGame, ep, id);
        var holdSpell = Add(ep, "CS2_029");
        End(expireGame); // Opponent's turn
        var oppSpell = Add(ep.Opponent, "CS2_029");
        Core2026Proof.Check(CostRules.Quote(ep.Opponent, oppSpell).Kind == SabberStoneCore.Model.Costs.CostPaymentKind.Mana,
            "Cho'gall does not affect opponent spells");
        End(expireGame); // Back to owner
        Core2026Proof.Check(CostRules.Quote(ep, holdSpell).Kind == SabberStoneCore.Model.Costs.CostPaymentKind.Mana,
            "Cho'gall buff expires at end of turn");

        // Opponent spell cast during owner's turn must NOT consume Cho'gall's buff
        var guardGame = CreateGame(3);
        var gp = guardGame.Player1;
        Play(guardGame, gp, id);
        var gpSpell = Add(gp, "CS2_029");
        var enemySpell = (Spell)Entity.FromCard(gp.Opponent, Cards.FromId("CS2_023"));
        guardGame.TriggerManager.OnCastSpellTrigger(enemySpell);
        Core2026Proof.Check(CostRules.Quote(gp, gpSpell).Kind == SabberStoneCore.Model.Costs.CostPaymentKind.Health,
            "opposing cast spell during turn does not consume Cho'gall buff");

        // Zero-cost spell (The Coin) also consumes Cho'gall's buff
        var coin = Add(gp, "GAME_005");
        PlayCard(guardGame, gp, coin);
        Core2026Proof.Check(CostRules.Quote(gp, gpSpell).Kind == SabberStoneCore.Model.Costs.CostPaymentKind.Mana,
            "casting The Coin consumes Cho'gall buff");
    }

    private static void CopiedZerus()
    {
        var game = DragonsProof.NewGame(CardClass.MAGE);
        var owner = game.Player1;
        var original = Add(owner, "OG_123");
        End(game);
        End(game);
        var shifted = game.IdEntityDic[original.Id];
        foreach (var other in owner.HandZone.Where(c => c.Id != original.Id).ToArray())
            owner.SetasideZone.Add(owner.HandZone.Remove(other));
        End(game);
        var opponent = owner.Opponent;
        Play(game, opponent, "CS2_003"); // Mind Vision has exactly one possible copy.
        var copy = opponent.HandZone.Single(c => c.AppliedEnchantments?.Any(e => e.Card.Id == "OG_123e") == true);
        Core2026Proof.Check(copy.Card.Id == shifted.Card.Id, "Mind Vision copies the current Zerus form");
        int generation = copy[HandProgressRules.Residence];
        End(game);
        Core2026Proof.Check(copy[HandProgressRules.Residence] == generation, "copied Zerus waits for its owner's turn");
        End(game);
        Core2026Proof.Check(game.IdEntityDic[copy.Id][HandProgressRules.Residence] == generation + 1,
            "copied Zerus shifts once at the start of its owner's turn");

        // Playing the copied Zerus ends the shifting: no OG_123e and no SHIFTING tag afterwards.
        var op = copy.Controller;
        op.BaseMana = 10;
        op.UsedMana = 0;
        var playTask = op.Options().OfType<PlayCardTask>().FirstOrDefault(t => t.Source == copy);
        Core2026Proof.Check(playTask != null && game.Process(playTask), "play the copied Zerus");
        while (op.Choice != null) CoreCostProof.Answer(game, op.Choice.Choices[0]);
        var playedCopy = game.IdEntityDic[copy.Id];
        Core2026Proof.Check(playedCopy.AppliedEnchantments?.Any(e => e.Card.Id == "OG_123e") != true,
            "playing the copied Zerus removes OG_123e");
        Core2026Proof.Check(playedCopy[GameTag.SHIFTING] == 0, "played copy no longer carries SHIFTING");
    }

    private static void ShifterZerus(Game g, Controller p, string id)
    {
        var zerus = Add(p, id);
        int entityId = zerus.Id;
        Core2026Proof.Check(zerus.Cost == 1 && zerus.Card.ATK == 1 && zerus.Card.Health == 1,
            "Shifter Zerus is 1m 1/1");

        // Opponent's turn start must NOT transform Zerus
        End(g);
        var afterOppStart = g.IdEntityDic[entityId];
        Core2026Proof.Check(afterOppStart.Card.Id == id && afterOppStart[GameTag.SHIFTING_MINION] == 0,
            "Shifter Zerus does not shift on opponent's turn");

        // Owner's turn start #1: transforms into a random minion with OG_123e
        End(g);
        var form1 = g.IdEntityDic[entityId];
        string form1Id = form1.Card.Id;
        Core2026Proof.Check(form1.Zone == p.HandZone && form1.Card.Type == CardType.MINION,
            "Shifter Zerus shifts into a minion in hand");
        Core2026Proof.Check(form1.AppliedEnchantments?.Any(e => e.Card.Id == "OG_123e") == true &&
            form1[GameTag.SHIFTING_MINION] == 1,
            "shifted form keeps OG_123e and SHIFTING_MINION tag");

        // Clone & snapshot mid-shift: both must transform identically on turn start #2
        string form2Expected = null;
        Resume(g, copy =>
        {
            var cp = copy.Player1;
            End(copy); End(copy);
            var form2 = copy.IdEntityDic[entityId];
            Core2026Proof.Check(form2.Zone == cp.HandZone && form2.Card.Type == CardType.MINION,
                "resumed Zerus shifts again on turn 2");
            Core2026Proof.Check(form2.AppliedEnchantments?.Any(e => e.Card.Id == "OG_123e") == true &&
                form2[GameTag.SHIFTING_MINION] == 1,
                "resumed Zerus retains OG_123e on turn 2");
            if (form2Expected == null) form2Expected = form2.Card.Id;
            else Core2026Proof.Check(form2.Card.Id == form2Expected, "clone and snapshot shift identically");
        }, "Shifter Zerus turn 2 shift");

        // Advance original to turn 2 and play the shifted form -> removes OG_123e, stops shifting on board
        End(g); End(g);
        var liveForm2 = g.IdEntityDic[entityId];
        Core2026Proof.Check(liveForm2.Card.Id == form2Expected, "live Zerus matches resumed turn-2 shift");
        p.BaseMana = 10; p.UsedMana = 0;
        var playOpt = p.Options().OfType<PlayCardTask>().FirstOrDefault(t => t.Source?.Id == entityId);
        if (playOpt != null)
        {
            Core2026Proof.Check(g.Process(playOpt), "play shifted Zerus");
            while (p.Choice != null) CoreCostProof.Answer(g, p.Choice.Choices[0]);
            var played = g.IdEntityDic[entityId];
            if (played.Zone == p.BoardZone)
            {
                string playedId = played.Card.Id;
                Core2026Proof.Check(played.AppliedEnchantments?.Any(e => e.Card.Id == "OG_123e") != true,
                    "playing shifted Zerus removes OG_123e");
                End(g); End(g);
                Core2026Proof.Check(g.IdEntityDic[entityId].Card.Id == playedId,
                    "played Zerus does not shift on board");
            }
        }

        // Pulling shifted Zerus onto the board WITHOUT playing (e.g. Dirty Rat) must NOT shift on board
        var pullGame = CreateGame(1);
        var pp = pullGame.Player1;
        var pulled = Add(pp, id);
        int pulledId = pulled.Id;
        End(pullGame); End(pullGame);
        var shifted = pullGame.IdEntityDic[pulledId];
        string shiftedId = shifted.Card.Id;
        Core2026Proof.Check(shifted.Zone == pp.HandZone && shifted.AppliedEnchantments?.Any(e => e.Card.Id == "OG_123e") == true,
            "Zerus shifted before pull");
        pp.HandZone.Remove(shifted);
        Generic.SummonBlock.Invoke(pullGame, (Minion)shifted, pp.BoardZone.SlotCount, pp.Hero);
        pullGame.DeathProcessingAndAuraUpdate();
        End(pullGame); End(pullGame);
        Core2026Proof.Check(pullGame.IdEntityDic[pulledId].Card.Id == shiftedId,
            "shifted Zerus pulled into play without playing does not shift on board");

        // Unshifted Zerus played on turn 0 stays 1/1 and does not shift; Zerus in deck does not shift
        var baseGame = CreateGame(2);
        var bp = baseGame.Player1;
        var inDeck = Entity.FromCard(bp, Cards.FromId(id), zone: bp.DeckZone);
        bp.DeckZone.PutOnTop(Entity.FromCard(bp, Cards.FromId("CS2_182")));
        var unshifted = (Minion)Play(baseGame, bp, id);
        End(baseGame); End(baseGame);
        Core2026Proof.Check(inDeck.Card.Id == id && inDeck.Zone == bp.DeckZone,
            "Shifter Zerus does not shift while in deck");
        Core2026Proof.Check(unshifted.Card.Id == id && unshifted.AttackDamage == 1 && unshifted.Health == 1,
            "unshifted Shifter Zerus played onto board stays 1/1 and does not shift");

        // Drawn Zerus also shifts at next owner turn start
        bp.DeckZone.PutOnTop(inDeck);
        Generic.Draw(bp, inDeck);
        End(baseGame); End(baseGame);
        Core2026Proof.Check(baseGame.IdEntityDic[inDeck.Id].Zone == bp.HandZone &&
            baseGame.IdEntityDic[inDeck.Id].Card.Type == CardType.MINION &&
            baseGame.IdEntityDic[inDeck.Id].AppliedEnchantments?.Any(e => e.Card.Id == "OG_123e") == true,
            "drawn Shifter Zerus shifts in hand at owner turn start");
    }

    private static void YoggSaronHopesEnd(Game g, Controller p, string id)
    {
        // Cast 1 opponent spell (must NOT count) and 2 friendly spells
        End(g);
        Play(g, p.Opponent, "GAME_005");
        End(g);
        Play(g, p, "GAME_005");
        Play(g, p, "GAME_005");
        Core2026Proof.Check(p.NumSpellsPlayedThisGame == 2, "owner cast count tracks friendly spells only");

        var yogg = (Minion)Add(p, id);
        Core2026Proof.Check(yogg.Cost == 10 && yogg.Card.ATK == 7 && yogg.Card.Health == 5,
            "Yogg-Saron is 10m 7/5");
        PlayCard(g, p, yogg);
        var casts = g.HistoryFacts.Query.Casts()
            .Where(f => f.ControllerId == p.Id && f.CasterKind == HistoryCastKind.Effect && f.Outcome == HistoryCastOutcome.Started)
            .ToArray();
        Core2026Proof.Check(casts.Length <= 2 && casts.All(f => f.DefinitionKnown && f.CardType == CardType.SPELL),
            "Yogg casts at most one automatic spell per friendly spell cast");
        if (yogg.Zone == p.BoardZone && !yogg.IsSilenced && yogg.Card.Id == id)
            Core2026Proof.Check(casts.Length == 2, "surviving unsilenced Yogg casts all 2 spells");

        // Zero prior spells casts nothing
        var zeroGame = CreateGame(1);
        var zp = zeroGame.Player1;
        Play(zeroGame, zp, id);
        Core2026Proof.Check(!zeroGame.HistoryFacts.Query.Casts()
            .Any(f => f.ControllerId == zp.Id && f.CasterKind == HistoryCastKind.Effect && f.Outcome == HistoryCastOutcome.Started),
            "Yogg casts 0 spells when owner cast 0 spells");
    }

    private static void ShudderwockReplaysYogg()
    {
        for (int seed = 1; seed <= 3; seed++)
        {
            var game = CreateGame(seed);
            var p = game.Player1;
            for (int i = 0; i < 3; i++) Play(game, p, "GAME_005"); // 3 friendly spells cast
            Core2026Proof.Check(p.NumSpellsPlayedThisGame == 3, "3 friendly spells counted for Yogg");
            p.UsedMana = 0;
            var yogg = (Minion)Add(p, "OG_134");
            PlayCard(game, p, yogg);
            int yoggCasts = EffectCasts(game, p);
            Core2026Proof.Check(yoggCasts >= 1, "Yogg-Saron casts its spells");
            p.UsedMana = 0;
            var shudder = (Minion)Add(p, "GIL_820");
            PlayCard(game, p, shudder);
            Core2026Proof.Check(EffectCasts(game, p) > yoggCasts,
                "Shudderwock replays the Yogg-Saron Battlecry and casts spells");
            VerifyCloneAndSnapshot(game, "Shudderwock+Yogg seed=" + seed);
        }
    }

    private static int EffectCasts(Game g, Controller p) => g.HistoryFacts.Query.Casts()
        .Count(f => f.ControllerId == p.Id && f.CasterKind == HistoryCastKind.Effect && f.Outcome == HistoryCastOutcome.Started);

    private static void KlaxxiAmberWeaver(Game g, Controller p, string id)
    {
        var baseWeaver = (Minion)Add(p, id);
        Core2026Proof.Check(baseWeaver.Cost == 4 && baseWeaver.Card.ATK == 4 && baseWeaver.Card.Health == 5,
            "Klaxxi Amber-Weaver is 4m 4/5");
        Core2026Proof.Check(!PoweredUp.IsMet(baseWeaver), "Klaxxi not powered up at 6/6 C'Thun");
        PlayCard(g, p, baseWeaver);
        Core2026Proof.Check(baseWeaver.AttackDamage == 4 && baseWeaver.Health == 5,
            "Klaxxi stays 4/5 when C'Thun ATK < 10");

        // Buff C'Thun to 10/10 (+4/+4)
        SetCthun(g, p, 10, 10);
        var buffedWeaver = (Minion)Add(p, id);
        Core2026Proof.Check(PoweredUp.IsMet(buffedWeaver), "Klaxxi powered up at 10/10 C'Thun");
        PlayCard(g, p, buffedWeaver);
        Core2026Proof.Check(buffedWeaver.AttackDamage == 4 && buffedWeaver.Health == 10,
            "Klaxxi gains +5 Health when C'Thun ATK >= 10");
    }

    private static void HallazealTheAscended(Game g, Controller p, string id)
    {
        var hallazeal = (Minion)Play(g, p, id);
        Core2026Proof.Check(hallazeal.Card.Cost == 5 && hallazeal.AttackDamage == 4 && hallazeal.Health == 6,
            "Hallazeal is 5m 4/6");
        p.Hero.Damage = 20;

        // Single-target spell dealing 6 damage heals hero by 6
        var target = Summon(p.Opponent, "CS2_200"); // 6/7
        Play(g, p, "CS2_029", target); // Fireball (6 dmg)
        Core2026Proof.Check(target.Damage == 6 && p.Hero.Damage == 14,
            "Hallazeal heals hero for single-target spell damage");

        // AoE spell hitting 2 minions for 2 each heals hero by 4
        var m1 = Summon(p.Opponent, "CS2_182");
        var m2 = Summon(p.Opponent, "CS2_182");
        // A no-damage spell must not heal: capture the baseline before Frost Nova, not after.
        int dmgBeforeFrostNova = p.Hero.Damage;
        Play(g, p, "CS2_026"); // Frost Nova freezes enemy minions without damage
        Core2026Proof.Check(p.Hero.Damage == dmgBeforeFrostNova,
            "Frost Nova deals no damage so Hallazeal does not heal");
        Core2026Proof.Check(m1.IsFrozen && m2.IsFrozen, "Frost Nova froze the enemy minions");
        int dmgBeforeAoe = p.Hero.Damage;
        int enemyCount = p.Opponent.BoardZone.Count;
        Core2026Proof.Check(enemyCount == 3, "enemy board has three minions for the AoE");
        Play(g, p, "CS2_025"); // Arcane Explosion: 1 dmg to 3 enemy minions => heals 3
        Core2026Proof.Check(m1.Damage == 1 && m2.Damage == 1 && p.Hero.Damage == dmgBeforeAoe - 3,
            $"Hallazeal heals hero for total AoE spell damage (expected {dmgBeforeAoe - 3}, got {p.Hero.Damage})");

        // Minion combat damage does NOT heal hero
        var friendly = Summon(p, "CS2_182"); // 4/5
        friendly.IsExhausted = false;
        int dmgBeforeAttack = p.Hero.Damage;
        Core2026Proof.Check(g.Process(MinionAttackTask.Any(p, friendly, p.Opponent.Hero)), "minion attacks");
        Core2026Proof.Check(p.Hero.Damage == dmgBeforeAttack, "Hallazeal ignores minion attack damage");

        // Enemy spell does NOT heal player's hero
        End(g);
        int dmgBeforeEnemySpell = p.Hero.Damage;
        Play(g, p.Opponent, "CS2_029", p.Hero); // Enemy Fireball deals 6 to p.Hero
        Core2026Proof.Check(p.Hero.Damage == dmgBeforeEnemySpell + 6, "Hallazeal ignores enemy spells");
    }

    private static void StandAgainstDarkness(Game g, Controller p, string id)
    {
        var card = Add(p, id);
        Core2026Proof.Check(card.Cost == 5, "Stand Against Darkness costs 5");
        PlayCard(g, p, card);
        Core2026Proof.Check(p.BoardZone.Count == 5 &&
            p.BoardZone.All(m => m.Card.Id == "CS2_101t" && m.AttackDamage == 1 && m.Health == 1),
            "Stand Against Darkness summons five 1/1 Silver Hand Recruits");

        p.UsedMana = 0;
        var second = Add(p, id);
        PlayCard(g, p, second);
        Core2026Proof.Check(p.BoardZone.Count == 7, "Stand Against Darkness caps at 7 board slots");

        p.UsedMana = 0;
        var third = Add(p, id);
        Core2026Proof.Check(!p.Options().OfType<PlayCardTask>().Any(t => t.Source == third),
            "Stand Against Darkness unplayable on full board");
    }

    private static void CthunsChosen(Game g, Controller p, string id)
    {
        var cthunHand = (Minion)Add(p, "OG_280");
        var chosen = (Minion)Play(g, p, id);
        Core2026Proof.Check(chosen.Card.Cost == 4 && chosen.AttackDamage == 4 && chosen.Health == 2 && chosen.HasDivineShield,
            "C'Thun's Chosen is 4m 4/2 Divine Shield");
        var stats = ProxyStats(g, p);
        Core2026Proof.Check(stats.Atk == 8 && stats.Hp == 8, "proxy C'Thun buffed +2/+2");
        Core2026Proof.Check(cthunHand.AttackDamage == 8 && cthunHand.Health == 8, "hand C'Thun buffed +2/+2");
    }

    private static void TwilightGeomancer(Game g, Controller p, string id)
    {
        var cthunHand = (Minion)Add(p, "OG_280");
        var geo1 = (Minion)Play(g, p, id);
        Core2026Proof.Check(geo1.Card.Cost == 2 && geo1.AttackDamage == 1 && geo1.Health == 4 && geo1.HasTaunt,
            "Twilight Geomancer is 2m 1/4 Taunt");
        Core2026Proof.Check(ProxyStats(g, p).Taunt && cthunHand.HasTaunt,
            "Twilight Geomancer gives C'Thun Taunt wherever it is");

        var geo2 = (Minion)Play(g, p, id);
        Core2026Proof.Check(geo2.Zone == p.BoardZone && cthunHand.HasTaunt,
            "second Twilight Geomancer resolves cleanly");

        // A Silenced board C'Thun loses Taunt, but the ritual proxy may still carry it: a later
        // Geomancer must re-grant Taunt to the on-board C'Thun.
        var reGrantGame = CreateGame(1, CardClass.MAGE, CardClass.WARRIOR);
        var rp = reGrantGame.Player1;
        var cthunBoard = Summon(rp, "OG_280");
        Play(reGrantGame, rp, id);
        Core2026Proof.Check(cthunBoard.HasTaunt, "first Geomancer grants the board C'Thun Taunt");
        Play(reGrantGame, rp, "EX1_332", cthunBoard);
        Core2026Proof.Check(!cthunBoard.HasTaunt, "Silence removes Taunt from the board C'Thun");
        Play(reGrantGame, rp, id);
        Core2026Proof.Check(cthunBoard.HasTaunt, "second Geomancer re-grants Taunt to the Silenced board C'Thun");
    }

    private static void DarkArakkoa(Game g, Controller p, string id)
    {
        var cthunBoard = Summon(p, "OG_280");
        var arakkoa = (Minion)Play(g, p, id);
        Core2026Proof.Check(arakkoa.Card.Cost == 6 && arakkoa.AttackDamage == 5 && arakkoa.Health == 7 && arakkoa.HasTaunt,
            "Dark Arakkoa is 6m 5/7 Taunt");
        var stats = ProxyStats(g, p);
        Core2026Proof.Check(stats.Atk == 9 && stats.Hp == 9, "proxy C'Thun buffed +3/+3");
        Core2026Proof.Check(cthunBoard.AttackDamage == 9 && cthunBoard.Health == 9, "board C'Thun buffed +3/+3");
    }

    private static void UsherOfSouls(Game g, Controller p, string id)
    {
        var usher = (Minion)Play(g, p, id);
        Core2026Proof.Check(usher.Card.Cost == 5 && usher.AttackDamage == 5 && usher.Health == 6,
            "Usher of Souls is 5m 5/6");

        var enemy = Summon(p.Opponent, "CS2_231");
        Kill(g, enemy);
        Core2026Proof.Check(ProxyStats(g, p).Atk == 6, "Usher ignores enemy minion deaths");

        var friend = Summon(p, "CS2_231");
        Kill(g, friend);
        var stats = ProxyStats(g, p);
        Core2026Proof.Check(stats.Atk == 7 && stats.Hp == 7, "Usher buffs C'Thun +1/+1 when friendly minion dies");

        Kill(g, usher);
        stats = ProxyStats(g, p);
        Core2026Proof.Check(stats.Atk == 7 && stats.Hp == 7, "Usher does not trigger on its own death");
    }

    private static void ALightInTheDarkness(Game g, Controller p, string id)
    {
        var card = Add(p, id);
        Core2026Proof.Check(card.Cost == 2, "A Light in the Darkness costs 2");
        PlayCard(g, p, card);
        Core2026Proof.Check(p.Choice != null && p.Choice.Choices.Count == 3,
            "A Light in the Darkness offers 3 Discover choices");
        var offers = p.Choice.Choices.Select(i => g.IdEntityDic[i].Card).ToArray();
        Core2026Proof.Check(offers.All(c => c.Type == CardType.MINION && c.Class == CardClass.PALADIN)
            && offers.Select(c => c.Identity).Distinct().Count() == 3, "Discover offers 3 distinct Paladin minions");
        var pickedCard = offers[0];
        CoreCostProof.Answer(g, p.Choice.Choices[0]);
        var added = (Minion)p.HandZone.Single();
        Core2026Proof.Check(added.Card.Id == pickedCard.Id &&
            added.AttackDamage == pickedCard.ATK + 2 && added.Health == pickedCard.Health + 2,
            "discovered minion receives +2/+2");
    }

    private static void CrazedWorshipper(Game g, Controller p, string id)
    {
        var w = (Minion)Play(g, p, id);
        Core2026Proof.Check(w.Card.Cost == 4 && w.AttackDamage == 3 && w.Health == 6 && w.HasTaunt,
            $"Crazed Worshipper is 4m 3/6 Taunt (got {w.Card.Cost}m {w.AttackDamage}/{w.Health})");

        var other = Summon(p, "CS2_200");
        new DamageTask(1, EntityType.TARGET).Process(g, p, p.Hero, other);
        g.DeathProcessingAndAuraUpdate();
        Core2026Proof.Check(ProxyStats(g, p).Atk == 6, "other minion damage does not trigger Worshipper");

        w.HasDivineShield = true;
        new DamageTask(2, EntityType.TARGET).Process(g, p, p.Hero, w);
        g.DeathProcessingAndAuraUpdate();
        Core2026Proof.Check(ProxyStats(g, p).Atk == 6, "Divine Shield absorbed hit does not trigger Worshipper");

        new DamageTask(2, EntityType.TARGET).Process(g, p, p.Hero, w);
        g.DeathProcessingAndAuraUpdate();
        var stats = ProxyStats(g, p);
        Core2026Proof.Check(stats.Atk == 7 && stats.Hp == 7, "non-lethal damage buffs C'Thun +1/+1");

        new DamageTask(10, EntityType.TARGET).Process(g, p, p.Hero, w);
        g.DeathProcessingAndAuraUpdate();
        stats = ProxyStats(g, p);
        Core2026Proof.Check(stats.Atk == 8 && stats.Hp == 8 && w.Zone == p.GraveyardZone,
            "lethal damage also buffs C'Thun +1/+1");
    }

    private static void UndercityHuckster(Game g, Controller p, string id)
    {
        var huckster = (Minion)Play(g, p, id);
        Core2026Proof.Check(huckster.Card.Cost == 2 && huckster.AttackDamage == 2 && huckster.Health == 3,
            $"Undercity Huckster is 2m 2/3 (got {huckster.Card.Cost}m {huckster.AttackDamage}/{huckster.Health})");
        Core2026Proof.Check(p.HandZone.Count == 0, "Huckster does not generate on play");

        Kill(g, huckster);
        Core2026Proof.Check(p.HandZone.Count == 1, "Huckster Deathrattle adds 1 card");
        Core2026Proof.Check(CardClassRules.IsClassCard(p.HandZone.Single().Card, p.Opponent.HeroClass),
            "Huckster card is from opponent's class");

        // Safe on full hand
        var second = (Minion)Play(g, p, id);
        while (!p.HandZone.IsFull) Add(p, "CS2_182");
        Kill(g, second);
        Core2026Proof.Check(p.HandZone.Count == 10, "Huckster safe on full hand");
    }

    private static void HoodedAcolyte(Game g, Controller p, string id)
    {
        var acolyte = (Minion)Play(g, p, id);
        Core2026Proof.Check(acolyte.Card.Cost == 4 && acolyte.AttackDamage == 3 && acolyte.Health == 6,
            "Hooded Acolyte is 4m 3/6");

        // Healing undamaged character does NOT trigger
        p.Hero.TakeHeal(p.Hero, 2);
        g.DeathProcessingAndAuraUpdate();
        Core2026Proof.Check(ProxyStats(g, p).Atk == 6, "healing undamaged hero does not trigger Acolyte");

        // Healing damaged friendly hero triggers +1/+1
        p.Hero.Damage = 5;
        p.Hero.TakeHeal(p.Hero, 2);
        g.DeathProcessingAndAuraUpdate();
        var stats = ProxyStats(g, p);
        Core2026Proof.Check(stats.Atk == 7 && stats.Hp == 7, "healing damaged friendly hero buffs C'Thun +1/+1");

        // Healing damaged enemy minion also triggers +1/+1
        var enemy = Summon(p.Opponent, "CS2_200");
        enemy.Damage = 3;
        enemy.TakeHeal(p.Opponent.Hero, 2);
        g.DeathProcessingAndAuraUpdate();
        stats = ProxyStats(g, p);
        Core2026Proof.Check(stats.Atk == 8 && stats.Hp == 8, "healing damaged enemy minion buffs C'Thun +1/+1");
    }

    private static void SkeramCultist(Game g, Controller p, string id)
    {
        var cthunHand = (Minion)Add(p, "OG_280");
        var cultist = (Minion)Play(g, p, id);
        Core2026Proof.Check(cultist.Card.Cost == 6 && cultist.AttackDamage == 7 && cultist.Health == 6,
            "Skeram Cultist is 6m 7/6");
        var stats = ProxyStats(g, p);
        Core2026Proof.Check(stats.Atk == 8 && stats.Hp == 8 && cthunHand.AttackDamage == 8 && cthunHand.Health == 8,
            "Skeram Cultist buffs C'Thun +2/+2 wherever it is");
    }
}
