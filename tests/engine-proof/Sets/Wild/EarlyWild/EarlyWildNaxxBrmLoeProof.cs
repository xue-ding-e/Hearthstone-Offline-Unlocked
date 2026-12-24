using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using SabberStoneCore.Tasks.SimpleTasks;
using static Core2026Proof;

namespace SabberStoneCore.EngineProof;

public static class EarlyWildNaxxBrmLoeProof
{
    private static void Check(bool condition, string message) => Core2026Proof.Check(condition, message);

    private static void ClearDeck(Controller p)
    {
        foreach (var card in p.DeckZone.GetAll())
            p.DeckZone.Remove(card);
    }

    private static readonly string[] AllCardIds =
    {
        "FP1_005", "FP1_011", "FP1_013", "FP1_014", "FP1_014t", "FP1_015",
        "FP1_016", "FP1_017", "FP1_026", "FP1_027", "FP1_028", "FP1_029",
        "BRM_017", "BRM_027", "BRM_027h", "BRM_027p", "BRM_034",
        "LOE_006", "LOE_012", "LOE_023", "LOE_051", "LOE_073",
        "LOE_105", "LOE_107", "LOE_110", "LOE_110t", "LOE_116", "LOE_118", "LOE_118e"
    };

    private static Game NewWildGame(int seed = 42)
    {
        var g = WildSetsProof.CreateGame(seed, GenerationFormat.Wild);
        g.Player1.BaseMana = 10;
        g.Player1.UsedMana = 0;
        g.Player2.BaseMana = 10;
        g.Player2.UsedMana = 0;
        return g;
    }

    private static Minion MakeDormant(Game g, Controller p, string id = "BT_009")
    {
        var m = Summon(p, id);
        if (!m.Untouchable)
        {
            m[GameTag.DORMANT] = 1;
            m[GameTag.UNTOUCHABLE] = 1;
        }
        g.DeathProcessingAndAuraUpdate();
        return m;
    }

    private static void FillDeck(Controller p, string cardId, int count)
    {
        ClearDeck(p);
        for (int i = 0; i < count; i++)
            p.DeckZone.Add(Entity.FromCard(p, Cards.FromId(cardId)));
    }

    public static void Run()
    {
        ProveImplementedAndStats();

        // NAXX (11)
        ProveShadeOfNaxxramas();
        ProveWebspinner();
        ProveKelThuzad();
        ProveStalaggAndFeugen();
        ProveWailingSoul();
        ProveNerubarWeblord();
        ProveAnubarAmbusher();
        ProveStoneskinGargoyle();
        ProveUndertaker();
        ProveDancingSwords();

        // BRM (3)
        ProveResurrect();
        ProveMajordomoExecutus();
        ProveBlackwingCorruptor();

        // LOE (11)
        ProveMuseumCurator();
        ProveTombPillager();
        ProveDarkPeddler();
        ProveLoeDiscoverOffers();
        ProveJungleMoonkin();
        ProveFossilizedDevilsaur();
        ProveExplorersHat();
        ProveEerieStatue();
        ProveAncientShade();
        ProveReliquarySeeker();
        ProveCursedBlade();

        Console.WriteLine("PASS EarlyWild NAXX/BRM/LOE (24 cards + tokens)");
    }

    private static void ProveImplementedAndStats()
    {
        foreach (string id in AllCardIds)
        {
            var c = Cards.FromId(id);
            Check(c != null && c.Implemented, $"{id} must be Implemented");
        }

        // Verify rebalanced stats match facts/violet-hold-2026-09.json.
        var undertaker = Cards.FromId("FP1_028");
        Check(undertaker.Cost == 1 && undertaker.ATK == 1 && undertaker.Health == 2, "FP1_028 stats 1m 1/2");
        var corruptor = Cards.FromId("BRM_034");
        Check(corruptor.Cost == 5 && corruptor.ATK == 5 && corruptor.Health == 4, "BRM_034 stats 5m 5/4");
        var pillager = Cards.FromId("LOE_012");
        Check(pillager.Cost == 4 && pillager.ATK == 6 && pillager.Health == 4, "LOE_012 stats 4m 6/4");
        var peddler = Cards.FromId("LOE_023");
        Check(peddler.Cost == 2 && peddler.ATK == 2 && peddler.Health == 2, "LOE_023 stats 2m 2/2");
        var blade = Cards.FromId("LOE_118");
        Check(blade.Cost == 1 && blade.ATK == 2 && blade[GameTag.DURABILITY] == 3, "LOE_118 stats 1m 2/3");
        var thaddius = Cards.FromId("FP1_014t");
        Check(thaddius.Cost == 10 && thaddius.ATK == 11 && thaddius.Health == 11, "FP1_014t stats 10m 11/11");
        var rag = Cards.FromId("BRM_027h");
        Check(rag.Health == 8, "BRM_027h 8 Health");
        var ragPower = Cards.FromId("BRM_027p");
        Check(ragPower.Cost == 2, "BRM_027p 2 mana");
    }

