using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading;
using SoloStone.ClientSetup;

namespace SoloStone.PrivateKit;

// This host runs from a private, versioned folder. It is not part of any published player installation.
// The launcher owns setup, AppContainer identity and startup checks. The host only manages the test lifecycle.
internal static class Program
{
    [DataContract]
    private sealed class Package
    {
        [DataMember(Name = "schema")] public int Schema { get; set; }
        [DataMember(Name = "build")] public string Build { get; set; } = "";
        [DataMember(Name = "runtime")] public string Runtime { get; set; } = "";
        [DataMember(Name = "tools")] public List<ClientArchive.Item> Tools { get; set; } = new();
    }

    [DataContract]
    private sealed class Installed
    {
        [DataMember(Name = "releaseVersion")] public string Runtime { get; set; } = "";
        [DataMember(Name = "clientVersion")] public string Version { get; set; } = "";
        [DataMember(Name = "sandbox")] public string Sandbox { get; set; } = "";
        [DataMember(Name = "root")] public string Root { get; set; } = "";
        [DataMember(Name = "source")] public string Source { get; set; } = "";
        [DataMember(Name = "clientPath")] public string Client { get; set; } = "";
    }

    [DataContract]
    private sealed class Result
    {
        [DataMember(Name = "exact")] public bool Exact { get; set; }
        [DataMember(Name = "foundVersion")] public string Version { get; set; } = "";
        [DataMember(Name = "foundBuild")] public string Build { get; set; } = "";
        [DataMember(Name = "verdict")] public string Verdict { get; set; } = "";
    }

    private static readonly string Home = Path.GetFullPath(AppDomain.CurrentDomain.BaseDirectory);
    private static readonly string App = Path.Combine(Home, "app", "SoloStone.exe");
    // Program-only editions may reuse a verified, read-only source, never another edition's writable work tree.
    private static readonly string Source = Path.Combine(SourceHome(), "game");
    private static string SourceHome()
    {
        var dir = new DirectoryInfo(Home);
        if (Directory.Exists(Path.Combine(Home, "game")) || dir.Parent?.Name != "editions" || dir.Parent.Parent == null)
            return Home;
        return dir.Parent.Parent.FullName;
    }
    private static readonly string Work = Path.Combine(Home, "work", "SoloStoneMods");
    private static readonly string Record = Path.Combine(Work, "install.json");
    private static readonly string Client = Path.Combine(Work, "client");
    private static readonly string Reports = Path.Combine(Work, "reports");
    private static readonly string Saves = Path.Combine(Work, "saves");
    private const string Mode = " --modded --private-kit --quiet";

    private static FileStream ReadLocal(string path)
    {
        BundleInstall.RequireOrdinaryPath(Path.GetDirectoryName(path)!);
        if (!File.Exists(path) || (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("缺失文件或文件路径为链接。");
        return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 64 * 1024, FileOptions.SequentialScan);
    }

    private static T Read<T>(string path)
    {
        using var stream = ReadLocal(path);
        if (stream.Length > 16 * 1024 * 1024) throw new InvalidDataException("清单过大。");
        return (T)new DataContractJsonSerializer(typeof(T)).ReadObject(stream)!;
    }

    private static void Check(bool ok, string problem)
    {
        if (!ok) throw new InvalidDataException(problem);
    }

    private static long Verify(string folder, IEnumerable<ClientArchive.Item> files, bool all)
    {
        long bytes = 0;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in files)
        {
            string relative = BundleInstall.RelativeFile(file.Path);
            Check(file.Length >= 0 && file.Length <= 8L * 1024 * 1024 * 1024 && file.Digest.Length == 64 &&
                file.Digest.All(Uri.IsHexDigit) && seen.Add(relative), "版本清单中存在错误条目。");
            if (folder == Source) Check(ClientArchive.Permitted(file.Path), "存在非运行资源。");
            using var input = ReadLocal(Path.Combine(folder, relative));
            Check(input.Length == file.Length, "文件长度发生变化。请还原完整版本。");
            if (all) Check(BundleInstall.Hash(input) == file.Digest.ToLowerInvariant(), "文件校验失败。请使用完整的私人备份。");
            bytes += input.Length;
            if (all && seen.Count % 750 == 0) Console.WriteLine("Checked {0} files", seen.Count);
        }
        return bytes;
    }

