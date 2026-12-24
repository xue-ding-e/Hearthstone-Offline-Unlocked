using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Xml;
using Microsoft.Win32.SafeHandles;

// Launcher-side companions to Core.cs. Not compiled into the plugin.
namespace SoloStone
{
    public static class Json
    {
        public static T Read<T>(string path) {
            Safety.NoLinks(path);
            if (new FileInfo(path).Length > 1024 * 1024) throw new InvalidOperationException("Installation metadata is too large. "+InstallRecord.DamagedStep);
            return JsonBytes.Parse<T>(File.ReadAllBytes(path));
        }
        public static void Save<T>(string path, T value) {
            Safety.NoLinks(path); Safety.NoLinks(path + ".tmp");
            using (var stream = new FileStream(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None)) { byte[] bytes = JsonBytes.ToBytes(value); stream.Write(bytes,0,bytes.Length); }
            if (File.Exists(path)) File.Replace(path + ".tmp", path, null); else File.Move(path + ".tmp",path);
        }
    }
    public static class Discovery
    {
        public static string[] UninstallEntries(IEnumerable<(string Key, string Name, string Location)> entries) => Find(entries
            .Where(e=>string.Equals(e.Key,"Hearthstone",StringComparison.OrdinalIgnoreCase) || string.Equals(e.Name,"Hearthstone",StringComparison.OrdinalIgnoreCase))
            .Select(e=>e.Location));
        public static string Prefill(string current, string[] found) => current.Length==0 && found.Length>0 ? found[0] : current;
        public static string[] Find(IEnumerable<string> candidates) {
            var found=new List<string>();
            foreach(string value in candidates.Where(p=>!string.IsNullOrWhiteSpace(p))) {
                try { string path=Safety.Canonical(value); Safety.NoLinks(path);
                    if (File.Exists(Path.Combine(path,"Hearthstone.exe")) && !found.Any(p=>Safety.Same(path,p))) found.Add(path);
                } catch(InvalidOperationException) {} catch(IOException) {} catch(UnauthorizedAccessException) {}
            }
            return found.ToArray();
        }
    }
    public static partial class FirewallPlan
    {
        // Keep only the names derived from verified executable lists. An old
        // rule may stay in place across an AppContainer upgrade. Never recreate
        // an old rule, or accept an arbitrary path just because its prefix fits.
        static string HistoryPath(InstallRecord record) => Path.Combine(record.Root, "state", "firewall-" + record.InstallId + ".json");
        internal static HashSet<string> History(InstallRecord record) {
            var path = HistoryPath(record);
            Safety.NoLinks(path);
            return new HashSet<string>(File.Exists(path) ? Json.Read<string[]>(path) : Array.Empty<string>(), StringComparer.Ordinal);
        }
        internal static void RememberPrograms(InstallRecord record) {
            var history = History(record);
            int before = history.Count;
            foreach (var program in Programs(record)) history.Add(Name(record, program));
            if (before == history.Count) return;
            var path = HistoryPath(record);
            Safety.NoLinks(path + ".tmp");
            if (File.Exists(path + ".tmp")) ConfigRepair.RequireSingleLink(path + ".tmp");
            Atomic.Save(path, history.OrderBy(name => name, StringComparer.Ordinal).ToArray());
        }
        // Only a matching rule read from Windows can add a former target to
        // the removal plan. The normal command builder validates it again.
        internal static InstallRecord RemovalRecord(InstallRecord record) => new InstallRecord {
            Root = record.Root, ClientPath = record.Client, InstallId = record.InstallId,
            Files = new Dictionary<string, string>(record.Files, StringComparer.OrdinalIgnoreCase)
        };
        internal static void IncludeOwnedRule(InstallRecord removal, HashSet<string> history, string name, string program, string group) {
            if (history.Contains(name) && name == Name(removal, program)
                && Safety.Within(program, removal.Client) && program.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                && program.Length > removal.Client.Length + 1 && (string.IsNullOrEmpty(group) || group == "SoloStone")) {
                string relative = program.Substring(removal.Client.Length + 1).Replace(Path.DirectorySeparatorChar, '/');
                CmdQuote(relative);
                if (Safety.Same(Safety.Child(removal.Client, relative), program)) removal.Files[relative] = "";
            }
            CheckOwnedRule(removal, name, program, group);
        }

