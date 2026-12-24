using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32;

namespace SoloStone
{
    // Standard installs keep their existing paths. Legacy previews retain separate
    // copies and saves. Neither mode falls back to an ordinary game process.
    internal static class WindowsSandbox
    {
        const string Preferences = @"Software\AppDataLow\Software\" + ClientIdentity.NewName + @"\" + ClientIdentity.Product;
        const int AlreadyExists = unchecked((int)0x800700B7);
        const int NotFound = unchecked((int)0x80070002);

        internal static void CheckHost(string root) {
            if (WindowsHost.Elevated) throw new InvalidOperationException("Start SoloStone without Run as administrator to use AppContainer.");
            if (!Safety.Same(new DriveInfo(Path.GetPathRoot(root)).DriveFormat, "NTFS"))
                throw new InvalidOperationException("AppContainer needs a local NTFS drive for its access permissions.");
            if (FirewallRegistry.ServiceRunning("BFE") != true || FirewallRegistry.ServiceRunning("MpsSvc") != true)
                throw new InvalidOperationException("Windows filtering services could not be verified. No sandbox was started.");
        }

        static IntPtr Profile(InstallRecord record) {
            string name = SandboxIdentity.Name(record.InstallId);
            int result = CreateAppContainerProfile(name, "SoloStone preview", "Offline SoloStone game", IntPtr.Zero, 0, out var sid);
            if (result == AlreadyExists) result = SandboxIdentity.DeriveAppContainerSidFromAppContainerName(name, out sid);
            if (result != 0 || sid == IntPtr.Zero) throw new InvalidOperationException("Windows could not prepare the SoloStone sandbox (" + result.ToString("X8") + ").");
            return sid;
        }

        // Grant a single install SID read access to code. Modify plus ChangePermissions
        // is restricted to runtime data where File.Replace must preserve ACLs.
        const FileSystemRights Read = FileSystemRights.ReadAndExecute;
        const FileSystemRights Data = FileSystemRights.Modify | FileSystemRights.ChangePermissions;
        const InheritanceFlags Children = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
        static void DirectoryAccess(string path, SecurityIdentifier sid, FileSystemRights rights, bool recursive = true) {
            Safety.NoLinks(path);
            Directory.CreateDirectory(path);
            Safety.NoLinks(path);
            var acl = Directory.GetAccessControl(path);
            acl.SetAccessRule(new FileSystemAccessRule(sid, rights, recursive ? Children : InheritanceFlags.None,
                PropagationFlags.None, AccessControlType.Allow));
            Directory.SetAccessControl(path, acl);
        }
        static void FileAccessFor(string path, SecurityIdentifier sid, FileSystemRights rights) {
            Safety.NoLinks(path);
            ConfigRepair.RequireSingleLink(path);
            var acl = File.GetAccessControl(path);
            acl.SetAccessRule(new FileSystemAccessRule(sid, rights, AccessControlType.Allow));
            File.SetAccessControl(path, acl);
        }
        static bool HasExplicitAccess(CommonObjectSecurity acl, SecurityIdentifier sid) =>
            acl.GetAccessRules(true, false, typeof(SecurityIdentifier)).Cast<AccessRule>()
                .Any(rule => sid.Equals(rule.IdentityReference));

        static void PreferencesAccess(SecurityIdentifier sid, bool remove) {
            if (remove) {
                using (var existing = Registry.CurrentUser.OpenSubKey(Preferences)) {
                    if (existing == null || !HasExplicitAccess(existing.GetAccessControl(), sid)) return;
                }
            }
            else using (Registry.CurrentUser.CreateSubKey(Preferences)) { }
            using (var key = Registry.CurrentUser.OpenSubKey(Preferences, RegistryKeyPermissionCheck.ReadWriteSubTree,
                RegistryRights.ReadKey | RegistryRights.ChangePermissions)) {
                if (key == null) {
                    if (remove) return;
                    throw new InvalidOperationException("Windows could not prepare the preview's game settings.");
                }
                var acl = key.GetAccessControl();
                if (remove) acl.PurgeAccessRules(sid);
                else acl.SetAccessRule(new RegistryAccessRule(sid, RegistryRights.ReadKey | RegistryRights.WriteKey,
                    InheritanceFlags.ContainerInherit, PropagationFlags.None, AccessControlType.Allow));
                key.SetAccessControl(acl);
            }
        }
        static string Saves(InstallRecord record) => record.Sandbox == null
            ? WindowsHost.SaveRoot : Path.Combine(record.Root, PublicNames.SavesFolder);

        static string[] WritableClientFolders(InstallRecord record) => new[] {
            Path.Combine(record.Client, "Logs"), Path.Combine(record.Client, @"BepInEx\cache"),
            Path.Combine(record.Client, @"BepInEx\config")
        };

