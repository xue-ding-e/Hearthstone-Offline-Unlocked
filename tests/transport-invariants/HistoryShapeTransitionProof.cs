using PegasusGame;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Tasks.PlayerTasks;

namespace TransportInvariants;
using Zone = SabberStoneCore.Enums.Zone;

// Each positive witness is paired with a malformed stream. None changes the reviewed baseline.
internal static partial class HistoryShapeProof
{
    internal static void Transitions()
    {
        foreach (string fault in new[] { "", "weapon", "amount", "mutation", "target" })
        {
            var s = Seed();
            Feed(s, Full(20, fault == "weapon" ? "CS2_106" : "CORE_BT_781", CardType.WEAPON),
                TC(12, GameTag.WEAPON, 20), Start(3, 10, 12));
            for (int i = 1; i <= 2; ++i)
                Feed(s, Meta(HistoryMeta.Type.TARGET, 10, fault == "target" ? 11 : 12),
                    Meta(HistoryMeta.Type.DAMAGE, fault == "amount" ? 2 : 1, 20),
                    TC(20, GameTag.DAMAGE, fault == "mutation" ? 3 : i));
            Feed(s, End());
            Check(s.Findings.Any(f => f.Rule == "TARGET_META") == (fault != ""),
                "hero target and two distinct durability charges " + fault);
        }
        foreach (string fault in new[] { "", "counter", "owner", "handover", "unrelated" })
        {
            var s = Seed();
            var original = Full(12, "HERO_01", CardType.HERO);
            original.FullEntity.Tags.Add(new() { Name = (int)GameTag.FATIGUE, Value = 2 });
            Feed(s, original, TC(2, GameTag.HERO_ENTITY, 12),
                Full(20, "CORE_EX1_323", CardType.HERO, Zone.HAND, fault == "owner" ? 2 : 1),
                Start(7, fault == "unrelated" ? 10 : 20, 0), TC(20, GameTag.ZONE, (int)Zone.PLAY),
                TC(20, GameTag.FATIGUE, fault == "counter" ? 3 : 2), TC(12, GameTag.ZONE, (int)Zone.SETASIDE),
                Start(5, 2, 0), End(), TC(2, GameTag.HERO_ENTITY, fault == "handover" ? 13 : 20), End());
            Check(s.Findings.Any(f => f.Rule == "FATIGUE_BLOCK") == (fault != ""), "fatigue inheritance " + fault);
        }
        foreach (var (before, after) in new[] { ("CATA_615", "CATA_615t"), ("BE_781", "BE_781t8") })
        foreach (string fault in new[] { "", "new", "value", "owner" })
        {
            var s = Seed();
            var held = Full(21, before, zone: Zone.HAND);
            held.FullEntity.Tags.Add(new() { Name = (int)GameTag.ATK, Value = Cards.FromId(before).ATK + 2 });
            var enchant = Full(22, "CS2_009e", CardType.ENCHANTMENT);
            enchant.FullEntity.Tags.Add(new() { Name = (int)GameTag.ATTACHED, Value = 21 });
            Feed(s, held);
            if (fault != "new") Feed(s, enchant);
            var changed = Full(21, after, zone: Zone.HAND, owner: fault == "owner" ? 2 : 1).FullEntity;
            changed.Tags.Add(new() { Name = (int)GameTag.ATK, Value = Cards.FromId(after).ATK });
            Feed(s, Start(3, 10, 0), new PowerHistoryData { ChangeEntity = changed });
            if (fault == "new") Feed(s, enchant);
            Feed(s, TC(21, GameTag.ATK, Cards.FromId(after).ATK + (fault == "value" ? 3 : 2)), End());
            Check(s.Findings.Any(f => f.Rule == "HAND_BUFF_FX") == (fault != ""), "held form " + after + " " + fault);
        }
        foreach (int value in new[] { 1, 2, 3 })
        {
            var s = Seed();
            Feed(s, TC(12, GameTag.ARMOR, 1), Start(3, 10, 12));
            var hit = Hit(amount: 1);
            hit.Victim = 12;
            hit.ReplacedHealth = 1;
            s.RecordMutation(12, GameTag.ARMOR, 0, hit);
            Feed(s, Meta(HistoryMeta.Type.TARGET, 10, 12), Meta(HistoryMeta.Type.DAMAGE, value, 12),
                TC(12, GameTag.ARMOR, 0), End());
            Check(s.Findings.Any(f => f.Rule == "DAMAGE_META_AMOUNT") == (value != 2),
                "armor plus replaced health must match the entire amount " + value);
        }
        var actual = new Fixture(CardClass.MAGE);
        var owner = actual.Player;
        var fire = Generic.DrawCard(owner, Cards.FromId("CS2_029"));
        var spell = Generic.DrawCard(owner, Cards.FromId("FIR_910"));
        actual.Ready("fire-discard-repeat");
        int damage = owner.Opponent.Hero.Damage;
        actual.Act(PlayCardTask.SpellTarget(owner, spell, owner.Opponent.Hero));
        actual.Session.History.Finish();
        Check(fire.Zone == owner.GraveyardZone && owner.Opponent.Hero.Damage == damage + 6 &&
            !actual.Session.History.Findings.Any(f => f.Severity == "error"), "separate impacts around a Fire discard");
        var missing = Seed();
        Feed(missing, Full(20, "FIR_910", CardType.SPELL), Start(3, 20, 11),
            Meta(HistoryMeta.Type.TARGET, 20, 11), Meta(HistoryMeta.Type.DAMAGE, 3, 11), TC(11, GameTag.DAMAGE, 8),
            Start(3, 20, 11), Meta(HistoryMeta.Type.TARGET, 20, 11), Meta(HistoryMeta.Type.DAMAGE, 3, 11),
            TC(11, GameTag.DAMAGE, 11), End(), End());
        missing.Finish();
        Check(Splits(missing).Length > 0, "same name and two hits without a discard must still fail");
        Console.WriteLine("PASS history transitions: weapon, fatigue, retained forms, replaced health and Fire discard");
    }
}
