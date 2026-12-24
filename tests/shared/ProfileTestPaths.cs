// The macOS profile guard compares physical paths. On a Linux worker /var/tmp belongs
// to the job itself. Never redirect it to a different writable or privileged directory.
internal static class ProfileTestPaths
{
    internal static string Canonical(string path)
    {
        const string prefix = "/var/";
        if (!OperatingSystem.IsMacOS() || !path.StartsWith(prefix, StringComparison.Ordinal))
            return path;
        var target = Directory.ResolveLinkTarget("/var", returnFinalTarget: true);
        return target == null ? path : Path.Combine(target.FullName, path[prefix.Length..]);
    }
}
