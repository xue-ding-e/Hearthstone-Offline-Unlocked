#if ENGINE_SOURCE
using System;
using System.IO;
using System.Linq;
using BepInEx.Logging;
using SoloStone.MatchLink;
using UnityEngine;

// Opt-in companion for the modded AppContainer only. It is not a local ladder game and never touches a profile.
// Unity reads an immutable, masked player view on the main thread and sends a single option index back.
internal static class NativeLinkedSeat
{
    private static string directory, viewFile;
    private static ManualLogSource log;
    private static bool open;
    private static SeatFrame frame;
    private static int cursor, replace;
    private static float pollAt, confirmConcede, sentAt;
    private static Guid submitted;
    private static DateTime lastRead;
    private static GUIStyle text;
    private static int fontSize;
    private static string message = "";
    internal static bool Active => open && frame != null;

    internal static void Initialize(ManualLogSource logger)
    {
#if SOLOSTONE_INSTALLER && !SOLOSTONE_MACOS
        string root = InstallerRuntime.SandboxRoot;
        if (string.IsNullOrEmpty(root) || !string.Equals(Path.GetFileName(root), SoloStone.SandboxIdentity.Mods,
            StringComparison.OrdinalIgnoreCase)) return;
        directory = Path.Combine(root, "reports", SeatChannel.Folder);
        viewFile = Path.Combine(directory, SeatChannel.Display);
        log = logger;
        log.LogInfo("Match Lab display available at Home (F9).");
#endif
    }

    private static void Drop(string note)
    {
        if (frame != null && !ClientBridge.OwnsLiveMatch) NativeDeckProof.Clear();
        frame = null;
        lastRead = default;
        cursor = replace = 0;
        submitted = Guid.Empty;
        confirmConcede = 0;
        message = note;
    }

    internal static void Tick()
    {
        if (directory == null) return;
        if (ClientBridge.PollLinkedBoard(directory))
        {
            NativeChallengeLobby.Hide();
            open = false;
            frame = null;
            lastRead = default;
            return;
        }
        if (NativeChallengeLobby.Tick(directory))
        {
            if (open) { open = false; Drop(""); }
            return;
        }
        bool toggle = Input.GetKeyDown(KeyCode.F9);
        if (!open && !toggle) return;
        try
        {
            if (toggle) open = !open;
            if (!open || !ClientBridge.HomeIdle() || ClientBridge.CurrentMatch != null)
            {
                open = false;
                Drop("");
                return;
            }
            float now = Time.realtimeSinceStartup;
            if (now >= pollAt)
            {
                pollAt = now + .16f;
                if (!File.Exists(viewFile))
                {
                    Drop("请在对战平台的玩家窗口勾选「游戏内操作 F9」，并进入对局。");
                    return;
                }
                var stamp = File.GetLastWriteTimeUtc(viewFile);
                if (Math.Abs((DateTime.UtcNow - stamp).TotalSeconds) > 7)
                {
                    Drop("玩家窗口的连接已中断，请在窗口中重连。");
                    return;
                }
                if (lastRead != stamp)
                {
                    var fresh = SeatChannel.ReadView(directory);
                    lastRead = stamp;
                    if (frame == null || frame.Nonce != fresh.Nonce)
                    {
                        bool retain = frame != null && frame.Match == fresh.Match && frame.Seat == fresh.Seat &&
                            frame.Version == fresh.Version && frame.Offers.SequenceEqual(fresh.Offers);
                        cursor = 0;
                        if (!retain) replace = 0;
                        confirmConcede = 0;
                        submitted = Guid.Empty;
                        frame = fresh;
                        message = "";
                        NativeDeckProof.Show(frame.Proof, "Platform " + (frame.Seat == 1 ? "A" : "B"));
                    }
                }
            }
            if (frame == null || frame.Options.Length == 0 || !Application.isFocused) return;
            if (submitted == frame.Nonce)
            {
                message = now - sentAt > 5 ? "等待平台回复，请检查玩家窗口。" : "已提交，请稍候…";
                return;
            }
            int delta = Input.GetKeyDown(KeyCode.DownArrow) ? 1 : Input.GetKeyDown(KeyCode.UpArrow) ? -1 :
                Input.GetKeyDown(KeyCode.PageDown) ? 8 : Input.GetKeyDown(KeyCode.PageUp) ? -8 : 0;
            if (delta != 0)
            {
                cursor = Mathf.Clamp(cursor + delta, 0, frame.Options.Length - 1);
                confirmConcede = 0;
                message = "";
            }
            for (int i = 0; i < frame.Offers.Length && i < 9; i++)
                if (Input.GetKeyDown((KeyCode)((int)KeyCode.Alpha1 + i))) replace ^= 1 << i;
            if (!Input.GetKeyDown(KeyCode.Return) && !Input.GetKeyDown(KeyCode.KeypadEnter)) return;
            var item = frame.Options[cursor];
            if (item.Concede && now >= confirmConcede)
            {
                confirmConcede = now + 3;
                message = "三秒内再按一次回车确认认输，方向键取消。";
                return;
            }
            SeatChannel.Submit(directory, frame, cursor, item.Mulligan ? replace : 0);
            submitted = frame.Nonce;
            sentAt = now;
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            Drop("关联中断，可返回玩家窗口继续操作。");
            pollAt = Time.realtimeSinceStartup + 1;
            log?.LogWarning("Match Lab link interrupted: " + error.GetType().Name);
        }
    }

