using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using SoloStone;

static partial class Program
{
    static void MakeUpgradeBundle(string folder, string version)
    {
        Directory.CreateDirectory(folder);
        var payload = new Payload { Schema = 1, BepInExVersion = "fake", DoorstopVersion = "fake", SourceRevision = "test-" + version, Files = new Dictionary<string, string>() };
        foreach (string relative in new[] { "winhttp.dll", "doorstop_config.ini", "client.config", "BepInEx/unstripped_corlib/mscorlib.dll", "BepInEx/core/BepInEx.dll", "BepInEx/core/BepInEx.Preloader.dll", "BepInEx/core/0Harmony.dll", "BepInEx/plugins/SoloStone.Plugin.dll", "BepInEx/plugins/SabberStoneCore.dll" })
        {
            string file = Path.Combine(folder, "payload", relative); Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllText(file, "fake " + version + " " + relative); payload.Files[relative] = Hashes.FileHash(file);
        }
        payload.PluginSha256 = payload.Files["BepInEx/plugins/SoloStone.Plugin.dll"];
        payload.EngineSha256 = payload.Files["BepInEx/plugins/SabberStoneCore.dll"];
        Json.Save(Path.Combine(folder, "payload.json"), payload);
        Json.Save(Path.Combine(folder, "release.json"), new ReleaseInfo { Schema = 1, Version = version, SaveSchema = 18 });
    }

    static void SandboxAccessTests(InstallRecord record, string saves)
    {
        const string owner = "S-1-5-21-1-2-3-1001", other = "S-1-5-21-1-2-3-1002";
        string root = record.Root, path = Path.Combine(root, "state", "appcontainer.access");
        int removed = 0;
        void Recover(string sid, string folder) => SandboxAccessReceipt.Recover(root, sid, folder, _ => removed++);

        Recover(other, saves);
        Check(removed == 0, "no pending grant needs cleanup");
        SandboxAccessReceipt.Begin(record, owner, saves);
        var original = File.ReadAllBytes(path);
        Refuses(() => Recover(other, saves), "another account cannot clear access even with the same save folder");
        Refuses(() => Recover(owner, saves + "-redirected"), "redirected saves cannot clear access");
        try {
            SandboxAccessReceipt.Begin(record, other, saves);
            throw new Exception("second start replaced a pending receipt");
        } catch (IOException) { }
        Check(removed == 0 && File.ReadAllBytes(path).SequenceEqual(original), "refusals preserve the original grant");

        File.WriteAllText(path, record.InstallId);
        Refuses(() => Recover(owner, saves), "installation ID alone cannot authorize cleanup");
        Check(removed == 0 && File.ReadAllText(path) == record.InstallId, "unverified receipt remains pending");
        File.WriteAllBytes(path, original);
        Refuses(() => SandboxAccessReceipt.Recover(root, owner, saves, _ => throw new InvalidOperationException("busy")),
            "cleanup failure is reported");
        Check(File.ReadAllBytes(path).SequenceEqual(original), "failed cleanup can be retried");
        Recover(owner, saves + Path.DirectorySeparatorChar);
        Recover(owner, saves);
        Check(removed == 1 && !File.Exists(path) && OfflineProtection.Selected(record),
            "owner removes the grant once without changing the saved mode");

        SandboxAccessReceipt.Begin(record, owner, saves);
        Recover(owner, saves);
        Check(removed == 2 && !File.Exists(path), "save switch can grant access again for the next game");

        var changed = InstallRecord.Load(root);
        changed.ClientPath += "-other";
        SandboxAccessReceipt.Begin(changed, owner, saves);
        Refuses(() => Recover(owner, saves), "different game folder cannot clear access");
        File.Delete(path);
        changed = InstallRecord.Load(root);
        changed.InstallId = Guid.NewGuid().ToString("N");
        SandboxAccessReceipt.Begin(changed, owner, saves);
        Refuses(() => Recover(owner, saves), "different installation cannot clear access");
        Check(removed == 2 && File.Exists(path), "wrong installation leaves access pending");
        File.Delete(path);
    }

