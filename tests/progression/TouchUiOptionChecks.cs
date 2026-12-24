using BepInEx.Configuration;

internal static class TouchUiOptionChecks
{
    internal static void Run()
    {
        string root = Path.Combine(Path.GetTempPath(), "hs-touch-ui-option-" + Guid.NewGuid());
        Directory.CreateDirectory(root);
        try
        {
            string path = Path.Combine(root, "settings.cfg");
            var file = new ConfigFile(path, false);
            var option = new TouchUiSettings(file);
            if (option.Mode != TouchUiMode.Desktop) throw new Exception("UI Mode must default to Desktop");
            if (option.TouchControls) throw new Exception("Touch Controls must default to off");
            option.Set("phone");
            if (new TouchUiSettings(new ConfigFile(path, false)).Mode != TouchUiMode.Phone)
                throw new Exception("UI Mode Phone setting did not persist");
            option.Set(" TABLET ");
            if (new ConfigFile(path, false).Bind("Display", "UiMode", "", "").Value != "Tablet")
                throw new Exception("Expected normalized Tablet in [Display] UiMode");
            if (new TouchUiSettings(new ConfigFile(path, false)).Mode != TouchUiMode.Tablet)
                throw new Exception("UI Mode Tablet setting did not persist");
            option.Set("bogus");
            if (new TouchUiSettings(new ConfigFile(path, false)).Mode != TouchUiMode.Desktop)
                throw new Exception("Unknown UI Mode value did not normalize to Desktop");
            option.Set("Tablet");
            file.SaveOnConfigSet = false;
            foreach (bool enabled in new[] { true, false })
            {
                option.SetTouchControls(enabled, value => {
                    if (value != enabled || option.TouchControls != enabled)
                        throw new Exception("Native apply must see the selected Touch Controls setting");
                });
                var saved = new ConfigFile(path, false);
                if (saved.Bind("Display", "TouchControls", !enabled, "").Value != enabled
                    || option.TouchControls != enabled || file.SaveOnConfigSet)
                    throw new Exception("Touch Controls did not persist or changed the config policy");
                var reloaded = new TouchUiSettings(saved);
                if (reloaded.TouchControls != enabled || reloaded.Mode != TouchUiMode.Tablet)
                    throw new Exception("Reload did not preserve Touch Controls and the selected layout");
            }
            file.SaveOnConfigSet = true;
            try
            {
                option.SetTouchControls(true, _ => throw new InvalidOperationException("apply failed"));
                throw new Exception("Expected native apply failure");
            }
            catch (InvalidOperationException error) when (error.Message == "apply failed") { }
            if (option.TouchControls || new TouchUiSettings(new ConfigFile(path, false)).TouchControls || !file.SaveOnConfigSet)
                throw new Exception("Failed apply changed saved Touch Controls or config policy");
            // A directory at the config path forces Save to fail.
            File.Delete(path); Directory.CreateDirectory(path);
            try { option.Set(TouchUiMode.Phone); throw new Exception("Expected config write failure"); }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException) { }
            if (option.Mode != TouchUiMode.Tablet || !file.SaveOnConfigSet)
                throw new Exception("Failed save changed UI Mode setting or config policy");
            foreach (bool automatic in new[] { true, false })
            {
                file.SaveOnConfigSet = automatic;
                try { option.SetTouchControls(true, _ => { }); throw new Exception("Expected config write failure"); }
                catch (Exception error) when (error is IOException || error is UnauthorizedAccessException) { }
                if (option.TouchControls || file.SaveOnConfigSet != automatic)
                    throw new Exception("Failed save changed Touch Controls or config policy");
            }
            if (Math.Abs(TouchUiMode.ViewportClampDelta(0.20f, 0.45f, 0.02f)) > 1e-5f)
                throw new Exception("In-bounds tooltip should not shift");
            if (Math.Abs(TouchUiMode.ViewportClampDelta(-0.10f, 0.13f, 0.02f) - 0.12f) > 1e-5f)
                throw new Exception("Bottom-clipped tooltip should lift inside margin");
            if (Math.Abs(TouchUiMode.ViewportClampDelta(0.85f, 1.08f, 0.02f) - (-0.10f)) > 1e-5f)
                throw new Exception("Top-clipped tooltip should pull down inside margin");
            if (Math.Abs(TouchUiMode.ViewportClampDelta(-0.20f, 0.90f, 0.02f) - 0.15f) > 1e-5f)
                throw new Exception("Oversized tooltip should center in viewport");
            Console.WriteLine("PASS UI Mode and Touch Controls defaults, persistence, failed save rollback");
        }
        finally { Directory.Delete(root, true); }
    }
}
