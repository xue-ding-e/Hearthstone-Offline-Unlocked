using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using SoloStone.ClientSetup;

namespace SoloStone.PrivateKit;

// A local, owner-supplied ZIP64 sits next to the small helper. It never consults a web server.
internal static class ExtractKit
{
    internal static int Run(string root, string mode)
    {
        BundleInstall.RequireOrdinaryPath(root);
        if (Environment.OSVersion.Platform != PlatformID.Win32NT && mode != "--extract" && mode != "--verify")
            throw new InvalidOperationException("Linux CI 仅支持解压和验证。");
        string[] archives = Directory.GetFiles(root, "SoloStone-Private-*.vault.zip", SearchOption.TopDirectoryOnly);
        if (archives.Length != 1)
            throw new InvalidDataException("请将本版本的私人 .vault.zip、.sha256 和引导程序保存在同一独立目录。");
        string archive = archives[0], side = archive + ".sha256";
        if (!File.Exists(side) || new FileInfo(side).Length > 128 ||
            new[] { archive, side }.Any(f => (File.GetAttributes(f) & FileAttributes.ReparsePoint) != 0))
            throw new InvalidDataException("私人包缺少独立校验文件。");
        string expected = File.ReadAllText(side).Trim().ToLowerInvariant();
        if (!Regex.IsMatch(expected, @"\A[a-f0-9]{64}\z"))
            throw new InvalidDataException("私人包摘要无效。");
        string destination = Path.Combine(root, "ready-" + expected.Substring(0, 16));
        BundleInstall.RequireOrdinaryPath(destination);
        string executable = Path.Combine(destination, "SoloStone-Private.exe");
        using var current = File.OpenRead(Assembly.GetExecutingAssembly().Location);
        string self = BundleInstall.Hash(current);
        if (!Directory.Exists(destination))
        {
            Console.WriteLine("正在核对私人 ZIP64，首次准备需要一些时间…");
            using var input = File.OpenRead(archive);
            if (BundleInstall.Hash(input) != expected) throw new InvalidDataException("版本文件不完整，未展开。");
            input.Position = 0;
            using var zip = new ZipArchive(input, ZipArchiveMode.Read, true);
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            long total = 0;
            foreach (var row in zip.Entries)
            {
                var name = row.FullName;
                BundleInstall.RelativeFile(name);
                bool allowed = name.StartsWith("game/", StringComparison.Ordinal) ? ClientArchive.Permitted(name.Substring(5)) :
                    name.StartsWith("app/", StringComparison.Ordinal) || name is "kit.json" or "manifest.json" or
                    "SoloStone-Private.exe" or "SoloStone-Private.exe.config" or "SoloStone-Play.exe" or
                    "README.txt" or "00-Start.cmd" or "01-Prepare.cmd" or "02-E2E.cmd" or "03-Verify.cmd" or
                    "04-Progress.cmd" or "05-Unlocked-E2E.cmd" or "06-Linked.cmd";
                if (!allowed || !names.Add(name) || names.Count > 50512 || row.Length > 8L * 1024 * 1024 * 1024 ||
                    ((row.ExternalAttributes >> 16) & 0xf000) == 0xa000 ||
                    (row.ExternalAttributes & (int)FileAttributes.ReparsePoint) != 0 ||
                    (total += row.Length) > 65L * 1024 * 1024 * 1024)
                    throw new InvalidDataException("私人包包含不安全或重复条目。");
            }
            if (!new[] { "manifest.json", "kit.json", "SoloStone-Private.exe", "app/SoloStone.exe",
                "game/Hearthstone.exe" }.All(names.Contains)) throw new InvalidDataException("版本目录不完整。");
            using (var host = zip.GetEntry("SoloStone-Private.exe")!.Open())
                if (BundleInstall.Hash(host) != self) throw new InvalidDataException("此引导程序属于不同版本。");
            var volume = new DriveInfo(Path.GetPathRoot(destination));
            if (Environment.OSVersion.Platform == PlatformID.Win32NT && mode != "--extract" && mode != "--verify" &&
                (volume.DriveType == DriveType.Network || !volume.DriveFormat.Equals("NTFS", StringComparison.OrdinalIgnoreCase)))
                throw new IOException("请把整个文件夹放在本地 NTFS 磁盘。");
            var reserve = mode == "--verify" || mode == "--extract" ? total : total * 2;
            if (volume.AvailableFreeSpace < reserve + 512L * 1024 * 1024)
                throw new IOException("可用空间不足。首次解压和准备独立副本合计建议另留 28 GiB。");
            string stage = destination + ".partial-" + Guid.NewGuid().ToString("N");
            Directory.CreateDirectory(stage);
            try
            {
                int count = 0;
                var buffer = new byte[1024 * 1024];
                foreach (var row in zip.Entries)
                {
                    string file = Path.Combine(stage, BundleInstall.RelativeFile(row.FullName));
                    Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                    using var original = row.Open();
                    using var target = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                    long remaining = row.Length;
                    while (remaining > 0)
                    {
                        int n = original.Read(buffer, 0, (int)Math.Min(remaining, buffer.Length));
                        if (n == 0) throw new EndOfStreamException("安装包中的文件已截断。");
                        target.Write(buffer, 0, n);
                        remaining -= n;
                    }
                    if (original.ReadByte() != -1) throw new InvalidDataException("安装包大小与清单不一致。");
                    if (target.Length != row.Length) throw new InvalidDataException("解压失败。");
                    if (++count % 750 == 0) Console.WriteLine("Extracted {0}/{1}", count, zip.Entries.Count);
                }
                Directory.Move(stage, destination);
                Console.WriteLine("PRIVATE_EXTRACT_OK fresh=true");
            }
            finally
            {
                if (Directory.Exists(stage) && new DirectoryInfo(stage).Parent!.FullName == new DirectoryInfo(root).FullName)
                    Directory.Delete(stage, true);
            }
        }
        else
        {
            if (mode == "--verify")
            {
                using var input = File.OpenRead(archive);
                if (BundleInstall.Hash(input) != expected) throw new InvalidDataException("ZIP64 校验未通过，已保留现有副本。");
            }
            Console.WriteLine("PRIVATE_EXTRACT_OK fresh=false");
        }
        if (!File.Exists(executable) || (File.GetAttributes(executable) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("已展开的私人包缺少安全的引导程序。");
        using var check = File.OpenRead(executable);
        if (BundleInstall.Hash(check) != self) throw new InvalidDataException("引导文件与已展开的版本不符。");
        if (mode == "--extract") return 0;
        var start = new ProcessStartInfo(executable, mode) { UseShellExecute = false, WorkingDirectory = destination };
        if (Environment.OSVersion.Platform != PlatformID.Win32NT)
        {
            start = new ProcessStartInfo("mono", "\"" + executable + "\" --verify")
                { UseShellExecute = false, WorkingDirectory = destination };
        }
        using var run = Process.Start(start) ?? throw new InvalidOperationException("无法启动私人包。");
        run.WaitForExit();
        return run.ExitCode;
    }
}
