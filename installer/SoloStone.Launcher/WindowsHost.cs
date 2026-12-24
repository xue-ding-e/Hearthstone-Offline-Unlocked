using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;
using Microsoft.Win32;

namespace SoloStone
{
    internal static class WindowsHost
    {
        internal static bool Elevated => new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
        internal static string SaveRoot => PublicNames.SaveRoot(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
        internal static string[] RegisteredFolders() => WindowsInstallPaths.RegisteredFolders();
        internal static string[] FindClients(bool wizard=false) {
#if SOLOSTONE_TEST_HOOKS
            // A live-test build never looks at the machine's own Hearthstone: the list comes from the test, before any registry or folder read.
            return TestDiscovery.Paths();
#else
            return wizard ? HearthstoneDiscovery.HearthstoneUninstallFolders() : FindInstalledClients();
#endif
        }
        static string[] FindInstalledClients() {
            var paths=new List<string>(RegisteredFolders());
            foreach(string folder in new[]{Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)})
                if(!string.IsNullOrEmpty(folder)) paths.Add(Path.Combine(folder,"Hearthstone"));
            return Discovery.Find(paths);
        }
        internal static string[] IdleFailures(string root=null,bool maintenance=false) {
            var failures=new List<string>();
            // The updater outlives Battle.net by a minute or two; while Battle.net itself runs, "quit Battle.net" is the one thing to say.
            // #492: only Blizzard's own Battle.net.exe / Agent.exe count, and the message names what is being waited for.
            string battle=maintenance?null:BlockingProcess("Battle.net",ClientPolicy.IsBattleNetClientPath,ClientPolicy.BattleRunningFor);
            if(battle!=null) failures.Add(battle);
            else {
                string agent=maintenance?null:BlockingProcess("Agent",ClientPolicy.IsBattleNetAgentPath,ClientPolicy.AgentRunningFor);
                if(agent!=null) failures.Add(agent);
            }
            string copy=null;
            try { if(root!=null) copy=Path.Combine(InstallRecord.Load(root).Client,"Hearthstone.exe"); }
            catch(Exception e) when(e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException) { }
            foreach(var process in Process.GetProcessesByName("Hearthstone")) {
                using(process) {
                    string path=ImagePath(process);
                    string failure=ClientPolicy.RunningGameFailure(path,copy);
                    if(!failures.Contains(failure)) failures.Add(failure);
                }
            }
            if(failures.Count!=0) return failures.ToArray();
            return new string[0];
        }
        // #492: a name match alone matched any Agent.exe on the machine (EaseUS Partition Manager and friends), which
        // read as "Battle.net is still closing" forever. The executable path decides; a path that cannot be read
        // (an elevated process of another account) still blocks, because waiting is the safe side.
        static string BlockingProcess(string name,Func<string,bool> isBattleNet,Func<string,string> message) {
            var processes=Process.GetProcessesByName(name);
            foreach(var process in processes) {
                using(process) {
                    string path=ImagePath(process);
                    if(path!=null && !isBattleNet(path)) continue;
                    if(path==null) return ClientPolicy.UnidentifiedProcess(name,process.Id);
                    return message(path);
                }
            }
            return null;
        }
        // MainModule may be inaccessible for a service. Ask only for image-name access.
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(int rights,bool inherit,int id);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr process,int flags,System.Text.StringBuilder path,ref int length);
        static string ImagePath(Process process) {
            var handle=OpenProcess(0x1000,false,process.Id); // PROCESS_QUERY_LIMITED_INFORMATION
            if(handle==IntPtr.Zero) return null;
            try {
                int length=32768;
                var path=new System.Text.StringBuilder(length);
                return QueryFullProcessImageName(handle,0,path,ref length)?path.ToString():null;
            } finally { SandboxIdentity.CloseHandle(handle); }
        }
        internal static void RequireIdle(string root=null,bool maintenance=false) { foreach(string failure in IdleFailures(root,maintenance)) throw new InvalidOperationException(failure); }
        internal static string[] Executables(InstallRecord record) => Safety.Tree(record.Client)
            .Where(p=>p.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)).OrderBy(p=>p,StringComparer.OrdinalIgnoreCase).ToArray();
        static dynamic Policy() => Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FwPolicy2",true));
        internal static bool HasRules(InstallRecord record) {
            dynamic policy=Policy();
            try {
                foreach(dynamic rule in policy.Rules)
                    if(((string)rule.Name).StartsWith("SoloStone-"+record.InstallId+"-",StringComparison.Ordinal)) return true;
                return false;
            } finally { Marshal.FinalReleaseComObject(policy); }
        }
        static InstallRecord CheckOwnedRules(InstallRecord record) {
            var removal = FirewallPlan.RemovalRecord(record);
            var history = FirewallPlan.History(record);
            dynamic policy=Policy();
            try {
                foreach(dynamic rule in policy.Rules) {
                    string name=(string)rule.Name;
                    if(!name.StartsWith("SoloStone-"+record.InstallId+"-",StringComparison.Ordinal)) continue;
                    string program=Safety.Canonical((string)rule.ApplicationName);
                    string group=(string)rule.Grouping;
                    FirewallPlan.IncludeOwnedRule(removal,history,name,program,group);
                }
                return removal;
            } finally { Marshal.FinalReleaseComObject(policy); }
        }
        internal static void VerifyFirewall(InstallRecord record,string[] executables) => FirewallProtection.Verify(record,executables);
        internal static void Firewall(InstallRecord record,bool apply,Action<string> dryRun=null) {
            // All install/profile reads stay unelevated. Only a fixed System32 command line crosses UAC.
            record=FirewallPlan.VerifiedRecord(record.Root,RegisteredFolders(),apply);
            string[] executables=FirewallPlan.Programs(record);
            if(apply && !new HashSet<string>(executables,StringComparer.OrdinalIgnoreCase).SetEquals(Executables(record)))
                throw new InvalidOperationException("The copied executable list differs from the verified install record. "+InstallRecord.StartOver);
            var removal = CheckOwnedRules(record);
            if (!apply) record = removal;
            // #236: many copied executables need one elevated command per batch, each within cmd's 8191-character limit.
            var starts=FirewallPlan.Elevation(record,apply,Environment.GetFolderPath(Environment.SpecialFolder.System));
            if(dryRun!=null) { foreach(var start in starts) dryRun(FirewallPlan.CommandLine(start)); return; }
            // #236: each batch is its own UAC prompt. A later one can be declined or fail after an earlier one
            // already ran, so the finished count rides along in FirewallBatches and the stop messages say what
            // actually happened instead of claiming nothing was removed. Running the step again re-executes every
            // batch, deletes first, so a part-finished state repairs itself.
            FirewallBatches.Run(starts,apply,start=>{
#if SOLOSTONE_TEST_HOOKS
                // The lab cannot answer a UAC prompt. The same fixed command line goes to the test driver, which runs it elevated.
                if(TestElevation.Active) return TestElevation.Handoff(FirewallPlan.CommandLine(start));
                else
#endif
                { using(var child=Process.Start(start)) { child.WaitForExit(); return child.ExitCode; } }
            });
            if(apply) VerifyFirewall(record,executables);
            else if(HasRules(record)) throw new InvalidOperationException("Some SoloStone firewall rules remain. Uninstall was stopped.");
        }
        // Under the same lease as setup, launch and updates. A denied prompt or
        // failed container check must never leave a weaker mode selected.
        internal static void SetProtection(InstallRecord record, bool appContainer) {
            RequireIdle(record.Root);
            Safety.Destinations(record, RegisteredFolders());
            if (appContainer) {
                WindowsSandbox.CheckHost(record.Root);
                Hashes.Verify(record.Client, record.Files);
                ClientIdentity.Verify(record.Client, record.IdentityFiles);
                SandboxIdentity.CheckInstalledCopy(record, record.InstallId, Path.Combine(record.Client, "Hearthstone.exe"));
                ConfigRepair.RepairAndVerify(record, AppDomain.CurrentDomain.BaseDirectory, null);
                OfflineProtection.Change(record, true, () => WindowsSandbox.VerifyAvailable(record));
                return;
            }
            OfflineProtection.Change(record, false, () => {
                var programs = Executables(record);
                if (!new HashSet<string>(FirewallPlan.Programs(record), StringComparer.OrdinalIgnoreCase).SetEquals(programs))
                    throw new InvalidOperationException("The programs in your client copy changed. Move added programs out or refresh the client copy.");
                try {
                    VerifyFirewall(record, programs);
                    FirewallRegistry.Verify(record, programs);
                } catch (FirewallRulesException) {
                    // Reapplying rules verifies the payload too. Repair a tracker edit before that check.
                    Hashes.Verify(record.Client, record.Files);
                    ClientIdentity.Verify(record.Client, record.IdentityFiles);
                    ConfigRepair.RepairAndVerify(record, AppDomain.CurrentDomain.BaseDirectory, null);
                    Firewall(record, true);
                    FirewallRegistry.Verify(record, programs);
                }
            });
        }

        internal static bool NeedsFirewall(InstallRecord record, bool changed) =>
            !OfflineProtection.Selected(record) && (changed || !HasRules(record));

        // No network from here on: every update request finishes before this method runs.
        internal static int Launch(InstallRecord record,string bundle,UpdateEngine engine,bool acceptWarning,Action<string> progress,string sandbox=null,bool unlocked=false) {
            RequireIdle(record.Root); Safety.Destinations(record,RegisteredFolders());
            engine.RequireReadableJournal(); // Its health report comes right after the plugin confirms. Refuse here, not with a game running.
            try { return RunGame(record,bundle,engine,acceptWarning,progress,sandbox,unlocked); }
            finally { if (sandbox == null) WindowsSandbox.Recover(record.Root); }
        }
        static int RunGame(InstallRecord record,string bundle,UpdateEngine engine,bool acceptWarning,Action<string> progress,string sandbox,bool unlocked) {
            if (unlocked && sandbox != SandboxIdentity.Mods) throw new InvalidOperationException("Direct play needs an isolated installation.");
            string saves=sandbox==null?SaveRoot:Path.Combine(record.Root,PublicNames.SavesFolder);
            if (unlocked) saves=Path.Combine(saves,"unlocked");
            string reports=Path.Combine(record.Root,"reports"); Safety.NoLinks(reports); Directory.CreateDirectory(reports);
            string previous=null,token=null,target=null;
            var used=new HashSet<string>();
            for(;;) {
                record=InstallRecord.Load(record.Root);
                if(record.Sandbox!=sandbox) throw new InvalidOperationException("Use the matching launcher mode for this installation.");
                if(sandbox!=null) SandboxIdentity.CheckCopy(record,sandbox,record.InstallId);
                bool isolated = sandbox != null || OfflineProtection.Selected(record);
                var facts=ClientFacts.Read(record.Client);
                var verdict=ClientGate.Evaluate(facts,TestedClient.Compiled(),new ManifestStore(record.Root,UpdateConfig.Compiled()).Current(),new ReleaseBindingCheck(),IdleFailures(record.Root));
                var current=record;
                string grant=LaunchGate.Admit(record.Root,verdict,facts,record.ReleaseVersion,acceptWarning,()=>engine.BackupNow(current),preview:sandbox!=null);
                if(verdict.Kind==VerdictKind.Warning) progress(verdict.Message);
                Hashes.Verify(record.Client,record.Files);
                ClientIdentity.Verify(record.Client,record.IdentityFiles); // A copy without its own company name would write the key retail uses.
                ConfigRepair.RepairAndVerify(record,bundle,progress);
                if(!isolated) {
                    var programs=Executables(record);
                    if(!new HashSet<string>(FirewallPlan.Programs(record),StringComparer.OrdinalIgnoreCase).SetEquals(programs))
                        throw new InvalidOperationException("The programs in your client copy changed. Move added programs out or refresh the client copy.");
                    VerifyFirewall(record,programs);
                    FirewallRegistry.Verify(record,programs);
                }
                RequireIdle(record.Root);
                string run=Guid.NewGuid().ToString("D");
                foreach(string name in new[]{"plugin-loaded.txt","save-bound.txt","save-bound.txt.tmp"}) {
                    string path=Path.Combine(reports,name); Safety.NoLinks(path); if(File.Exists(path)) File.Delete(path);
                }
                // The plugin's marker side files carry a unique name per write; a crash mid-write can still leave one behind.
                // Only the exact "plugin-loaded.txt.<32-hex GUID>.tmp" shape is ours: a legacy plugin-loaded.txt.tmp or any
                // other lookalike is left alone (MarkerTemps), so cleanup never deletes or chokes on a file it does not own.
                MarkerTemps.RemoveStale(reports);
                LaunchGrant.Write(reports,run,grant,facts.Version,isolated && sandbox == null ? saves : null);
                var start=new ProcessStartInfo(Path.Combine(record.Client,"Hearthstone.exe")) {
                    UseShellExecute=false, WorkingDirectory=record.Client,
                    Arguments="-launch -force-d3d11 -uid "+ClientIdentity.GameUid+" -hs-native-ui-run "+run
                        +" -hs-installer-root "+FirewallPlan.Quote(record.Root)
                        +(!isolated?"":" "+SandboxIdentity.Selector+" "+record.InstallId)
                        +(unlocked?" -hs-unlocked":"")
                        +(previous==null?"":" -hs-profile-previous-run "+previous+" -hs-profile-relaunch-token "+token)
                        +" -logFile "+FirewallPlan.Quote(Path.Combine(reports,"Unity.log"))
                };
                // #197: the log baseline is read before the client starts, so an unchanged log from a previous
                // run never counts as progress during the slow-start extension below.
                var bootLog=ClientLogProgress.Baseline(Path.Combine(reports,"Unity.log"));
                DateTime started=DateTime.UtcNow; progress("Starting SoloStone…");
                Process game;
                try { game=isolated?WindowsSandbox.Start(record,start):Process.Start(start); }
                catch { LaunchGrant.Remove(reports); throw; }
                using(var client=game) {
                    string identity=WindowsIdentity.GetCurrent().Name;
                    bool timedOut;
                    if(!WaitMarker(client,Path.Combine(reports,"plugin-loaded.txt"),lines=>lines.Length>=2 && lines[0]==run && lines[1]==identity,engine.MarkerSeconds(),out timedOut,()=>ClientCheckFile.Holding(reports,run),bootLog)) {
                        // #197: the exit code read before any kill. A killed client reports a meaningless code, which mislabeled timeouts.
                        int? exitCode=client.HasExited?(int?)client.ExitCode:null;
                        if(!client.HasExited) { client.Kill(); client.WaitForExit(); }
                        LaunchGrant.Remove(reports);
                        var outcome=Health.Classify(false,timedOut,timedOut?null:exitCode);
                        bool repairRules=false;
                        string stop=LaunchStop.Message(timedOut,exitCode,code=>ExitMessage(code,reports,run,record,isolated,()=>repairRules=true));
                        stop+=" Last stage: "+StartupStage.Last(reports,run)+".";
                        if((timedOut || exitCode==0 || exitCode==Health.ExitStartupError) && record.ClientVersion=="37.0.0")
                            stop+=" If this repeats, check for a newer Hearthstone build in Battle.net before updating your client copy.";
                        if (sandbox == null && isolated) WindowsSandbox.Recover(record.Root);
                        var health=engine.ReportHealth(outcome,stop);
                        if(health.Restored) throw new UpdateRestoredException(health.Message);
                        if(repairRules) throw new FirewallRulesException(string.IsNullOrEmpty(health.Message)?stop:health.Message);
                        if(!string.IsNullOrEmpty(health.Message)) throw new InvalidOperationException(health.Message);
                        throw new InvalidOperationException(stop);
                    }
                    LaunchGrant.Remove(reports);
                    engine.ReportHealth(HealthOutcome.Confirmed,null);
                    engine.ClearNote();
                    bool unused;
                    if(previous!=null && !WaitMarker(client,Path.Combine(reports,"save-bound.txt"),
                        lines=>lines.Contains("schema=1") && lines.Contains("runId="+run) && lines.Contains("slotId="+target)
                            && lines.Any(line=>Safety.Same(line,"profilePath="+(target=="legacy" ? Path.Combine(saves,"profile.xml")
                                : Path.Combine(saves,"profiles",target,"profile.xml")))),Health.FirstStartSeconds,out unused)) {
                        if(!client.HasExited) { client.Kill(); client.WaitForExit(); }
                        throw new InvalidOperationException("The selected save was not confirmed. SoloStone was stopped; saves were preserved.");
                    }
                    progress("SoloStone is running. Quit from the game to close this launcher.");
                    client.WaitForExit();
                    // 46 = Health.ExitSaveSwitch: the game quits with this code when the player picks another save in its save selector
                    // (NativeProfileSelector). The launcher reads the switch request and starts the game again for that save instead of treating
                    // the exit as a failure.
                    if(client.ExitCode==46) {
                        string request=Path.Combine(saves,"profile-switch.xml");
                        token=Relaunch.Read(request,run,started,out target);
                        if(!used.Add(token)) throw new InvalidOperationException("A save-switch token was reused. Start SoloStone again.");
                        // The next game needs a fresh grant even for the same installation.
                        if (sandbox == null && isolated) WindowsSandbox.Recover(record.Root);
                        previous=run; continue;
                    }
                    if(client.ExitCode!=0) throw new InvalidOperationException(ExitMessage(client.ExitCode,reports,run,record,isolated));
                    return 0;
                }
            }
        }
        // log: the client's own log beside the marker, baselined before launch. Only plugin-loaded.txt gets it
        // (#review): a save switch on an already-loaded client must still fail within its plain window, not the
        // slow-start cap, however busy the log stays.
        static bool WaitMarker(Process client,string path,Func<string[],bool> validate,int seconds,out bool timedOut,Func<bool> holding=null,ClientLogProgress log=null) {
            Func<LaunchWait.Poll> poll=()=>{
                if(client.HasExited) return LaunchWait.Poll.Exited;
                Safety.NoLinks(path);
                if(File.Exists(path)) {
                    if(new FileInfo(path).Length>8192) return LaunchWait.Poll.Bad;
                    try { if(validate(File.ReadAllLines(path))) return LaunchWait.Poll.Ready; } catch(IOException) {}
                }
                return LaunchWait.Poll.Waiting;
            };
            // #197: monotonic elapsed (a Stopwatch), never the wall clock, so a system clock jump cannot
            // shorten or extend the deadline, the hold window or the slow-start cap.
            var clock=Stopwatch.StartNew();
            Func<bool> progressing=log==null?null:new Func<bool>(log.Advanced);
            return LaunchWait.Wait(poll,holding,progressing,seconds,Health.ChecksWaitSeconds,Health.SlowStartSeconds,Health.SlowQuietSeconds,
                ()=>clock.ElapsedMilliseconds,ms=>Thread.Sleep(ms),out timedOut);
        }
        static string ExitMessage(int code,string reports,string run,InstallRecord record,bool isolated,Action repairable=null) {
            switch(code) {
                case Health.ExitFirewallRefused: return !isolated ? FirewallRefused(record,repairable) : "The game could not confirm the requested Windows sandbox.";
                case 40: return "The plugin rejected this installation. Open SoloStone again.";
                case 41: return "The game could not confirm offline isolation and stopped. Check VPNs and virtual network adapters before trying again.";
                case 42: return Messages.ClientBlocked(ClientCheckFile.BlockDetail(reports,run));
                case Health.ExitSetupFailed: return "The game could not prepare its files or saves and stopped. Check available space on this drive, then try again. Your saves were not changed.";
                case Health.ExitStartupError: return "The game stopped while the offline plugin was starting. The log is in the client's BepInEx folder.";
                case Health.ExitRefused: return "The game refused this launch. Start it from the SoloStone launcher. If this repeats: "+InstallRecord.StartOver;
                default: return "The game stopped (exit "+code+"). Your installation and saves were kept.";
            }
        }
        // The game ran the registry check the launcher ran just before it started, and refused (exit 47). Run it again for the reason:
        // it names the adapter or rule at fault, as the plugin's log does.
        static string FirewallRefused(InstallRecord record,Action repairable) {
            try { FirewallRegistry.Verify(record,Executables(record)); return Messages.FirewallRefused(null); }
            catch(InvalidOperationException e) {
                if(e is FirewallRulesException) repairable?.Invoke();
                return Messages.FirewallRefused(e.Message);
            }
        }
    }
    // Windows side of the update engine. Runs only the staged launcher's offline check; it opens no network itself.
    internal sealed class WindowsUpdateHost : IUpdateHost
    {
        public string SaveRoot { get; }
        public string IdleProblem() => WindowsHost.IdleFailures(installRoot).FirstOrDefault();
        public IEnumerable<string> RegisteredFolders() => WindowsHost.RegisteredFolders();
        internal static bool HandedOff;
        internal static string OwnFolder => AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
        public bool RunningFrom(string folder) => PhysicalPaths.SameFolder(OwnFolder,folder);
        readonly string installRoot;
        internal WindowsUpdateHost(string root,string saves=null) { installRoot=root; SaveRoot=saves??WindowsHost.SaveRoot; }
        void HandOff(string exe,string command,string version,string source=null,bool acceptWarning=false) {
            // It shows its own window and holds the instance, so a re-click while it runs does nothing but raise that window.
            var start=new ProcessStartInfo(exe,Options.HelperArguments(command,installRoot,version,Process.GetCurrentProcess().Id,source,acceptWarning)) { UseShellExecute=false, WorkingDirectory=Path.GetDirectoryName(exe) };
            Process.Start(start).Dispose();
            HandedOff=true;
        }
        public void HandOffSwap(string stagedApp,string version,string source=null,bool acceptWarning=false) => HandOff(Path.Combine(stagedApp,"SoloStone.exe"),"finish-swap",version,source,source!=null && acceptWarning);
        public void HandOffUndo(string helperFolder) => HandOff(Path.Combine(helperFolder,"SoloStone.exe"),"finish-undo",null);
        public Verdict CheckStaged(string stagedApp,string root,string source=null,bool prepared=false) {
            var start=new ProcessStartInfo(Path.Combine(stagedApp,"SoloStone.exe"),"check-client --root "+FirewallPlan.Quote(root)+" --json"+(source==null?"":" --source "+FirewallPlan.Quote(source))+(prepared?" --prepared":"")) {
                UseShellExecute=false, CreateNoWindow=true, RedirectStandardOutput=true, RedirectStandardError=true, WorkingDirectory=stagedApp };
            using(var child=Process.Start(start)) {
                var output=child.StandardOutput.ReadToEndAsync(); var errors=child.StandardError.ReadToEndAsync();
                if(!child.WaitForExit(120000)) { child.Kill(); throw new IOException("The new version's client check did not finish."); }
                child.WaitForExit();
                // A launcher that starts and crashes is broken. One that ran but printed nothing readable says nothing, so retry.
                if(child.ExitCode!=0) return ClientPolicy.Blocked("The new version's launcher failed its client check (exit "+child.ExitCode+").");
                var verdict=Verdict.TryParse(output.Result);
                if(verdict==null) throw new IOException("The new version's client check printed no result.");
                return verdict;
            }
        }
    }
}
