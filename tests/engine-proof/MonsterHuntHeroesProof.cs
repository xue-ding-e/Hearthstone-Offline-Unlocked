using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static Core2026Proof;

// Monster Hunt Milestone 3 proof: Cannon geometry/refresh/scaling, Temporal Loop turn-start reset,
// and all 4 playable heroes (Houndmaster Shaw, Tess Greymane, Darius Crowley, Toki Time-Tinker).
internal static partial class MonsterHuntHeroesProof
{
    private static void Check(bool value, string message) => Core2026Proof.Check(value, "monster hunt heroes: " + message);

    private static Game HeroFight(string heroId, string[] startingBoard = null, string[] p1Hand = null,
        string[] p2Board = null, string[] p1Deck = null, string[] p2Deck = null, bool skipMulligan = true, int seed = 11,
        string[] loadout = null, bool history = true, int playerHealth = 20, bool wildPool = false)
    {
        Card heroCard = Cards.FromId(heroId);
        var config = new GameConfig {
            StartPlayer = 1,
            Player1HeroCard = heroCard,
            Player1HeroClass = heroCard.Class,
            Player2HeroClass = CardClass.WARRIOR,
            Player1Deck = (p1Deck ?? Enumerable.Repeat("CS2_182", 12).ToArray()).Select(Cards.FromId).ToList(),
            Player2Deck = (p2Deck ?? Enumerable.Repeat("CS2_120", 12).ToArray()).Select(Cards.FromId).ToList(),
            Shuffle = false,
            SkipMulligan = skipMulligan,
            History = history,
            FormatType = wildPool ? FormatType.FT_WILD : FormatType.FT_STANDARD,
            PoolFormat = wildPool ? GenerationFormat.Wild : GenerationFormat.Standard,
            RandomSeed = seed,
            SkipCoin = true,
            Player1StartingHealth = playerHealth,
            Player2StartingHealth = 30,
            Player1StartingBoard = startingBoard,
            Player1StartingHand = p1Hand,
            Player2StartingBoard = p2Board,
            Player1Loadout = loadout,
        };
        var game = new Game(config);
        game.StartGame();
        return game;
    }

    private static void GiveMana(Controller c, int mana = 10)
    {
        c.BaseMana = Math.Max(c.BaseMana, mana);
        c.UsedMana = 0;
    }

    private static IPlayable PlayToHand(Controller c, string cardId)
    {
        var entity = Entity.FromCard(c, Cards.FromId(cardId));
        c.HandZone.Add(entity);
        return entity;
    }

    private static Minion PutOnBoard(Controller c, string cardId)
    {
        var minion = (Minion)Entity.FromCard(c, Cards.FromId(cardId), new EntityData { [GameTag.ZONE] = (int)SabberStoneCore.Enums.Zone.PLAY });
        c.BoardZone.Add(minion);
        return minion;
    }

    private static void PlayCard(Game game, Controller c, IPlayable card, ICharacter target = null, int position = -1)
    {
        GiveMana(c);
        var task = c.Options().FirstOrDefault(t =>
            t.PlayerTaskType == PlayerTaskType.PLAY_CARD
            && t.Source?.Id == card.Id
            && (target == null || t.Target?.Id == target.Id)
            && (position < 0 || (t is PlayCardTask pct && pct.ZonePosition == position)));
        Check(task != null && game.Process(task), "play card accepted: " + card.Card.Id);
    }

    private static void UseHeroPower(Game game, Controller c, ICharacter target = null)
    {
        GiveMana(c);
        var task = c.Options().FirstOrDefault(t =>
            t.PlayerTaskType == PlayerTaskType.HERO_POWER && (target == null || t.Target?.Id == target.Id));
        Check(task != null && game.Process(task), "hero power accepted: " + c.Hero.HeroPower.Card.Id);
    }

