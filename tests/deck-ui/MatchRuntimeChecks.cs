namespace SabberStoneCore.Enums { internal enum State { RUNNING, COMPLETE } }

// The runtime methods come from the plugin. Stand-ins supply scene transitions, save writes and tracker data.
internal static partial class MatchRuntimeChecks
{
    internal static void Run(Action<bool, string> check)
    {
        // NativeMatch.HotSeat is only initialized during PrepareStart.
        var coop = new NativeMatch();
        NativeCoopMode.Stage(coop);
        ClientBridge.Stage(coop);
        var failure = new TimeoutException("Gameplay never requested match state");
        check(ClientBridge.Recover(failure) && ClientBridge.Released && coop.NpcStopped
            && coop.HandoverCancelled && !NativeCoopMode.HasOwner && NativeModesMenu.Requests == 1,
            "Co-op launch timeout releases transport, handover and ownership and requests Modes");
        SceneMgr.Get().ModeShown = SceneMgr.Mode.GAME_MODE;
        NativeCoopMode.UpdateStartRecovery();
        check(NativeModesMenu.Requests == 1 && !NativeCoopMode.ReturnPending, "Settled Modes completes co-op recovery");

        var failedStart = new NativeMatch();
        NativeCoopMode.Stage(failedStart);
        ClientBridge.Stage(failedStart, requestedState: true);
        SceneMgr.Get().ModeShown = SceneMgr.Mode.GAMEPLAY;
        check(ClientBridge.Recover(new InvalidOperationException("Engine start failed")) && ClientBridge.Released
            && !NativeCoopMode.HasOwner && NativeModesMenu.Requests == 2,
            "Co-op engine start exception releases a requested stage and returns to Modes");

        var adventure = new NativeMatch { Game = new MatchGame() };
        ClientBridge.Stage(adventure);
        NativeRunModes.Stage(adventure);
        check(!NativeRunModes.InterruptFight(adventure, leftGameplay: false, disconnected: false) && NativeRunModes.Marker == "fight",
            "Adventure launch and transient scene changes keep the marker");
        check(!NativeRunModes.InterruptFight(coop, leftGameplay: true, disconnected: true) && NativeRunModes.Marker == "fight",
            "A different match cannot cancel the owned fight");
        foreach (bool disconnected in new[] { false, true })
        {
            NativeRunModes.Stage(adventure);
            check(NativeRunModes.InterruptFight(adventure, leftGameplay: !disconnected, disconnected: disconnected)
                && NativeRunModes.Marker == null && !NativeRunModes.IsStarting(adventure),
                "Departed adventure releases its fight marker for replay");
        }
        NativeRunModes.Stage(adventure);
        adventure.Game.State = SabberStoneCore.Enums.State.COMPLETE;
        check(!NativeRunModes.InterruptFight(adventure, leftGameplay: true, disconnected: true) && NativeRunModes.Marker == "fight",
            "Finished adventure retains its marker for settlement");

        coop.HotSeat = true;
        coop.Game = new MatchGame {
            Player1 = new Seat(1, "MAGE", "Fireball", 3, 8),
            Player2 = new Seat(2, "PRIEST", "Holy Nova", 5, 6),
        };
        ClientBridge.Stage(coop);
        NativeMatchTracker.Tick();
        check(NativeMatchTracker.Perspective == "Player 1|Fireball|3|Player 2|PRIEST|5|6", "Co-op tracker opens for seat one");
        coop.LocalSeat = 2;
        NativeMatchTracker.Tick();
        check(NativeMatchTracker.Perspective == "Player 2|Holy Nova|5|Player 1|MAGE|3|8", "Co-op tracker rebuilds both panels on the same match's seat swap");
        coop.LocalSeat = 1;
        NativeMatchTracker.Tick();
        check(NativeMatchTracker.Perspective == "Player 1|Fireball|3|Player 2|PRIEST|5|6", "Co-op tracker swaps back to seat one");
    }

    private sealed class NativeMatch
    {
        internal bool HotSeat, NpcStopped, HandoverCancelled;
        internal int LocalSeat = 1;
        internal MatchGame Game;
        internal Seat LocalSeatController => LocalSeat == 1 ? Game.Player1 : Game.Player2;
        internal Seat OtherSeatController => LocalSeat == 1 ? Game.Player2 : Game.Player1;
        internal string PlayerDeckName => "Deck";
        internal string OpponentName => "Opponent";
        internal void StopNpc() => NpcStopped = true;
        internal void CancelHandover() => HandoverCancelled = true;
    }
    private sealed class MatchGame
    {
        internal Seat Player1, Player2;
        internal SabberStoneCore.Enums.State State;
    }
    private sealed record Seat(int PlayerId, string Class, string DeckCard, int Hand, int Deck)
    {
        internal Hero Hero => new(new TestCard("", Class));
        internal TestCard[] DeckCards => new[] { new TestCard(DeckCard, Class) };
        internal Zone HandZone => new(Hand);
        internal Zone DeckZone => new(Deck);
    }
    private sealed record Hero(TestCard Card);
    private sealed record TestCard(string Id, string Class);
    private sealed record Zone(int Count);

