using SabberStoneCore.Conditions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using static Core2026Proof;

internal static class BreathOfDreamsProof
{
    [GroupProof("breath-of-dreams")]
    internal static void Run()
    {
        var dual = Cards.FromId("BOT_066");
        Core2026Proof.Check(dual.GetRawRace() == Race.MECHANICAL && dual.IsRace(Race.DRAGON),
            "Mechanical Whelp has Dragon as a secondary type");
        foreach (var (held, drawn, ramp) in new[] {
            ("BOT_066", "CS2_182", true), ("CS2_182", "BOT_066", true), ("CS2_182", "CS2_182", false) })
        {
            var game = QuestLifecycleProof.Fixture();
            var owner = game.CurrentPlayer;
            var spell = Add(owner, "DRG_318");
            Add(owner, held);
            var draw = Entity.FromCard(owner, Cards.FromId(drawn), zone: owner.DeckZone);
            owner.BaseMana = 3;
            owner.UsedMana = 0;
            Core2026Proof.Check(game.Process(SabberStoneCore.Tasks.PlayerTasks.PlayCardTask.Spell(owner, spell)),
                "Breath of Dreams can be played");
            Core2026Proof.Check(draw.Zone == owner.HandZone && owner.DragonInHand == ramp,
                "Breath of Dreams draws before checking the hand");
            Core2026Proof.Check(owner.BaseMana == (ramp ? 4 : 3) && owner.RemainingMana == 1,
                "only a held Dragon grants an empty crystal");
        }

        var board = QuestLifecycleProof.Fixture().CurrentPlayer;
        var whelp = Summon(board, "BOT_066");
        Core2026Proof.Check(SelfCondition.IsControllingRace(Race.DRAGON).Eval(whelp),
            "board checks recognize Whelp's secondary Dragon type");

        var skull = QuestLifecycleProof.Fixture();
        var warlock = skull.CurrentPlayer;
        var amalgam = Add(warlock, "CORE_SW_068");
        Core2026Proof.Check(amalgam.Card.IsRace(Race.DEMON) && amalgam.Card.IsRace(Race.MECHANICAL),
            "Mo'arg Forgefiend has Demon and Mech types");
        Play(skull, warlock, "LOOT_420");
        End(skull); End(skull);
        Core2026Proof.Check(amalgam.Zone == warlock.BoardZone, "Skull of the Man'ari recognizes the dual-type Demon");
        Console.WriteLine("PASS dual types: Breath of Dreams, board race checks and Skull of the Man'ari");
    }
}
