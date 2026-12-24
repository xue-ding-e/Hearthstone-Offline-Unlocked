using System.Text;
using System.Text.Json;
using SoloStone.Server.Protocol;

namespace SoloStone.Server.Core;

// Private append-only journal. No resume tokens or network addresses. Keep the whole folder outside the client.
public sealed class MatchJournal : IMatchLog
{
    private readonly string directory;

    public MatchJournal(string directory)
    {
        this.directory = Path.GetFullPath(directory);
        Directory.CreateDirectory(this.directory);
    }

    public string PathFor(Guid match) => Path.Combine(directory, match.ToString("N") + ".jsonl");

    public void Begin(MatchHeader setup)
    {
        byte[] bytes = Encode(setup);
        using var stream = new FileStream(PathFor(setup.MatchId), FileMode.CreateNew, FileAccess.Write, FileShare.Read);
        stream.Write(bytes);
        stream.Flush(true);
    }

    public void Append(MatchHeader setup, ReplayRecord row)
    {
        byte[] bytes = Encode(row);
        using var stream = new FileStream(PathFor(setup.MatchId), FileMode.Open, FileAccess.Write, FileShare.Read);
        long offset = stream.Seek(0, SeekOrigin.End);
        try
        {
            stream.Write(bytes);
            stream.Flush(true);
        }
        catch
        {
            stream.SetLength(offset);
            throw;
        }
    }

    private static byte[] Encode<T>(T value) =>
        Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value, ProtocolJson.Options) + "\n");

    public static GameSession Verify(string path, IRuleFactory rules, bool requireResult = true)
    {
        using var reader = new StreamReader(path, new UTF8Encoding(false, true));
        var header = JsonSerializer.Deserialize<MatchHeader>(reader.ReadLine() ?? throw new InvalidDataException("empty_replay"),
            ProtocolJson.Options) ?? throw new InvalidDataException("missing_setup");
        if (rules.Identity(header.Mode) != header.Ruleset) throw new InvalidDataException("wrong_engine_or_data");
        var session = new GameSession(header.MatchId, header.Mode, header.Ruleset.RulesetId, header.Seed, header.First,
            rules, roomRules: header.RoomRules, replayKey: header.PrivateProofKey);
        session.Join(header.Second);
        if (!Equal(header.OpeningProofs, session.BuildSnapshot(1).OpeningProofs))
            throw new InvalidDataException("opening_proof_mismatch");
        long seq = 0;
        long revision = header.OpeningProofs[^1].Revision;
        while (reader.ReadLine() is string line)
        {
            var row = JsonSerializer.Deserialize<ReplayRecord>(line, ProtocolJson.Options)
                ?? throw new InvalidDataException("invalid_record");
            if (row.Seq != ++seq || row.VersionBefore != session.Version)
                throw new InvalidDataException($"invalid_sequence_{seq}");
            bool disconnect = row.EndReason == "disconnect";
            if (disconnect && (row.RequestId != "system-disconnect-" + row.Seat
                || !Equal(row.Action, new ClientActionDto { Kind = ClientActionKind.Concede })))
                throw new InvalidDataException($"invalid_disconnect_{seq}");
            var result = disconnect ? session.Disconnect(row.Seat)
                : session.ApplyAction(row.Seat, row.RequestId, row.VersionBefore, row.Action);
            var view = result.Snapshot;
            if (!result.Accepted || result.Duplicate || view == null || view.Version != row.VersionAfter
                || row.WinnerSeat != view.WinnerSeat || row.EndReason != view.EndReason
                || row.PublicHash != view.PublicHash || !Equal(row.NewProof, view.DeckProof!.Revision == revision ? null : view.DeckProof))
                throw new InvalidDataException($"replay_mismatch_{seq}");
            revision = view.DeckProof.Revision;
        }
        if (requireResult && session.Phase != MatchPhase.Finished) throw new InvalidDataException("incomplete_match");
        return session;

        static bool Equal<T>(T left, T right) => JsonSerializer.Serialize(left, ProtocolJson.Options)
            == JsonSerializer.Serialize(right, ProtocolJson.Options);
    }

    // Each finished match has exactly one final row. Fold it once, including after a restart.
    public IReadOnlyList<RankLine> Standings()
    {
        var results = new Dictionary<(MatchMode, string), RankLine>();
        foreach (var file in Directory.EnumerateFiles(directory, "*.jsonl").Order(StringComparer.Ordinal))
        {
            using var input = new StreamReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
            var header = JsonSerializer.Deserialize<MatchHeader>(input.ReadLine()!, ProtocolJson.Options)!;
            if (header.Mode is not (MatchMode.StandardRanked or MatchMode.WildRanked)) continue;
            string? last = null;
            while (input.ReadLine() is string line) last = line;
            if (last == null) continue;
            var final = JsonSerializer.Deserialize<ReplayRecord>(last, ProtocolJson.Options)!;
            if (final.EndReason == null) continue;
            for (int seat = 1; seat <= 2; seat++)
            {
                string id = (seat == 1 ? header.First : header.Second).PlayerId;
                var key = (header.Mode, id);
                var rank = results.GetValueOrDefault(key) ?? new RankLine(header.Mode, id, 0, 0, 0);
                results[key] = final.WinnerSeat == null ? rank with { Ties = rank.Ties + 1 }
                    : final.WinnerSeat == seat ? rank with { Wins = rank.Wins + 1 } : rank with { Losses = rank.Losses + 1 };
            }
        }
        return results.Values.OrderByDescending(r => r.Stars).ThenBy(r => r.PlayerId, StringComparer.Ordinal).ToArray();
    }
}

public sealed record RankLine(MatchMode Mode, string PlayerId, int Wins, int Losses, int Ties)
{
    public int Stars => Math.Max(0, Wins - Losses);
}