    private static void ProveShadeOfNaxxramas()
    {
        var g = NewWildGame();
        var p = g.Player1;
        var shade = (Minion)Play(g, p, "FP1_005");
        Check(shade.HasStealth && shade.AttackDamage == 2 && shade.Health == 2, "FP1_005 starts 2/2 with Stealth");

        End(g);
        Check(shade.AttackDamage == 2 && shade.Health == 2, "FP1_005 does not grow on opponent's turn start");

        End(g);
        Check(shade.HasStealth && shade.AttackDamage == 3 && shade.Health == 3, "FP1_005 grows to 3/3 on own turn start");

        End(g);
        End(g);
        Check(shade.AttackDamage == 4 && shade.Health == 4, "FP1_005 grows to 4/4 on second own turn start");
    }

    private static void ProveWebspinner()
    {
        var g = NewWildGame();
        var p = g.Player1;
        var spinner = (Minion)Play(g, p, "FP1_011");
        Kill(g, spinner);
        Check(p.HandZone.Count == 1, "FP1_011 adds 1 card to hand");
        var drawn = p.HandZone[0];
        Check(drawn.Card.Type == CardType.MINION && drawn.Card.IsRace(Race.BEAST), "FP1_011 adds a Beast minion");
        Check(drawn.Card.Id != "FP1_011", "FP1_011 excludes itself from random pool");

        // Full hand edge case.
        var gFull = NewWildGame(43);
        var pFull = gFull.Player1;
        for (int i = 0; i < 10; i++) Add(pFull, "CS2_182");
        var spinnerFull = Summon(pFull, "FP1_011");
        Kill(gFull, spinnerFull);
        Check(pFull.HandZone.Count == 10, "FP1_011 full hand stays at 10 without crashing");
    }

    private static void ProveKelThuzad()
    {
        var g = NewWildGame();
        var p = g.Player1;
        var opp = g.Player2;
        Play(g, p, "FP1_013");
        var yeti = Summon(p, "CS2_182");
        var oppYeti = Summon(opp, "CS2_182");
        Kill(g, yeti);
        Kill(g, oppYeti);
        End(g);
        Check(p.BoardZone.Count(m => m.Card.Id == "CS2_182") == 1, "FP1_013 resummons friendly minion died on own turn");
        Check(!opp.BoardZone.Any(m => m.Card.Id == "CS2_182"), "FP1_013 does not summon enemy minions");

        // Also fires at the end of opponent's turn.
        var friendlyOnOppTurn = p.BoardZone.First(m => m.Card.Id == "CS2_182");
        Kill(g, friendlyOnOppTurn);
        End(g);
        Check(p.BoardZone.Count(m => m.Card.Id == "CS2_182") == 1, "FP1_013 resummons friendly minion died on opponent's turn");

        // Stops at full board.
        var gFull = NewWildGame(44);
        var pf = gFull.Player1;
        Play(gFull, pf, "FP1_013");
        for (int i = 0; i < 3; i++) Kill(gFull, Summon(pf, "CS2_182"));
        for (int i = 0; i < 6; i++) Summon(pf, "CS2_172");
        End(gFull);
        Check(pf.BoardZone.Count == 7, "FP1_013 respects 7-minion board cap");
    }

