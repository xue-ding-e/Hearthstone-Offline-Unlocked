using System;
using System.Linq;
using PegasusGame;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using EngineEntity = SabberStoneCore.Model.Entities.Entity;

internal static partial class Program
{
    [GroupProof("shadow-rounds", ProofKind.Native)]
    private static void ShadowRoundsHistory()
    {
        foreach (string form in new[] { "TLC_234", "TLC_234t" })
        {
            var (match, capture) = AnimationMatch(deck: "player-core-warlock");
            var player = match.Game.Player1;
            var definition = Cards.FromId("JAIL_515");
            var spell = EngineEntity.FromCard(player, definition, zone: player.HandZone);
            var followUp = EngineEntity.FromCard(player, definition, zone: player.HandZone);
            var target = EngineEntity.FromCard(player.Opponent, Cards.FromId(form), zone: player.Opponent.BoardZone);
            FlushFieldHistory(match);
            int cursor = capture.Packets.Count;
            SendCardOption(match, capture, spell.Id, target.Id);

            var survivor = player.Opponent.BoardZone.Single();
            Check(survivor.Card.Id == form && survivor.Id != target.Id && match.Game.DeadMinions.Count == 0,
                "Shadow Rounds settles the last reciprocal Deathrattle");
            var rows = capture.HistorySnapshots(cursor).SelectMany(packet => packet.List).ToArray();
            int expected = target.Id, shots = 0, summons = 0;
            foreach (var row in rows)
            {
                if (row.HasFullEntity && row.FullEntity.Name is "TLC_234" or "TLC_234t")
                {
                    Check(shots == ++summons && row.FullEntity.Entity != expected,
                        "each hit summons one new Bloodpetal or Seedling");
                    expected = row.FullEntity.Entity;
                }
                if (!row.HasSubSpellStart || !row.SubSpellStart.SpellPrefabGuid.StartsWith(
                    "ReuseFX_Shadow_Missile_Blast_Small_Super_Simultaneous:", StringComparison.Ordinal)) continue;
                Check(shots++ == summons && row.SubSpellStart.TargetEntityIds.SequenceEqual(new[] { expected }),
                    $"Shadow Rounds missile {shots} must target current entity {expected}");
            }
            Check(shots == 14 && summons == 14 && expected == survivor.Id,
                "fourteen missiles hit successive replacements and leave the final summon alive");
            Check(rows.Count(row => row.HasSubSpellStart) == rows.Count(row => row.HasSubSpellEnd)
                && rows.Count(row => row.HasPowerStart) == rows.Count(row => row.HasPowerEnd),
                "Shadow Rounds finishes all native history scopes");

            var options = capture.Last<AllOptions>(14);
            Check(capture.Packets.FindLastIndex(packet => packet.Id == 14)
                > capture.Packets.FindLastIndex(packet => packet.Id == 19),
                "Shadow Rounds sends new options after history");
            Check(options.Options.All(option => option.MainOption?.Id != spell.Id)
                && options.Options.Any(option => option.MainOption?.Id == followUp.Id
                    && option.MainOption?.Targets.Any(candidate => candidate.Id == survivor.Id) == true),
                "fresh options target the final replacement and exclude the spent spell");
            SendFixtureCard(match, capture, spell.Card.Id, survivor.Id);
            Check(player.Opponent.BoardZone.Single().Id != survivor.Id && match.Game.DeadMinions.Count == 0,
                "next targeted play is accepted and resolves");
            var faults = AdmitFixture("shadow-rounds", spell.Card.Id, player.PlayerId, capture.HistorySnapshots(), match.Game);
            Check(faults.Count == 0, "Shadow Rounds admission R1..R7: " + string.Join("; ", faults));
            capture.SerializeAll();
        }
        Console.WriteLine("PASS Shadow Rounds Bloodpetal history and subsequent playable options");
    }
}
