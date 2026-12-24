using System;
using System.Globalization;

// SoloStone Credits popup: copy, pages, pagination state and test-control ids. Pure logic (no Unity), so deck-ui and test-control check it on the Mac.
// Opening Blizzard/core credits followed by the five contributor roles from Discord #credits.
// Plain text only (no em-dashes, rich tags, or emojis) so the pinned enUS font renders cleanly.
internal static class NativeCreditsText
{
    internal const string ButtonObject = "SoloStoneCreditsButton";
    internal const string ButtonLabel = "Credits";
    internal const string HomeId = "home.credits";
    internal const string PopupPrefix = "LOCAL_SOLOSTONE_CREDITS_";
    internal const string NextId = "credits.next", CloseId = "credits.close";
    internal const string NextLabel = "NEXT", CloseLabel = "CLOSE";

    internal readonly struct CreditsPage
    {
        internal readonly string Key, Role, Body;
        internal CreditsPage(string key, string role, string body) { Key = key; Role = role; Body = body; }
        internal string TitleKey => "credits." + Key + ".title";
        internal string BodyKey => "credits." + Key + ".body";
    }

    internal static readonly CreditsPage[] Pages = {
        new CreditsPage("intro", "CREDITS",
            "Hearthstone is made by Blizzard Entertainment.\n" +
            "Thanks to the designers, artists, writers, composers, voice actors, and engineers who created the game.\n\n" +
            "Hearthstone's cards, art, audio, characters, and game design belong to Blizzard Entertainment, Inc.\n" +
            "SoloStone is an unofficial fan mod, not affiliated with or endorsed by Blizzard.\n\n" +
            "SoloStone is a small volunteer project to run Hearthstone offline for single-player play and community mods.\n" +
            "Built on SabberStone, BepInEx, and Harmony."),
        new CreditsPage("stonesmiths", "STONESMITHS",
            "Code, modes, tools, and fixes.\n\n" +
            "KeyStarr - Creator: offline engine, plugin, launcher, ladder, Wild, Arena, AI\n" +
            "Slayer - Dungeon Run, Monster Hunt, Classic, co-op, LoE, macOS, Wild sets, CI\n" +
            "bubbl3 - Deck Tracker and Stats, Linux/Wine, Options, languages, Demon Hunter\n" +
            "blamefire - The Dalaran Heist, Tombs of Terror, chapter-based run framework\n" +
            "AyLmao - Resizable Deck Tracker, Classic glows/UI, Feats icon, backup/Sylvanas\n" +
            "CR.OVER.9.8 & Tom - Catrina Muerte, Floop, buff thumbnails, weapon/hand fixes\n" +
            "Mryicode - Turn-90 draw rule, retail mulligan order, hero-replacement triggers\n" +
            "Molter - Arena NPC difficulty scaling, Classic/Underground Arena, 200-deck pool\n" +
            "kaister1231 - Simplified Chinese save picker and Sandbox options\n" +
            "youlingse - Persistent free/anti-scam notice in launchers and in-game Help"),
        new CreditsPage("lorekeepers", "LOREKEEPERS",
            "Retail rules checks and Wild animation logs.\n\n" +
            "Zephyrus00 - Retail rules across 16+ threads, 37.2 logs, 8 engine bug catches\n" +
            "Evan - 874 scrubbed retail replays (5,578 cards) powering +56 retail animations\n" +
            "Zercrow - 6 build 37.2 Wild log drops, 7 rules verified, 26 card animations\n" +
            "krushkavodu - Build 37.2 Acolyte of Infinity logs and Azalina empty-deck proof"),
        new CreditsPage("bugbanes", "BUGBANES",
            "Bug reports, logs, and playtesting.\n\n" +
            "SteamPoweredBot (36) - Rafaam portal, Watfin, -1 HP heal, Aldrachi fatigue heal\n" +
            "From Lions (23) - Lethal-blow lag, Classic crashes, Sylvanas AoE, Phone rewards\n" +
            "tsukii (22) - Jin'zo + Barnes softlock, Cultist S'thara, Renounce Darkness\n" +
            "krushkavodu (21) - Dungeon Run heroes, Jaraxxus/Murmuring freezes, Deathwing\n" +
            "Blaidd (11) - Death Knight turn-end locks, Amirdrassil, Dormant Rush\n" +
            "Zephyrus00 (9) - Wild Legacy cards, Morchie Rewind, Stormbrewer, Arena groups\n" +
            "johnny tightlips (8) - Dungeon Run secrets, C'Thun, Legend card back, Fatespinner\n" +
            "yakikorosu (7) - Time Warp and Forefather softlocks, Classic in Wild, tooltips\n" +
            "voodoodeer (6) - Missing animations thread, Wild cards in Standard\n\n" +
            "Also helped test: wegg, xiebian, stevenc, fiambre, Zercrow, Queen Chrysalis,\n" +
            "Bergium, Arn, bodelaier, Circular, Sheikah, Flandre, TheBathMan"),
        new CreditsPage("hearthkeepers", "HEARTHKEEPERS",
            "Player support and bug triage.\n\n" +
            "Zephyrus00 - 19 bug threads triaged, card IDs, retail vs. mod rule checks\n" +
            "krushkavodu - Live tech support, EaseUS fix, 37.2.0 help, starter deck tips\n" +
            "bubbl3 - Firewall, VPN, and antivirus help, plus fixes on 9 bug threads\n" +
            "Slayer - Android/GameNative GPU driver guide, engine Q&A, quick bug fixes\n" +
            "Zercrow - General Q&A, log scrubber help, match freeze repros\n" +
            "Grayenjoyer50 - Steam Deck installs, error logs, log scrubber help\n" +
            "Cristian-Lucian - Steam Link touch setup, 37.2.0 recovery, save backups"),
        new CreditsPage("dreamweavers", "DREAMWEAVERS",
            "Ideas that shaped SoloStone.\n\n" +
            "Grayenjoyer50 - Crowdsourced Wild animation logs, offline HSReplay scrubber\n" +
            "Fanny Chmelar - Classic mode (2014 Hearthstone)\n" +
            "Jennifer - Wave-by-wave Wild rollout (2,332 cards across 14 expansions)\n" +
            "mallery - Experimental custom cards collab (Kael'thas)\n" +
            "LetGaming - Selectable NPC difficulty tiers\n" +
            "From Lions - Random post-game drops, Phone tracker side, Arena wheel and skip\n\n" +
            "More ideas: tsukii (Ranked chest), Blaidd (AI concedes), fiambre (tracker UI),\n" +
            "xiebian (deck export), Liukupukki (multi-pack), Sheikah (Arena), Slayer (concede)")
    };