    private static void ProveStalaggAndFeugen()
    {
        // Sequential death: Stalagg alone -> no Thaddius; then Feugen -> Thaddius!
        var g = NewWildGame();
        var p = g.Player1;
        var stalagg = (Minion)Play(g, p, "FP1_014");
        Kill(g, stalagg);
        Check(!p.BoardZone.Any(m => m.Card.Id == "FP1_014t"), "FP1_014 alone does not summon Thaddius");

        var feugen = (Minion)Play(g, p, "FP1_015");
        Kill(g, feugen);
        Check(p.BoardZone.Count(m => m.Card.Id == "FP1_014t") == 1, "FP1_015 summons Thaddius after Stalagg died");
        var thad = p.BoardZone.First(m => m.Card.Id == "FP1_014t");
        Check(thad.AttackDamage == 11 && thad.Health == 11, "Thaddius is 11/11");

        // Cross-player death: opponent's Stalagg died -> friendly Feugen summons Thaddius.
        var gCross = NewWildGame(45);
        Kill(gCross, Summon(gCross.Player2, "FP1_014"));
        Kill(gCross, Summon(gCross.Player1, "FP1_015"));
        Check(gCross.Player1.BoardZone.Count(m => m.Card.Id == "FP1_014t") == 1,
            "FP1_015 counts opponent's dead Stalagg");

        // Simultaneous death: both die together -> 2 Thaddiuses!
        var gSim = NewWildGame(46);
        Summon(gSim.Player1, "FP1_014");
        Summon(gSim.Player1, "FP1_015");
        Play(gSim, gSim.Player1, "EX1_312"); // Twisting Nether
        Check(gSim.Player1.BoardZone.Count(m => m.Card.Id == "FP1_014t") == 2,
            "Simultaneous Stalagg+Feugen death summons 2 Thaddiuses");

        // Discarded Feugen must NOT count as died.
        var gDisc = NewWildGame(47);
        var feugenInHand = Add(gDisc.Player1, "FP1_015");
        Generic.DiscardBlock(gDisc.Player1, feugenInHand);
        Kill(gDisc, Summon(gDisc.Player1, "FP1_014"));
        Check(!gDisc.Player1.BoardZone.Any(m => m.Card.Id == "FP1_014t"),
            "Discarded Feugen does not trigger Stalagg");

        // Full board cap.
        var gFull = NewWildGame(48);
        Kill(gFull, Summon(gFull.Player2, "FP1_015"));
        for (int i = 0; i < 6; i++) Summon(gFull.Player1, "CS2_172");
        var sFull = Summon(gFull.Player1, "FP1_014");
        // Kill while board still has 6 others (leaving 1 slot -> Thaddius fills it cleanly).
        Kill(gFull, sFull);
        Check(gFull.Player1.BoardZone.Count == 7 && gFull.Player1.BoardZone.Any(m => m.Card.Id == "FP1_014t"),
            "FP1_014 summons Thaddius into its freed slot");
    }

    private static void ProveWailingSoul()
    {
        var g = NewWildGame();
        var p = g.Player1;
        var opp = g.Player2;
        var ally = Summon(p, "CS2_172");
        ally.HasTaunt = true;
        var enemy = Summon(opp, "CS2_172");
        enemy.HasTaunt = true;
        var dormant = MakeDormant(g, p);
        dormant.HasTaunt = true;

        var wailing = (Minion)Play(g, p, "FP1_016");
        Check(ally.IsSilenced && !ally.HasTaunt, "FP1_016 silences other friendly minion");
        Check(!wailing.IsSilenced, "FP1_016 does not silence itself");
        Check(!enemy.IsSilenced && enemy.HasTaunt, "FP1_016 does not silence enemy minion");
        Check(!dormant.IsSilenced && dormant.HasTaunt, "FP1_016 skips Untouchable/Dormant minion");
    }

    private static void ProveNerubarWeblord()
    {
        var g = NewWildGame();
        var p = g.Player1;
        var opp = g.Player2;
        var ownBc = Add(p, "EX1_015"); // Novice Engineer (Battlecry)
        var ownPlain = Add(p, "CS2_182"); // Chillwind Yeti
        var ownSpell = Add(p, "CS2_029"); // Fireball
        var oppBc = Add(opp, "EX1_015");

        var weblord = (Minion)Play(g, p, "FP1_017");
        g.AuraUpdate();
        Check(ownBc.Cost == ownBc.Card.Cost + 2, "FP1_017 increases friendly Battlecry minion cost by 2");
        Check(oppBc.Cost == oppBc.Card.Cost + 2, "FP1_017 increases enemy Battlecry minion cost by 2");
        Check(ownPlain.Cost == ownPlain.Card.Cost, "FP1_017 does not affect non-Battlecry minion");
        Check(ownSpell.Cost == ownSpell.Card.Cost, "FP1_017 does not affect spells");

        Kill(g, weblord);
        g.AuraUpdate();
        Check(ownBc.Cost == ownBc.Card.Cost && oppBc.Cost == oppBc.Card.Cost, "FP1_017 aura ends on death");
    }

