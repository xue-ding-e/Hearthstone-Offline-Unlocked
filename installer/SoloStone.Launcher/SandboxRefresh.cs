using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace SoloStone
{
    // A local Mods installation owns two program assemblies. An upgrade of those assemblies
    // must not recopy the game, touch custom mods, update a save, or replace a different loader.
    internal static class SandboxRefresh
    {
        private const string Engine = "BepInEx/plugins/SabberStoneCore.dll";
        private static readonly string[] Managed = { Engine, PublicNames.PluginPayloadPath };

        internal static bool Apply(string root, string bundle, IEnumerable<string> registered, Func<ClientFacts, Verdict> check)
        {
            var record = InstallRecord.Load(root);
            SandboxIdentity.CheckCopy(record, SandboxIdentity.Mods, record.InstallId);
            Safety.Destinations(record, registered);
            var facts = ClientFacts.Read(record.Client);
            var verdict = check(facts);
            if (verdict == null || !verdict.Exact || verdict.Kind != VerdictKind.Allow ||
                record.ClientVersion != facts.Version || facts.Files.Any(row =>
                    !record.Files.TryGetValue(row.Key, out var hash) || !Safety.Same(row.Value, hash)))
                throw new InvalidOperationException("A verified matching client is required for a sandbox program update.");
            // Setup also records every copied executable for its firewall rules, including the embedded browser.
            Hashes.Verify(record.Client, record.Files);
            ClientIdentity.Verify(record.Client, record.IdentityFiles);
            var release = ReleaseInfo.TryRead(bundle) ?? throw new InvalidOperationException("Missing release metadata.");
            var next = Installer.ReadBundlePayload(bundle);
            var prior = record.Payload;
            if (prior == null || string.IsNullOrWhiteSpace(prior.SourceRevision) || string.IsNullOrWhiteSpace(release.Version) ||
                next.SourceRevision != release.SourceRevision || prior.Schema != next.Schema ||
                prior.BepInExVersion != next.BepInExVersion || prior.DoorstopVersion != next.DoorstopVersion ||
                prior.Files == null || prior.Files.Count != next.Files.Count ||
                !Managed.All(key => prior.Files.ContainsKey(key)) ||
                prior.Files[Engine] != prior.EngineSha256 || prior.Files[PublicNames.PluginPayloadPath] != prior.PluginSha256 ||
                prior.Files.Any(row => !next.Files.TryGetValue(row.Key, out var hash) ||
                    (!Managed.Contains(row.Key) && !Safety.Same(row.Value, hash))) ||
                !string.IsNullOrEmpty(PayloadRules.Problem(next.Files.Keys, record.Files.Keys)))
                throw new InvalidOperationException("The offline loader or file list changed. Keep the old copy and prepare a separate installation.");
            if (record.ReleaseVersion == release.Version)
            {
                prior.Verify(record.Client);
                if (!Hashes.SameSet(prior.Files, next.Files) || prior.SourceRevision != next.SourceRevision)
                    throw new InvalidOperationException("The installed version already identifies a different build.");
                return false;
            }

            // A complete backup precedes the first write. After power loss a rerun accepts only the
            // previous or the selected build's hashes, and requires the backup of any replaced file.
            string recordPath = Path.Combine(root, "install.json");
            string before = Hashes.FileHash(recordPath);
            string backup = Path.Combine(root, "backups", "runtime-" + before.Substring(0, 24));
            Safety.NoLinks(backup);
            if (!Directory.Exists(backup))
                prior.Verify(record.Client);
            else
                Hashes.Verify(record.Client, prior.Files.Where(row => !Managed.Contains(row.Key))
                    .ToDictionary(row => row.Key, row => row.Value));
            Directory.CreateDirectory(backup);
            string Old(string key) => Safety.Child(backup, Path.GetFileName(key));
            string Active(string key) => Safety.Child(record.Client, key);
            string NewFile(string key) => Safety.Child(Path.Combine(bundle, "payload"), key);
            byte[] VerifiedBytes(string file, string digest)
            {
                var bytes = File.ReadAllBytes(file);
                using (var sha = SHA256.Create())
                    if (!Safety.Same(FsOps.Hex(sha.ComputeHash(bytes)), digest))
                        throw new InvalidOperationException("A sandbox program file changed during the update.");
                return bytes;
            }
            void Preserve(string file, string name, string digest)
            {
                string saved = Old(name);
                if (!File.Exists(saved))
                    Atomic.Write(saved, VerifiedBytes(file, digest));
                if (!Safety.Same(Hashes.FileHash(saved), digest)) throw new InvalidOperationException("Invalid sandbox rollback file.");
            }
            Preserve(recordPath, "install.json", before);
            foreach (string name in Managed)
            {
                string actual = Hashes.FileHash(Active(name));
                if (!Safety.Same(actual, prior.Files[name]) && !Safety.Same(actual, next.Files[name]))
                    throw new InvalidOperationException("An installed program file was modified. No changes were made.");
                Preserve(Active(name), name, prior.Files[name]);
            }
            try
            {
                foreach (string name in Managed)
                    if (!Safety.Same(Hashes.FileHash(Active(name)), next.Files[name]))
                        Atomic.Write(Active(name), VerifiedBytes(NewFile(name), next.Files[name]));
                next.Verify(record.Client);
                record.Payload = next;
                record.ReleaseVersion = release.Version;
                Atomic.Save(recordPath, record);
                return true;
            }
            catch
            {
                foreach (string name in Managed)
                    if (Safety.Same(Hashes.FileHash(Active(name)), next.Files[name]) &&
                        !Safety.Same(prior.Files[name], next.Files[name]))
                        Atomic.Write(Active(name), VerifiedBytes(Old(name), prior.Files[name]));
                throw;
            }
        }
    }
}
