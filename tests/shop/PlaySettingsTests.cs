internal static class PlaySettingsTests
{
    public static void Run(string root)
    {
        static void Check(bool ok, string reason)
        {
            if (!ok) throw new Exception("Play settings: " + reason);
        }

        string original = Path.Combine(root, "two-modes", "profile.xml");
        var slot = ProfileCatalog.Create(original, "Saved", new ProfileOptions());
        var path = ProfileCatalog.ProfilePathForId(original, slot.Id);
        byte[] before = File.ReadAllBytes(path);
        string options = Path.Combine(Path.GetDirectoryName(path)!, "profile-options.xml");
        byte[] originalOptions = File.ReadAllBytes(options);
        string legacy = Path.Combine(root, "two-modes", "unlocked", "profile.xml");
        ProfileCatalog.PrepareInstant(legacy);
        string id = ProfileCatalog.SelectedId(legacy);
        Check(!string.IsNullOrEmpty(id) && ProfileCatalog.List(legacy).Count == 1, "initializes exactly once");
        var launch = ProfileCatalog.Startup.ResolveLaunch(legacy, Guid.NewGuid().ToString("D"), null, null);
        Check(!launch.Selector && launch.Startup.IsAuto && launch.Startup.TargetId == id, "no picker in direct mode");
        ProfileCatalog.PrepareInstant(legacy);
        Check(ProfileCatalog.SelectedId(legacy) == id && File.ReadAllBytes(path).SequenceEqual(before),
            "direct mode never selects or alters original progress");
        string play = ProfileCatalog.ProfilePathForId(legacy, id);
        int count;
        using (var p = new LocalProfile(play))
        {
            var s = p.PlaySettings;
            Check(!p.WelcomePopupPending, "direct play starts without a welcome modal");
            Check(s.FullUnlock && s.PreferGoldenDecks && p.IsSandbox && p.InfiniteDust && p.InfiniteGold, "full mode");
            Check(p.Gold == ProfileCatalog.UnlimitedGold && p.DustBalance == ProfileCatalog.UnlimitedDust, "unlimited currencies");
            var all = p.Collection;
            Check(LocalProfile.SupportedCheatCards.All(c => all.ContainsKey(c.Id)), "all supported cards");
            count = p.CustomDeckCount;
            Check(count > 0 && count < LocalProfile.MaximumCustomDecks, "templates leave space for building");
            Check(LocalShop.SupportedCheatHeroSkins.All(p.OwnsHeroSkin), "supported skins");
            Check(LocalShop.EarnedPortraitIds.All(p.OwnedHeroSkins.Contains), "earned portraits projected in direct play");
            var recipes = p.OwnedRecipes.ToHashSet(StringComparer.Ordinal);
            Check(LocalShop.Default.Library.Recipes.All(r => recipes.Contains(r.Id) && p.OwnsRecipe(r.Id)),
                "all currently supported recipes project without synthetic purchases");
            Check(p.OwnedCoins.Count > 1 && p.OwnedCardBacks.Count > 1 &&
                p.CustomDecks.Any(deck => deck.CardEntries.Any(c => c.Premium == 1)), "golden preference and cosmetics apply");
            Check(p.FeatsSnapshot().Purchases.Count == 0, "no synthetic purchase ledger");
            s.SetFullUnlock(false);
            Check(p.InfiniteDust, "detached edit buffer");
            p.ChangePlaySettings(s);
            Check(!p.InfiniteDust && !p.InfiniteGold && !p.IsSandbox, "free play can be turned off");
        }
        using (var p = new LocalProfile(play))
        {
            var s = p.PlaySettings;
            Check(!s.FullUnlock && p.CustomDeckCount == count, "persisted toggle keeps drafts");
            s.SetFullUnlock(true);
            p.ChangePlaySettings(s);
            Check(p.CustomDeckCount == count && p.PlaySettings.FullUnlock, "no duplicate grants");
        }
        using (var p = new LocalProfile(path))
        {
            var snapshot = p.FeatsSnapshot();
            int gold = p.Gold;
            long dust = p.DustBalance;
            int cards = p.Collection.Count;
            var s = p.PlaySettings;
            s.SetFullUnlock(true);
            p.ChangePlaySettings(s);
            var now = p.FeatsSnapshot();
            Check(p.Collection.Count > cards && now.Collection.Count == snapshot.Collection.Count,
                "temporary collection is projected, never granted twice");
            Check(now.GoldBalance == gold && now.DustBalance == dust && now.Purchases.Count == snapshot.Purchases.Count,
                "preserve earned inventory");
            Check(File.ReadAllBytes(options).SequenceEqual(originalOptions), "creation record preserved");
        }
        using (var p = new LocalProfile(path, phase => { if (phase == "write") throw new IOException("intentional"); }))
        {
            var off = p.PlaySettings;
            off.SetFullUnlock(false);
            var prior = File.ReadAllBytes(path);
            bool failed = false;
            try { p.ChangePlaySettings(off); }
            catch (IOException) { failed = true; }
            Check(failed && p.PlaySettings.FullUnlock && File.ReadAllBytes(path).SequenceEqual(prior), "atomic save rollback");
        }
        using (var p = new LocalProfile(path))
        {
            var s = p.PlaySettings;
            s.SetFullUnlock(false);
            s.InfiniteDust = true;
            p.ChangePlaySettings(s);
            Check(p.InfiniteDust && !p.InfiniteGold && p.Gold == p.StoredGoldBalance, "independent settings");
        }
        using (var p = new LocalProfile(path))
            Check(p.InfiniteDust && !p.InfiniteGold && !p.PlaySettings.AllCards, "round trip");
        Check(ProfileCatalog.Describe(original, slot.Id).Sandbox, "picker reflects live settings");
        Console.WriteLine("PASS direct play, original progress, optional settings, persistence, rollback and idempotence");
    }
}
