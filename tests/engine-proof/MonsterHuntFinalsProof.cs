using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Model.Rewind;
using SabberStoneCore.Tasks.PlayerTasks;
using static MonsterHuntRounds2To3Proof;
using static MonsterHuntRounds4To5Proof;

internal static class MonsterHuntFinalsProof
{
    private static void Check(bool success, string description) =>
        Core2026Proof.Check(success, "Monster Hunt Nemeses: " + description);

    [GroupProof("monster-hunt-finals")]
    internal static void Run()
    {
        Mechanics();
        MonsterHuntRound1Proof.VerifyBossPairings(8, 8, 4);
    }

    [GroupProof("monster-hunt-finals-mechanics")]
    internal static void Mechanics()
    {
        var godfrey = Fight("59h", humanBoard: new[] { "CS2_182", "CS2_231", "CS2_182", "CS2_182" });
        Use(godfrey, godfrey.Player1.BoardZone[1]);
        Check(godfrey.Player1.BoardZone.Select(m => m.Damage).SequenceEqual(new[] { 2, 2, 0 })
            && godfrey[GameTag.MISSION_EVENT] == 101, "Pistol Barrage hits the target and its two neighbors and signals a kill");

        var glinda = Fight("49h", humanBoard: new[] { "CS2_182" });
        Check(!glinda.Player2.Hero.IsImmune, "False Heart leaves an empty board vulnerable");
        glinda.Player2.BaseMana = 10;
        Play(glinda, "GILA_BOSS_49t2", glinda.Player1.BoardZone.Single());
        var faithful = glinda.Player2.BoardZone.Single();
        Check(faithful.Card.Id == "GILA_BOSS_49t" && glinda.Player1.BoardZone.IsEmpty && glinda.Player2.Hero.IsImmune,
            "Crowskin Pact steals its transformed target and grants immunity through False Heart");
        int hand = glinda.Player2.HandZone.Count;
        int deck = glinda.Player2.DeckZone.Count;
        faithful.Destroy();
        glinda.DeathProcessingAndAuraUpdate();
        Check(!glinda.Player2.Hero.IsImmune && glinda.Player2.HandZone.Count == hand + 1
            && glinda.Player2.DeckZone.Count == deck && glinda.Player2.DeckZone.Count(e => e.Card.Id == "GILA_BOSS_49t") == 1,
            "Faithful draws, shuffles a fresh copy, and removes the last False Heart protector");
        Console.WriteLine("PASS M7 mechanic GILA_BOSS_49t GILA_BOSS_49t2: transform and steal activates immunity; dying Faithful draws and shuffles");

        var shivers = Fight("60h", bossDeck: Enumerable.Repeat("CS2_182", 10).Append("LOOT_542").ToArray());
        var shiversDeck = shivers.Player2.DeckZone;
        if (!shiversDeck.Any(e => e is Weapon))
            Entity.FromCard(shivers.Player2, Cards.FromId("LOOT_542"), zone: shiversDeck);
        Use(shivers);
        Check(shivers.Player2.HandZone.Any(c => c.Card.Id == "LOOT_542") && !shiversDeck.Any(c => c is Weapon),
            "Plunder draws a weapon and leaves the minions in deck");
        int before = shiversDeck.Count;
        Play(shivers, "GILA_BOSS_60t");
        Check(shiversDeck.Count == before - 2 + shivers.Player2.HandZone.Count,
            "Cursed Crewmember draws first, then copies the resulting hand into the deck");
        Check(shiversDeck.All(card => card.Zone == shiversDeck && !shivers.Player2.SetasideZone.Contains(card)),
            "Cursed Crewmember's copies belong exclusively to the deck");
        var restoredShivers = Game.LoadSnapshotWithPools(shivers.SaveSnapshot(), shivers.OfflinePools);
        Check(restoredShivers.Player2.DeckZone.Select(card => card.Id).SequenceEqual(shiversDeck.Select(card => card.Id)),
            "the copied deck survives a snapshot round trip");
        Console.WriteLine("PASS M7 mechanic GILA_BOSS_60t: two draws precede hand copying");
        Entity.FromCard(shivers.Player2, Cards.FromId("CFM_637"), zone: shiversDeck);
        Play(shivers, "AT_070");
        Check(shivers.Player2.BoardZone.Any(m => m.Card.Id == "CFM_637") && shivers[GameTag.MISSION_EVENT] == 101,
            "Shivers' Patches summon publishes the encounter's mission event");
        Console.WriteLine("PASS M7 mechanic CFM_637: Pirate play pulls Patches from the deck and signals Captain Shivers' mission event");

        var toki = Fight("48h", bossBoard: new[] { "CS2_182" },
            bossDeck: Enumerable.Repeat("CS2_182", 14).Append("GILA_BOSS_48t").ToArray());
        var chosen = toki.Player2.BoardZone.Single();
        Use(toki, chosen);
        Check(CombatRules.AttackLimit(chosen) == 4 && chosen.AppliedEnchantments.Any(e => e.Card.Id == "GILA_BOSS_48e"),
            "Chronoacceleration grants four attacks");
        Check(toki.Process(EndTurnTask.Any(toki.Player2)) && toki.Player2.BoardZone.IsEmpty,
            "Chronoacceleration destroys its recipient on that turn's end");
        Console.WriteLine("PASS M7 mechanic GILA_BOSS_48e: Chronoacceleration attaches four attacks and destroys the recipient at turn end");
        Check(toki.Process(EndTurnTask.Any(toki.Player1)), "returns to Infinite Toki's turn");
        toki.Player1.Hero.Damage = 11;
        toki.Player1.Hero.Armor = 7;
        toki.Player2.Hero.Damage = 24;
        toki.Player2.BaseMana = 10;
        Play(toki, "GILA_BOSS_48t");
        Check(toki.Turn == 1 && toki.Player1.Hero.Health == 9 && toki.Player1.Hero.Armor == 0
            && toki.Player2.Hero.Health == 60, "Alternate Timeline restarts the match and preserves only the opposing hero's Health");
        Check(!toki.Player2.DeckZone.Concat(toki.Player2.HandZone).Any(c => c.Card.Id == "GILA_BOSS_48t") &&
            toki.Player2.AppliedEnchantments.Single(e => e.Card.Id == "GILA_BOSS_48e2")[GameTag.TAG_SCRIPT_DATA_NUM_1] == 1,
            "Alternate Timeline consumes the authored copy and publishes the timeline count");
        Check(toki.PowerHistory.Last.OfType<PowerHistoryResetGame>().Any(r => !r.SourceIsRewind),
            "Alternate Timeline emits the scenario reset packet");

        var reload = Game.LoadSnapshotWithPools(toki.SaveSnapshot(), toki.OfflinePools);
        reload.Player2.Hero.Damage = 13;
        Check(reload.Process(EndTurnTask.Any(reload.Player2)), "the restored match can advance");
        reload.Player1.BaseMana = 10;
        Play(reload, "GILA_BOSS_48t");
        Check(reload.Player2.Hero.Health == 47 && reload.Player2.AppliedEnchantments
            .Single(e => e.Card.Id == "GILA_BOSS_48e2")[GameTag.TAG_SCRIPT_DATA_NUM_1] == 2,
            "a player-cast copy preserves Infinite Toki's current Health and increments the restored counter");
        Console.WriteLine("PASS M7 mechanic GILA_BOSS_48t GILA_BOSS_48e2: health-preserving reset, authored copy consumption and snapshot counter");
        TimelineWithLethalRewind();
    }

    private static void TimelineWithLethalRewind()
    {
        var config = new GameConfig {
            Player1HeroCard = Cards.FromId("GILA_600h"), Player1StartingHealth = 20,
            Player2HeroCard = Cards.FromId("GILA_BOSS_48h"),
            Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 15).ToList(),
            Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 15).ToList(),
            Player1Loadout = new[] { "GILA_911" },
            StartPlayer = 2, SkipMulligan = true, Shuffle = false, History = true,
        };
        var game = new Game(config);
        game.StartGame();
        TimeResetRules.RequestAlternateTimeline(game.Player2);
        game.Player1.Hero.Damage = game.Player1.Hero.BaseHealth;
        Check(TimeResetRules.TryRestartMatch(game, config), "Timeline and lethal Rewind settle one restart");
        Check(game.State == State.RUNNING && game.Player1.Hero.Health == 20 && !game.Player1.Hero.ToBeDestroyed
            && RunDeckRules.RemovedPassives(game.Player1).Contains("GILA_911"),
            "a simultaneous Timeline and lethal Rewind consume the passive and restart at encounter Health");
    }
}