    private static Package VerifySource(bool full)
    {
        var kit = Read<Package>(Path.Combine(Home, "kit.json"));
        Check(kit.Schema == 1 && kit.Tools.Count is > 1 and < 512 &&
            kit.Tools.Any(row => row.Path == "manifest.json") && kit.Tools.Any(row => row.Path == "app/SoloStone.exe") &&
            kit.Tools.Any(row => row.Path == "app/release.json") && kit.Tools.Any(row => row.Path == "app/payload.json") &&
            kit.Tools.Any(row => row.Path == "SoloStone-Private.exe"), "缺少私人安装包清单或启动器。");
        Check(!kit.Tools.Any(t => t.Path.StartsWith("game/", StringComparison.OrdinalIgnoreCase) ||
            t.Path.StartsWith("work/", StringComparison.OrdinalIgnoreCase)), "工作目录不能作为包内程序。");
        Verify(Home, kit.Tools, true);
        VerifyContents(Path.Combine(Home, "app"), kit.Tools.Where(t => t.Path.StartsWith("app/", StringComparison.Ordinal))
            .Select(t => t.Path.Substring(4)));
        using var input = ReadLocal(Path.Combine(Home, "manifest.json"));
        var manifest = ClientArchive.ReadIndex(input);
        if (!Same(Source, Path.Combine(Home, "game")))
        {
            using var common = ReadLocal(Path.Combine(SourceHome(), "manifest.json"));
            input.Position = 0;
            Check(BundleInstall.Hash(input) == BundleInstall.Hash(common), "共享原版目录与当前版本不匹配。");
        }
        Check(manifest.Client == kit.Build && manifest.Bytes > 0 && manifest.Bytes < 64L * 1024 * 1024 * 1024,
            "游戏版本与清单不一致。");
        Check(!Directory.Exists(Path.Combine(Source, "BepInEx")) && !File.Exists(Path.Combine(Source, ".solostone-client")),
            "原始版本目录中出现了插件或其他工作副本。");
        if (full)
        {
            long bytes = Verify(Source, manifest.Files, true);
            VerifyContents(Source, manifest.Files.Select(row => row.Path));
            Console.WriteLine("PRIVATE_SOURCE_OK client={0} files={1} bytes={2}", kit.Build, manifest.Files.Count, bytes);
        }
        return kit;
    }

    private static void VerifyContents(string root, IEnumerable<string> files)
    {
        BundleInstall.RequireOrdinaryPath(root);
        var listed = new HashSet<string>(files.Select(BundleInstall.RelativeFile), StringComparer.OrdinalIgnoreCase);
        var stack = new Stack<string>();
        stack.Push(root);
        while (stack.Count != 0)
        {
            foreach (var info in new DirectoryInfo(stack.Pop()).EnumerateFileSystemInfos())
            {
                Check((info.Attributes & FileAttributes.ReparsePoint) == 0, "版本目录不接受链接。");
                if (info is DirectoryInfo nested) stack.Push(nested.FullName);
                else Check(listed.Remove(info.FullName.Substring(root.Length + 1)), "版本目录中发现了未登记文件。");
            }
        }
        Check(listed.Count == 0, "版本目录缺少文件。");
    }

    private static Process Start(string arguments, bool output = false)
    {
        var start = new ProcessStartInfo(App, arguments) { UseShellExecute = false,
            WorkingDirectory = Path.GetDirectoryName(App)!, CreateNoWindow = true,
            RedirectStandardOutput = output, RedirectStandardError = output };
        return Process.Start(start) ?? throw new InvalidOperationException("启动器未启动。");
    }

    private static void CheckClient(Package kit)
    {
        using var p = Start("check-client --root \"" + Work + "\" --source \"" + Source + "\" --json", true);
        var stdout = p.StandardOutput.ReadToEndAsync();
        var stderr = p.StandardError.ReadToEndAsync();
        Check(p.WaitForExit(120000) && p.ExitCode == 0, "原始客户端检查未完成。请完全退出游戏和战网。");
        _ = stderr.GetAwaiter().GetResult();
        using var ms = new MemoryStream(Encoding.UTF8.GetBytes(stdout.GetAwaiter().GetResult().Trim().TrimStart('\uFEFF')));
        var verdict = (Result)new DataContractJsonSerializer(typeof(Result)).ReadObject(ms)!;
        Check(verdict.Exact && verdict.Verdict == "Allow" && verdict.Version + "." + verdict.Build == kit.Build,
            "当前游戏并非预期的精确版本。");
        Console.WriteLine("PRIVATE_CLIENT_OK exact=true build={0}", kit.Build);
    }

