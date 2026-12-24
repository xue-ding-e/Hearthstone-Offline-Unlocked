using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Threading;

namespace SoloStone
{
    public enum UpgradeSpaceKind { WithRollback, NoRollbackOnly, Insufficient }

    [DataContract] public sealed class ClientBackupRecord
    {
        public const int CurrentSchema = 1;
        [DataMember(Name="macSourceExecutableSha256", EmitDefaultValue=false)] public string MacSourceExecutableSha256;
        [DataMember(Name = "schema")] public int Schema;
        [DataMember(Name = "installId")] public string InstallId;
        [DataMember(Name = "clientVersion")] public string ClientVersion;
        [DataMember(Name = "releaseVersion")] public string ReleaseVersion;
        [DataMember(Name = "backupPath")] public string BackupPath;
        [DataMember(Name = "bytes")] public long Bytes;
        [DataMember(Name = "files")] public Dictionary<string, string> Files;
        [DataMember(Name = "identityFiles")] public Dictionary<string, string> IdentityFiles;
        [DataMember(Name = "payload")] public Payload Payload;
        [DataMember(Name = "utc")] public string Utc;
    }

    public sealed class ClientBackupInfo
    {
        public string ClientVersion, ReleaseVersion, BackupPath, Utc;
        public long Bytes;
        public bool CanRestore;
    }

    public sealed class ClientUpgradePlan
    {
        public string Source, Target, CurrentClientVersion, Problem;
        public Verdict SourceVerdict;
        public UpgradeSpaceKind Space;
        public long RequiredBytes, FreeBytes, CurrentClientBytes, ExistingBackupBytes, ExtraBytesForRollback, ShortfallBytes;
        public bool RetryRunning, SameBuild;
        public bool Ready => Problem == null && SourceVerdict != null && SourceVerdict.Kind != VerdictKind.Block && Space != UpgradeSpaceKind.Insufficient;
        public bool NeedsWarningConfirmation => Ready && SourceVerdict.Kind == VerdictKind.Warning;
        public bool NeedsNoRollbackConfirmation => Ready && Space == UpgradeSpaceKind.NoRollbackOnly;
    }

    public sealed class ClientUpgradeOptions
    {
        public string Root, Source, Bundle, SaveRoot;
        public IEnumerable<string> Registered = new string[0];
        public Func<ClientFacts, Verdict> Check;
        public bool AcceptedWarning, AllowNoRollback;
        public Action<string> Progress = _ => { };
        public CancellationToken Cancel;
        public long? FreeBytesOverride; // Tests only.
    }

    public sealed class ClientUpgradeResult
    {
        public InstallRecord Record;
        public string PreviousVersion;
        public bool BackupCreated, FirewallUpdateNeeded;
        public long BackupBytes;
    }

    public sealed class ClientRollbackResult
    {
        public InstallRecord Record;
        public string RestoredVersion, ReplacedVersion;
        public bool FirewallUpdateNeeded;
    }

    // One-button client copy upgrade (ADR 0002, #404): copies an updated retail client from Battle.net,
    // patches its company name and adds SoloStone's mod payload while leaving saves untouched.
    // Keeps at most one previous copy beside ClientPath for rollback when disk space allows.
    public static class ClientUpgrade
    {
        public static string BackupRecordPath(string root) => Path.Combine(Safety.Canonical(root), "state", "client-backup.json");
        static string PendingBackupRecordPath(string root) => Path.Combine(Safety.Canonical(root), "state", "client-backup.pending.json");
        static string TrashOf(string client) => client + ".solostone-replacing";
        public static string Gb(long bytes) => (Math.Max(0, bytes) / (1024.0 * 1024 * 1024)).ToString("0.0", CultureInfo.InvariantCulture) + " GB";

