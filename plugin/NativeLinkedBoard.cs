#if ENGINE_SOURCE
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SoloStone.MatchLink;
using UnityEngine;

// Optional screen for an authenticated operator projection. This class never constructs an engine,
// enters a ladder game, grants a reward, reads network credentials or changes AppContainer policy.
internal static partial class ClientBridge
{
    private static string linkedDirectory;
    private static BoardDisplay linkedBoard;
    private static long linkedSent;
    private static long linkedProof = -1;
    private static float linkedPoll;
    private static float linkedHealthCheck;
    private static string linkedNote;
    private static float linkedNoteUntil;

    internal static bool LinkedBoardActive => linkedBoard != null;

    private static void LinkedNotice(string text)
    {
        linkedNote = text;
        linkedNoteUntil = Time.realtimeSinceStartup + 6f;
    }

    internal static void DrawLinkedNotice()
    {
        if (string.IsNullOrEmpty(linkedNote) || Time.realtimeSinceStartup > linkedNoteUntil) return;
        float width = Math.Min(640, Screen.width - 20);
        GUI.Box(new Rect((Screen.width - width) / 2, 8, width, 36), linkedNote);
    }

    // Called only by NativeLinkedSeat after checking for the opted-in Mods installation.
    internal static bool PollLinkedBoard(string directory)
    {
        if (!Application.isFocused || !Input.GetKeyDown(KeyCode.F10)) return LinkedBoardActive;
        if (LinkedBoardActive)
        {
            LeaveLinkedBoard("已退出棋盘显示。对局仍由玩家窗口管理。");
            return true;
        }
        if (!HomeIdle() || match != null) return false;
        try
        {
            var first = SeatChannel.ReadBoard(directory);
            if (first.Stamp.Sequence != 1 || first.Stamp.Version != 0 || first.Finished ||
                !first.Packets.Any(p => p.Kind == 19) || !first.Packets.Any(p => p.Kind == 17))
                throw new InvalidDataException("invalid_opening");
            EnsureCanStart();
            linkedDirectory = directory;
            linkedBoard = first;
            CheckLinkedSeat();
            matchId = first.Stamp.Match.ToString("N");
            match = new NativeMatch(Send) { MatchId = matchId, IsWild = first.Format == 1 };
            ArmStagedMatch();
            StartMatch = () => DeliverLinkedBoard(first);
            Option = (id, index, target, sub, pos) => SubmitLinked("option", id, index, target, sub, pos, null);
            Choices = (id, picks) => SubmitLinked("choice", id, 0, 0, -1, 0, picks);
            Concede = () => SubmitLinked("concede", 0, 0, 0, -1, 0, null);
            QueueStagedMatch(false);
            LinkedNotice("平台对局 · F8 牌序 · F10 返回玩家窗口");
        }
        catch (Exception error)
        {
            log?.LogWarning("Platform board not opened: " + error.GetType().Name);
            if (LinkedBoardActive && match != null) ReleaseMatch(match);
            ClearLinkedBoard();
            LinkedNotice("请先在玩家窗口的换牌阶段选择「原生棋盘 F10」并验证平台公钥。");
        }
        return true;
    }

    private static void CheckLinkedSeat()
    {
        var file = Path.Combine(linkedDirectory, SeatChannel.Display);
        if (!File.Exists(file) || Math.Abs((DateTime.UtcNow - File.GetLastWriteTimeUtc(file)).TotalSeconds) > 10)
            throw new InvalidDataException("seat_offline");
        var seat = SeatChannel.ReadView(linkedDirectory);
        if (seat.Seat != linkedBoard.Stamp.Seat || seat.Match != linkedBoard.Stamp.Match)
            throw new InvalidDataException("wrong_seat");
        if (seat.Proof.Revision == linkedProof) return;
        NativeDeckProof.Show(seat.Proof, seat.Seat == 1 ? "Platform A" : "Platform B");
        linkedProof = seat.Proof.Revision;
    }

    private static void UpdateLinkedStage(bool gameplay, bool left)
    {
        if (left) { ReleaseMatch(match); return; }
        if (gameplayDisconnected || !requested && Time.realtimeSinceStartup - stageTime > 90f)
        {
            LeaveLinkedBoard("棋盘已关闭，请在玩家窗口继续。");
            return;
        }
        if (linkedBoard.Finished) return;
        try
        {
            float now = Time.realtimeSinceStartup;
            if (now >= linkedHealthCheck)
            {
                linkedHealthCheck = now + .5f;
                CheckLinkedSeat();
            }
            if (!requested || !gameplay || now < linkedPoll) return;
            linkedPoll = now + .06f;
            if (!File.Exists(Path.Combine(linkedDirectory, SeatChannel.BoardFile))) return;
            var next = SeatChannel.ReadBoard(linkedDirectory);
            var previous = linkedBoard.Stamp;
            if (next.Stamp == previous) return; // Awaiting the companion's receipt read.
            if (next.Stamp.Binding != previous.Binding || next.Stamp.Match != previous.Match ||
                next.Stamp.Seat != previous.Seat || next.Stamp.Sequence != previous.Sequence + 1 ||
                next.Stamp.Version < previous.Version || next.Format != linkedBoard.Format)
                throw new InvalidDataException("board_gap");
            DeliverLinkedBoard(next);
        }
        catch (Exception error)
        {
            log?.LogWarning("Platform board stopped: " + error.GetType().Name);
            LeaveLinkedBoard("棋盘传输已中断，请回到玩家窗口继续。");
        }
    }

    private static void DeliverLinkedBoard(BoardDisplay next)
    {
        var decoded = BoardPacketReader.Decode(next);
        linkedBoard = next;
        foreach (var row in decoded) Send(row.Id, row.Packet);
        SeatChannel.Acknowledge(linkedDirectory, next.Stamp);
        if (next.Finished) LinkedNotice("对局已结束。F10 返回主页，结果和记录在玩家窗口。");
    }

    private static void SubmitLinked(string kind, int id, int index, int target, int sub, int pos, List<int> picks)
    {
        if (linkedBoard == null || linkedBoard.Finished || linkedSent == linkedBoard.Stamp.Sequence) return;
        try
        {
            var input = new BoardGesture(linkedBoard.Stamp, kind, id, index, target, sub, pos,
                picks?.ToArray() ?? Array.Empty<int>());
            SeatChannel.SubmitBoard(linkedDirectory, input);
            linkedSent = linkedBoard.Stamp.Sequence;
        }
        catch (Exception error)
        {
            log?.LogWarning("Platform input stopped: " + error.GetType().Name);
            LinkedNotice("棋盘操作未送达。请按 F10 退出并在玩家窗口继续。");
        }
    }

    private static void LeaveLinkedBoard(string notice)
    {
        if (!LinkedBoardActive) return;
        var scene = SceneMgr.IsInitialized() ? SceneMgr.Get() : null;
        ReleaseMatch(match);
        LinkedNotice(notice);
        try
        {
            if (scene?.GetMode() == SceneMgr.Mode.GAMEPLAY && !scene.IsTransitionNowOrPending())
                NativeUIProbe.Navigate(SceneMgr.Mode.HUB);
        }
        catch (Exception error) { log?.LogWarning("Platform exit: " + error.GetType().Name); }
    }

    private static void ClearLinkedBoard()
    {
        if (linkedBoard != null) NativeDeckProof.Clear();
        linkedBoard = null;
        linkedDirectory = null;
        linkedSent = 0;
        linkedProof = -1;
        linkedPoll = linkedHealthCheck = 0;
    }
}
#endif
