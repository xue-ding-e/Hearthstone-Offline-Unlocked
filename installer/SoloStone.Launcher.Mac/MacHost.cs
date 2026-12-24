using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

namespace SoloStone
{
    public static class MacHost
    {
        public const string OfflineProfileContent =
            "(version 1)\n(allow default)\n(deny network-outbound (remote ip))\n(deny network-inbound (local ip))\n";

        public static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        // Matches Environment.SpecialFolder.LocalApplicationData on macOS Mono (~/.local/share or ~/Library/Application Support).
        public static string LocalData => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        public static string DefaultRoot => Path.Combine(Home, "Library", "Application Support", "SoloStone");

        public static string DefaultClientTarget(string root) => Path.Combine(root, "client");

        public static string SaveRoot => PublicNames.SaveRoot(LocalData);

        public static string BundlePayloadDir
        {
            get
            {
                string baseDir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
                // Inside SoloStone.app/Contents/MacOS -> look for ../Resources/payload first, else ./payload.
                string resourcesPayload = Path.GetFullPath(Path.Combine(baseDir, "..", "Resources", "payload"));
                if (Directory.Exists(resourcesPayload)) return resourcesPayload;
                string localPayload = Path.Combine(baseDir, "payload");
                if (Directory.Exists(localPayload)) return localPayload;
                return baseDir;
            }
        }

        public static string NormalizeClientFolder(string selected)
        {
            if (string.IsNullOrWhiteSpace(selected)) return "";
            string trimmed = selected.Trim().TrimEnd(Path.DirectorySeparatorChar);
            // If the user picked Hearthstone.app directly in the macOS folder picker, use its parent folder.
            if (string.Equals(Path.GetFileName(trimmed), "Hearthstone.app", StringComparison.OrdinalIgnoreCase))
            {
                string parent = Path.GetDirectoryName(trimmed);
                if (!string.IsNullOrEmpty(parent)) return parent;
            }
            return trimmed;
        }

        public static string[] FindClients()
        {
            var candidates = new List<string>
            {
                "/Applications/Hearthstone",
                Path.Combine(Home, "Applications", "Hearthstone"),
                Path.Combine(Home, "HearthstoneClients", "macos", "37.2.0.258741"),
            };

            string clientsDir = Path.Combine(Home, "HearthstoneClients", "macos");
            if (Directory.Exists(clientsDir))
            {
                try
                {
                    foreach (string dir in Directory.GetDirectories(clientsDir).OrderByDescending(d => d, StringComparer.OrdinalIgnoreCase))
                        candidates.Add(dir);
                }
                catch { }
            }

            var found = new List<string>();
            foreach (string candidate in candidates)
            {
                try
                {
                    if (!Directory.Exists(candidate)) continue;
                    string canonical = Safety.Canonical(candidate);
                    Safety.NoLinks(canonical);
                    string exe = Path.Combine(canonical, "Hearthstone.app", "Contents", "MacOS", "Hearthstone");
                    if (File.Exists(exe) && !found.Any(p => Safety.Same(p, canonical)))
                        found.Add(canonical);
                }
                catch { }
            }
            return found.ToArray();
        }

        public static string[] IdleFailures() => IdleFailures(IsProcessRunning);

        internal static string[] IdleFailures(Func<string, bool> running)
        {
            var failures = new List<string>();
            if (running("Battle.net"))
                failures.Add(ClientPolicy.BattleRunning);
            if (running("Hearthstone"))
                failures.Add(ClientPolicy.GameRunning);
            return failures.ToArray();
        }

        public const int MinMacDataBundles = 4500;

        // The count SourceCompletenessProblem asks for. A release never changes it; the unit tests lower it and build
        // small but complete clients, so the real check runs against them.
        internal static int RequiredMacDataBundles = MinMacDataBundles;

        static readonly string[] RequiredMacClientFiles =
        {
            "Data/OSX/dbf.unity3d",
            "Data/OSX/asset_manifest.unity3d",
        };

        static readonly string[] RequiredLocaleStringFiles =
        {
            "GLOBAL.txt",
            "GLUE.txt",
            "GAMEPLAY.txt",
        };

