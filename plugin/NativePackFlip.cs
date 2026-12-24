using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

// Single-pack Flip All mounts a native text plank on the same UI layer as Done, below the card fan.
// Each flip uses PackOpeningCard.ForceReveal; mass openings keep their native Reveal All and Continue controls.
// NativeUIProbe supplies only an unacknowledged single-pack director. Failures hide this optional button.
internal static class NativePackFlip
{
    private const float HandheldScale = 1.3f;
    private const int DoneLayer = 19; // PackOpeningDirector.OnDoneButtonLoadAttempted: IgnoreFullScreenEffects.
    private static readonly FieldInfo HiddenCards = AccessTools.Field(typeof(PackOpeningDirector), "m_hiddenCards");
    private static readonly FieldInfo HiddenCardList = HiddenCards == null ? null : AccessTools.Field(HiddenCards.FieldType, "m_cards");
    private static readonly PackFlipSequence sequence = new PackFlipSequence();
    private static readonly List<PackFlipCard> states = new List<PackFlipCard>();
    private static ManualLogSource log;
    private static UIBButton button;
    private static PackOpening host;
    private static PackOpeningDirector director;
    private static PackOpeningCard[] cards = Array.Empty<PackOpeningCard>();
    private static bool disabled, placed, phoneFailureLogged;
    private static int placedWidth, placedHeight;
    private static string logged = "", clearanceWarning = "";

    internal static UIBButton Button => button != null && button.gameObject.activeInHierarchy ? button : null;

    internal static void Initialize(ManualLogSource logger) { log = logger; }

    // reveal: the director of the committed, not yet acknowledged reveal (null otherwise). Main thread, every frame.
    internal static void Update(PackOpeningDirector reveal)
    {
        if (disabled) return;
        try { Tick(reveal); }
        catch (Exception error)
        {
            disabled = true;
            Retire();
            log?.LogError("PACK_FLIP disabled for the session after failure: " + error);
        }
    }

    private static void Tick(PackOpeningDirector reveal)
    {
        PackOpening pack = reveal != null && !reveal.IsMassPackOpening() ? PackOpening.Get() : null;
        director = pack != null ? reveal : null;
        Read(director);
        bool paused = Paused();
        float now = Time.realtimeSinceStartup;
        PackFlipStep step = sequence.Step(director, states, now, paused, out int index);
        if (step == PackFlipStep.Reveal)
        {
            Log("run");
            cards[index].ForceReveal();
            log?.LogInfo("PACK_FLIP reveal card=" + (index + 1) + ";revealed=" + cards[index].IsRevealed());
        }
        else if (sequence.Stalled) Log("stalled");
        else if (step == PackFlipStep.Idle) Log(director == null ? "" : PackFlipSequence.Landed(states) ? "ready" : "waiting");
        bool show = sequence.ButtonVisible(director, states, paused);
        if (!show) { if (button != null && button.gameObject.activeSelf) button.gameObject.SetActive(false); return; }
        if (button == null || host != pack) { Retire(); button = Create(pack.m_BackButton); host = pack; placed = false; }
        if (UniversalInputManager.UsePhoneUI)
        {
            if (!button.gameObject.activeSelf) { button.gameObject.SetActive(true); button.SetText(PackFlipText.ButtonLabel); }
            if (!PlacePhone(pack, out string reason))
            {
                button.gameObject.SetActive(false);
                if (!phoneFailureLogged)
                {
                    phoneFailureLogged = true;
                    log?.LogWarning("PACK_FLIP phone place failed: " + reason);
                }
            }
            return;
        }
        // Collider and camera bounds can lag a frame behind a fresh clone: stay hidden until the spot is on screen.
        if (placedWidth != Screen.width || placedHeight != Screen.height) placed = false;
        if (!placed && !(placed = Place(pack))) { button.gameObject.SetActive(false); return; }
        if (!button.gameObject.activeSelf) { button.gameObject.SetActive(true); button.SetText(PackFlipText.ButtonLabel); }
        CheckClearance(pack);
    }

    private static void Read(PackOpeningDirector reveal)
    {
        states.Clear();
        cards = Array.Empty<PackOpeningCard>();
        if (reveal == null) return;
        var hidden = HiddenCards?.GetValue(reveal) ?? throw new InvalidOperationException("director hidden cards missing");
        var list = HiddenCardList?.GetValue(hidden) as IEnumerable
            ?? throw new InvalidOperationException("hidden card list missing");
        cards = list.Cast<PackOpeningCard>().Where(card => card != null && card.gameObject.activeInHierarchy).ToArray();
        foreach (var card in cards)
        {
            Camera view = NativeUiTree.CameraOf(card.gameObject);
            float x = view != null ? view.WorldToScreenPoint(card.transform.position).x : card.transform.position.x;
            states.Add(new PackFlipCard(card.IsReady() && card.IsRevealEnabled() && card.IsInputEnabled(), card.IsRevealed(), x));
        }
    }

