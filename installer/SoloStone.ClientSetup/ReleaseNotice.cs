using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace SoloStone.ClientSetup;

// Check only this fork's release tags after the user opts in. Never accept a URL, command, package,
// key, address or executable from JSON. The game and platform remain offline by default.
internal static class ReleaseNotice
{
    private const string Project = "xue-ding-e/Hearthstone-Offline-Unlocked";
    private const string Feed = "https://api.github.com/repos/" + Project + "/releases?per_page=30";
    internal const string Page = "https://github.com/" + Project + "/releases";
    internal static string Current => typeof(ReleaseNotice).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .FirstOrDefault(a => a.Key == "ProgramTag")?.Value ?? "";
    private static readonly Regex Tag = new(@"\Aplatform-v(0|[1-9][0-9]{0,5})\.(0|[1-9][0-9]{0,5})\.(0|[1-9][0-9]{0,5})(?:-preview\.([1-9][0-9]{0,5}))?\z",
        RegexOptions.CultureInvariant);
    [DataContract]
    private sealed class Row
    {
        [DataMember(Name = "draft", IsRequired = true)] public bool Draft { get; set; }
        [DataMember(Name = "prerelease", IsRequired = true)] public bool Preview { get; set; }
        [DataMember(Name = "tag_name", IsRequired = true)] public string Name { get; set; } = "";
    }

    internal static Version? Parse(string? tag)
    {
        if (tag == null || tag.Length > 64) return null;
        var m = Tag.Match(tag);
        return m.Success ? new Version(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value),
            int.Parse(m.Groups[3].Value), m.Groups[4].Success ? int.Parse(m.Groups[4].Value) : int.MaxValue) : null;
    }

    internal static string? Latest(Stream body, string current)
    {
        var installed = Parse(current) ?? throw new InvalidDataException("Unknown local release.");
        string? result = null;
        var best = installed;
        var rows = (Row[]?)new DataContractJsonSerializer(typeof(Row[]),
            new DataContractJsonSerializerSettings { MaxItemsInObjectGraph = 8192 }).ReadObject(body);
        if (rows == null || rows.Length > 30) throw new InvalidDataException("Invalid release list.");
        foreach (var row in rows)
        {
            if (row == null || row.Draft || Parse(row.Name) is not Version version || version <= best ||
                row.Preview != (version.Revision != int.MaxValue) || row.Preview && installed.Revision == int.MaxValue) continue;
            result = row.Name;
            best = version;
        }
        return result;
    }

    internal static async Task<string?> CheckAsync(CancellationToken token)
    {
        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
            { Timeout = TimeSpan.FromSeconds(8), MaxResponseContentBufferSize = 2 * 1024 * 1024 };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Hearthstone-Offline-Unlocked/1.0");
        http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        using var response = await http.GetAsync(Feed, token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        using var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
        return Latest(stream, Current);
    }
}
