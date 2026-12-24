using System.Net;
using System.Security.Cryptography;
using SoloStone.Server.Core;
using SoloStone.Server.Host;
using SoloStone.Server.Protocol;
using static SoloStone.Server.Protocol.ProtocolMessageTypes;
using static TestChecks;

internal static class ChallengeChecks
{
    internal static async Task Run()
    {
        using var cancel = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        var ct = cancel.Token;
        using var host = new GameServer(new(IPAddress.Loopback, 0, null));
        var endpoint = host.Start();
        var run = host.RunAsync(ct);
        try
        {
            async Task<MatchClient> Connect() => await MatchClient.ConnectAsync(endpoint, host.Rulesets, ct);
            async Task<IdentifyPlayerDto> Login(MatchClient c, ECDsa privateKey, string label)
            {
                await c.SendAsync(IdentityNonce, new { }, ct);
                var nonce = (await Expect(c, IdentityNonce, ct)).Read<IdentityNonceDto>();
                var proof = PlayerIdentity.Sign(privateKey, nonce, label);
                await c.SendAsync(IdentifyPlayer, proof, ct);
                var response = (await Expect(c, PlayerRoster, ct)).Read<RosterDto>();
                Check(response.Self.Id == PlayerIdentity.Id(privateKey) && response.Self.Name == label, "player signature");
                return proof;
            }
            async Task Ended(MatchClient c, string reason)
            {
                var ended = (await Expect(c, ChallengeEnded, ct)).Read<ChallengeEndDto>();
                Check(ended.Reason == reason, "challenge end: " + reason);
            }
            async Task<ChallengeNoticeDto> Offer(MatchClient from, MatchClient to, ChallengeDto challenge)
            {
                await from.SendAsync(SendChallenge, challenge, ct);
                var sender = (await Expect(from, ChallengeNotice, ct)).Read<ChallengeNoticeDto>();
                var message = await Expect(to, ChallengeNotice, ct);
                var notice = message.Read<ChallengeNoticeDto>();
                Check(!message.Payload.TryGetProperty("cards", out _) && !message.Payload.TryGetProperty("hero_id", out _)
                    && !message.Payload.TryGetProperty("sideboards", out _) && notice.Id == sender.Id &&
                    notice.To.Id == challenge.Target && notice.Expires > DateTimeOffset.UtcNow, "private invitation");
                return notice;
            }
            using var keyA = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            using var keyB = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            using var keyC = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            var aId = PlayerIdentity.Id(keyA);
            var bId = PlayerIdentity.Id(keyB);
            var cId = PlayerIdentity.Id(keyC);
            await using var a = await Connect();
            await using var b = await Connect();
            await using var c = await Connect();
            await c.SendAsync(PlayerRoster, new RosterQueryDto(), ct);
            await Refused(c, "identity_required", ct);
            var login = await Login(a, keyA, "炉边玩家");
            await b.SendAsync(IdentityNonce, new { }, ct);
            var challenge = (await Expect(b, IdentityNonce, ct)).Read<IdentityNonceDto>();
            await b.SendAsync(IdentifyPlayer, login, ct);
            await Refused(b, "invalid_identity", ct);
            await b.SendAsync(IdentifyPlayer, PlayerIdentity.Sign(keyA, challenge, "同名玩家"), ct);
            await Refused(b, "identity_expired", ct);
            await b.SendAsync(IdentityNonce, new { }, ct);
            var fresh = (await Expect(b, IdentityNonce, ct)).Read<IdentityNonceDto>();
            await b.SendAsync(IdentifyPlayer, PlayerIdentity.Sign(keyA, fresh, "冒名"), ct);
            await Refused(b, "identity_online", ct);
            await b.SendAsync(CreateMatch, new CreateMatchRequestDto("standard_casual", aId, "假名", "", [], RulesetIdentity.Standard), ct);
            await Refused(b, "identity_required", ct);
            await Login(b, keyB, "炉边玩家"); // Same names must not permit mistaken admission.
            await Login(c, keyC, "旁观者");
            await a.SendAsync(PlayerRoster, new RosterQueryDto(bId), ct);
            var roster = (await Expect(a, PlayerRoster, ct)).Read<RosterDto>();
            Check(roster.Players.Single().Id == bId && host.OnlineCount == 3, "specific player lookup");
            await a.SendAsync(Decks, new DeckListRequestDto("standard_casual"), ct);
            var decks = (await Expect(a, Decks, ct)).Read<DeckListDto>().Decks;
            var d = decks[0];
            var second = decks[1];
            var offer = new ChallengeDto(bId, "standard_casual", RulesetIdentity.Standard, d.HeroId, d.Cards, d.Sideboards);
            await a.SendAsync(SendChallenge, offer with { Target = aId }, ct);
            await Refused(a, "challenge_self", ct);
            var first = await Offer(a, b, offer);
            Check(host.RoomCount == 0 && host.ChallengeCount == 1, "pending invitation is not a room");
            await c.SendAsync(Lobby, new { }, ct);
            Check((await Expect(c, Lobby, ct)).Read<LobbyDto>().Rooms.Count == 0, "not listed in lobby");
            await c.SendAsync(AnswerChallenge, new ChallengeAnswerDto(first.Id, true), ct);
            await Refused(c, "challenge_not_found", ct);
            await c.SendAsync(SendChallenge, offer, ct);
            await Refused(c, "player_busy", ct);
            await a.SendAsync(AnswerChallenge, new ChallengeAnswerDto(first.Id, true), ct);
            await Refused(a, "challenge_not_recipient", ct);
            await b.SendAsync(AnswerChallenge, new ChallengeAnswerDto(first.Id, false), ct);
            await Ended(a, "declined");
            await Ended(b, "declined");
            var reverse = await Offer(b, a, offer with { Target = aId });
            await b.SendAsync(AnswerChallenge, new ChallengeAnswerDto(reverse.Id, false), ct);
            await Ended(a, "cancelled");
            await Ended(b, "cancelled");
            await Offer(c, a, offer with { Target = aId });
            host.Configure(new(), false);
            await Ended(c, "policy_changed");
            await Ended(a, "policy_changed");
            await a.SendAsync(SendChallenge, offer, ct);
            await Refused(a, "admissions_paused", ct);
            host.Configure(new(), true);
            await c.SendAsync(LeaveRoster, new { }, ct);
            await Expect(c, LeaveRoster, ct);
            await a.SendAsync(SendChallenge, offer with { Target = cId }, ct);
            await Refused(a, "player_offline", ct);
            await using (var back = await Connect())
            {
                await Login(back, keyC, "改名后");
                var abort = await Offer(back, a, offer with { Target = aId });
                Check(abort.From.Id == cId, "public player number stays stable");
            }
            await Ended(a, "disconnected");
            await Login(c, keyC, "旁观者");
            await Task.Delay(3100, ct);
            var final = await Offer(a, b, offer);
            await b.SendAsync(AnswerChallenge, new ChallengeAnswerDto(final.Id, true, d.HeroId, []), ct);
            await Expect(b, Error, ct);
            Check(host.RoomCount == 0 && host.ChallengeCount == 1, "invalid answer cannot pin sender");
            await b.SendAsync(AnswerChallenge, new ChallengeAnswerDto(final.Id, true, second.HeroId, second.Cards, second.Sideboards), ct);
            foreach (var peer in new[] { a, b })
            {
                await Expect(peer, MatchReady, ct);
                await Expect(peer, RoomInfo, ct);
                await Expect(peer, StateSnapshot, ct);
            }
            Check(a.Ready!.Seat == 1 && b.Ready!.Seat == 2 && a.Ready.MatchId == b.Ready.MatchId
                && host.ChallengeCount == 0 && host.RoomCount == 1 && !host.ActiveRooms.Single().Listed,
                "a single private match starts");
            Check(a.State!.Phase == "mulligan" && b.State!.Phase == "mulligan", "targeted game started");
            await c.SendAsync(JoinMatch, new JoinMatchRequestDto(a.Ready.MatchId, cId, "guest", d.HeroId, d.Cards, d.Sideboards), ct);
            await Refused(c, "match_full", ct);
            await a.SendAsync(ProtocolMessageTypes.Action, new ClientActionDto { Kind = ClientActionKind.Concede }, ct);
            foreach (var peer in new[] { a, b })
            {
                await Expect(peer, EventBatch, ct);
                await Expect(peer, StateSnapshot, ct);
            }
            Check(a.State!.WinnerSeat == 2 && b.State!.WinnerSeat == 2, "private match settled on both sides");
            Console.WriteLine("PASS stable player numbers, verified identities, direct challenges, privacy, cancel, decline, disconnect and settlement");
        }
        finally { cancel.Cancel(); await run; }
    }
}
