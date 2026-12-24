using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using static Core2026Proof;
using static DiscoverRealProof;

internal static class HellraiserProof
{
    internal static void Run() => StandardSetsProof.Case("JAIL_734", Unpinned_RealDeckDraw);
    private static void Unpinned_RealDeckDraw(Game g, Controller p, string id)
    {
        var deck = Deck(p, "CS2_182", "CS2_182");
        deck[0].Cost = 2; deck[1].Cost = 5;
        foreach (var minion in deck.Cast<Minion>()) { minion.AttackDamage = 9; minion.BaseHealth = 10; minion.HasTaunt = true; }
        var source = (Minion)Play(g, p, id);
        Assert(source.Zone == p.BoardZone && !source.HasTaunt && source[GameTag.TAUNT] == 0,
            "played Hellraiser has no Taunt");
        Assert(Offers(g).Length == 1, "one distinct deck offer");
        int proxy = Offers(g)[0].Id, bound = Bound(Offers(g)[0]), cost = g.IdEntityDic[bound].Cost;
        Assert(Offers(g)[0].Cost == cost, "real deck offer displays bound entity's modified Cost");
        Assert(Offers(g)[0] is Minion shown && shown.AttackDamage == 9 && shown.BaseHealth == 10 && shown.HasTaunt,
            "real offer displays persistent stats and keywords");
        Saved(g, next => {
            Answer(next, proxy);
            Assert(next.IdEntityDic[bound].Zone == next.Player1.HandZone && next.IdEntityDic[bound].Cost == cost,
                "Unpinned deck entity retains its persistent cost");
            Assert(next.IdEntityDic[bound] is Minion actual && actual.AttackDamage == 9 && actual.BaseHealth == 10 && actual.HasTaunt,
                "chosen original retains deck stats and keywords");
        });
        Deck(p);
        var empty = (Minion)Play(g, p, id);
        Assert(empty.AttackDamage == 6 && empty.Health == 6 && !empty.HasTaunt && p.Choice == null,
            "empty deck gives Hellraiser +4/+4 without Taunt, fatigue or a prompt");
        empty.Silence();
        Assert(empty.AttackDamage == 2 && empty.Health == 2, "Silence removes the +4/+4 buff");
        var summoned = Summon(p, id);
        Assert(summoned.Zone == p.BoardZone && !summoned.HasTaunt && summoned[GameTag.TAUNT] == 0,
            "summoned Hellraiser has no Taunt");
    }
}