    private static void ProveAnubarAmbusher()
    {
        var g = NewWildGame();
        var p = g.Player1;
        var ally = Summon(p, "CS2_182");
        var dormant = MakeDormant(g, p);
        var ambusher = (Minion)Play(g, p, "FP1_026");
        Kill(g, ambusher);
        Check(p.HandZone.Count == 1 && p.HandZone[0].Card.Id == "CS2_182",
            "FP1_026 returns friendly minion and skips Untouchable");
        Check(p.BoardZone.Contains(dormant), "FP1_026 leaves Untouchable on board");

        // Empty board death doesn't crash.
        var solo = Summon(p, "FP1_026");
        Kill(g, solo);

        // Full hand destroys the returned minion.
        var gFull = NewWildGame(49);
        var pf = gFull.Player1;
        var victim = Summon(pf, "CS2_182");
        for (int i = 0; i < 10; i++) Add(pf, "CS2_172");
        var ambFull = Summon(pf, "FP1_026");
        Kill(gFull, ambFull);
        Check(pf.HandZone.Count == 10 && !pf.BoardZone.Contains(victim),
            "FP1_026 destroys returned minion when hand is full");
    }

    private static void ProveStoneskinGargoyle()
    {
        var g = NewWildGame();
        var p = g.Player1;
        var garg = (Minion)Play(g, p, "FP1_027");
        garg.TakeDamage(p.Opponent.Hero, 3);
        Check(garg.Health == 1, "FP1_027 damaged to 1 HP");

        End(g);
        Check(garg.Health == 1, "FP1_027 does not heal on opponent's turn start");

        End(g);
        Check(garg.Health == 4 && garg.Damage == 0, "FP1_027 heals to full Health on own turn start");
    }

    private static void ProveUndertaker()
    {
        var g = NewWildGame();
        var p = g.Player1;
        var ut = (Minion)Play(g, p, "FP1_028");
        Check(ut.AttackDamage == 1 && ut.Health == 2, "FP1_028 starts 1/2");

        Play(g, p, "CS2_182"); // No Deathrattle
        Check(ut.AttackDamage == 1 && ut.Health == 2, "FP1_028 ignores non-Deathrattle minion");

        Summon(p.Opponent, "FP1_011"); // Enemy Deathrattle
        Check(ut.AttackDamage == 1 && ut.Health == 2, "FP1_028 ignores enemy Deathrattle minion");

        Play(g, p, "FP1_011"); // Played friendly Deathrattle
        Check(ut.AttackDamage == 2 && ut.Health == 3, "FP1_028 gains +1/+1 on played Deathrattle minion");

        Summon(p, "FP1_029"); // Effect-summoned friendly Deathrattle
        Check(ut.AttackDamage == 3 && ut.Health == 4, "FP1_028 stacks to 3/4 on summoned Deathrattle minion");
    }

    private static void ProveDancingSwords()
    {
        var g = NewWildGame();
        var opp = g.Player2;
        FillDeck(opp, "CS2_182", 3);
        var swords = (Minion)Play(g, g.Player1, "FP1_029");
        int before = opp.HandZone.Count;
        Kill(g, swords);
        Check(opp.HandZone.Count == before + 1 && opp.DeckZone.Count == 2, "FP1_029 makes opponent draw 1 card");

        // Empty deck deals fatigue damage.
        ClearDeck(opp);
        int hpBefore = opp.Hero.Health;
        Kill(g, Summon(g.Player1, "FP1_029"));
        Check(opp.Hero.Health == hpBefore - 1 && opp.Hero.Fatigue == 1, "FP1_029 fatigues opponent on empty deck");
    }

    private static void ProveResurrect()
    {
        var g = NewWildGame();
        var p = g.Player1;
        Kill(g, Summon(p.Opponent, "CS2_182"));
        var friendly = Summon(p, "CS2_172");
        Kill(g, friendly);
        Play(g, p, "BRM_017");
        Check(p.BoardZone.Count == 1 && p.BoardZone[0].Card.Id == "CS2_172",
            "BRM_017 resurrects friendly minion that died, not enemy");
    }

