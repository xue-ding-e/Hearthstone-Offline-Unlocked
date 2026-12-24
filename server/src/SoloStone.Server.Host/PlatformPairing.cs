using System.Text.Json;
using SoloStone.Server.Core;
using SoloStone.Server.Protocol;

namespace SoloStone.Server.Host;

public sealed record PairPlayersRequest(string RequestId, string PlayerA, string PlayerB,
    string Mode, RoomRulesDto? Rules = null);
public sealed record PairingView(string Id, bool Assigned, PlayerCardDto PlayerA, PlayerCardDto PlayerB,
    string Mode, bool ReadyA, bool ReadyB, DateTimeOffset Expires, string State, Guid? MatchId);
public sealed record PairingDesk(IReadOnlyList<PlayerCardDto> Players, IReadOnlyList<string> Modes,
    IReadOnlyList<PairingView> Requests);

// The platform and friends share the same per-realm reservations, deadline, notification,
// admission, ban/pick, room creation and cancellation. Only the way the first seat becomes ready differs.
internal sealed partial class MatchRegistry
{
    private readonly Dictionary<string, (string Body, string Id)> requests = new(StringComparer.Ordinal);
    private readonly Queue<PairingView> recent = new();

    private void Register(Offer offer, string? requestId = null)
    {
        offers.Add(offer.Sender, offer);
        offers.Add(offer.Receiver, offer);
        Notify(offer, offer.Sender, requestId);
    }

    private static void Notify(Offer offer, Peer actor, string? request)
    {
        foreach (var peer in new[] { offer.Sender, offer.Receiver })
        {
            var notice = offer.Notice;
            if (notice.Assigned)
            {
                bool first = peer == offer.Sender;
                notice = notice with
                {
                    SelfReady = first ? offer.Room != null : offer.Guest != null,
                    OtherReady = first ? offer.Guest != null : offer.Room != null
                };
            }
            peer.Send(ProtocolMessageTypes.ChallengeNotice, notice, peer == actor ? request : null);
        }
    }

    private static PairingView View(Offer offer, string state = "pending", Guid? match = null)
    {
        var n = offer.Notice;
        return new(n.Id, n.Assigned, n.From, n.To, n.Mode, offer.Room != null, offer.Guest != null, n.Expires, state, match);
    }

    private void Finish(Offer offer, string state, Guid? match)
    {
        offers.Remove(offer.Sender);
        offers.Remove(offer.Receiver);
        recent.Enqueue(View(offer, state, match));
        while (recent.Count > 100)
        {
            var old = recent.Dequeue();
            foreach (var item in requests.Where(row => row.Value.Id == old.Id).ToArray()) requests.Remove(item.Key);
        }
    }

    private PairingView GetPairing(string id) =>
        offers.Values.FirstOrDefault(o => o.Notice.Id == id) is Offer active ? View(active) :
        recent.FirstOrDefault(r => r.Id == id) ?? throw new MatchException("challenge_not_found");

    internal PairingDesk Desk()
    {
        lock (admission)
        {
            ExpireOffers(DateTimeOffset.UtcNow);
            var people = online.Values.Where(p => p.SupportsAssignments).Select(p =>
                p.Identity! with { Busy = p.Room != null || offers.ContainsKey(p) }).OrderBy(p => p.Name).ThenBy(p => p.Id).ToArray();
            var modes = Enum.GetValues<MatchMode>().Where(m => Supported.Contains(RulesetIdentity.IdFor(m)))
                .Select(MatchModeCodec.Format).ToArray();
            return new(people, modes, offers.Values.Distinct().Select(o => View(o)).Concat(recent.Reverse()).ToArray());
        }
    }

    internal PairingView Schedule(PairPlayersRequest input)
    {
        lock (admission)
        {
            var now = DateTimeOffset.UtcNow;
            ExpireOffers(now);
            if (!Guid.TryParseExact(input.RequestId, "N", out var guid) || guid == Guid.Empty)
                throw new MatchException("invalid_request_id");
            var requestId = guid.ToString("N");
            var body = JsonSerializer.Serialize(input, ProtocolJson.Options);
            if (requests.TryGetValue(requestId, out var earlier))
                return earlier.Body == body ? GetPairing(earlier.Id) : throw new MatchException("request_id_reused");
            if (options.PracticeOnly) throw new MatchException("practice_only");
            if (!Accepting) throw new MatchException("admissions_paused");
            if (input.PlayerA == input.PlayerB) throw new MatchException("challenge_self");
            Peer FindOnline(string id)
            {
                if (!PlayerIdentity.IsId(id) || !online.TryGetValue(id, out var p)) throw new MatchException("player_offline");
                if (!p.SupportsAssignments) throw new MatchException("assignment_not_supported");
                if (p.Room != null || offers.ContainsKey(p)) throw new MatchException("player_busy");
                return p;
            }
            var a = FindOnline(input.PlayerA);
            var b = FindOnline(input.PlayerB);
            var mode = MatchModeCodec.Parse(input.Mode);
            string ruleset = RulesetIdentity.IdFor(mode);
            if (!a.Negotiated!.Contains(ruleset) || !b.Negotiated!.Contains(ruleset)) throw new MatchException("ruleset_mismatch");
            var policy = MatchRoom.EffectivePolicy(mode, input.Rules, Platform, catalog);
            var notice = new ChallengeNoticeDto(Guid.NewGuid().ToString("N"), a.Identity!, b.Identity!, input.Mode,
                ruleset, policy, now.AddSeconds(90), Assigned: true);
            var offer = new Offer(a, b, null, notice);
            Register(offer);
            requests.Add(requestId, (body, notice.Id));
            return View(offer);
        }
    }

    internal PairingView CancelPairing(string id)
    {
        lock (admission)
        {
            var pending = offers.Values.FirstOrDefault(o => o.Notice.Id == id);
            if (pending != null) End(pending, "operator_cancelled");
            return GetPairing(id);
        }
    }
}
