using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;

namespace SoloStone
{
    // Written before copying or renaming. Pending metadata is validated without requiring a live copy.
    [DataContract]
    public sealed class MacTransaction
    {
        [DataMember] public string Kind;
        [DataMember] public string Incoming;
        [DataMember] public string Previous;
        [DataMember] public bool Ready;
        [DataMember] public ClientBackupRecord Backup;
        // Rollback only: the app bundle whose payload follows the restored copy forward, applied and verified
        // on record.Client before tx.Previous is retired. Null when no bundle swap is needed.
        [DataMember] public string BundleDir;
#if MAC_TRANSACTION_TESTS
        internal static Action<string> Checkpoint;
#endif
        static void At(string step) {
#if MAC_TRANSACTION_TESTS
            Checkpoint?.Invoke(step);
#endif
        }
        internal const string Pending = "state/mac-install.pending.json";
        internal static string Journal(string root) => Path.Combine(root, "state", "mac-transaction.json");

        internal static void RequireAbsent(string path)
        {
            Safety.NoLinks(path);
            if (Directory.Exists(path) || File.Exists(path))
                throw new InvalidOperationException("A transaction path already exists; no files were removed: " + path);
        }

        internal static void RequireOwned(string path, string id)
        {
            Safety.NoLinks(path);
            if (!InstallRecord.OwnsCopy(path, id))
                throw new InvalidOperationException("Copy ownership could not be verified; no files were removed: " + path);
        }

        internal static void DeleteOwned(string path, string id)
        {
            Safety.NoLinks(path);
            if (!Directory.Exists(path)) { if (File.Exists(path)) RequireAbsent(path); return; }
            // A kill after the marker's deletion leaves an empty shell (UpdateEngine.DeleteClientScratch): no copy is left to verify.
            if (!Directory.EnumerateFileSystemEntries(path).Any()) { Directory.Delete(path); return; }
            RequireOwned(path, id);
            ClientUpgrade.DeleteOwnedCopy(path, id);
        }

        // True while an interrupted transaction waits for recovery: its journal, its pending record, or the first launcher's marker.
        internal static bool HasPending(string root) => File.Exists(Journal(root)) || File.Exists(Path.Combine(root, Pending))
            || File.Exists(Path.Combine(root, "state", "client-backup.pending.json"));

        // The recorded hashes cover the pinned files only. A copy is published, restored or started as the client only when
        // the whole client is in it, which is the same check the player's own folder passes before it is copied.
        internal static void RequireComplete(string copy, string lead)
        {
            string problem = MacHost.SourceCompletenessProblem(copy);
            if (problem != null) throw new InvalidOperationException(lead + " " + problem);
        }