        // A custom client may be on another volume. Only walk trees receiving
        // inherited access. Never grant the sandbox access to updates or backups.
        static void CheckPaths(InstallRecord record, string saves) {
            if (record.Sandbox == null) {
                var local = Environment.GetEnvironmentVariable("LOCALAPPDATA");
                if (string.IsNullOrEmpty(local) || !Safety.Same(PublicNames.SaveRoot(local), saves))
                    throw new InvalidOperationException("Windows could not confirm the existing save folder.");
                OfflineProtection.CheckFolders(record, saves, WindowsHost.RegisteredFolders());
            }
            Safety.NoLinks(record.Root);
            foreach (var dir in new[] { record.Client, saves, Path.Combine(record.Root, "reports") }) {
                Safety.NoLinks(dir);
                if (!Safety.Same(new DriveInfo(Path.GetPathRoot(dir)).DriveFormat, "NTFS"))
                    throw new InvalidOperationException("AppContainer needs local NTFS folders for the game and saves.");
                if (Directory.Exists(dir))
                    foreach (var file in Safety.Tree(dir)) ConfigRepair.RequireSingleLink(file);
            }
            ConfigRepair.RequireSingleLink(Safety.Child(record.Root, "install.json"));
        }

        static string[] GrantFiles(InstallRecord record) => new[] {
            Path.Combine(record.Root, "install.json"), Path.Combine(record.Client, @"BepInEx\LogOutput.log")
        };
        static System.Collections.Generic.IEnumerable<string> GrantFolders(InstallRecord record, string saves) =>
            new[] { record.Root, saves, Path.Combine(record.Root, "reports"), record.Client }.Concat(WritableClientFolders(record));

        // Being able to write files in a shared install does not mean this
        // account can change their permissions. Check before recording a grant.
        static void CheckGrantAccess(InstallRecord record, string saves) {
            const uint ReadControl = 0x20000, WriteDac = 0x40000, OpenExisting = 3, DirectoryHandle = 0x02000000;
            foreach (string path in GrantFiles(record).Concat(GrantFolders(record, saves))) {
                Safety.NoLinks(path);
                using (var handle = CreateFileW(path, ReadControl | WriteDac, 7, IntPtr.Zero, OpenExisting, DirectoryHandle, IntPtr.Zero)) {
                    if (!handle.IsInvalid) continue;
                    int error = Marshal.GetLastWin32Error();
                    if (error == 2 || error == 3) continue; // Runtime folders and logs can be created on first play.
                    throw new InvalidOperationException("AppContainer cannot change permissions on " + path +
                        ". Use Windows Firewall or install in a folder you own.", new Win32Exception(error));
                }
            }
        }

        static void Access(InstallRecord record, string saves, SecurityIdentifier sid) {
            string root = record.Root, client = record.Client;
            DirectoryAccess(root, sid, Read, false);
            FileAccessFor(Path.Combine(root, "install.json"), sid, FileSystemRights.Read);
            DirectoryAccess(client, sid, Read);
            DirectoryAccess(saves, sid, Data);
            DirectoryAccess(Path.Combine(root, "reports"), sid, Data);
            foreach (string dir in WritableClientFolders(record)) DirectoryAccess(dir, sid, Data);
            var log = Path.Combine(client, "BepInEx", "LogOutput.log");
            Safety.NoLinks(log);
            using (File.Open(log, FileMode.OpenOrCreate, FileAccess.Write, FileShare.Read)) { }
            FileAccessFor(log, sid, FileSystemRights.Modify);
            PreferencesAccess(sid, false);
        }
        internal static void Remove(InstallRecord record) => Remove(record, Saves(record));

        static void Remove(InstallRecord record, string saves) {
            CheckPaths(record, saves);
            var extras = Safety.Child(record.Client,"BepInEx/plugins/Custom");
            if (record.Sandbox != null && Directory.Exists(extras) && Directory.GetFileSystemEntries(extras).Length != 0)
                throw new InvalidOperationException("Move your custom plugins out of "+extras+" before uninstalling this copy.");
            string name = SandboxIdentity.Name(record.InstallId);
            if (SandboxIdentity.DeriveAppContainerSidFromAppContainerName(name, out var pointer) != 0)
                throw new InvalidOperationException("Cannot verify sandbox identity for cleanup.");
            try {
                var sid = new SecurityIdentifier(pointer);
                PreferencesAccess(sid, true);
                foreach (var file in GrantFiles(record)) {
                    if (!File.Exists(file)) continue;
                    var acl = File.GetAccessControl(file);
                    if (!HasExplicitAccess(acl, sid)) continue;
                    acl.PurgeAccessRules(sid);
                    File.SetAccessControl(file, acl);
                }
                foreach (string dir in GrantFolders(record, saves)) {
                    Safety.NoLinks(dir);
                    if (!Directory.Exists(dir)) continue;
                    var acl = Directory.GetAccessControl(dir);
                    if (!HasExplicitAccess(acl, sid)) continue;
                    acl.PurgeAccessRules(sid);
                    Directory.SetAccessControl(dir, acl);
                }
                int result = DeleteAppContainerProfile(name);
                if (result != 0 && result != NotFound && result != unchecked((int)0x80070490))
                    throw new InvalidOperationException("Windows could not remove the sandbox profile (" + result.ToString("X8") + ").");
            } finally { SandboxIdentity.FreeSid(pointer); }
        }

