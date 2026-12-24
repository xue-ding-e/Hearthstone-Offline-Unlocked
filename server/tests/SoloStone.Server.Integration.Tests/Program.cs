using System.Net;
using System.Text.Json;
using SoloStone.Server.Core;
using SoloStone.Server.Host;
using SoloStone.Practice;
using SoloStone.Server.Protocol;
using SoloStone.Server.Rules;
using static SoloStone.Server.Protocol.ProtocolMessageTypes;
using static TestChecks;

if (args is ["--seat", ..])
{
    await ExternalSeat.Run(args);
    return;
}

await ChallengeChecks.Run();
if (args is ["--challenges"]) return;

bool matrix = args is ["--matrix", _];
var count = args.Length == 0 ? 4 : args is ["--games" or "--matrix", var amount]
    ? int.Parse(amount) : throw new ArgumentException("Use --games N or --matrix N.");
if (count is < 1 or > 1000) throw new ArgumentOutOfRangeException(nameof(count));
var dir = Directory.CreateTempSubdirectory("solostone-games-");
// Isolated LAN builders can spend most of a turn flushing their private journal.
// Keep the cancellation guard independent of the per-action assertions and replay checks.
using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(90 + count * 30));
CancellationToken ct = cancel.Token;
using var server = new GameServer(new(IPAddress.Loopback, 0, dir.FullName, ReconnectSeconds: 3));
var endpoint = server.Start();
var runner = server.RunAsync(ct);
var journal = new MatchJournal(dir.FullName);
var modes = new List<string> { "standard_casual", "standard_ranked", "wild_ranked" };
if (server.Rulesets.Contains(RulesetIdentity.Classic)) modes.Add("classic_casual");
int actions = 0;
var kinds = new HashSet<ClientActionKind>();
var publicEvents = new HashSet<string>();

async Task<MatchClient> Connect() => await MatchClient.ConnectAsync(endpoint, server.Rulesets, ct);

async Task<IReadOnlyList<PresetDto>> DecksFor(MatchClient client, string mode)
{
    await client.SendAsync(Decks, new DeckListRequestDto(mode), ct);
    return (await Expect(client, Decks, ct)).Read<DeckListDto>().Decks;
}

async Task<MatchClient[]> Open(string mode, bool draft = false, int rotation = -1)
{
    var one = await Connect();
    var two = await Connect();
    try
    {
        var decks = await DecksFor(one, mode);
        var a = decks.FirstOrDefault(d => d.Id == "npc-recipe-burn-mage") ?? decks[0];
        var b = decks.FirstOrDefault(d => d.Id == "npc-casual-beast-stampede") ?? decks[1];
        if (rotation >= 0)
        {
            a = decks[rotation % decks.Count];
            b = decks[(rotation + 1 + decks.Count / 2) % decks.Count];
            Console.WriteLine($"MATRIX {mode} rotation={rotation} {a.Id} vs {b.Id}");
        }
        var banned = decks.Last(d => d.Id != a.Id && d.Id != b.Id);
        var ruleset = mode switch { "wild_ranked" => RulesetIdentity.Wild, "classic_casual" => RulesetIdentity.Classic, _ => RulesetIdentity.Standard };
        await one.SendAsync(CreateMatch, new CreateMatchRequestDto(mode, "p1", "A", a.HeroId, a.Cards, ruleset,
            new(BannedDecks: [banned.Id], BanPick: draft), a.Sideboards), ct);
        await Expect(one, MatchReady, ct);
        await Expect(one, RoomInfo, ct);
        await Expect(one, draft ? DraftState : StateSnapshot, ct);
        Check(one.State?.PlayerView == null, "a waiting seat saw a hand");
        string match = one.Ready!.MatchId;
        await two.SendAsync(JoinMatch, new JoinMatchRequestDto(match, "p2", "B", b.HeroId, b.Cards, b.Sideboards, mode), ct);
        await Expect(two, MatchReady, ct);
        await Expect(two, RoomInfo, ct);
        Check(one.Ready.Seat == 1 && two.Ready!.Seat == 2 && two.Ready.MatchId == match && two.Ready.ResumeToken != one.Ready.ResumeToken,
            "incorrect seat assignment");
        var pair = new[] { one, two };
        if (draft)
        {
            foreach (var player in pair) await Expect(player, DraftState, ct);
            Check(!one.Draft!.Available.Contains(banned.Id), "room ban ignored");
            await two.SendAsync(DraftMove, new DraftMoveDto(one.Draft.Available[0], 0), ct);
            await Refused(two, "not_draft_seat", ct);
            for (int i = 0; i < 4; i++)
            {
                var step = one.Draft!;
                Check(step.Revision == i, "draft out of order");
                await pair[step.ActiveSeat - 1].SendAsync(DraftMove, new DraftMoveDto(step.Available[0], i), ct);
                foreach (var player in pair) await Expect(player, DraftState, ct);
            }
            Check(one.Draft!.Phase == "ready" && one.Draft.Picks.Intersect(one.Draft.Bans).Count() == 0, "banned pick");
        }
        foreach (var player in pair) await Expect(player, StateSnapshot, ct);
        Agree(pair);
        return pair;
    }
    catch { await one.DisposeAsync(); await two.DisposeAsync(); throw; }
}

