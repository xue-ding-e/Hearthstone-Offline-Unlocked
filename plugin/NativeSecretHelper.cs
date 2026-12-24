using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using static MatchOverlay;

// Update only on a settled board. A revealed Secret rules out duplicates in slots that
// coexisted with it; an action that did not reveal anything is not proof of identity.
internal static class NativeSecretHelper
{
    private static SecretCandidates candidates = new SecretCandidates();
    private static bool failed;
    private static string lastSummary;
    private static List<SecretRow> rows = new List<SecretRow>();
    private static GUIStyle title;
    private static int styleSize;
    private static Texture2D back, edge;
    private static BepInEx.Logging.ManualLogSource log;

    internal static bool Failed => failed;
    internal static void Initialize(BepInEx.Logging.ManualLogSource logger) => log = logger;
    internal static void Forget() { candidates = new SecretCandidates(); rows = new List<SecretRow>(); lastSummary = null; }
    private static bool On => !failed && MatchOverlay.Settings != null && MatchOverlay.Settings.SecretHelper;

    private static void Fail(Exception error)
    {
        failed = true; Forget();
        log?.LogWarning("SECRET_HELPER off for the session: " + error);
    }

#if ENGINE_SOURCE
    // Called by NativeMatchTracker when the board settles: start tracking new hidden Secrets, forget revealed ones.
    internal static void Observe(SabberStoneCore.Model.Game game)
    {
        if (!On) return;
        try { Sync(game); }
        catch (Exception error) { Fail(error); }
    }

    private static void Sync(SabberStoneCore.Model.Game game)
    {
        var them = game.Player2;
        var hidden = them.SecretZone.Where(s => s.Card.IsSecret && !s.Card.IsQuest && s[SabberStoneCore.Enums.GameTag.REVEALED] == 0).ToList();
        var ids = hidden.Select(s => s.Id).ToList();
        // Tracked Secrets that left play revealed (they went off): their card can't be any Secret that was beside them.
        var revealed = new Dictionary<int, string>();
        foreach (int id in candidates.Tracked)
            if (!ids.Contains(id) && game.IdEntityDic.TryGetValue(id, out var gone) && gone[SabberStoneCore.Enums.GameTag.REVEALED] == 1)
                revealed[id] = gone.Card.Name;
        candidates.Keep(ids, revealed);
        foreach (var secret in hidden) if (!candidates.Tracks(secret.Id)) candidates.Track(secret.Id, Pool(game));
        Publish();
    }

    private static void Publish()
    {
        rows = candidates.Rows();
        string summary = candidates.Summary();
        if (summary != lastSummary) { lastSummary = summary; log?.LogInfo("SECRET_HELPER " + (summary.Length == 0 ? "none" : summary)); }
    }

    private static IEnumerable<SecretOption> Pool(SabberStoneCore.Model.Game game)
    {
        var them = game.Player2;
        return FairBotState.TrackerSecretPool(game.PoolFormat, them.HeroClass, them.Hero.Card.Id)
            .Select(card => new SecretOption { Id = card.Id, Name = card.Name, Cost = card.Cost,
                Legendary = card.Rarity == SabberStoneCore.Enums.Rarity.LEGENDARY });
    }
#endif

    // Each frame: beside the opponent's hero while they have a hidden Secret, a heading and the candidates as the deck tracker's card
    // tiles, the ruled-out ones dimmed, in columns of five: the first next to the hero, each further one to the left. Hovering a tile
    // shows the full card beside the list (NativeTrackerPreview).
    internal const int ColumnRows = 5;
    internal static void Draw()
    {
        if (!On || rows.Count == 0) return;
        try
        {
            var hero = GameState.Get()?.GetOpposingSidePlayer()?.GetHeroCard();
            var heroRect = NativeCardChips.CardRect(hero);
            if (heroRect.width <= 0) return;
            int size = Mathf.Max(8, Mathf.RoundToInt(Screen.height * NativeMatchTracker.TextShare * .5f));
            Styles(size);
            int left = rows.Count(r => r.Possible);
            string heading = candidates.Hidden == 1 ? "Secret: " + left + " possible" : candidates.Hidden + " Secrets: " + left + " possible";
            if (left == 0) heading = candidates.Hidden == 1 ? "Secret: not from their class" : candidates.Hidden + " Secrets: not from their class";
            float line = size * 1.35f, pad = size * .55f, gap = pad * .6f;
            float row = Screen.height * NativeMatchTracker.RowShare * .7f;
            int columns = (rows.Count + ColumnRows - 1) / ColumnRows, perColumn = Mathf.Min(ColumnRows, rows.Count);
            float column = NativeMatchTracker.TileWidth(row, rows.Select(r => r.Option.Name));
            float width = Mathf.Max(Measure(heading, title).x, columns * column + (columns - 1) * gap);
            var box = new Rect(heroRect.xMin - width - pad * 3f, heroRect.yMin, width + pad * 2f, line + row * perColumn + pad * 2f);
            box.x = Mathf.Max(0f, box.x);
            if (box.yMax > Screen.height) box.y = Mathf.Max(0f, Screen.height - box.height);
            GUI.DrawTexture(new Rect(box.x - 1f, box.y - 1f, box.width + 2f, box.height + 2f), edge);
            GUI.DrawTexture(box, back);
            Text(new Rect(box.x + pad, box.y + pad, width, line), heading, title, Align.Left);
            SecretRow hovered = null; Rect hoveredArea = Rect.zero;
            for (int i = 0; i < rows.Count; i++)
            {
                var secret = rows[i];
                int c = i / ColumnRows;
                var area = new Rect(box.xMax - pad - (c + 1) * column - c * gap, box.y + pad + line + (i % ColumnRows) * row, column, row);
                NativeMatchTracker.Tile(area.x, area.y, area.width, row, secret.Option.Id, secret.Option.Cost.ToString(), secret.Option.Name, 1,
                    secret.Option.Legendary, dim: !secret.Possible);
                if (area.Contains(Event.current.mousePosition)) { hovered = secret; hoveredArea = area; }
            }
            // On the list's left, where the board is open; on its right (over the hero) when the screen's edge is too close.
            if (hovered != null) NativeTrackerPreview.Show(hovered.Option.Id, hoveredArea, box, box.x >= NativeTrackerPreview.Width);
        }
        catch (Exception error) { Fail(error); }
    }

    private static void Styles(int size)
    {
        if (title != null && styleSize == size) return;
        back = back ?? Solid(new Color(.05f, .06f, .09f, .92f));
        edge = edge ?? Solid(new Color(.78f, .64f, .36f, .95f));
        title = MatchOverlay.Label(size, new Color(1f, .85f, .5f));
        styleSize = size;
    }
}
