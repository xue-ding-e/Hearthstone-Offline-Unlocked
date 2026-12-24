using System;
using BepInEx.Configuration;

internal sealed class TouchUiSettings
{
    private readonly ConfigFile file;
    private readonly ConfigEntry<string> mode;
    private readonly ConfigEntry<bool> touchControls;
    internal bool TouchControls => touchControls.Value;
    internal string Mode => TouchUiMode.Parse(mode.Value);

    internal TouchUiSettings(ConfigFile file)
    {
        this.file = file;
        mode = file.Bind(TouchUiMode.Section, TouchUiMode.ConfigKey, TouchUiMode.Desktop,
            "Choose Desktop, Tablet, or Phone layout for the next start.");
        touchControls = file.Bind(TouchUiMode.Section, TouchUiMode.TouchConfigKey, false,
            "Use touch controls instead of mouse controls. Applies immediately.");
    }

    internal void Set(string value) => Save(mode, TouchUiMode.Parse(value));
    internal void SetTouchControls(bool value, Action<bool> apply) => Save(touchControls, value, apply);

    private void Save<T>(ConfigEntry<T> entry, T value, Action<T> apply = null)
    {
        T previous = entry.Value;
        bool automatic = file.SaveOnConfigSet;
        try
        {
            file.SaveOnConfigSet = false;
            try
            {
                // The native touch-mode postfix reads this setting during apply. Persist it only after apply succeeds.
                entry.Value = value;
                apply?.Invoke(value);
                file.Save();
            }
            catch { entry.Value = previous; throw; }
        }
        finally { file.SaveOnConfigSet = automatic; }
    }
}