    private static partial class ClientBridge
    {
        private static NativeMatch match;
        private static string matchId;
        private static bool staged, requested, localConnected, npcGameplaySeen, gameplayDisconnected;
        private static Action StartMatch, Option, Choices, Concede;
        private static IDisposable playtestRecord;
        internal static NativeMatch CurrentMatch => match;
        internal static bool Released => match == null && matchId == null && !staged && !requested && !localConnected
            && !npcGameplaySeen && !gameplayDisconnected && StartMatch == null && Option == null && Choices == null && Concede == null;
        internal static bool Recover(Exception error) => RecoverSpecialMatchStart(error);
        internal static void Stage(NativeMatch active, bool requestedState = false)
        {
            match = active; matchId = "match"; staged = localConnected = true;
            requested = requestedState;
            StartMatch = Option = Choices = Concede = () => { };
        }
    }
    private static partial class NativeRunModes
    {
        private enum FightPhase { None, Staged, Ended }
        private static FightPhase phase;
        private static NativeMatch fightMatch;
        private static string fightId;
        private sealed record RunEngine(string Definition, int Difficulty);
        private static RunEngine fightEngine;
        private static bool fightIsBonus, leaving, petMomentAttempted;
        private static int? fightXp;
        private static (string Definition, string Id, bool Bonus, int Difficulty)? failedStart;
        internal static string Marker;
        internal static void Stage(NativeMatch match)
        {
            phase = FightPhase.Staged; fightId = Marker = "fight"; fightMatch = match; fightEngine = new("run", 0);
        }
        private static void Trace(string message) { }
        private static void FlushFailedStart() { if (failedStart?.Id == Marker) Marker = null; failedStart = null; }
        internal static void RecoverStartFailure(NativeMatch match, Exception error) => throw error;
    }
    private static partial class NativeCoopMode
    {
        private static NativeMatch owner;
        private static object resultScreen, seats;
        private static bool returnToModes;
        private static readonly Logger log = new();
        internal static bool HasOwner => owner != null || resultScreen != null || seats != null;
        internal static bool ReturnPending => returnToModes;
        internal static void Stage(NativeMatch match) { owner = match; seats = new object(); }
        internal static string SeatName(int seat) => "Player " + seat;
        private static void RestoreAudio() { }
    }
    private sealed class Logger { internal void LogError(string message) { } }
    private static class LocalLadder { internal static void RewardPresentationComplete() { } }
    private static class NativeModesMenu { internal static int Requests; internal static void Open() => Requests++; }
    private static class NativeUIProbe { internal static bool SceneSettled => !SceneMgr.Get().IsTransitionNowOrPending(); }
    private sealed class SceneMgr
    {
        internal enum Mode { GAMEPLAY, GAME_MODE }
        private static readonly SceneMgr instance = new();
        internal Mode ModeShown;
        internal static SceneMgr Get() => instance;
        internal Mode GetMode() => ModeShown;
        internal bool IsTransitionNowOrPending() => false;
    }

    private static partial class NativeMatchTracker
    {
        private static readonly Settings settings = new();
        private static bool failed;
        private static NativeMatch tracked;
        private static int trackedSeat, friendlyHand;
        private static string deckName, opponentName, opponentClass, view;
        private static (int Hand, int Deck) opponent;
        internal static string Perspective => string.Join("|", deckName, view, friendlyHand, opponentName, opponentClass, opponent.Hand, opponent.Deck);
        private static void Forget() { tracked = null; view = null; opponent = default; }
        private static string Describe(string id) => id;
        private static void LoadStats(string opponentClass) { }
        private static void Fail(Exception error) { failed = true; throw error; }
        private sealed class Settings { internal bool AnyTracker => true; }
        private static class MatchOverlay { internal static bool InMatch() => true; }
        private static class NativeCardHistory { internal static void Sweep() { } }
        private static class NativeTrackerPreview { internal static void Sweep() { } }
        private static class DeckTrackerRows
        {
            internal static string Decklist(List<string> cards, Func<string, string> describe) => describe(cards.Single());
        }
        private static class OpponentTrackerRows
        {
            internal static (int, int) Build(object revealed, object created, int hand, int deck, Func<string, string> describe) => (hand, deck);
        }
        private static class DeckStatsText { internal static string ClassName(string name) => name; }
    }
}