async Task Exchange(MatchClient[] pair, int seat, ClientActionDto action, string request, long? version = null)
{
    var actor = pair[seat - 1];
    await actor.SendAsync(ProtocolMessageTypes.Action, action, ct, request, version);
    bool withEvents = action.Kind != ClientActionKind.Mulligan || !pair[2 - seat].State!.LegalActions.Any(o => o.Kind == ClientActionKind.Mulligan);
    foreach (var player in new[] { actor, pair[2 - seat] })
    {
        if (withEvents)
        {
            var events = await Expect(player, EventBatch, ct);
            Check(events.RequestId == (player == actor ? request : null), "peer request id leaked");
            foreach (var e in events.Read<EventBatchDto>().Events) publicEvents.Add(e.Kind);
        }
        var state = await Expect(player, StateSnapshot, ct);
        Check(state.RequestId == (player == actor ? request : null), "wrong correlation id");
    }
    Agree(pair);
    actions++;
    kinds.Add(action.Kind);
}

async Task CheckHeroDraft()
{
    await using var one = await Connect();
    await using var two = await Connect();
    var decks = await DecksFor(one, "standard_casual");
    string[] ids = decks.Select(d => d.HeroId).Distinct().Take(5).ToArray();
    var create = new CreateMatchRequestDto("standard_casual", "h1", "A", "", [], RulesetIdentity.Standard,
        new(BannedHeroes: [ids[4]], HeroBanPick: true));
    await one.SendAsync(CreateMatch, create with { Rules = new(BanPick: true, HeroBanPick: true) }, ct);
    await Refused(one, "conflicting_draft", ct);
    await one.SendAsync(CreateMatch, create, ct);
    foreach (var type in new[] { MatchReady, RoomInfo, DraftState }) await Expect(one, type, ct);
    await two.SendAsync(JoinMatch, new JoinMatchRequestDto(one.Ready!.MatchId, "h2", "B", "", []), ct);
    foreach (var type in new[] { MatchReady, RoomInfo, DraftState }) await Expect(two, type, ct);
    await Expect(one, DraftState, ct);
    Check(one.Draft!.HeroDraft && !one.Draft.Available.Contains(ids[4]), "banned hero in draft");
    await one.SendAsync(DraftMove, new DraftMoveDto(ids[4], 0), ct);
    await Refused(one, "unavailable_deck", ct);
    var players = new[] { one, two };
    for (int i = 0; i < 4; i++)
    {
        await players[one.Draft!.ActiveSeat - 1].SendAsync(DraftMove, new DraftMoveDto(ids[i], i), ct);
        foreach (var side in players) await Expect(side, DraftState, ct);
    }
    Check(one.Draft!.Phase == "building" && two.Draft!.Phase == "building", "deck submission stage");
    LockDeckDto Select(string hero)
    {
        var d = decks.First(item => item.HeroId == hero);
        return new(hero, d.Cards.Reverse().ToArray(), d.Sideboards);
    }
    await one.SendAsync(LockDeck, Select(ids[2]), ct);
    await Refused(one, "unpicked_hero", ct);
    await one.SendAsync(LockDeck, Select(ids[3]) with { Cards = [] }, ct);
    await Refused(one, "deck_must_have_30_cards", ct);
    await one.SendAsync(LockDeck, Select(ids[3]), ct);
    await Expect(one, DraftState, ct);
    string json = (await Expect(two, DraftState, ct)).Payload.GetRawText();
    Check(two.Draft!.LockedA && !two.Draft.LockedB && !json.Contains("cards") && !json.Contains("sideboards") &&
        one.State == null && two.State == null, "locked submission leaked or premature deal");
    await one.SendAsync(LockDeck, Select(ids[3]), ct);
    await Refused(one, "deck_locked", ct);
    await two.SendAsync(LockDeck, Select(ids[2]), ct);
    foreach (var side in players)
    {
        await Expect(side, DraftState, ct);
        await Expect(side, StateSnapshot, ct);
    }
    Agree(players);
    Check(one.State!.PlayerView!.Own.Hero.CardId == ids[3] && two.State!.PlayerView!.Own.Hero.CardId == ids[2],
        "incorrect picked heroes");
    await Exchange(players, 2, new() { Kind = ClientActionKind.Concede }, "hero-concede");
    var saved = MatchJournal.Verify(journal.PathFor(Guid.Parse(one.Ready.MatchId)), new RulesetCatalog());
    Check(saved.RoomRules.BannedHeroes!.Order().SequenceEqual(new[] { ids[0], ids[1], ids[4] }.Order()),
        "draft bans lost in replay");
}

