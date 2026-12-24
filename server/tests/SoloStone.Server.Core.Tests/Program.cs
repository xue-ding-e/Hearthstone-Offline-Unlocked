using System.Text.Json;
using SoloStone.Server.Core;
using SoloStone.Server.Protocol;
using SoloStone.Server.Rules;

static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

static void Reject(Action operation, string expected)
{
    try { operation(); }
    catch (MatchException error) when (error.Code == expected) { return; }
    throw new InvalidOperationException("Expected " + expected);
}

var rules = new RulesetCatalog();
var mode = MatchMode.StandardRanked;
var decks = rules.Presets(mode);
var a = new PlayerSeatSetup("a", "Alice", decks[0].HeroId, decks[0].Cards, decks[0].Sideboards);
var b = new PlayerSeatSetup("b", "Bob", decks[1].HeroId, decks[1].Cards, decks[1].Sideboards);
var id = Guid.NewGuid();

GameSession Start(IMatchLog? log = null) => new(id, mode, RulesetIdentity.Standard, 91, a, rules, log);
Reject(() => new GameSession(id, mode, RulesetIdentity.Wild, 2, a, rules), "ruleset_mismatch");
Reject(() => rules.ValidateDeck(mode, a with { DeckCardIds = [] }), "deck_must_have_30_cards");
Reject(() => rules.ValidateDeck(mode, a with { DeckCardIds = Enumerable.Repeat(a.DeckCardIds[0], 30).ToArray() }), "copy_limit");
Reject(() => rules.ValidateDeck(mode, a with { HeroId = "missing" }), "invalid_hero");
Reject(() => rules.ValidateDeck(mode, a with { DeckCardIds = Enumerable.Repeat("not-a-card", 30).ToArray() }), "unsupported_card");
var bans = RoomPolicy.Normalize(new(BannedHeroes: [a.HeroId]), new(BannedCards: [b.DeckCardIds[0]]));
Reject(() => rules.CheckBans(mode, bans, a), "banned_hero");
Reject(() => rules.CheckBans(mode, bans, b), "banned_card");
Reject(() => rules.CheckBans(mode, RoomPolicy.Normalize(new(BannedDecks: [decks[0].Id])),
    a with { DeckCardIds = a.DeckCardIds.Reverse().ToArray() }), "banned_deck");
Reject(() => new GameSession(id, mode, RulesetIdentity.Standard, 91, a, rules,
    roomRules: new(BannedDecks: [decks[0].Id])), "banned_deck");
var printing = new PlayerSeatSetup("r", "Reprint", "HERO_08", ["CORE_EX1_289"]);
Reject(() => rules.CheckBans(mode, RoomPolicy.Normalize(new(BannedCards: ["EX1_289"])), printing), "banned_card");
var draft = new DeckDraft(decks.Take(5).Select(d => d.Id));
Reject(() => draft.Apply(2, new(decks[0].Id, 0)), "not_draft_seat");
draft.Apply(1, new(decks[0].Id, 0));
Reject(() => draft.Apply(2, new(decks[0].Id, 1)), "unavailable_deck");
Reject(() => draft.Apply(2, new(decks[1].Id, 0)), "stale_draft");
draft.Apply(2, new(decks[1].Id, 1));
draft.Apply(2, new(decks[2].Id, 2));
draft.Apply(1, new(decks[3].Id, 3));
Check(draft.PickFor(1) == decks[3].Id && draft.PickFor(2) == decks[2].Id, "absolute draft seats");

