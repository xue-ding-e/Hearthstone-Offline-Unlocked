#if ENGINE_SOURCE
using System.Xml.Linq;

// #184 / #272 collection checks: Classic/Core reprint merging and the persisted remove-card tip flag.
internal static class ReprintMergeChecks
{
    internal static void Run()
    {
        void Check(bool value, string label) { if (!value) throw new Exception("ReprintMerge: " + label); }

        // The reported pair: Classic Frostbolt reprints as the Core unlock CORE_CS2_024 (#184's exact cards).
        Check(LocalProfile.ClassicReprints.TryGetValue("CS2_024", out string frostboltCore) && frostboltCore == "CORE_CS2_024",
            "Classic Frostbolt maps to its Core reprint");

        // Retail's FilterOutCardWithCoreOrWondersCounterparts compares the two printings' owned counts from the tiles
        // the search kept; Listed answers from that filtered result and -1 marks a tile the search removed.
        Func<string, int, int> Listed(params (string Id, int Premium, int Owned)[] tiles) => (id, premium) =>
        {
            foreach (var tile in tiles)
                if (tile.Id == id && tile.Premium == premium) return tile.Owned;
            return -1;
        };
        // Core at its full playset folds the Classic printing away (a save owning the Classic playset always holds the
        // Core reprint at full playset too, #87 grant, so the reported duplicate collapses to one entry).
        Check(NativeUIProjection.MergesIntoCoreReprint("CS2_024", 0, 2, Listed(("CS2_024", 0, 2), ("CORE_CS2_024", 0, 2)))
            && NativeUIProjection.MergesIntoCoreReprint("CS2_024", 0, 2, Listed(("CS2_024", 0, 2), ("CORE_CS2_024", 0, 3))),
            "fully owned Core reprint folds the Classic printing away");
        // Below the playset with a Classic copy owned, both tiles stay: the Classic tile still completes the copy-group
        // playset for deck building, exactly as retail's counterpart filter keeps it (1 Core + 1 Classic, 1 + 2).
        Check(!NativeUIProjection.MergesIntoCoreReprint("CS2_024", 0, 1, Listed(("CS2_024", 0, 1), ("CORE_CS2_024", 0, 1)))
            && !NativeUIProjection.MergesIntoCoreReprint("CS2_024", 0, 2, Listed(("CS2_024", 0, 2), ("CORE_CS2_024", 0, 1))),
            "partial Core reprint keeps the Classic tile a player still owns");
        // Only the Core side owned below the playset (1 non-Legendary Core copy + 0 Classic): retail folds the unowned
        // Classic tile, whose copies the Core tile already covers.
        Check(NativeUIProjection.MergesIntoCoreReprint("CS2_024", 0, 0, Listed(("CS2_024", 0, 0), ("CORE_CS2_024", 0, 1))),
            "unowned Classic printing folds below the Core playset");
        Check(!NativeUIProjection.MergesIntoCoreReprint("CS2_024", 0, 1, Listed(("CS2_024", 0, 1), ("CORE_CS2_024", 0, 0)))
            && !NativeUIProjection.MergesIntoCoreReprint("CS2_024", 0, 0, Listed(("CS2_024", 0, 0), ("CORE_CS2_024", 0, 0))),
            "unowned Core reprint keeps the Classic tile");
        // The Core tile must be in the filtered result: retail walks that list, so a search without it (Legacy-only,
        // craftable-only) keeps the Classic printing even at full Core ownership or with the Classic side unowned.
        Check(!NativeUIProjection.MergesIntoCoreReprint("CS2_024", 0, 2, Listed(("CS2_024", 0, 2)))
            && !NativeUIProjection.MergesIntoCoreReprint("CS2_024", 0, 0, Listed(("CS2_024", 0, 0))),
            "a search without the Core tile keeps the Classic printing");
        // Apply the same ownership rule to Golden tiles. A Normal-only Core tile cannot hide Golden Classic.
        Check(NativeUIProjection.MergesIntoCoreReprint("CS2_024", 1, 0, Listed(("CS2_024", 1, 0), ("CORE_CS2_024", 1, 2)))
            && NativeUIProjection.MergesIntoCoreReprint("CS2_024", 1, 0, Listed(("CS2_024", 1, 0), ("CORE_CS2_024", 1, 1)))
            && !NativeUIProjection.MergesIntoCoreReprint("CS2_024", 1, 1, Listed(("CS2_024", 1, 1), ("CORE_CS2_024", 1, 1)))
            && !NativeUIProjection.MergesIntoCoreReprint("CS2_024", 1, 1, Listed(("CS2_024", 1, 1), ("CS2_024", 0, 2), ("CORE_CS2_024", 0, 2))),
            "golden printings fold according to same-premium ownership");
        // A legendary pair folds at one copy.
        string legendaryClassic = LocalProfile.ClassicReprints.First(pair =>
            LocalCrafting.Playset(pair.Value) == 1 && LocalCrafting.Playset(pair.Key) == 1).Key;
        Check(NativeUIProjection.MergesIntoCoreReprint(legendaryClassic, 0, 1,
                Listed((legendaryClassic, 0, 1), (LocalProfile.ClassicReprints[legendaryClassic], 0, 1)))
            && !NativeUIProjection.MergesIntoCoreReprint(legendaryClassic, 0, 1,
                Listed((legendaryClassic, 0, 1), (LocalProfile.ClassicReprints[legendaryClassic], 0, 0))),
            "legendary reprint folds at its single-copy playset");
        // Cards without a Core reprint, the reprint itself, and unknown ids never merge, whatever the list holds.
        Func<string, int, int> everything = (id, premium) => int.MaxValue;
        Check(!NativeUIProjection.MergesIntoCoreReprint("CORE_CS2_024", 0, 2, everything)
            && !NativeUIProjection.MergesIntoCoreReprint("EX1_277", 0, 2, everything)
            && !NativeUIProjection.MergesIntoCoreReprint(null, 0, 2, everything)
            && !NativeUIProjection.MergesIntoCoreReprint("CORE_DRG_107", 0, 2, everything),
            "Core printings, reprint-less cards and unknown ids never merge");

        // #184's second half: the collection explains an earn-only Core card instead of a disenchant button.
        Check(LocalCrafting.GetIneligibility("CORE_CS2_024") == CraftIneligibility.CoreCard
            && !LocalCrafting.TryGetPrice("CORE_CS2_024", out _, out _),
            "Core Frostbolt is earn-only: no craft or disenchant price, so the card view shows the soulbound notice");
        Check(LocalCrafting.GetIneligibility("CS2_024") == CraftIneligibility.FreeCard
            && !LocalCrafting.TryGetPrice("CS2_024", out _, out _),
            "Classic Frostbolt is a free starter card with no craft or disenchant price either");

        // #272: the flag persists per save, commits once, survives reload, and stays absent on fresh and older saves.
        string root = Path.Combine(Path.GetTempPath(), "reprint-merge-" + Guid.NewGuid());
        Directory.CreateDirectory(root);
        try
        {
            string path = Path.Combine(root, "remove-card-tip.xml");
            using (var profile = new LocalProfile(path))
            {
                profile.SelectCardBack(0);
                Check(!profile.SeenRemoveCardTip
                    && NativeUIProjection.TryGetOnboardingOption(true, profile.SeenRemoveCardTip, "HAS_REMOVED_CARD_FROM_DECK", out bool freshRead)
                    && !freshRead,
                    "fresh save has not seen the remove-card tip");
                Check(!File.ReadAllText(path).Contains("SeenRemoveCardTip"),
                    "new save writes no remove-card tip element");
                byte[] before = File.ReadAllBytes(path);
                profile.CommitFailure = phase => { if (phase == "replace") throw new IOException("remove-card tip fault"); };
                bool failed = false;
                try { profile.MarkRemoveCardTipSeen(); }
                catch (IOException) { failed = true; }
                finally { profile.CommitFailure = null; }
                Check(failed && !profile.SeenRemoveCardTip && File.ReadAllBytes(path).SequenceEqual(before),
                    "failed remove-card tip commit changes neither memory nor file");
                int commits = 0;
                profile.CommitFailure = phase => { if (phase == "replace") commits++; };
                try
                {
                    Check(profile.MarkRemoveCardTipSeen() && !profile.MarkRemoveCardTipSeen() && commits == 1,
                        "remove-card tip mark commits once");
                }
                finally { profile.CommitFailure = null; }
                var after = XDocument.Load(path);
                after.Root!.Element("SeenRemoveCardTip")!.Remove();
                var prior = XDocument.Parse(System.Text.Encoding.UTF8.GetString(before).TrimStart('﻿'));
                Check(XNode.DeepEquals(prior, after), "remove-card tip commit preserves other profile data");
            }
            using (var reopened = new LocalProfile(path))
                Check(reopened.SeenRemoveCardTip && !reopened.MarkRemoveCardTipSeen()
                    && NativeUIProjection.TryGetOnboardingOption(true, reopened.SeenRemoveCardTip, "HAS_REMOVED_CARD_FROM_DECK", out bool seenAgain)
                    && seenAgain,
                    "remove-card tip survives restart and never re-teaches");
            var legacy = XDocument.Load(path);
            legacy.Root!.Element("SeenRemoveCardTip")!.Remove();
            legacy.Save(path);
            byte[] legacyBytes = File.ReadAllBytes(path);
            using (var older = new LocalProfile(path))
                Check(!older.SeenRemoveCardTip && File.ReadAllBytes(path).SequenceEqual(legacyBytes)
                    && older.MarkRemoveCardTipSeen(),
                    "older save without the element reads unseen, keeps its bytes, and can mark it");
        }
        finally { Directory.Delete(root, true); }
        Console.WriteLine("PASS reprint merge and remove-card tip persistence");
    }
}
#endif
