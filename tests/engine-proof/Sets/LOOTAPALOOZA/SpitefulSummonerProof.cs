using System;
using System.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using static Core2026Proof;

// Issue #383: Spiteful Summoner (LOOT_539) must reveal the selected spell from the deck through the shared reveal helper
// (Generic.RevealCardBlock, Spire Security's shape), keep the spell in the deck, keep every other deck card hidden, and
// summon a random minion of the same Cost.
internal static class SpitefulSummonerProof
{
    [GroupProof("spiteful-summoner", ProofKind.Cards)]
    internal static void Run()
    {
        var game = DeathKnightC1Proof.NewGame(5); var p = game.Player1;
        foreach (var card in p.DeckZone.ToArray()) { p.DeckZone.Remove(card); p.SetasideZone.Add(card); }
        int revealsBefore = RevealBlocks(game);
        var noSpell = Play(game, p, "LOOT_539");
        Core2026Proof.Check(p.BoardZone.Single() == noSpell, "no spell in the deck summons nothing");
        Core2026Proof.Check(RevealBlocks(game) == revealsBefore, "no spell in the deck reveals nothing");

        // Exactly one eligible spell beside a non-spell: the spell is revealed and stays in the deck, the summon matches its Cost.
        var spell = (Spell)Entity.FromCard(p, Cards.FromId("CS2_029"));   // Fireball, Cost 4
        p.DeckZone.Add(spell);
        var minion = (Minion)Entity.FromCard(p, Cards.FromId("CS2_182"));  // not a spell: never revealed
        p.DeckZone.Add(minion);
        revealsBefore = RevealBlocks(game);
        var body = Play(game, p, "LOOT_539");
        Core2026Proof.Check(RevealBlocks(game) == revealsBefore + 1, "one REVEAL_CARD block for the only eligible spell");
        var reveal = game.PowerHistory.Full.OfType<SabberStoneCore.Kettle.PowerHistoryBlockStart>()
            .Last(b => b.BlockType == BlockType.REVEAL_CARD);
        Core2026Proof.Check(reveal.Target == spell.Id, "the spell is revealed, never the minion");
        Core2026Proof.Check(spell.Zone == p.DeckZone && minion.Zone == p.DeckZone, "the revealed spell and the minion stay in the deck");
        Core2026Proof.Check(game.PowerHistory.Full.OfType<SabberStoneCore.Kettle.PowerHistoryShowEntity>().Any(s => s.Entity.Id == spell.Id),
            "the reveal shows the spell's identity");
        Core2026Proof.Check(!game.PowerHistory.Full.OfType<SabberStoneCore.Kettle.PowerHistoryShowEntity>().Any(s => s.Entity.Id == minion.Id),
            "other deck cards stay hidden");
        var summoned = p.BoardZone.Single(m => m != body && m != noSpell);
        Core2026Proof.Check(summoned.Card.Type == CardType.MINION && summoned.Cost == spell.Cost,
            "the summon is a minion of the revealed spell's Cost");

        // Multiple eligible spells: exactly one reveal, and the summon matches whichever spell was revealed.
        var cheap = (Spell)Entity.FromCard(p, Cards.FromId("CS2_023"), zone: p.DeckZone);
        revealsBefore = RevealBlocks(game);
        var before = p.BoardZone.Select(m => m.Id).ToHashSet();
        var second = Play(game, p, "LOOT_539");
        Core2026Proof.Check(RevealBlocks(game) == revealsBefore + 1, "multiple eligible spells still reveal exactly one");
        var shown = game.PowerHistory.Full.OfType<SabberStoneCore.Kettle.PowerHistoryBlockStart>()
            .Last(b => b.BlockType == BlockType.REVEAL_CARD).Target;
        var picked = (Spell)game.IdEntityDic[shown];
        Core2026Proof.Check(picked == spell || picked == cheap, "the reveal picked one of the eligible spells");
        var fresh = p.BoardZone.Single(m => m != second && !before.Contains(m.Id));
        Core2026Proof.Check(fresh.Cost == picked.Cost, "the summon's Cost matches whichever spell was revealed");
        Summon(p, "CS2_182");
        var fullBoardPlay = Add(p, "LOOT_539");
        Core2026Proof.Check(p.BoardZone.FreeSpace == 1, "Spiteful Summoner will take the last board slot");
        revealsBefore = RevealBlocks(game);
        int graveyard = p.GraveyardZone.Count;
        int entities = game.IdEntityDic.Count;
        PlayEntity(game, p, fullBoardPlay);
        Core2026Proof.Check(p.BoardZone.IsFull && fullBoardPlay.Zone == p.BoardZone
            && RevealBlocks(game) == revealsBefore + 1, "Spiteful Summoner still reveals a spell in the last slot");
        Core2026Proof.Check(p.GraveyardZone.Count == graveyard && game.IdEntityDic.Count == entities,
            "the full board leaves the graveyard and entity count unchanged after the reveal");
        Console.WriteLine("PASS Spiteful Summoner: no, one and two spells, matching summon, and reveal on a full board");
    }

    private static int RevealBlocks(Game game) => game.PowerHistory.Full
        .OfType<SabberStoneCore.Kettle.PowerHistoryBlockStart>().Count(b => b.BlockType == BlockType.REVEAL_CARD);
}
