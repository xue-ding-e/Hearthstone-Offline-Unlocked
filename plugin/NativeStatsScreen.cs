using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using static MatchOverlay;

// The Stats screen: how each deck has done, from the profile's settled matches (LocalProfile.DeckStatsBook, DeckStats). It opens
// from the Stats button stacked above Help in the main screen's bottom-right corner (NativeHelpUI). The screen itself is IMGUI over
// the main screen, with an input blocker under it so clicks don't reach the box: the deck list on the left, the chosen deck on the
// right (its record overall, by mode and by opponent class, its cards' win rates over card art tiles, its recent games). Close, Escape
// or leaving the main screen closes it. Every path fails closed: a broken screen closes with one warning.
internal static class NativeStatsScreen
{
    internal const string ButtonObject = "SoloStoneStatsButton", ButtonLabel = "Stats", HomeId = "home.stats";
    private static ManualLogSource log;
    private static bool open;
    private static IReadOnlyList<DeckStatsEntry> book;
    private static int selected;
    private static float listScroll, detailScroll, listHeight, detailHeight;
    private static int dragPane;
    private static float dragStartY, dragLastY;
    private static bool dragged;
    private static GameObject blocker;

    internal static bool IsOpen => open;

    internal static void Initialize(Harmony harmony, ManualLogSource logger)
    {
        log = logger;
        harmony.Patch(AccessTools.Method(typeof(BnetBar), "HandleEscapeKey") ?? throw new MissingMethodException("BnetBar", "HandleEscapeKey"),
            prefix: new HarmonyMethod(typeof(NativeStatsScreen), nameof(BeforeEscape)));
    }

    // HarmonyX runs every prefix: a key an earlier one took (NativeReportUI) is not handled again.
    private static bool BeforeEscape(ref bool __result, bool __runOriginal)
    {
        if (!__runOriginal) return false;
        if (!open) return true;
        Close("escape");
        __result = true;
        return false;
    }

    internal static void Open()
    {
        try
        {
            var profile = LocalLadder.Profile ?? throw new InvalidOperationException("no profile");
            book = profile.DeckStatsBook();
            selected = 0; listScroll = detailScroll = 0; dragPane = 0; dragged = false;
            var box = Box.Get();
            Camera view = box == null ? null : NativeUiTree.PhoneOrLayerCameraOf(box.gameObject);
            if (view != null && blocker == null)
            {
                blocker = CameraUtils.CreateInputBlocker(view, "SoloStoneStatsInputBlocker", box, box, 10f);
                if (blocker != null) blocker.layer = box.gameObject.layer;
            }
            if (blocker == null) throw new InvalidOperationException("no input blocker");
            open = true;
            log?.LogInfo("STATS_SCREEN open decks=" + book.Count + " blocker=" + (blocker != null));
        }
        catch (Exception error) { log?.LogWarning("STATS_SCREEN can't open: " + error.Message); Close("error"); }
    }

    internal static void Close(string why)
    {
        open = false; book = null; dragPane = 0; dragged = false;
        if (blocker != null) UnityEngine.Object.Destroy(blocker);
        blocker = null;
        try { CardArt.Clear(); } catch (Exception) { }
        log?.LogInfo("STATS_SCREEN closed (" + why + ")");
    }

    // Called from OfflineProbe.Update: the screen belongs to the main screen.
    internal static void Tick()
    {
        if (!open) return;
        var scenes = SceneMgr.Get();
        if (scenes == null || scenes.GetMode() != SceneMgr.Mode.HUB) Close("left the main screen");
    }

    // Drawing. Sizes are shares of the screen height, like the deck tracker's.
    private static GUIStyle title, heading, body, small, rate, button, hidden;
    private static int styleLine;
    private static Texture2D backdrop, panel, border, rowFill, rowSelected, chip;
    private static readonly Color Gold = new Color(.86f, .7f, .36f);

    private static void Styles(int line)
    {
        if (title != null && styleLine == line) return;
        backdrop = backdrop ?? Solid(new Color(0f, 0f, 0f, .62f));
        panel = panel ?? Solid(new Color(.06f, .07f, .1f, .97f));
        border = border ?? Solid(Gold);
        rowFill = rowFill ?? Solid(new Color(.1f, .11f, .15f, 1f));
        rowSelected = rowSelected ?? Solid(new Color(.2f, .25f, .38f, 1f));
        chip = chip ?? Solid(new Color(.1f, .11f, .15f, 1f));
        title = Label(Mathf.RoundToInt(line * 1.15f), new Color(1f, .9f, .65f));
        heading = Label(Mathf.RoundToInt(line * .8f), Gold);
        body = Label(Mathf.RoundToInt(line * .66f), new Color(.93f, .93f, .95f));
        small = Label(Mathf.RoundToInt(line * .55f), new Color(.75f, .78f, .84f));
        rate = Label(Mathf.RoundToInt(line * .64f), Color.white);
        button = Label(Mathf.RoundToInt(line * .7f), Color.white);
        hidden = new GUIStyle();
        styleLine = line;
    }