    private static void ProveMajordomoExecutus()
    {
        var g = NewWildGame();
        var p = g.Player1;
        p.Hero.Armor = 15;
        var domo = (Minion)Play(g, p, "BRM_027");
        Kill(g, domo);
        Check(p.Hero.Card.Id == "BRM_027h", "BRM_027 replaces hero with Ragnaros");
        Check(p.Hero.Health == 8 && p.Hero.Armor == 0, "Ragnaros has 8 Health and clears old Armor");
        Check(p.Hero.HeroPower.Card.Id == "BRM_027p", "Ragnaros has DIE, INSECT! hero power");
        Check(p.PlayState == PlayState.PLAYING, "Game continues after Majordomo transform");

        p.UsedMana = 0;
        int oppHp = p.Opponent.Hero.Health;
        Check(g.Process(HeroPowerTask.Any(p)), "DIE, INSECT! activates");
        Check(p.Opponent.Hero.Health == oppHp - 8, "DIE, INSECT! deals 8 damage to only enemy");

        // Triggering Deathrattle while alive leaves Majordomo on board (removeSource: false).
        var gAlive = NewWildGame(50);
        var pa = gAlive.Player1;
        var domoAlive = Summon(pa, "BRM_027");
        domoAlive.ActivateTask(PowerActivation.DEATHRATTLE);
        gAlive.ProcessTasks();
        gAlive.DeathProcessingAndAuraUpdate();
        Check(pa.Hero.Card.Id == "BRM_027h" && pa.BoardZone.Contains(domoAlive),
            "BRM_027 removeSource:false leaves live Majordomo on board");
    }

    private static void ProveBlackwingCorruptor()
    {
        // No Dragon in hand -> played untargeted, no damage.
        var gNo = NewWildGame();
        Play(gNo, gNo.Player1, "BRM_034");
        Check(gNo.Player2.Hero.Health == 30, "BRM_034 does no damage without Dragon in hand");

        // With Dragon in hand -> deals 5 damage (modern Wild buff).
        var gYes = NewWildGame(51);
        Add(gYes.Player1, "CS2_189"); // Not a Dragon
        Add(gYes.Player1, "EX1_561"); // Alexstrasza (Dragon)
        Play(gYes, gYes.Player1, "BRM_034", gYes.Player2.Hero);
        Check(gYes.Player2.Hero.Health == 25, "BRM_034 deals 5 damage when holding a Dragon");
    }

    private static void ProveMuseumCurator()
    {
        var g = NewWildGame();
        var p = g.Player1;
        Play(g, p, "LOE_006");
        Check(p.Choice != null && p.Choice.Choices.Count == 3, "LOE_006 offers 3 Discover choices");
        foreach (int id in p.Choice.Choices)
        {
            var card = g.IdEntityDic[id].Card;
            Check(card[GameTag.DEATHRATTLE] == 1 && card.Id != "LOE_006", $"LOE_006 choice {card.Id} has Deathrattle");
        }
        int chosen = p.Choice.Choices[0];
        CoreCostProof.Answer(g, chosen);
        Check(p.HandZone.Count == 1 && p.HandZone[0].Id == chosen, "LOE_006 adds chosen card to hand");
    }

    private static void ProveTombPillager()
    {
        var g = NewWildGame();
        var p = g.Player1;
        var pillager = (Minion)Play(g, p, "LOE_012");
        Check(pillager.AttackDamage == 6 && pillager.Health == 4, "LOE_012 is 6/4");
        Kill(g, pillager);
        Check(p.HandZone.Count == 1 && p.HandZone[0].Card.Id == "GAME_005", "LOE_012 adds The Coin on death");
    }

    private static void ProveDarkPeddler()
    {
        var g = NewWildGame();
        var p = g.Player1;
        Play(g, p, "LOE_023");
        Check(p.Choice != null && p.Choice.Choices.Count == 3, "LOE_023 offers 3 Discover choices");
        foreach (int id in p.Choice.Choices)
        {
            var card = g.IdEntityDic[id].Card;
            Check(card.Cost == 1 && card.Id != "LOE_023", $"LOE_023 choice {card.Id} costs 1");
        }
        int chosen = p.Choice.Choices[0];
        CoreCostProof.Answer(g, chosen);
        Check(p.HandZone.Count == 1 && p.HandZone[0].Id == chosen, "LOE_023 adds chosen 1-Cost card to hand");
    }

