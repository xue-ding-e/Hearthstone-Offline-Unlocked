using System;
using System.Linq;

static partial class Program
{
    static void TouchUiTests()
    {
        Check(TouchUiMode.Modes.SequenceEqual(new[] { "Desktop", "Tablet", "Phone" }), "UI Mode lists all three layouts in order");
        foreach (string value in new[] { null, "", "  ", "unknown", " OFF ", "pc", "Touch", " desktop " })
            Check(TouchUiMode.Parse(value) == "Desktop", $"UI Mode parses '{value}' as Desktop");
        Check(TouchUiMode.Parse(" TABLET ") == "Tablet" && TouchUiMode.Parse("PhOnE") == "Phone",
            "UI Mode normalizes mobile layout names");

        Check(TouchUiMode.Next("Desktop") == "Tablet" && TouchUiMode.Next("Tablet") == "Phone"
            && TouchUiMode.Next("Phone") == "Desktop", "UI Mode cycles through layouts and wraps");
        Check(TouchUiMode.Next("bogus") == "Tablet", "unknown current layout cycles from Desktop");

        foreach (string mode in TouchUiMode.Modes)
        {
            Check(TouchUiMode.IsActive(mode) == (mode != "Desktop"), $"{mode} screen override");
            Check(TouchUiMode.UsesTabletScreen(mode) == (mode == "Tablet"), $"{mode} tablet screen flag");
            Check(TouchUiMode.UsesPhoneScreen(mode) == (mode == "Phone"), $"{mode} phone screen flag");
        }

        Check(TouchUiMode.Label("Touch", "Desktop") == "UI Mode: Desktop", "equivalent layouts omit restart tag");
        Check(TouchUiMode.Label("Desktop", "Phone") == "UI Mode: Phone (restart)", "pending layout change shows restart tag");
        Check(TouchUiMode.Label("phone", "PHONE") == "UI Mode: Phone", "label compares normalized layouts");
        Check(TouchUiMode.Id == "options.ui-mode" && TouchUiMode.ObjectName == "SoloStoneUiModeOption", "UI Mode option identifiers");

        Check(TouchUiMode.TouchId == "options.touch-controls" && TouchUiMode.TouchObjectName == "SoloStoneTouchControlsCheckbox",
            "Touch Controls option identifiers");
        Check(TouchUiMode.TouchLabel == "Touch Controls" && TouchUiMode.TouchConfigKey == "TouchControls",
            "Touch Controls label and config key");

        FpsRect desktopBrand = FpsCounterLayout.PlaceBrand(1280, 800, 180, 20, phoneUi: false);
        FpsRect phoneBrand = FpsCounterLayout.PlaceBrand(1280, 800, 180, 20, phoneUi: true);
        FpsRect phoneFps = FpsCounterLayout.PlaceFps(1280, 800, phoneBrand, 70, 22, phoneUi: true);
        float margin = 800 * FpsCounterLayout.MarginShare;
        Check(FpsCounterLayout.OnScreen(desktopBrand, 1280, 800) && FpsCounterLayout.OnScreen(phoneBrand, 1280, 800)
            && FpsCounterLayout.OnScreen(phoneFps, 1280, 800),
            "brand and FPS labels stay on screen in both desktop and Phone UI");
        Check(Math.Abs(phoneBrand.X - margin) < .01f && Math.Abs(phoneBrand.Y - desktopBrand.Y) < .01f
            && phoneBrand.X < desktopBrand.X,
            "Phone UI moves the brand label to the top-left corner");
        Check(Math.Abs(phoneFps.X - phoneBrand.X) < .01f && FpsCounterLayout.DirectlyBelow(phoneBrand, phoneFps, 800, leftAligned: true)
            && !FpsCounterLayout.DirectlyBelow(phoneBrand, phoneFps, 800),
            "FPS label stacks directly beneath the top-left Phone UI brand label and aligns on the left edge");
    }
}
