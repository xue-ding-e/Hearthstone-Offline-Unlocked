#if ENGINE_SOURCE
using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using BepInEx.Logging;
using SoloStone.DeckProofs;
using UnityEngine;
using EngineGame = SabberStoneCore.Model.Game;

// The display is read-only. Generating receipts neither consumes the match RNG nor modifies saved decks.
internal static class NativeDeckProof
{
    private static ConfigEntry<bool> visible;
    private static ConfigEntry<int> corner, scale;
    private static ManualLogSource log;
    private static GUIStyle label;
    private static int fontSize;
    private static GUIContent[] rows;
    private static float measuredWidth;
    private static NativeMatch owner;
    private static DeckOrder previous;
    private static Guid id;
    private static string ruleset;
    private static long revision, action;
    private static byte[] key;
    private static bool failed;

    internal static void Initialize(ManualLogSource logger, ConfigFile config)
    {
        log = logger;
        visible = config.Bind("DeckProof", "Visible", false, "Show the four order receipts during a match (F8).");
        corner = config.Bind("DeckProof", "Corner", 0, "Shift+F8 cycles top left, top right, bottom right and bottom left.");
        scale = config.Bind("DeckProof", "Scale", 100, "Ctrl+F8 cycles the font size, in percent.");
    }

    internal static void Tick()
    {
        if (visible == null || failed) return;
        if (owner != null && !ReferenceEquals(owner, ClientBridge.CurrentMatch)) Clear();
        if (!Input.GetKeyDown(KeyCode.F8)) return;
        try
        {
            if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift))
                corner.Value = (Mathf.Clamp(corner.Value, 0, 3) + 1) % 4;
            else if (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl))
                scale.Value = scale.Value >= 150 ? 75 : Mathf.Clamp(scale.Value + 25, 75, 150);
            else visible.Value = !visible.Value;
        }
        catch (Exception e) { Fail(e); }
    }

    internal static void Begin(NativeMatch match, EngineGame game, DeckOrder shuffled)
    {
        Clear();
        try
        {
            owner = match;
            if (!Guid.TryParse(match.MatchId, out id)) id = Guid.NewGuid();
            key = DeckCommitments.CreateSecret();
            ruleset = game.PoolFormat.ToString() + "/" + game.OfflinePools.Hash;
            if (shuffled != null) Capture(shuffled, "shuffled");
            Capture(EngineDeckOrder.Read(game), "dealt");
        }
        catch (Exception e) { Fail(e); }
    }

    internal static void Observe(NativeMatch match)
    {
        if (failed || !ReferenceEquals(owner, match)) return;
        try
        {
            action++;
            var current = EngineDeckOrder.Read(match.Game);
            if (!current.SameAs(previous)) Capture(current, "changed");
        }
        catch (Exception e) { Fail(e); }
    }

    private static void Capture(DeckOrder current, string stage)
    {
        previous = current;
        var receipt = DeckCommitments.Create(id, ruleset, revision++, action, stage, current, key).Proof;
        Show(receipt, "Local");
    }

    internal static void Show(DeckProof receipt, string backend)
    {
        if (receipt == null || !receipt.IsPlayerSafe()) { Clear(); return; }
        var lines = new List<string> { backend + "  |  Deck #" + receipt.Revision + "   v" + receipt.Version +
            "     F8  /  Shift+F8  /  Ctrl+F8" };
        foreach (var digest in receipt.Digests)
        {
            lines.Add(digest.Scope + "  SHA256  " + digest.Sha256);
            lines.Add("     MD5  " + digest.Md5);
            lines.Add("     Salt  " + digest.SaltPreview);
        }
        rows = lines.Select(s => new GUIContent(s)).ToArray();
        measuredWidth = 0;
    }

    internal static void Clear()
    {
        if (key != null) Array.Clear(key, 0, key.Length);
        key = null;
        previous = null;
        rows = null;
        revision = action = 0;
        owner = null;
        failed = false;
    }

    private static void Fail(Exception error)
    {
        failed = true;
        log?.LogWarning("Deck receipts unavailable: " + error.GetType().Name);
    }

    internal static void Draw(bool linked)
    {
        if (failed || visible == null || !visible.Value || rows == null || !linked && !ClientBridge.OwnsLiveMatch
            || Event.current.type != EventType.Repaint) return;
        Color oldColor = GUI.color;
        try
        {
            int size = Mathf.Clamp(Mathf.RoundToInt(Screen.height * .013f * Mathf.Clamp(scale.Value, 75, 150) / 100f), 10, 46);
            if (label == null || fontSize != size)
            {
                fontSize = size;
                label = new GUIStyle(GUI.skin.label) { fontSize = size, wordWrap = false, padding = new RectOffset() };
                label.normal.textColor = Color.white;
                measuredWidth = 0;
            }
            float step = size * 1.38f, pad = size * .8f;
            if (measuredWidth == 0) measuredWidth = rows.Max(s => label.CalcSize(s).x);
            float width = Mathf.Min(Screen.width - 16, measuredWidth + 2 * pad);
            float height = step * rows.Length + pad * 2;
            int pos = Mathf.Clamp(corner.Value, 0, 3);
            float x = pos == 1 || pos == 2 ? Screen.width - width - 8 : 8;
            float y = pos >= 2 ? Screen.height - height - 8 : 8;
            GUI.color = new Color(.025f, .06f, .1f, .89f);
            GUI.DrawTexture(new Rect(x, y, width, height), Texture2D.whiteTexture);
            for (int i = 0; i < rows.Length; i++)
            {
                GUI.color = i % 3 == 1 ? new Color(.5f, .94f, .86f) : Color.white;
                GUI.Label(new Rect(x + pad, y + pad + step * i, width - 2 * pad + 1, step), rows[i], label);
            }
        }
        catch (Exception e) { Fail(e); }
        finally { GUI.color = oldColor; }
    }
}
#endif