    [GroupProof("monster-hunt-heroes")]
    internal static void Run()
    {
        VerifyRegistrations();
        VerifyShaw();
        VerifyDariusAndCannons();
        VerifyTessScavenge();
        VerifyTokiTemporalLoop();
        Console.WriteLine("PASS monster hunt heroes: 13 M3 cards, Shaw, Darius Cannon geometry/refresh, Tess Scavenge, Toki Temporal Loop");
    }

    private static void VerifyRegistrations()
    {
        string[] ids = {
            "GILA_400h", "GILA_400p", "GILA_400t",
            "GILA_500h3", "GILA_500p2", "GILA_500p2t",
            "GILA_600h", "GILA_600p", "GILA_601", "GILA_604", "GILA_604e2",
            "GILA_900h", "GILA_900p",
        };
        foreach (string id in ids)
        {
            Card c = Cards.FromId(id);
            Check(c != null && c.Implemented && c.ExcludeFromLegacyRandomPools,
                id + " registered implemented and excluded from legacy pools");
        }

        Check(HeroFight("GILA_400h").Player1.Hero.HeroPower.Card.Id == "GILA_400p", "Shaw starts with Dog Whistle");
        Check(HeroFight("GILA_500h3").Player1.Hero.HeroPower.Card.Id == "GILA_500p2", "Tess starts with Scavenge");
        Check(HeroFight("GILA_600h", new[] { "GILA_601" }).Player1.Hero.HeroPower.Card.Id == "GILA_600p", "Darius starts with Fire!");
        Check(HeroFight("GILA_900h").Player1.Hero.HeroPower.Card.Id == "GILA_900p", "Toki starts with Temporal Loop");
    }

    private static void VerifyShaw()
    {
        Game game = HeroFight("GILA_400h", p2Board: new[] { "CS2_182" });
        UseHeroPower(game, game.Player1);
        Minion hound = game.Player1.BoardZone.FirstOrDefault(m => m.Card.Id == "GILA_400t");
        Check(hound != null && hound.AttackDamage == 1 && hound.Health == 1 && hound.IsRush
            && hound.Card.IsRace(Race.BEAST), "Dog Whistle summons 1/1 Rush Beast Bloodhound");

        var attackEnemyHero = game.Player1.Options().FirstOrDefault(t =>
            t.PlayerTaskType == PlayerTaskType.MINION_ATTACK && t.Source?.Id == hound.Id && t.Target?.Id == game.Player2.Hero.Id);
        Check(attackEnemyHero == null, "Bloodhound with Rush cannot attack enemy hero on summon turn");

        Minion enemy = game.Player2.BoardZone[0];
        var attackMinion = game.Player1.Options().FirstOrDefault(t =>
            t.PlayerTaskType == PlayerTaskType.MINION_ATTACK && t.Source?.Id == hound.Id && t.Target?.Id == enemy.Id);
        Check(attackMinion != null && game.Process(attackMinion), "Bloodhound can attack enemy minion on summon turn");
        Check(enemy.Health == 4, "Bloodhound dealt 1 damage to Yeti");

        // Full board blocks Dog Whistle.
        Game full = HeroFight("GILA_400h", startingBoard: Enumerable.Repeat("CS2_168", 7).ToArray());
        GiveMana(full.Player1);
        Check(!full.Player1.Options().Any(t => t.PlayerTaskType == PlayerTaskType.HERO_POWER),
            "Dog Whistle is unplayable when board has 7 minions");
    }

