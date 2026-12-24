using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace SoloStone.ClientSetup;

// Local version snapshots contain unmodified runtime files, never an installation, launcher database or user profile.
// Read from the original client, not SoloStoneMods: the installer gives the game copy a different local identity.
internal static class ClientArchive
{
    [DataContract]
    private sealed class Pin
    {
        [DataMember(Name = "version")] public string Version { get; set; } = "";
        [DataMember(Name = "build")] public string Build { get; set; } = "";
        [DataMember(Name = "files")] public Dictionary<string, string> Files { get; set; } = new();
        [DataMember(Name = "alsoTested")] public Pin[]? Other { get; set; }
        internal string Id => Version + "." + Build;
    }

    [DataContract]
    internal sealed class Item
    {
        [DataMember(Name = "path", Order = 1)] public string Path { get; set; } = "";
        [DataMember(Name = "length", Order = 2)] public long Length { get; set; }
        [DataMember(Name = "sha256", Order = 3)] public string Digest { get; set; } = "";
    }

    [DataContract]
    internal sealed class Index
    {
        [DataMember(Name = "schema", Order = 1)] public int Schema { get; set; } = 1;
        [DataMember(Name = "client", Order = 2)] public string Client { get; set; } = "";
        [DataMember(Name = "files", Order = 3)] public List<Item> Files { get; set; } = new();
        internal long Bytes => Files.Sum(item => item.Length);
    }

    private static readonly Regex[] Rules =
    {
        new(@"^(Hearthstone\.exe|UnityPlayer\.dll|api-ms-win-crt-[a-z0-9-]+\.dll|msvc[pr][0-9_]+\.dll|ucrtbase\.dll|vcruntime[0-9_a-z]+\.dll|D3D12/D3D12Core\.dll)$"),
        new(@"^Data/Win/[a-zA-Z0-9_.-]+\.unity3d$"),
        new(@"^Strings/[a-z]{2}[A-Z]{2}/(?:CREDITS_[0-9]{4}|GAMEPLAY(_AUDIO)?|GLOBAL|GLUE|MISSION(_AUDIO)?|PRESENCE|TUTORIAL(_AUDIO)?|ZILLIAX_DELUXE_3000)\.txt$"),
        new(@"^MonoBleedingEdge/(?:EmbedRuntime/(?:mono-2.0-bdwgc|MonoPosixHelper)\.dll|etc/mono/(?:browscap\.ini|config|mconfig/config\.xml|(?:2\.0|4\.0|4\.5)/(?:Browsers/Compat\.browser|DefaultWsdlHelpGenerator\.aspx|machine\.config|settings\.map|web\.config)))$"),
        new(@"^Hearthstone_Data/(?:app\.info|boot\.config|globalgamemanagers|level[0-9]+|(?:arrow_left|arrow_right|down|drag|hand|wait)\.cur|(?:globalgamemanagers|resources|sharedassets[0-9]+)\.assets(?:\.resS)?|RuntimeInitializeOnLoads\.json|ScriptingAssemblies\.json)$"),
        new(@"^Hearthstone_Data/Managed/[a-zA-Z0-9_.-]+\.dll$"),
        new(@"^Hearthstone_Data/Plugins/x86_64/(?:blz_commerce_sdk_plugin|commerce_http_client|tracert_plugin|W8TouchDLL)\.dll$"),
        new(@"^Hearthstone_Data/Resources/(?:unity default resources|unity_builtin_extra)$"),
        new(@"^Hearthstone_Data/StreamingAssets/(?:Vulkan/vk_pixel_only\.vkq|WebviewResources/(?:btn-close(?:-h)?\.png|Loading/(?:background\.png|close_(?:hover|normal|pressed)\.png|loading\.gif|webview\.json)))$"),
        new(@"^Hearthstone_Data/BlizzardBrowser/(?:BlizzardBrowser\.exe|(?:chrome_elf|d3dcompiler_47|libcef|libEGL|libGLESv2)\.dll|(?:cef|cef_100_percent|cef_200_percent|cef_extensions)\.pak|icudtl\.dat|(?:natives_blob|snapshot_blob|v8_context_snapshot)\.bin|locales|swiftshader|locales/[a-zA-Z0-9_-]+\.pak|swiftshader/(?:libEGL|libGLESv2)\.dll)(?:\.meta)?$")
    };