async Task CheckPractice()
{
    await using var player = await Connect();
    var deck = (await DecksFor(player, "standard_casual")).First(x => x.Id == "npc-zee-shaman");
    var request = new CreateMatchRequestDto("standard_casual", "practice-human", "Seat A", deck.HeroId,
        deck.Cards, RulesetIdentity.Standard, Practice: true);
    await player.SendAsync(CreateMatch, request with { Mode = "standard_ranked" }, ct);
    await Refused(player, "practice_requires_casual", ct);
    await player.SendAsync(CreateMatch, request with { ListedTitle = "public" }, ct);
    await Refused(player, "practice_requires_casual", ct);
    await player.SendAsync(CreateMatch, request, ct);
    await Expect(player, MatchReady, ct);
    await Expect(player, RoomInfo, ct);
    await Expect(player, StateSnapshot, ct);
    Check(player.Room!.Practice && player.State!.PlayerView!.Opponent.DisplayName == "平台陪练", "missing practice seat");
    await Expect(player, StateSnapshot, ct); // The sparring seat commits its own mulligan.
    await player.SendAsync(ProtocolMessageTypes.Action, new ClientActionDto { Kind = ClientActionKind.Mulligan }, ct);
    await Expect(player, EventBatch, ct);
    await Expect(player, StateSnapshot, ct);
    if (player.State!.ActiveSeat == 1)
    {
        await player.SendAsync(ProtocolMessageTypes.Action, new ClientActionDto { Kind = ClientActionKind.EndTurn }, ct);
        await Expect(player, EventBatch, ct);
        await Expect(player, StateSnapshot, ct);
    }
    await Expect(player, EventBatch, ct);
    await Expect(player, StateSnapshot, ct);
    Check(player.State.Version >= 2, "practice opponent did not move");
    // A bot turn may include several actions. Under load the next snapshot can already be queued
    // by the time the first one is read. Finish that turn before submitting a versioned concede.
    while (player.State.ActiveSeat == 2 && player.State.Phase != "finished")
    {
        await Expect(player, EventBatch, ct);
        await Expect(player, StateSnapshot, ct);
    }
    Check(player.State.ActiveSeat == 1 && player.State.Phase != "finished", "practice did not return control");
    string requestId = player.NextId();
    await player.SendAsync(ProtocolMessageTypes.Action, new ClientActionDto { Kind = ClientActionKind.Concede }, ct, requestId);
    await Expect(player, EventBatch, ct);
    var confirmation = await Expect(player, StateSnapshot, ct);
    Check(confirmation.RequestId == requestId && player.State is { Phase: "finished", EndReason: "concede" },
        "missing final practice confirmation");
    var replay = MatchJournal.Verify(journal.PathFor(Guid.Parse(player.Ready!.MatchId)), new RulesetCatalog());
    Check(replay.Phase == MatchPhase.Finished && replay.BuildSnapshot(1).WinnerSeat == 2, "practice replay");
}