        // Standard grants belong to one run. A crash leaves a receipt so the
        // next lease removes them before a client or save folder can be moved.
        static string CurrentUserSid() {
            using (var identity = WindowsIdentity.GetCurrent())
                return identity.User?.Value ?? throw new InvalidOperationException("Cannot identify the Windows account.");
        }

        internal static void Recover(string root) {
            try {
                string saves = WindowsHost.SaveRoot;
                SandboxAccessReceipt.Recover(root, CurrentUserSid(), saves, record => {
                    WindowsHost.RequireIdle(root, maintenance:true);
                    Safety.Destinations(record, WindowsHost.RegisteredFolders());
                    Remove(record, saves);
                });
            } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException
                || e is System.Security.SecurityException || e is Win32Exception) {
                throw new InvalidOperationException("AppContainer cleanup is pending. " + e.Message + " Close the game and retry in SoloStone.", e);
            }
        }

        // Confirm that Windows can create the actual game image in the required
        // container. Do not execute game code or touch player progress during setup.
        internal static void VerifyAvailable(InstallRecord record) {
            var image = Safety.Child(record.Client, "Hearthstone.exe");
            try {
                using (var probe = StartCore(record, new ProcessStartInfo(image) {
                    WorkingDirectory = record.Client, UseShellExecute = false
                }, true)) {
                    if (!probe.WaitForExit(5000)) throw new InvalidOperationException("The AppContainer check could not finish.");
                }
            } finally { Recover(record.Root); }
        }

        internal static Process Start(InstallRecord record, ProcessStartInfo start) => StartCore(record, start, false);
        static Process StartCore(InstallRecord record, ProcessStartInfo start, bool verifyOnly) {
            CheckHost(record.Root);
            string saves = Saves(record);
            CheckPaths(record, saves);
            Installer.PreparePreviewFolders(record);
            if (record.Sandbox == null) {
                CheckGrantAccess(record, saves);
                SandboxAccessReceipt.Begin(record, CurrentUserSid(), saves);
            }
            var sid = Profile(record);
            try {
                Access(record, saves, new SecurityIdentifier(sid));
                return StartRestricted(start, sid, verifyOnly);
            } finally { SandboxIdentity.FreeSid(sid); }
        }

        // STARTUPINFOEX with PROC_THREAD_ATTRIBUTE_SECURITY_CAPABILITIES. Keep every
        // buffer alive until DeleteProcThreadAttributeList. No handles inherited.
        static Process StartRestricted(ProcessStartInfo start, IntPtr sid, bool verifyOnly) {
            const uint ExtendedStartup = 0x80000, Suspended = 4;
            const int SecurityCapabilities = 0x20009, JobList = 0x2000D;
            IntPtr size = IntPtr.Zero;
            InitializeProcThreadAttributeList(IntPtr.Zero, 2, 0, ref size);
            if (size == IntPtr.Zero) throw new Win32Exception();
            var list = Marshal.AllocHGlobal(size);
            bool initialized = false;
            IntPtr data = IntPtr.Zero, job = IntPtr.Zero, jobs = IntPtr.Zero;
            try {
                initialized = InitializeProcThreadAttributeList(list, 2, 0, ref size);
                if (!initialized) throw new Win32Exception();
                int bytes = Marshal.SizeOf(typeof(Capabilities));
                data = Marshal.AllocHGlobal(bytes);
                Marshal.StructureToPtr(new Capabilities { Sid = sid }, data, false);
                if (!UpdateProcThreadAttribute(list, 0, (IntPtr)SecurityCapabilities, data, (IntPtr)bytes, IntPtr.Zero, IntPtr.Zero))
                    throw new Win32Exception();
                // Attach at creation. If the launcher dies during verification,
                // Windows closes the last job handle and discards the paused game.
                job = CreateJobObjectW(IntPtr.Zero, null);
                if (job == IntPtr.Zero) throw new Win32Exception();
                SetStartupGuard(job, true);
                jobs = Marshal.AllocHGlobal(IntPtr.Size);
                Marshal.WriteIntPtr(jobs, job);
                if (!UpdateProcThreadAttribute(list, 0, (IntPtr)JobList, jobs, (IntPtr)IntPtr.Size, IntPtr.Zero, IntPtr.Zero))
                    throw new Win32Exception();
                var startup = new Startup { Size = Marshal.SizeOf(typeof(Startup)), Desktop = @"WinSta0\Default", Attributes = list };
                var cmd = new StringBuilder(FirewallPlan.Quote(start.FileName) + " " + start.Arguments);
                if (!CreateProcessW(start.FileName, cmd, IntPtr.Zero, IntPtr.Zero, false, ExtendedStartup | Suspended,
                    IntPtr.Zero, start.WorkingDirectory, ref startup, out var child)) throw new Win32Exception();
                Process process = null;
                try {
                    SandboxIdentity.Verify(child.Process, sid);
                    process = Process.GetProcessById(child.Id);
                    // Open the process while suspended so early exits still have a stable handle.
                    _ = process.Handle;
                    if (verifyOnly) {
                        if (!TerminateProcess(child.Process, 0)) throw new Win32Exception();
                    } else {
                        if (ResumeThread(child.Thread) != 1) throw new Win32Exception();
                        // A later launcher crash must not end a match in progress.
                        SetStartupGuard(job, false);
                    }
                    return process;
                } catch {
                    TerminateProcess(child.Process, 48);
                    process?.Dispose();
                    throw;
                } finally {
                    SandboxIdentity.CloseHandle(child.Thread);
                    SandboxIdentity.CloseHandle(child.Process);
                }
            } finally {
                if (initialized) DeleteProcThreadAttributeList(list);
                if (job != IntPtr.Zero) SandboxIdentity.CloseHandle(job);
                Marshal.FreeHGlobal(jobs);
                Marshal.FreeHGlobal(data);
                Marshal.FreeHGlobal(list);
            }
        }

