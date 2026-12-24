namespace SoloStone.Server.Protocol;

// Wire identifiers, shared by the operator and players. Availability is negotiated per realm.
public static class PlayerFormats
{
    public const string Standard = "standard-violet-hold-2026-09";
    public const string Wild = "wild-violet-hold-2026-09";
    public const string Classic = "classic-2014-v1";

    public static string RulesetFor(string mode) => mode switch
    {
        "standard_casual" or "standard_ranked" => Standard,
        "wild_ranked" => Wild,
        "classic_casual" => Classic,
        _ => throw new ArgumentException("Unknown player mode", nameof(mode))
    };
}