        // Pure 3-case disk-space decision.
        public static (UpgradeSpaceKind Kind, long ExtraForRollback, long Shortfall) EvaluateSpace(
            long requiredBytes, long freeBytes, long currentClientBytes, long existingBackupBytes)
        {
            long availableWithExistingBackupCleared = Math.Max(0, freeBytes) + Math.Max(0, existingBackupBytes);
            if (availableWithExistingBackupCleared >= requiredBytes)
                return (UpgradeSpaceKind.WithRollback, 0, 0);
            long availableAfterReplacingCurrent = availableWithExistingBackupCleared + Math.Max(0, currentClientBytes);
            if (availableAfterReplacingCurrent >= requiredBytes)
                return (UpgradeSpaceKind.NoRollbackOnly, requiredBytes - availableWithExistingBackupCleared, 0);
            return (UpgradeSpaceKind.Insufficient, requiredBytes - availableWithExistingBackupCleared, requiredBytes - availableAfterReplacingCurrent);
        }

        public static ClientBackupRecord LoadBackup(string root)
        {
            try
            {
                string path = BackupRecordPath(root);
                if (!File.Exists(path)) return null;
                var backup = Json.Read<ClientBackupRecord>(path);
                if (backup == null || backup.Schema != ClientBackupRecord.CurrentSchema || string.IsNullOrEmpty(backup.BackupPath)
                    || backup.Files == null || backup.Files.Count == 0 || backup.Payload == null)
                    return null;
                return backup;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException) { return null; }
        }

        static bool BackupMatchesApp(ClientBackupRecord backup, InstallRecord current)
            => backup.ReleaseVersion == current.ReleaseVersion && Hashes.SameSet(backup.Payload?.Files, current.Payload?.Files);

        const string PendingReleaseUpdate = "Play the newly installed SoloStone version once to finish its update before replacing or restoring the client copy.";
        static bool HasPendingReleaseUpdate(string root)
        {
            string journal = Path.Combine(Safety.Canonical(root), "updates", "journal.json");
            Safety.NoLinks(journal);
            return File.Exists(journal);
        }

        public static ClientBackupInfo BackupInfo(string root)
        {
            try
            {
                var record = InstallRecord.Load(root);
                var backup = LoadBackup(root);
                if (backup == null || backup.InstallId != record.InstallId || !Safety.Same(backup.BackupPath, record.Backup)) return null;
                if (!Directory.Exists(backup.BackupPath) || !InstallRecord.OwnsCopy(backup.BackupPath, record.InstallId)) return null;
                return new ClientBackupInfo {
                    ClientVersion = backup.ClientVersion, ReleaseVersion = backup.ReleaseVersion,
                    BackupPath = backup.BackupPath, Bytes = backup.Bytes, Utc = backup.Utc,
                    CanRestore = BackupMatchesApp(backup, record) && !HasPendingReleaseUpdate(root)
                };
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException) { return null; }
        }

        static long FolderSize(string folder)
        {
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return 0;
            return Safety.Tree(folder).Sum(p => new FileInfo(p).Length);
        }

        // Read-only preflight for the launcher UI and Upgrade(). Never writes to disk.
        public static ClientUpgradePlan Plan(string root, string source, TestedClient compiled, ReleaseManifest manifest,
            IBindingCheck binding, IEnumerable<string> registered, string saveRoot, IEnumerable<string> safetyFailures, long? freeBytesOverride = null)
        {
            return Plan(root, source, folder => ClientGate.Evaluate(ClientFacts.Read(folder), compiled, manifest, binding, safetyFailures),
                registered, saveRoot, safetyFailures, false, freeBytesOverride);
        }