        static bool IsSha256(string value) => value != null && value.Length == 64
            && value.All(c => (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F'));

        // Every pinned client file must be recorded with a valid SHA-256 hash: a copy whose pinned files
        // are missing or malformed can be neither checked nor started, so it is never accepted.
        static bool HasPinnedFiles(Dictionary<string, string> files) => files != null && files.Values.All(IsSha256)
            && ClientFacts.MacPinnedFiles.All(file => files.TryGetValue(file, out string hash) && IsSha256(hash));

        static bool HasValidPayloadMetadata(Payload p) =>
            p != null && p.Schema == 1 && !string.IsNullOrEmpty(p.DoorstopVersion) && !string.IsNullOrEmpty(p.SourceRevision)
            && p.Files != null && p.Files.Count > 0 && p.Files.Values.All(IsSha256)
            && p.Files.ContainsKey("libdoorstop.dylib") && p.Files.ContainsKey("client.config")
            && p.Files.ContainsKey("BepInEx/core/BepInEx.dll") && p.Files.ContainsKey("BepInEx/core/BepInEx.Preloader.dll")
            && p.Files.ContainsKey("BepInEx/unstripped_corlib/mscorlib.dll") && p.Files.ContainsKey("BepInEx/core/0Harmony.dll")
            && p.Files.ContainsKey(PublicNames.PluginPayloadPath) && p.Files.ContainsKey("BepInEx/plugins/SabberStoneCore.dll")
            && p.Files[PublicNames.PluginPayloadPath] == p.PluginSha256
            && p.Files["BepInEx/plugins/SabberStoneCore.dll"] == p.EngineSha256;

        static bool HasPinnedFiles(ClientBackupRecord backup) => HasPinnedFiles(backup?.Files);

        static void RequirePinnedFiles(InstallRecord record, string lead)
        {
            if (!HasPinnedFiles(record.Files))
                throw new InvalidOperationException(lead + " Recovery metadata was preserved.");
        }

        // The location a backup record must point at: this installation's backup path, or the timestamped
        // sibling name the first macOS launcher used.
        static void RequireBackupLocation(InstallRecord record, ClientBackupRecord backup)
        {
            string name = Path.GetFileName(backup.BackupPath);
            bool legacy = name.StartsWith("client-backup-", StringComparison.Ordinal)
                && DateTime.TryParseExact(name.Substring(14), "yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None, out _);
            if (!Safety.Same(backup.BackupPath, record.Backup)
                && !(legacy && Safety.Same(Path.GetDirectoryName(backup.BackupPath), Path.GetDirectoryName(record.Client))))
                throw new InvalidOperationException("Client backup path does not match this installation.");
            Safety.NoLinks(backup.BackupPath);
        }

        // Metadata and location only, enough to know a backup record is this installation's to delete. An
        // interrupted delete can leave an empty shell or partial metadata behind, so retirement must still work;
        // ownership is required only while a non-empty copy is there to own.
        internal static void ValidateBackupPath(InstallRecord record, ClientBackupRecord backup)
        {
            if (backup == null || backup.Schema != ClientBackupRecord.CurrentSchema
                || backup.InstallId != record.InstallId || string.IsNullOrEmpty(backup.BackupPath))
                throw new InvalidOperationException("Invalid client backup record.");
            RequireBackupLocation(record, backup);
            if (Directory.Exists(backup.BackupPath) && Directory.EnumerateFileSystemEntries(backup.BackupPath).Any())
                RequireOwned(backup.BackupPath, record.InstallId);
        }

        static bool HasValidIdentityMetadata(Dictionary<string, string> id) =>
            id != null && id.Count == ClientIdentity.Paths.Length
            && ClientIdentity.Paths.All(p => id.TryGetValue(p, out string hash) && IsSha256(hash));

        // The metadata a restore reads: also every pinned file and the payload description, but not the copy
        // itself, because a rollback's backup folder becomes the client during recovery and is then gone.
        internal static void ValidateBackupRecord(InstallRecord record, ClientBackupRecord backup)
        {
            if (backup == null || backup.Schema != ClientBackupRecord.CurrentSchema || backup.Files == null || backup.Files.Count == 0
                || !HasPinnedFiles(backup) || !HasValidIdentityMetadata(backup.IdentityFiles)
                || !HasValidPayloadMetadata(backup.Payload) || backup.InstallId != record.InstallId
                || string.IsNullOrEmpty(backup.BackupPath))
                throw new InvalidOperationException("Invalid client backup record.");
            RequireBackupLocation(record, backup);
        }

        // Everything a restore needs: valid metadata and a non-empty owned copy on disk.
        internal static void ValidateBackupForRestore(InstallRecord record, ClientBackupRecord backup)
        {
            ValidateBackupRecord(record, backup);
            if (!Directory.Exists(backup.BackupPath) || !Directory.EnumerateFileSystemEntries(backup.BackupPath).Any())
                throw new InvalidOperationException("The client backup copy is missing or empty. It was not restored.");
            RequireOwned(backup.BackupPath, record.InstallId);
        }

        // A rollback's restored copy still carries the backup payload; the transaction's own app bundle
        // follows it in place. The bundle is verified from disk (a corrupt bundle stops recovery before
        // anything is deleted), the pending record must name exactly that bundle, and a copy that already
        // carries it is left alone. Applied before tx.Previous is retired, so every crash window keeps a
        // client whose payload can read the player's saves.
        static void ApplyBundledPayload(InstallRecord record, MacTransaction tx)
        {
            if (record.Payload?.Files == null)
                throw new InvalidOperationException("The pending record's payload metadata is missing. Recovery metadata was preserved.");
            // Always prune backup-only payload files first (without swallowing deletion errors) so obsolete plugin DLLs never survive rollback.
            if (tx.Backup?.Payload?.Files != null)
                foreach (string oldRel in tx.Backup.Payload.Files.Keys)
                {
                    if (record.Payload.Files.ContainsKey(oldRel)) continue;
                    string oldDst = Safety.Child(record.Client, oldRel);
                    Safety.NoLinks(oldDst);
                    if (File.Exists(oldDst)) File.Delete(oldDst);
                }
            // If the replacement payload is already verified on disk (e.g., crash after copy, before retiring tx.Previous),
            // recovery completes without needing the original app bundle to still exist at tx.BundleDir.
            try { record.Payload.Verify(record.Client); return; } catch { }
            var bundled = MacInstaller.LoadBundledPayload(tx.BundleDir);
            if (!Hashes.SameSet(record.Payload.Files, bundled.Files))
                throw new InvalidOperationException("The pending record's payload does not match the app bundle. Recovery metadata was preserved.");
            foreach (var entry in bundled.Files)
            {
                string src = Safety.Child(tx.BundleDir, entry.Key);
                string dst = Safety.Child(record.Client, entry.Key);
                Directory.CreateDirectory(Path.GetDirectoryName(dst));
                File.Copy(src, dst, true);
            }
            bundled.Verify(record.Client);
        }

        internal static MacTransaction Begin(InstallRecord record, string kind, ClientBackupRecord backup = null, string bundleDir = null)
        {
            string root = record.Root;
            RequireAbsent(Journal(root));
            RequireAbsent(Path.Combine(root, Pending));
            var tx = new MacTransaction { Kind = kind,
                Incoming = kind == "rollback" ? backup.BackupPath : record.Stage,
                Previous = kind == "setup" ? null : kind == "upgrade" ? record.Backup : record.Client + ".solostone-replacing",
                Backup = backup, BundleDir = kind == "rollback" ? bundleDir : null };
            if (kind == "rollback") ValidateBackupForRestore(record, backup);
            else RequireAbsent(tx.Incoming);
            if (tx.Previous != null) RequireAbsent(tx.Previous);
            Atomic.Save(Path.Combine(root, Pending), record);
            At("pending");
            Atomic.Save(Journal(root), tx);
            At("journal");
            if (kind != "rollback") {
                Directory.CreateDirectory(tx.Incoming);
                File.WriteAllText(Path.Combine(tx.Incoming, InstallRecord.Marker), record.InstallId + "\n");
            }
            return tx;
        }

        internal void Commit(InstallRecord record)
        {
            // Everything is checked before the journal says Ready, so recovery never inherits a copy that was
            // never whole: a partial record, or staging that is not owned, not intact or not complete, stops
            // the commit with nothing published and staging still recoverable as an interrupted transaction.
            if (!HasPinnedFiles(record.Files))
                throw new InvalidOperationException("The prepared client's pinned files are not all recorded. Nothing was published.");
            RequireOwned(Incoming, record.InstallId);
            // A rollback's incoming copy is the backup itself and still carries the backup payload; the
            // replacement bundle is applied on record.Client by recovery, after the copy is in place.
            Payload incomingPayload = Kind == "rollback" && Backup != null ? Backup.Payload : record.Payload;
            Hashes.Verify(Incoming, record.Files);
            ClientIdentity.Verify(Incoming, record.IdentityFiles);
            incomingPayload.Verify(Incoming);
            RequireComplete(Incoming, "The prepared client copy is incomplete. Nothing was published.");
            // A rollback's bundle must prove itself before the journal says Ready: a corrupt bundle stops the
            // swap here, with both copies and the backup record untouched.
            if (Kind == "rollback" && !string.IsNullOrEmpty(BundleDir))
                MacInstaller.LoadBundledPayload(BundleDir);
            Atomic.Save(Path.Combine(record.Root, Pending), record);
            Ready = true;
            Atomic.Save(Journal(record.Root), this);
            At("ready");
            Recover(record.Root);
        }

        static string RecoverLegacy(string root)
        {
            string pending = Path.Combine(root, "state", "client-backup.pending.json");
            Safety.NoLinks(pending);
            if (!File.Exists(Path.Combine(root, "install.json"))) {
                // Unresolved legacy metadata with no installation is a blocked recovery, never a fresh setup.
                if (File.Exists(pending))
                    throw new InvalidOperationException("Interrupted legacy update metadata exists without install.json. "
                        + "SoloStone cannot finish it; nothing was changed. Remove " + pending + " or reinstall SoloStone.");
                return null;
            }
            var record = InstallRecord.ReadRecord(root, "install.json");
            RequirePinnedFiles(record, "The installation record is missing pinned client file hashes.");
            string trash = record.Client + ".solostone-replacing";
            Safety.NoLinks(trash);
            if (!File.Exists(pending) && !Directory.Exists(trash)) return null;
            ClientBackupRecord backup = null;
            if (File.Exists(pending)) {
                backup = Json.Read<ClientBackupRecord>(pending);
                // The backup folder itself is not required yet: while the client is still in place the pending
                // record is only stale cleanup, and its copy is checked below when it is really needed.
                ValidateBackupRecord(record, backup);
            }
            if (!Directory.Exists(record.Client)) {
                string previous = Directory.Exists(trash) ? trash : backup?.BackupPath;
                if (previous == null || !Directory.Exists(previous))
                    throw new InvalidOperationException("The interrupted update's previous copy is missing. Recovery metadata was preserved.");
                RequireOwned(previous, record.InstallId);
                Hashes.Verify(previous, record.Files);
                RequireComplete(previous, "The interrupted update's previous copy is incomplete. Recovery metadata was preserved.");
                Directory.Move(previous, record.Client);
            }
            // Never discard the old recovery pointer while client and metadata still disagree.
            RequireOwned(record.Client, record.InstallId);
            Hashes.Verify(record.Client, record.Files);
            ClientIdentity.Verify(record.Client, record.IdentityFiles);
            record.Payload.Verify(record.Client);
            // The client of record is published, and the trash is deleted, only once the copy is whole on disk.
            RequireComplete(record.Client, "The interrupted update's client copy is incomplete. Recovery metadata was preserved.");
            Atomic.Save(Path.Combine(root, "install.json"), record);
            if (Directory.Exists(trash)) DeleteOwned(trash, record.InstallId);
            if (File.Exists(pending)) File.Delete(pending);
            return "Restored the previous client copy after an interrupted update.";
        }

        internal static string Recover(string root)
        {
            string journal = Journal(root), pending = Path.Combine(root, Pending);
            Safety.NoLinks(journal);
            if (!File.Exists(journal)) {
                // A crash between publishing metadata and the journal cannot have created a copy.
                if (File.Exists(pending)) { InstallRecord.ReadRecord(root, Pending); File.Delete(pending); }
                return RecoverLegacy(root);
            }
            var record = InstallRecord.ReadRecord(root, Pending);
            RequirePinnedFiles(record, "The installation record is missing pinned client file hashes.");
            var tx = Json.Read<MacTransaction>(journal);
            if (tx.Kind != "setup" && tx.Kind != "upgrade" && tx.Kind != "rollback")
                throw new InvalidOperationException("Invalid macOS transaction kind.");
            string expectedPrevious = tx.Kind == "setup" ? null : tx.Kind == "upgrade" ? record.Backup : record.Client + ".solostone-replacing";
            if (tx.Kind == "upgrade") ValidateBackupPath(record, tx.Backup);
            // A rollback's backup folder becomes the client during recovery, so only its metadata is required
            // here; the copy itself is verified below, before anything is moved.
            else if (tx.Kind == "rollback") ValidateBackupRecord(record, tx.Backup);
            if (tx.Incoming != (tx.Kind == "rollback" ? tx.Backup.BackupPath : record.Stage) || tx.Previous != expectedPrevious)
                throw new InvalidOperationException("Invalid macOS transaction paths.");
            Safety.NoLinks(record.Client);
            Safety.NoLinks(tx.Incoming);
            if (tx.Previous != null) Safety.NoLinks(tx.Previous);
            if (!tx.Ready) {
                if (tx.Kind != "rollback") DeleteOwned(tx.Incoming, record.InstallId);
            } else {
                // An upgrade's backup is published for rollback only after recovery succeeds, so its metadata
                // must already be whole here: a backup missing pinned hashes, its payload or its location is
                // refused BEFORE the client is moved aside or install.json is published, so recovery is never
                // stranded with the old copy gone and a backup it cannot vouch for.
                if (tx.Kind == "upgrade") ValidateBackupRecord(record, tx.Backup);
                // A ready transaction whose prepared copy fails validation can only abort cleanly while the
                // original client is untouched: then the bad copy (a leftover from an earlier bug, since Commit
                // checks this first) is removed and the transaction is cleared instead of blocking recovery
                // forever. A rollback, or a client already moved aside, keeps every copy and the journal.
                bool originalUntouched = tx.Kind == "setup" || Directory.Exists(record.Client);
                if (Directory.Exists(tx.Incoming)) {
                    // A rollback's incoming copy is the backup itself and still carries the backup payload;
                    // the pending record already names the replacement bundle, so the backup's own metadata
                    // is what this copy is checked against.
                    bool isRollback = tx.Kind == "rollback";
                    var incomingFiles = isRollback ? tx.Backup.Files : record.Files;
                    var incomingIdentity = isRollback ? tx.Backup.IdentityFiles : record.IdentityFiles;
                    var incomingPayload = isRollback ? tx.Backup.Payload : record.Payload;
                    try {
                        RequireOwned(tx.Incoming, record.InstallId);
                        Hashes.Verify(tx.Incoming, incomingFiles);
                        ClientIdentity.Verify(tx.Incoming, incomingIdentity);
                        incomingPayload.Verify(tx.Incoming);
                        // Last check before the current copy is moved aside: a copy that is whole by hash but not whole on disk never becomes the client.
                        RequireComplete(tx.Incoming, "The prepared client copy is incomplete. Recovery left every copy in place; nothing was changed.");
                    }
                    catch (Exception e) when (tx.Kind != "rollback" && originalUntouched && e is InvalidOperationException) {
                        // Persist the abort BEFORE deleting the staging copy: a crash between the two sees
                        // Ready == false on the next recovery and finishes the cleanup instead of treating
                        // the intact original client as an already-moved incoming copy.
                        tx.Ready = false;
                        Atomic.Save(journal, tx);
                        At("abort-invalid");
                        DeleteOwned(tx.Incoming, record.InstallId);
                        At("cleanup");
                        File.Delete(journal);
                        File.Delete(pending);
                        return "Removed an invalid prepared client copy; the installation was left unchanged.";
                    }
                    if (Directory.Exists(record.Client)) {
                        if (tx.Kind == "setup") Directory.Delete(record.Client); // only an empty selected target
                        else {
                            RequireOwned(record.Client, record.InstallId);
                            RequireAbsent(tx.Previous);
                            Directory.Move(record.Client, tx.Previous);
                            At("previous-moved");
                        }
                    }
                    Directory.Move(tx.Incoming, record.Client);
                    At("incoming-moved");
                }
                // A rollback's bundle follows the restored copy forward inside the transaction: applied and
                // verified here, BEFORE the previous copy is retired, so no crash window ever leaves the
                // client with a payload that cannot read the player's saves.
                if (tx.Kind == "rollback" && !string.IsNullOrEmpty(tx.BundleDir))
                    ApplyBundledPayload(record, tx);
                RequireOwned(record.Client, record.InstallId);
                Hashes.Verify(record.Client, record.Files);
                ClientIdentity.Verify(record.Client, record.IdentityFiles);
                record.Payload.Verify(record.Client);
                // Even a copy an earlier crash already moved in must be whole on disk before it is published
                // as the client of record and the previous copy is retired.
                RequireComplete(record.Client, "The recovered client copy is incomplete. Recovery metadata was preserved.");
                Atomic.Save(Path.Combine(root, "install.json"), record);
                At("record");
                if (tx.Kind == "upgrade") {
                    // The old client sits at the backup path by now, so the record that is published for
                    // rollback must describe a whole owned copy.
                    ValidateBackupForRestore(record, tx.Backup);
                    Atomic.Save(ClientUpgrade.BackupRecordPath(root), tx.Backup);
                } else if (tx.Kind == "rollback") {
                    File.Delete(ClientUpgrade.BackupRecordPath(root));
                    DeleteOwned(tx.Previous, record.InstallId);
                }
            }
            // Journal is the commit boundary; leave it intact on every failure above.
            At("cleanup");
            File.Delete(journal);
            File.Delete(pending);
            return tx.Ready ? "Completed an interrupted client transaction." : "Removed an owned incomplete client copy.";
        }
    }
}
