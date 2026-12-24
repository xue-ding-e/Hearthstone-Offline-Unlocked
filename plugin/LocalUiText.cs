using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using MiniJSON;

// Cache the resources, not the client's locale: the latter can settle after the first lookup.
internal static class LocalUiText
{
    internal static Func<string> LocaleProvider;
    private static readonly ConcurrentDictionary<string, Lazy<JsonNode>> Tables =
        new ConcurrentDictionary<string, Lazy<JsonNode>>(StringComparer.Ordinal);

    private static JsonNode Load(string locale)
    {
        using (var stream = typeof(LocalUiText).Assembly.GetManifestResourceStream("SoloStone.Ui." + locale + ".json"))
        {
            if (stream == null) return null;
            using (var reader = new StreamReader(stream))
                return Json.Deserialize(reader.ReadToEnd()) as JsonNode;
        }
    }

    private static string Lookup(string locale, string key)
    {
        var table = Tables.GetOrAdd(locale, id => new Lazy<JsonNode>(() => Load(id))).Value;
        return table != null && table.TryGetValue(key, out var text) ? text as string : null;
    }

    internal static string Get(string key, string englishFallback)
    {
        string locale = LocaleProvider?.Invoke();
        if (!string.IsNullOrEmpty(locale) && locale != "enUS")
        {
            string translated = Lookup(locale, key);
            if (!string.IsNullOrEmpty(translated)) return translated;
        }
        return Lookup("enUS", key) ?? englishFallback;
    }

    internal static string Format(string key, string englishFallback, params object[] args) =>
        string.Format(CultureInfo.InvariantCulture, Get(key, englishFallback), args);
}