    // Called from OfflineProbe.OnGUI.
    internal static void Draw()
    {
        if (!open) return;
        try
        {
            float h = Screen.height, w = Screen.width, line = h * NativeMatchTracker.TextShare;
            Styles(Mathf.Max(8, Mathf.RoundToInt(line)));
            var current = Event.current;
            GUI.DrawTexture(new Rect(0, 0, w, h), backdrop);
            float pw = Mathf.Min(w * .94f, h * 1.8f), ph = h * .86f, px = (w - pw) / 2, py = (h - ph) / 2, pad = line * .8f;
            var frame = new Rect(px, py, pw, ph);
            GUI.DrawTexture(frame, panel);
            Outline(frame, Mathf.Max(2f, line * .08f));
            Text(new Rect(px + pad, py + pad * .6f, pw, line * 1.6f), "Deck Stats", title, Align.Left);
            var close = new Rect(px + pw - pad - line * 4.2f, py + pad * .7f, line * 4.2f, line * 1.4f);
            if (Button(close, NativeStrings.Get("GLOBAL_BUTTON_CLOSE", "Close"))) { Close("close button"); return; }

            float top = py + pad * .6f + line * 2.1f, bottom = py + ph - pad;
            if (book == null || book.Count == 0)
            {
                Text(new Rect(px + pad, top, pw - pad * 2, line * 1.4f), "No finished games yet. Play a match and your decks show up here.", body, Align.Left);
                return;
            }
            selected = Mathf.Clamp(selected, 0, book.Count - 1);
            var list = new Rect(px + pad, top, pw * .27f, bottom - top);
            var detail = new Rect(list.xMax + pad, top, px + pw - pad - list.xMax - pad, bottom - top);
            bool listTap = HandleScroll(current, list, detail, line);
            DeckList(list, line, listTap);
            Detail(detail, book[selected], line);
            DrawScrollbar(list, listScroll, listHeight, line);
            DrawScrollbar(detail, detailScroll, detailHeight, line);
        }
        catch (Exception error)
        {
            log?.LogWarning("STATS_SCREEN closed after an error: " + error);
            Close("error");
        }
    }

    // Both mouse wheel and pointer/touch drag scroll either pane; returns true only on a non-drag release that started in the deck list.
    private static bool HandleScroll(Event current, Rect list, Rect detail, float line)
    {
        float listMax = Mathf.Max(0, listHeight - list.height), detailMax = Mathf.Max(0, detailHeight - detail.height);
        listScroll = Mathf.Clamp(listScroll, 0, listMax);
        detailScroll = Mathf.Clamp(detailScroll, 0, detailMax);
        if (current.type == EventType.ScrollWheel)
        {
            float step = current.delta.y * line * .9f;
            if (list.Contains(current.mousePosition)) { listScroll = Mathf.Clamp(listScroll + step, 0, listMax); current.Use(); }
            else if (detail.Contains(current.mousePosition)) { detailScroll = Mathf.Clamp(detailScroll + step, 0, detailMax); current.Use(); }
            return false;
        }
        if (current.type == EventType.MouseDown && current.button == 0)
        {
            dragPane = list.Contains(current.mousePosition) ? 1 : detail.Contains(current.mousePosition) ? 2 : 0;
            dragStartY = dragLastY = current.mousePosition.y;
            dragged = false;
            return false;
        }
        if (current.type == EventType.MouseDrag && dragPane != 0)
        {
            float y = current.mousePosition.y;
            if (!dragged && Mathf.Abs(y - dragStartY) > line * .35f) dragged = true;
            if (dragged)
            {
                float dy = dragLastY - y;
                if (dragPane == 1) listScroll = Mathf.Clamp(listScroll + dy, 0, listMax);
                else detailScroll = Mathf.Clamp(detailScroll + dy, 0, detailMax);
                current.Use();
            }
            dragLastY = y;
            return false;
        }
        if (current.type == EventType.MouseUp && dragPane != 0)
        {
            bool tap = current.button == 0 && dragPane == 1 && !dragged;
            bool consume = dragged;
            dragPane = 0; dragged = false;
            if (consume) current.Use();
            return tap;
        }
        return false;
    }

