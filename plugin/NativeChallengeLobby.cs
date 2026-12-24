#if ENGINE_SOURCE
using System;
using System.IO;
using System.Linq;
using SoloStone.MatchLink;
using UnityEngine;
using SabberStoneCore.Actions;
using Catalog = SabberStoneCore.Model.Cards;

// All networking and the private device identity stay in the opted-in desktop companion.
// Only the deck the user explicitly chooses is exported. Never publish the entire local collection.
internal static class NativeChallengeLobby
{
    private static LobbyFrame frame;
    private static LocalCustomDeck[] local = Array.Empty<LocalCustomDeck>();
    private static float nextRead, confirmUntil, sentAt;
    private static bool open;
    private static int player, deck;
    private static Guid sent, confirm;
    private static string hint = "";
    private static GUIStyle style;
    private static string reported;

    internal static void Hide()
    {
        open = false;
        frame = null;
        sent = confirm = Guid.Empty;
        local = Array.Empty<LocalCustomDeck>();
    }

    internal static string Share(LocalCustomDeck source)
    {
        int Db(string card)
        {
            int db = Catalog.FromId(card)?.AssetId ?? 0;
            if (db <= 0) throw new InvalidDataException("unknown_card");
            return db;
        }
        int format = source.Format == LocalProfile.ClassicFormat ? 3 : source.Format == LocalProfile.WildFormat ? 1 : 2;
        return DeckCodeText.Write(format, Db(source.Hero), source.Cards.Where(c => !FabledRules.IsCompanion(c))
            .GroupBy(Db).Select(g => (g.Key, g.Count())), source.Sideboards.SelectMany(s =>
            s.Cards.GroupBy(Db).Select(g => (g.Key, g.Count(), Db(s.Source)))));
    }

    internal static bool Tick(string directory)
    {
        if (Input.GetKeyDown(KeyCode.F6))
        {
            if (open) { Hide(); return true; }
            if (ClientBridge.CurrentMatch != null || !ClientBridge.HomeIdle()) return false;
            open = true;
            deck = player = 0;
            nextRead = 0;
            hint = "";
            local = LocalLadder.Profile.CustomDecks.Where(d => d.Cards?.Count > 0).ToArray();
        }
        if (!open) return false;
        if (Input.GetKeyDown(KeyCode.F9) || Input.GetKeyDown(KeyCode.F7) || !ClientBridge.HomeIdle()
            || ClientBridge.CurrentMatch != null)
        {
            Hide();
            return false;
        }
        float now = Time.realtimeSinceStartup;
        try
        {
            if (now >= nextRead)
            {
                nextRead = now + .25f;
                var path = Path.Combine(directory, SeatChannel.LobbyDisplay);
                if (!File.Exists(path) || Math.Abs((DateTime.UtcNow - File.GetLastWriteTimeUtc(path)).TotalSeconds) > 7)
                {
                    frame = null;
                    hint = File.Exists(Path.Combine(directory, SeatChannel.Display))
                        ? "对局已就绪，按 F9 进入操作面板。" : "在桌面玩家窗口勾选「游戏内操作」，在「好友约战」中上线。";
                    return true;
                }
                var next = SeatChannel.ReadLobby(directory);
                if (frame == null || frame.Nonce != next.Nonce)
                {
                    player = Mathf.Clamp(player, 0, Math.Max(0, next.Targets.Length - 1));
                    sent = confirm = Guid.Empty;
                    hint = "";
                }
                frame = next;
                reported = null;
            }
            if (frame == null || !frame.Ready || !Application.isFocused) return true;
            if (sent == frame.Nonce)
            {
                if (now - sentAt > 4) hint = "请在桌面窗口查看处理结果，或按 F6 重新打开。";
                return true;
            }
            int vertical = Input.GetKeyDown(KeyCode.DownArrow) ? 1 : Input.GetKeyDown(KeyCode.UpArrow) ? -1 : 0;
            int horizontal = Input.GetKeyDown(KeyCode.RightArrow) ? 1 : Input.GetKeyDown(KeyCode.LeftArrow) ? -1 : 0;
            if (vertical != 0 || horizontal != 0)
            {
                confirm = Guid.Empty;
                player = Mathf.Clamp(player + vertical, 0, Math.Max(0, frame.Targets.Length - 1));
                deck = (deck + horizontal + local.Length + 1) % (local.Length + 1);
                hint = "";
            }
            if (Input.GetKeyDown(KeyCode.R) && frame.Invitation.Length == 0)
                Send(directory, LobbyIntent.Refresh);
            else if (Input.GetKeyDown(KeyCode.Backspace) && frame.Invitation.Length > 0)
                Send(directory, LobbyIntent.Decline);
            else if (Input.GetKeyDown(KeyCode.D) && deck > 0 && frame.CanUseDeck)
                Send(directory, LobbyIntent.UseDeck, -1, Share(local[deck - 1]));
            else if (Input.GetKeyDown(KeyCode.Return) && (frame.Incoming || frame.Invitation.Length == 0 && frame.Targets.Length > 0))
            {
                if (confirm != frame.Nonce || now > confirmUntil)
                {
                    confirm = frame.Nonce; confirmUntil = now + 4;
                    hint = "使用上方已选套牌。四秒内再次按回车" + (frame.Incoming ? "接受约战。" : "发出约战。");
                }
                else if (frame.Incoming) Send(directory, LobbyIntent.Accept);
                else Send(directory, LobbyIntent.Invite, player);
            }
            if (confirm != Guid.Empty && now > confirmUntil) { confirm = Guid.Empty; hint = ""; }
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            string reason = error.GetType().Name;
            if (reason != reported) NativeProfileSelector.Log("DIRECT_LOBBY refused " + reason);
            reported = reason;
            hint = "操作未完成。请核对套牌、联机界面和当前模式。";
            nextRead = now + 1;
            sent = confirm = Guid.Empty;
        }
        return true;
    }

