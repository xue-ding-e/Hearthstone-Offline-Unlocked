#nullable enable
using System;
using System.IO;
using System.Linq;

namespace SoloStone.MatchLink;

// Optional companion messages. The game only sees display labels and a short-lived choice index.
// No address, key, identity proof, invite token or arbitrary command crosses this boundary.
public sealed record LobbyFrame(Guid Nonce, string Self, string Mode, string Deck, string[] Targets,
    string Invitation, bool Incoming, bool Ready, bool CanUseDeck);
public enum LobbyIntent : byte { Refresh, Invite, Accept, Decline, UseDeck }
public sealed record LobbyInput(Guid Nonce, LobbyIntent Intent, int Index, string Code);

public static partial class SeatChannel
{
    public const string LobbyDisplay = "lobby.view";
    public const string LobbyRequest = "lobby.move";
    private const int LobbySchema = 0x4c425901, LobbyRequestSchema = 0x4c424901;

    public static void PublishLobby(string directory, LobbyFrame v)
    {
        Check(v);
        Write(directory, LobbyDisplay, w =>
        {
            w.Write(LobbySchema);
            w.Write(v.Nonce.ToByteArray());
            Text(w, v.Self);
            Text(w, v.Mode);
            Text(w, v.Deck);
            w.Write(v.Targets.Length);
            foreach (string s in v.Targets) Text(w, s);
            Text(w, v.Invitation);
            w.Write(v.Incoming);
            w.Write(v.Ready);
            w.Write(v.CanUseDeck);
        });
    }

    private static LobbyFrame Check(LobbyFrame v)
    {
        if (v.Nonce == Guid.Empty || v.Targets.Length > 512 || v.Targets.Any(t => string.IsNullOrWhiteSpace(t) ||
            t.Length > 100 || t.Any(char.IsControl)) || v.Incoming && v.Invitation.Length == 0)
            throw new InvalidDataException("invalid_lobby");
        return v;
    }

    public static LobbyFrame ReadLobby(string directory) => Read(directory, LobbyDisplay, LobbySchema, r =>
        Check(new(new Guid(r.ReadBytes(16)), Text(r), Text(r), Text(r), ArrayOf(r, 512, () => Text(r)),
            Text(r), r.ReadBoolean(), r.ReadBoolean(), r.ReadBoolean())));

    public static bool AcceptsLobby(LobbyFrame view, LobbyInput action)
    {
        if (view.Nonce != action.Nonce || !view.Ready || action.Code == null ||
            action.Intent != LobbyIntent.UseDeck && action.Code.Length != 0 ||
            action.Intent != LobbyIntent.Invite && action.Index != -1) return false;
        switch (action.Intent)
        {
            case LobbyIntent.Refresh: return view.Invitation.Length == 0;
            case LobbyIntent.Invite: return view.Invitation.Length == 0 && action.Index >= 0 && action.Index < view.Targets.Length;
            case LobbyIntent.Accept: return view.Incoming && view.Invitation.Length != 0;
            case LobbyIntent.Decline: return view.Invitation.Length != 0;
            case LobbyIntent.UseDeck: return view.CanUseDeck && action.Code.Length is >= 8 and <= 1024 &&
                action.Code.StartsWith("AAE", StringComparison.Ordinal) &&
                action.Code.All(ch => ch is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '+' or '/' or '=');
            default: return false;
        }
    }

    public static void SendLobby(string directory, LobbyFrame view, LobbyIntent intent, int index = -1, string code = "")
    {
        var action = new LobbyInput(view.Nonce, intent, index, code);
        if (!AcceptsLobby(view, action)) throw new InvalidDataException("stale_lobby_selection");
        Write(directory, LobbyRequest, w =>
        {
            w.Write(LobbyRequestSchema);
            w.Write(action.Nonce.ToByteArray());
            w.Write((byte)action.Intent);
            w.Write(action.Index);
            Text(w, action.Code);
        });
    }

    public static LobbyInput ReadLobbyInput(string directory) => Read(directory, LobbyRequest, LobbyRequestSchema,
        r => new LobbyInput(new Guid(r.ReadBytes(16)), (LobbyIntent)r.ReadByte(), r.ReadInt32(), Text(r)));
}
