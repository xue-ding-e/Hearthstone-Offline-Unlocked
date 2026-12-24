using System;
using System.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using static Core2026Proof;

// Issue #506: Deadly Arsenal (GIL_537) must reveal the selected weapon from the deck through the shared reveal helper
// (Generic.RevealCardBlock via RevealStackTask), keep the weapon in the deck, keep every other deck card hidden, and deal
// the weapon's Attack plus Spell Damage to all minions; no weapon in the deck means no reveal, no damage and no crash.
internal static class DeadlyArsenalProof
{
    [GroupProof("deadly-arsenal", ProofKind.Cards)]
    internal static void Run()
    {
        var game = DeathKnightC1Proof.NewGame(5, CardClass.WARRIOR); var p = game.Player1;
        foreach (var card in p.DeckZone.ToArray()) { p.DeckZone.Remove(card); p.SetasideZone.Add(card); }
        var here = Summon(p, "CS2_182");
        var there = Summon(p.Opponent, "CS2_182");
        int revealsBefore = RevealBlocks(game);
        Play(game, p, "GIL_537");
        Core2026Proof.Check(RevealBlocks(game) == revealsBefore, "no weapon in the deck reveals nothing");
        Core2026Proof.Check(here.Damage == 0 && there.Damage == 0, "no weapon in the deck deals no damage");

        // Exactly one eligible weapon beside a non-weapon: the weapon is revealed and stays in the deck, the AoE matches its Attack.
        var weapon = (Weapon)Entity.FromCard(p, Cards.FromId("CS2_106"));   // Fiery War Axe, ATK 3
        p.DeckZone.Add(weapon);
        var stowaway = (Minion)Entity.FromCard(p, Cards.FromId("CS2_182"));  // not a weapon: never revealed
        p.DeckZone.Add(stowaway);
        revealsBefore = RevealBlocks(game);
        Play(game, p, "GIL_537");
        Core2026Proof.Check(RevealBlocks(game) == revealsBefore + 1, "one REVEAL_CARD block for the only eligible weapon");
        var reveal = game.PowerHistory.Full.OfType<SabberStoneCore.Kettle.PowerHistoryBlockStart>()
            .Last(b => b.BlockType == BlockType.REVEAL_CARD);
        Core2026Proof.Check(reveal.Target == weapon.Id, "the weapon is revealed, never the minion");
        Core2026Proof.Check(game.PowerHistory.Full.OfType<SabberStoneCore.Kettle.PowerHistoryShowEntity>().Any(s => s.Entity.Id == weapon.Id)
            && game.PowerHistory.Full.OfType<SabberStoneCore.Kettle.PowerHistoryHideEntity>().Any(h => h.EntityID == weapon.Id),
            "the reveal shows and hides the weapon's identity");
        Core2026Proof.Check(!game.PowerHistory.Full.OfType<SabberStoneCore.Kettle.PowerHistoryShowEntity>().Any(s => s.Entity.Id == stowaway.Id),
            "other deck cards stay hidden");
        Core2026Proof.Check(weapon.Zone == p.DeckZone && stowaway.Zone == p.DeckZone, "the revealed weapon and the minion stay in the deck");
        Core2026Proof.Check(here.Damage == weapon.AttackDamage && there.Damage == weapon.AttackDamage,
            "the AoE damage equals the revealed weapon's Attack on both boards");

        // Spell Damage scales the revealed Attack; with two eligible weapons exactly one is revealed and the damage matches the pick.
        var geomancer = Summon(p, "CS2_142");   // Spell Damage +1
        var dagger = (Weapon)Entity.FromCard(p, Cards.FromId("CS2_091"), zone: p.DeckZone);   // Light's Justice, ATK 1
        var freshHere = Summon(p, "CS2_182");   // undamaged targets: Damage accumulates, so the last play hits fresh minions
        var freshThere = Summon(p.Opponent, "CS2_182");
        revealsBefore = RevealBlocks(game);
        Play(game, p, "GIL_537");
        Core2026Proof.Check(RevealBlocks(game) == revealsBefore + 1, "multiple eligible weapons still reveal exactly one");
        var shown = game.PowerHistory.Full.OfType<SabberStoneCore.Kettle.PowerHistoryBlockStart>()
            .Last(b => b.BlockType == BlockType.REVEAL_CARD).Target;
        var picked = (Weapon)game.IdEntityDic[shown];
        Core2026Proof.Check(picked == weapon || picked == dagger, "the reveal picked one of the eligible weapons");
        int expected = picked.AttackDamage + 1;
        Core2026Proof.Check(freshHere.Damage == expected && freshThere.Damage == expected,
            "the AoE damage equals the revealed Attack plus Spell Damage on both boards");
        Core2026Proof.Check(picked.Zone == p.DeckZone, "the revealed weapon is still in the deck");
        Console.WriteLine("PASS Deadly Arsenal: no, one and two weapons, reveal with Show/Hide, attack and Spell Damage damage");
    }

    private static int RevealBlocks(Game game) => game.PowerHistory.Full
        .OfType<SabberStoneCore.Kettle.PowerHistoryBlockStart>().Count(b => b.BlockType == BlockType.REVEAL_CARD);
}