    internal static void Draw()
    {
        NativeChallengeLobby.Draw();
        if (!open || Event.current.type != EventType.Repaint) return;
        var prior = GUI.color;
        try
        {
            int size = Mathf.Clamp((int)Mathf.Min(Screen.width / 82f, Screen.height / 41f), 10, 44);
            if (text == null || fontSize != size)
            {
                text = new GUIStyle(GUI.skin.label) { fontSize = size, wordWrap = true,
                    padding = new RectOffset(), clipping = TextClipping.Clip };
                text.normal.textColor = Color.white;
                fontSize = size;
            }
            var accent = new Color(.43f, .92f, .8f);
            float pad = size * 1.3f, line = size * 1.44f;
            float width = Screen.width - 4 * pad;
            float y = pad * 2;
            GUI.color = new Color(.025f, .08f, .12f, .97f);
            GUI.DrawTexture(new Rect(pad, pad, Screen.width - 2 * pad, Screen.height - 2 * pad), Texture2D.whiteTexture);
            void Line(string value, Color color, int max = 1)
            {
                GUI.color = color;
                var content = new GUIContent(value.Replace('<', '＜').Replace('>', '＞'));
                float height = Mathf.Min(line * max, Mathf.Max(line, text.CalcHeight(content, width)));
                GUI.Label(new Rect(2 * pad, y, width, height), content, text);
                y += height;
            }
            Line("SoloStone      F9 关闭     F8 牌序     ↑ ↓ 选择     PageUp / PageDown 翻页     Enter 确认", accent);
            if (frame != null)
            {
                Line("座位 " + (frame.Seat == 1 ? "A" : "B") + "    " + frame.Caption, Color.white);
                foreach (string s in frame.Rows) Line(s, Color.white, 2);
                if (frame.Offers.Length > 0)
                {
                    Line("换牌   按数字切换。只替换标记的牌。", accent);
                    for (int i = 0; i < frame.Offers.Length; i++)
                        Line((i + 1) + ((replace & (1 << i)) == 0 ? "   保留   " : "   替换   ") + frame.Offers[i], Color.white);
                }
                if (frame.Options.Length != 0)
                {
                    Line("可执行操作      " + (cursor + 1) + " / " + frame.Options.Length, accent);
                    int from = cursor / 8 * 8;
                    for (int i = from; i < frame.Options.Length && i < from + 8; i++)
                        Line((i == cursor ? "▶  " : "    ") + frame.Options[i].Text, i == cursor ? accent : Color.white);
                    Line(frame.Options[cursor].Hint, new Color(.71f, .81f, .9f), 2);
                }
                else Line("暂无可执行操作。返回玩家窗口可查看对局状态。", accent);
            }
            if (!string.IsNullOrEmpty(message)) Line(message, new Color(1, .81f, .47f), 2);
        }
        catch (Exception e)
        {
            open = false;
            Drop("");
            log?.LogWarning("Match Lab display unavailable: " + e.GetType().Name);
        }
        finally { GUI.color = prior; }
    }
}
#endif