    private static void Send(string directory, LobbyIntent intent, int index = -1, string code = "")
    {
        SeatChannel.SendLobby(directory, frame, intent, index, code);
        sent = frame.Nonce;
        sentAt = Time.realtimeSinceStartup;
        hint = "已提交，等待桌面玩家端确认…";
    }

    internal static void Draw()
    {
        if (!open || Event.current.type != EventType.Repaint) return;
        Color original = GUI.color;
        try
        {
            float unit = Mathf.Clamp(Mathf.Min(Screen.width / 60f, Screen.height / 34f), 10f, 38f);
            int px = (int)(unit * .81f);
            if (style == null || style.fontSize != px)
            {
                style = new GUIStyle(GUI.skin.label) { fontSize = px, clipping = TextClipping.Clip, wordWrap = false };
                style.normal.textColor = Color.white;
            }
            float width = Mathf.Min(unit * 49f, Screen.width - unit * 3), left = (Screen.width - width) / 2;
            int rows = frame == null ? 5 : frame.Invitation.Length != 0 ? 11 : 10 + Math.Min(7, frame.Targets.Length);
            float panel = Mathf.Min(26 * unit, (rows * 1.48f + 1.2f) * unit);
            float y = (Screen.height - panel) / 2;
            var focus = new Color(.55f, .94f, .80f);
            GUI.color = new Color(.025f, .074f, .113f, .985f);
            GUI.DrawTexture(new Rect(left, y, width, panel), Texture2D.whiteTexture);
            y += unit;
            void Line(string text, Color color)
            {
                GUI.color = color;
                GUI.Label(new Rect(left + unit, y, width - unit * 2, unit * 1.48f), text.Replace('<', '＜').Replace('>', '＞'), style);
                y += unit * 1.48f;
            }
            Line("好友约战     F6 关闭     F9 对局     F7 畅玩设置", focus);
            if (frame != null)
            {
                Line(frame.Self, Color.white);
                Line("当前  " + frame.Mode + "    /    " + frame.Deck, focus);
                if (frame.CanUseDeck)
                    Line("← → 收藏套牌    " + (deck == 0 ? "使用桌面选择" : local[deck - 1].Name) +
                        (deck == 0 ? "" : "    D 应用"), Color.white);
                if (frame.Invitation.Length > 0)
                {
                    Line(frame.Invitation, focus);
                    Line(frame.Incoming ? "回车接受    Backspace 拒绝" : "等待对方回应    Backspace 撤回", Color.white);
                }
                else
                {
                    Line("↑ ↓ 选择玩家     回车约战     R 刷新", focus);
                    if (frame.Targets.Length == 0) Line("当前没有可邀请的玩家。", Color.white);
                    for (int i = player / 7 * 7; i < Math.Min(frame.Targets.Length, player / 7 * 7 + 7); i++)
                        Line((i == player ? "▶   " : "      ") + frame.Targets[i], i == player ? focus : Color.white);
                }
            }
            if (hint.Length > 0) Line(hint, new Color(1f, .78f, .44f));
        }
        finally { GUI.color = original; }
    }
}
#endif
