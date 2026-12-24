using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;

namespace SoloStone.ClientSetup;

// All writes are confined to a new staging folder under the current user's application data.
// Never put saved games, decks, replays, credentials or configuration into a version directory.
internal static class BundleInstall
{
    internal static string Hash(Stream stream)
    {
        using var sha = SHA256.Create();
        return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
    }

    internal static void RequireOrdinaryPath(string path)
    {
        for (var dir = new DirectoryInfo(Path.GetFullPath(path)); dir != null; dir = dir.Parent)
            if (dir.Exists && (dir.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("请选择不含链接或重定向的安装位置。");
    }

    internal static string RelativeFile(string name)
    {
        if (string.IsNullOrEmpty(name) || name.Length > 230 || name.IndexOfAny(new[] { '\\', ':', '*', '?', '"', '|', '<', '>' }) >= 0 ||
            name.Any(char.IsControl) || Path.IsPathRooted(name))
            throw new InvalidDataException("安装包中的相对路径无效。");
        foreach (string part in name.Split('/'))
        {
            string stem = part.Split('.')[0].ToUpperInvariant();
            if (part.Length == 0 || part == "." || part == ".." || part.EndsWith(" ", StringComparison.Ordinal) ||
                part.EndsWith(".", StringComparison.Ordinal) || stem is "CON" or "PRN" or "AUX" or "NUL" ||
                (stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal) ||
                    stem.StartsWith("LPT", StringComparison.Ordinal)) && char.IsDigit(stem[3])))
                throw new InvalidDataException("安装包中的文件名无效。");
        }
        return name.Replace('/', Path.DirectorySeparatorChar);
    }

    internal static readonly string[] PracticeFiles = {
        "player/SoloStone.LocalPlay.exe", "player/SoloStone.LocalPlay.dll", "player/SoloStone.LocalPlay.deps.json",
        "player/SoloStone.LocalPlay.runtimeconfig.json", "player/SoloStone.Server.Host.dll"
    };