var dir = Directory.CreateTempSubdirectory("match-journal-");
try
{
    var log = new MatchJournal(dir.FullName);
    var session = Start(log);
    var pass = new ClientActionDto { Kind = ClientActionKind.EndTurn };
    var keep = new ClientActionDto { Kind = ClientActionKind.Mulligan };
    Check(session.ApplyAction(1, "waiting", 0, pass).RejectionCode == "waiting_for_players", "no engine in lobby");
    Reject(() => session.Join(b with { PlayerId = a.PlayerId }), "player_already_joined");
    Reject(() => session.Join(b with { DeckCardIds = [] }), "deck_must_have_30_cards");
    session.Join(b);
    Reject(() => session.Join(b), "match_full");
    Reject(() => session.CompletedOpenings(), "match_not_finished");
    var full = session.Inspect(true);
    var hidden = session.Inspect(false);
    Check(full.Receipt!.Digests.All(d => !d.Sha256.Contains('*') && !d.Md5.Contains('*') && !d.Salt.Contains('*'))
        && full.Receipt.Order != null && full.A != null && full.B != null, "operator detail");
    Check(hidden.Receipt!.Digests.All(d => d.Sha256.EndsWith(new string('*', 32)) && d.Md5.EndsWith(new string('*', 16))
        && d.Salt.EndsWith(new string('*', 32))) && hidden.A == null && hidden.B == null && hidden.Receipt.Order == null,
        "operator privacy mode");
    Check(session.Inspect(true, 0).Receipt!.Stage == "submitted", "inspect revision");
    Check(session.ApplyAction(3, "bad", 0, pass).Snapshot == null, "invalid seat leaked a view");
    var first = session.BuildSnapshot(1);
    var second = session.BuildSnapshot(2);
    var opponentHand = second.PlayerView!.Hand.Select(c => c.EntityId).ToHashSet();
    Check(first.PlayerView!.Hand.All(e => !opponentHand.Contains(e.EntityId)), "opponent hand id exposed");
    Check(!first.LegalActions.Any(o => opponentHand.Contains(o.SourceEntityId) || opponentHand.Contains(o.TargetEntityId)), "private target exposed");
    Check(!session.ApplyAction(1, "invalid", 0, keep with { MulliganEntityIds = [opponentHand.First()] }).Accepted, "foreign mulligan");
    Parallel.Invoke(
        () => Check(session.ApplyAction(1, "same", 0, keep).Accepted, "seat one"),
        () => Check(session.ApplyAction(2, "same", 0, keep).Accepted, "seat two"));
    Check(session.Version == 1 && session.ApplyAction(2, "same", 0, keep).Duplicate, "version zero barrier");
    int seat = session.BuildSnapshot(1).ActiveSeat;
    var unchanged = session.BuildSnapshot(1).DeckProof!;
    Check(session.ApplyAction(seat, "pass", 0, pass).RejectionCode == "stale_version", "stale version");
    var tasks = Enumerable.Range(0, 8).Select(_ => Task.Run(() => session.ApplyAction(seat, "pass", 1, pass))).ToArray();
    Task.WaitAll(tasks);
    Check(tasks.Count(t => !t.Result.Duplicate && t.Result.Accepted) == 1 && session.Version == 2, "concurrent duplicate");
    Check(session.BuildSnapshot(1).DeckProof!.Revision > unchanged.Revision, "a turn draw must recommit");
    var terminal = session.Disconnect(seat);
    Check(terminal.Accepted && terminal.Snapshot!.WinnerSeat == 3 - seat, "disconnect loss");
    Check(session.Disconnect(3 - seat).RejectionCode == "match_finished", "second settlement");
    Check(session.EventsSince(0).Select(e => e.Sequence).SequenceEqual(Enumerable.Range(1, session.EventsSince(0).Count).Select(n => (long)n)), "event sequence");
    var privateRows = File.ReadAllLines(log.PathFor(id));
    var header = JsonSerializer.Deserialize<MatchHeader>(privateRows[0], ProtocolJson.Options)!;
    var publicText = JsonSerializer.Serialize(first, ProtocolJson.Options) + session.ExportReplayJsonl(1);
    Check(!publicText.Contains(header.PrivateProofKey) && !publicText.Contains("private_proof_key") && !publicText.Contains("request_id"), "private log fields leaked");
    var openings = session.CompletedOpenings();
    foreach (var opening in openings)
    {
        Check(opening.Proof.Digests.Select(d => d.Scope).SequenceEqual(new[] { "A", "B", "AB", "BA" }), "four scopes");
        Check(opening.Proof.IsPlayerSafe(), "proof format");
        var wire = publicText + JsonSerializer.Serialize(opening.Proof, ProtocolJson.Options);
        foreach (var digest in opening.OperatorDigests)
        {
            var masked = opening.Proof.Digests.Single(row => row.Scope == digest.Scope);
            Check(masked.Sha256 == digest.Sha256[..32] + new string('*', 32)
                && masked.Md5 == digest.Md5[..16] + new string('*', 16)
                && masked.SaltPreview == digest.Salt[..32] + new string('*', 32), "partial masks");
            Check(!wire.Contains(digest.Salt) && !wire.Contains(digest.Sha256) && !wire.Contains(digest.Md5),
                "operator values in player protocol");
        }
        Check(DeckCommitments.Verify(id, RulesetIdentity.Standard, opening), "failed opening");
    }
    var shuffled = openings[1];
    var tampered = shuffled with { Order = shuffled.Order with { A = shuffled.Order.A.Reverse().ToArray() } };
    Check(!DeckCommitments.Verify(id, RulesetIdentity.Standard, tampered), "reordered deck was accepted");
    var restored = MatchJournal.Verify(log.PathFor(id), rules);
    Check(restored.BuildSnapshot(1).PublicHash == terminal.Snapshot!.PublicHash, "replay");
    Check(log.Standings().Sum(x => x.Wins) == 1 && log.Standings().Sum(x => x.Losses) == 1, "rank recorded twice");
    string file = Path.Combine(dir.FullName, "client.receipts");
    var rows = openings.Select(o => JsonSerializer.Serialize(o.Proof, ProtocolJson.Options)).ToArray();
    File.WriteAllLines(file, rows);
    Check(ReceiptVerifier.Compare(restored, file) == openings.Count, "public receipts");
    foreach (var bad in new[] { rows.Skip(1), rows.SkipLast(1), rows.Reverse(), rows.Append(rows[0]),
        rows.Select(x => x.Replace("shuffled", "dealt")) })
    {
        File.WriteAllLines(file, bad);
        try { ReceiptVerifier.Compare(restored, file); throw new InvalidOperationException("wrong or incomplete receipts accepted"); }
        catch (InvalidDataException) { }
    }
    File.AppendAllText(log.PathFor(id), privateRows[^1] + "\n");
    try { MatchJournal.Verify(log.PathFor(id), rules); throw new Exception("duplicate row accepted"); }
    catch (InvalidDataException) { }
}
finally { dir.Delete(true); }