async Task CheckReconnect()
{
    var pair = await Open("standard_casual");
    await using var one = pair[0];
    var seat = pair[1].Ready!;
    var before = pair[1].State!;
    await pair[1].DisposeAsync();
    await Expect(one, PeerStatus, ct);
    Check(!one.PeerOnline, "lost peer not detected");
    await using var fresh = await Connect();
    await fresh.SendAsync(ResumeMatch, new ResumeMatchRequestDto("wrong-token"), ct, matchId: seat.MatchId);
    await Refused(fresh, "resume_refused", ct);
    await fresh.SendAsync(ResumeMatch, new ResumeMatchRequestDto(seat.ResumeToken), ct, matchId: seat.MatchId);
    await Expect(fresh, MatchReady, ct);
    await Expect(fresh, RoomInfo, ct);
    await Expect(fresh, StateSnapshot, ct);
    await Expect(one, PeerStatus, ct);
    pair[1] = fresh;
    Agree(pair);
    Check(fresh.State!.RestoredProofs is { Count: 3 } && fresh.State.RestoredProofs.All(p => p.IsPlayerSafe()),
        "missing or unmasked resume history");
    Check(one.PeerOnline && before.PlayerView!.Hand.SequenceEqual(fresh.State!.PlayerView!.Hand), "resume changed opening");
    await fresh.DisposeAsync();
    await Expect(one, PeerStatus, ct);
    await Expect(one, EventBatch, ct);
    await Expect(one, StateSnapshot, ct);
    Check(one.State is { Phase: "finished", WinnerSeat: 1, EndReason: "disconnect" }, "disconnect timeout");
    var verified = MatchJournal.Verify(journal.PathFor(Guid.Parse(seat.MatchId)), new RulesetCatalog());
    Check(verified.BuildSnapshot(1).PublicHash == one.State!.PublicHash, "disconnect replay");
}

async Task CheckRejections()
{
    var pair = await Open("standard_casual", true);
    await using var one = pair[0];
    await using var two = pair[1];
    string match = one.Ready!.MatchId;
    var keep = new ClientActionDto { Kind = ClientActionKind.Mulligan };
    await one.SendAsync(ProtocolMessageTypes.Action, keep, ct, matchId: Guid.NewGuid().ToString());
    await Refused(one, "match_id_mismatch", ct);
    await one.SendAsync(ProtocolMessageTypes.Action, new { kind = "mulligan", seat = 2 }, ct);
    await Refused(one, "invalid_payload", ct);
    await one.SendAsync(ProtocolMessageTypes.Action, new { kind = 0 }, ct);
    await Refused(one, "invalid_payload", ct);
    await one.SendAsync(ProtocolMessageTypes.Action, keep with { MulliganEntityIds = [two.State!.PlayerView!.MulliganOffer[0]] }, ct);
    await Refused(one, "invalid_mulligan_entity", ct);
    await Exchange(pair, 1, keep, "same", 0);
    await Exchange(pair, 2, keep, "same", 0);
    await one.SendAsync(ProtocolMessageTypes.Action, keep, ct, "same", 0);
    await Expect(one, StateSnapshot, ct);
    Check(one.State!.Duplicate && one.State.Version == 1, "request executed twice");
    var end = new ClientActionDto { Kind = ClientActionKind.EndTurn };
    await one.SendAsync(ProtocolMessageTypes.Action, end, ct, "same", 0);
    await Refused(one, "request_id_reused", ct);
    await two.SendAsync(ProtocolMessageTypes.Action, end, ct, "old", 0);
    await Refused(two, "stale_version", ct);
    Check(two.State!.Version == 1, "not resynchronized");
    var wrong = pair[2 - one.State.ActiveSeat];
    await wrong.SendAsync(ProtocolMessageTypes.Action, end, ct);
    await Refused(wrong, "illegal_action", ct);
    await Exchange(pair, 2, new() { Kind = ClientActionKind.Concede }, "concede");
    Check(one.State!.WinnerSeat == 1 && one.State.EndReason == "concede", "concede failed");
    Check(MatchJournal.Verify(journal.PathFor(Guid.Parse(match)), new RulesetCatalog()).Phase == MatchPhase.Finished, "concede replay");
}

