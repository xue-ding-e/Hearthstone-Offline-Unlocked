using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;

internal static class HeistGeneratedCardTests
{
    [CardTest("PRO_001", "PRO_001a", "PRO_001at", "PRO_001b", "PRO_001c")]
    private static void ChieftainGivesPowerChordsAndEachChordResolves()
    {
        var chordIds = new[] { "PRO_001a", "PRO_001b", "PRO_001c" };
        var warriors = new[] { "CS2_121", "EX1_021", "EX1_023", "EX1_110", "EX1_390", "CS2_179" };
        var received = new HashSet<string>();
        bool independent = false;
        for (int seed = 1; seed <= 30; seed++)
        {
            var game = H.NewGame(seed: seed);
            H.Play(game, "PRO_001");
            var mine = game.Player1.HandZone.Single();
            var theirs = game.Player2.HandZone.Single();
            H.Check(chordIds.Contains(mine.Card.Id) && chordIds.Contains(theirs.Card.Id), "both players gain a chord");
            received.Add(mine.Card.Id);
            independent |= mine.Card.Id != theirs.Card.Id;
        }
        H.Check(received.SetEquals(chordIds) && independent, "independent rolls across the three chords");

        var murlocs = H.NewGame();
        H.Play(murlocs, "PRO_001a");
        var board = murlocs.Player1.BoardZone;
        H.Check(board.Count >= 3 && board.Count <= 5 && board.All(m => m.Card.Id == "PRO_001at"
            && m.AttackDamage == 1 && m.Health == 1 && m.IsRace(Race.MURLOC)), "three to five 1/1 Murlocs");
        var damage = H.NewGame();
        H.Play(damage, "PRO_001b", damage.Player2.Hero);
        H.Eq(4, damage.Player2.Hero.Damage, "target takes four damage");
        H.Eq(1, damage.Player1.HandZone.Count, "caster draws");
        var horde = H.NewGame();
        H.Play(horde, "PRO_001c");
        H.Check(warriors.Contains(horde.Player1.BoardZone.Single().Card.Id), "the Horde minion comes from its entourage");
    }
}