    internal static string Install(Stream bundle, string root, bool sandbox, Action<int> progress, CancellationToken token,
        Stream? practice = null)
    {
        if (!bundle.CanSeek) throw new InvalidDataException("安装资源不可读。");
        string prefix = sandbox ? "app/" : "player/";
        string executable = sandbox ? "app/SoloStone.exe" : "player/SoloStone.MatchLab.exe";
        string identity = Hash(bundle);
        bundle.Position = 0;
        using var zip = new ZipArchive(bundle, ZipArchiveMode.Read, leaveOpen: true);
        if (practice != null)
        {
            if (sandbox || !practice.CanSeek) throw new InvalidDataException("无效的单机练习包。");
            string practiceHash = Hash(practice);
            using var key = new MemoryStream(System.Text.Encoding.ASCII.GetBytes(identity + ":" + practiceHash));
            identity = Hash(key);
            practice.Position = 0;
            executable = PracticeFiles[0];
        }
        using var local = practice == null ? null : new ZipArchive(practice, ZipArchiveMode.Read, leaveOpen: true);
        if (local != null && (local.Entries.Count != PracticeFiles.Length ||
            !new HashSet<string>(PracticeFiles, StringComparer.Ordinal).SetEquals(local.Entries.Select(e => e.FullName))))
            throw new InvalidDataException("单机练习组件不匹配。");
        if (!sandbox && zip.Entries.Any(e => PracticeFiles.Contains(e.FullName, StringComparer.OrdinalIgnoreCase)))
            throw new InvalidDataException("桌面联机包中有意外的单机组件。");
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var files = new List<(ZipArchiveEntry Entry, string Relative)>();
        long size = 0;
        foreach (var entry in local == null ? zip.Entries.AsEnumerable() : zip.Entries.Concat(local.Entries))
        {
            string key = entry.FullName;
            string path = RelativeFile(key);
            if (!names.Add(key) || ((entry.ExternalAttributes >> 16) & 0xf000) == 0xa000 ||
                (entry.ExternalAttributes & (int)FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("安装包中存在重名文件或链接。");
            if (!key.StartsWith(prefix, StringComparison.Ordinal))
            {
                if (key is "MATCH-LAB.md" or "TESTER-START.md" or "OFFLINE-VERSIONS.md") { }
                else if (!key.Contains("/") && key.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase)) continue;
                else throw new InvalidDataException("该安装包包含其他角色的文件。");
            }
            if (files.Count >= 4096 || entry.Length > 512L * 1024 * 1024 ||
                (size += entry.Length) > 1024L * 1024 * 1024)
                throw new InvalidDataException("安装包大小异常。");
            files.Add((entry, path));
        }
        if (!names.Contains(executable) || (!sandbox && !names.Contains("player/SoloStone.MatchLab.exe")) || !names.Contains(prefix + "LICENSE") || !names.Contains(prefix + "NOTICE") ||
            (sandbox && (!names.Contains("app/payload.json") || !names.Contains("app/release.json"))))
            throw new InvalidDataException("安装包不完整。");

        root = Path.GetFullPath(root);
        RequireOrdinaryPath(root);
        Directory.CreateDirectory(root);
        using var gate = new FileStream(Path.Combine(root, ".install.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        string destination = Path.Combine(root, identity.Substring(0, 24));
        RequireOrdinaryPath(destination);
        token.ThrowIfCancellationRequested();
        if (Directory.Exists(destination) && Verify(destination, files, token))
        {
            progress(100);
            return Path.Combine(destination, RelativeFile(executable));
        }

        string stage = Path.Combine(root, ".install-" + Guid.NewGuid().ToString("N"));
        if (Directory.Exists(stage) || File.Exists(stage)) throw new IOException("无法创建临时目录。");
        Directory.CreateDirectory(stage);
        try
        {
            long written = 0;
            var buffer = new byte[128 * 1024];
            foreach (var file in files)
            {
                token.ThrowIfCancellationRequested();
                string path = Path.Combine(stage, file.Relative);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                using var source = file.Entry.Open();
                using var target = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                long count = 0;
                int n;
                while ((n = source.Read(buffer, 0, buffer.Length)) != 0)
                {
                    token.ThrowIfCancellationRequested();
                    count += n;
                    if (count > file.Entry.Length) throw new InvalidDataException("文件长度校验失败。");
                    target.Write(buffer, 0, n);
                    written += n;
                }
                if (count != file.Entry.Length) throw new InvalidDataException("安装包中的文件被截断。");
                progress((int)(written * 80 / Math.Max(1, size)));
            }
            if (!Verify(stage, files, token)) throw new InvalidDataException("写入校验失败，请重新下载或检查可用空间。");
            token.ThrowIfCancellationRequested();
            progress(95);
            // A damaged installation may contain local additions. Keep it available for recovery.
            string? backup = null;
            if (Directory.Exists(destination))
            {
                backup = destination + ".replaced-" + Guid.NewGuid().ToString("N");
                Directory.Move(destination, backup);
            }
            try { Directory.Move(stage, destination); }
            catch
            {
                if (backup != null && !Directory.Exists(destination)) Directory.Move(backup, destination);
                throw;
            }
            progress(100);
            return Path.Combine(destination, RelativeFile(executable));
        }
        finally
        {
            if (Directory.Exists(stage) && Directory.GetParent(stage)?.FullName == new DirectoryInfo(root).FullName)
                Directory.Delete(stage, true);
        }
    }

    private static bool Verify(string root, List<(ZipArchiveEntry Entry, string Relative)> files, CancellationToken token)
    {
        var queue = new Queue<DirectoryInfo>();
        queue.Enqueue(new DirectoryInfo(root));
        int count = 0;
        while (queue.Count > 0)
        {
            foreach (var file in queue.Dequeue().EnumerateFileSystemInfos())
            {
                if ((file.Attributes & FileAttributes.ReparsePoint) != 0) return false;
                if (file is DirectoryInfo child) queue.Enqueue(child); else count++;
            }
        }
        if (count != files.Count) return false;
        foreach (var file in files)
        {
            token.ThrowIfCancellationRequested();
            string path = Path.Combine(root, file.Relative);
            if (!File.Exists(path) || new FileInfo(path).Length != file.Entry.Length) return false;
            using var actual = File.OpenRead(path);
            using var original = file.Entry.Open();
            if (!string.Equals(Hash(actual), Hash(original), StringComparison.Ordinal)) return false;
        }
        return true;
    }
}
