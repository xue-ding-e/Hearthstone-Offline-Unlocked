using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using SoloStone.Platform;
using SoloStone.Server.Core;
using SoloStone.Server.Host;
using SoloStone.Server.Protocol;
using SoloStone.Server.Rules;
using static SoloStone.Server.Protocol.ProtocolMessageTypes;

static void Check(bool ok, string test)
{
    if (!ok) throw new InvalidOperationException(test);
}
static async Task<ProtocolEnvelope> Receive(MatchClient client, string expected, CancellationToken ct)
{
    var message = await client.ReadAsync(ct);
    Check(message.Type == expected, "Got " + message.Type + " instead of " + expected +
        (message.Type == Error ? " " + message.Read<ErrorDto>().Code : ""));
    return message;
}

using var timer = new CancellationTokenSource(TimeSpan.FromMinutes(2));
var ct = timer.Token;
var options = ProtocolJson.Options;
await ManagedPairingChecks.Run(ct);
var directory = Directory.CreateTempSubdirectory("solo-platform-");
var config = new PlatformSettings(directory.FullName, 0, "127.0.0.1", 0, false);
Guid gameId = default;
try
{
    using (var service = new PlatformService(config))
    {
        await LanAccessChecks.Run(directory.FullName, service);
        var keyPath = Path.Combine(directory.FullName, "operator.key");
        var managedKey = Convert.ToHexStringLower(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
        File.WriteAllText(keyPath, "invalid");
        static void RefuseKey(string path)
        {
            try { OperatorWeb.FromKeyFile(path); throw new InvalidOperationException("bad operator key accepted"); }
            catch (InvalidDataException) { }
        }
        RefuseKey(keyPath);
        File.WriteAllText(keyPath, managedKey + "\n");
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(keyPath, UnixFileMode.UserRead | UnixFileMode.GroupRead);
            RefuseKey(keyPath);
            File.SetUnixFileMode(keyPath, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
        var console = OperatorWeb.FromKeyFile(keyPath);
        Check(console.LocalKey == managedKey && new OperatorWeb().LocalKey != managedKey, "key source isolation");
        File.Delete(keyPath);
        await using var app = console.Build(service, 0);
        await app.StartAsync(ct);
        try
        {
            using var http = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
            async Task<T> Get<T>(string url) => (await http.GetFromJsonAsync<T>(url, options, ct))!;
            async Task Post<T>(string url, T value, HttpStatusCode expected = HttpStatusCode.OK)
            {
                using var response = await http.PostAsJsonAsync(url, value, options, ct);
                Check(response.StatusCode == expected, url + " " + response.StatusCode + " " + await response.Content.ReadAsStringAsync(ct));
            }
            Check((await http.GetAsync("/api/status", ct)).StatusCode == HttpStatusCode.Unauthorized, "anonymous console access");
            Check((await http.GetStringAsync("/", ct)).Contains("对战平台管理"), "missing UI");
            Check((await http.GetStringAsync("/app.js", ct)).Contains("renderDetail"), "missing operator script");
            Check((await http.GetStringAsync("/app.css", ct)).Contains(".digest"), "missing console styles");
            http.DefaultRequestHeaders.Add("X-Operator-Key", console.LocalKey);
            http.DefaultRequestHeaders.Add("Origin", "http://other.invalid");
            Check((await http.GetAsync("/api/status", ct)).StatusCode == HttpStatusCode.Forbidden, "foreign origin");
            http.DefaultRequestHeaders.Remove("Origin");
            await Post("/api/realms", new RealmSettings("wild", "同期狂野", "127.0.0.1", 0,
                [RulesetIdentity.Wild], new(BannedHeroes: ["HERO_01"])));
            var status = await Get<PlatformView>("/api/status");
            Check((await Get<PolicyItem[]>("/api/realms/primary/catalog/hero?q=法师")).Any(r => r.Id == "HERO_08"),
                "hero catalogue");
            Check((await Get<PolicyItem[]>("/api/realms/wild/catalog/deck?q=npc-wild")).All(r => r.Group == "狂野"),
                "cross-realm catalogue");
            Check((await Get<PolicyItem[]>("/api/realms/primary/catalog/card?q=CORE_CS2_188")).Any(r => r.Id == "CORE_CS2_188"),
                "catalogue ignores available card");
            Check(status.Realms.Count == 2 && status.Realms.All(x => x.Running), "multi-realm hosting");
            var ep = IPEndPoint.Parse(status.Realms.Single(x => x.Settings.Id == "primary").Endpoint!);
            var other = IPEndPoint.Parse(status.Realms.Single(x => x.Settings.Id == "wild").Endpoint!);
            Check(!Equals(ep, other), "shared port");
            await using (var wild = await MatchClient.ConnectAsync(other, status.Rulesets, ct))
            {
                Check(wild.Hello.RulesetIds.SequenceEqual([RulesetIdentity.Wild])
                    && wild.Hello.PlatformRules.BannedHeroes!.Contains("HERO_01"), "cross-realm policy");
            }
            await Post("/api/realms/wild/power?enabled=false", new { });
            Check(!service.Snapshot().Realms.Single(x => x.Settings.Id == "wild").Running, "realm still active");
            await Post("/api/realms/wild/power?enabled=true", new { });
            await using var a = await MatchClient.ConnectAsync(ep, status.Rulesets, ct);
            await using var b = await MatchClient.ConnectAsync(ep, status.Rulesets, ct);
            await using var observer = await MatchClient.ConnectAsync(ep, status.Rulesets, ct);
            var catalog = new RulesetCatalog();
            var pick = catalog.Presets(MatchMode.StandardRanked).First(p => p.Id == "npc-recipe-burn-mage");
            var request = new CreateMatchRequestDto("standard_ranked", "alpha", "A", pick.HeroId, pick.Cards,
                RulesetIdentity.Standard, ListedTitle: "自由组牌房");
            await a.SendAsync(CreateMatch, request, ct);
            await Receive(a, MatchReady, ct);
            await Receive(a, RoomInfo, ct);
            await Receive(a, StateSnapshot, ct);
            gameId = Guid.Parse(a.Ready!.MatchId);
            var url = "/api/realms/primary/matches/" + gameId;
            await b.SendAsync(Lobby, new { }, ct);
            Check((await Receive(b, Lobby, ct)).Read<LobbyDto>().Rooms.Single().MatchId == a.Ready.MatchId, "public lobby");
            await Post("/api/realms/primary/power?enabled=false", new { }, HttpStatusCode.BadRequest);
            await Post("/api/realms/primary/rules", new RuleUpdate(new(BannedHeroes: [pick.HeroId]), false));
            await observer.SendAsync(CreateMatch, request, ct);
            Check((await Receive(observer, Error, ct)).Read<ErrorDto>().Code == "admissions_paused", "new match during drain");
            await Post("/api/realms/primary/rules", new RuleUpdate(new(BannedHeroes: [pick.HeroId]), true));
            await observer.SendAsync(CreateMatch, request, ct);
            Check((await Receive(observer, Error, ct)).Read<ErrorDto>().Code == "banned_hero", "new room ignored policy");
            await b.SendAsync(Decks, new DeckListRequestDto("standard_casual", a.Ready.MatchId), ct);
            var prev = (await Receive(b, Decks, ct)).Read<DeckListDto>();
            Check(prev.Room != null && !prev.Room.Rules.BannedHeroes!.Contains(pick.HeroId), "mutated live policy");
            await b.SendAsync(JoinMatch, new JoinMatchRequestDto(a.Ready.MatchId,"beta","B",pick.HeroId,pick.Cards,
                Mode: "standard_ranked"), ct);
            await Receive(b, MatchReady, ct);
            await Receive(b, RoomInfo, ct);
            var first = await Receive(a, StateSnapshot, ct);
            var second = await Receive(b, StateSnapshot, ct);
            var safe = await Get<OperatorView>(url);
            var full = await Get<OperatorView>(url + "?reveal=true");
            Check(!safe.Revealed && safe.A == null && safe.B == null && safe.Receipt!.Order == null, "privacy mode leaked cards");
            Check(full.Revealed && full.Receipt?.Order?.A.Count > 0 && full.A != null && full.B != null, "operator view incomplete");
            Check((await Get<OperatorView>(url + "?reveal=true&revision=0")).Receipt!.Stage == "submitted", "missing first proof");
            var allPublic = JsonSerializer.Serialize(new { first, second, safe, prev, status }, options);
            foreach (var d in full.Receipt!.Digests)
                Check(!allPublic.Contains(d.Sha256) && !allPublic.Contains(d.Md5) && !allPublic.Contains(d.Salt)
                    && !d.Salt.Contains('*') && !d.Md5.Contains('*') && !d.Sha256.Contains('*'), "full commitment in player data");
            Check(a.State!.DeckProof!.IsPlayerSafe() && b.State!.DeckProof!.IsPlayerSafe(), "player projection");

            await a.SendAsync("inspect", new { reveal = true }, ct);
            Check((await Receive(a, Error, ct)).Read<ErrorDto>().Code == "connection_already_joined", "operator command accepted on game socket");
            await b.SendAsync(ProtocolMessageTypes.Action, new ClientActionDto { Kind = ClientActionKind.Concede }, ct);
            foreach (var player in new[] { a, b })
            {
                await Receive(player, EventBatch, ct);
                await Receive(player, StateSnapshot, ct);
            }
            await Post(url + "/verify", new { });
            string receipts = string.Join("\n", service.Replay("primary", gameId).CompletedOpenings()
                .Select(o => JsonSerializer.Serialize(o.Proof, options)));
            async Task<HttpResponseMessage> Compare(string payload)
            {
                using var content = new StringContent(payload);
                content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("text/plain");
                return await http.PostAsync(url + "/compare", content, ct);
            }
            using var good = await Compare(receipts);
            Check(good.IsSuccessStatusCode, "operator receipt comparison failed");
            using var bad = await Compare(receipts.Replace("shuffled", "dealt"));
            Check(bad.StatusCode == HttpStatusCode.BadRequest && (await bad.Content.ReadAsStringAsync(ct)).Contains("receipt_mismatch_1"),
                "altered receipt comparison accepted");
            var ranks = await Get<RankLine[]>("/api/realms/primary/standings");
            Check(ranks.Length == 2 && ranks.Single(r => r.PlayerId == "alpha").Wins == 1, "missing ranked settlement");
            var history = await Get<ArchivedMatch[]>("/api/realms/primary/history");
            Check(history.Single().Id == gameId && history.Single().Phase == "finished", "missing completed match");
            Check((await Get<ArchivedMatch[]>("/api/realms/wild/history")).Length == 0, "cross-realm log leak");
            await observer.SendAsync(Lobby, new { }, ct);
            Check((await Receive(observer, Lobby, ct)).Read<LobbyDto>().Rooms.Count == 0, "closed lobby listing");
        }
        finally { await app.StopAsync(); }
    }
    using (var again = new PlatformService(config))
    {
        Check(again.Snapshot().Realms.Count == 2, "configuration not persisted");
        var result = again.Inspect("primary", gameId, true, 1);
        Check(result.Phase == "finished" && result.Receipt!.Stage == "shuffled", "archived view after restart");
    }
    Console.WriteLine("PLATFORM PASS two realms, isolated rules, lobby, role visibility, live policy, result, restart and replay");
}
finally { directory.Delete(true); }
