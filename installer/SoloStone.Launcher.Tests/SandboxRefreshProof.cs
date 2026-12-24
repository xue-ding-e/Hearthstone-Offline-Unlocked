using System;
using System.IO;
using System.Linq;
using SoloStone;

static partial class Program
{
    static void SandboxRefreshProof(string dir, string root, SetupOptions options, InstallRecord prior)
    {
        Check(Options.KitRoot(Path.Combine(dir, "app")) == Path.Combine(dir, "work", SandboxIdentity.Mods),
            "private kit is isolated on its own volume");
        Check(Options.Parse(new[] { "launch", "--unlocked", "--modded" }).Unlocked, "quick play enabled explicitly");
        Check(!Options.Parse(new[] { "launch", "--modded" }).Unlocked, "original progress mode stays independent");
        Refuses(() => Options.Parse(new[] { "launch", "--unlocked" }), "no direct play outside sandbox");
        Refuses(() => Options.Parse(new[] { "setup", "--modded", "--unlocked" }), "setup cannot select a profile");
        Refuses(() => Options.Parse(new[] { "launch", "--modded", "--unlocked", "--unlocked" }), "no conflicting duplicate selectors");
        Refuses(() => Options.KitRoot(Path.Combine(dir, "other")), "wrong private launcher directory");
        Refuses(() => Options.Parse(new[] { "setup", "--private-kit", "--modded" }), "private setup needs exact source");
        Refuses(() => Options.Parse(new[] { "uninstall", "--private-kit", "--modded" }), "private kit cannot uninstall personal copies");
        Refuses(() => Options.Parse(new[] { "launch", "--private-kit", "--sandbox" }), "private kit cannot access trial copy");
        Refuses(() => Options.Parse(new[] { "launch", "--private-kit", "--modded", "--root", dir }), "no custom root");
        Refuses(() => Options.Parse(new[] { "refresh-sandbox" }), "ordinary installation has no local refresh");
        Refuses(() => Options.Parse(new[] { "refresh-sandbox", "--sandbox" }), "trial preview cannot be refreshed");
        Check(Options.Parse(new[] { "refresh-sandbox", "--modded" }).Sandbox == SandboxIdentity.Mods,
            "refresh restricted to modded copies");
        string app = Path.Combine(dir, "new-offline-runtime");
        MakeUpgradeBundle(app, "2.0.1");
        var oldFiles = prior.Payload.Files;
        var next = Json.Read<Payload>(Path.Combine(app, "payload.json"));
        Json.Save(Path.Combine(app, "release.json"), new ReleaseInfo { Schema = 1, Version = "2.0.1",
            SourceRevision = next.SourceRevision, SaveSchema = 18 });
        bool Refresh() => SandboxRefresh.Apply(root, app, Array.Empty<string>(), options.Check);
        Refuses(() => Refresh(), "different loader files cannot be swapped");
        const string engine = "BepInEx/plugins/SabberStoneCore.dll";
        foreach (var row in oldFiles.Where(row => row.Key != PublicNames.PluginPayloadPath && row.Key != engine))
        {
            File.Copy(Safety.Child(prior.Client, row.Key), Safety.Child(Path.Combine(app, "payload"), row.Key), true);
            next.Files[row.Key] = row.Value;
        }
        Json.Save(Path.Combine(app, "payload.json"), next);
        string saves = Path.Combine(root, "saves");
        Directory.CreateDirectory(saves);
        string save = Path.Combine(saves, "keep.txt");
        File.WriteAllText(save, "local profile");
        string custom = Path.Combine(prior.Client, "BepInEx", "plugins", "Custom", "user-mod.txt");
        File.WriteAllText(custom, "custom");
        const string helper = "Hearthstone_Data/Browser/Helper.exe";
        string browser = Safety.Child(prior.Client, helper);
        Directory.CreateDirectory(Path.GetDirectoryName(browser));
        File.WriteAllText(browser, "original helper");
        prior.Files.Add(helper, Hashes.FileHash(browser));
        Json.Save(Path.Combine(root, "install.json"), prior);
        File.WriteAllText(browser, "changed helper");
        Refuses(() => Refresh(), "additional game executables verified before refresh");
        File.WriteAllText(browser, "original helper");
        var backup = Hashes.FileHash(Path.Combine(root, "install.json"));
        Refuses(() => SandboxRefresh.Apply(root, app, Array.Empty<string>(), _ => new Verdict { KindName = "Warning" }),
            "unverified build refused");
        string path = Path.Combine(root, "install.json");
        byte[] original = File.ReadAllBytes(path);
        var broken = InstallRecord.Load(root);
        broken.Payload.PluginSha256 = new string('0', 64);
        Json.Save(path, broken);
        Refuses(() => Refresh(), "mismatched prior manifest refused");
        File.WriteAllBytes(path, original);
        broken = InstallRecord.Load(root);
        broken.ClientVersion = "0.0.0.0";
        Json.Save(path, broken);
        Refuses(() => Refresh(), "different recorded game refused");
        File.WriteAllBytes(path, original);
        string plugin = Safety.Child(prior.Client, PublicNames.PluginPayloadPath);
        byte[] previous = File.ReadAllBytes(plugin);
        File.Copy(Safety.Child(Path.Combine(app, "payload"), PublicNames.PluginPayloadPath), plugin, true);
        Refuses(() => Refresh(), "no partial refresh without the original backup");
        File.WriteAllBytes(plugin, previous);
        prior.Payload.Verify(prior.Client);
        var fault = Atomic.PublishFault;
        try
        {
            Atomic.PublishFault = path => { if (Safety.Same(path, plugin)) throw new InvalidOperationException("simulated locked plugin"); };
            Refuses(() => Refresh(), "interrupted runtime transaction");
        }
        finally { Atomic.PublishFault = fault; }
        Check(Hashes.FileHash(Path.Combine(root, "install.json")) == backup, "refused transaction kept manifest");
        prior.Payload.Verify(prior.Client);
        // Crash between writing the first assembly and publishing the installation record.
        File.Copy(Safety.Child(Path.Combine(app, "payload"), engine), Safety.Child(prior.Client, engine), true);
        Check(Refresh() && !Refresh(), "partial runtime swap resumes and then becomes idempotent");
        var current = InstallRecord.Load(root);
        current.Payload.Verify(current.Client);
        Check(current.ReleaseVersion == "2.0.1" && current.InstallId == prior.InstallId &&
            Hashes.SameSet(current.Files, prior.Files) && Hashes.SameSet(current.IdentityFiles, prior.IdentityFiles) &&
            File.ReadAllText(save) == "local profile" && File.ReadAllText(custom) == "custom",
            "sandbox refresh preserves game identity, save and custom plugins");
        Console.WriteLine("PASS Mods runtime update: ownership, rollback, restart, no game recopy or save changes");
    }
}
