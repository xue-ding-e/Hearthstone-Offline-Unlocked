using System;
using System.Text.RegularExpressions;

internal static class NativeReportText
{
    internal const string BugReportsUrl = NativeHelpText.DiscordUrl;
    internal static string MenuLabel => LocalUiText.Get("menu.report-issue", "Report Issue");
    internal static string Header => LocalUiText.Get("report.title", "REPORT AN ISSUE");
    // Short lines: the native label shrinks one long line to fit its width, which made it unreadable.
    internal static string Guidance => LocalUiText.Get("report.guidance", "Attach the zip to a post\nin #bug-reports on Discord.");
    // Plain ASCII: native Hearthstone fonts lack checkbox glyphs.
    // The preview step (I2d): what the zip holds, before anything is saved. Names are already redacted. Short enough for the native popup.
    internal static string PreviewLabel => LocalUiText.Get("report.preview", "PREVIEW REPORT");
    internal static string SaveLabel => LocalUiText.Get("report.save", "SAVE ZIP");
    internal const int PreviewRows = 6;
    internal static string Size(long bytes) => bytes < 1024 ? bytes + " B" : bytes < 1024 * 1024 ? (bytes + 512) / 1024 + " KB"
        : ((bytes * 10 + 524288) / 1048576 / 10.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " MB";
    internal static string Preview(System.Collections.Generic.IList<System.Collections.Generic.KeyValuePair<string, long>> files, bool includeSave, long replaced)
    {
        // Short lines: the dialog is native Game Menu size, so a file list would be unreadable.
        long total = 0; foreach (var file in files) total += file.Value;
        string save = includeSave ? LocalUiText.Get("report.included", "Your save is included.")
            : LocalUiText.Get("report.excluded", "Your save is not included.");
        return LocalUiText.Format("report.summary",
            "The zip holds {0} files, {1}.\n{2}\n{3} personal details replaced.\nNothing is uploaded.",
            files.Count, Size(total), save, replaced);
    }
    internal static string IncludeSaveLabel(bool on) => on
        ? LocalUiText.Get("report.include", "INCLUDE MY SAVE: ON")
        : LocalUiText.Get("report.exclude", "INCLUDE MY SAVE: OFF");
    internal static bool DiscordEnabled => !string.IsNullOrEmpty(BugReportsUrl);
    internal static string DiscordLabel => DiscordEnabled
        ? LocalUiText.Get("report.discord", "OPEN DISCORD")
        : LocalUiText.Get("report.soon", "#BUG-REPORTS (COMING SOON)");
    internal static string ReportId(DateTime utc, string matchId) => "SR-" + utc.ToUniversalTime().ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture) + "-"
        + (string.IsNullOrEmpty(matchId) ? "nomatch" : Regex.Replace(matchId, "[^A-Za-z0-9]", "").PadRight(6, '0').Substring(0, 6))
        + "-" + Guid.NewGuid().ToString("N").Substring(0, 4);
    internal static bool IsControl(string id) => id == "menu.report-issue"
        || id == "report.include-save" || id == "report.export" || id == "report.save"
        || id == "report.discord" || id == "report.copy-path" || id == "report.close";
    // Wine hides the Unix HOME: WINEHOMEDIR ("\??\Z:\home\deck") first, then HOME. Deployment keeps the release label beside compat/.
    internal static string DeckLabelPath(string wineHomeDir, string home)
    {
        string root = ReportRedaction.StripNtPrefix(wineHomeDir);
        if (string.IsNullOrEmpty(root)) root = home;
        if (string.IsNullOrEmpty(root)) return null;
        if (root.StartsWith("/", StringComparison.Ordinal)) root = "Z:" + root.Replace('/', '\\');
        return root.TrimEnd('\\', '/') + @"\Games\SoloStone\state\current";
    }
    // Test-control presses run their native release inside this scope: the export started there never opens Explorer.
    // Scoped to the release, never a sticky flag affecting a player's later click.
    private static bool testPress;
    internal static void TestRelease(Action release)
    {
        testPress = true; try { release(); } finally { testPress = false; }
    }
    internal static bool DryRun(int lane) => testPress || lane != 0;
    internal static string WrapPath(string path)
    {
        path = path ?? "";
        var lines = new System.Collections.Generic.List<string>();
        for (int start = 0; start < path.Length; start += 30) lines.Add(path.Substring(start, Math.Min(30, path.Length - start)));
        return string.Join("\n", lines);
    }
}
