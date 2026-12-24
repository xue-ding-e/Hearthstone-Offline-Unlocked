extern alias TransportFixtures;
using System;
using System.Collections.Generic;
using System.Linq;
using PegasusGame;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Tasks.PlayerTasks;
using EngineEntity = SabberStoneCore.Model.Entities.Entity;

internal static partial class Program
{
    private static void CompleteNpcTurn(NativeMatch match, Capture capture)
    {
        int turn = match.Game.Turn;
        double now = match.NpcClock();
        match.NpcClock = () => now;
        match.SynchronousNpc = true;
        var options = capture.Last<AllOptions>(14);
        SendEndTurn(match, capture);
        for (int i = 0; i < 1000 && match.Game.CurrentPlayer == match.Game.Player2; i++)
        {
            now += 100;
            match.TickNpc();
        }
        Check(match.Game.Turn == turn + 2 && match.Game.CurrentPlayer == match.Game.Player1
            && capture.Last<AllOptions>(14).Id != options.Id, "NPC finished its turn and human options resumed");
    }

    private static void RunJaraxxusPlay()
    {
        foreach (string id in new[] { "EX1_323", "CORE_EX1_323" })
        {
            var capture = new Capture();
            var match = new NativeMatch(capture.Send, "warrior", "warrior", 4242) {
                Encounter = new EncounterSpec { PlayerHero = "HERO_07", PlayerDeck = MageRunDeck.Split(',').Append(id).ToArray(),
                    PlayerLoadout = new[] { "LOOTA_846", "LOOTA_803" },
                    NpcHero = "LOOTA_BOSS_18h", NpcDeck = GiantRatDeck.Split(','), FirstPlayer = 1, MissionId = 2663 },
                DebugScenario = DebugScenario.Parse("humanMana=10\nhumanSeat=first")
            };
            match.Start();
            match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());
            var p = match.Game.Player1;
            var source = p.HandZone.SingleOrDefault(c => c.Card.Id == id) ?? Generic.Draw(p, p.DeckZone.Single(c => c.Card.Id == id));
            var options = PublishOptions(match, capture);
            var visible = DeckDiscoverWireState(History(capture, 0))[source.Id];
            Check(visible.Card == (source is Minion ? "VAN_EX1_323" : "CORE_EX1_323")
                && p.ExtraBattlecry && (source is not Minion || source.Cost == 5), $"{id} run actor {visible} totem={p.ExtraBattlecry} cost={source.Cost} type={source.Card.Type}");
            match.SendOption(options.Id, options.Options.FindIndex(o => o.MainOption?.Id == source.Id), 0, -1, source is Minion ? 1 : 0);
            Check(!p.BoardZone.Any(m => m.Id == source.Id) && p.Hero.Card.Id == (source is Minion ? "EX1_323h" : id)
                && p.Hero.HeroPower.Card.Id == "EX1_tk33" && p.Hero.Weapon.Card.Id == "EX1_323w", id + " run hero replacement");
            if (source is Hero)
                Check(History(capture, 0).Count(row => row.HasFullEntity && row.FullEntity.Name == "EX1_323w") == 2,
                    "Battle Totem equips both copies of Blood Fury");
            CompleteNpcTurn(match, capture);
            AdmitFixture("run-jaraxxus", id, p.PlayerId, capture.HistorySnapshots(), match.Game);
            Check(admissionResults.Last().Faults.Count == 0, id + " Dungeon Run native admission");
        }
    }

    private static void AttendantAfterTrade()
    {
        var (capture, match) = ChoiceRetirementMatch(CardClass.DEATHKNIGHT);
        var game = match.Game; var p = game.Player1;
        var attendant = (Minion)EngineEntity.FromCard(p, Cards.FromId("TIME_100"), zone: p.BoardZone);
        var sidekick = (Minion)EngineEntity.FromCard(p, Cards.FromId("RLK_958"), zone: p.BoardZone);
        sidekick.IsExhausted = false;
        var rook = EngineEntity.FromCard(p.Opponent, Cards.FromId("TIME_217"), zone: p.Opponent.BoardZone);
        var held = (Minion)Generic.DrawCard(p, Cards.FromId("CS2_182"));
        var spell = Generic.DrawCard(p, Cards.FromId("CATA_471"));
        var options = PublishOptions(match, capture);
        match.SendOption(options.Id, options.Options.FindIndex(o => o.MainOption?.Id == spell.Id), 0, -1, 0);
        // Keep the intended Battlecry minion when the four-cost summon pool changes.
        var deathrattle = sidekick.AppliedEnchantments.Single(e => e.Card.Id == "CATA_471e");
        var summonPool = OfflineCardPools.Candidates(game, p.HeroClass,
            OfflinePoolFilter.Random(type: CardType.MINION, minCost: 4, maxCost: 4),
            deathrattle.Card.AssetId, PoolDestination.Summon, controller: p);
        Check(summonPool.Any(card => card.Id == "TLC_246"), "Ancient Pterrordax is eligible for Talanji's Deathrattle");
        game.SetRandomSeed(Enumerable.Range(0, 10000).First(seed =>
            summonPool[new Util.DeepCloneableRandom(seed).Next(summonPool.Count)].Id == "TLC_246"));
        options = capture.Last<AllOptions>(14);
        match.SendOption(options.Id, options.Options.FindIndex(o => o.MainOption?.Id == sidekick.Id), rook.Id, -1, 0);
        Check(p.BoardZone.Any(m => m.Card.Id == "TLC_246") && sidekick.Zone == p.GraveyardZone && p.Choice == null,
            "Sidekick trade summons Pterrordax without opening a Battlecry choice");
        int cursor = capture.Packets.Count;
        CompleteNpcTurn(match, capture);
        Check(held.AttackDamage == 5 && held.Health == 6 && History(capture, cursor).Any(r => r.HasShowEntity
            && r.ShowEntity.Name == "TIME_100e" && SnapshotTag(r, GameTag.ATTACHED) == held.Id),
            "Hourglass Attendant hand buff reaches client during turn transition");
    }

    private static void RewindAfterPowerChange()
    {
        foreach (bool imbue in new[] { true, false })
        {
            var (capture, match) = ChoiceRetirementMatch(CardClass.ROGUE);
            var game = match.Game; var p = game.Player1; var old = p.Hero.HeroPower;
            if (imbue) ImbueRules.Imbue(p, p.Hero);
            else new ReplaceHeroPower(Cards.FromId("AT_132_ROGUE")).Process(game, p, p.Hero, null);
            var power = p.Hero.HeroPower;
            var source = imbue ? (IPlayable)power : Generic.DrawCard(p, Cards.FromId("TIME_003"));
            var options = PublishOptions(match, capture);
            match.SendOption(options.Id, options.Options.FindIndex(o => o.MainOption?.Id == source.Id), 0, -1, source is Minion ? 1 : 0);
            var choice = capture.Last<EntityChoices>(17);
            int cursor = capture.Packets.Count;
            match.SendChoices(choice.Id, new List<int> { game.Rewind.RewindEntityId });
            p = game.Player1;
            var rows = History(capture, cursor);
            Check(game.Rewind == null && p.Choice == null && p.Hero.HeroPower.Id == power.Id
                && p.Hero.HeroPower.Card.Id == (imbue ? "END_000p" : "AT_132_ROGUE")
                && rows.Any(r => r.HasFullEntity && r.FullEntity.Entity == power.Id && SnapshotTag(r, GameTag.ZONE) == (int)SabberStoneCore.Enums.Zone.PLAY)
                && game.IdEntityDic[old.Id].Zone == p.SetasideZone, "Rewind restores active and retired power slots");
            Check(!TransportFixtures::TransportInvariants.HeroPowerSlotInvariant.Validate(capture.HistorySnapshots()).Any(), "one active power per slot");
            CompleteNpcTurn(match, capture);
        }
    }

    private static void RewindRetiredBranches()
    {
        var (capture, match) = ChoiceRetirementMatch(CardClass.ROGUE);
        var game = match.Game;
        var npc = game.Player2;
        void Process(PlayerTask task) { InvokeProcess(match, task); FlushFieldHistory(match); }
        Process(EndTurnTask.Any(game.Player1));
        npc.BaseMana = 10;
        foreach (bool hidden in new[] { true, false })
        {
            var claw = Generic.DrawCard(npc, Cards.FromId("EX1_165"));
            var branches = claw.ChooseOnePlayables;
            FlushFieldHistory(match);
            if (hidden)
            {
                Generic.ChangeEntityBlock(npc, claw, Cards.FromId("CS2_182"), true);
                FlushFieldHistory(match);
            }
            int cursor = capture.Packets.Count;
            Process(PlayCardTask.Any(npc, claw, zonePosition: 0, chooseOne: hidden ? -1 : 2));
            if (hidden) continue;
            var rows = History(capture, cursor);
            int play = rows.FindIndex(r => r.HasPowerStart && r.PowerStart.Source == claw.Id
                && r.PowerStart.Type == HistoryBlock.Type.PLAY && r.PowerStart.SubOption == 1);
            int transform = rows.FindIndex(r => r.HasChangeEntity && r.ChangeEntity.Entity == claw.Id);
            Check(play >= 0 && transform > play && rows.Skip(play + 1).Take(transform - play - 1).Any(r => r.HasPowerStart
                && r.PowerStart.Source == claw.Id && r.PowerStart.Type == HistoryBlock.Type.POWER && r.PowerStart.SubOption == 1)
                && branches.All(branch =>
                rows.Take(play).Any(r => r.HasShowEntity && r.ShowEntity.Entity == branch.Id && r.ShowEntity.Name == branch.Card.Id
                    && SnapshotTag(r, GameTag.PARENT_CARD) == claw.Id)
                && rows.Skip(play).Take(transform - play).Any(r => r.HasTagChange && r.TagChange.Entity == branch.Id
                    && r.TagChange.Tag == (int)GameTag.PARENT_CARD && r.TagChange.Value == 0)),
                "NPC Claw reveals both choices before PLAY and detaches them at the transformation");
        }
        Process(EndTurnTask.Any(npc));
        var player = game.Player1;
        var rewind = Generic.DrawCard(player, Cards.FromId("TIME_003"));
        player.BaseMana = 10;
        var options = PublishOptions(match, capture);
        match.SendOption(options.Id, options.Options.FindIndex(o => o.MainOption?.Id == rewind.Id), 0, -1, 1);
        var choice = capture.Last<EntityChoices>(17);
        var baseline = DeckDiscoverWireState(HistoryBefore(capture, options));
        int reset = capture.Packets.Count;
        match.SendChoices(choice.Id, new List<int> { game.Rewind.RewindEntityId });
        var restored = History(capture, reset).Where(r => r.HasFullEntity && game.IdEntityDic.TryGetValue(r.FullEntity.Entity, out var actor)
            && actor.Card.Id is "EX1_165a" or "EX1_165b" && actor.Controller == game.Player2).ToList();
        Check(restored.Count == 4 && restored.Count(r => baseline[r.FullEntity.Entity].Card == "") == 2
            && restored.All(r => r.FullEntity.Name == baseline[r.FullEntity.Entity].Card && SnapshotTag(r, GameTag.PARENT_CARD) == 0
                && (r.FullEntity.Name != "" || SnapshotTag(r, GameTag.CREATOR) == 0)),
            "Rewind checkpoint retired branches: " + string.Join(", ", restored.Select(r => $"{r.FullEntity.Entity} {baseline[r.FullEntity.Entity].Card}->{r.FullEntity.Name} parent={SnapshotTag(r, GameTag.PARENT_CARD)} creator={SnapshotTag(r, GameTag.CREATOR)}")));
    }

    private static void FreezeRegressions()
    {
        RunJaraxxusPlay();
        AttendantAfterTrade();
        RewindAfterPowerChange();
        RewindRetiredBranches();
        Console.WriteLine("PASS Jaraxxus run, Arena trade, Rewind power replacement and NPC Choose One reveal/retirement privacy");
    }
}