    private static void ProveJungleMoonkin()
    {
        var g = NewWildGame();
        var p = g.Player1;
        var opp = g.Player2;
        var moonkin = (Minion)Play(g, p, "LOE_051");
        g.AuraUpdate();
        Check(p.CurrentSpellPower == 2 && opp.CurrentSpellPower == 2, "LOE_051 gives both players Spell Damage +2");

        Play(g, p, "CS2_029", opp.Hero); // Fireball 6 + 2 = 8
        Check(opp.Hero.Health == 22, "LOE_051 buffs owner's Fireball to 8");

        End(g);
        opp.BaseMana = 10;
        Play(g, opp, "CS2_029", p.Hero); // Fireball 6 + 2 = 8
        Check(p.Hero.Health == 22, "LOE_051 buffs opponent's Fireball to 8");

        moonkin.Silence();
        g.DeathProcessingAndAuraUpdate();
        Check(p.CurrentSpellPower == 0 && opp.CurrentSpellPower == 0, "Silencing LOE_051 removes Spell Damage from both");
    }

    private static void ProveFossilizedDevilsaur()
    {
        var gNo = NewWildGame();
        var dNo = (Minion)Play(gNo, gNo.Player1, "LOE_073");
        Check(!dNo.HasTaunt, "LOE_073 has no Taunt without a Beast");

        var gDormant = NewWildGame(52);
        MakeDormant(gDormant, gDormant.Player1, "CS2_172"); // Dormant Beast
        var dDormant = (Minion)Play(gDormant, gDormant.Player1, "LOE_073");
        Check(!dDormant.HasTaunt, "LOE_073 ignores Dormant/Untouchable Beast");

        var gYes = NewWildGame(53);
        Summon(gYes.Player1, "CS2_172"); // Bloodfen Raptor (Beast)
        var dYes = (Minion)Play(gYes, gYes.Player1, "LOE_073");
        Check(dYes.HasTaunt, "LOE_073 gains Taunt with a Beast on board");
    }

    private static void ProveExplorersHat()
    {
        var g = NewWildGame();
        var p = g.Player1;
        var yeti = Summon(p, "CS2_182");
        Play(g, p, "LOE_105", yeti);
        Play(g, p, "LOE_105", yeti);
        Check(yeti.AttackDamage == 6 && yeti.Health == 7, "Two Explorer's Hats stack to +2/+2");
        Kill(g, yeti);
        Check(p.HandZone.Count(c => c.Card.Id == "LOE_105") == 2, "Two Explorer's Hats return 2 Hats on death");

        var other = Summon(p, "CS2_182");
        Play(g, p, "LOE_105", other);
        other.Silence();
        Kill(g, other);
        Check(p.HandZone.Count(c => c.Card.Id == "LOE_105") == 2, "Silenced Explorer's Hat returns nothing");
    }

    private static void ProveEerieStatue()
    {
        var g = NewWildGame();
        var p = g.Player1;
        var opp = g.Player2;
        var statue = Summon(p, "LOE_107");
        g.AuraUpdate();
        Check(!statue.CantAttack, "LOE_107 can attack when it is the only minion");

        var ally = Summon(p, "CS2_172");
        g.AuraUpdate();
        Check(statue.CantAttack, "LOE_107 cannot attack when another friendly minion exists");

        Kill(g, ally);
        var enemy = Summon(opp, "CS2_172");
        g.AuraUpdate();
        Check(statue.CantAttack, "LOE_107 cannot attack when an enemy minion exists");

        Kill(g, enemy);
        MakeDormant(g, opp);
        g.AuraUpdate();
        Check(!statue.CantAttack, "LOE_107 ignores Untouchable/Dormant minions");
    }