    static void ClientUpgradeTests(string temp)
    {
        // 1. Pure 3-case disk-space classification
        long gb = 1024L * 1024 * 1024;
        var s1 = ClientUpgrade.EvaluateSpace(15 * gb, 20 * gb, 14 * gb, 0);
        Check(s1.Kind == UpgradeSpaceKind.WithRollback && s1.ExtraForRollback == 0 && s1.Shortfall == 0, "space: enough free space gives WithRollback");
        var s2 = ClientUpgrade.EvaluateSpace(15 * gb, 5 * gb, 14 * gb, 11 * gb);
        Check(s2.Kind == UpgradeSpaceKind.WithRollback, "space: existing backup space counts toward WithRollback");
        var s3 = ClientUpgrade.EvaluateSpace(15 * gb, 5 * gb, 14 * gb, 0);
        Check(s3.Kind == UpgradeSpaceKind.NoRollbackOnly && s3.ExtraForRollback == 10 * gb && s3.Shortfall == 0, "space: tight free space gives NoRollbackOnly with exact extra needed");
        var s4 = ClientUpgrade.EvaluateSpace(15 * gb, 1 * gb, 12 * gb, 0);
        Check(s4.Kind == UpgradeSpaceKind.Insufficient && s4.Shortfall == 2 * gb, "space: insufficient even after replacing gives Insufficient with exact shortfall");

        // 2. CLI option parsing for upgrade-client and delete-client-backup
        var oUp = Options.Parse(new[] { "upgrade-client", "--root", Path.Combine(temp, "r"), "--source", Path.Combine(temp, "s"), "--no-rollback", "--accept-warning", "--quiet" });
        Check(oUp.Command == "upgrade-client" && oUp.NoRollback && oUp.AcceptWarning && oUp.Quiet, "options: upgrade-client flags parse");
        var oDel = Options.Parse(new[] { "delete-client-backup", "--root", Path.Combine(temp, "r"), "--quiet" });
        Check(oDel.Command == "delete-client-backup" && oDel.Quiet, "options: delete-client-backup parses");
        Refuses(() => Options.Parse(new[] { "setup", "--no-rollback" }), "options: --no-rollback refused outside upgrade-client");

        var trial = Options.Parse(new[]{"launch","--sandbox"});
        var modded = Options.Parse(new[]{"setup","--modded","--source",temp});
        Check(trial.Sandbox==SandboxIdentity.Trial && modded.Sandbox==SandboxIdentity.Mods
            && trial.Root!=modded.Root && trial.SaveFolder!=modded.SaveFolder && trial.SaveFolder!=Options.Parse(new string[0]).SaveFolder
            && Safety.Within(trial.SaveFolder,trial.Root) && Safety.Within(modded.SaveFolder,modded.Root),"separate copies and saves for both preview modes");
        foreach(var args in new[]{ new[]{"--sandbox","--modded"},
            new[]{"uninstall","--modded","--delete-saves"},new[]{"setup","--sandbox","--root",temp},
            new[]{"setup","--modded","--client",temp},new[]{"update","--sandbox"},new[]{"firewall","--apply","--sandbox"} })
            Refuses(()=>Options.Parse(args),"preview rejects "+string.Join(" ",args));
        if (OperatingSystem.IsWindows()) Refuses(()=>Options.Parse(new[]{"launch","--root",trial.Root}),"normal launch cannot point into sandbox");
        Check(SandboxIdentity.Matches(true,0,true) && !SandboxIdentity.Matches(false,0,true)
            && !SandboxIdentity.Matches(true,1,true) && !SandboxIdentity.Matches(true,0,false),"only the expected container without capabilities qualifies");
        Refuses(()=>SandboxIdentity.Name("invalid"),"profile name requires an install ID");

        // 3. Full 37.0.0 -> 37.2.0 client upgrade with rollback backup, restore, and delete
        string dir = Path.Combine(temp, "client-upgrade");
        string src370 = Path.Combine(dir, "retail-37.0");
        string src372 = Path.Combine(dir, "retail-37.2");
        string root = Path.Combine(dir, "solostone");
        string saves = Path.Combine(dir, "saves");
        string bundle370 = Path.Combine(dir, "bundle-0.5.0");
        string bundle372 = Path.Combine(dir, "bundle-0.6.0");
        Directory.CreateDirectory(saves);
        string saveFile = Path.Combine(saves, "profile.xml");
        File.WriteAllText(saveFile, "<profile>keep-me</profile>");

        var tested370 = FakeClient(src370, "37.0.0");
        var tested372 = FakeClient(src372, "37.2.0");
        MakeUpgradeBundle(bundle370, "0.5.0");
        MakeUpgradeBundle(bundle372, "0.6.0");

        foreach (var flag in new[]{"--sandbox","--modded"}) {
            var preview=Options.Parse(new[]{"setup",flag});
            string location=Path.Combine(dir,"recovery",preview.Sandbox);
            var setup=SetupOf(src370,location,bundle370,tested370,Path.Combine(location,"saves"));
            setup.Sandbox=preview.Sandbox;
            var installed=Installer.Setup(setup);
            void CheckAdvice(Action act,string command) {
                try { act(); }
                catch(InvalidOperationException e) {
                    string expected=command+" "+flag;
                    Check(e.Message.Contains("SoloStone.exe "+expected) && !e.Message.Contains("--root")
                        && Options.Parse(expected.Split(' ')).Root==preview.Root,"preview command for "+expected+": "+e.Message);
                    return;
                }
                throw new Exception("Expected preview guidance for "+command);
            }
            CheckAdvice(()=>Installer.Setup(setup),"recover");
            string finish=null;
            Installer.Recover(location,bundle370,Array.Empty<string>(),setup.SaveRoot,step=>finish=step.Message);
            Check(finish.Contains("SoloStone.exe launch "+flag) && !finish.Contains("--root"),
                "preview recovery keeps the original launch switch");
            Check(Directory.Exists(Path.Combine(installed.Client,"BepInEx","patchers"))
                && Directory.Exists(Path.Combine(installed.Client,"BepInEx","plugins","Custom"))==(flag=="--modded"),
                "recovery prepares plugin folders before the first launch");
            File.WriteAllText(Path.Combine(installed.Client,"client.config"),"damaged");
            string completeRecord=Path.Combine(location,"install.json"), pendingRecord=Path.Combine(location,"install.pending.json");
            File.Move(completeRecord,pendingRecord);
            Directory.CreateDirectory(setup.SaveRoot);
            string save=Path.Combine(setup.SaveRoot,"keep.txt");
            File.WriteAllText(save,"progress");
            var recover=Options.Parse(new[]{"recover",flag});
            recover.Root=location;
            recover.ValidatePreviewRoot();
            RejectsBecause(()=>Installer.Recover(location,bundle370,Array.Empty<string>(),setup.SaveRoot,null),
                "Run SoloStone.exe setup "+flag,"damaged final copy with pending record avoids uninstall/recover loop");
            Check(File.Exists(pendingRecord) && !File.Exists(completeRecord) && File.ReadAllText(save)=="progress"
                && File.ReadAllText(Path.Combine(installed.Client,"client.config"))=="damaged","pending copy and saves stay untouched");
            File.Move(pendingRecord,completeRecord);
            CheckAdvice(()=>Installer.Recover(location,bundle370,Array.Empty<string>(),setup.SaveRoot,null),"uninstall");
            Installer.Uninstall(location,Array.Empty<string>());
            // Before a stage exists, changed source bytes cannot be fixed by retrying the same recovery.
            installed.Files[installed.Files.Keys.First()]=new string('F',64);
            Json.Save(pendingRecord,installed);
            CheckAdvice(()=>Installer.Recover(location,bundle370,Array.Empty<string>(),setup.SaveRoot,null),"uninstall");
            RejectsBecause(()=>Installer.Recover(location,bundle370,Array.Empty<string>(),setup.SaveRoot,null),
                "setup "+flag+" --source "+FirewallPlan.Quote(installed.Source),"changed source gets a fresh setup command");
            string interrupted=Path.Combine(location,"install.pending.json.tmp");
            File.WriteAllText(interrupted,"interrupted rewrite");
            Installer.RemovePartial(location,Array.Empty<string>());
            Check(!File.Exists(pendingRecord) && !File.Exists(interrupted) && File.ReadAllText(save)=="progress",
                "partial preview reset clears interrupted metadata and keeps saves");
            var fresh=Options.Parse(new[]{"setup",flag});
            fresh.Root=location;
            fresh.ValidatePreviewRoot();
            File.WriteAllText(interrupted,"partial record");
            Installer.RemovePartial(location,Array.Empty<string>());
            foreach(string command in new[]{"setup","recover","uninstall"}) {
                var interruptedOptions=Options.Parse(new[]{command,flag});
                interruptedOptions.Root=location;
                RejectsBecause(interruptedOptions.ValidatePreviewRoot,"SoloStone.exe setup "+flag,
                    "an interrupted preview tells "+command+" how to move the folder aside");
            }
            Check(File.ReadAllText(interrupted)=="partial record","uncommitted preview metadata stays untouched");
        }
        var previewRoot=Path.Combine(dir,SandboxIdentity.Mods);
        var previewOptions=SetupOf(src370,previewRoot,bundle370,tested370,Path.Combine(previewRoot,"saves"));
        previewOptions.Sandbox=SandboxIdentity.Mods;
        var made=Installer.Setup(previewOptions);
        var read=InstallRecord.Load(previewRoot);
        SandboxIdentity.CheckCopy(read,SandboxIdentity.Mods,made.InstallId);
        Check(read.Sandbox==SandboxIdentity.Mods && read.Client==Installer.DefaultClient(previewRoot),"preview record round trips");
        var patchers=Path.Combine(read.Client,"BepInEx","patchers");
        var custom=Path.Combine(read.Client,"BepInEx","plugins","Custom");
        Installer.PreparePreviewFolders(read);
        Check(Directory.Exists(patchers) && Directory.Exists(custom),"modded preview prepares both loader folders");
        Directory.Delete(patchers);
        Installer.PreparePreviewFolders(read);
        Check(Directory.Exists(patchers),"relaunch repairs a missing patchers folder before starting BepInEx");
        var trialClient=Path.Combine(dir,"trial-client");
        Installer.PreparePreviewFolders(new InstallRecord { ClientPath=trialClient, Sandbox=SandboxIdentity.Trial });
        Check(Directory.Exists(Path.Combine(trialClient,"BepInEx","patchers"))
            && !Directory.Exists(Path.Combine(trialClient,"BepInEx","plugins","Custom")),
            "unmodded preview prepares patchers without creating the custom plugin folder");
        Refuses(()=>SandboxIdentity.CheckCopy(read,SandboxIdentity.Trial,made.InstallId),"wrong preview mode refused");
        Refuses(()=>SandboxIdentity.CheckCopy(read,SandboxIdentity.Mods,Guid.NewGuid().ToString("N")),"wrong preview ID refused");
        SandboxRefreshProof(dir, previewRoot, previewOptions, read);
        read.ClientPath=src370;
        Refuses(()=>SandboxIdentity.CheckCopy(read,SandboxIdentity.Mods,made.InstallId),"redirected client refused");
        Installer.Uninstall(previewRoot,Array.Empty<string>());
        var initial = Installer.Setup(SetupOf(src370, root, bundle370, tested370, saves));
        Check(initial.ClientVersion == "37.0.0", "upgrade setup: initial 37.0.0 installed");
        var installBytes = File.ReadAllBytes(Path.Combine(root, "install.json"));
        Check(!OfflineProtection.Selected(initial), "legacy installations need no new settings");
        Refuses(()=>OfflineProtection.Change(initial,true,()=>throw new InvalidOperationException("failed check")),
            "failed sandbox verification stops opt-in");
        Check(!OfflineProtection.Selected(initial), "unverified mode is not published");
        string editedConfig=Path.Combine(initial.Client,ConfigRepair.FileName);
        string loader=Path.Combine(initial.Client,"doorstop_config.ini");
        byte[] originalLoader=File.ReadAllBytes(loader);
        File.Delete(editedConfig);
        File.WriteAllText(loader,"changed");
        Refuses(()=>OfflineProtection.Change(initial,true,()=>ConfigRepair.RepairAndVerify(initial,bundle370,null)),
            "repairing a missing config cannot admit a modified loader");
        Check(!OfflineProtection.Selected(initial) && Hashes.FileHash(editedConfig)==initial.Payload.Files[ConfigRepair.FileName],
            "config restored without changing protection after failed payload verification");
        File.WriteAllBytes(loader,originalLoader);
        File.WriteAllText(editedConfig,"tracker before opt-in");
        bool checkedFirst = false;
        OfflineProtection.Change(initial,true,()=>{
            ConfigRepair.RepairAndVerify(initial,bundle370,null);
            checkedFirst = !OfflineProtection.Selected(initial);
        });
        Check(Hashes.FileHash(editedConfig)==initial.Payload.Files[ConfigRepair.FileName]
            && File.ReadAllText(Path.Combine(root,"reports",ConfigRepair.BackupName))=="tracker before opt-in",
            "switching protection repairs and backs up a tracker edit before the first launch");
        Check(checkedFirst && OfflineProtection.Selected(InstallRecord.Load(root)), "verified mode persists after reload");
        SandboxAccessTests(initial, saves);
        Settings.SaveChecks(root,false); Settings.SaveSkipped(root,"0.6.1");
        Check(OfflineProtection.Selected(initial) && installBytes.SequenceEqual(File.ReadAllBytes(Path.Combine(root,"install.json")))
            && File.ReadAllText(saveFile)=="<profile>keep-me</profile>", "normal saves, install metadata and mode survive settings edits");
        Refuses(()=>OfflineProtection.Change(initial,false,()=>throw new FirewallCancelledException()),"declined UAC stops switch");
        Check(OfflineProtection.Selected(initial), "failed firewall verification keeps AppContainer");
        var foreign = new InstallRecord { Root=root, InstallId=Guid.NewGuid().ToString("N") };
        Refuses(()=>OfflineProtection.Selected(foreign), "a different install cannot reuse the protection marker");
        var customRecord = new InstallRecord { Root=root, InstallId=initial.InstallId, Payload=initial.Payload, ClientPath=Path.Combine(dir,"custom") };
        OfflineProtection.CheckFolders(customRecord, saves, Array.Empty<string>());
        OfflineProtection.CheckFolders(customRecord, Path.Combine(root, PublicNames.SavesFolder), Array.Empty<string>());
        foreach (var unsafeSave in new[]{root, Path.GetDirectoryName(root), Path.Combine(root,"state"), Path.Combine(root,"backups"), customRecord.Client})
            Refuses(()=>OfflineProtection.CheckFolders(customRecord,unsafeSave,Array.Empty<string>()),"sandbox cannot write to launcher, backups or code");
        Refuses(()=>OfflineProtection.CheckFolders(initial,Path.Combine(src370,"saves"),Array.Empty<string>()),"sandbox cannot overwrite the source");
        Refuses(()=>OfflineProtection.CheckFolders(customRecord,saves,new[]{saves}),"sandbox cannot write to a registered client");
        var customImage = Path.Combine(customRecord.Client,"Hearthstone.exe");
        SandboxIdentity.CheckInstalledCopy(customRecord,initial.InstallId,customImage);
        Refuses(()=>SandboxIdentity.CheckInstalledCopy(customRecord,foreign.InstallId,customImage), "wrong sandbox identity rejected");
        Refuses(()=>SandboxIdentity.CheckInstalledCopy(customRecord,initial.InstallId,Path.Combine(src370,"Hearthstone.exe")), "wrong image rejected");
        Refuses(()=>OfflineProtection.Change(made,true,()=>{}),"preview copy cannot become a standard installation");

        var same = ClientUpgrade.Plan(root, src370, tested370, null, new NoBindingManifest(), new string[0], saves, new string[0], freeBytesOverride: 40 * gb);
        var window = new LauncherModel();
        window.FinishUpgradeCheck(same);
        Check(same.SameBuild && same.Ready && window.UpgradeStatusText.Contains("Both copies") && window.UpgradeGoText.Contains("Recopy"),
            "same build offers an explicit full refresh for repair and language changes");
        // Plan against 37.2 with plenty of space -> WithRollback
        var planOk = ClientUpgrade.Plan(root, src372, tested372, null, new NoBindingManifest(), new string[0], saves, new string[0], freeBytesOverride: 40 * gb);
        Check(!planOk.SameBuild && planOk.Ready && planOk.Space == UpgradeSpaceKind.WithRollback && planOk.SourceVerdict.Kind == VerdictKind.Allow, "upgrade plan: 37.2 WithRollback ready");

        // Plan with Battle.net running -> blocked with RetryRunning
        var planBusy = ClientUpgrade.Plan(root, src372, tested372, null, new NoBindingManifest(), new string[0], saves, new[] { ClientPolicy.BattleRunning }, freeBytesOverride: 40 * gb);
        Check(!planBusy.Ready && planBusy.RetryRunning, "upgrade plan: running Battle.net blocks with retry");

        // Plan with tight space -> NoRollbackOnly
        var planTight = ClientUpgrade.Plan(root, src372, tested372, null, new NoBindingManifest(), new string[0], saves, new string[0], freeBytesOverride: 100 * 1024 * 1024);
        Check(planTight.Space == UpgradeSpaceKind.NoRollbackOnly || planTight.Space == UpgradeSpaceKind.Insufficient, "upgrade plan: low free space is not WithRollback");

        Refuses(() => ClientUpgrade.Upgrade(new ClientUpgradeOptions {
            Root = root, Source = src372, Bundle = bundle372, SaveRoot = saves,
            Check = Policy(tested372), FreeBytesOverride = 40 * gb
        }), "a standalone client upgrade must use the installed SoloStone release");

        // An interrupted repair left the latest bytes in the copy about to be moved or removed.
        void InterruptBackup(InstallRecord record,string edit) {
            File.WriteAllText(Path.Combine(record.Client,ConfigRepair.FileName),edit);
            Atomic.PublishFault=path=>{ if(Path.GetFileName(path)==ConfigRepair.BackupName) throw new InvalidOperationException("report busy"); };
            try { Refuses(()=>ConfigRepair.RepairAndVerify(record,bundle370,null),"report busy before "+edit); }
            finally { Atomic.PublishFault=null; }
        }
        void CheckBackup(InstallRecord record,string edit) {
            string backup=Path.Combine(record.Root,"reports",ConfigRepair.BackupName);
            Check(File.Exists(backup) && File.ReadAllText(backup)==edit && !File.Exists(backup+".pending"),
                "pending config saved before "+edit);
        }
        InterruptBackup(initial,"client upgrade");
        // Execute 37.0 -> 37.2 upgrade with rollback backup
        var up = ClientUpgrade.Upgrade(new ClientUpgradeOptions {
            Root = root, Source = src372, Bundle = bundle370, SaveRoot = saves,
            Check = Policy(tested372), FreeBytesOverride = 40 * gb
        });
        CheckBackup(initial,"client upgrade");
        Check(up.Record.ClientVersion == "37.2.0" && up.PreviousVersion == "37.0.0" && up.BackupCreated, "upgrade: 37.0 -> 37.2 succeeded with backup");
        Check(up.Record.InstallId == initial.InstallId, "upgrade: preserves installId");
        Check(OfflineProtection.Selected(up.Record), "client upgrade keeps the selected protection");
        Check(FirewallPlan.History(up.Record).Contains(FirewallPlan.Name(initial, Path.Combine(initial.Client,"Hearthstone.exe"))),
            "upgrade retains former rule identities while using AppContainer");
        Check(!up.FirewallUpdateNeeded, "upgrade: identical exe list needs no UAC firewall change");
        Check(ClientVersion.Read(up.Record.Client) == "37.2.0", "upgrade: live copy is now 37.2.0");
        Check(File.ReadAllText(saveFile) == "<profile>keep-me</profile>", "upgrade: saves untouched");
        ClientIdentity.Verify(up.Record.Client, up.Record.IdentityFiles);
        var backupInfo = ClientUpgrade.BackupInfo(root);
        Check(backupInfo != null && backupInfo.ClientVersion == "37.0.0" && Directory.Exists(backupInfo.BackupPath), "upgrade: backup info reports 37.0.0 copy");

        // Roll back client copy from 37.2.0 back to 37.0.0
        InterruptBackup(up.Record,"client rollback");
        var rb = ClientUpgrade.RestoreBackup(root, new string[0]);
        CheckBackup(up.Record,"client rollback");
        Check(OfflineProtection.Selected(rb.Record), "rollback retains protection");
        OfflineProtection.Change(rb.Record,false,()=>{});
        Check(!OfflineProtection.Selected(InstallRecord.Load(root)), "firewall switch persists after reload");
        Check(rb.RestoredVersion == "37.0.0" && rb.ReplacedVersion == "37.2.0", "client rollback: restored 37.0.0");
        Check(ClientVersion.Read(rb.Record.Client) == "37.0.0", "client rollback: live copy is back on 37.0.0");
        Check(ClientUpgrade.BackupInfo(root) == null, "client rollback: backup record cleared after restore");
        ClientIdentity.Verify(rb.Record.Client, rb.Record.IdentityFiles);

        // Upgrade again to 37.2.0 with backup, then DeleteBackup
        var up2 = ClientUpgrade.Upgrade(new ClientUpgradeOptions {
            Root = root, Source = src372, Bundle = bundle370, SaveRoot = saves,
            Check = Policy(tested372), FreeBytesOverride = 40 * gb
        });
        Check(up2.BackupCreated && ClientUpgrade.BackupInfo(root) != null, "upgrade 2: backup recreated");
        long freed = ClientUpgrade.DeleteBackup(root, new string[0]);
        Check(freed > 0 && ClientUpgrade.BackupInfo(root) == null && !Directory.Exists(up2.Record.Backup), "delete backup: removes backup folder and record");

        // 4. Low-disk path (NoRollbackOnly): refuses without AllowNoRollback, succeeds with AllowNoRollback
        string rootLow = Path.Combine(dir, "solostone-low");
        var initialLow = Installer.Setup(SetupOf(src370, rootLow, bundle370, tested370, saves));
        long curBytes = Safety.Tree(initialLow.Client).Sum(p => new FileInfo(p).Length);
        long reqBytes = Installer.SourceFiles(src372).Sum(p => new FileInfo(p).Length) + TargetCheck.Headroom;
        // Pick a freeBytes value that is < reqBytes, yet freeBytes + curBytes >= reqBytes
        long tightFree = reqBytes - Math.Max(1, curBytes / 2);
        Refuses(() => ClientUpgrade.Upgrade(new ClientUpgradeOptions {
            Root = rootLow, Source = src372, Bundle = bundle370, SaveRoot = saves,
            Check = Policy(tested372), AllowNoRollback = false, FreeBytesOverride = tightFree
        }), "low-disk upgrade: refused when AllowNoRollback=false");
        Check(ClientVersion.Read(initialLow.Client) == "37.0.0", "low-disk refusal left 37.0.0 untouched");

        InterruptBackup(initialLow,"low-space upgrade");
        var upLow = ClientUpgrade.Upgrade(new ClientUpgradeOptions {
            Root = rootLow, Source = src372, Bundle = bundle370, SaveRoot = saves,
            Check = Policy(tested372), AllowNoRollback = true, FreeBytesOverride = tightFree
        });
        CheckBackup(initialLow,"low-space upgrade");
        Check(upLow.Record.ClientVersion == "37.2.0" && !upLow.BackupCreated && ClientUpgrade.BackupInfo(rootLow) == null, "low-disk upgrade: succeeded without backup");
        Check(ClientVersion.Read(upLow.Record.Client) == "37.2.0", "low-disk upgrade: live copy is 37.2.0");
        Check(File.ReadAllText(saveFile) == "<profile>keep-me</profile>", "low-disk upgrade: saves untouched");

        // 5. Uninstall removes any remaining client backup copy too
        string rootUn = Path.Combine(dir, "solostone-un");
        Installer.Setup(SetupOf(src370, rootUn, bundle370, tested370, saves));
        var upUn = ClientUpgrade.Upgrade(new ClientUpgradeOptions {
            Root = rootUn, Source = src372, Bundle = bundle370, SaveRoot = saves,
            Check = Policy(tested372), FreeBytesOverride = 40 * gb
        });
        Check(Directory.Exists(upUn.Record.Backup), "uninstall cleanup: backup exists before uninstall");
        InterruptBackup(upUn.Record,"uninstall");
        Installer.Uninstall(rootUn, new string[0]);
        CheckBackup(upUn.Record,"uninstall");
        Check(!Directory.Exists(upUn.Record.Backup), "uninstall cleanup: backup removed with uninstall");

        // 6. LauncherModel UI state for upgrade + delete backup + rollback
        var ops = new FakeLauncherOps();
        ops.Report.ClientBackupVersion = "37.0.0";
        ops.Report.ClientBackupBytes = 14L * gb;
        ops.Report.ClientBackupRestorable = true;
        var model = new LauncherModel();
        var runner = new LauncherRunner(model, ops, a => a());
        runner.Start(CancellationToken.None);
        Check(model.CanUpgradeClient && model.CanDeleteClientBackup && model.CanRollback, "launcher model: enables upgrade, delete backup, and rollback");
        model.OpenUpgrade();
        Check(model.UpgradeOpen && !model.CanPlay, "launcher model: opening upgrade disables Play");
        ops.UpgradePlanResult = new ClientUpgradePlan {
            Source = src372, Target = root, CurrentClientVersion = "37.0.0",
            SourceVerdict = AllowVerdict(), Space = UpgradeSpaceKind.NoRollbackOnly, ExtraBytesForRollback = 8 * gb
        };
        runner.CheckClientUpgrade(src372);
        Check(model.CanRunClientUpgrade && model.UpgradeGoText == Texts.UpgradeClientNoRollback, "launcher model: tight space switches button text to Upgrade without rollback");
        Check(model.UpgradeStatusText.Contains("8.0 GB") && model.UpgradeStatusText.Contains(Texts.UpgradeClientNoRollback), "launcher model: tight space message explains both choices");
        runner.DeleteClientBackup();
        Check(!model.HasClientBackup && !model.CanDeleteClientBackup, "launcher model: delete backup clears backup state");
    }
}