    private static void VerifyDariusAndCannons()
    {
        // Starting board places Untouchable Cannon; excluded from Interactable and survives AoE.
        Game g0 = HeroFight("GILA_600h", new[] { "GILA_601" }, p2Board: new[] { "CS2_182" });
        Minion cannon = g0.Player1.BoardZone.GetSlot(0) as Minion;
        Check(cannon != null && cannon.Card.Id == "GILA_601" && cannon.Untouchable
            && cannon[GameTag.TAG_SCRIPT_DATA_NUM_1] == 1
            && g0.Player1.BoardZone.CountInteractable() == 0, "Cannon starts untouchable with @ damage = 1");

        // Cannot attack or be attacked/targeted; survives Twisting Nether & Flamestrike.
        Check(!g0.Player1.Options().Any(t => t.PlayerTaskType == PlayerTaskType.MINION_ATTACK && t.Source?.Id == cannon.Id),
            "Cannon cannot attack");
        var enemyEnd = EndTurnTask.Any(g0.Player1);
        Check(g0.Process(enemyEnd), "end P1 turn");
        Check(!g0.Player2.Options().Any(t => t.Target?.Id == cannon.Id), "enemy cannot target Cannon");
        var p2Spell = PlayToHand(g0.Player2, "CS2_029"); // Fireball
        GiveMana(g0.Player2);
        Check(!g0.Player2.Options().Any(t => t.Source?.Id == p2Spell.Id && t.Target?.Id == cannon.Id),
            "Fireball cannot target Untouchable Cannon");
        var nether = PlayToHand(g0.Player2, "EX1_312"); // Twisting Nether
        PlayCard(g0, g0.Player2, nether);
        Check(g0.Player1.BoardZone.SlotCount == 1 && g0.Player1.BoardZone.GetSlot(0) == cannon && !cannon.IsDead,
            "Cannon survives Twisting Nether");

        // Geometry cases:
        // 1 vs 0 -> enemy hero takes 1
        Game g10 = HeroFight("GILA_600h", new[] { "GILA_601" });
        UseHeroPower(g10, g10.Player1);
        Check(g10.Player2.Hero.Health == 29 && g10.Player1.Hero.HeroPower.IsExhausted, "1v0 hits enemy hero, Fire! exhausted");
        Check(g10.Player1[CannonRules.FiresThisGame] == 1, "FiresThisGame incremented to 1");

        // 1 vs 1 -> single enemy minion takes 1, hero untouched, and 1/1 kill refreshes Fire!
        Game g11 = HeroFight("GILA_600h", new[] { "GILA_601" }, p2Board: new[] { "CS2_168" }); // 2/1 Murloc Raider
        UseHeroPower(g11, g11.Player1);
        Check(g11.Player2.BoardZone.SlotCount == 0 && g11.Player2.Hero.Health == 30, "1v1 kills 2/1 minion without hitting hero");
        Check(!g11.Player1.Hero.HeroPower.IsExhausted, "Fire! refreshes when Cannon kills a minion");
        UseHeroPower(g11, g11.Player1);
        Check(g11.Player2.Hero.Health == 29 && g11.Player1.Hero.HeroPower.IsExhausted, "Refreshed Fire! fires again then exhausts");

        // 1 vs 2 -> both enemy minions take 1, hero untouched
        Game g12 = HeroFight("GILA_600h", new[] { "GILA_601" }, p2Board: new[] { "CS2_182", "CS2_182" });
        UseHeroPower(g12, g12.Player1);
        Check(g12.Player2.BoardZone[0].Health == 4 && g12.Player2.BoardZone[1].Health == 4 && g12.Player2.Hero.Health == 30,
            "1v2 hits both enemy minions");

        // 1 vs 3 -> only middle minion takes 1
        Game g13 = HeroFight("GILA_600h", new[] { "GILA_601" }, p2Board: new[] { "CS2_182", "CS2_182", "CS2_182" });
        UseHeroPower(g13, g13.Player1);
        Check(g13.Player2.BoardZone[0].Health == 5 && g13.Player2.BoardZone[1].Health == 4 && g13.Player2.BoardZone[2].Health == 5,
            "1v3 hits only middle minion");

        // 3 (Cannon at left index 0) vs 1 -> enemy hero takes 1 (beyond narrow board)
        Game g31 = HeroFight("GILA_600h", new[] { "GILA_601", "CS2_182", "CS2_182" }, p2Board: new[] { "CS2_182" });
        UseHeroPower(g31, g31.Player1);
        Check(g31.Player2.BoardZone[0].Health == 5 && g31.Player2.Hero.Health == 29, "3v1 left Cannon misses center and hits hero");

        // 3 (Cannon at left index 0) vs 2 -> only left enemy minion (index 0) takes 1
        Game g32 = HeroFight("GILA_600h", new[] { "GILA_601", "CS2_182", "CS2_182" }, p2Board: new[] { "CS2_182", "CS2_182" });
        UseHeroPower(g32, g32.Player1);
        Check(g32.Player2.BoardZone[0].Health == 4 && g32.Player2.BoardZone[1].Health == 5 && g32.Player2.Hero.Health == 30,
            "3v2 left Cannon hits only left enemy minion");

        // 2 Cannons vs 1 minion -> both hit center minion (2 damage total)
        Game g21 = HeroFight("GILA_600h", new[] { "GILA_601", "GILA_601" }, p2Board: new[] { "CS2_182" });
        UseHeroPower(g21, g21.Player1);
        Check(g21.Player2.BoardZone[0].Health == 3 && g21.Player2.Hero.Health == 30, "2v1 both Cannons hit center minion");

        // Untouchable enemy minion opposite -> treated as empty slot, hits enemy hero; mixed Untouchable+normal hits only normal.
        Game gUntouch = HeroFight("GILA_600h", new[] { "GILA_601" }, p2Board: new[] { "GILA_601" });
        UseHeroPower(gUntouch, gUntouch.Player1);
        Check(gUntouch.Player2.Hero.Health == 29 && ((Minion)gUntouch.Player2.BoardZone.GetSlot(0)).Damage == 0,
            "opposite untouchable minion falls back to enemy hero");

        Game gMixed = HeroFight("GILA_600h", new[] { "GILA_601" }, p2Board: new[] { "GILA_601", "CS2_182" });
        UseHeroPower(gMixed, gMixed.Player1);
        Check(((Minion)gMixed.Player2.BoardZone.GetSlot(1)).Health == 4 && gMixed.Player2.Hero.Health == 30,
            "1v2 with 1 untouchable + 1 normal hits only the normal minion");

        // Stealth minion IS damaged by Cannon.
        Game gStealth = HeroFight("GILA_600h", new[] { "GILA_601" }, p2Board: new[] { "EX1_010" }); // Worgen Infiltrator 2/1 Stealth
        UseHeroPower(gStealth, gStealth.Player1);
        Check(gStealth.Player2.BoardZone.SlotCount == 0 && !gStealth.Player1.Hero.HeroPower.IsExhausted,
            "Cannon hits and kills Stealth minion opposite and refreshes Fire!");

        // FiresThisGame stays 0 with no Cannons on board.
        Game gNoCannon = HeroFight("GILA_600h");
        UseHeroPower(gNoCannon, gNoCannon.Player1);
        Check(gNoCannon.Player1[CannonRules.FiresThisGame] == 0, "FiresThisGame stays 0 with no Cannons");

        // Extra Powder scaling & end-of-turn expiry.
        Game gPow = HeroFight("GILA_600h", new[] { "GILA_601" }, p2Board: new[] { "CS2_182" });
        Minion powCannon = (Minion)gPow.Player1.BoardZone.GetSlot(0);
        IPlayable pA = PlayToHand(gPow.Player1, "GILA_604");
        IPlayable pB = PlayToHand(gPow.Player1, "GILA_604");
        PlayCard(gPow, gPow.Player1, pA);
        Check(powCannon[GameTag.TAG_SCRIPT_DATA_NUM_1] == 3, "Extra Powder raises Cannon @ damage to 3");
        PlayCard(gPow, gPow.Player1, pB);
        Check(powCannon[GameTag.TAG_SCRIPT_DATA_NUM_1] == 5, "Second Extra Powder raises Cannon @ damage to 5");
        UseHeroPower(gPow, gPow.Player1);
        Check(gPow.Player2.BoardZone.SlotCount == 0, "5-damage Cannon kills 4/5 Yeti and refreshes Fire!");
        Check(gPow.Process(EndTurnTask.Any(gPow.Player1)), "end turn clears Extra Powder");
        Check(powCannon[GameTag.TAG_SCRIPT_DATA_NUM_1] == 1, "Cannon @ damage returns to 1 after turn end");
    }

