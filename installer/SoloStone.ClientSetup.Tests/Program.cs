using System.IO.Compression;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text;
using SoloStone.ClientSetup;

static void Check(bool value, string problem)
{
    if (!value) throw new InvalidDataException(problem);
}

using (var feed = new MemoryStream(Encoding.UTF8.GetBytes("""
    [{"tag_name":"platform-v0.9.0-preview.12","draft":false,"prerelease":true},
     {"tag_name":"platform-v0.9.0-preview.2","draft":false,"prerelease":true},
     {"tag_name":"platform-v1.0.0","draft":true,"prerelease":false},
     {"tag_name":"v9.9.9","draft":false,"prerelease":false},
     {"tag_name":"platform-v999.1.0/url","draft":false,"prerelease":false}]
    """)))
{
    Check(ReleaseNotice.Latest(feed, "platform-v0.9.0-preview.5") == "platform-v0.9.0-preview.12",
        "release numbers are compared numerically and drafts excluded");
    feed.Position = 0;
    Check(ReleaseNotice.Latest(feed, "platform-v0.8.0") == null, "stable releases ignore previews and foreign tags");
    Check(ReleaseNotice.Parse("platform-v0.9.0") > ReleaseNotice.Parse("platform-v0.9.0-preview.999"),
        "final release must follow all previews");
    Console.WriteLine("PASS offline update metadata, draft and channel boundaries");
}

static MemoryStream Package(params string[] additional)
{
    var stream = new MemoryStream();
    using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, true))
    {
        foreach (string name in new[] { "player/SoloStone.MatchLab.exe", "player/LICENSE", "player/NOTICE" }.Concat(additional))
        {
            using var writer = new StreamWriter(archive.CreateEntry(name).Open());
            writer.Write("test contents " + name);
        }
    }
    stream.Position = 0;
    return stream;
}

static Stream Resource(string exe, string name = QuickProfile.SandboxResource)
{
    // Inspect the actual installer even on Linux. Do not load or execute an unverified program.
    using var file = File.OpenRead(exe);
    using var pe = new PEReader(file);
    var reader = pe.GetMetadataReader();
    var resource = reader.ManifestResources.Select(reader.GetManifestResource)
        .Single(entry => reader.GetString(entry.Name) == name && entry.Implementation.IsNil);
    int address = checked(pe.PEHeaders.CorHeader!.ResourcesDirectory.RelativeVirtualAddress + (int)resource.Offset);
    var bytes = pe.GetSectionData(address).GetReader();
    int length = bytes.ReadInt32();
    Check(length > 0 && length <= bytes.RemainingBytes, "bad embedded length");
    return new MemoryStream(bytes.ReadBytes(length), false);
}

