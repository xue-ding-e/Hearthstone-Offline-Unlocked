using System.Net;
using System.Security.Cryptography;
using SoloStone.Practice;
using SoloStone.Server.Protocol;
using static SoloStone.Server.Protocol.ProtocolMessageTypes;

// Run as two independent processes against an explicitly named test deployment. No host or engine is created here.
internal static class ExternalSeat
{
    private static void Check(bool success, string code)
    {
        if (!success) throw new InvalidDataException(code);
    }

    private static async Task<ProtocolEnvelope> Expect(MatchClient client, string type, CancellationToken ct)
    {
        var message = await client.ReadAsync(ct);
        if (message.Type == Error) throw new InvalidDataException(message.Read<ErrorDto>().Code);
        Check(message.Type == type, "unexpected_reply");
        return message;
    }

    public static async Task Run(string[] args)
    {
        bool practice = args is ["--practice", _, _] or ["--practice", _, _, "standard_casual" or "classic_casual"];
        if (practice) args = ["--seat", "A", args[1], Guid.NewGuid().ToString("N"), "1", args[2],
            args.Length == 4 ? args[3] : "standard_casual"];
        bool secure = args.Length > 0 && args[0] is "--secure-seat" or "--arranged-seat";
        bool arranged = secure && args[0] == "--arranged-seat";
        if (args is not ["--seat" or "--secure-seat" or "--arranged-seat", "A" or "B", var address, var lane, var total, var folder, var mode]
            || !Guid.TryParseExact(lane, "N", out _) || !int.TryParse(total, out int count) || count is < 1 or > 100)
            throw new ArgumentException("--seat A|B IP:PORT TEST_ID_N GAMES RESULT_DIR MODE");
        var endpoint = secure ? null : IPEndPoint.Parse(address);
        if (endpoint != null && !NetworkScope.IsPrivate(endpoint.Address)) throw new ArgumentException("Trusted network required");
        string? access = null;
        if (secure)
        {
            _ = WebSocketMatchTransport.Site(address);
            string path = Environment.GetEnvironmentVariable("HOU_TEST_ACCESS_FILE") ?? "";
            if (!Path.IsPathFullyQualified(path)) throw new ArgumentException("Set HOU_TEST_ACCESS_FILE to a local test credential.");
            var input = new FileInfo(path);
            if (input.LinkTarget != null || !input.Exists || input.Length is < 24 or > 28)
                throw new ArgumentException("Invalid test access file.");
            access = File.ReadAllText(path).Trim();
            if (!WebSocketMatchTransport.ValidTicket(access)) throw new ArgumentException("Invalid test code.");
        }
        bool creator = args[1] == "A";
        string destination = Directory.CreateDirectory(Path.Combine(folder, args[1])).FullName;
        string rule = PlayerFormats.RulesetFor(mode);
        for (int game = 0; game < count; game++)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(practice || secure ? 5 : 2));
            var ct = timeout.Token;
            await using var client = secure
                ? await WebSocketMatchTransport.ConnectAsync(address, access!, [rule], ct, PlayerIdentity.AssignmentClient)
                : await MatchClient.ConnectAsync(endpoint!, [rule], ct, "solostone-player-sample");
            string label = "test-" + lane + "-" + game;
            await client.SendAsync(Decks, new DeckListRequestDto(mode), ct);
            var pool = (await Expect(client, Decks, ct)).Read<DeckListDto>();
            Check(pool.Mode == mode && pool.Decks.Count > 0, "no_available_presets");
            Check(pool.PlatformRules?.NeedsDraft() != true, "sample_requires_ordinary_room");
            var picked = pool.Decks.FirstOrDefault(d => d.Id == (creator ? "npc-recipe-burn-mage" : "npc-zee-shaman"))
                ?? pool.Decks[creator || pool.Decks.Count == 1 ? 0 : 1];
            if (arranged)
            {
                using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
                await client.SendAsync(IdentityNonce, new { }, ct);
                var nonce = (await Expect(client, IdentityNonce, ct)).Read<IdentityNonceDto>();
                string LocalLabel(string slot) => "QA-" + lane[..12] + "-" + slot;
                await client.SendAsync(IdentifyPlayer, PlayerIdentity.Sign(key, nonce, LocalLabel(args[1])), ct);
                var roster = (await Expect(client, PlayerRoster, ct)).Read<RosterDto>();
                Check(roster.Self.Id == PlayerIdentity.Id(key), "test_identity");
                Console.WriteLine("READY scheduled test " + args[1]);
                var notice = (await Expect(client, ChallengeNotice, ct)).Read<ChallengeNoticeDto>();
                Check(notice.Assigned && notice.Mode == mode && notice.From.Name == LocalLabel("A") &&
                    notice.To.Name == LocalLabel("B") && (creator ? notice.From : notice.To).Id == roster.Self.Id,
                    "unexpected_schedule");
                await client.SendAsync(AnswerChallenge,
                    new ChallengeAnswerDto(notice.Id, true, picked.HeroId, picked.Cards, picked.Sideboards), ct);
                while (true)
                {
                    var update = await client.ReadAsync(ct);
                    if (update.Type == MatchReady) break;
                    Check(update.Type == ChallengeNotice && update.Read<ChallengeNoticeDto>().Id == notice.Id, "unexpected_control");
                }
                Check(client.Ready!.Seat == (creator ? 1 : 2), "assigned_seat");
            }
            else if (creator)
            {
                await client.SendAsync(CreateMatch, new CreateMatchRequestDto(mode, "test-a", "Seat A",
                    picked.HeroId, picked.Cards, rule, Sideboards: picked.Sideboards, ListedTitle: practice ? null : label,
                    Practice: practice), ct);
            }
            else
            {
                LobbyEntryDto? entry;
                do
                {
                    await client.SendAsync(Lobby, new { }, ct);
                    var list = (await Expect(client, Lobby, ct)).Read<LobbyDto>();
                    entry = list.Rooms.SingleOrDefault(x => x.Title == label && x.Mode == mode);
                    if (entry == null) await Task.Delay(100, ct);
                } while (entry == null);
                await client.SendAsync(JoinMatch, new JoinMatchRequestDto(entry.MatchId, "test-b", "Seat B",
                    picked.HeroId, picked.Cards, picked.Sideboards, mode), ct);
            }
            if (!arranged) await Expect(client, MatchReady, ct);
            await Expect(client, RoomInfo, ct);
            string id = Guid.Parse(client.Ready!.MatchId).ToString("N");
            using var receipts = new StreamWriter(new FileStream(Path.Combine(destination, id + ".jsonl"), FileMode.CreateNew));
            long lastVersion = -1, revision = -1;
            while (true)
            {
                var message = await client.ReadAsync(ct);
                if (message.Type == Error) throw new InvalidOperationException(message.Read<ErrorDto>().Code);
                if (message.Type != StateSnapshot) continue;
                var state = client.State!;
                if (state.Phase == "waiting_for_players") continue;
                foreach (var proof in (state.OpeningProofs ?? []).Append(state.DeckProof!))
                {
                    if (proof.Revision == revision) continue;
                    Check(proof.IsPlayerSafe() && proof.Revision == ++revision, "wrong player proof");
                    receipts.Write(ProtocolJson.PlayerReceiptLine(proof));
                }
                if (state.Phase == "finished")
                {
                    Check(state.EndReason == "game_over", "abnormal termination");
                    var line = $"{id} {state.Version} {state.WinnerSeat} {state.PublicHash} {revision + 1}";
                    File.AppendAllText(Path.Combine(destination, "results.txt"), line + "\n");
                    Console.WriteLine($"PASS {args[1]} {mode} {game + 1}/{count} v{state.Version} proofs={revision + 1}");
                    break;
                }
                if (state.Version == lastVersion || !state.LegalActions.Any(x => x.Kind != ClientActionKind.Concede)) continue;
                var action = (PracticePilot.Choose(state) ?? throw new InvalidDataException("missing_option")).Intent();
                if (action.Kind == ClientActionKind.Mulligan)
                    action = action with { MulliganEntityIds = state.PlayerView!.MulliganOffer.Take(game % 3).ToArray() };
                lastVersion = state.Version;
                await client.SendAsync(ProtocolMessageTypes.Action, action, ct);
            }
        }
    }
}
