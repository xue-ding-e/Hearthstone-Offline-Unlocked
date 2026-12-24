using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using static MatchOverlay;

// The card chips (CardChips): under each card in the opponent's hand, on each hero power and on each quest or other counter beside a
// hero. NativeMatchTracker refreshes them when the native board has settled and draws them each frame. The facts come from the engine
// as the player's fair view of the history shows them (HistoryFacts.ProjectForFairView): a creator or a returned card is named only
// when the player saw it, an opponent's Secret shows nothing, and a hidden card's identity never does. Entity ids are public in the
// client too, using the client's current entity ids. It fails closed on its own: an error turns only the chips off for the
// session.
internal static class NativeCardChips
{
    private static Dictionary<int, Chip> chips = new Dictionary<int, Chip>();
    private static bool failed;
    private static string lastSummary;
    private static GUIStyle label, detail;
    private static int styleSize;
    private static float pillHeight;
    private static Texture2D pill, detailBack, detailEdge;
    private static readonly Color[] TagColors = {
        new Color(1f, .78f, .35f),   // Created
        new Color(.55f, .85f, 1f),   // Drawn
        new Color(.6f, 1f, .6f),     // Returned
        new Color(1f, .5f, .45f),    // Temporary
    };

    internal static bool Failed => failed;
    private static BepInEx.Logging.ManualLogSource log;
    internal static void Initialize(BepInEx.Logging.ManualLogSource logger) => log = logger;

    internal static void Forget() { chips = new Dictionary<int, Chip>(); lastSummary = null; }

#if ENGINE_SOURCE
    internal static void Observe(SabberStoneCore.Model.Game game, NativeMatch match, bool hand, bool counters)
    {
        if (failed) return;
        try
        {
            var found = new Dictionary<int, Chip>();
            if (hand) OpponentHandChips.Collect(game, match, found);
            if (counters) foreach (var player in new[] { game.Player1, game.Player2 })
            {
                var power = player.Hero?.HeroPower;
                var imbued = CardChips.HeroPower(SabberStoneCore.Actions.ImbueRules.Count(player));
                if (power != null && imbued != null) found[power.Id] = imbued;
                foreach (var counter in player.SecretZone)
                {
                    // An opponent's Secret is hidden until it is revealed; their quests, sidequests and other counters are public.
                    if (player != game.Player1 && counter.Card.IsSecret && counter[SabberStoneCore.Enums.GameTag.REVEALED] == 0) continue;
                    var quest = CardChips.Quest(counter.Card.Name, counter[SabberStoneCore.Enums.GameTag.QUEST_PROGRESS],
                        counter[SabberStoneCore.Enums.GameTag.QUEST_PROGRESS_TOTAL]);
                    if (quest != null) found[counter.Id] = quest;
                }
            }
            chips = found;
            string summary = CardChips.Summary(found);
            if (summary != lastSummary) { lastSummary = summary; log?.LogInfo("CARD_CHIPS " + summary); }
        }
        catch (Exception error)
        {
            failed = true; chips = new Dictionary<int, Chip>();
            log?.LogWarning("CARD_CHIPS off for the session: " + error);
        }
    }

#endif