    private static void DrawScrollbar(Rect area, float scroll, float contentHeight, float line)
    {
        if (contentHeight <= area.height + 1f) return;
        float barW = Mathf.Max(3f, line * .18f);
        float thumbH = Mathf.Max(line * 1.2f, area.height * (area.height / contentHeight));
        float ratio = scroll / Mathf.Max(1f, contentHeight - area.height);
        float thumbY = area.y + ratio * (area.height - thumbH);
        GUI.DrawTexture(new Rect(area.xMax - barW, thumbY, barW, thumbH), border);
    }

    private static void DeckList(Rect area, float line, bool allowTap)
    {
        GUI.BeginGroup(area, new GUIContent(), hidden);
        try
        {
            Event current = Event.current;
            float y = -listScroll, rowHeight = line * 2.3f;
            for (int i = 0; i < book.Count; i++)
            {
                var entry = book[i];
                var row = new Rect(0, y, area.width, rowHeight - line * .2f);
                GUI.DrawTexture(row, i == selected ? rowSelected : rowFill);
                Text(new Rect(row.x + line * .5f, row.y + line * .15f, row.width - line, line * 1.05f), entry.Name, body, Align.Left);
                var stats = entry.Stats;
                Text(new Rect(row.x + line * .5f, row.y + line * 1.1f, row.width - line, line * .9f),
                    DeckStatsText.ClassName(entry.Class) + "   " + DeckStatsText.Record(stats.Wins, stats.Losses), small, Align.Left);
                if (allowTap && row.Contains(current.mousePosition))
                {
                    if (i != selected) { selected = i; detailScroll = 0; CardArt.Clear(); }
                    current.Use();
                }
                y += rowHeight;
            }
            listHeight = y + listScroll;
        }
        finally { GUI.EndGroup(); }
    }

    private static void Detail(Rect area, DeckStatsEntry entry, float line)
    {
        GUI.BeginGroup(area, new GUIContent(), hidden);
        try
        {
            var stats = entry.Stats;
            float y = -detailScroll, width = area.width;
            Text(new Rect(0, y, width, line * 1.3f), entry.Name, heading, Align.Left);
            y += line * 1.3f;
            string modes = "Ranked " + stats.RankedWins + "–" + stats.RankedLosses + "     Casual " + stats.CasualWins + "–" + stats.CasualLosses;
            Text(new Rect(0, y, width, line), DeckStatsText.ClassName(entry.Class) + "     " + DeckStatsText.Record(stats.Wins, stats.Losses) + "     " + modes, body, Align.Left);
            y += line * 1.6f;

            // Against each class: chips, four to a row.
            Text(new Rect(0, y, width, line), "Against each class", heading, Align.Left);
            y += line * 1.2f;
            var classes = stats.ByClass.OrderByDescending(pair => pair.Value[0] + pair.Value[1]).ThenBy(pair => pair.Key, StringComparer.Ordinal).ToList();
            if (classes.Count == 0) { Text(new Rect(0, y, width, line), "No opponents recorded yet.", small, Align.Left); y += line * 1.2f; }
            float chipWidth = (width - line * .6f) / 4, chipHeight = line * 1.3f;
            for (int i = 0; i < classes.Count; i++)
            {
                var record = classes[i].Value;
                var box = new Rect((i % 4) * (chipWidth + line * .2f), y + (i / 4) * (chipHeight + line * .2f), chipWidth, chipHeight);
                GUI.DrawTexture(box, chip);
                Text(new Rect(box.x + line * .4f, box.y, box.width - line * .8f, box.height), DeckStatsText.ClassName(classes[i].Key) + "  " + record[0] + "–" + record[1], body, Align.Left);
                Shaded(new Rect(box.x + line * .4f, box.y, box.width - line * .8f, box.height), record[0], record[0] + record[1], Align.Right);
            }
            if (classes.Count > 0) y += ((classes.Count + 3) / 4) * (chipHeight + line * .2f) + line * .4f;

            // The cards: an art tile and four rates each.
            Text(new Rect(0, y, width, line), NativeStrings.Get("GLUE_STORE_MODE_CARDS", "Cards"), heading, Align.Left);
            Text(new Rect(0, y, width, line), stats.TrackedGames == 0 ? "card win rates start with your next game"
                : "over " + stats.TrackedGames + (stats.TrackedGames == 1 ? " game" : " games") + " with card stats", small, Align.Right);
            y += line * 1.2f;
            float tileWidth = Mathf.Min(width * .42f, line * 13f), columns = (width - tileWidth - line * .5f) / 5f, tileHeight = line * 1.35f;
            string[] names = { "Mulligan", "Kept", "Drawn", "Played", "Games played" };
            for (int c = 0; c < names.Length; c++)
                Text(new Rect(tileWidth + line * .5f + columns * c, y, columns, line), names[c], small, Align.Center);
            y += line * 1.05f;
            foreach (var card in Cards(entry))
            {
                var stat = stats.For(card.Id);
                if (y + tileHeight > 0 && y < area.height)
                {
                    NativeMatchTracker.Tile(0, y, tileWidth, tileHeight, card.Id, card.Cost.ToString(), card.Name, card.Copies, card.Legendary);
                    float x = tileWidth + line * .5f;
                    Shaded(new Rect(x, y, columns, tileHeight), stat?.OpeningWins ?? 0, stat?.OpeningGames ?? 0, Align.Center);
                    Plain(new Rect(x + columns, y, columns, tileHeight), stat == null || stat.OfferedGames == 0 ? "–" : stat.KeptGames + " of " + stat.OfferedGames);
                    Shaded(new Rect(x + columns * 2, y, columns, tileHeight), stat?.DrawnWins ?? 0, stat?.DrawnGames ?? 0, Align.Center);
                    Shaded(new Rect(x + columns * 3, y, columns, tileHeight), stat?.PlayedWins ?? 0, stat?.PlayedGames ?? 0, Align.Center);
                    Plain(new Rect(x + columns * 4, y, columns, tileHeight), (stat?.PlayedGames ?? 0).ToString());
                }
                y += tileHeight;
            }
            y += line * .8f;

            // Recent games, newest first.
            Text(new Rect(0, y, width, line), "Recent games", heading, Align.Left);
            y += line * 1.2f;
            foreach (var game in stats.Recent)
            {
                bool won = game.Result == "Won";
                rate.normal.textColor = won ? new Color(.55f, .9f, .55f) : new Color(1f, .5f, .45f);
                Text(new Rect(0, y, line * 3f, line), DeckStatsText.Result(game.Result), rate, Align.Left);
                rate.normal.textColor = Color.white;
                string against = game.Cards?.OpponentClass ?? game.OpponentClass;
                string text = (string.IsNullOrEmpty(against) ? "" : "vs " + DeckStatsText.ClassName(against))
                    + (string.IsNullOrEmpty(game.Opponent) ? "" : " (" + game.Opponent + ")") + "   " + game.Turns + " turns   " + (game.Casual ? "Casual" : "Ranked");
                Text(new Rect(line * 3f, y, width - line * 7f, line), text, body, Align.Left);
                Text(new Rect(0, y, width, line), DeckStatsText.Day(game.Settled), small, Align.Right);
                y += line * 1.15f;
            }
            detailHeight = y + detailScroll;
        }
        finally { GUI.EndGroup(); }
    }