    private static void ProveLoeDiscoverOffers()
    {
        // Dark Peddler (LOE_023) and Museum Curator (LOE_006) offer mixed class and neutral candidates
        // matching their cost/Deathrattle criteria across seeds.
        int classOffers = 0, neutralOffers = 0;
        for (int seed = 1; seed <= 40; seed++)
        {
            var g = NewWildGame(seed);
            var p = g.Player1;
            Play(g, p, "LOE_023");
            Check(p.Choice != null && p.Choice.Choices.Count == 3, "LOE_023 offers 3 1-Cost choices");
            foreach (int cid in p.Choice.Choices)
            {
                var c = g.IdEntityDic[cid].Card;
                Check(c.Cost == 1, $"LOE_023 offer {c.Id} costs 1");
                if (c.Class == CardClass.NEUTRAL) neutralOffers++; else classOffers++;
            }
        }
        Check(neutralOffers > 0 && classOffers > 0,
            $"LOE_023 offers both class and neutral 1-Cost cards (class={classOffers}, neutral={neutralOffers})");

        int curClass = 0, curNeutral = 0;
        for (int seed = 1; seed <= 40; seed++)
        {
            var g = NewWildGame(seed);
            var p = g.Player1;
            Play(g, p, "LOE_006");
            Check(p.Choice != null && p.Choice.Choices.Count == 3, "LOE_006 offers 3 Deathrattle choices");
            foreach (int cid in p.Choice.Choices)
            {
                var c = g.IdEntityDic[cid].Card;
                Check(c[GameTag.DEATHRATTLE] == 1, $"LOE_006 offer {c.Id} has Deathrattle");
                if (c.Class == CardClass.NEUTRAL) curNeutral++; else curClass++;
            }
        }
        Check(curNeutral > 0 && curClass > 0,
            $"LOE_006 offers both class and neutral Deathrattle cards (class={curClass}, neutral={curNeutral})");
    }

    private static void ProveAncientShade()
    {
        var g = NewWildGame();
        var p = g.Player1;
        FillDeck(p, "CS2_182", 1);
        Play(g, p, "LOE_110");
        Check(p.DeckZone.Count == 2 && p.DeckZone.Any(c => c.Card.Id == "LOE_110t"),
            "LOE_110 shuffles Ancient Curse into deck");

        var curse = p.DeckZone.First(c => c.Card.Id == "LOE_110t");
        Summon(p, "EX1_284"); // Spell Damage +1 should NOT boost Ancient Curse (ImmuneToSpellpower)
        Generic.Draw(p, curse);
        Check(p.Hero.Health == 23, "LOE_110t deals exactly 7 damage (ignores Spell Damage)");
        Check(p.HandZone.Count == 1 && p.HandZone[0].Card.Id == "CS2_182", "LOE_110t draws the next card");
        Check(p.GraveyardZone.Any(c => c.Card.Id == "LOE_110t") && !p.SetasideZone.Any(c => c.Card.Id == "LOE_110t"),
            "drawn LOE_110t casts through the graveyard, not the setaside");

        // A copy played from hand (e.g. Shadow Visions) deals its damage but never draws.
        var gHand = NewWildGame(57);
        var ph = gHand.Player1;
        FillDeck(ph, "CS2_182", 3);
        Play(gHand, ph, "LOE_110t");
        Check(ph.Hero.Health == 23, "hand-played LOE_110t deals 7 damage");
        Check(ph.DeckZone.Count == 3 && ph.HandZone.Count == 0, "hand-played LOE_110t does not draw a card");
        Check(ph.GraveyardZone.Any(c => c.Card.Id == "LOE_110t"), "hand-played LOE_110t goes to the graveyard");

        // Burning Ancient Curse on full hand does NOT deal damage or draw.
        var gFull = NewWildGame(54);
        var pf = gFull.Player1;
        FillDeck(pf, "CS2_182", 1);
        var curse2 = Entity.FromCard(pf, Cards.FromId("LOE_110t"));
        pf.DeckZone.Add(curse2);
        for (int i = 0; i < 10; i++) Add(pf, "CS2_172");
        Generic.Draw(pf, curse2);
        Check(pf.Hero.Health == 30 && pf.HandZone.Count == 10 && pf.DeckZone.Count == 1,
            "Burned LOE_110t deals no damage and draws no extra card");
    }

    private static void ProveReliquarySeeker()
    {
        var g5 = NewWildGame();
        for (int i = 0; i < 5; i++) Summon(g5.Player1, "CS2_172");
        var s5 = (Minion)Play(g5, g5.Player1, "LOE_116");
        Check(s5.AttackDamage == 1 && s5.Health == 1, "LOE_116 stays 1/1 with 5 other minions");

        var g6 = NewWildGame(55);
        for (int i = 0; i < 6; i++) Summon(g6.Player1, "CS2_172");
        var s6 = (Minion)Play(g6, g6.Player1, "LOE_116");
        Check(s6.AttackDamage == 5 && s6.Health == 5, "LOE_116 gains +4/+4 to 5/5 with 6 other minions");
    }

