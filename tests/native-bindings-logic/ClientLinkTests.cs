// #185: the real ClientBridge connection hooks, compiled from the plugin source against this file's
// boundary stubs. The menu idle kick is stopped at its own source (InactivePlayerKicker.CheckInactivity,
// SuppressIdleKick); DisconnectFromGameServer keeps its retail meaning outside a staged match, so the
// client's own cleanup for Unload and GameCanceled still runs.
namespace ClientLinkBoundary;

internal static partial class ClientLinkTests
{
    internal static bool localConnected, staged;
    internal sealed class NativeMatch
    {
        public bool HotSeat, CoopOwned;
        public int Stops, Cancellations;
        public void StopNpc() => Stops++;
        public void CancelHandover() => Cancellations++;
    }
    private static class NativeCoopMode
    {
        public static bool OwnsMatch(NativeMatch active) => active?.CoopOwned == true;
        public static void Leave(NativeMatch active) => active.CancelHandover();
    }
    private static class LocalLadder { public static void RewardPresentationComplete() { } }
    private sealed class SceneMgr
    {
        public enum Mode { HUB, GAMEPLAY }
        public static bool IsInitialized() => false;
        public static SceneMgr Get() => null;
        public Mode GetMode() => Mode.HUB;
    }
    private static class NativeWeaponDurabilityGate { public static int Resets; public static void ResetMatch() => Resets++; }
    internal static NativeMatch match;
    private static bool requested, npcGameplaySeen, gameplayDisconnected;
    private static string matchId;
    private static Action StartMatch, Option, Choices, Concede;
    private static void ReleaseMatch(NativeMatch active)
    {
        if (active == null || !ReferenceEquals(match, active)) return;
        active.StopNpc();
        match = null;
        matchId = null;
        staged = requested = localConnected = false;
        npcGameplaySeen = gameplayDisconnected = false;
        StartMatch = Option = Choices = Concede = null;
    }
    internal sealed class Log { public readonly List<string> Warnings = new(); public void LogWarning(string line) { Warnings.Add(line); } }
    internal static readonly Log log = new();

    internal static void Run()
    {
        // The menu, no match ever staged: the client's idle kicker never runs its kick, and the client's own
        // disconnects keep their native cleanup instead of being muted from the outside.
        staged = false; localConnected = false; match = null; log.Warnings.Clear();
        Check(!SuppressIdleKick(), "the client's idle kick (InactivePlayerKicker.CheckInactivity) never runs its original: offline there is no game server to be kicked from");
        bool ignored = false;
        Check(Connected(ref ignored), "with no staged match the connection query answers the client's own state");
        // The pinned client's real reasons for leaving on its own: the original must run, changing nothing of ours.
        foreach (Network.DisconnectReason clean in new[] { Network.DisconnectReason.Unload, Network.DisconnectReason.GameCanceled })
        {
            localConnected = false; match = new NativeMatch(); log.Warnings.Clear();
            Check(Disconnect(clean), "a clean exit (" + clean + ") still runs the client's own disconnect cleanup");
            Check(!localConnected && match.Stops == 0 && log.Warnings.Count == 0,
                "outside a staged match the hook touches no launcher-side state: " + clean);
        }
        // A staged local match: the link is ours while it runs, exactly as before.
        staged = true; localConnected = true; match = new NativeMatch(); log.Warnings.Clear();
        bool answer = false;
        Check(!Connected(ref answer) && answer, "a staged local match answers connected to the game-server query");
        Check(!Disconnect(Network.DisconnectReason.EndGameScreen) && !localConnected && match.Stops == 1,
            "a staged match's disconnect is suppressed, the link marked down and the NPC stopped");
        Check(log.Warnings.Single().Contains("LOCAL_DISCONNECT") && log.Warnings.Single().Contains("EndGameScreen"),
            "a staged disconnect keeps its log line with its reason");
        staged = true; requested = true; match = new NativeMatch { HotSeat = true, CoopOwned = true };
        Check(!Disconnect(Network.DisconnectReason.EndGameScreen) && match != null && match.Cancellations == 1,
            "result screen keeps its co-op owner and cancels pending input");
        Check(!Disconnect(Network.DisconnectReason.Unload) && match == null && !staged, "unload releases the requested co-op owner");
        // Pre-start co-op disconnect (before GetGameState): keep owner and arm gameplayDisconnected for RecoverSpecialMatchStart.
        staged = true; requested = false; gameplayDisconnected = false; match = new NativeMatch { HotSeat = true, CoopOwned = true };
        Check(!Disconnect(Network.DisconnectReason.Unload) && match != null && staged && gameplayDisconnected,
            "pre-start co-op disconnect keeps owner and routes through start-failure recovery");
        ReleaseMatch(match);
        answer = false;
        Check(Connected(ref answer), "after the staged link ends the query answers the client's own state again");
        Check(!SuppressIdleKick(), "the idle-kick guard stays trivially off inside a staged match too: an offline match has no server to return to");
    }
    private static void Check(bool value, string message) { if (!value) throw new Exception("client link: " + message); }
}
