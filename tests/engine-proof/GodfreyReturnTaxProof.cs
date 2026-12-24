using SabberStoneCore.Actions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using static Core2026Proof;

internal static class GodfreyReturnTaxProof
{
    [GroupProof("godfrey-return-tax")]
    internal static void Run()
    {
        var game = QuestLifecycleProof.Fixture();
        var owner = game.CurrentPlayer;
        var enemy = owner.Opponent;
        Enchantment.GetInstance(owner, owner.Hero, owner, Cards.FromId("JAIL_509e"));
        var ordinary = Add(owner, "ICC_055");
        while (!owner.HandZone.IsFull) Add(owner, "CS2_182");
        var returned = (Playable)Entity.FromCard(owner, Cards.FromId("ICC_055"), zone: owner.DeckZone);
        Generic.Draw(owner, returned);
        Core2026Proof.Check(returned.Zone == owner.SetasideZone, "overdraw retained by Godfrey");
        owner.SetasideZone.Add(owner.HandZone.Remove(owner.HandZone.Last()));
        // Backlog delivery must work without the Staff of Trickery enchantment's effect.
        var staffEnchant = Cards.FromId("JAIL_875e");
        var staffPower = staffEnchant.Power;
        try
        {
            staffEnchant.Power = null;
            DrawReplacementRules.DeliverBacklog(owner);
        }
        finally
        {
            staffEnchant.Power = staffPower;
        }
        Core2026Proof.Check(returned.Zone == owner.HandZone && returned.Cost == 1 && ordinary.Cost == 2,
            "Godfrey's discount applies only to the returned Drain Soul");
        Core2026Proof.Check(returned._costManager?.PersistentOperations().Contains((EffectOperator.SUB, 1)) == true,
            "Godfrey records a subtractive cost enchantment on the returned card");

        End(game);
        Play(game, enemy, "CORE_SCH_713");
        var target = Summon(enemy, "CS2_182");
        End(game);
        Core2026Proof.Check(returned.Cost == 2 && ordinary.Cost == 3, "Cult Neophyte taxes both copies");
        var payment = Game.LoadSnapshot(game.SaveSnapshot());
        PlayEntity(payment, payment.CurrentPlayer, payment.IdEntityDic[returned.Id], (Minion)payment.IdEntityDic[target.Id]);
        Core2026Proof.Check(payment.CurrentPlayer.UsedMana == 2, "restored returned Drain Soul pays the taxed cost");
        End(game);
        Core2026Proof.Check(returned.Cost == 1 && ordinary.Cost == 2, "tax expires while Godfrey's discount persists");
        Console.WriteLine("PASS Godfrey return discount stacks with Cult Neophyte and survives snapshot/expiry");
    }
}