    internal static int PageCount => Pages.Length;
    internal static bool HasNext(int page) => page >= 0 && page < Pages.Length - 1;
    internal static string PopupId(int page) => PopupPrefix + page;

    internal static bool TryGetPage(string popupId, out int page)
    {
        page = -1;
        if (popupId == null || !popupId.StartsWith(PopupPrefix, StringComparison.Ordinal)) return false;
        string suffix = popupId.Substring(PopupPrefix.Length);
        if (!int.TryParse(suffix, NumberStyles.None, CultureInfo.InvariantCulture, out int parsed)
            || parsed < 0 || parsed >= Pages.Length || PopupId(parsed) != popupId)
            return false;
        page = parsed;
        return true;
    }

    internal static bool IsPopupId(string popupId) => TryGetPage(popupId, out _);

    internal static string PageHeader(int page, string roleOverride = null) =>
        (roleOverride ?? Pages[page].Role) + " (" + (page + 1) + "/" + Pages.Length + ")";

    internal static string PageBody(int page) => Pages[page].Body;

    // Pages 0..N-2 show NEXT (confirm) and CLOSE (cancel); the last page shows CLOSE alone (also Escape). Other popups keep their ids (null here).
    internal static string DialogButtonId(string popupId, string button)
    {
        if (!TryGetPage(popupId, out int page)) return null;
        return button == "confirm" ? (HasNext(page) ? NextId : null) : button == "cancel" ? CloseId : null;
    }
}

// Tracks generation tokens for async Credits page transitions so stale callbacks after cancel/timeout/departure never reopen popups.
internal sealed class CreditsPaginationState
{
    private int generation;
    private bool pending;
    private float pendingAt;

    internal bool Pending => pending;

    internal int BeginSession()
    {
        pending = false;
        return ++generation;
    }

    internal bool TryBeginAdvance(int expectedGeneration, int currentPage, float now, out int nextPage, out int nextToken)
    {
        nextPage = currentPage + 1;
        nextToken = 0;
        if (expectedGeneration != generation || currentPage < 0 || nextPage >= NativeCreditsText.PageCount)
            return false;
        pending = true;
        pendingAt = now;
        nextToken = ++generation;
        return true;
    }

    internal void OnScheduleRejected(int token)
    {
        if (token == generation) Cancel();
    }

    internal bool CanOpenScheduled(int token, bool hubSettled, float now)
    {
        if (token != generation || !pending) return false;
        pending = false;
        if (!hubSettled || now - pendingAt > 1f)
        {
            generation++;
            return false;
        }
        return true;
    }

    internal bool CanDisplay(int token, bool hubSettled)
    {
        if (token != generation || !hubSettled)
        {
            if (token == generation) Cancel();
            return false;
        }
        return true;
    }

    internal void Cancel()
    {
        pending = false;
        generation++;
    }

    internal void Tick(bool atHome, float now)
    {
        if (pending && (!atHome || now - pendingAt > 1f)) Cancel();
    }
}
