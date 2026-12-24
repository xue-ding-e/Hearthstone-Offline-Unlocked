using SabberStoneCore.Actions;
using SabberStoneCore.CardSets.Client.Sets;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using static Core2026Proof;
internal static class BashanaRunetotemProof
{
    internal static void Run() => StandardSetsProof.Case("MEND_046", (g, p, id) => {
        var costs = OfflineCardPools.Candidates(g, p.BaseClass, CataclysmPools.NatureSpell(), BashanaRunetotem.DbfId)
            .Select(card => card.Cost).Distinct().ToArray();
        int[] expectedTotals = { 0, costs.Where(cost => cost <= 12).Max(),
            (from first in costs from second in costs where first + second <= 12 select first + second).Max(), 12 };
        int randomEvents = 0;
        void ObserveRandom(object sender, bool happened) { if (happened) randomEvents++; }
        g.RandomHappenedEvent += ObserveRandom;
        for (int slots = 3; slots >= 0; slots--)
        {
            PoolPilotProof.EmptyHand(p);
            if (slots > 0) StandardSetsProof.ClearBoard(g, p);
            for (int i = 0; i < 10 - slots; i++) Add(p, "CS2_120");
            g.SetRandomSeed(7);
            var beforeRoll = g.Random.CaptureState();
            int beforeEvents = randomEvents;
            int beforeTreants = g.IdEntityDic.Values.Count(card => card.Card.Id == "MEND_046t");
            if (slots > 0) Play(g, p, id);
            else
            {
                // A normal play frees a slot, so exercise the Battlecry itself on a full hand.
                var source = p.BoardZone.Single(m => m.Card.Id == id);
                g.TaskQueue.Execute(source.Power.PowerTask, p, source, null);
                g.ProcessTasks();
            }

            Core2026Proof.Check(beforeRoll.Equals(g.Random.CaptureState()) == (slots == 0)
                && randomEvents - beforeEvents == (slots == 0 ? 0 : 1), $"Bashana RNG and notification with {slots} free slots");
            Core2026Proof.Check(g.IdEntityDic.Values.Count(card => card.Card.Id == "MEND_046t") == beforeTreants + slots,
                $"Bashana creates exactly {slots} Treants");
            var treants = p.HandZone.Where(c => c.Card.Id == "MEND_046t").ToArray();
            var spells = treants.Select(t => PayloadRules.Entries(t, 1).Single().Card).ToArray();
            Core2026Proof.Check(treants.Length == slots && treants.All(t => t.Cost == 1
                && ((Minion)t).AttackDamage == 2 && ((Minion)t).Health == 2), $"Bashana fills {slots} free slots");
            Core2026Proof.Check(spells.Sum(c => c.Cost) == expectedTotals[slots] && spells.All(c => c[GameTag.SPELL_SCHOOL] == 4),
                $"Bashana allocates the best Nature spell total ({expectedTotals[slots]}) across {slots} slots");
            if (slots == 3)
            {
                var original = treants[0];
                p.SetasideZone.Add(p.HandZone.Remove(p.HandZone.First(c => c.Card.Id != "MEND_046t")));
                var copy = Generic.Copy(p, p.Hero, original, Zone.HAND);
                g.AuraUpdate();
                Core2026Proof.Check(PayloadRules.Entries(copy, 1).Single().Id != PayloadRules.Entries(original, 1).Single().Id
                    && copy[GameTag.TAG_SCRIPT_DATA_NUM_1] == PayloadRules.Entries(copy, 1).Single().Id
                    && original[GameTag.TAG_SCRIPT_DATA_NUM_1] == PayloadRules.Entries(original, 1).Single().Id,
                    "carved spell copy independent; each Treant references its own carved entity");
            }
        }
        g.RandomHappenedEvent -= ObserveRandom;
        PoolPilotProof.EmptyHand(p);
        var token = Add(p, "MEND_046t"); PayloadRules.StoreCard(token, 1, Cards.FromId("CS2_005"));
        int armor = p.Hero.Armor; PlayEntity(g, p, token);
        Core2026Proof.Check(p.Hero.Armor == armor + 2, "carved token actually casts its stored Claw");
    });
}