try
{
    await CheckHeroDraft();
    await CheckPractice();
    using (var offline = new LocalPractice())
    {
        Check(IPAddress.IsLoopback(offline.Endpoint.Address) && offline.Endpoint.Port > 0, "private practice listener");
        await using var probe = await MatchClient.ConnectAsync(offline.Endpoint, server.Rulesets, ct);
        var preset = (await DecksFor(probe, "standard_casual"))[0];
        await probe.SendAsync(CreateMatch, new CreateMatchRequestDto("standard_casual", "local-a", "Tester",
            preset.HeroId, preset.Cards, RulesetIdentity.Standard, Sideboards: preset.Sideboards), ct);
        await Refused(probe, "practice_only", ct);
        await ExternalSeat.Run(["--practice", offline.Endpoint.ToString(), Path.Combine(dir.FullName, "offline"), "standard_casual"]);
        Check(offline.Endpoint.Port != endpoint.Port, "practice connected to public host");
        Console.WriteLine("PASS offline-only practice, local rules, full match, ordinary rooms rejected");
    }
    await CheckRejections();
    await CheckReconnect();
    for (int i = 0; i < count; i++)
    {
        var mode = modes[i % modes.Count];
        var pair = await Open(mode, rotation: matrix ? i / modes.Count : -1);
        await using var one = pair[0];
        await using var two = pair[1];
        // Both clients send before reading either response.
        await Task.WhenAll(pair.Select(client => client.SendAsync(ProtocolMessageTypes.Action, new ClientActionDto
        {
            Kind = ClientActionKind.Mulligan, MulliganEntityIds = client.State!.PlayerView!.MulliganOffer.Take(i % 3).ToArray()
        }, ct, "mulligan", 0)));
        foreach (var client in pair)
        {
            await Expect(client, StateSnapshot, ct);
            await Expect(client, EventBatch, ct);
            await Expect(client, StateSnapshot, ct);
        }
        Agree(pair);
        for (int n = 0; one.State!.Phase != "finished" && n < 450; n++)
        {
            int seat = one.State.ActiveSeat;
            var current = pair[seat - 1].State!;
            var choice = Pick(current);
            await Exchange(pair, seat, choice.Intent(), "move-" + n);
        }
        Check(one.State!.Phase == "finished" && one.State.EndReason == "game_over", "no natural result");
        var path = journal.PathFor(Guid.Parse(one.Ready!.MatchId));
        var replay = MatchJournal.Verify(path, new RulesetCatalog());
        Check(replay.BuildSnapshot(2).PublicHash == two.State!.PublicHash, "replay result mismatch");
        if (count <= 10 || (i + 1) % 10 == 0) Console.WriteLine($"PASS {i + 1}/{count} {mode} v{one.State.Version} replay verified");
    }
    Check(publicEvents.IsSupersetOf(new[] { "card_play", "damage", "turn_start", "game_over" }), "missing public events");
    Check(journal.Standings().Sum(r => r.Wins + r.Losses + r.Ties) == 2 * Enumerable.Range(0,count)
        .Count(i => modes[i % modes.Count].EndsWith("_ranked")), "casual touched standings or ranked result missing");
    Console.WriteLine($"SERVER_INTEGRATION_TESTS PASS games={count} actions={actions} types={string.Join(",", kinds)}");
}
finally
{
    cancel.Cancel();
    await runner;
    dir.Delete(true);
}

internal static class TestChecks
{
    public static void Check(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }

    public static async Task<ProtocolEnvelope> Expect(MatchClient client, string type, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        var message = await client.ReadAsync(timeout.Token);
        if (message.Type != type)
            throw new InvalidDataException("At v" + client.State?.Version + " expected " + type + ", got " + message.Type +
                (message.Type == Error ? " " + message.Read<ErrorDto>().Code : ""));
        return message;
    }

    public static async Task Refused(MatchClient client, string code, CancellationToken ct)
    {
        var error = (await Expect(client, Error, ct)).Read<ErrorDto>();
        Check(error.Code == code, "Expected " + code + " got " + error.Code);
    }

    public static void Agree(MatchClient[] pair)
    {
        var a = pair[0].State!;
        var b = pair[1].State!;
        Check(a.Version == b.Version && a.ActiveSeat == b.ActiveSeat && a.Phase == b.Phase &&
            a.PublicHash == b.PublicHash && a.EventSequence == b.EventSequence && a.WinnerSeat == b.WinnerSeat,
            "public state diverged");
        string Json(object? value) => JsonSerializer.Serialize(value, ProtocolJson.Options);
        Check(Json(a.DeckProof) == Json(b.DeckProof) && Json(a.PlayerView!.Own) == Json(b.PlayerView!.Opponent)
            && Json(b.PlayerView.Own) == Json(a.PlayerView.Opponent), "incorrect seat projection");
        foreach (var client in pair)
        {
            var state = client.State!;
            var privateIds = pair[2 - client.Ready!.Seat].State!.PlayerView!.Hand.Select(e => e.EntityId).ToHashSet();
            Check(state.PlayerView!.Hand.All(card => card.ControllerSeat == client.Ready.Seat && !privateIds.Contains(card.EntityId))
                && state.LegalActions.All(o => !privateIds.Contains(o.SourceEntityId) && !privateIds.Contains(o.TargetEntityId)),
                "opponent hand leaked");
        }
    }

    public static LegalActionDto Pick(StateSnapshotDto state) =>
        PracticePilot.Choose(state) ?? throw new InvalidDataException("no legal move");
}