    private static bool Same(string a, string b) =>
        string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);

    private static void Prepare(Package kit)
    {
        BundleInstall.RequireOrdinaryPath(Work);
        if (!File.Exists(Record))
        {
            string command = File.Exists(Path.Combine(Work, "install.pending.json")) ? "recover" : "setup";
            Console.WriteLine("正在创建隔离运行副本。请保留整个文件夹，不要启动战网。");
            using var setup = Start(command + Mode + (command == "setup" ? " --source \"" + Source + "\"" : ""));
            setup.WaitForExit();
            Check(setup.ExitCode == 0 && File.Exists(Record), "独立副本准备失败。请使用普通 Windows 用户、可写 NTFS 目录并检查分区余量。");
            Console.WriteLine("PRIVATE_SETUP_OK fresh=true");
        }
        else Console.WriteLine("PRIVATE_SETUP_OK fresh=false");
        var install = Read<Installed>(Record);
        Check(install.Runtime == kit.Runtime && install.Version == kit.Build.Substring(0, kit.Build.LastIndexOf('.')) &&
            install.Sandbox == "SoloStoneMods" && Same(install.Root, Work) &&
            Same(install.Source, Source) && Same(install.Client, Client),
            "工作副本不匹配。请在新目录解压，不要混用不同版本。");
    }

    private static bool EmptyProfile()
    {
        BundleInstall.RequireOrdinaryPath(Saves);
        return !Directory.Exists(Saves) || new DirectoryInfo(Saves).GetFileSystemInfos()
            .All(item => item is FileInfo f && (f.Attributes & FileAttributes.ReparsePoint) == 0 &&
                f.Extension.Equals(".lock", StringComparison.OrdinalIgnoreCase) && f.Length == 0);
    }

    private static Process? OwnGame(DateTime started)
    {
        foreach (var p in Process.GetProcessesByName("Hearthstone"))
        {
            try
            {
                if (p.StartTime.ToUniversalTime() >= started && p.MainModule?.FileName is string path &&
                    Same(path, Path.Combine(Client, "Hearthstone.exe"))) return p;
            }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception || e is InvalidOperationException) { }
            p.Dispose();
        }
        return null;
    }

    private static void ArchiveSmokeHome(DateTime started)
    {
        // Only a successful unattended cold start can get here. A failed run is left exactly as found.
        // Keep all generated data for diagnosis, away from the next test and the user's first normal launch.
        string created = Path.Combine(Saves, "unlocked");
        string history = Path.Combine(Work, "smoke-history");
        BundleInstall.RequireOrdinaryPath(created);
        BundleInstall.RequireOrdinaryPath(history);
        Check(Directory.Exists(created) && File.Exists(Path.Combine(created, "profiles.xml")) &&
            File.GetLastWriteTimeUtc(Path.Combine(created, "profiles.xml")) >= started,
            "无法确认本次新建的畅玩档案，已保留原样。");
        Directory.CreateDirectory(history);
        string destination = Path.Combine(history, Guid.NewGuid().ToString("N"));
        Directory.Move(created, destination);
        Check(EmptyProfile(), "自动化目录中出现额外档案，请检查工作目录。");
    }

    private static void Smoke(bool unlocked)
    {
        Check(EmptyProfile(), "请为自动测试单独准备空白副本。");
        BundleInstall.RequireOrdinaryPath(Reports);
        string marker = Path.Combine(Reports, "plugin-loaded.txt"), log = Path.Combine(Reports, "Unity.log");
        DateTime started = DateTime.UtcNow;
        using var launcher = Start("launch" + Mode + (unlocked ? " --unlocked" : ""));
        bool ready = false;
        while (DateTime.UtcNow - started < TimeSpan.FromMinutes(5) && !launcher.HasExited)
        {
            Thread.Sleep(450);
            if (!File.Exists(marker) || !File.Exists(log) || File.GetLastWriteTimeUtc(marker) < started ||
                File.GetLastWriteTimeUtc(log) < started) continue;
            using var game = OwnGame(started);
            if (game == null || game.MainWindowHandle == IntPtr.Zero || !game.Responding) continue;
            string text;
            try
            {
                using var reader = new StreamReader(new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
                text = reader.ReadToEnd();
            }
            catch (IOException) { continue; }
            if (!text.Contains("milestone=client-checks-passed")) continue;
            if (unlocked)
            {
                if (!text.Contains("DIRECT_PLAY loaded full=True golden=True") || !text.Contains("DIRECT_PLAY home-ready")
                    || text.Contains("milestone=save-picker") || !text.Contains("SAVE_BOUND ")) continue;
            }
            else
            {
                if (!text.Contains("milestone=save-picker") || !text.Contains("SAVE_FORM kit ready")) continue;
                Check(EmptyProfile(), "检测到用户操作，已保留当前窗口。");
            }
            Check(game.CloseMainWindow() && game.WaitForExit(90000), "测试窗口没有正常退出，未强制结束。");
            ready = true;
            break;
        }
        Check(ready && launcher.WaitForExit(90000) && launcher.ExitCode == 0 && (unlocked || EmptyProfile()),
            "未确认目标界面或正常退出。请检查专用副本的 reports 目录。");
        if (unlocked) ArchiveSmokeHome(started);
        Console.WriteLine(unlocked ? "PRIVATE_E2E_OK stage=unlocked-home responsive=true fresh=true closed=true" :
            "PRIVATE_E2E_OK stage=save-picker responsive=true fresh=true closed=true");
    }

    [STAThread]
    public static int Main(string[] args)
    {
        try
        {
            if (!Console.IsOutputRedirected) Console.OutputEncoding = new UTF8Encoding(false);
            string mode = args.Length == 0 ? "--run" : args[0];
            if (args.Length > 1) return 64;
            if (mode == "--help")
            {
                Console.WriteLine("SoloStone-Private.exe [--extract|--verify|--check-client|--prepare|--refresh|--smoke|--smoke-unlocked|--progress|--linked|--run]");
                return 0;
            }
            if (mode is not ("--extract" or "--verify" or "--prepare" or "--refresh" or "--check-client" or "--smoke" or "--smoke-unlocked" or "--progress" or "--linked" or "--run")) return 64;
            if (!File.Exists(Path.Combine(Home, "kit.json"))) return ExtractKit.Run(Home, mode);
            if (mode == "--extract") return 0;
            bool verify = mode == "--verify";
            var kit = VerifySource(verify || !File.Exists(Record));
            if (verify) return 0;
            Check(Environment.OSVersion.Platform == PlatformID.Win32NT, "此包的真实游戏启动需要 Windows 桌面，Linux 可执行 --verify。");
            BundleInstall.RequireOrdinaryPath(Work);
            if (mode is "--smoke" or "--smoke-unlocked") Check(EmptyProfile(), "自动化只操作空白存档目录。请为手动游玩和自动测试分别准备一份副本。");
            if (!File.Exists(Record) || mode == "--check-client") CheckClient(kit);
            if (mode == "--check-client") return 0;
            if (mode == "--refresh")
            {
                var prior = Read<Installed>(Record);
                Check(prior.Sandbox == "SoloStoneMods" && Same(prior.Root, Work) && Same(prior.Client, Client)
                    && Same(prior.Source, Source) && kit.Build.StartsWith(prior.Version + ".", StringComparison.Ordinal),
                    "只能升级本目录中的同版客户端。");
                using var refresh = Start("refresh-sandbox" + Mode);
                refresh.WaitForExit();
                Check(refresh.ExitCode == 0, "组件升级未完成，原始游戏及存档已保留。");
            }
            Prepare(kit);
            if (mode is "--prepare" or "--refresh") return 0;
            if (mode is "--smoke" or "--smoke-unlocked") { Smoke(mode == "--smoke-unlocked"); return 0; }
            Console.WriteLine("正在启动隔离版 SoloStone。退出游戏后本窗口会自动关闭。");
            if (mode == "--linked")
            {
                var companion = new ProcessStartInfo(Path.Combine(Home, "SoloStone-Play.exe"), "--companion")
                    { UseShellExecute = false, WorkingDirectory = Home };
                companion.EnvironmentVariables["HOU_PRIVATE_COPY"] = Work;
                using var started = Process.Start(companion) ?? throw new InvalidOperationException("无法启动联机助手。");
            }
            using var launcher = Start("launch" + Mode + (mode == "--progress" ? "" : " --unlocked"));
            launcher.WaitForExit();
            return launcher.ExitCode;
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Console.Error.WriteLine("PRIVATE_KIT_FAILED " + e.GetType().Name + " " + e.Message);
            if (args.Length == 0 && !Console.IsInputRedirected)
            {
                Console.Error.WriteLine("按回车关闭…");
                Console.ReadLine();
            }
            return 1;
        }
    }
}