    private static void ProveCursedBlade()
    {
        var g = NewWildGame();
        var p = g.Player1;
        var opp = g.Player2;
        Play(g, p, "LOE_118");
        Check(p.Hero.Weapon != null && p.Hero.Weapon.Card.Id == "LOE_118", "LOE_118 equips");
        Check(CombatRules.IsInternalTag(CombatRules.DoubleHeroDamage)
            && Cards.FromId("BT_733")[CombatRules.DoubleHeroDamage] == 0,
            "Cursed Blade uses a private tag distinct from Mo'arg Artificer");
        End(g);
        opp.BaseMana = 10;

        // Spell damage: 1 -> 2 (checks damage <= 0 fix!) and Fireball 6 -> 12.
        Play(g, opp, "CS2_029", p.Hero);
        Check(p.Hero.Health == 18, "LOE_118 doubles spell damage 6 -> 12");

        p.Hero.TakeDamage(opp.Hero, 1);
        Check(p.Hero.Health == 16, "LOE_118 doubles 1 damage -> 2");

        // Armor absorption: 5 damage -> 10 total; 4 armor absorbs 4, 6 hits Health.
        p.Hero.Armor = 4;
        p.Hero.TakeDamage(opp.Hero, 5);
        Check(p.Hero.Armor == 0 && p.Hero.Health == 10, "LOE_118 doubles before Armor absorption");

        // Hero power damage (Fireblast 1 -> 2).
        var hp = Entity.FromCard(opp, Cards.FromId("CS2_034"));
        Generic.DamageCharFunc(hp, p.Hero, 1, false);
        Check(p.Hero.Health == 8, "LOE_118 doubles hero power damage 1 -> 2");

        // Combat damage: enemy minion attacks hero (4 -> 8).
        p.Hero.Damage = 0;
        var attacker = Summon(opp, "CS2_182"); // 4/5
        attacker.IsExhausted = false;
        Check(g.Process(MinionAttackTask.Any(opp, attacker, p.Hero)), "enemy minion attack accepted");
        Check(p.Hero.Health == 22, "LOE_118 doubles combat damage 4 -> 8");

        // Fatigue damage (1 -> 2).
        ClearDeck(p);
        Generic.Draw(p);
        Check(p.Hero.Health == 20, "LOE_118 doubles fatigue damage 1 -> 2");

        // Self-damage: Ancient Curse (7 -> 14), with a filler card so its replacement draw does not fatigue.
        p.DeckZone.Add(Entity.FromCard(p, Cards.FromId("CS2_182")));
        var curse = Entity.FromCard(p, Cards.FromId("LOE_110t"));
        p.DeckZone.Add(curse);
        Generic.Draw(p, curse);
        Check(p.Hero.Health == 6, "LOE_118 doubles Ancient Curse 7 -> 14");

        // Animated Armor interaction: doubled then capped to 1.
        p.Hero.Damage = 0;
        opp.UsedMana = 0;
        var anim = Summon(p, "LOE_119");
        Play(g, opp, "CS2_029", p.Hero);
        Check(p.Hero.Health == 29, "LOE_118 + Animated Armor caps hero damage to 1");
        Kill(g, anim);

        // Bolf Ramshield interaction: absorbs doubled amount (6 -> 12).
        p.Hero.Damage = 0;
        opp.UsedMana = 0;
        var bolf = Summon(p, "AT_124");
        Play(g, opp, "CS2_029", p.Hero);
        Check(p.Hero.Health == 30 && bolf.Damage == 12, "LOE_118 + Bolf redirects doubled 12 damage to Bolf");
        Kill(g, bolf);

        // Destroying Cursed Blade immediately stops doubling.
        p.Hero.RemoveWeapon();
        g.DeathProcessingAndAuraUpdate();
        opp.UsedMana = 0;
        Play(g, opp, "CS2_029", p.Hero);
        Check(p.Hero.Health == 24, "Destroying LOE_118 restores normal 6 damage");

        // Replacing Cursed Blade immediately stops doubling.
        var gRep = NewWildGame(56);
        Play(gRep, gRep.Player1, "LOE_118");
        Play(gRep, gRep.Player1, "CS2_106"); // Fiery War Axe replaces Cursed Blade
        End(gRep);
        gRep.Player2.BaseMana = 10;
        Play(gRep, gRep.Player2, "CS2_029", gRep.Player1.Hero);
        Check(gRep.Player1.Hero.Health == 24, "Replacing LOE_118 restores normal 6 damage");
    }
}
