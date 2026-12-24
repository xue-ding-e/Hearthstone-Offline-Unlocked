using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using PegasusGame;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using EngineEntity = SabberStoneCore.Model.Entities.Entity;

internal static partial class Program
{
    [GroupProof("taught-spell-target", ProofKind.Native)]
    private static void TaughtSpellTargetHistory()
    {
        foreach (string id in new[] { "MEND_046t", "TIME_704t" })
        foreach (bool bot in new[] { false, true })
        {
            var (match, capture) = AnimationMatch(botTurn: bot);
            var g = match.Game; var p = g.CurrentPlayer;
            foreach (var old in p.HandZone.ToArray()) p.SetasideZone.Add(p.HandZone.Remove(old));
            var friendly = EngineEntity.FromCard(p, Cards.FromId("CS2_182"), zone: p.BoardZone);
            var chosen = EngineEntity.FromCard(p.Opponent, Cards.FromId("CS2_182"), zone: p.Opponent.BoardZone);
            var token = EngineEntity.FromCard(p, Cards.FromId(id), zone: p.HandZone);
            var taught = PayloadRules.StoreCard(token, 1, Cards.FromId("EX1_246"), PayloadPolicy.Copy | PayloadPolicy.Silence | PayloadPolicy.ShowOwner);
            token[GameTag.TAG_SCRIPT_DATA_NUM_1] = taught.Id;
            FlushFieldHistory(match);
            int cursor = capture.WirePackets.Count;
            var task = p.Options().FirstOrDefault(t => t.Source?.Id == token.Id && t.Target?.Id == chosen.Id);
            Check(task != null, id + " NPC/human options choose carved Hex target");
            if (bot) InvokeProcess(match, task);
            else
            {
                typeof(NativeMatch).GetMethod("SendHumanOptions", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(match, null);
                var options = capture.Last<AllOptions>(14);
                int index = options.Options.FindIndex(o => o.MainOption?.Id == token.Id);
                Check(index >= 0 && options.Options[index].MainOption.Targets.Select(t => t.Id).ToHashSet()
                    .SetEquals(new[] { friendly.Id, chosen.Id }), id + " native options carry exactly carved spell targets");
                match.SendOption(options.Id, index, chosen.Id, -1, 1);
            }
            FlushFieldHistory(match);
            Check(chosen.Card.Id == "hexfrog" && friendly.Card.Id == "CS2_182", id + " native chosen Hex resolves");
            var cast = p.GraveyardZone.Single(c => c.Card.Id == "EX1_246");
            var wire = capture.HistorySnapshots(cursor).SelectMany(h => h.List).ToArray();
            Check(wire.Any(e => SnapshotEntity(e) == cast.Id && SnapshotTag(e, GameTag.CARD_TARGET) == chosen.Id)
                || wire.Any(e => e.HasTagChange && e.TagChange.Entity == cast.Id
                    && e.TagChange.Tag == (int)GameTag.CARD_TARGET && e.TagChange.Value == chosen.Id),
                id + " cast Hex CARD_TARGET reaches serialized wire for " + (bot ? "NPC" : "human"));
            capture.SerializeAll();
        }
        foreach (bool orca in new[] { true, false })
        {
            var (match, capture) = AnimationMatch();
            var g = match.Game; var p = g.Player1;
            var treant = EngineEntity.FromCard(p, Cards.FromId("MEND_046t"), zone: p.HandZone);
            var carved = PayloadRules.StoreCard(treant, 1, Cards.FromId("CORE_TSC_650"),
                PayloadPolicy.Copy | PayloadPolicy.Silence | PayloadPolicy.ShowOwner);
            treant[GameTag.TAG_SCRIPT_DATA_NUM_1] = carved.Id;
            FlushFieldHistory(match);
            InvokeProcess(match, PlayCardTask.Any(p, treant));
            FlushFieldHistory(match);
            Check(p.Choice != null && p.BoardZone.Count == 1, "carved spell waits for an answer");
            typeof(NativeMatch).GetMethod("SendHumanChoice", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(match, null);
            var choice = capture.Last<EntityChoices>(17);
            Check(choice.Entities.Select(id => g.IdEntityDic[id].Card.Id).SequenceEqual(new[] { "TSC_650a", "TSC_650d" }),
                "native Treant picker names the Orca and Otters options");
            match.SendChoices(choice.Id, new List<int> { choice.Entities[orca ? 0 : 1] });
            Check(p.Choice == null && p.BoardZone.Count(m => m.Card.Id == (orca ? "TSC_650t" : "TSC_650t4")) == (orca ? 1 : 6),
                "native chosen Flipper Friends branch resolves");
            var faults = NativeAdmission.ValidatePackets(capture.HistorySnapshots().Select(packet =>
                (IReadOnlyList<PowerHistoryData>)packet.List));
            Check(faults.Count == 0, "carved Choose One admission: " + string.Join("; ", faults));
        }
        foreach (bool populated in new[] { false, true })
        foreach (bool damage in new[] { false, true })
            CarvedLivingRoots(populated, damage);
        Console.WriteLine("PASS taught spell native options: Treant/Pupil chosen Hex, carved Living Roots damage and Saplings on empty/populated boards");
    }

    private static void CarvedLivingRoots(bool populated, bool damage)
    {
        var (match, capture) = AnimationMatch();
        var g = match.Game;
        var p = g.Player1;
        ICharacter target = p.Opponent.Hero;
        IPlayable elusive = null;
        if (populated)
        {
            elusive = EngineEntity.FromCard(p.Opponent, Cards.FromId("EDR_471"), zone: p.Opponent.BoardZone);
            target = (ICharacter)EngineEntity.FromCard(p.Opponent, Cards.FromId("CS2_182"), zone: p.Opponent.BoardZone);
        }
        int before = target.Health;
        var treant = EngineEntity.FromCard(p, Cards.FromId("MEND_046t"), zone: p.HandZone);
        var roots = PayloadRules.StoreCard(treant, 1, Cards.FromId("CORE_AT_037"),
            PayloadPolicy.Copy | PayloadPolicy.Silence | PayloadPolicy.ShowOwner);
        treant[GameTag.TAG_SCRIPT_DATA_NUM_1] = roots.Id;
        FlushFieldHistory(match);
        typeof(NativeMatch).GetMethod("SendHumanOptions", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(match, null);
        var options = capture.Last<AllOptions>(14);
        int index = options.Options.FindIndex(o => o.MainOption?.Id == treant.Id);
        Check(index >= 0 && options.Options[index].MainOption.Targets.Count == 0, "carved Living Roots drops without an arrow");
        int cursor = capture.WirePackets.Count;
        match.SendOption(options.Id, index, 0, -1, 1);
        var branch = capture.Last<EntityChoices>(17);
        int pick = branch.Entities.Single(id => g.IdEntityDic[id].Card.Id == (damage ? "AT_037a" : "AT_037b"));
        match.SendChoices(branch.Id, new List<int> { pick });
        if (damage)
        {
            var arrow = capture.Last<EntityChoices>(17);
            Check(p.Choice?.ChoiceType == SabberStoneCore.Enums.ChoiceType.TARGET && arrow.Entities.Contains(target.Id)
                && (elusive == null || !arrow.Entities.Contains(elusive.Id)),
                "damage branch offers chosen character");
            var restored = SabberStoneCore.Model.Game.LoadSnapshot(g.SaveSnapshot());
            Check(restored.Player1.Choice.Choices.SequenceEqual(p.Choice.Choices), "pending damage targets survive snapshot");
            match.SendChoices(arrow.Id, new List<int> { target.Id });
        }
        Check(p.Choice == null && p.BoardZone.Count(m => m.Card.Id == "AT_037t") == (damage ? 0 : 2)
            && target.Health == before - (damage ? 2 : 0), "only selected Living Roots branch resolves");
        var cast = p.GraveyardZone.Single(c => c.Card.Id == "CORE_AT_037");
        var rows = capture.HistorySnapshots(cursor).SelectMany(packet => packet.List).ToArray();
        var recorded = rows.Where(row => SnapshotEntity(row) == cast.Id)
            .Select(row => SnapshotTag(row, GameTag.CARD_TARGET))
            .Concat(rows.Where(row => row.HasTagChange && row.TagChange.Entity == cast.Id && row.TagChange.Tag == (int)GameTag.CARD_TARGET)
                .Select(row => row.TagChange.Value)).Where(id => id > 0).Distinct().ToArray();
        Check(cast.CardTarget == (damage ? target.Id : 0) && recorded.SequenceEqual(damage ? new[] { target.Id } : Array.Empty<int>()),
            "only damage records a CARD_TARGET on engine and wire");
        var faults = NativeAdmission.ValidatePackets(capture.HistorySnapshots().Select(packet => (IReadOnlyList<PowerHistoryData>)packet.List));
        Check(faults.Count == 0, "carved Living Roots admission: " + string.Join("; ", faults));
    }

}
