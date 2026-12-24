using PegasusGame;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Tasks.PlayerTasks;

namespace TransportInvariants;

internal static partial class HistoryShapeProof
{
    // Three history shapes whose validity depends on the surrounding effect and the observed transitions:
    //  - Onyxia: the hero takes 5 damage, 2 absorbed by Armor and the other 3 replaced by +3 Health, while the DAMAGE metadata
    //    keeps the full 5;
    //  - Genn: a held card transforms and its earlier +2/+2 layer is restored (not a fresh buff);
    //  - Rewind: FATIGUE going back to 0 inside a GAME_RESET block is restoration, not a fatigue draw.
    // Each has a negative control (wrong amount, no reset block, ordinary buff) so the exemptions cannot hide real corruption.
    internal static void DebtShapes()
    {
        ExemptionConditionStreams();
        var f = new Fixture(CardClass.WARRIOR); var p = f.Player;
        f.Summon(p, "CATA_155");
        var victim = f.Summon(p.Opponent, "CAP_806");
        victim[GameTag.ATK] = 5;
        p.Hero[GameTag.ATK] = 1; p.Hero.Armor = 2;
        f.Ready("onyxia-health-replacement");
        int before = p.Hero.BaseHealth;
        int firstPacket = f.Session.Packets.Count;
        f.Act(HeroAttackTask.Any(p, victim));
        f.Session.History.Finish();
        var damageRows = f.Session.Packets.Skip(firstPacket).Where(packet => packet.Id == 19).SelectMany(packet =>
        {
            using var bytes = new MemoryStream(Convert.FromBase64String(packet.Base64));
            var history = new PegasusGame.PowerHistory();
            history.Deserialize(bytes);
            return history.List.Where(row => row.HasMetaData && row.MetaData.Type == HistoryMeta.Type.DAMAGE &&
                row.MetaData.Info.SequenceEqual(new[] { p.Hero.Id })).Select(row => row.MetaData.Data);
        }).ToArray();
        Check(p.Hero.BaseHealth == before + 3 && p.Hero.Armor == 0 && damageRows.SequenceEqual(new[] { 5 }) &&
            !f.Session.History.Findings.Any(item => item.Rule is "DAMAGE_META" or "DAMAGE_META_AMOUNT"),
            "Onyxia must publish the whole five damage with three replaced health and two armor");
        foreach (int amount in new[] { 2, 4, 5, 6 })
        {
            var shape = Seed();
            Feed(shape, TC(12, GameTag.ARMOR, 2), Start(1, 12, 15));
            var hit = Hit(source: 15, amount: 2); hit.Victim = 12; hit.ReplacedHealth = 3;
            shape.RecordMutation(12, GameTag.ARMOR, 0, hit);
            Feed(shape, Meta(HistoryMeta.Type.DAMAGE, amount, 12), TC(12, GameTag.ARMOR, 0), End());
            shape.Finish();
            var damage = HistoryShapeReport.Bucket(shape.Findings, "DAMAGE_META_AMOUNT", "HERO_01");
            Check(amount == 5 ? damage.Count == 0 : damage.Count == 1 &&
                HistoryShapeReport.Classify(new[] { damage }, HistoryShapeReport.LoadBaseline(), false).Fresh.Length == 1,
                "replacement accepts only Armor loss plus replaced Health, got " + amount);
        }
        foreach (bool reset in new[] { false, true })
        {
            var shape = Seed();
            Feed(shape, Full(10, "TIME_004"), TC(12, GameTag.FATIGUE, 1));
            shape.Findings.Clear();
            Feed(shape, Start(reset ? 11 : 3, 10, 0), new PowerHistoryData {
                ResetGame = new() { SourceIsRewind = true }
            }, TC(12, GameTag.FATIGUE, 0), End());
            shape.Finish();
            var fatigue = HistoryShapeReport.Bucket(shape.Findings, "FATIGUE_BLOCK", "TIME_004");
            Check(fatigue.Count == 1 && (HistoryShapeReport.Classify(new[] { fatigue }, HistoryShapeReport.LoadBaseline(), false).Fresh.Length == 0) == reset,
                "FATIGUE restoration accepted only inside actual Rewind reset block=" + reset);
        }
        Console.WriteLine("PASS transport debt shapes: retained hand layers, Onyxia replacement, Rewind fatigue; ordinary corruption rejected");
    }
}