    private static readonly string[] Roots = { "Hearthstone_Data", "Data/Win", "D3D12", "MonoBleedingEdge", "Strings" };
    private static readonly string[] Minimum = { "Hearthstone_Data/app.info", "Hearthstone_Data/globalgamemanagers",
        "Hearthstone_Data/resources.assets", "Data/Win/asset_manifest.unity3d", "MonoBleedingEdge/EmbedRuntime/mono-2.0-bdwgc.dll" };

    internal static bool Permitted(string relative)
    {
        if (relative.Length > 230 || relative.Contains("\\") || relative.StartsWith(".", StringComparison.Ordinal) ||
            relative.Contains("/.") || relative.Contains("..") || relative.Any(char.IsControl)) return false;
        return Rules.Any(rule => rule.IsMatch(relative));
    }

    private static Pin[] Pins()
    {
        using var data = Assembly.GetExecutingAssembly().GetManifestResourceStream("tested-client.json")
            ?? throw new InvalidOperationException("缺少客户端版本清单。");
        var json = new DataContractJsonSerializer(typeof(Pin), new DataContractJsonSerializerSettings { UseSimpleDictionaryFormat = true });
        var first = (Pin)json.ReadObject(data)!;
        return new[] { first }.Concat(first.Other ?? Array.Empty<Pin>()).ToArray();
    }

    private static Pin Identify(Index manifest)
    {
        var hashes = manifest.Files.ToDictionary(f => f.Path, f => f.Digest, StringComparer.Ordinal);
        var match = Pins().SingleOrDefault(p => p.Files.Count >= 4 && p.Files.All(pair =>
            hashes.TryGetValue(pair.Key, out var found) && string.Equals(found, pair.Value, StringComparison.OrdinalIgnoreCase)));
        if (match == null || !Minimum.All(hashes.ContainsKey))
            throw new InvalidDataException("核心文件未匹配已验证版本，或缺少运行资源。请使用完整的原始客户端。");
        return match;
    }

