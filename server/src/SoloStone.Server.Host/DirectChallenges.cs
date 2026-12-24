using System.Security.Cryptography;
using SoloStone.Server.Core;
using SoloStone.Server.Protocol;
using static SoloStone.Server.Protocol.ProtocolMessageTypes;

namespace SoloStone.Server.Host;

internal sealed partial class MatchRegistry
{
    // One directory per realm. A pending challenge has no public room number, no resume token and no journal.
    private sealed class Offer(Peer sender, Peer receiver, MatchRoom? room, ChallengeNoticeDto notice)
    {
        internal readonly Peer Sender = sender, Receiver = receiver;
        internal readonly ChallengeNoticeDto Notice = notice;
        internal MatchRoom? Room = room;
        internal ChallengeAnswerDto? Guest;
    }
    private readonly Dictionary<string, Peer> online = new(StringComparer.Ordinal);
    private readonly Dictionary<Peer, Offer> offers = new();
    internal int OnlineCount { get { lock (admission) return online.Count; } }
    internal int ChallengeCount { get { lock (admission) return offers.Count / 2; } }

    private bool Social(Peer peer, ProtocolEnvelope msg)
    {
        if (msg.Type is not (IdentityNonce or IdentifyPlayer or PlayerRoster or LeaveRoster or SendChallenge or AnswerChallenge))
            return false;
        if (options.PracticeOnly) throw new MatchException("practice_only");
        lock (admission)
        {
            if (peer.Room != null || msg.MatchId != null) throw new MatchException("connection_already_joined");
            var now = DateTimeOffset.UtcNow;
            switch (msg.Type)
            {
                case IdentityNonce:
                    peer.Nonce = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
                    peer.IdentityDeadline = now.AddSeconds(60);
                    peer.Send(IdentityNonce, new IdentityNonceDto(peer.Nonce), msg.RequestId);
                    return true;
                case IdentifyPlayer:
                    string? nonce = peer.Nonce;
                    peer.Nonce = null;
                    if (nonce == null || now >= peer.IdentityDeadline) throw new MatchException("identity_expired");
                    var card = PlayerIdentity.Verify(nonce, msg.Read<IdentifyPlayerDto>())
                        ?? throw new MatchException("invalid_identity");
                    if (offers.ContainsKey(peer)) throw new MatchException("challenge_pending");
                    if (peer.Identity != null && peer.Identity.Id != card.Id) throw new MatchException("identity_changed");
                    if (online.TryGetValue(card.Id, out var prior) && prior != peer) throw new MatchException("identity_online");
                    online[card.Id] = peer;
                    peer.Identity = card;
                    Roster(peer, null, msg.RequestId!);
                    return true;
                case LeaveRoster:
                    Disconnect(peer);
                    peer.Send(LeaveRoster, new { }, msg.RequestId);
                    return true;
            }
            if (peer.Identity == null) throw new MatchException("identity_required");
            if (msg.Type == PlayerRoster) Roster(peer, msg.Read<RosterQueryDto>().Id, msg.RequestId!);
            else if (msg.Type == SendChallenge) InvitePlayer(peer, msg.Read<ChallengeDto>(), msg.RequestId!, now);
            else Answer(peer, msg.Read<ChallengeAnswerDto>(), msg.RequestId!, now);
            return true;
        }
    }

    private void Roster(Peer peer, string? id, string request)
    {
        if (id != null && !PlayerIdentity.IsId(id)) throw new MatchException("invalid_player_id");
        var people = online.Values.Where(other => other != peer && (id == null || other.Identity!.Id == id)
                && other.Negotiated!.Overlaps(peer.Negotiated!))
            .Select(other => other.Identity! with { Busy = other.Room != null || offers.ContainsKey(other) })
            .OrderBy(card => card.Busy).ThenBy(card => card.Id, StringComparer.Ordinal).ToArray();
        peer.Send(PlayerRoster, new RosterDto(peer.Identity!, people), request);
    }

    private void InvitePlayer(Peer peer, ChallengeDto request, string key, DateTimeOffset now)
    {
        if (!Accepting) throw new MatchException("admissions_paused");
        if (!PlayerIdentity.IsId(request.Target) || !online.TryGetValue(request.Target, out var other))
            throw new MatchException("player_offline");
        if (peer == other) throw new MatchException("challenge_self");
        if (peer.InviteAfter > now) throw new MatchException("challenge_cooldown");
        if (other.Room != null || offers.ContainsKey(other) || offers.ContainsKey(peer)) throw new MatchException("player_busy");
        if (!peer.Negotiated!.Contains(request.RulesetId) || !other.Negotiated!.Contains(request.RulesetId))
            throw new MatchException("ruleset_mismatch");
        var me = peer.Identity!;
        var create = new CreateMatchRequestDto(request.Mode, me.Id, me.Name, request.HeroId,
            request.Cards, request.RulesetId, request.Rules, request.Sideboards);
        var room = new MatchRoom(create, catalog, Platform, options.ReconnectSeconds, log, projection);
        var notice = new ChallengeNoticeDto(Guid.NewGuid().ToString("N"), me, other.Identity!, request.Mode,
            room.RulesetId, room.Policy, now.AddSeconds(90));
        peer.InviteAfter = now.AddSeconds(3);
        Register(new Offer(peer, other, room, notice), key);
    }

