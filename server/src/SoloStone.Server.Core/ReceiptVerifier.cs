using System.Text;
using System.Text.Json;
using SoloStone.Server.Protocol;

namespace SoloStone.Server.Core;

// Offline only. A player can retain the public JSONL independently while the host keeps all openings private.
public static class ReceiptVerifier
{
    public static int Compare(GameSession replay, string receipts)
    {
        using var file = new StreamReader(receipts, new UTF8Encoding(false, true));
        return Compare(replay, file);
    }

    public static int Compare(GameSession replay, TextReader file)
    {
        var expected = replay.CompletedOpenings();
        for (int i = 0; i < expected.Count; i++)
        {
            var row = file.ReadLine() ?? throw new InvalidDataException($"receipt_missing_{i}");
            var item = JsonSerializer.Deserialize<DeckProof>(row, ProtocolJson.Options)
                ?? throw new InvalidDataException($"receipt_empty_{i}");
            var opening = expected[i];
            if (item.Revision != i || item.Version != opening.Proof.Version || item.Stage != opening.Proof.Stage
                || item.Digests == null || !item.Digests.SequenceEqual(opening.Proof.Digests)
                || !DeckCommitments.Verify(replay.MatchId, replay.Ruleset.RulesetId, opening with { Proof = item }))
                throw new InvalidDataException($"receipt_mismatch_{i}");
        }
        if (file.ReadLine() != null) throw new InvalidDataException("unexpected_receipts");
        return expected.Count;
    }
}
