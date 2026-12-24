using System;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

// Frame rate persistence (owner 2026-10-28). Native GraphicsManager.UpdateFramerateSettings runs at every start: when
// ITouchScreenService.GetBatteryMode() is BatteryPower and the saved GFX_TARGET_FRAME_RATE is above 30 it clamps the rate
// to 30 AND writes the 30 back to the options file. Two hosts hit that with no business being throttled:
// - UnityTouchScreenService derives the mode from SystemInfo.batteryStatus, which Proton reports as Discharging on a
//   Steam Deck running on battery. So the Deck "forgot" High at every boot. A handheld has no business throttling
//   itself on battery and overwriting the player's choice: report AC power (Deck host only).
// - A Windows/Mac host in Phone/Tablet UI mode: NativeTouchUiOption sets PlatformSettings.s_screen, and the phone/tablet
//   graphics path clamps the same way whatever the power source. There the battery report stays native (a laptop in
//   Desktop mode keeps the native throttle untouched); only the saved rate is protected.
// The first-run default (GFX_TARGET_FRAME_RATE absent -> 60) is untouched.
internal static class NativePowerSource
{
    private static ManualLogSource log;
    private static bool logged;

    // Deck host: the AC spoof plus the rate restore. Any host running a Phone/Tablet layout: the rate restore only.
    internal static void Initialize(Harmony harmony, ManualLogSource logger, bool deckHost, bool touchUiActive)
    {
        log = logger;
        if (!HandheldPolicy.ProtectFrameRate(deckHost, touchUiActive)) return;
#if !SOLOSTONE_MACOS
        if (deckHost)
        {
            var method = AccessTools.Method(typeof(UnityTouchScreenService), "GetBatteryMode")
                ?? throw new MissingMethodException("UnityTouchScreenService", "GetBatteryMode");
            harmony.Patch(method, postfix: new HarmonyMethod(typeof(NativePowerSource), nameof(AlwaysMains)));
        }
#endif
        // Belt and braces: whatever lowers the saved rate inside UpdateFramerateSettings, the player's higher choice is put back.
        harmony.Patch(AccessTools.Method(typeof(GraphicsManager), "UpdateFramerateSettings")
            ?? throw new MissingMethodException("GraphicsManager", "UpdateFramerateSettings"),
            prefix: new HarmonyMethod(typeof(NativePowerSource), nameof(RememberRate)),
            postfix: new HarmonyMethod(typeof(NativePowerSource), nameof(KeepRate)));
    }

    private static int savedRate;

    private static void RememberRate()
    {
        try { savedRate = Options.Get().HasOption(Option.GFX_TARGET_FRAME_RATE) ? Options.Get().GetInt(Option.GFX_TARGET_FRAME_RATE) : 0; }
        catch { savedRate = 0; }
    }

    private static void KeepRate()
    {
        try
        {
            int now = Options.Get().GetInt(Option.GFX_TARGET_FRAME_RATE), restore = HandheldPolicy.RateToRestore(savedRate, now);
            if (restore == 0) return;
            log?.LogWarning("FRAME_RATE native start-up lowered the saved " + restore + " to " + now + "; restoring it");
            Options.Get().SetInt(Option.GFX_TARGET_FRAME_RATE, restore);
            Application.targetFrameRate = restore;
        }
        catch (Exception error) { log?.LogWarning("FRAME_RATE restore: " + error.Message); }
    }

#if !SOLOSTONE_MACOS
    private static void AlwaysMains(ref PowerSource __result)
    {
        if (__result != PowerSource.BatteryPower) return;
        __result = PowerSource.ACPower;
        if (logged) return;
        logged = true;
        log?.LogInfo("FRAME_RATE battery power reported as AC: the saved frame rate is no longer clamped to 30");
    }
#endif
}