    // Anchor each hand chip to its own card throughout the animation.
    internal static void Draw()
    {
        if (failed || chips.Count == 0) return;
        try
        {
            var state = GameState.Get();
            if (state == null) return;
            int size = Size;
            Styles(size);
            Chip hovered = null; Rect hoveredArea = Rect.zero;
            var opposing = state.GetOpposingSidePlayer();
            var hand = opposing?.GetHandZone()?.GetCards();
            if (hand != null)
            {
                var placed = new List<KeyValuePair<Rect, Chip>>();
                foreach (Card card in hand)
                {
                    if (!chips.TryGetValue(card.GetEntity()?.GetEntityId() ?? 0, out var chip)) continue;
                    var rect = CardRect(card);
                    if (rect.width <= 0) continue;
                    placed.Add(new KeyValuePair<Rect, Chip>(rect, chip));
                }
                if (placed.Count > 0)
                {
                    float gap = Mathf.Max(3f, size * .35f), maxRoom = size * 6f;
                    var centres = placed.Select(p => p.Key.center.x).OrderBy(x => x).ToList();
                    foreach (var pair in placed)
                    {
                        float x = pair.Key.center.x, nearest = float.MaxValue;
                        for (int i = 0; i < centres.Count; i++)
                        {
                            float delta = Mathf.Abs(centres[i] - x);
                            if (delta > .5f && delta < nearest) nearest = delta;
                        }
                        float room = Mathf.Min(nearest - gap, maxRoom);
                        var area = Pill(pair.Value, x, pair.Key.yMax - pillHeight * .45f, room);
                        if (area.Contains(Event.current.mousePosition)) { hovered = pair.Value; hoveredArea = area; }
                    }
                }
            }
            foreach (var player in new[] { state.GetFriendlySidePlayer(), opposing })
            {
                if (player == null) continue;
                var power = player.GetHeroPowerCard();
                if (power != null && chips.TryGetValue(power.GetEntity()?.GetEntityId() ?? 0, out var imbued))
                {
                    var rect = CardRect(power);
                    if (rect.width > 0)
                    {
                        // Above the cost gem, which stands over the top of the hero power's frame, so the chip doesn't cover the cost.
                        var gem = PartRect(power, power.GetActor()?.m_manaObject);
                        float top = gem.width > 0 ? Mathf.Min(rect.yMin, gem.yMin) - pillHeight - size * .15f : rect.yMin - pillHeight / 2f;
                        var area = Pill(imbued, rect.center.x, Mathf.Max(0f, top), size * 6f);
                        if (area.Contains(Event.current.mousePosition)) { hovered = imbued; hoveredArea = area; }
                    }
                }
                var counters = player.GetSecretZone()?.GetCards();
                if (counters == null) continue;
                foreach (Card counter in counters)
                {
                    if (!chips.TryGetValue(counter.GetEntity()?.GetEntityId() ?? 0, out var quest)) continue;
                    var rect = CardRect(counter);
                    if (rect.width <= 0) continue;
                    // To the left of the quest marker, level with its middle.
                    var area = Pill(quest, rect.xMin - size * .3f, rect.center.y - pillHeight / 2f, size * 6f, Anchor.Right);
                    if (area.Contains(Event.current.mousePosition)) { hovered = quest; hoveredArea = area; }
                }
            }
            if (hovered != null) Detail(hovered, hoveredArea);
        }
        catch (Exception error)
        {
            failed = true; chips = new Dictionary<int, Chip>();
            log?.LogWarning("CARD_CHIPS off for the session: " + error);
        }
    }

    // A card's rendered bounds in GUI coordinates: its main mesh, else all of its renderers.
    internal static Rect CardRect(Card card)
    {
        var actor = card?.GetActor();
        if (actor == null || !actor.gameObject.activeInHierarchy) return Rect.zero;
        Rect rect = GuiRect(actor.GetMeshRenderer(), actor.gameObject.layer);
        if (rect.width > 0) return rect;
        Camera view = CameraUtils.FindFirstByLayerMask(1 << actor.gameObject.layer);
        if (view == null) return Rect.zero;
        Rect screen = DeckLayout.ScreenRect(actor.gameObject, view);
        return screen.width <= 0 ? Rect.zero : new Rect(screen.xMin, Screen.height - screen.yMax, screen.width, screen.height);
    }

    // One part of a card's actor (its cost gem, say) in GUI coordinates; empty when it has no part or nothing of it is drawn.
    private static Rect PartRect(Card card, GameObject part)
    {
        var actor = card?.GetActor();
        if (actor == null || part == null || !part.activeInHierarchy) return Rect.zero;
        Camera view = CameraUtils.FindFirstByLayerMask(1 << actor.gameObject.layer);
        if (view == null) return Rect.zero;
        Rect screen = DeckLayout.ScreenRect(part, view);
        return screen.width <= 0 ? Rect.zero : new Rect(screen.xMin, Screen.height - screen.yMax, screen.width, screen.height);
    }

    internal static float PillHeight { get { Styles(Size); return pillHeight; } }

    private static int Size => Mathf.Max(8, Mathf.RoundToInt(Screen.height * NativeMatchTracker.TextShare * .54f));

    internal enum Anchor { Centre, Left, Right }

    // A pill in the chips' style for another overlay (the attack counters, the turn countdown): the text, its colour, and where x is
    // (its centre, its left edge or its right edge), centred on y. sizeAs, when given, sets the width (the widest reading of a
    // changing number, so the pill does not twitch). Returns where it went.
    internal static Rect Badge(string text, Color color, float x, float y, Anchor anchor, string sizeAs = null)
    {
        Styles(Size);
        var chip = new Chip { Label = text };
        float width = Mathf.Max(Measure(text, label).x, sizeAs == null ? 0f : Measure(sizeAs, label).x) + pillHeight * .68f;
        return Pill(chip, x, y - pillHeight / 2f, Screen.width, anchor, color, width);
    }

