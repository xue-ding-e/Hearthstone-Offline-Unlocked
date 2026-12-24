using System;
using System.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using static Core2026Proof;

// Issue #506: Dragon's Fury (LOOT_172) must reveal the selected spell from the deck through the shared reveal helper
// (Generic.RevealCardBlock via RevealStackTask), keep the spell in the deck, keep every other deck card hidden, and deal
// the revealed spell's Cost plus Spell Damage to all minions; no eligible spell means no reveal and no damage.
internal static class DragonsFuryProof
{
    [GroupProof("dragons-fury", ProofKind.Cards)]
    internal static void Run()
    {
        var game = DeathKnightC1Proof.NewGame(5, CardClass.MAGE); var p = game.Player1;
        foreach (var card in p.DeckZone.ToArray()) { p.DeckZone.Remove(card); p.SetasideZone.Add(card); }
        var here = Summon(p, "CS2_182");
        var there = Summon(p.Opponent, "CS2_182");
        int revealsBefore = RevealBlocks(game);
        Play(game, p, "LOOT_172");
        Core2026Proof.Check(RevealBlocks(game) == revealsBefore, "no spell in the deck reveals nothing");
        Core2026Proof.Check(here.Damage == 0 && there.Damage == 0, "no spell in the deck deals no damage");

        // Exactly one eligible spell beside a non-spell: the spell is revealed and stays in the deck, the AoE matches its Cost.
        var spell = (Spell)Entity.FromCard(p, Cards.FromId("CS2_029"));   // Fireball, Cost 4
        p.DeckZone.Add(spell);
        var stowaway = (Minion)Entity.FromCard(p, Cards.FromId("CS2_182"));  // not a spell: never revealed
        p.DeckZone.Add(stowaway);
        revealsBefore = RevealBlocks(game);
        Play(game, p, "LOOT_172");
        Core2026Proof.Check(RevealBlocks(game) == revealsBefore + 1, "one REVEAL_CARD block for the only eligible spell");
        var reveal = game.PowerHistory.Full.OfType<SabberStoneCore.Kettle.PowerHistoryBlockStart>()
            .Last(b => b.BlockType == BlockType.REVEAL_CARD);
        Core2026Proof.Check(reveal.Target == spell.Id, "the spell is revealed, never the minion");
        Core2026Proof.Check(game.PowerHistory.Full.OfType<SabberStoneCore.Kettle.PowerHistoryShowEntity>().Any(s => s.Entity.Id == spell.Id)
            && game.PowerHistory.Full.OfType<SabberStoneCore.Kettle.PowerHistoryHideEntity>().Any(h => h.EntityID == spell.Id),
            "the reveal shows and hides the spell's identity");
        Core2026Proof.Check(!game.PowerHistory.Full.OfType<SabberStoneCore.Kettle.PowerHistoryShowEntity>().Any(s => s.Entity.Id == stowaway.Id),
            "other deck cards stay hidden");
        Core2026Proof.Check(spell.Zone == p.DeckZone && stowaway.Zone == p.DeckZone, "the revealed spell and the minion stay in the deck");
        Core2026Proof.Check(here.Damage == spell.Cost && there.Damage == spell.Cost,
            "the AoE damage equals the revealed spell's Cost on both boards");

        // Spell Damage scales the revealed Cost; with two eligible spells exactly one is revealed and the damage matches the pick.
        var geomancer = Summon(p, "CS2_142");   // Spell Damage +1
        var cheap = (Spell)Entity.FromCard(p, Cards.FromId("CS2_023"), zone: p.DeckZone);   // Arcane Intellect, Cost 3
        var freshHere = Summon(p, "CS2_182");   // undamaged targets: Damage accumulates, so the last play hits fresh minions
        var freshThere = Summon(p.Opponent, "CS2_182");
        revealsBefore = RevealBlocks(game);
        Play(game, p, "LOOT_172");
        Core2026Proof.Check(RevealBlocks(game) == revealsBefore + 1, "multiple eligible spells still reveal exactly one");
        var shown = game.PowerHistory.Full.OfType<SabberStoneCore.Kettle.PowerHistoryBlockStart>()
            .Last(b => b.BlockType == BlockType.REVEAL_CARD).Target;
        var picked = (Spell)game.IdEntityDic[shown];
        Core2026Proof.Check(picked == spell || picked == cheap, "the reveal picked one of the eligible spells");
        int expected = picked.Cost + 1;
        Core2026Proof.Check(freshHere.Damage == expected && freshThere.Damage == expected,
            "the AoE damage equals the revealed Cost plus Spell Damage on both boards");
        Core2026Proof.Check(picked.Zone == p.DeckZone, "the revealed spell is still in the deck");
        Console.WriteLine("PASS Dragon's Fury: no, one and two spells, reveal with Show/Hide, cost and Spell Damage damage");
    }

    private static int RevealBlocks(Game game) => game.PowerHistory.Full
        .OfType<SabberStoneCore.Kettle.PowerHistoryBlockStart>().Count(b => b.BlockType == BlockType.REVEAL_CARD);
}