    private static IEnumerable<string> Inputs(string root)
    {
        BundleInstall.RequireOrdinaryPath(root);
        var pending = new Queue<string>();
        foreach (string sub in Roots)
        {
            string path = Path.Combine(root, sub.Replace('/', Path.DirectorySeparatorChar));
            BundleInstall.RequireOrdinaryPath(path);
            if (Directory.Exists(path)) pending.Enqueue(path);
        }
        foreach (string path in Directory.EnumerateFiles(root))
            if (Permitted(Path.GetFileName(path))) yield return path;
        string prefix = root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        while (pending.Count > 0)
        {
            string directory = pending.Dequeue();
            foreach (var item in new DirectoryInfo(directory).EnumerateFileSystemInfos())
            {
                if ((item.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("原目录包含链接，请使用干净的游戏目录。");
                if (item is DirectoryInfo child) pending.Enqueue(child.FullName);
                else if (Permitted(item.FullName.Substring(prefix.Length).Replace(Path.DirectorySeparatorChar, '/')))
                    yield return item.FullName;
            }
        }
    }

    private static string CopyHash(Stream source, Stream output, long expected, byte[] buffer,
        CancellationToken cancellation)
    {
        using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        int count;
        long total = 0;
        while ((count = source.Read(buffer, 0, buffer.Length)) != 0)
        {
            cancellation.ThrowIfCancellationRequested();
            total += count;
            if (total > expected) throw new InvalidDataException("文件长度与清单不一致。");
            digest.AppendData(buffer, 0, count);
            output.Write(buffer, 0, count);
        }
        if (total != expected) throw new InvalidDataException("文件不完整。");
        return BitConverter.ToString(digest.GetHashAndReset()).Replace("-", "").ToLowerInvariant();
    }

    private static ZipArchiveEntry NewEntry(ZipArchive zip, string name)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.NoCompression);
        entry.LastWriteTime = new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);
        return entry;
    }

    internal static Index Capture(string source, string destination, Action<int> progress, CancellationToken cancel)
    {
        string root = Path.GetFullPath(source);
        destination = Path.GetFullPath(destination);
        string parent = Path.GetDirectoryName(destination)!;
        BundleInstall.RequireOrdinaryPath(parent);
        if (!destination.EndsWith(".ssclient", StringComparison.OrdinalIgnoreCase) || File.Exists(destination) ||
            Directory.Exists(destination) || File.Exists(destination + ".sha256") ||
            destination.StartsWith(root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("请选择游戏目录之外、尚不存在的 .ssclient 文件。");
        if (Directory.Exists(Path.Combine(root, "BepInEx")) || File.Exists(Path.Combine(root, ".solostone-client")))
            throw new InvalidDataException("不能从已安装插件的副本制作原始版本档案。");
        var files = Inputs(root).OrderBy(f => f, StringComparer.Ordinal).Select(f => new FileInfo(f)).ToArray();
        if (files.Length == 0 || files.Any(f => (f.Attributes & FileAttributes.ReparsePoint) != 0))
            throw new InvalidDataException("未找到普通游戏文件。");
        var pins = Pins();
        if (!pins.Any(pin => pin.Files.All(pair =>
        {
            string path = Path.Combine(root, BundleInstall.RelativeFile(pair.Key));
            if (!File.Exists(path)) return false;
            using var input = File.OpenRead(path);
            return string.Equals(BundleInstall.Hash(input), pair.Value, StringComparison.OrdinalIgnoreCase);
        }))) throw new InvalidDataException("客户端未命中已验证的版本，请检查原始目录。");
        var meta = new Index();
        var buffer = new byte[1024 * 1024];
        string temp = destination + "." + Guid.NewGuid().ToString("N") + ".partial";
        Directory.CreateDirectory(parent);
        try
        {
            using (var archive = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var zip = new ZipArchive(archive, ZipArchiveMode.Create))
            {
                long total = files.Sum(f => f.Length), done = 0;
                foreach (var file in files)
                {
                    string id = file.FullName.Substring(root.TrimEnd(Path.DirectorySeparatorChar).Length + 1)
                        .Replace(Path.DirectorySeparatorChar, '/');
                    if (!Permitted(id)) throw new InvalidDataException("未识别的运行文件。");
                    using var input = File.OpenRead(file.FullName);
                    using var output = NewEntry(zip, "game/" + id).Open();
                    string hash = CopyHash(input, output, file.Length, buffer, cancel);
                    meta.Files.Add(new Item { Path = id, Length = file.Length, Digest = hash });
                    done += file.Length;
                    progress((int)(done * 80 / Math.Max(1, total)));
                }
                meta.Client = Identify(meta).Id;
                using var manifest = NewEntry(zip, "manifest.json").Open();
                new DataContractJsonSerializer(typeof(Index)).WriteObject(manifest, meta);
            }
            cancel.ThrowIfCancellationRequested();
            using (var input = File.OpenRead(temp))
            {
                string value = BundleInstall.Hash(input);
                using var sidecar = new FileStream(destination + ".sha256", FileMode.CreateNew, FileAccess.Write, FileShare.None);
                var bytes = Encoding.ASCII.GetBytes(value + "\n");
                sidecar.Write(bytes, 0, bytes.Length);
            }
            try { File.Move(temp, destination); }
            catch { File.Delete(destination + ".sha256"); throw; }
            progress(100);
            return meta;
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    internal static Index ReadIndex(Stream input)
    {
        var index = (Index)new DataContractJsonSerializer(typeof(Index)).ReadObject(input)!;
        if (index.Schema != 1 || index.Files.Count == 0 || index.Files.Count > 50000 || index.Client != Identify(index).Id)
            throw new InvalidDataException("版本或目录不完整。");
        return index;
    }

    internal static Index Open(string source, string? restore, Action<int> progress, CancellationToken cancel)
    {
        string path = Path.GetFullPath(source);
        if (!path.EndsWith(".ssclient", StringComparison.OrdinalIgnoreCase) || !File.Exists(path + ".sha256") ||
            new FileInfo(path + ".sha256").Length > 100)
            throw new InvalidDataException("请将自己保存的版本文件和同名 .sha256 校验文件放在同一目录。");
        using var archive = File.OpenRead(path);
        string expected = File.ReadAllText(path + ".sha256").Trim();
        if (expected.Length != 64 || !string.Equals(BundleInstall.Hash(archive), expected, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("版本文件摘要不匹配。请核对备份和校验文件。");
        archive.Position = 0;
        progress(25);
        using var zip = new ZipArchive(archive, ZipArchiveMode.Read);
        var manifest = zip.GetEntry("manifest.json");
        if (manifest == null || manifest.Length > 16 * 1024 * 1024 || zip.Entries.Count > 50001)
            throw new InvalidDataException("无效的版本清单。");
        Index index;
        using (var file = manifest.Open()) index = ReadIndex(file);
        if (index.Files.Count != zip.Entries.Count - 1)
            throw new InvalidDataException("版本或目录不完整。");
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in index.Files)
        {
            if (file.Length < 0 || file.Length > 8L * 1024 * 1024 * 1024 || !Permitted(file.Path) ||
                !seen.Add(file.Path) || file.Digest.Length != 64)
                throw new InvalidDataException("版本清单中存在非法文件。");
            BundleInstall.RelativeFile(file.Path);
            var entry = zip.GetEntry("game/" + file.Path);
            if (entry == null || entry.Length != file.Length || ((entry.ExternalAttributes >> 16) & 0xf000) == 0xa000 ||
                (entry.ExternalAttributes & (int)FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("版本中的文件大小或类型不匹配。");
        }
        long total = index.Bytes, done = 0;
        if (total < 1 || total > 64L * 1024 * 1024 * 1024) throw new InvalidDataException("版本数据量异常。");
        string? stage = null;
        if (restore != null)
        {
            restore = Path.GetFullPath(restore);
            if (Directory.Exists(restore) || File.Exists(restore)) throw new IOException("还原目标已存在，不会覆盖。");
            BundleInstall.RequireOrdinaryPath(restore);
            stage = restore + ".staging-" + Guid.NewGuid().ToString("N");
            if (Directory.Exists(stage) || File.Exists(stage)) throw new IOException("还原临时目录已被占用。");
            Directory.CreateDirectory(stage);
        }
        var buffer = new byte[1024 * 1024];
        try
        {
            foreach (var item in index.Files)
            {
                using var input = zip.GetEntry("game/" + item.Path)!.Open();
                Stream output = Stream.Null;
                if (stage != null)
                {
                    string copy = Path.Combine(stage, BundleInstall.RelativeFile(item.Path));
                    Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
                    output = new FileStream(copy, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                }
                using (output)
                {
                    if (CopyHash(input, output, item.Length, buffer, cancel) != item.Digest)
                        throw new InvalidDataException("运行文件摘要不匹配。");
                }
                done += item.Length;
                progress(25 + (int)(done * 75 / total));
            }
            cancel.ThrowIfCancellationRequested();
            if (stage != null) Directory.Move(stage, restore!);
            return index;
        }
        finally
        {
            if (stage != null && Directory.Exists(stage) && Path.GetDirectoryName(stage) == Path.GetDirectoryName(restore))
                Directory.Delete(stage, true);
        }
    }
}