        // Catches in-progress or interrupted client downloads (e.g. HS-CDN-Recover or Battle.net) where
        // the 4 pinned binaries inside Hearthstone.app already exist but Data/OSX asset bundles are missing.
        public static string SourceCompletenessProblem(string source)
        {
            if (File.Exists(Path.Combine(source, ".solostone-download.in-progress")))
                return "This Hearthstone download is not finished yet. Wait for the downloader to finish verifying all files, then click Check again.";

            foreach (string rel in RequiredMacClientFiles)
            {
                string full = Safety.Child(source, rel);
                if (!File.Exists(full))
                    return "This Hearthstone folder is incomplete (missing " + rel + "). Wait for the download to finish or repair the client, then click Check again.";
            }

            string stringsDir = Path.Combine(source, "Strings");
            bool hasCompleteLocale = Directory.Exists(stringsDir)
                && Directory.EnumerateDirectories(stringsDir).Any(localeDir =>
                    RequiredLocaleStringFiles.All(file => File.Exists(Path.Combine(localeDir, file))));
            if (!hasCompleteLocale)
                return "This Hearthstone folder is incomplete (missing Strings language files). Wait for the download to finish or repair the client, then click Check again.";

            string dataOsx = Path.Combine(source, "Data", "OSX");
            if (!Directory.Exists(dataOsx))
                return "This Hearthstone folder is incomplete (missing Data/OSX). Wait for the download to finish or repair the client, then click Check again.";

            int bundleCount = 0;
            foreach (string file in Directory.EnumerateFiles(dataOsx))
            {
                if (file.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)
                    || file.EndsWith(".part", StringComparison.OrdinalIgnoreCase))
                    return "This Hearthstone folder is still being downloaded or updated. Wait for the download to finish, then click Check again.";
                if (file.EndsWith(".unity3d", StringComparison.OrdinalIgnoreCase))
                    bundleCount++;
            }

            if (bundleCount < RequiredMacDataBundles)
                return "This Hearthstone folder looks incomplete (found " + bundleCount.ToString("N0")
                    + " asset bundles in Data/OSX; expected at least " + RequiredMacDataBundles.ToString("N0")
                    + "). Wait for the download to finish or repair the client, then click Check again.";

            return null;
        }

        static bool IsProcessRunning(string name)
        {
            if (!OperatingSystem.IsMacOS()) return false;
            var result = RunTool("/usr/bin/pgrep", new[] { "-x", name });
            return result.ExitCode switch
            {
                0 => true,
                1 => false,
                _ => throw new InvalidOperationException("Could not check running applications: " + result.StdErr.Trim())
            };
        }