        // cmd.exe stops reading at 8191 characters, so a plan for many copied executables is split into
        // batches (#236), each its own elevated command. Never execute a truncated security plan.
        public const int CommandLimit=8191;
        public static ProcessStartInfo[] Elevation(InstallRecord record,bool apply,string systemDirectory) {
            CmdQuote(systemDirectory);
            systemDirectory=Safety.Canonical(systemDirectory);
            if(!string.Equals(Path.GetFileName(systemDirectory),"System32",StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Windows System32 directory is required for firewall changes.");
            string cmdPath=Path.Combine(systemDirectory,"cmd.exe"), netsh=CmdQuote(Path.Combine(systemDirectory,"netsh.exe"));
            // Missing rules make netsh delete return 1. Attempt every fixed deletion; read-back is authoritative.
            string[] deletes=Create(record,false), adds=apply?Create(record,true):new string[0];
            // The whole command line counts against the limit, not just the arguments. A batch holds whole
            // executables only (its deletes, then their adds), so a rule is never added before its own delete,
            // and every batch keeps the one shape the elevation handoff accepts.
            int fixedLength=CmdQuote(cmdPath).Length+" /d /v:off /s /c \"".Length+1;
            var starts=new List<ProcessStartInfo>();
            for(int at=0;at<deletes.Length;) {
                int count=0; long size=fixedLength, tail=!apply?11:0; // " & exit /b 0" ends a removal batch
                while(at+count<deletes.Length) {
                    int i=at+count;
                    long with=(count==0?0:3)+netsh.Length+1+deletes[i].Length; // " & " joins a delete
                    if(apply) with+=(count==0?3:4)+netsh.Length+1+adds[i].Length; // " & " joins the first add, " && " the rest
                    if(count>0 && size+with+tail+1>CommandLimit) break;
                    if(count==0 && size+with+tail+1>CommandLimit)
                        throw new InvalidOperationException("A firewall command for one executable exceeds the Windows command-line limit. Choose a shorter installation path.");
                    size+=with; count++;
                }
                var inner=new System.Text.StringBuilder();
                for(int i=at;i<at+count;i++) inner.Append((i>at?" & ":"")+netsh+" "+deletes[i]);
                if(apply) for(int i=at;i<at+count;i++) inner.Append((i==at?" & ":" && ")+netsh+" "+adds[i]);
                else inner.Append(" & exit /b 0");
                var start=new ProcessStartInfo(cmdPath,"/d /v:off /s /c \""+inner+"\"") {
                    UseShellExecute=true, Verb="runas", WorkingDirectory=systemDirectory };
                if(CommandLine(start).Length>CommandLimit) throw new InvalidOperationException("Firewall command exceeds the Windows command-line limit. Choose a shorter installation path or fewer copied executables.");
                starts.Add(start);
                at+=count;
            }
            return starts.ToArray();
        }
        public static string CommandLine(ProcessStartInfo start) => CmdQuote(start.FileName)+" "+start.Arguments;
        // #236: what a player reads when an elevated firewall batch fails. Several batches mean several UAC
        // prompts, and a later one can fail after an earlier one already changed rules, so the sentence says
        // what actually happened. Running the step again is safe: every batch re-deletes its rules before adding them.
        public static string ChangesFailed(bool apply,int finished,int total) {
            if(finished<=0) return "Firewall changes failed. The copy will not launch until protection is verified.";
            return "Firewall changes failed after "+finished+" of "+total+" steps finished, so some SoloStone firewall rules may already have been "
                +(apply?"in place. Try setup or repair again to finish them. The copy will not launch until protection is verified."
                       :"removed. Click Uninstall again to finish removing them.");
        }
    }
    // #236 review: the elevated batch loop, shared by WindowsHost.Firewall and the window tests. Each batch is its own
    // UAC prompt; a later one can be declined or fail after an earlier one already ran. A removal batch that exits
    // zero may still have removed nothing (its rules were already absent), so the stop sentences only ever say rules
    // may have been removed. run starts one batch and answers its exit code; a declined prompt reaches it as Win32
    // error 1223, the one cancel Windows reports.
    public static class FirewallBatches
    {
        public static void Run(ProcessStartInfo[] starts,bool apply,Func<ProcessStartInfo,int> run) {
            int finished=0;
            try {
                foreach(var start in starts) {
                    if(run(start)!=0) throw new InvalidOperationException(FirewallPlan.ChangesFailed(apply,finished,starts.Length));
                    finished++;
                }
            } catch(Win32Exception e) when(e.NativeErrorCode==1223) {
                throw new FirewallCancelledException(!apply,finished,starts.Length);
            }
        }
    }
    // The launch handshake wait (#197): the plugin's marker, with the plain deadline extended while a
    // reason to keep waiting holds. Pure delegates and an injected monotonic clock, so the logic is testable offline.
    public static class LaunchWait
    {
        public enum Poll { Waiting, Ready, Bad, Exited }
        // poll: one look at the client and its marker. holding: the plugin's own check is still running
        // (its hold window). progressing: the client's log moved since the previous sample (a slow first
        // boot: BepInEx extraction, an antivirus scan), sampled throughout startup so nothing between two
        // samples is missed; every move resets a short quiet window, so a log that writes once a second
        // keeps the wait alive past the plain deadline and a log that stops ends it quietSeconds after its
        // last change. All of it is bounded by slowSeconds. elapsed is monotonic time (a Stopwatch), never
        // the wall clock: a system clock jump must not shorten or extend the wait.
        public static bool Wait(Func<Poll> poll,Func<bool> holding,Func<bool> progressing,int seconds,int holdSeconds,int slowSeconds,int quietSeconds,
            Func<long> elapsed,Action<int> sleep,out bool timedOut) {
            long start=elapsed();
            long deadline=start+seconds*1000L, holdLimit=start+Math.Max(seconds,holdSeconds)*1000L, slowLimit=start+Math.Max(seconds,slowSeconds)*1000L;
            long quiet=quietSeconds*1000L, lastChange=start; bool everChanged=false;
            for(;;) {
                timedOut=false;
                Poll state=poll();
                if(state==Poll.Ready) return true;
                if(state==Poll.Bad || state==Poll.Exited) return false;
                long at=elapsed();
                if(progressing!=null && at<slowLimit && progressing()) { everChanged=true; lastChange=at; }
                if(at<deadline
                    || holding!=null && at<holdLimit && holding()
                    || everChanged && at<slowLimit && at-lastChange<quiet) { sleep(200); continue; }
                timedOut=true;
                return false;
            }
        }
    }
    // #197: the client's own log beside the marker file, read against a baseline taken before the client
    // started, so an unchanged log left by a previous run never reads as progress (the first sample used to
    // count any existing log as one). Pure file logic, testable offline; the launcher passes Advanced() to
    // LaunchWait as its progressing delegate.
    public sealed class ClientLogProgress
    {
        readonly string log; long length; DateTime write;
        ClientLogProgress(string log,long length,DateTime write) { this.log=log; this.length=length; this.write=write; }
        public static ClientLogProgress Baseline(string log) {
            try { var file=new FileInfo(log); if(file.Exists) return new ClientLogProgress(log,file.Length,file.LastWriteTimeUtc); }
            catch(IOException) { }
            return new ClientLogProgress(log,-1,DateTime.MinValue);
        }
        public bool Advanced() {
            try {
                var file=new FileInfo(log);
                long length=file.Exists?file.Length:-1; DateTime write=file.Exists?file.LastWriteTimeUtc:DateTime.MinValue;
                bool advanced=length!=this.length || write!=this.write;
                this.length=length; this.write=write;
                return advanced;
            } catch(IOException) { return false; }
        }
    }
    // The stop message when the game never confirmed the plugin (#197). timedOut and the exit code read
    // BEFORE any kill decide it: a killed client reports a meaningless code, which used to print
    // "The game stopped (exit -1)" for what was really a slow start timing out.
    public static class LaunchStop
    {
        public const string TimeoutMessage="The game did not confirm the mod in time. SoloStone was stopped; your installation and saves were kept.";
        public const string NoConfirmMessage="The game closed before the offline safety plugin confirmed startup. Check the startup stage and log.";
        public static string Message(bool timedOut,int? exitCode,Func<int,string> exitMessage) {
            if(timedOut) return TimeoutMessage;
            if(exitCode!=null && exitCode!=0) return exitMessage(exitCode.Value);
            return NoConfirmMessage;
        }
    }
    public static partial class LaunchGrant
    {
        public static string Text(string runId,string verdict,string clientVersion,string saves=null) {
            if(verdict!="allow" && verdict!="warning") throw new InvalidOperationException("Only an allowed or accepted client can start.");
            return (saves==null?"schema=1":"schema=2")+"\nrunId="+runId+"\nverdict="+verdict+"\nclientVersion="+clientVersion+"\n"
                +(saves==null?"":"saves="+saves+"\n");
        }
        public static void Write(string reports,string runId,string verdict,string clientVersion,string saves=null) {
            string path=PathIn(reports); Safety.NoLinks(path); Safety.NoLinks(path+".tmp");
            File.WriteAllText(path+".tmp",Text(runId,verdict,clientVersion,saves));
            if(File.Exists(path)) File.Replace(path+".tmp",path,null); else File.Move(path+".tmp",path);
        }
        public static void Remove(string reports) { string path=PathIn(reports); Safety.NoLinks(path); if(File.Exists(path)) File.Delete(path); }
    }
    // The plugin's launch-marker side files (#review): exactly "plugin-loaded.txt.<32-hex GUID>.tmp", one unique
    // name per write (ProfileStartupStatus.WriteLaunchMarker). Startup cleanup removes only that shape: a legacy
    // "plugin-loaded.txt.tmp" or any other name on the same stem is not ours to delete, and a matched name is
    // link-checked before it is deleted, so a planted symlink is refused rather than followed.
    public static class MarkerTemps
    {
        const string Prefix="plugin-loaded.txt.";
        const string Suffix=".tmp";
        public static bool IsMarkerTemp(string fileName) {
            return fileName.Length==Prefix.Length+32+Suffix.Length
                && fileName.StartsWith(Prefix,StringComparison.Ordinal)
                && fileName.EndsWith(Suffix,StringComparison.Ordinal)
                && fileName.Substring(Prefix.Length,32).All(Uri.IsHexDigit);
        }
        public static void RemoveStale(string reports) {
            foreach(string stale in Directory.GetFiles(reports,"plugin-loaded.txt.*.tmp")) {
                if(!IsMarkerTemp(Path.GetFileName(stale))) continue;
                Safety.NoLinks(stale);
                File.Delete(stale);
            }
        }
    }
    public static class Relaunch
    {
        public static string Read(string path,string previousRun,DateTime launchedUtc) => Read(path,previousRun,launchedUtc,out _);
        public static string Read(string path,string previousRun,DateTime launchedUtc,out string target) {
            target=null;
            Safety.NoLinks(path);
            if(!File.Exists(path) || new FileInfo(path).Length>4096 || File.GetLastWriteTimeUtc(path)<launchedUtc.AddSeconds(-2))
                throw new InvalidOperationException("Save-switch request is missing or stale. Start SoloStone again.");
            var settings=new XmlReaderSettings { DtdProcessing=DtdProcessing.Prohibit, XmlResolver=null, MaxCharactersInDocument=4096 };
            var doc=new XmlDocument { XmlResolver=null };
            using(var reader=XmlReader.Create(path,settings)) doc.Load(reader);
            string token=doc.SelectSingleNode("/ProfileSwitchRequest/Token")?.InnerText;
            target=doc.SelectSingleNode("/ProfileSwitchRequest/TargetId")?.InnerText;
            Guid id;
            if(doc.DocumentElement.Name!="ProfileSwitchRequest" || doc.SelectSingleNode("/ProfileSwitchRequest/Version")?.InnerText!="1"
                || doc.SelectSingleNode("/ProfileSwitchRequest/RunId")?.InnerText!=previousRun
                || token==null || token.Length!=32 || !token.All(Uri.IsHexDigit)
                || (target!="legacy" && !Guid.TryParseExact(target,"N",out id)))
                throw new InvalidOperationException("Save-switch request does not match this game. Start SoloStone again.");
            return token;
        }
    }
    // A tracker can rewrite the offline endpoint. Only repair the owned copy, never the source.
    public static class ConfigRepair
    {
        public const string FileName="client.config";
        public const string BackupName="client.config.replaced.txt";
        const string WayOut="Nothing was changed. "+InstallRecord.StartOver;
        // Pure: the one hash both manifests must name for the file to be repairable. A missing, malformed or disagreeing entry
        // is a damaged installation, not a changed file, so it returns null and the launch refuses.
        public static string Agreement(Payload installed,Payload shipped) {
            string recorded=null, shippedHash=null;
            installed?.Files?.TryGetValue(FileName,out recorded);
            shipped?.Files?.TryGetValue(FileName,out shippedHash);
            return recorded!=null && recorded.Length==64 && recorded.All(Uri.IsHexDigit) && Safety.Same(recorded,shippedHash) ? recorded : null;
        }
        static byte[] ReadConfig(string path) {
            Safety.NoLinks(path);
            using (var stream = File.OpenRead(path)) {
                if (stream.Length > 1024 * 1024) throw new InvalidOperationException("Unexpectedly large client.config. Check the file before repairing it.");
                byte[] result = new byte[(int)stream.Length];
                int offset = 0;
                while (offset < result.Length) {
                    int n = stream.Read(result, offset, result.Length - offset);
                    if (n == 0) throw new EndOfStreamException();
                    offset += n;
                }
                return result;
            }
        }
        // A crash after replacement must not strand the old config in the game folder.
        // Persist only a random ID. Never accept a path from the pending record.
        static void FinishBackup(string displaced,string backup) {
            string staged=backup+"."+Guid.NewGuid().ToString("N")+".tmp";
            bool created=false;
            try {
                Safety.NoLinks(displaced);
                Safety.NoLinks(backup);
                RequireSingleLink(displaced);
                byte[] replaced=ReadConfig(displaced);
                using(var output=new FileStream(staged,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                    created=true;
                    output.Write(replaced,0,replaced.Length);
                }
                Atomic.Publish(staged,backup);
                created=false;
                Atomic.Delete(displaced);
                Atomic.Delete(backup+".pending");
            } catch(Exception error) when(File.Exists(displaced)) {
                throw new InvalidOperationException("Could not finish the client.config backup. The previous file is at " + displaced + ". Close any tools using the backup and retry.",error);
            } finally {
                if(created) Atomic.Delete(staged);
            }
        }
        // Finish a pending backup before moving or deleting the copy that still holds it.
        internal static void ResumeBackup(InstallRecord record) {
            ResumeBackup(Path.Combine(record.Client,FileName),Path.Combine(record.Root,"reports",BackupName));
        }
        static void ResumeBackup(string target,string backup) {
            string pending=backup+".pending";
            Safety.NoLinks(pending);
            if(!File.Exists(pending)) return;
            RequireSingleLink(pending);
            if(new FileInfo(pending).Length!=16) throw new InvalidOperationException("Invalid pending client.config backup. Check the reports folder.");
            var id=new Guid(File.ReadAllBytes(pending));
            string displaced=target+"."+id.ToString("N")+".tmp.previous";
            Safety.NoLinks(displaced);
            // Interrupted before replacement or after we finished publishing the report.
            if(!File.Exists(displaced)) { Atomic.Delete(pending); return; }
            FinishBackup(displaced,backup);
        }
        static void Publish(string target,byte[] data,string backup) {
            Guid id = Guid.NewGuid();
            string temp = target + "." + id.ToString("N") + ".tmp";
            bool created = false, cleared = false;
            FileAttributes previous = 0;
            try {
                using (var stream = new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                    created = true;
                    stream.Write(data,0,data.Length);
                    stream.Flush(Atomic.FlushToDisk);
                }
                Safety.NoLinks(target);
                if (backup == null) {
                    // A tracker may have recreated the file since we checked. Never replace it here.
                    Atomic.Transient(()=>{
                        Atomic.PublishFault?.Invoke(target);
                        try { File.Move(temp,target); }
                        catch (IOException) when (File.Exists(target)) {
                            throw new InvalidOperationException("Another tool recreated client.config. Close it and retry.");
                        }
                    });
                    created = false;
                    return;
                }
                RequireSingleLink(target);
                previous = File.GetAttributes(target);
                if ((previous & FileAttributes.ReadOnly) != 0) {
                    File.SetAttributes(target,previous & ~FileAttributes.ReadOnly);
                    cleared = true;
                }
                // File.Replace captures the file actually displaced. Reports can be on another drive.
                string displaced = temp + ".previous";
                string pending=backup+".pending";
                Safety.NoLinks(backup);
                if(File.Exists(pending+".tmp")) RequireSingleLink(pending+".tmp");
                Atomic.Write(pending,id.ToByteArray());
                Atomic.Transient(()=>{
                    Atomic.PublishFault?.Invoke(target);
                    if(File.Exists(displaced)) throw new InvalidOperationException("Replacement interrupted. Retry to finish the backup.");
                    File.Replace(temp,target,displaced);
                });
                created = cleared = false;
                FinishBackup(displaced,backup);
            } finally {
                if (created) File.Delete(temp);
                if (cleared && File.Exists(target)) File.SetAttributes(target,previous);
            }
        }
        // A protection switch can be the first action after a tracker changed the copy.
        internal static void RepairAndVerify(InstallRecord record,string bundle,Action<string> progress) {
            if(record.Payload==null) throw new InvalidOperationException("Missing installed payload record.");
            var shipped=Json.Read<Payload>(Path.Combine(bundle,"payload.json"));
            ConfigRepair.Apply(record.Client,bundle,record.Payload,shipped,record.Root,progress);
            record.Payload.Verify(record.Client);
            shipped.Verify(record.Client);
        }
        public static bool Apply(string client,string bundle,Payload installed,Payload shipped,string root,Action<string> say) {
            string expected=Agreement(installed,shipped);
            if(expected==null) throw new InvalidOperationException("The SoloStone payload record and the shipped manifest do not agree on "+FileName+". "+WayOut);
            string path=Safety.Child(client,FileName);
            try {
                string backup=Safety.Child(root,"reports/"+BackupName);
                ResumeBackup(path,backup);
                bool exists=File.Exists(path);
                if(exists) RequireSingleLink(path);
                byte[] original=exists ? ReadConfig(path) : null;
                if(original!=null && Safety.Same(Sha(original),expected)) return false;
                if(!Hashes.SameSet(installed.Files,shipped.Files))
                    throw new InvalidOperationException("SoloStone versions differ. Use the launcher that installed this copy. "+WayOut);
                string source=Safety.Child(bundle,"payload/"+FileName);
                if(!File.Exists(source)) throw new InvalidOperationException("The bundled client.config is missing. "+WayOut);
                RequireSingleLink(source);
                byte[] bytes=ReadConfig(source);
                if(!Safety.Same(Sha(bytes),expected))
                    throw new InvalidOperationException("The shipped "+FileName+" does not match its manifest. "+WayOut);
                say?.Invoke(original==null ? "Restoring missing client.config…" : "Restoring changed client.config…");
                if(original!=null) {
                    Directory.CreateDirectory(Path.GetDirectoryName(backup));
                    if (!Safety.Same(Hashes.FileHash(path),Sha(original)))
                        throw new InvalidOperationException("Another tool is still changing client.config. Close it and retry.");
                }
                Publish(path,bytes,original==null ? null : backup);
                if(!Safety.Same(Hashes.FileHash(path),expected))
                    throw new InvalidOperationException("The restored client.config changed again. Close any deck trackers and retry.");
                InstallerLog.Write(root,original==null ? "Restored missing client.config." : "Restored client.config. Previous contents in reports/"+BackupName);
                return true;
            } catch(Exception error) when(error is IOException || error is UnauthorizedAccessException) {
                throw new InvalidOperationException("client.config could not be restored. Check disk space and folder permissions, close any deck trackers, then retry.",error);
            }
        }
        static string Sha(byte[] bytes) { using(var sha=SHA256.Create()) return FsOps.Hex(sha.ComputeHash(bytes)); }

        // Windows only. Check before changing attributes or applying any permission to an owned file.
        internal static void RequireSingleLink(string path) {
            if (Path.DirectorySeparatorChar == (char)92 && WindowsLinkCount(path) != 1)
                throw new InvalidOperationException(Path.GetFileName(path)+" shares its bytes with another file. No change was made.");
        }
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true,EntryPoint="CreateFileW")]
        static extern SafeFileHandle CreateFileMetadata(string path,uint access,uint share,IntPtr security,uint disposition,uint flags,IntPtr template);
        [DllImport("kernel32.dll",SetLastError=true)]
        static extern bool GetFileInformationByHandle(SafeFileHandle handle,out ByHandleFileInformation information);
        // DWORD-sized fields only, so the layout matches the native struct on every bitness without packing surprises.
        [StructLayout(LayoutKind.Sequential)]
        struct ByHandleFileInformation { public uint Attributes,CreationTimeLow,CreationTimeHigh,LastAccessLow,LastAccessHigh,LastWriteLow,LastWriteHigh,VolumeSerialNumber,FileSizeHigh,FileSizeLow,NumberOfLinks,FileIndexHigh,FileIndexLow; }
        static int WindowsLinkCount(string path) {
            // Metadata only, sharing everything, so the question never blocks or is blocked by the game or a scanner.
            using(var handle=CreateFileMetadata(path,0,7,IntPtr.Zero,3,0,IntPtr.Zero)) {
                ByHandleFileInformation information;
                if(handle.IsInvalid || !GetFileInformationByHandle(handle,out information))
                    throw new IOException("Could not check the link count for "+Path.GetFileName(path)+".");
                return unchecked((int)information.NumberOfLinks);
            }
        }
    }
}
