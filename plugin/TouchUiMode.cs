using System;

// The client caches its screen layout during startup, so a saved layout applies on the next launch.
internal static class TouchUiMode
{
    internal const string Desktop = "Desktop";
    internal const string Tablet = "Tablet";
    internal const string Phone = "Phone";

    internal static readonly string[] Modes = { Desktop, Tablet, Phone };

    internal const string Section = "Display";
    internal const string ConfigKey = "UiMode";
    internal const string Id = "options.ui-mode";
    internal const string ObjectName = "SoloStoneUiModeOption";

    internal const string TouchConfigKey = "TouchControls";
    internal const string TouchId = "options.touch-controls";
    internal const string TouchObjectName = "SoloStoneTouchControlsCheckbox";
    internal const string TouchLabel = "Touch Controls";

    internal static string Parse(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return Desktop;
        string trimmed = value.Trim();
        foreach (string mode in Modes)
            if (string.Equals(trimmed, mode, StringComparison.OrdinalIgnoreCase)) return mode;
        return Desktop;
    }

    internal static string Next(string current)
    {
        string normalized = Parse(current);
        int index = Array.IndexOf(Modes, normalized);
        return Modes[(index + 1) % Modes.Length];
    }

    internal static bool IsActive(string mode) => Parse(mode) != Desktop;
    internal static bool UsesTabletScreen(string mode) => Parse(mode) == Tablet;
    internal static bool UsesPhoneScreen(string mode) => Parse(mode) == Phone;

    internal static string Label(string running, string saved)
    {
        string current = Parse(running), next = Parse(saved);
        return "UI Mode: " + next + (next == current ? "" : " (restart)");
    }

    internal static float ViewportClampDelta(float min, float max, float margin)
    {
        if (max < min) return 0f;
        float low = margin, high = 1f - margin;
        if (max - min >= high - low) return 0.5f - (min + max) * 0.5f;
        if (min < low) return low - min;
        if (max > high) return high - max;
        return 0f;
    }
}