var temp = Directory.CreateTempSubdirectory("solostone-setup-tests-");
try
{
    string root = Path.Combine(temp.FullName, "client");
    string Install(Stream input, CancellationToken token = default, bool sandbox = false)
    {
        input.Position = 0;
        return BundleInstall.Install(input, root, sandbox, _ => { }, token);
    }
    using var valid = Package("TESTER-START.md", "02-Player.cmd");
    string first = Install(valid);
    Check(File.Exists(first) && Install(valid) == first, "expected idempotent per-user install");
    string saved = Path.Combine(temp.FullName, "saved-deck");
    File.WriteAllText(saved, "untouched");
    File.WriteAllText(first, "damage");
    string repaired = Install(valid);
    Check(repaired == first && File.ReadAllText(repaired).StartsWith("test contents", StringComparison.Ordinal),
        "repair failed");
    Check(Directory.GetDirectories(root, "*.replaced-*").Length == 1, "repair lost previous version");
    foreach (var bad in new[] { "../escape", "player/../escape", "player/X:stream", "player/CON.txt", "player/space. ",
        "Player/NOTICE", "player/notice", "player/\\other", "platform/SoloStone.Platform.dll", "app/SoloStone.exe" })
    {
        using var package = Package(bad);
        try { Install(package); throw new Exception("rejected path admitted"); }
        catch (InvalidDataException) { }
    }
    using var other = Package("player/second.txt");
    using var stopped = new CancellationTokenSource();
    stopped.Cancel();
    try { Install(other, stopped.Token); throw new Exception("cancelled installation committed"); }
    catch (OperationCanceledException) { }
    Check(File.Exists(first) && !Directory.GetDirectories(root, ".install-*").Any() &&
        File.ReadAllText(saved) == "untouched", "user data changed or residual staging directory");
    Console.WriteLine("PASS installer repeat, recovery, boundaries, cancellation and data isolation");
    foreach (string allowed in new[] { "Hearthstone.exe", "Hearthstone_Data/Managed/Assembly-CSharp.dll",
        "Data/Win/asset_manifest.unity3d", "Strings/zhCN/GAMEPLAY.txt", "Hearthstone_Data/app.info" })
        Check(ClientArchive.Permitted(allowed), "required runtime input excluded");
    foreach (string denied in new[] { ".product.db", ".patch.result", "Launcher.db", "Hearthstone Beta Launcher.exe",
        "Data/indices/test.index", "Data/hsb/data.001", "Logs/output.log", "BepInEx/plugins/local.dll",
        "Hearthstone_Data/Managed/config.json", "Hearthstone_Data/../secret", "Data/Win/../profile.unity3d",
        "Hearthstone_Data/BlizzardBrowser/User Data/Default/Cookies", "saves/profile.xml", "Custom/Plugin.dll" })
        Check(!ClientArchive.Permitted(denied), "unexpected private or launcher input");
    string invalid = Path.Combine(temp.FullName, "untrusted.ssclient");
    try { ClientArchive.Capture(root, invalid, _ => { }, default); throw new Exception("non-game accepted"); }
    catch (InvalidDataException) { }
    Check(!File.Exists(invalid), "rejected input left an archive");
    File.WriteAllText(invalid, "not an archive");
    File.WriteAllText(invalid + ".sha256", new string('0', 64));
    string restore = Path.Combine(temp.FullName, "restore");
    try { ClientArchive.Open(invalid, restore, _ => { }, default); throw new Exception("bad archive accepted"); }
    catch (InvalidDataException) { }
    Check(!Directory.Exists(restore), "rejected archive left a restore directory");
    Console.WriteLine("PASS archive path policy, unknown version and invalid digest refused");
    var host = new System.Net.IPAddress(new byte[] { 192, 168, 1, 20 });
    var target = QuickProfile.Parse($"{host}:17890");
    Check(QuickProfile.Arguments("--create", target) == $"--create {host} 17890" &&
        QuickProfile.Arguments("--connect", target) == $"--connect {host} 17890" &&
        QuickProfile.Arguments("--linked", target) == $"--linked {host} 17890", "wrong quick-start command");
    foreach (var text in new[] { "0.0.0.0:17890", "8.8.8.8:80", $"{host}:0", "172.32.1.2:1",
        "127.1:17890", $"{host}:17890 --open", "1.2.3.4:80", "127.0.0.1:65536" })
    {
        try { QuickProfile.Parse(text); throw new Exception("invalid endpoint passed"); }
        catch (InvalidDataException) { }
    }
    var nearby = Directory.CreateDirectory(Path.Combine(temp.FullName, "personal-input"));
    string personal = Path.Combine(nearby.FullName, "version.ssclient");
    File.WriteAllText(personal, "not trusted");
    Check(QuickProfile.Nearby(nearby.FullName) == null, "unpaired backup");
    File.WriteAllText(personal + ".sha256", "placeholder");
    Check(QuickProfile.Nearby(nearby.FullName) == personal, "paired local input not discovered");
    File.WriteAllText(personal + ".ssclient", "");
    File.WriteAllText(personal + ".ssclient.sha256", "");
    Check(QuickProfile.Nearby(nearby.FullName) == null, "ambiguous game backup");
    Check(QuickProfile.TargetArguments("--linked", target, "play.example.org") == "--linked --secure-site play.example.org"
        && QuickProfile.TargetArguments("--create", target, null) == QuickProfile.Arguments("--create", target),
        "tester endpoint selection must preserve old private modes");
    foreach (string invalidHost in new[] { "https://play.example.org", "play.example.org extra", "play.example.org/other", "127.0.0.1" })
    {
        try { QuickProfile.TargetArguments("--linked", target, invalidHost); throw new InvalidDataException("untrusted target accepted"); }
        catch (InvalidDataException e) when (e.Message != "untrusted target accepted") { }
    }
    Console.WriteLine("PASS private endpoint selection, safe role arguments and personal input detection");
    await DownloadChecks.Run(temp.FullName);
    if (args is ["--bootstrap", var bootstrapExe, var launcherFile, var tag, var origin])
    {
        using var reader = new StreamReader(Resource(bootstrapExe, "SoloStone.Download.txt"));
        var plan = new VerifiedDownload(await reader.ReadToEndAsync());
        using var file = File.OpenRead(launcherFile);
        Check(plan.Version == tag && plan.Length == file.Length && plan.Digest == BundleInstall.Hash(file) &&
            plan.Source.IsLoopback == origin.StartsWith("127.0.0.1:") && plan.Source.Authority == origin,
            "bootstrap metadata does not match the release");
        Console.WriteLine("PASS version-pinned automatic download plan and full package identity");
    }
    else if (args is [var quick, var playerFile, var sandboxFile, var endpoint])
    {
        using var settings = Resource(quick, QuickProfile.EndpointResource);
        Check(QuickProfile.Read(settings).ToString() == endpoint, "package targets the wrong realm");
        foreach (var (slot, file, offline) in new[] { (QuickProfile.PlayerResource, playerFile, false),
            (QuickProfile.SandboxResource, sandboxFile, true) })
        {
            using var original = File.OpenRead(file);
            using var embedded = Resource(quick, slot);
            Check(BundleInstall.Hash(original) == BundleInstall.Hash(embedded), "quick start payload mismatch");
            string program = Install(embedded, sandbox: offline);
            Check(File.Exists(program) && Install(embedded, sandbox: offline) == program, "combined restart failed");
        }
        using var player = Resource(quick, QuickProfile.PlayerResource);
        using var drill = Resource(quick, QuickProfile.PracticeResource);
        string practiceRoot = Path.Combine(temp.FullName, "drills");
        string Fresh()
        {
            player.Position = drill.Position = 0;
            return BundleInstall.Install(player, practiceRoot, false, _ => { }, default, drill);
        }
        string practice = Fresh();
        Check(File.Exists(practice) && Path.GetFileName(practice) == "SoloStone.LocalPlay.exe" &&
            File.Exists(Path.Combine(Path.GetDirectoryName(practice)!, "SoloStone.MatchLab.exe")) &&
            File.Exists(Path.Combine(Path.GetDirectoryName(practice)!, "SoloStone.Server.Host.dll")) &&
            !File.Exists(Path.Combine(Path.GetDirectoryName(practice)!, "SoloStone.Platform.dll")) && Fresh() == practice,
            "practice runtime failed to share the desktop files");
        player.Position = 0;
        using var malformed = Package("player/extra.dll");
        try { BundleInstall.Install(player, practiceRoot, false, _ => { }, default, malformed); throw new Exception("foreign practice files"); }
        catch (InvalidDataException) { }
        Console.WriteLine("PASS one-click launcher: two ZIPs, offline practice components, repeated setup, endpoint pinned");
    }
    else if (args is [var exe, var archivePath])
    {
        using var expected = File.OpenRead(archivePath);
        using var resource = Resource(exe);
        Check(BundleInstall.Hash(expected) == BundleInstall.Hash(resource), "embedded ZIP differs from package");
        bool sandbox = Path.GetFileName(exe).Contains("Sandbox", StringComparison.Ordinal);
        string installed = Install(resource, sandbox: sandbox);
        Check(File.Exists(installed) && Install(resource, sandbox: sandbox) == installed, "embedded installation failed");
        Console.WriteLine("PASS package embedded verbatim and installed twice: " + Path.GetFileName(exe));
    }
    else Check(args.Length == 0, "expected SETUP_EXE INPUT_ZIP");
}
finally { temp.Delete(true); }
