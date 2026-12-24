using System;
using UnityEngine;

// The selected deck's SlidingTray owns both the foreground render pass and the click layer.
internal static class NativePhonePicker
{
    private static readonly System.Reflection.FieldInfo PlayField =
        (System.Reflection.FieldInfo)NativeShop.UiBinding("AbsDeckPickerTrayDisplay", "m_playButton");
    private static GameObject cachedDetails;
    private static Component cachedPlay, cachedName;
    private static Transform cachedDepthAnchor;
    private static int cachedWidth, cachedHeight;
    private static float cachedTitleCenterX, cachedTitleY;
    private static DeckRect cachedRecord, cachedRematch, cachedGuide;
    internal static bool UsedCachedSlots { get; private set; }

    internal static bool IsSliding(DeckPickerTrayDisplay tray)
    {
        GameObject details = tray?.m_hierarchyDetails;
        var slider = details != null ? details.GetComponentInParent<SlidingTray>() : null;
        return slider != null && slider.TraySliderIsAnimating();
    }

    private static bool CacheMatches(DeckPickerTrayDisplay tray, Component play, Component name) =>
        tray != null && tray.m_hierarchyDetails != null
        && ReferenceEquals(cachedDetails, tray.m_hierarchyDetails)
        && ReferenceEquals(cachedPlay, play) && ReferenceEquals(cachedName, name)
        && cachedWidth == Screen.width && cachedHeight == Screen.height;

    private static void ClearCache()
    {
        cachedDetails = null;
        cachedPlay = cachedName = null;
        cachedWidth = cachedHeight = 0;
    }

    internal static Component ReadyName(DeckPickerTrayDisplay tray)
    {
        GameObject details = tray.m_hierarchyDetails;
        if (details == null || !details.activeInHierarchy) return null;
        var slider = details.GetComponentInParent<SlidingTray>();
        Component name = NativeDeckRecord.NameOf(tray);
        return slider != null && (slider.IsShown() || slider.TraySliderIsAnimating()) &&
            name != null && name.gameObject.activeInHierarchy && name.transform.IsChildOf(details.transform) ? name : null;
    }

    internal static UIBButton CloneButton(Transform details, Component name, string label)
    {
        UIBButton clone = NativeButtonKit.CloneTextPlank(details);
        try
        {
            clone.transform.position = name.transform.position;
            clone.gameObject.SetActive(true);
            clone.Flip(true, true);
            NativeUiTree.MountInRenderPass(clone.gameObject, name);
            Camera camera = NativeUiTree.CameraOf(clone.gameObject)
                ?? throw new InvalidOperationException("Phone picker button camera unavailable");
            NativeButtonKit.FitPhonePlank(clone, camera, label);
            return clone;
        }
        catch
        {
            UnityEngine.Object.Destroy(clone.gameObject);
            throw;
        }
    }

    internal static bool Slots(DeckPickerTrayDisplay tray, Component name,
        out DeckRect record, out DeckRect rematch, out DeckRect guide)
        => Slots(tray, PlayField?.GetValue(tray) as Component, name, IsSliding(tray), out record, out rematch, out guide);