        public static void CloneOrCopyDirectory(string source, string destination, Action<long, long> progress = null)
        {
            if (File.Exists(Path.Combine(source, InstallRecord.Marker)))
                throw new InvalidOperationException("The source is already a SoloStone copy.");
            Safety.NoLinks(destination);
            // Try instant APFS copy-on-write clone first (cp -c -R).
            string parent = Path.GetDirectoryName(destination);
            if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
            if (!Directory.Exists(destination) || !File.Exists(Path.Combine(destination, InstallRecord.Marker)))
                throw new InvalidOperationException("Copy destination must be an owned staging folder.");

            var cp = RunTool("/bin/cp", new[] { "-c", "-R", source + Path.DirectorySeparatorChar + ".", destination });
            if (cp.ExitCode == 0 && Directory.Exists(destination))
            {
                progress?.Invoke(1, 1);
                return;
            }

            // Fallback for non-APFS or cross-volume copies: regular file-by-file copy with byte progress.
            // Keep the ownership marker and overwrite any partially cloned files.
            var files = Safety.Tree(source).ToArray();
            long total = files.Sum(f => new FileInfo(f).Length);
            long done = 0;
            foreach (string srcFile in files)
            {
                string rel = srcFile.Substring(source.Length).TrimStart(Path.DirectorySeparatorChar);
                string dstFile = Path.Combine(destination, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dstFile));
                File.Copy(srcFile, dstFile, true);
                if (IsExecutable(srcFile)) SetExecutable(dstFile);
                done += new FileInfo(srcFile).Length;
                progress?.Invoke(done, total);
            }
        }

        static bool IsExecutable(string path)
        {
            if (path.Contains("/Contents/MacOS/")) return true;
            return false;
        }

        public static void SetExecutable(string path)
        {
            RunTool("/bin/chmod", new[] { "+x", path });
        }

        public static void AdHocSignApp(string appBundlePath)
        {
            // Clear quarantine attributes if present (best effort).
            RunTool("/usr/bin/xattr", new[] { "-cr", appBundlePath });
            // Re-sign the outer Hearthstone.app bundle ad-hoc (no Hardened Runtime) after patching
            // Info.plist / globalgamemanagers / app.info. Avoid --deep so nested frameworks keep their hashes.
            var sign = RunTool("/usr/bin/codesign", new[] { "--force", "--sign", "-", appBundlePath });
            if (sign.ExitCode != 0)
                throw new InvalidOperationException("Could not sign the copied Hearthstone.app: " + sign.StdErr.Trim());
        }

        public static string WriteOfflineProfile(string root)
        {
            Directory.CreateDirectory(root);
            string path = Path.Combine(root, "offline.sb");
            Safety.NoLinks(path);
            File.WriteAllText(path, OfflineProfileContent, new UTF8Encoding(false));
            return path;
        }

        public static void VerifySandboxBlocksNetwork(string profilePath)
        {
            const string sandbox = "/usr/bin/sandbox-exec";
            var control = RunTool(sandbox, new[] { "-f", profilePath, "/usr/bin/true" });
            if (control.ExitCode != 0)
                throw new InvalidOperationException("Could not run the macOS sandbox profile: " + control.StdErr.Trim());

            // A closed port or an offline Mac is not evidence of a sandbox denial.
            var probe = RunTool(sandbox, new[] { "-f", profilePath, "/usr/bin/nc", "-n", "-v", "-G", "1", "-z", "127.0.0.1", "1" });
            if (!NetworkDenied(probe.ExitCode, probe.StdErr))
                throw new InvalidOperationException("Could not verify macOS sandbox network isolation: " + probe.StdErr.Trim());
        }

        internal static bool NetworkDenied(int exitCode, string error) =>
            exitCode == 1 && error.Split('\n').Any(line =>
                line.StartsWith("nc: connect", StringComparison.Ordinal)
                && (line.TrimEnd().EndsWith(": Operation not permitted", StringComparison.Ordinal)
                    || line.TrimEnd().EndsWith(": Permission denied", StringComparison.Ordinal)));

        public static void RemoveSoloStoneTraces()
        {
            string prefs = Path.Combine(Home, "Library", "Preferences", "unity." + ClientIdentity.NewName + "." + ClientIdentity.Product + ".plist");
            try { if (File.Exists(prefs)) File.Delete(prefs); } catch { }

            foreach (string dir in new[]
            {
                Path.Combine(Home, "Library", "Application Support", ClientIdentity.NewName, ClientIdentity.Product),
                Path.Combine(Home, "Library", "Logs", ClientIdentity.NewName, ClientIdentity.Product)
            })
            {
                try
                {
                    if (Directory.Exists(dir)) FsOps.DeleteTree(dir);
                    string parent = Path.GetDirectoryName(dir);
                    if (Directory.Exists(parent) && Directory.GetFileSystemEntries(parent).Length == 0)
                        Directory.Delete(parent);
                }
                catch { }
            }
        }

        public static void RevealInFinder(string path)
        {
            try
            {
                if (Directory.Exists(path))
                    Process.Start(new ProcessStartInfo("/usr/bin/open", QuoteArg(path)) { UseShellExecute = false })?.Dispose();
                else if (File.Exists(path))
                    Process.Start(new ProcessStartInfo("/usr/bin/open", "-R " + QuoteArg(path)) { UseShellExecute = false })?.Dispose();
            }
            catch { }
        }

        public static void OpenUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return;
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps) return;
            try
            {
                var psi = new ProcessStartInfo("/usr/bin/open") { UseShellExecute = false };
                psi.ArgumentList.Add(uri.AbsoluteUri);
                Process.Start(psi)?.Dispose();
            }
            catch { }
        }

        public static (int ExitCode, string StdOut, string StdErr) RunTool(string fileName, string[] args)
        {
            var psi = new ProcessStartInfo(fileName)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };
            if (fileName == "/usr/bin/sandbox-exec") psi.Environment["LC_ALL"] = "C";
            foreach (string a in args) psi.ArgumentList.Add(a);
            using var proc = Process.Start(psi);
            var stdout = proc.StandardOutput.ReadToEndAsync();
            var stderr = proc.StandardError.ReadToEndAsync();
            proc.WaitForExit();
            return (proc.ExitCode, stdout.GetAwaiter().GetResult(), stderr.GetAwaiter().GetResult());
        }

        static string QuoteArg(string s) => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
    }
}
