using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using SoloStone.Platform;
using SoloStone.Server.Core;
using SoloStone.Server.Host;
using SoloStone.Server.Protocol;
using static SoloStone.Server.Protocol.ProtocolMessageTypes;

internal static class ManagedPairingChecks
{
    public static async Task Run(CancellationToken ct)
    {
        var dir = Directory.CreateTempSubdirectory("hou-pairing-");
        try { await Execute(dir.FullName, ct); }
        finally { dir.Delete(true); }
    }

    private static async Task Execute(string folder, CancellationToken ct)
    {
        void Check(bool ok, string label) { if (!ok) throw new Exception("pairing: " + label); }
        using var platform = new PlatformService(new PlatformSettings(folder, 0, "127.0.0.1", 0, false));
        var console = new OperatorWeb();
        await using var web = console.Build(platform, 0);
        await web.StartAsync(ct);
        try
        {
            using var http = new HttpClient { BaseAddress = new Uri(web.Urls.Single()) };
            var json = ProtocolJson.Options;
            const string path = "/api/realms/primary/pairings";
            Check((await http.GetAsync(path, ct)).StatusCode == HttpStatusCode.Unauthorized, "anonymous roster");
            Check((await http.PostAsJsonAsync(path, new { }, ct)).StatusCode == HttpStatusCode.Unauthorized, "anonymous assignment");
            http.DefaultRequestHeaders.Add("X-Operator-Key", console.LocalKey);
            var ep = IPEndPoint.Parse(platform.Snapshot().Realms.Single().Endpoint!);
            async Task<ProtocolEnvelope> Receive(MatchClient c, string type)
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(TimeSpan.FromSeconds(15));
                var message = await c.ReadAsync(timeout.Token);
                Check(message.Type == type, "expected " + type + " received " + message.Type);
                return message;
            }
            async Task<MatchClient> Connect() => await MatchClient.ConnectAsync(ep, [RulesetIdentity.Standard], ct, PlayerIdentity.AssignmentClient);
            async Task<string> Login(MatchClient client)
            {
                using var k = ECDsa.Create(ECCurve.NamedCurves.nistP256);
                await client.SendAsync(IdentityNonce, new { }, ct);
                var nonce = (await Receive(client, IdentityNonce)).Read<IdentityNonceDto>();
                await client.SendAsync(IdentifyPlayer, PlayerIdentity.Sign(k, nonce, "测试玩家"), ct);
                return (await Receive(client, PlayerRoster)).Read<RosterDto>().Self.Id;
            }
            async Task<PairingDesk> View() => (await http.GetFromJsonAsync<PairingDesk>(path, json, ct))!;
            async Task<PairingView> Pair(PairPlayersRequest input)
            {
                var response = await http.PostAsJsonAsync(path, input, json, ct);
                Check(response.IsSuccessStatusCode, "schedule");
                return (await response.Content.ReadFromJsonAsync<PairingView>(json, ct))!;
            }
            async Task Reject(PairPlayersRequest input)
            {
                using var response = await http.PostAsJsonAsync(path, input, json, ct);
                Check(response.StatusCode == HttpStatusCode.BadRequest, "invalid assignment accepted");
            }
            async Task<ChallengeNoticeDto> Notice(MatchClient c, string id)
            {
                var frame = await Receive(c, ChallengeNotice);
                var n = frame.Read<ChallengeNoticeDto>();
                Check(n.Assigned && n.Id == id && !frame.Payload.TryGetProperty("cards", out _), "private notice");
                return n;
            }
            await using var a = await Connect();
            await using var b = await Connect();
            string one = await Login(a), two = await Login(b);
            var people = await View();
            Check(people.Players.Count == 2 && people.Players.All(p => !p.Busy), "online");
            var input = new PairPlayersRequest(Guid.NewGuid().ToString("N"), one, two, "standard_casual");
            await Reject(input with { PlayerB = one });
            await Reject(input with { PlayerB = "invalid" });
            await Reject(input with { Mode = "wild_ranked" });
            var first = await Pair(input);
            Check((await Pair(input)).Id == first.Id, "idempotent replay");
            await Reject(input with { PlayerA = two, PlayerB = one });
            await Reject(input with { RequestId = Guid.NewGuid().ToString("N") });
            Check(!(await Notice(a, first.Id)).SelfReady && !(await Notice(b, first.Id)).SelfReady, "initial wait");
            using (var cancel = await http.PostAsJsonAsync(path + "/" + first.Id + "/cancel", new { }, ct))
                Check(cancel.IsSuccessStatusCode, "operator cancel");
            await Receive(a, ChallengeEnded);
            await Receive(b, ChallengeEnded);
            Check((await Pair(input)).State == "operator_cancelled", "retry cannot recreate cancelled invitation");
            var second = await Pair(input with { RequestId = Guid.NewGuid().ToString("N") });
            await Notice(a, second.Id);
            await Notice(b, second.Id);
            await a.SendAsync(AnswerChallenge, new ChallengeAnswerDto(second.Id, true, "HERO_08", []), ct);
            await Receive(a, Error);
            Check((await View()).Requests.Single(r => r.Id == second.Id) is { ReadyA: false, ReadyB: false }, "bad deck not ready");
            await b.SendAsync(Decks, new DeckListRequestDto(input.Mode), ct);
            var decks = (await Receive(b, Decks)).Read<DeckListDto>().Decks;
            var selected = decks.First();
            var answer = new ChallengeAnswerDto(second.Id, true, selected.HeroId, selected.Cards, selected.Sideboards);
            await b.SendAsync(AnswerChallenge, answer, ct);
            Check((await Notice(a, second.Id)) is { SelfReady: false, OtherReady: true }, "A receives B ready");
            Check((await Notice(b, second.Id)) is { SelfReady: true, OtherReady: false }, "B ready");
            Check(platform.Snapshot().Realms.Single().Rooms.Count == 0 && (await View()).Players.All(p => p.Busy),
                "no early room");
            await b.SendAsync(AnswerChallenge, answer, ct);
            Check((await Receive(b, Error)).Read<ErrorDto>().Code == "already_ready", "duplicate ready");
            await a.SendAsync(AnswerChallenge, answer, ct);
            foreach (var c in new[] { a, b })
            {
                await Receive(c, MatchReady);
                await Receive(c, RoomInfo);
                await Receive(c, StateSnapshot);
            }
            var matched = (await View()).Requests.Single(r => r.Id == second.Id);
            Check(matched is { ReadyA: true, ReadyB: true, State: "started" } && a.Ready!.Seat == 1 &&
                b.Ready!.Seat == 2 && matched.MatchId.ToString() == a.Ready.MatchId && a.Ready.MatchId == b.Ready.MatchId,
                "assigned seats independent of readiness order");
            await b.SendAsync(ProtocolMessageTypes.Action, new ClientActionDto { Kind = ClientActionKind.Concede }, ct);
            foreach (var c in new[] { a, b })
            {
                await Receive(c, EventBatch);
                await Receive(c, StateSnapshot);
                Check(c.State!.WinnerSeat == 1, "settled");
            }
            Check(platform.Replay("primary", matched.MatchId!.Value).BuildSnapshot(1).WinnerSeat == 1, "matched result");
            Console.WriteLine("PASS operator scheduling over HTTP, authorization, idempotency, cancel, seat B first, both ready and replay");
        }
        finally { await web.StopAsync(); }
    }
}
