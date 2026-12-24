using System.Security.Cryptography;
using System.Text.Json;
using SoloStone.Server.Protocol;

namespace SoloStone.MatchLab;

// Windows persists the non-exportable signing key in the current user's key store. Only the public
// player numbers, local nicknames and favourites are stored by the UI, never a key or game login.
internal sealed class FriendIdentity : IDisposable
{
    private readonly string file;
    private readonly string slot;
    private ECDsa? key;
    internal string? Number => key == null ? null : PlayerIdentity.Id(key);
    internal string? Name { get; private set; }
    internal Dictionary<string, string> Favorites { get; } = new(StringComparer.Ordinal);
    private sealed record Preferences(string? Name, Dictionary<string, string>? Favorites);

    internal FriendIdentity(bool second, ECDsa? signingKey = null)
    {
        key = signingKey;
        slot = second ? "pair-b" : "main";
        file = Path.Combine(DisplaySettings.Root, "contacts-" + slot + ".json");
        try
        {
            var info = new FileInfo(file);
            if (!info.Exists || info.LinkTarget != null || info.Length > 64 * 1024) return;
            var prefs = JsonSerializer.Deserialize<Preferences>(File.ReadAllBytes(file));
            if (prefs?.Name is { Length: > 0 and <= 32 } name && !name.Any(char.IsControl)) Name = name;
            if (prefs?.Favorites != null)
                foreach (var (id, alias) in prefs.Favorites.Take(128))
                    if (PlayerIdentity.IsId(id) && alias is { Length: > 0 and <= 32 } && !alias.Any(char.IsControl))
                        Favorites[id] = alias;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { }
    }

    internal IdentifyPlayerDto Sign(IdentityNonceDto challenge, string name)
    {
        if (key == null)
        {
            string keyName = "HearthstoneOfflineUnlocked.Challenges.v1." + slot;
            using var native = CngKey.Exists(keyName) ? CngKey.Open(keyName) :
                CngKey.Create(CngAlgorithm.ECDsaP256, keyName, new CngKeyCreationParameters
                    { ExportPolicy = CngExportPolicies.None, KeyUsage = CngKeyUsages.Signing });
            key = new ECDsaCng(native);
        }
        return PlayerIdentity.Sign(key, challenge, name);
    }

    internal void Save(string name)
    {
        if (Favorites.Count > 128) throw new InvalidDataException("favorites_limit");
        Directory.CreateDirectory(DisplaySettings.Root);
        if (new DirectoryInfo(DisplaySettings.Root).LinkTarget != null || new FileInfo(file).LinkTarget != null)
            throw new InvalidDataException("linked_preferences");
        string temp = file + "." + Guid.NewGuid().ToString("N");
        try
        {
            using (var stream = File.Open(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                JsonSerializer.Serialize(stream, new Preferences(name, Favorites));
            File.Move(temp, file, overwrite: true);
            Name = name;
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    public void Dispose() => key?.Dispose();
}
