using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using PegasusGame;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using EngineEntity = SabberStoneCore.Model.Entities.Entity;

internal static partial class Program
{
    private static void PublishCardRulesOptions(NativeMatch match) =>
        typeof(NativeMatch).GetMethod("SendHumanOptions", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(match, null);

    [GroupProof("dec20-664", ProofKind.Native)]
    private static void MurmuringOptions()
    {
        NativeMatch.ClockFreeBot = true;
        var (match, capture) = AnimationMatch();
        var p = match.Game.CurrentPlayer;
        var murmuring = EngineEntity.FromCard(p, Cards.FromId("LOOT_517"), zone: p.HandZone);
        var archer = EngineEntity.FromCard(p, Cards.FromId("CS2_189"), zone: p.HandZone);
        FlushFieldHistory(match);
        PublishCardRulesOptions(match);
        var options = capture.Last<AllOptions>(14);
        match.SendOption(options.Id, options.Options.FindIndex(o => o.MainOption?.Id == murmuring.Id), 0, -1, 1);
        var next = capture.Last<AllOptions>(14);
        Check(next.Id != options.Id, "#664 fresh options after Murmuring");
        match.SendOption(next.Id, next.Options.FindIndex(o => o.MainOption?.Id == archer.Id), p.Opponent.Hero.Id, -1, 2);
        Check(p.Opponent.Hero.Damage == 2, "#664 next native option resolves and doubles");
        next = capture.Last<AllOptions>(14);
        match.SendOption(next.Id, next.Options.FindIndex(o => o.Type_ == PegasusGame.Option.Type.END_TURN), 0, -1, 0);
        Check(match.Game.Turn > 1, "#664 native End Turn accepted");
        capture.SerializeAll();
    }

    [GroupProof("dec20-664-replay", ProofKind.Native)]
    private static void MurmuringShudderwockOptions()
    {
        NativeMatch.ClockFreeBot = true;
        var (match, capture) = AnimationMatch();
        var g = match.Game;
        var p = g.CurrentPlayer;
        var doppelgangster = EngineEntity.FromCard(p, Cards.FromId("CFM_668"), zone: p.HandZone);
        var murmuring = EngineEntity.FromCard(p, Cards.FromId("LOOT_517"), zone: p.HandZone);
        var shudderwock = EngineEntity.FromCard(p, Cards.FromId("GIL_820"), zone: p.HandZone);
        var coin = EngineEntity.FromCard(p, Cards.FromId("GAME_005"), zone: p.HandZone);
        shudderwock.Cost = 8;
        FlushFieldHistory(match);
        PublishCardRulesOptions(match);

        SendPlay(doppelgangster, 1);
        Check(p.BoardZone.Count == 3, "#664 native Doppelgangster establishes Battlecry history");
        foreach (var minion in p.BoardZone) minion.ToBeDestroyed = true;
        g.DeathProcessingAndAuraUpdate();
        p.UsedMana = 0;
        FlushFieldHistory(match);
        PublishCardRulesOptions(match);

        SendPlay(murmuring, 1);
        SendPlay(shudderwock, 2);
        Check(p.BoardZone.Count(m => m.Card.Id == "GIL_820") == 5,
            "#664 doubled native replay summons four Shudderwock copies");
        SendPlay(coin, 0);
        Check(coin.Zone == p.GraveyardZone, "#664 native play after Shudderwock resolves");
        var options = capture.Last<AllOptions>(14);
        int turn = g.Turn;
        match.SendOption(options.Id, options.Options.FindIndex(o => o.Type_ == PegasusGame.Option.Type.END_TURN), 0, -1, 0);
        Check(g.Turn > turn, "#664 native End Turn after Shudderwock accepted");
        Check(NativeAdmission.ValidatePackets(capture.HistorySnapshots()
            .Select(packet => (IReadOnlyList<PowerHistoryData>)packet.List)).All(f => f.Rule != "R7"),
            "#664 native Shudderwock drop and copy summons pass R7");
        capture.SerializeAll();

        void SendPlay(IPlayable card, int position)
        {
            var before = capture.Last<AllOptions>(14);
            int index = before.Options.FindIndex(o => o.MainOption?.Id == card.Id);
            Check(index >= 0, "#664 native play offered for " + card.Card.Id);
            match.SendOption(before.Id, index, 0, -1, position);
            Check(capture.Last<AllOptions>(14).Id != before.Id, "#664 fresh native options after " + card.Card.Id);
        }
    }

    [GroupProof("dec20-668", ProofKind.Native)]
    private static void MagneticOptions()
    {
        var (match, capture) = AnimationMatch();
        var p = match.Game.CurrentPlayer;
        var host = (Minion)EngineEntity.FromCard(p, Cards.FromId("GVG_058"), zone: p.BoardZone);
        while (!p.BoardZone.IsFull)
            EngineEntity.FromCard(p, Cards.FromId("CS2_182"), zone: p.BoardZone);
        var magnet = EngineEntity.FromCard(p, Cards.FromId("BOT_548"), zone: p.HandZone);
        var normal = EngineEntity.FromCard(p, Cards.FromId("CS2_182"), zone: p.HandZone);
        FlushFieldHistory(match);
        PublishCardRulesOptions(match);
        var options = capture.Last<AllOptions>(14);
        int index = options.Options.FindIndex(o => o.MainOption?.Id == magnet.Id);
        Check(index >= 0 && options.Options.All(o => o.MainOption?.Id != normal.Id), "#668 native full board offers Magnetic only");
        match.SendOption(options.Id, index, 0, -1, host.ZonePosition + 1);
        Check(magnet.Zone == p.SetasideZone && p.BoardZone.Count == 7 && host.AttackDamage == 5 && host.HasTaunt, "#668 native attachment resolves");
        Check(NativeAdmission.ValidatePackets(capture.HistorySnapshots()
            .Select(packet => (IReadOnlyList<PowerHistoryData>)packet.List)).All(f => f.Rule != "R7"),
            "#668 Magnetic drop pairs with prediction without losing other zone changes");
        capture.SerializeAll();
    }

    [GroupProof("dec20-679", ProofKind.Native)]
    private static void TransformDeathrattleHistory()
    {
        var (match, capture) = AnimationMatch();
        var p = match.Game.CurrentPlayer;
        var victim = EngineEntity.FromCard(p.Opponent, Cards.FromId("CS2_182"), zone: p.Opponent.BoardZone);
        SabberStoneCore.Actions.Generic.AddEnchantmentBlock(match.Game, Cards.FromId("BOT_312e"), victim, victim);
        int attachment = victim.AppliedEnchantments.Single().Id;
        var hex = EngineEntity.FromCard(p, Cards.FromId("EX1_246"), zone: p.HandZone);
        FlushFieldHistory(match);
        int cursor = capture.WirePackets.Count;
        PublishCardRulesOptions(match);
        var options = capture.Last<AllOptions>(14);
        match.SendOption(options.Id, options.Options.FindIndex(o => o.MainOption?.Id == hex.Id), victim.Id, -1, 0);
        var rows = capture.HistorySnapshots(cursor).SelectMany(h => h.List);
        var changed = rows.Single(r => r.HasChangeEntity && r.ChangeEntity.Entity == victim.Id).ChangeEntity;
        Check(changed.Tags.Any(t => t.Name == (int)GameTag.DEATHRATTLE && t.Value == 0),
            "#679 native transform clears stale Deathrattle tag");
        Check(rows.Any(r => r.HasTagChange && r.TagChange.Entity == attachment
            && r.TagChange.Tag == (int)GameTag.ATTACHED && r.TagChange.Value == 0),
            "#679 native transform detaches Deathrattle enchantment");
        capture.SerializeAll();
    }

    [GroupProof("dec20-675", ProofKind.Native)]
    private static void StormbrewerKindredHistory()
    {
        NativeMatch.ClockFreeBot = true;
        var (match, capture) = AnimationMatch();
        var g = match.Game;
        var p = g.CurrentPlayer;
        var first = (Minion)EngineEntity.FromCard(p, Cards.FromId("TLC_107"), zone: p.HandZone);
        var second = (Minion)EngineEntity.FromCard(p, Cards.FromId("TLC_107"), zone: p.HandZone);
        FlushFieldHistory(match);
        PublishCardRulesOptions(match);
        var options = capture.Last<AllOptions>(14);
        match.SendOption(options.Id, options.Options.FindIndex(o => o.MainOption?.Id == first.Id), 0, -1, 1);
        Check(!first.IsRush, "#675 first Stormbrewer has no Kindred");
        options = capture.Last<AllOptions>(14);
        match.SendOption(options.Id, options.Options.FindIndex(o => o.Type_ == PegasusGame.Option.Type.END_TURN), 0, -1, 0);
        if (g.CurrentPlayer != p)
        {
            InvokeProcess(match, SabberStoneCore.Tasks.PlayerTasks.EndTurnTask.Any(g.CurrentPlayer));
            FlushFieldHistory(match);
        }
        p.BaseMana = 10;
        var egg = EngineEntity.FromCard(p.Opponent, Cards.FromId("FP1_007"), zone: p.Opponent.BoardZone);
        FlushFieldHistory(match);
        PublishCardRulesOptions(match);
        options = capture.Last<AllOptions>(14);
        int cursor = capture.WirePackets.Count;
        match.SendOption(options.Id, options.Options.FindIndex(o => o.MainOption?.Id == second.Id), 0, -1, p.BoardZone.SlotCount + 1);
        Check(second.IsRush && !second.IsExhausted, "#675 second Stormbrewer gains live Rush");
        var tags = capture.HistorySnapshots(cursor).SelectMany(packet => packet.List)
            .Where(row => row.HasTagChange && row.TagChange.Entity == second.Id).Select(row => row.TagChange).ToArray();
        Check(tags.Any(tag => tag.Tag == (int)GameTag.RUSH && tag.Value == 1)
            && tags.Any(tag => tag.Tag == (int)GameTag.EXHAUSTED && tag.Value == 0),
            "#675 Rush grant and cleared exhaustion reach native client");
        options = capture.Last<AllOptions>(14);
        int attack = options.Options.FindIndex(o => o.MainOption?.Id == second.Id
            && o.MainOption.Targets.Any(t => t.Id == egg.Id));
        Check(attack >= 0, "#675 native options offer Stormbrewer an immediate attack");
        match.SendOption(options.Id, attack, egg.Id, -1, 0);
        Check(egg.Zone == p.Opponent.GraveyardZone && second.IsExhausted && second.NumAttacksThisTurn == 1,
            "#675/#434 native pre-attack kill spends the Rush attack");
    }

    [GroupProof("dec21-stargazing", ProofKind.Native)]
    private static void StargazingHeroPowerExhaustionSync()
    {
        NativeMatch.ClockFreeBot = true;
        var (match, capture) = AnimationMatch();
        var g = match.Game;
        var p = g.CurrentPlayer;
        var power = p.Hero.HeroPower;
        p.BaseMana = 10;
        p.UsedMana = 0;
        var stargazing = EngineEntity.FromCard(p, Cards.FromId("DALA_736"), zone: p.SetasideZone);
        SabberStoneCore.Model.Entities.Enchantment.GetInstance(p, stargazing, p, Cards.FromId("DALA_736e"));
        g.DeathProcessingAndAuraUpdate();
        FlushFieldHistory(match);
        PublishCardRulesOptions(match);

        var options = capture.Last<AllOptions>(14);
        int hpIdx = options.Options.FindIndex(o => o.MainOption?.Id == power.Id);
        Check(hpIdx >= 0, "Stargazing first Hero Power option available");
        int target = options.Options[hpIdx].MainOption.Targets.FirstOrDefault()?.Id ?? 0;
        int cursor = capture.WirePackets.Count;
        match.SendOption(options.Id, hpIdx, target, -1, 0);

        var firstExhaustTags = capture.HistorySnapshots(cursor).SelectMany(packet => packet.List)
            .Where(row => row.HasTagChange && row.TagChange.Entity == power.Id && row.TagChange.Tag == (int)GameTag.EXHAUSTED)
            .Select(row => row.TagChange.Value).ToArray();
        Check(!power.IsExhausted && firstExhaustTags.Length >= 2 && firstExhaustTags[0] == 1 && firstExhaustTags[firstExhaustTags.Length - 1] == 0,
            "Stargazing 1st Hero Power use emits EXHAUSTED 1->0 so client prediction flips back open: [" + string.Join(",", firstExhaustTags) + "]");

        options = capture.Last<AllOptions>(14);
        hpIdx = options.Options.FindIndex(o => o.MainOption?.Id == power.Id);
        Check(hpIdx >= 0, "Stargazing offers second Hero Power use on the same turn");
        target = options.Options[hpIdx].MainOption.Targets.FirstOrDefault()?.Id ?? 0;
        cursor = capture.WirePackets.Count;
        match.SendOption(options.Id, hpIdx, target, -1, 0);

        var secondExhaustTags = capture.HistorySnapshots(cursor).SelectMany(packet => packet.List)
            .Where(row => row.HasTagChange && row.TagChange.Entity == power.Id && row.TagChange.Tag == (int)GameTag.EXHAUSTED)
            .Select(row => row.TagChange.Value).ToArray();
        Check(power.IsExhausted && secondExhaustTags.Length >= 1 && secondExhaustTags[secondExhaustTags.Length - 1] == 1,
            "Stargazing 2nd Hero Power use leaves EXHAUSTED=1 on engine and wire: [" + string.Join(",", secondExhaustTags) + "]");

        // Guard coverage: if a human Hero Power ends unexhausted without an EXHAUSTED=0 row in the packet,
        // EnsureHeroPowerPredictionSettled appends EXHAUSTED=0 (must match HumanSeat, not entity id 2 vs seat 1).
        var emptyPacket = new PegasusGame.PowerHistory();
        match.EnsureHeroPowerPredictionSettled(emptyPacket, power.Id);
        Check(emptyPacket.List.Count == 0, "prediction guard stays silent when Hero Power is exhausted");

        power.IsExhausted = false;
        match.EnsureHeroPowerPredictionSettled(emptyPacket, power.Id);
        Check(emptyPacket.List.Count == 1 && emptyPacket.List[0].HasTagChange
            && emptyPacket.List[0].TagChange.Entity == power.Id
            && emptyPacket.List[0].TagChange.Tag == (int)GameTag.EXHAUSTED
            && emptyPacket.List[0].TagChange.Value == 0,
            "prediction guard appends EXHAUSTED=0 when an unexhausted human Hero Power lacked a reopen row");

        // No duplicate when EXHAUSTED=0 is already present; never fires for opposing Hero Power.
        match.EnsureHeroPowerPredictionSettled(emptyPacket, power.Id);
        Check(emptyPacket.List.Count == 1, "prediction guard does not duplicate an existing EXHAUSTED=0 row");
        var enemyPower = g.Player2.Hero.HeroPower;
        enemyPower.IsExhausted = false;
        var enemyPacket = new PegasusGame.PowerHistory();
        match.EnsureHeroPowerPredictionSettled(enemyPacket, enemyPower.Id);
        Check(enemyPacket.List.Count == 0, "prediction guard ignores opposing Hero Power");
    }
}
