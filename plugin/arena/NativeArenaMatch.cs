internal static partial class NativeArena
{
    private static string[] BaseHeroes => LocalCoreProgression.Heroes;

    // An Arena match owns the match while its pending record says Arena. After settlement the record is in history and the
    // client is still in GAMEPLAY (results, then the post-game route): the last settled match decides until the scene changes.
    private static bool OwnsArenaMatch()
    {
        var profile = LocalLadder.Profile;
        if (profile == null) return false;
        if (profile.HasPendingMatch) return ArenaRules.IsArena(profile.PendingMode);
        return SceneMgr.IsInitialized() && SceneMgr.Get().GetMode() == SceneMgr.Mode.GAMEPLAY && ArenaRules.IsArena(profile.LastSettledMode);
    }

    // Presentation only: show the player's favorite hero skin on the Arena draft screen when the client defines it
    // (and its hero power), while ArenaRun / ArenaService keep the base HERO_01..HERO_11 class id.
    private static string DisplayHero(string baseHero)
    {
        if (string.IsNullOrEmpty(baseHero)) return string.Empty;
        string skin = LocalLadder.Profile?.DeckHero(null, baseHero) ?? baseHero;
        if (skin == baseHero) return baseHero;
        return DefLoader.Get()?.GetEntityDef(skin) != null
            && !string.IsNullOrEmpty(GameUtils.GetHeroPowerCardIdFromHero(skin)) ? skin : baseHero;
    }

    // Share the match's ownership rule: an owned Golden version applies to the base portrait.
    private static TAG_PREMIUM DisplayHeroPremium(string baseHero, string displayHero) =>
        !string.IsNullOrEmpty(baseHero) && LocalLadder.Profile?.HeroPremium(baseHero, displayHero) == 1
            ? TAG_PREMIUM.GOLDEN : TAG_PREMIUM.NORMAL;

    private static TAG_PREMIUM ClassHeroPremium(TAG_CLASS heroClass)
    {
        foreach (string hero in BaseHeroes)
            if ((int)LocalDecks.HeroClass(hero) == (int)heroClass)
                return DisplayHeroPremium(hero, DisplayHero(hero));
        return TAG_PREMIUM.NORMAL;
    }
}