        internal static ClientUpgradePlan Plan(string root, string source, Func<string, Verdict> check,
            IEnumerable<string> registered, string saveRoot, IEnumerable<string> safetyFailures, bool coupled, long? freeBytesOverride = null)
        {
            var plan = new ClientUpgradePlan { Source = source ?? "" };
            var safety = (safetyFailures ?? new string[0]).Where(s => !string.IsNullOrEmpty(s)).ToArray();
            if (safety.Length != 0)
            {
                plan.Problem = string.Join(" ", safety);
                plan.RetryRunning = safety.All(ClientPolicy.IsRunningFailure);
                return plan;
            }
            InstallRecord record;
            try {
                if (!coupled && HasPendingReleaseUpdate(root)) { plan.Problem = PendingReleaseUpdate; return plan; }
                record = InstallRecord.Load(root); Safety.Destinations(record, registered);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException)
            { plan.Problem = Messages.Friendly(e); return plan; }
            plan.Target = record.Client;
            plan.CurrentClientVersion = record.ClientVersion;
            if (string.IsNullOrWhiteSpace(source)) source = record.Source;
            plan.Source = source ?? "";
            if (string.IsNullOrWhiteSpace(source)) { plan.Problem = "Choose your updated Hearthstone folder first."; return plan; }
            string canonicalSource;
            try
            {
                canonicalSource = Safety.Canonical(source);
                if (!Directory.Exists(canonicalSource)) { plan.Problem = "That Hearthstone folder does not exist. Choose your Hearthstone folder with Browse."; return plan; }
                Safety.Pair(canonicalSource, record.Root, registered);
                if (Safety.OverlapProblem(PhysicalPaths.Resolve(record.Client), PhysicalPaths.Resolve(record.Root), PhysicalPaths.Resolve(canonicalSource),
                    string.IsNullOrEmpty(saveRoot) ? null : PhysicalPaths.Resolve(Safety.Canonical(saveRoot))) != null)
                { plan.Problem = "The source Hearthstone folder and SoloStone's copy overlap. Choose your retail Hearthstone folder."; return plan; }
                Safety.Tree(canonicalSource).Count();
                if (coupled) CheckCoupledPaths(record, canonicalSource, registered, saveRoot);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException)
            { plan.Problem = Messages.Friendly(e); return plan; }

            var verdict = check(canonicalSource);
            if (verdict.Kind != VerdictKind.Block)
            {
                string identity = ClientIdentity.SourceProblem(canonicalSource);
                if (identity != null) verdict = ClientPolicy.BlockedWith(identity, verdict.TestedVersion, verdict.FoundVersion);
            }
            plan.SourceVerdict = verdict;
            if (verdict.Kind == VerdictKind.Block) { plan.Problem = verdict.Message; return plan; }
            if (coupled && verdict.Provisional)
            {
                plan.Problem = "The staged release could not verify bindings for that Hearthstone folder.";
                return plan;
            }

            // The product version can stay the same across builds. Compare the four recorded
            // client pins, leaving explicit refresh available for language packs and damaged files.
            if (!coupled && record.ClientVersion == verdict.FoundVersion)
            {
                var sourceFiles = ClientFacts.Read(canonicalSource).Files;
                plan.SameBuild = ClientFacts.PinnedFiles.All(key =>
                    record.Files.TryGetValue(key, out var saved) && sourceFiles.TryGetValue(key, out var found)
                    && Safety.Same(saved, found));
            }
            var files = Installer.SourceFiles(canonicalSource);
            if (coupled && !SameExecutables(record, canonicalSource, files))
            {
                plan.Problem = "The updated client has a different executable list. The existing firewall rules do not cover a safe combined update.";
                return plan;
            }
            plan.RequiredBytes = files.Sum(p => new FileInfo(p).Length) + TargetCheck.Headroom;
            int longest = files.Select(p => p.Length - canonicalSource.Length - 1).DefaultIfEmpty(0).Max();
            if (longest > 0 && record.Client.Length + ".solostone-staging".Length + 1 + longest > TargetCheck.MaxPath)
            { plan.Problem = "Your copy folder path is too long for the new client's deepest file."; return plan; }

            long reclaimableStageBytes = 0;
            try
            {
                if (coupled) reclaimableStageBytes = FolderSize(record.Stage);
                plan.CurrentClientBytes = FolderSize(record.Client);
                var existingBackup = BackupInfo(root);
                plan.ExistingBackupBytes = existingBackup != null ? FolderSize(existingBackup.BackupPath) : 0;
                plan.FreeBytes = freeBytesOverride ?? new DriveInfo(Path.GetPathRoot(record.Client)).AvailableFreeSpace;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException || e is ArgumentException)
            { plan.Problem = Messages.Friendly(e); return plan; }

            var space = coupled
                ? EvaluateSpace(plan.RequiredBytes, plan.FreeBytes, 0, reclaimableStageBytes)
                : EvaluateSpace(plan.RequiredBytes, plan.FreeBytes, plan.CurrentClientBytes, plan.ExistingBackupBytes);
            plan.Space = space.Kind;
            plan.ExtraBytesForRollback = space.ExtraForRollback;
            plan.ShortfallBytes = space.Shortfall;
            if (plan.Space == UpgradeSpaceKind.Insufficient)
                plan.Problem = coupled
                    ? "Free up at least " + Gb(plan.ShortfallBytes) + " to update SoloStone and keep the previous client copy for rollback."
                    : "Not enough available space even after replacing your old copy: free up at least " + Gb(plan.ShortfallBytes) + " and try again.";
            return plan;
        }

