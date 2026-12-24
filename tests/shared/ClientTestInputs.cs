using System;
using System.IO;
using System.Text.RegularExpressions;

internal static class ClientTestInputs
{
    private static string Build
    {
        get
        {
            string build = Environment.GetEnvironmentVariable("SOLOSTONE_TEST_CLIENT_BUILD");
            if (string.IsNullOrEmpty(build)) return "37.0.0.254477";
            if (!Regex.IsMatch(build, @"\A[0-9]+\.[0-9]+\.[0-9]+\.[0-9]+\z"))
                throw new InvalidDataException("Expected a four-part numeric client version.");
            return build;
        }
    }

    internal static string CardDatabase => Path.Combine("data", "carddb", Build, "cards.json.gz");
    internal static string EffectCensus => Path.Combine("data", "fx", "empty-playeffect-" + Build + ".tsv");
}