// Failed journal I/O must leave the previously committed version, RNG, event cursor and retry id intact.
var failing = new FaultLog();
var test = Start(failing);
var control = Start();
foreach (var s in new[] { test, control })
{
    s.Join(b);
    s.ApplyAction(1, "a", 0, new() { Kind = ClientActionKind.Mulligan });
}
failing.Fail = true;
var exchange = new ClientActionDto { Kind = ClientActionKind.Mulligan, MulliganEntityIds = [test.BuildSnapshot(2).PlayerView!.MulliganOffer[0]] };
var errorResult = test.ApplyAction(2, "b", 0, exchange);
Check(errorResult.RejectionCode == "storage_unavailable" && test.Version == 0 && test.EventsSince(0).Count == 0, "failed rollback");
failing.Fail = false;
foreach (var s in new[] { test, control }) Check(s.ApplyAction(2, "b", 0, exchange).Accepted, "retry");
Check(test.BuildSnapshot(1).PublicHash == control.BuildSnapshot(1).PublicHash
    && test.BuildSnapshot(2).PlayerView!.Hand.SequenceEqual(control.BuildSnapshot(2).PlayerView!.Hand), "RNG rolled back");
Console.WriteLine("SERVER_CORE_TESTS PASS");

sealed class FaultLog : IMatchLog
{
    public bool Fail;
    public void Begin(MatchHeader setup) { }
    public void Append(MatchHeader setup, ReplayRecord row) { if (Fail) throw new IOException(); }
}