    private static bool Slots(DeckPickerTrayDisplay tray, Component play, Component name, bool sliding,
        out DeckRect record, out DeckRect rematch, out DeckRect guide)
    {
        record = rematch = guide = default;
        UsedCachedSlots = false;
        DeckRect? title = NativeDeckRecord.TextRect(name);
        if (!title.HasValue) return false;
        float titleCenterX = title.Value.X + title.Value.Width / 2f, titleY = title.Value.Y;
        bool hasCache = CacheMatches(tray, play, name);
        bool titleStationary = hasCache
            && Math.Abs(titleCenterX - cachedTitleCenterX) < 1f && Math.Abs(titleY - cachedTitleY) < 1f;

        // While the SlidingTray slides rigidly, shift the settled slots with the deck title.
        if (sliding && hasCache)
        {
            float dx = titleCenterX - cachedTitleCenterX, dy = titleY - cachedTitleY;
            record = Shift(cachedRecord, dx, dy);
            rematch = Shift(cachedRematch, dx, dy);
            guide = Shift(cachedGuide, dx, dy);
            UsedCachedSlots = true;
            return true;
        }

        // At rest, always check live layout first so mode switches (e.g. Ranked/Casual moving title) re-verify Play clearance.
        bool liveOk = false;
        if (play != null && play.gameObject.activeInHierarchy)
        {
            Camera camera = NativeUiTree.CameraOf(play.gameObject);
            liveOk = camera != null && PhonePickerLayout.Slots(title.Value, Deck(NativeRematchUI.ScreenRect(camera, play.gameObject)),
                Screen.width, Screen.height, out record, out rematch, out guide, allowOffscreen: sliding);
        }

        if (liveOk)
        {
            // If title did not move at all while Play jittered during a press, keep the settled slots and depth anchor steady.
            if (!sliding && titleStationary)
            {
                record = cachedRecord;
                rematch = cachedRematch;
                guide = cachedGuide;
                UsedCachedSlots = true;
                return true;
            }
            if (!sliding && tray?.m_hierarchyDetails != null)
            {
                cachedDetails = tray.m_hierarchyDetails;
                cachedPlay = play;
                cachedName = name;
                cachedWidth = Screen.width;
                cachedHeight = Screen.height;
                cachedTitleCenterX = titleCenterX;
                cachedTitleY = titleY;
                cachedRecord = record;
                cachedRematch = rematch;
                cachedGuide = guide;
                if (cachedDepthAnchor == null || cachedDepthAnchor.parent != tray.m_hierarchyDetails.transform)
                {
                    var anchor = new GameObject("SoloStonePhoneDepthAnchor");
                    anchor.transform.SetParent(tray.m_hierarchyDetails.transform, false);
                    cachedDepthAnchor = anchor.transform;
                }
                cachedDepthAnchor.position = play.transform.position;
            }
            return true;
        }

        // Live layout failed while Play was held down (title stationary): keep the settled slots steady.
        // If title moved (e.g. mode switch), invalidate cache so we never place buttons over Play.
        if (!sliding && titleStationary)
        {
            record = cachedRecord;
            rematch = cachedRematch;
            guide = cachedGuide;
            UsedCachedSlots = true;
            return true;
        }
        if (!sliding && hasCache) ClearCache();
        return false;
    }

    private static DeckRect Shift(DeckRect rect, float dx, float dy) =>
        new DeckRect(rect.X + dx, rect.Y + dy, rect.Width, rect.Height);

    internal static bool PlaceButton(DeckPickerTrayDisplay tray, Component name, UIBButton button, string label, bool isRematch)
    {
        var play = PlayField?.GetValue(tray) as Component;
        bool sliding = IsSliding(tray);
        if (!Slots(tray, play, name, sliding, out _, out DeckRect rematch, out DeckRect guide)) return false;
        bool paired = isRematch ? NativeDeckPickerGuide.ShowsOnPhone(tray) : NativeRematchUI.ShowsOnPhone(tray);
        DeckRect slot = paired ? (isRematch ? rematch : guide) : PhonePickerLayout.Centered(rematch, guide);
        Camera camera = NativeUiTree.CameraOf(button.gameObject);
        // Use the resting Play depth plane (anchored to the sliding tray so Play's press-down Z dip never clips the frame).
        Transform depthAnchor = CacheMatches(tray, play, name) && cachedDepthAnchor != null
            ? cachedDepthAnchor : (play != null ? play.transform : name.transform);
        return camera != null && (sliding || (Clears(tray.m_backButton, slot) && Clears(tray.m_collectionButton, slot)))
            && NativeButtonKit.PlacePhonePlank(button, camera, depthAnchor, slot, label);
    }

    private static bool Clears(UIBButton native, DeckRect slot)
    {
        if (native == null || !native.gameObject.activeInHierarchy) return true;
        Camera camera = NativeUiTree.CameraOf(native.gameObject);
        return camera != null && !OptionsPaceLayout.Overlap(slot, Deck(NativeButtonKit.PlankBounds(native, camera,
            NativeUiTree.PhoneRenderPassOf(native.gameObject))));
    }

    private static DeckRect Deck(Rect rect) => new DeckRect(rect.x, rect.y, rect.width, rect.height);
}