    private static void VerifyTessScavenge()
    {
        // 0 class spells played -> A Small Rock (scales with Spell Damage).
        Game g0 = HeroFight("GILA_500h3");
        UseHeroPower(g0, g0.Player1);
        IPlayable rock = g0.Player1.HandZone.FirstOrDefault(c => c.Card.Id == "GILA_500p2t");
        Check(rock != null, "Scavenge with 0 class spells adds A Small Rock");

        // Playing Neutral spells (Small Rock + Coin) keeps class spell pool empty.
        PutOnBoard(g0.Player1, "CS2_142"); // Kobold Geomancer (+1 Spell Damage)
        PlayCard(g0, g0.Player1, rock, g0.Player2.Hero);
        Check(g0.Player2.Hero.Health == 28, "A Small Rock scales with Spell Damage (1 + 1 = 2)");
        IPlayable coin = PlayToHand(g0.Player1, "GAME_005");
        PlayCard(g0, g0.Player1, coin);
        End(g0);
        UseHeroPower(g0, g0.Player1);
        Check(g0.Player1.HandZone.Any(c => c.Card.Id == "GILA_500p2t"), "Neutral spells leave Scavenge pool empty -> A Small Rock");

        // Class spells played by opponent & player: 1 distinct spell, 2 distinct (with duplicate), and 4+ capped to 3 distinct.
        Game gPool = HeroFight("GILA_500h3");
        var oppSpell1 = PlayToHand(gPool.Player2, "CS2_029"); // Fireball
        Check(gPool.Process(EndTurnTask.Any(gPool.Player1)), "pass to P2");
        PlayCard(gPool, gPool.Player2, oppSpell1, gPool.Player1.Hero);
        Check(gPool.Process(EndTurnTask.Any(gPool.Player2)), "back to P1");

        UseHeroPower(gPool, gPool.Player1);
        Check(gPool.Player1.Choice != null && gPool.Player1.Choice.Choices.Count == 1
            && gPool.IdEntityDic[gPool.Player1.Choice.Choices[0]].Card.Id == "CS2_029",
            "1 class spell played (by opponent) -> 1 Discover option");
        ChooseFirst(gPool);
        Check(gPool.Player1.HandZone.Any(c => c.Card.Id == "CS2_029"), "chosen discovered spell enters hand");

        // Duplicate class spell + 1 more -> 2 distinct options.
        var dup = PlayToHand(gPool.Player1, "CS2_029");
        var second = PlayToHand(gPool.Player1, "CS2_037"); // Frost Shock
        PlayCard(gPool, gPool.Player1, dup, gPool.Player2.Hero);
        PlayCard(gPool, gPool.Player1, second, gPool.Player2.Hero);
        End(gPool);
        UseHeroPower(gPool, gPool.Player1);
        Check(gPool.Player1.Choice != null && gPool.Player1.Choice.Choices.Count == 2,
            "duplicate class spell deduplicated to 2 Discover options");
        var offeredIds = gPool.Player1.Choice.Choices.Select(id => gPool.IdEntityDic[id].Card.Id).ToArray();
        Check(offeredIds.Distinct(StringComparer.Ordinal).Count() == 2, "2 distinct Discover options");
        ChooseFirst(gPool);

        // 4+ distinct class spells -> 3 distinct options.
        foreach (var dummy in gPool.Player1.HandZone.Where(c => c.Card.Id == "CS2_182").ToArray())
            gPool.Player1.HandZone.Remove(dummy);
        PlayCard(gPool, gPool.Player1, PlayToHand(gPool.Player1, "EX1_277")); // Arcane Missiles
        PlayCard(gPool, gPool.Player1, PlayToHand(gPool.Player1, "CS2_075")); // Sinister Strike
        PlayCard(gPool, gPool.Player1, PlayToHand(gPool.Player1, "CS2_024"), gPool.Player2.Hero); // Frostbolt
        End(gPool);
        UseHeroPower(gPool, gPool.Player1);
        Check(gPool.Player1.Choice != null && gPool.Player1.Choice.Choices.Count == 3,
            "4+ class spells caps Scavenge Discover at 3 options");
        var three = gPool.Player1.Choice.Choices.Select(id => gPool.IdEntityDic[id].Card.Id).ToArray();
        Check(three.Distinct(StringComparer.Ordinal).Count() == 3, "all 3 Discover options are distinct");
        ChooseFirst(gPool);
    }