    // A dialog, the Game Menu, Options or a scene change covers the cards: no flip and no button until it closes.
    private static bool Paused() =>
        SceneMgr.Get()?.IsTransitioning() != false
        || UniversalInputManager.Get()?.IsDialogActive() == true || DialogManager.Get()?.ShowingDialog() == true
        || GameMenu.Get()?.GameMenuIsShown() == true || OptionsMenu.Get()?.IsShown() == true;

    private static void Click()
    {
        try
        {
            if (button == null || !button.gameObject.activeInHierarchy) return;
            button.gameObject.SetActive(false);
            Read(director);
            bool started = sequence.Start(director, states, Time.realtimeSinceStartup);
            log?.LogInfo("PACK_FLIP button started=" + started);
        }
        catch (Exception error) { log?.LogWarning("PACK_FLIP click failed: " + error.Message); }
    }

    private static UIBButton Create(UIBButton back)
    {
        if (back == null) throw new InvalidOperationException("pack screen Back button missing");
        UIBButton clone = null;
        try
        {
            bool phone = UniversalInputManager.UsePhoneUI;
            clone = phone ? NativeButtonKit.CloneTextPlank(null)
                : UnityEngine.Object.Instantiate(back, back.transform.parent);
            clone.name = PackFlipText.ButtonObject;
            clone.ClearEventListeners();
            ProfileFormKit.SetLayer(clone.gameObject, DoneLayer);
            if (phone)
            {
                clone.gameObject.SetActive(true);
                clone.BubbleUpEvent = "";
                Camera camera = NativeUiTree.CameraOf(clone.gameObject)
                    ?? throw new InvalidOperationException("Phone pack button camera unavailable");
                NativeButtonKit.FitPhonePlank(clone, camera, PackFlipText.ButtonLabel);
            }
            else NativeButtonKit.FitOrThrow(clone, PackFlipText.ButtonLabel);
            clone.gameObject.SetActive(false);
            clone.SetEnabled(true);
            clone.AddEventListener(UIEventType.RELEASE, _ => Click());
            log?.LogInfo("PACK_FLIP button created");
            return clone;
        }
        catch
        {
            if (clone != null) UnityEngine.Object.Destroy(clone.gameObject);
            throw;
        }
    }

    private static bool PlacePhone(PackOpening pack, out string reason)
    {
        UIBButton back = pack.m_BackButton;
        Camera camera = NativeUiTree.CameraOf(button.gameObject);
        reason = "Done-layer camera unavailable";
        if (camera == null) return false;
        // The native Done button sits in front of the reveal's input blocker on this plane.
        Transform anchor = pack.m_Bones?.m_DoneButton;
        if (anchor == null) anchor = back.transform;
        var pass = NativeUiTree.PhoneRenderPassOf(button.gameObject);
        float depth = NativeUiTree.ProjectPoint(anchor.position, camera, pass).z;
        if (!(depth > 0 && depth >= camera.nearClipPlane && depth <= camera.farClipPlane))
        {
            reason = $"anchor {anchor.name} depth {depth:F3} outside camera clip range {camera.nearClipPlane:F3}..{camera.farClipPlane:F3}";
            return false;
        }
        // ScreenBounds and the slot use Unity's bottom-left origin, including for cards drawn by the scene camera.
        var obstacles = cards.Select(card => ScreenBounds(card.gameObject, preferColliders: true)).ToList();
        Camera backCamera = NativeUiTree.CameraOf(back.gameObject);
        if (back.gameObject.activeInHierarchy && backCamera != null)
        {
            var backPass = NativeUiTree.PhoneRenderPassOf(back.gameObject);
            Rect backBounds = NativeButtonKit.PlankBounds(back, backCamera, backPass);
            if (backBounds.width <= 0 || backBounds.height <= 0)
                backBounds = DeckLayout.ScreenRect(back.gameObject, backCamera, backPass);
            if (backBounds.width > 0 && backBounds.height > 0)
                obstacles.Add(new[] { backBounds.xMin, backBounds.yMin, backBounds.xMax, backBounds.yMax });
        }
        DeckRect? slot = PackFlipBounds.PhoneSlot(obstacles, Screen.width, Screen.height);
        if (!slot.HasValue)
        {
            reason = $"no clear slot at {Screen.width}x{Screen.height}; obstacles=" + string.Join("|", obstacles.Select(BoundsText));
            return false;
        }
        DeckRect target = slot.Value;
        if (!NativeButtonKit.PlacePhonePlank(button, camera, anchor, target, PackFlipText.ButtonLabel))
        {
            reason = $"plank bounds unavailable or outside slot {target.X:F1},{target.Y:F1},{target.Width:F1},{target.Height:F1} at depth {depth:F3}";
            return false;
        }
        reason = null;
        return true;
    }

