using System;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using EngineEntity = SabberStoneCore.Model.Entities.Entity;
using EngineZone = SabberStoneCore.Enums.Zone;

internal static partial class Program
{
    [GroupProof("dormant-copy-native", ProofKind.Native)]
    private static void DormantCopyHistory()
    {
        foreach (bool bot in new[] { false, true })
        foreach (bool hookAvailable in new[] { false, true })
        {
            var (match, capture) = AnimationMatch(botTurn: bot);
            match.NativeDormantFullInitialization = hookAvailable;
            var owner = match.Game.CurrentPlayer;
            owner.BaseMana = 10; owner.UsedMana = 0;
            var source = (Minion)Generic.DrawCard(owner, Cards.FromId("EDR_469"));
            InvokeProcess(match, PlayCardTask.Minion(owner, source));
            Check(source.IsDormant, "Dormant copy source sleeps");
            source.HasTaunt = true;
            FlushFieldHistory(match);
            int cursor = capture.Packets.Count;
            var copy = (Minion)Generic.Copy(owner, owner.Hero, source, SabberStoneCore.Enums.Zone.PLAY);
            FlushFieldHistory(match);
            var rows = capture.HistorySnapshots(cursor).SelectMany(p => p.List).ToList();
            CheckDormantFull(rows, copy, hookAvailable, "copied sleeper");
            Check(NativeAdmission.ValidatePackets(capture.HistorySnapshots()
                .Select(p => (System.Collections.Generic.IReadOnlyList<PegasusGame.PowerHistoryData>)p.List)).Count == 0,
                "Dormant copy native admission");
            capture.SerializeAll();
        }
        Console.WriteLine("PASS Dormant copy entering visuals for both owners with and without the FULL hook");
    }

    private static void CheckDormantFull(System.Collections.Generic.List<PegasusGame.PowerHistoryData> rows, Minion minion,
        bool hookAvailable, string label)
    {
        var full = rows.Single(r => r.HasFullEntity && r.FullEntity.Entity == minion.Id);
        Check(SnapshotTag(full, GameTag.ZONE) == (int)EngineZone.PLAY, label + " FULL has board position");
        foreach (var tag in new[] { GameTag.DORMANT, GameTag.DORMANT_VISUAL, GameTag.UNTOUCHABLE })
        {
            int delta = rows.FindIndex(r => r.HasTagChange && r.TagChange.Entity == minion.Id
                && r.TagChange.Tag == (int)tag && r.TagChange.Value == 1);
            Check(hookAvailable ? SnapshotTag(full, tag) == 1 && delta == -1 : delta > rows.IndexOf(full),
                label + " " + tag + " follows Dormant actor hook availability");
        }
        if (hookAvailable) Check(SnapshotTag(full, GameTag.TAUNT) == 0, label + " FULL hides Taunt while Dormant");
    }

    private static void DormantEntryHistory()
    {
        foreach (bool bot in new[] { false, true })
        foreach (bool hookAvailable in new[] { false, true })
        {
            var (match, capture) = AnimationMatch(bot);
            match.NativeDormantFullInitialization = hookAvailable;
            var game = match.Game;
            var owner = game.CurrentPlayer;
            var minion = (Minion)Generic.DrawCard(owner, Cards.FromId(bot ? "TLC_253" : "EDR_979"));
            minion.HasTaunt = true;
            FlushFieldHistory(match);
            int cursor = capture.Packets.Count;
            if (bot)
            {
                InvokeProcess(match, PlayCardTask.Any(owner, minion, zonePosition: 0));
                FlushFieldHistory(match);
            }
            else
            {
                SendCardOption(match, capture, minion.Id);
                game.PowerHistory.Last.Clear();
            }
            var rows = History(capture, cursor);
            int Delta(GameTag tag, int value) => rows.FindIndex(r => r.HasTagChange && r.TagChange.Entity == minion.Id
                && r.TagChange.Tag == (int)tag && r.TagChange.Value == value);
            int enter = Delta(GameTag.ZONE, (int)EngineZone.PLAY);
            Check(enter >= 0 && new[] { GameTag.DORMANT, GameTag.DORMANT_VISUAL, GameTag.UNTOUCHABLE }
                .All(tag => Delta(tag, 1) >= 0 && Delta(tag, 1) < enter), "sleep tags precede played minion entry");
            Check(rows.Count(r => r.HasTagChange && r.TagChange.Entity == minion.Id
                && r.TagChange.Tag == (int)GameTag.DORMANT && r.TagChange.Value == 1) == 1, "one Dormant transition");
            Check(Delta(GameTag.TAUNT, 0) >= 0 && Delta(GameTag.TAUNT, 0) < enter, "Dormant entry clears Taunt");
            CheckPlayAdmission(capture, "Dormant entry");

            cursor = capture.Packets.Count;
            Check(DormantRules.Awaken(minion), "fixture awakens");
            FlushFieldHistory(match);
            rows = History(capture, cursor);
            Check(Delta(GameTag.UNTOUCHABLE, 0) >= 0 && Delta(GameTag.TAUNT, 1) > Delta(GameTag.UNTOUCHABLE, 0),
                "Taunt frame restored after UNTOUCHABLE clears");

            cursor = capture.Packets.Count;
            var summoned = (Minion)EngineEntity.FromCard(owner, Cards.FromId("EDR_979"), zone: owner.BoardZone);
            var pending = (Minion)EngineEntity.FromCard(owner, Cards.FromId("CS2_231"));
            DormantRules.MarkPending(pending, 2, "EDR_979e");
            Generic.SummonBlock(game, pending, -1, summoned);
            FlushFieldHistory(match);
            rows = History(capture, cursor);
            CheckDormantFull(rows, summoned, hookAvailable, "effect summon");
            CheckDormantFull(rows, pending, hookAvailable, "generated sleeper");
            capture.SerializeAll();
        }
        Console.WriteLine("PASS Dormant play, predicted slot, effect/pending summons and Taunt wake, both seats");
    }
}