    private void Answer(Peer peer, ChallengeAnswerDto response, string key, DateTimeOffset now)
    {
        if (!offers.TryGetValue(peer, out var offer) || response.Id != offer.Notice.Id)
            throw new MatchException("challenge_not_found");
        if (now >= offer.Notice.Expires) { End(offer, "expired", peer, key); return; }
        bool creator = peer == offer.Sender;
        if (!response.Accept)
        {
            bool withdrawn = creator ? offer.Room != null : offer.Guest != null;
            End(offer, withdrawn ? "cancelled" : "declined", peer, key);
            return;
        }
        if (creator && !offer.Notice.Assigned) throw new MatchException("challenge_not_recipient");
        if (creator ? offer.Room != null : offer.Guest != null) throw new MatchException("already_ready");
        if (!Accepting) throw new MatchException("admissions_paused");
        if (rooms.Count >= 256) throw new MatchException("server_full");
        if (creator)
        {
            var card = peer.Identity!;
            var setup = new CreateMatchRequestDto(offer.Notice.Mode, card.Id, card.Name, response.HeroId ?? "",
                response.Cards ?? [], offer.Notice.RulesetId, offer.Notice.Rules, response.Sideboards);
            offer.Room = new MatchRoom(setup, catalog, Platform, options.ReconnectSeconds, log, projection);
        }
        else
        {
            if (offer.Room == null && !offer.Notice.Rules.NeedsDraft())
            {
                // B can confirm before A. Check B against the same room admission rules without revealing a deck.
                var card = peer.Identity!;
                var pending = new CreateMatchRequestDto(offer.Notice.Mode, card.Id, card.Name, response.HeroId ?? "",
                    response.Cards ?? [], offer.Notice.RulesetId, offer.Notice.Rules, response.Sideboards);
                _ = new MatchRoom(pending, catalog, Platform, options.ReconnectSeconds, null, null);
            }
            offer.Guest = response;
        }
        if (offer.Room == null || offer.Guest == null)
        {
            Notify(offer, peer, key);
            return;
        }
        var guest = offer.Receiver.Identity!;
        var room = offer.Room;
        var selected = offer.Guest;
        var join = new JoinMatchRequestDto(room.Id.ToString(), guest.Id, guest.Name, selected.HeroId ?? "",
            selected.Cards ?? [], selected.Sideboards, offer.Notice.Mode);
        try { room.StartChallenge(offer.Sender, offer.Receiver, join, key, creator); }
        catch
        {
            if (creator) offer.Room = null;
            else offer.Guest = null;
            throw;
        }
        rooms[room.Id] = room;
        Finish(offer, "started", room.Id);
    }

    private void End(Offer offer, string reason, Peer? actor = null, string? request = null)
    {
        if (!offers.ContainsKey(offer.Sender)) return;
        Finish(offer, reason, null);
        foreach (var p in new[] { offer.Sender, offer.Receiver })
            p.Send(ChallengeEnded, new ChallengeEndDto(offer.Notice.Id, reason), p == actor ? request : null);
    }

    private void ExpireOffers(DateTimeOffset now, string? cancelAll = null)
    {
        lock (admission)
            foreach (var offer in offers.Values.Where(x => cancelAll != null || x.Notice.Expires <= now).Distinct().ToArray())
                End(offer, cancelAll ?? "expired");
    }

    internal void Disconnect(Peer peer)
    {
        lock (admission)
        {
            if (offers.TryGetValue(peer, out var active)) End(active, "disconnected");
            if (peer.Identity != null && online.GetValueOrDefault(peer.Identity.Id) == peer) online.Remove(peer.Identity.Id);
            peer.Nonce = null;
            peer.Identity = null;
        }
    }

    private void CheckOrdinaryAdmission(Peer peer, string? playerId)
    {
        if (offers.ContainsKey(peer)) throw new MatchException("challenge_pending");
        if (playerId?.StartsWith(PlayerIdentity.Prefix, StringComparison.OrdinalIgnoreCase) == true
            && playerId != peer.Identity?.Id) throw new MatchException("identity_required");
    }
}