    // Keep the card fan and central Done clear. Use the native button camera, not the cards' scene camera (overlay-aware: under the Phone
    // layout the layer's first camera is not the one that renders the canvas).
    private static bool Place(PackOpening pack)
    {
        UIBButton back = pack.m_BackButton;
        if (back == null) throw new InvalidOperationException("Back button missing");
        Camera ui = NativeUiTree.CameraOf(button.gameObject);
        if (ui == null) return false;
        float depth = ui.WorldToScreenPoint(back.transform.position).z;
        if (depth <= 0) return false;
        Vector3 spot = new Vector3(Screen.width * 0.59f, Screen.height * 0.1f, depth);
        button.transform.localRotation = back.transform.localRotation;
        button.transform.localScale = back.transform.localScale * (HandheldUi.Enabled ? HandheldScale : 1f);
        button.transform.position = ui.ScreenToWorldPoint(spot);
        placedWidth = Screen.width; placedHeight = Screen.height;
        log?.LogInfo("PACK_FLIP button placed screen=" + Mathf.RoundToInt(spot.x) + "," + Mathf.RoundToInt(spot.y)
            + ";layer=" + button.gameObject.layer);
        return true;
    }

    // Recheck after activation and while visible: native card transforms and colliders can settle later than placement.
    private static void CheckClearance(PackOpening pack)
    {
        float[] own = ScreenBounds(button.gameObject);
        var obstacles = new List<float[]> { ScreenBounds(pack.m_BackButton.gameObject) };
        obstacles.AddRange(cards.Select(card => ScreenBounds(card.gameObject)));
        string warning = PackFlipBounds.Clear(own, obstacles, Screen.width, Screen.height) ? ""
            : "PACK_FLIP clearance warning: Flip All overlaps Back/cards, leaves screen, or bounds unavailable; screen="
                + Screen.width + "x" + Screen.height + ";flip=" + BoundsText(own)
                + ";back=" + BoundsText(obstacles[0]) + ";cards=" + string.Join("|", obstacles.Skip(1).Select(BoundsText));
        // One diagnostic per conflict, not one per animated frame.
        if (warning.Length != 0 && clearanceWarning.Length == 0) log?.LogWarning(warning);
        clearanceWarning = warning;
    }
    private static string BoundsText(float[] bounds) => bounds == null ? "unknown" : string.Join(",", bounds.Select(value => Mathf.RoundToInt(value).ToString()));
    private static float[] ScreenBounds(GameObject target, bool preferColliders = false)
    {
        var boxes = new List<KeyValuePair<GameObject, Bounds>>();
        bool hasEnabledCollider = false;
        foreach (var collider in target.GetComponentsInChildren<Collider>())
        {
            if (!collider.enabled) continue;
            hasEnabledCollider = true;
            Bounds bounds = collider.bounds;
            if (bounds.size.sqrMagnitude > 0)
                boxes.Add(new KeyValuePair<GameObject, Bounds>(collider.gameObject, bounds));
        }
        if (!preferColliders || !hasEnabledCollider)
        {
            foreach (var renderer in target.GetComponentsInChildren<Renderer>())
            {
                if (preferColliders && DeckLayout.IsEffect(renderer)) continue;
                if (renderer.enabled && renderer.bounds.size.sqrMagnitude > 0)
                    boxes.Add(new KeyValuePair<GameObject, Bounds>(renderer.gameObject, renderer.bounds));
            }
        }
        if (boxes.Count == 0) return null;
        var cameras = new Dictionary<int, Camera>();
        float left = float.MaxValue, bottom = float.MaxValue, right = float.MinValue, top = float.MinValue;
        foreach (var box in boxes)
        {
            Camera camera = NativeUiTree.ProjectionCamera(box.Key, cameras);
            if (camera == null) return null;
            var pass = NativeUiTree.PhoneRenderPassOf(box.Key);
            Bounds bounds = box.Value;
            for (int corner = 0; corner < 8; corner++)
            {
                var world = new Vector3((corner & 1) == 0 ? bounds.min.x : bounds.max.x,
                    (corner & 2) == 0 ? bounds.min.y : bounds.max.y, (corner & 4) == 0 ? bounds.min.z : bounds.max.z);
                Vector3 point = NativeUiTree.ProjectPoint(world, camera, pass);
                if (point.z <= 0) return null;
                left = Math.Min(left, point.x); bottom = Math.Min(bottom, point.y);
                right = Math.Max(right, point.x); top = Math.Max(top, point.y);
            }
        }
        return new[] { left, bottom, right, top };
    }

    private static void Log(string state)
    {
        if (state == logged) return;
        logged = state;
        if (state.Length != 0) log?.LogInfo("PACK_FLIP " + state);
    }

    private static void Retire()
    {
        try { if (button != null) UnityEngine.Object.Destroy(button.gameObject); } catch { }
        button = null; host = null; clearanceWarning = "";
    }
}