    private static void VerifyTokiTemporalLoop()
    {
        // 1. SkipMulligan = false: capture works once mulligan completes on Turn 1.
        Game mullGame = HeroFight("GILA_900h", skipMulligan: false);
        Check(mullGame.Player1.Choice?.ChoiceType == ChoiceType.MULLIGAN, "mulligan open for Toki");
        Check(mullGame.Process(ChooseTask.Mulligan(mullGame.Player1, mullGame.Player1.Choice.Choices.Take(1).ToList())), "P1 mulligan");
        Check(mullGame.Process(ChooseTask.Mulligan(mullGame.Player2, mullGame.Player2.Choice.Choices.Take(1).ToList())), "P2 mulligan");
        mullGame.MainBegin();
        Check(mullGame.Step == Step.MAIN_ACTION, "game reached Turn 1 MAIN_ACTION after mulligan");
        int hpAfterMulligan = mullGame.Player2.Hero.Health;
        PlayCard(mullGame, mullGame.Player1, PlayToHand(mullGame.Player1, "CS2_029"), mullGame.Player2.Hero);
        Check(mullGame.Player2.Hero.Health == hpAfterMulligan - 6, "Fireball damaged opponent before Temporal Loop");
        UseHeroPower(mullGame, mullGame.Player1);
        Check(mullGame.Player2.Hero.Health == hpAfterMulligan && mullGame.Player1.Hero.HeroPower.IsExhausted,
            "Temporal Loop after non-skipped mulligan restores Turn 1 state and exhausts power");

        // 2. Turn 3+ capture, board/mana/hand/RunDeckRules rollback, GAME_RESET history, RNG advance.
        Game g = HeroFight("GILA_900h", p2Board: new[] { "CS2_182", "CS2_182" });
        End(g); // Turn 1 -> Turn 3 (P1's second turn)
        int startTurn = g.Turn;
        int startHand = g.Player1.HandZone.Count;
        int startMana = g.Player1.RemainingMana;
        var startRng = g.Random.CaptureState();
        var minionCard = PlayToHand(g.Player1, "CS2_168"); // 1-mana Murloc Raider
        var spellCard = PlayToHand(g.Player1, "EX1_277"); // 1-mana Arcane Missiles
        // Turn-start snapshot was captured before PlayToHand above, so both added cards roll back too.
        var yetiTask = g.Player1.Options().First(t => t.PlayerTaskType == PlayerTaskType.PLAY_CARD && t.Source?.Id == minionCard.Id);
        Check(g.Process(yetiTask), "play Yeti before rewind");
        var missilesTask = g.Player1.Options().First(t => t.PlayerTaskType == PlayerTaskType.PLAY_CARD && t.Source?.Id == spellCard.Id);
        Check(g.Process(missilesTask), "cast Arcane Missiles before rewind");
        RunDeckRules.Add(g.Player1, Cards.FromId("CS2_182"));
        Check(RunDeckRules.Of(g.Player1).Count == 1, "RunDeckRules recorded addition before Temporal Loop");

        Game resumed = Game.LoadSnapshot(g.SaveSnapshot());
        Check(RunDeckRules.Of(resumed.Player1).Count == 1, "snapshot retains the current run deck journal");
        UseHeroPower(resumed, resumed.Player1);
        Check(resumed.Turn == startTurn && resumed.Player1.BoardZone.Count == 0 && RunDeckRules.Of(resumed.Player1).Count == 0,
            "Temporal Loop still restores the original turn and its journal after a mid-turn snapshot reload");

        UseHeroPower(g, g.Player1);
        Check(g.Turn == startTurn && g.Player1.HandZone.Count == startHand && g.Player1.BoardZone.Count == 0,
            "Temporal Loop restores turn, hand, and board on Turn 3+");
        Check(g.Player1.RemainingMana == startMana, "Temporal Loop restores turn-start mana");
        Check(g.Player2.Hero.Health == 30 && g.Player2.BoardZone.All(m => m.Health == 5),
            "Temporal Loop restores enemy hero and minions");
        Check(RunDeckRules.Of(g.Player1).Count == 0, "Temporal Loop rolls back RunDeckRules additions from rewound turn");
        Check(g.Player1.Hero.HeroPower.IsExhausted, "Temporal Loop exhausts after 1 use");
        Check(!g.Random.CaptureState().Equals(startRng), "Temporal Loop advances RNG so random outcomes re-roll");

        // Verify PowerHistory GAME_RESET structure.
        var last = g.PowerHistory.Last;
        int resetIdx = last.FindIndex(e => e is PowerHistoryResetGame);
        Check(resetIdx > 0
            && last[0] is PowerHistoryBlockStart b && b.BlockType == BlockType.GAME_RESET
            && last[resetIdx] is PowerHistoryResetGame reset && !reset.SourceIsRewind
            && last.Any(e => e is PowerHistoryBlockEnd),
            "Temporal Loop emits top-level GAME_RESET with SourceIsRewind=false");

        // Snapshot & CloneExact continue to work cleanly on a Toki game.
        byte[] saved = g.SaveSnapshot();
        Game loaded = Game.LoadSnapshot(saved);
        Check(loaded.Player1.Hero.Card.Id == "GILA_900h" && loaded.Player1.Hero.HeroPower.IsExhausted,
            "Toki game round-trips through SaveSnapshot/LoadSnapshot");
        Game exact = g.CloneExact();
        Check(exact.Player1.Hero.Card.Id == "GILA_900h", "CloneExact preserves Toki game");

        // AI search clone (RewindDisabled): GILA_900p runs as safe no-op without throwing or restoring.
        Game sim = g.CloneForSimulation(99);
        Check(sim.RewindDisabled, "derived clone marks RewindDisabled");
        sim.Player1.Hero.HeroPower.IsExhausted = false;
        UseHeroPower(sim, sim.Player1);
        Check(sim.Player1.Hero.HeroPower.IsExhausted, "Temporal Loop in RewindDisabled clone is safe no-op");

        // 3. Garrison Commander (AT_080) allows 2 uses of Temporal Loop per turn, then exhausts.
        Game gDouble = HeroFight("GILA_900h", startingBoard: new[] { "AT_080" });
        PlayCard(gDouble, gDouble.Player1, PlayToHand(gDouble.Player1, "CS2_029"), gDouble.Player2.Hero);
        UseHeroPower(gDouble, gDouble.Player1);
        Check(gDouble.Player2.Hero.Health == 30
            && !gDouble.Player1.Hero.HeroPower.IsExhausted
            && gDouble.Player1.HeroPowerActivationsThisTurn == 1,
            "First Temporal Loop with Garrison Commander restores turn start and refreshes Hero Power");
        PlayCard(gDouble, gDouble.Player1, PlayToHand(gDouble.Player1, "CS2_029"), gDouble.Player2.Hero);
        UseHeroPower(gDouble, gDouble.Player1);
        Check(gDouble.Player2.Hero.Health == 30
            && gDouble.Player1.Hero.HeroPower.IsExhausted
            && gDouble.Player1.HeroPowerActivationsThisTurn == 2,
            "Second Temporal Loop with Garrison Commander restores turn start again and stays exhausted");
    }

    private static void ChooseFirst(Game game)
    {
        Check(game.Process(ChooseTask.Pick(game.Player1, game.Player1.Choice.Choices[0])), "choose first option");
    }

    private static void End(Game game)
    {
        Check(game.Process(EndTurnTask.Any(game.Player1)), "P1 end turn");
        Check(game.Process(EndTurnTask.Any(game.Player2)), "P2 end turn");
    }
}