        internal static string PriorBackup(InstallRecord record) => record.Backup + ".solostone-previous";

        internal static void CheckCoupledPaths(InstallRecord record, string source, IEnumerable<string> registered, string saveRoot,
            string finishingDelete = null)
        {
            foreach (string folder in new[] { record.Client, record.Stage, record.Backup, PriorBackup(record) })
            {
                Safety.Destination(folder, registered);
                string problem = Safety.ClientPathProblem(folder, record.Root, source, saveRoot)
                    ?? Safety.OverlapProblem(PhysicalPaths.Resolve(folder), PhysicalPaths.Resolve(record.Root),
                        string.IsNullOrEmpty(source) ? null : PhysicalPaths.Resolve(source),
                        string.IsNullOrEmpty(saveRoot) ? null : PhysicalPaths.Resolve(saveRoot));
                if (problem != null) throw new InvalidOperationException(problem);
                bool emptyAfterRemovingMarker = finishingDelete == folder && Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any();
                if (File.Exists(folder) || (Directory.Exists(folder) && !InstallRecord.OwnsCopy(folder, record.InstallId) && !emptyAfterRemovingMarker))
                    throw new InvalidOperationException("SoloStone does not own " + folder + ". No files were removed.");
            }
        }

        static bool SameExecutables(InstallRecord record, string source, IEnumerable<string> files)
        {
            var executables = files.Where(p => p.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                .Select(p => Safety.Child(record.Client, p.Substring(source.Length + 1).Replace(Path.DirectorySeparatorChar, '/')));
            return new HashSet<string>(FirewallPlan.Programs(record), StringComparer.OrdinalIgnoreCase).SetEquals(executables);
        }

        // Prepare the full new client without publishing either the install record or a backup.
        internal static InstallRecord PrepareCoupled(InstallRecord record, string source, string bundle, string release,
            ClientFacts facts, Action<string> progress)
        {
            var next = new InstallRecord {
                Schema = InstallRecord.CurrentSchema, InstallId = record.InstallId, Root = record.Root, Source = source,
                ClientPath = record.Client, ClientVersion = facts.Version, ReleaseVersion = release,
                Files = new Dictionary<string, string>(facts.Files), Payload = Installer.ReadBundlePayload(bundle)
            };
            var files = Installer.SourceFiles(source);
            if (!SameExecutables(record, source, files))
                throw new InvalidOperationException("The updated client executable list changed after it was checked. Quit Battle.net and try again.");
            DeleteOwnedCopy(record.Stage, record.InstallId);
            CopyPatchAndVerify(source, files, record.Stage, next, bundle, progress, CancellationToken.None);
            return next;
        }

        internal static void VerifyCopy(string path, InstallRecord record)
        {
            if (!InstallRecord.OwnsCopy(path, record.InstallId))
                throw new InvalidOperationException("The client copy ownership marker is missing.");
            Hashes.Verify(path, record.Files);
            ClientIdentity.Verify(path, record.IdentityFiles);
            record.Payload.Verify(path);
        }

        public static ClientUpgradeResult Upgrade(ClientUpgradeOptions o)
        {
            string root = Safety.Canonical(o.Root);
            var registered = o.Registered.ToArray();
            if (File.Exists(Path.Combine(root, "install.pending.json")))
                throw new InvalidOperationException("A previous setup or upgrade is incomplete. " + Installer.RecoveryStep(root));
            if (HasPendingReleaseUpdate(root)) throw new InvalidOperationException(PendingReleaseUpdate);
            var record = InstallRecord.Load(root);
            Safety.Destinations(record, registered);
            string source = Safety.Canonical(string.IsNullOrWhiteSpace(o.Source) ? record.Source : o.Source);
            if (!Directory.Exists(source)) throw new InvalidOperationException("The Hearthstone source folder does not exist.");
            Safety.Pair(source, root, registered);
            var facts = ClientFacts.Read(source);
            var verdict = o.Check(facts);
            if (verdict.Kind == VerdictKind.Block) throw new InvalidOperationException(verdict.Message);
            if (verdict.Kind == VerdictKind.Warning && !o.AcceptedWarning) throw new InvalidOperationException(verdict.Message + " Confirm the warning to continue.");
            string identity = ClientIdentity.SourceProblem(source);
            if (identity != null) throw new InvalidOperationException(identity + " No files were changed.");
            var payload = Installer.ReadBundlePayload(o.Bundle);
            if (ReleaseInfo.TryRead(o.Bundle)?.Version != record.ReleaseVersion || !Hashes.SameSet(payload.Files, record.Payload?.Files))
                throw new InvalidOperationException("Open the installed SoloStone launcher to update its client copy.");

            ConfigRepair.ResumeBackup(record);
            var files = Installer.SourceFiles(source);
            long requiredBytes = files.Sum(p => new FileInfo(p).Length) + TargetCheck.Headroom;
            int longest = files.Select(p => p.Length - source.Length - 1).DefaultIfEmpty(0).Max();
            if (longest > 0 && record.Client.Length + ".solostone-staging".Length + 1 + longest > TargetCheck.MaxPath)
                throw new InvalidOperationException("Your copy folder path is too long for the new client's deepest file.");

            string stage = record.Stage, backup = record.Backup;
            Safety.NoLinks(stage); Safety.NoLinks(backup);
            if (Directory.Exists(stage) || File.Exists(stage))
            {
                if (!Directory.Exists(stage) || !InstallRecord.OwnsCopy(stage, record.InstallId))
                    throw new InvalidOperationException("A folder named " + Path.GetFileName(stage) + " already exists and SoloStone does not own it.");
                FsOps.DeleteTree(stage);
            }
            long currentBytes = FolderSize(record.Client);
            long existingBackupBytes = Directory.Exists(backup) && InstallRecord.OwnsCopy(backup, record.InstallId) ? FolderSize(backup) : 0;
            if (Directory.Exists(backup) && !InstallRecord.OwnsCopy(backup, record.InstallId))
                throw new InvalidOperationException("A folder named " + Path.GetFileName(backup) + " already exists and SoloStone does not own it.");
            long freeBytes = o.FreeBytesOverride ?? new DriveInfo(Path.GetPathRoot(record.Client)).AvailableFreeSpace;
            var space = EvaluateSpace(requiredBytes, freeBytes, currentBytes, existingBackupBytes);
            if (space.Kind == UpgradeSpaceKind.Insufficient)
                throw new InvalidOperationException("Not enough available space even after replacing your old copy: free up at least " + Gb(space.Shortfall) + " and try again.");
            if (space.Kind == UpgradeSpaceKind.NoRollbackOnly && !o.AllowNoRollback)
                throw new InvalidOperationException("Not enough free space to keep a rollback backup (free up " + Gb(space.ExtraForRollback) + " to keep rollback available, or choose to upgrade without rollback).");

            o.Cancel.ThrowIfCancellationRequested();
            string[] oldPrograms = FirewallPlan.Programs(record);
            FirewallPlan.RememberPrograms(record);
            string previousVersion = record.ClientVersion;

            // Never accumulate more than one backup copy: clear any previous owned backup first.
            RemoveOwnedBackupIfPresent(root, record);

            var next = new InstallRecord {
                Schema = InstallRecord.CurrentSchema, InstallId = record.InstallId, Root = root, Source = source, ClientPath = record.Client,
                ClientVersion = facts.Version, ReleaseVersion = record.ReleaseVersion,
                Files = new Dictionary<string, string>(facts.Files), Payload = payload
            };

            if (space.Kind == UpgradeSpaceKind.WithRollback)
            {
                CopyPatchAndVerify(source, files, stage, next, o.Bundle, o.Progress, o.Cancel);
                o.Progress("Swapping in the updated client copy…");
                var backupRecord = new ClientBackupRecord {
                    Schema = ClientBackupRecord.CurrentSchema, InstallId = record.InstallId, ClientVersion = record.ClientVersion,
                    ReleaseVersion = record.ReleaseVersion, BackupPath = backup, Bytes = currentBytes,
                    Files = new Dictionary<string, string>(record.Files),
                    IdentityFiles = record.IdentityFiles == null ? null : new Dictionary<string, string>(record.IdentityFiles),
                    Payload = record.Payload, Utc = DateTime.UtcNow.ToString("o")
                };
                string stateDir = Path.Combine(root, "state"); Directory.CreateDirectory(stateDir);
                string pendingBackupPath = PendingBackupRecordPath(root), backupPath = BackupRecordPath(root);
                Json.Save(pendingBackupPath, backupRecord);
                bool movedOld = false;
                try
                {
                    Directory.Move(record.Client, backup);
                    movedOld = true;
                    Directory.Move(stage, record.Client);
                    Json.Save(Path.Combine(root, "install.json"), next);
                    if (File.Exists(backupPath)) File.Replace(pendingBackupPath, backupPath, null); else File.Move(pendingBackupPath, backupPath);
                }
                catch
                {
                    // Restore old copy if the swap failed before install.json was committed.
                    if (movedOld && !Directory.Exists(record.Client) && Directory.Exists(backup))
                    {
                        try { Directory.Move(backup, record.Client); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                    }
                    if (File.Exists(pendingBackupPath)) try { File.Delete(pendingBackupPath); } catch (IOException) { }
                    throw;
                }
                string[] newPrograms = FirewallPlan.Programs(next);
                return new ClientUpgradeResult {
                    Record = next, PreviousVersion = previousVersion, BackupCreated = true, BackupBytes = currentBytes,
                    FirewallUpdateNeeded = !oldPrograms.SequenceEqual(newPrograms, StringComparer.OrdinalIgnoreCase)
                };
            }
            else
            {
                // Low-disk path: publish install.pending.json BEFORE deleting the old copy so Recover() can finish after any interruption.
                o.Progress("Removing old client copy (saves are kept)…");
                string pendingPath = Path.Combine(root, "install.pending.json");
                string installPath = Path.Combine(root, "install.json");
                Json.Save(pendingPath, next);
                File.Delete(installPath);
                DeleteOwnedCopy(record.Client, record.InstallId);
                try
                {
                    CopyPatchAndVerify(source, files, stage, next, o.Bundle, o.Progress, o.Cancel);
                    Json.Save(pendingPath, next);
                    Directory.Move(stage, record.Client);
                    File.Move(pendingPath, installPath);
                }
                catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is InvalidOperationException)
                {
                    throw new InvalidOperationException("Client upgrade stopped; your saves were preserved. " + Installer.RecoveryStep(root), error);
                }
                string[] newPrograms = FirewallPlan.Programs(next);
                return new ClientUpgradeResult {
                    Record = next, PreviousVersion = previousVersion, BackupCreated = false, BackupBytes = 0,
                    FirewallUpdateNeeded = !oldPrograms.SequenceEqual(newPrograms, StringComparer.OrdinalIgnoreCase)
                };
            }
        }

        static void CopyPatchAndVerify(string source, string[] files, string stage, InstallRecord record, string bundle, Action<string> progress, CancellationToken cancel)
        {
            string prefix = source + Path.DirectorySeparatorChar;
            Directory.CreateDirectory(stage);
            File.WriteAllText(Path.Combine(stage, InstallRecord.Marker), record.InstallId);
            try
            {
                for (int i = 0; i < files.Length; i++)
                {
                    cancel.ThrowIfCancellationRequested();
                    string relative = files[i].Substring(prefix.Length).Replace(Path.DirectorySeparatorChar, '/');
                    if (i == 0 || i == files.Length - 1 || (i + 1) % 25 == 0)
                        progress("Copying and verifying client files " + (i + 1) + " of " + files.Length + "…");
                    string target = Safety.Child(stage, relative);
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    var before = new FileInfo(files[i]); long length = before.Length; DateTime written = before.LastWriteTimeUtc;
                    string hash = FsOps.CopyHashed(files[i], target, cancel);
                    before.Refresh();
                    if (before.Length != length || before.LastWriteTimeUtc != written || Hashes.FileHash(target) != hash)
                        throw new InvalidOperationException("Client changed during copying. Quit Battle.net and try again.");
                    if (record.Files.ContainsKey(relative) && !Safety.Same(record.Files[relative], hash))
                        throw new InvalidOperationException("Client changed during copying. Quit Battle.net and try again.");
                    if (relative.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) record.Files[relative] = hash;
                }
                progress("Verifying the updated copy…");
                Hashes.Verify(source, record.Files);
                Hashes.Verify(stage, record.Files);
                cancel.ThrowIfCancellationRequested();
                record.IdentityFiles = ClientIdentity.Apply(stage);
                progress("Adding SoloStone's offline files…");
                foreach (var row in record.Payload.Files)
                {
                    string target = Safety.Child(stage, row.Key);
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    File.Copy(Safety.Child(Path.Combine(bundle, "payload"), row.Key), target, false);
                }
                record.Payload.Verify(stage);
            }
            catch
            {
                if (Directory.Exists(stage) && InstallRecord.OwnsCopy(stage, record.InstallId))
                    try { FsOps.DeleteTree(stage); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                throw;
            }
        }

        public static ClientRollbackResult RestoreBackup(string root, IEnumerable<string> registered, Action<string> progress = null)
        {
            root = Safety.Canonical(root);
            if (HasPendingReleaseUpdate(root)) throw new InvalidOperationException(PendingReleaseUpdate);
            var record = InstallRecord.Load(root);
            Safety.Destinations(record, registered);
            var backup = LoadBackup(root);
            if (backup == null || backup.InstallId != record.InstallId || !Safety.Same(backup.BackupPath, record.Backup))
                throw new InvalidOperationException("No backed-up client copy is available to roll back to.");
            if (!BackupMatchesApp(backup, record))
                throw new InvalidOperationException("The backed-up client copy belongs to a different SoloStone release.");
            Safety.NoLinks(backup.BackupPath);
            if (!Directory.Exists(backup.BackupPath) || !InstallRecord.OwnsCopy(backup.BackupPath, record.InstallId))
                throw new InvalidOperationException("The backed-up client copy is missing or no longer carries SoloStone's marker.");
            progress?.Invoke("Verifying the backed-up client copy…");
            Hashes.Verify(backup.BackupPath, backup.Files);
            backup.Payload.Verify(backup.BackupPath);
            if (backup.IdentityFiles != null) ClientIdentity.Verify(backup.BackupPath, backup.IdentityFiles);
            ConfigRepair.ResumeBackup(record);

            string[] currentPrograms = FirewallPlan.Programs(record);
            FirewallPlan.RememberPrograms(record);
            var restored = new InstallRecord {
                Schema = InstallRecord.CurrentSchema, InstallId = record.InstallId, Root = root, Source = record.Source, ClientPath = record.Client,
                ClientVersion = backup.ClientVersion, ReleaseVersion = record.ReleaseVersion,
                Files = new Dictionary<string, string>(backup.Files), IdentityFiles = backup.IdentityFiles, Payload = backup.Payload
            };
            string[] restoredPrograms = FirewallPlan.Programs(restored);
            string trash = TrashOf(record.Client);
            Safety.NoLinks(trash);
            if (Directory.Exists(trash))
            {
                if (!InstallRecord.OwnsCopy(trash, record.InstallId))
                    throw new InvalidOperationException("An unexpected folder blocks client rollback (" + trash + ").");
                DeleteOwnedCopy(trash, record.InstallId);
            }
            progress?.Invoke("Restoring Hearthstone " + backup.ClientVersion + "…");
            bool movedCurrent = false;
            try
            {
                Directory.Move(record.Client, trash);
                movedCurrent = true;
                Directory.Move(backup.BackupPath, record.Client);
                Json.Save(Path.Combine(root, "install.json"), restored);
            }
            catch
            {
                if (movedCurrent && !Directory.Exists(record.Client) && Directory.Exists(trash))
                    try { Directory.Move(trash, record.Client); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                throw;
            }
            string recordPath = BackupRecordPath(root);
            if (File.Exists(recordPath)) File.Delete(recordPath);
            DeleteOwnedCopy(trash, record.InstallId);
            return new ClientRollbackResult {
                Record = restored, RestoredVersion = backup.ClientVersion, ReplacedVersion = record.ClientVersion,
                FirewallUpdateNeeded = !currentPrograms.SequenceEqual(restoredPrograms, StringComparer.OrdinalIgnoreCase)
            };
        }

        public static long DeleteBackup(string root, IEnumerable<string> registered)
        {
            root = Safety.Canonical(root);
            var record = InstallRecord.Load(root);
            Safety.Destinations(record, registered);
            var backup = LoadBackup(root);
            if (backup == null || backup.InstallId != record.InstallId || !Safety.Same(backup.BackupPath, record.Backup))
                throw new InvalidOperationException("There is no backed-up client copy to delete.");
            Safety.NoLinks(backup.BackupPath);
            long freed = backup.Bytes;
            if (Directory.Exists(backup.BackupPath))
            {
                if (!InstallRecord.OwnsCopy(backup.BackupPath, record.InstallId))
                    throw new InvalidOperationException("The backup folder does not carry SoloStone's marker. It was left in place.");
                Safety.Tree(backup.BackupPath).ToArray();
                DeleteOwnedCopy(backup.BackupPath, record.InstallId);
            }
            string recordPath = BackupRecordPath(root);
            if (File.Exists(recordPath)) File.Delete(recordPath);
            return freed;
        }

        // Called by Uninstall and before starting a fresh client upgrade so at most one backup copy ever exists.
        internal static void RemoveOwnedBackupIfPresent(string root, InstallRecord record)
        {
            string backup = record.Backup;
            Safety.NoLinks(backup);
            if (Directory.Exists(backup) && InstallRecord.OwnsCopy(backup, record.InstallId))
            {
                Safety.Tree(backup).ToArray();
                DeleteOwnedCopy(backup, record.InstallId);
            }
            string recordPath = BackupRecordPath(root);
            if (File.Exists(recordPath)) File.Delete(recordPath);
            string pendingPath = PendingBackupRecordPath(root);
            if (File.Exists(pendingPath)) File.Delete(pendingPath);
        }

        // Removes the marker last so an interrupted delete stays recognizable as owned by SoloStone.
        internal static void DeleteOwnedCopy(string folder, string installId)
        {
            if (!Directory.Exists(folder)) return;
            if (!InstallRecord.OwnsCopy(folder, installId))
                throw new InvalidOperationException("Folder does not carry SoloStone's marker (" + folder + ").");
            string marker = Path.Combine(folder, InstallRecord.Marker);
            foreach (string entry in Directory.GetFileSystemEntries(folder))
                if (!Safety.Same(entry, marker)) FsOps.DeleteTree(entry);
            File.Delete(marker);
            Directory.Delete(folder);
        }
    }
}