    // One pill with its top at y, at most room wide: the label shrinks (to two thirds) before the pill outgrows it. x is its centre,
    // its left edge or its right edge (anchor). The label's colour says how the card came (ChipTag), red when it is Temporary.
    private static Rect Pill(Chip chip, float x, float y, float room, Anchor anchor = Anchor.Centre, Color? color = null, float least = 0f)
    {
        float h = pillHeight, pad = h * .34f;
        int font = styleSize;
        Vector2 text = Measure(chip.Label, label);
        while (font > styleSize * 2 / 3 && text.x + pad * 2 > room)
        {
            label.fontSize = --font;
            text = Measure(chip.Label, label);
        }
        float width = Mathf.Max(least, Mathf.Min(Mathf.Max(h * 1.4f, text.x + pad * 2), Mathf.Max(h * 1.4f, room)));
        float left = anchor == Anchor.Left ? x : anchor == Anchor.Right ? x - width : x - width / 2f;
        var area = new Rect(Mathf.Round(left), Mathf.Round(y), Mathf.Round(width), h);
        float half = h / 2f;
        DrawPart(new Rect(area.x, area.y, half, h), pill, new Rect(0f, 0f, .5f, 1f));
        DrawPart(new Rect(area.x + half, area.y, area.width - h, h), pill, new Rect(.5f, 0f, 1f / pill.width, 1f));
        DrawPart(new Rect(area.xMax - half, area.y, half, h), pill, new Rect(.5f, 0f, .5f, 1f));
        label.normal.textColor = color.HasValue ? color.Value : chip.Tags.Contains(ChipTag.Temporary) ? TagColors[(int)ChipTag.Temporary]
            : chip.Tags.Count > 0 ? TagColors[(int)chip.Tags[0]] : Color.white;
        Text(area, chip.Label, label, Align.Center);
        label.fontSize = styleSize;
        return area;
    }

    // The hovered chip's detail, under it (over it near the bottom of the screen), kept on screen.
    private static void Detail(Chip chip, Rect area)
    {
        if (string.IsNullOrEmpty(chip.Detail)) return;
        string[] lines = chip.Detail.Split('\n');
        float width = 0f, line = styleSize * 1.35f, pad = styleSize * .5f;
        foreach (string text in lines) width = Mathf.Max(width, Measure(text, detail).x);
        var box = new Rect(area.center.x - width / 2f - pad, area.yMax + pad * .5f, width + pad * 2, line * lines.Length + pad * 2);
        if (box.yMax > Screen.height) box.y = area.yMin - box.height - pad * .5f;
        box.x = Mathf.Clamp(box.x, 0f, Mathf.Max(0f, Screen.width - box.width));
        GUI.DrawTexture(new Rect(box.x - 1f, box.y - 1f, box.width + 2f, box.height + 2f), detailEdge);
        GUI.DrawTexture(box, detailBack);
        for (int i = 0; i < lines.Length; i++) Text(new Rect(box.x + pad, box.y + pad + line * i, width, line), lines[i], detail, Align.Left);
    }

    private static void Styles(int size)
    {
        if (label != null && styleSize == size) return;
        detailBack = detailBack ?? Solid(new Color(.04f, .05f, .07f, .95f));
        detailEdge = detailEdge ?? Solid(new Color(.75f, .62f, .35f, .9f));
        pillHeight = Mathf.Round(size * 1.38f);
        int across = Mathf.Max(8, Mathf.RoundToInt(pillHeight));
        if (pill != null) UnityEngine.Object.Destroy(pill);
        pill = Disc(across, new Color(.06f, .07f, .1f, .92f), new Color(.78f, .64f, .36f, .95f), Mathf.Max(1f, across / 14f));
        label = MatchOverlay.Label(size, Color.white);
        detail = MatchOverlay.Label(size, new Color(.92f, .93f, .96f));
        styleSize = size;
    }

    // A smooth disc, across pixels wide: fill inside, an edge ring of the given width, transparent outside. The pill's two halves
    // are its two halves, and its middle is its centre column stretched.
    private static Texture2D Disc(int across, Color fill, Color ring, float edgeWidth)
    {
        var texture = new Texture2D(across, across, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
        float radius = across / 2f;
        var pixels = new Color[across * across];
        for (int y = 0; y < across; y++)
            for (int x = 0; x < across; x++)
            {
                float dx = x + .5f - radius, dy = y + .5f - radius, d = Mathf.Sqrt(dx * dx + dy * dy);
                Color c = Color.Lerp(fill, ring, Mathf.Clamp01(d - (radius - edgeWidth) + .5f));
                c.a *= Mathf.Clamp01(radius - d + .5f);
                pixels[y * across + x] = c;
            }
        texture.SetPixels(pixels); texture.Apply();
        return texture;
    }
}