        static void SetStartupGuard(IntPtr job, bool active) {
            const int ExtendedLimitInformation = 9;
            const uint KillOnJobClose = 0x2000;
            var limits = new JobLimits();
            limits.Basic.Flags = active ? KillOnJobClose : 0;
            if (!SetInformationJobObject(job, ExtendedLimitInformation, ref limits, Marshal.SizeOf(typeof(JobLimits))))
                throw new Win32Exception();
        }

        // JOBOBJECT_EXTENDED_LIMIT_INFORMATION includes pointer-sized fields.
        [StructLayout(LayoutKind.Sequential)] struct BasicLimits {
            internal long ProcessTime, JobTime;
            internal uint Flags;
            internal UIntPtr MinWorkingSet, MaxWorkingSet;
            internal uint ActiveProcesses;
            internal UIntPtr Affinity;
            internal uint Priority, Scheduling;
        }
        [StructLayout(LayoutKind.Sequential)] struct JobLimits {
            internal BasicLimits Basic;
            internal ulong Reads, Writes, Other, ReadBytes, WriteBytes, OtherBytes;
            internal UIntPtr ProcessMemory, JobMemory, PeakProcessMemory, PeakJobMemory;
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFileW(string path, uint access, uint share,
            IntPtr attributes, uint disposition, uint flags, IntPtr template);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        static extern IntPtr CreateJobObjectW(IntPtr attributes, string name);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool SetInformationJobObject(IntPtr job, int infoClass, ref JobLimits limits, int length);

        [StructLayout(LayoutKind.Sequential)] struct Capabilities {
            internal IntPtr Sid, Groups;
            internal uint Count, Reserved;
        }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct Startup {
            internal int Size;
            internal string Reserved, Desktop, Title;
            internal uint X, Y, Width, Height, Columns, Rows, Fill, Flags;
            internal ushort Show, ReservedSize;
            internal IntPtr ReservedData, Input, Output, Error, Attributes;
        }
        [StructLayout(LayoutKind.Sequential)] struct Child {
            internal IntPtr Process, Thread;
            internal int Id, ThreadId;
        }
        [DllImport("userenv.dll", CharSet = CharSet.Unicode)]
        static extern int CreateAppContainerProfile(string name, string display, string description, IntPtr groups, int count, out IntPtr sid);
        [DllImport("userenv.dll", CharSet = CharSet.Unicode)]
        static extern int DeleteAppContainerProfile(string name);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool InitializeProcThreadAttributeList(IntPtr list, int count, int flags, ref IntPtr size);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool UpdateProcThreadAttribute(IntPtr list, int flags, IntPtr attribute, IntPtr value, IntPtr size, IntPtr previous, IntPtr returned);
        [DllImport("kernel32.dll")] static extern void DeleteProcThreadAttributeList(IntPtr list);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
        static extern bool CreateProcessW(string app, StringBuilder cmd, IntPtr processAttributes, IntPtr threadAttributes, bool inherit,
            uint flags, IntPtr environment, string directory, ref Startup startup, out Child child);
        [DllImport("kernel32.dll", SetLastError = true)] static extern uint ResumeThread(IntPtr thread);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool TerminateProcess(IntPtr process, uint code);
    }
}