    private struct CardRow { internal string Id, Name; internal int Cost, Copies; internal bool Legendary; }

    // The deck's cards, one row per card with its copies, cheapest first.
    private static IEnumerable<CardRow> Cards(DeckStatsEntry entry) =>
        (entry.Cards ?? new List<string>()).GroupBy(id => id, StringComparer.Ordinal).Select(group => {
            var card = SabberStoneCore.Model.Cards.FromId(group.Key);
            return new CardRow { Id = group.Key, Name = card?.Name ?? group.Key, Cost = card?.Cost ?? 0, Copies = group.Count(),
                Legendary = card?.Rarity == SabberStoneCore.Enums.Rarity.LEGENDARY };
        }).OrderBy(row => row.Cost).ThenBy(row => row.Name, StringComparer.Ordinal);

    private static void Shaded(Rect area, int wins, int games, Align align)
    {
        float[] shade = DeckStatsText.Shade(wins, games);
        rate.normal.textColor = new Color(shade[0], shade[1], shade[2]);
        Text(area, DeckStatsText.Rate(wins, games), rate, align);
        rate.normal.textColor = Color.white;
    }

    private static void Plain(Rect area, string text) => Text(area, text, body, Align.Center);

    private static bool Button(Rect area, string text)
    {
        GUI.DrawTexture(area, border);
        GUI.DrawTexture(new Rect(area.x + 2, area.y + 2, area.width - 4, area.height - 4), rowSelected);
        Text(area, text, button, Align.Center);
        return GUI.Button(area, "", hidden);
    }

    private static void Outline(Rect area, float thick)
    {
        GUI.DrawTexture(new Rect(area.x, area.y, area.width, thick), border);
        GUI.DrawTexture(new Rect(area.x, area.yMax - thick, area.width, thick), border);
        GUI.DrawTexture(new Rect(area.x, area.y, thick, area.height), border);
        GUI.DrawTexture(new Rect(area.xMax - thick, area.y, thick, area.height), border);
    }
}
