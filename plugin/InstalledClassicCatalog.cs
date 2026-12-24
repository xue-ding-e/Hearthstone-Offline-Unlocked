#if ENGINE_SOURCE
using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using SabberStoneCore.Loader;

internal static class InstalledClassicCatalog
{
    private static readonly ConditionalWeakTable<CardDbfRecord, string> rules = new ConditionalWeakTable<CardDbfRecord, string>();
    private static readonly FieldInfo localeValues = AccessTools.Field(typeof(DbfLocValue), "m_locValues");

    internal static void BeforeStripLocales(CardDbfRecord __instance)
    {
        if (!ClassicCompatibility.Enabled || __instance.NoteMiniGuid?.StartsWith("VAN_", StringComparison.Ordinal) != true) return;
        try { EngineRules(__instance); }
        // A verified cache can still load. A cold start will report the failed read during catalog setup.
        catch (Exception error) when (!(error is OutOfMemoryException)) { }
    }

    // The pinned CARD table stores enUS first, just as in the offline cache builder.
    // The client keeps its selected language and discards the array when the record loads.
    internal static string EngineRules(CardDbfRecord card) => rules.GetValue(card, record => {
        if (record.TextInHand == null) return string.Empty;
        var values = (string[])localeValues.GetValue(record.TextInHand);
        if (values == null) throw new InvalidOperationException("Classic rules were requested after locale stripping for " + record.NoteMiniGuid);
        return values.Length == 0 ? string.Empty : values[0] ?? string.Empty;
    });

    internal static string Configure(string cacheFolder)
    {
        var index = GameDbf.GetIndex();
        if (!Enum.IsDefined(typeof(VisualsFormatType), "VFT_CLASSIC") || !Enum.IsDefined(typeof(PegasusShared.FormatType), "FT_CLASSIC") ||
            index.GetCardSet(TAG_CARD_SET.VANILLA) == null)
            throw new InvalidOperationException("The client has no Classic format or collection set.");
        string cache = Environment.GetEnvironmentVariable("SOLOSTONE_CLASSIC_MATCH_CACHE");
        if (!string.IsNullOrEmpty(cache)) {
            InstalledClassicDefinitions.InstallPinnedCache(cache, (id, dbf) => index.GetCardRecord(id)?.ID == dbf);
            return "loaded explicit pinned cache";
        }
        return InstalledClassicDefinitions.InstallPinned(cacheFolder, (id, dbf) => index.GetCardRecord(id)?.ID == dbf, ReadInstalled);
    }

    private static InstalledClassicDefinitions ReadInstalled()
    {
        var catalog = new InstalledClassicDefinitions();
        foreach (var card in GameDbf.Card.GetRecords())
        {
            string id = card.NoteMiniGuid;
            if (id != null && id.StartsWith("VAN_", StringComparison.Ordinal))
                catalog.AddCard(card.ID, id, card.Name?.GetString(), EngineRules(card));
        }
        foreach (var record in GameDbf.CardTag.GetRecords())
            catalog.AddTag(record.CardId, record.TagId, record.TagValue, record.IsReferenceTag);
        return catalog;
    }
}
#endif
