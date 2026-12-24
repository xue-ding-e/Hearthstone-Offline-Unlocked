using System;
using System.IO;
using System.Linq;

// #197/#review: the launcher's launch marker (plugin-loaded.txt, written by ProfileStartupStatus.WriteLaunchMarker).
// The side file is unique per write and created exclusively, so a stale or planted "<name>.tmp" — including a
// symlink — is never truncated or followed, and the marker itself appears whole or not at all.
internal static class LaunchMarkerTests
{
    internal static void Run()
    {
        string folder = Path.Combine(Path.GetTempPath(), "solostone-launch-marker-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            string path = Path.Combine(folder, "plugin-loaded.txt");
            // A clean write: the marker lands with its whole text and no temp is left behind.
            ProfileStartupStatus.WriteLaunchMarker(path, "run-1\nPLAYER\\user\n2026-12-04T00:00:00Z");
            Check(File.ReadAllText(path) == "run-1\nPLAYER\\user\n2026-12-04T00:00:00Z", "the marker lands with its whole text");
            Check(Directory.GetFiles(folder).Length == 1, "a clean write leaves no side file behind");
            // A second write replaces the marker whole, again leaving no side file.
            ProfileStartupStatus.WriteLaunchMarker(path, "run-2\nPLAYER\\user\n2026-12-04T00:01:00Z");
            Check(File.ReadAllText(path).StartsWith("run-2\n", StringComparison.Ordinal), "an existing marker is replaced whole");
            Check(Directory.GetFiles(folder).Length == 1, "a replacement leaves no side file behind");
            // A stale plain temp file from an older write is not the one used, and is not touched.
            string stale = path + ".tmp";
            File.WriteAllText(stale, "stale bytes");
            ProfileStartupStatus.WriteLaunchMarker(path, "run-3\nPLAYER\\user\n2026-12-04T00:02:00Z");
            Check(File.ReadAllText(path).StartsWith("run-3\n", StringComparison.Ordinal) && File.ReadAllText(stale) == "stale bytes",
                "a pre-existing temp file is neither truncated nor used");
            Check(Directory.GetFiles(folder).Length == 2, "only the marker and the stale temp exist after the write");
            // A temp name planted as a symlink to a victim file is never written through. Creating a file symlink
            // needs elevation or Developer Mode on Windows (GitHub Actions runners have neither), so only that
            // sub-check is skipped, with a note; the marker replacement and cleanup checks still run everywhere.
            string victim = Path.Combine(folder, "victim.txt");
            File.WriteAllText(victim, "precious");
            File.Delete(stale);
            bool linked = true;
            try { File.CreateSymbolicLink(stale, victim); }
            catch (UnauthorizedAccessException) { linked = false; Console.WriteLine("NOTE launch marker: this account cannot create file symlinks; skipping the symlinked-temp sub-check"); }
            catch (IOException) { linked = false; Console.WriteLine("NOTE launch marker: this account cannot create file symlinks; skipping the symlinked-temp sub-check"); }
            ProfileStartupStatus.WriteLaunchMarker(path, "run-4\nPLAYER\\user\n2026-12-04T00:03:00Z");
            Check(File.ReadAllText(path).StartsWith("run-4\n", StringComparison.Ordinal),
                linked ? "the write succeeds beside a planted symlink" : "the write succeeds beside a leftover temp name");
            if (linked)
                Check(File.ReadAllText(victim) == "precious", "a symlinked temp name is never written through");
            // A failed write cleans up its own unique side file.
            string blocked = Path.Combine(folder, "blocked.txt");
            var standingIn = Directory.CreateDirectory(blocked); // a directory where the marker should land
            try { ProfileStartupStatus.WriteLaunchMarker(blocked, "never lands"); Check(false, "writing onto a directory fails"); }
            catch (IOException) { Check(true, "a failed write raises"); }
            catch (UnauthorizedAccessException) { Check(true, "a failed write raises"); }
            Check(Directory.Exists(standingIn.FullName), "the directory standing in for the marker is untouched");
            Check(Directory.GetFiles(folder, "blocked.txt.*.tmp").Length == 0, "a failed write cleans up its own unique side file");
        }
        finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
    }
    static void Check(bool value, string message) { if (!value) throw new Exception("launch marker: " + message); }
}
