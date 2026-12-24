using System;
using System.Linq;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.RandomPools;

// #481: the retail wiki ban pools, split by their real rules. Always-banned groups (quests and questlines, Fabled
// cards and companions, Old Gods, Titans, three-rune Death Knight cards, the hard-coded wiki ids) never roll at
// random for anyone, starting deck or not. Conditional groups (Herald, Imbue, C'Thun, Galakrond and Invoke) roll
// only for a controller whose starting deck holds a card of the same group. Sidequests and standalone Colossal
// minions stay draftable; Herald-group Colossals are excluded by Herald. Curated id lists and keyword asks for a
// group's marker tag still reach any card.
internal static class GenerationBansProof
{
    private static readonly GenerationBans.Groups AllGroups =
        GenerationBans.Groups.Herald | GenerationBans.Groups.Imbue | GenerationBans.Groups.Cthun | GenerationBans.Groups.Galakrond;

    private static void Check(bool value, string message)
    {
        if (!value) throw new Exception("generation bans: " + message);
    }

    internal static void Run()
    {
        AlwaysGroups();
        Sidequests();
        ConditionalGroups();
        StartingDeckUnlock();
        DraftAndLootPools();
        PoolExclusions();
        Console.WriteLine("PASS generation bans: always groups stay banned, sidequests free, conditional groups unlock from the starting deck, drafts exclude everything");
    }

    private static void AlwaysGroups()
    {
        // Quests carry QUEST (462); Stormwind Questlines carry tag 1725 without QUEST. Both are always banned.
        foreach (string id in new[] { "TLC_229", "TLC_446", "TLC_460", "UNG_067", "SW_028", "SW_031" })
        {
            var card = Cards.FromId(id);
            if (card == null) continue;
            Check(GenerationBans.AlwaysBanned(card), id + " (quest or questline) is always banned");
            Check(GenerationBans.Banned(card, AllGroups), id + " stays banned with every group unlocked");
        }
        Check(Cards.FromId("SW_028") != null && Cards.FromId("SW_028")[GameTag.QUEST] == 0 && Cards.FromId("SW_028")[(GameTag)1725] > 0,
            "SW_028 verifies tag-1725 Questline coverage without QUEST");
        // Fabled cards and their companions.
        foreach (string id in new[] { "TIME_005", "TIME_009", "TIME_852", "TIME_890", "TIME_005t1" })
            Check(GenerationBans.Banned(Cards.FromId(id), AllGroups), id + " (Fabled) stays banned with every group unlocked");
        // Old Gods, three-rune Death Knight cards and both hard-coded wiki ids present in facts.
        Check(GenerationBans.Banned(Cards.FromId("BE_013"), AllGroups), "an Old God stays banned with every group unlocked");
        Check(GenerationBans.Banned(Cards.FromId("BE_283"), AllGroups), "a three-rune card stays banned with every group unlocked");
        Check(GenerationBans.Banned(Cards.FromId("DRG_099"), AllGroups) && Cards.FromId("DRG_099").AssetId == 55907,
            "Kronx Dragonhoof (hard-coded wiki id) stays banned with every group unlocked");
        Check(GenerationBans.Banned(Cards.FromId("CATA_EVENT_110"), AllGroups) && Cards.FromId("CATA_EVENT_110").AssetId == 123345,
            "Dragon Soul, Shattered (hard-coded wiki id) stays banned with every group unlocked");
        // Titans (tag 2772): banned the same way; this engine's facts/defs hold none, so the sweep only proves the rule.
        int titans = 0;
        foreach (var card in Cards.All)
            if (card[(GameTag)2772] > 0) { titans++; Check(GenerationBans.Banned(card, AllGroups), card.Id + " (Titan) stays banned with every group unlocked"); }
        Console.WriteLine("  titan-marker cards in this engine: " + titans);
        Check(!GenerationBans.AlwaysBanned(null) && !GenerationBans.Banned(null, AllGroups), "null is not a crash");
    }

    private static void Sidequests()
    {
        // Sidequests (tag 1192) need no deck slot and no deck built around them: never banned, by any rule.
        foreach (string id in new[] { "DRG_008", "DRG_051", "DRG_317", "TLC_EVENT_400" })
        {
            Check(Cards.FromId(id)[(GameTag)1192] > 0 && Cards.FromId(id)[GameTag.QUEST] == 0, id + " carries the printed sidequest tag");
            Check(!GenerationBans.Banned(Cards.FromId(id)) && !GenerationBans.Banned(Cards.FromId(id), AllGroups),
                id + " (sidequest) is not banned");
        }
    }

    private static void ConditionalGroups()
    {
        // Banned with no group unlocked; free once the deck unlocked the card's own group.
        Check(GenerationBans.Banned(Cards.FromId("CATA_722")) && !GenerationBans.Banned(Cards.FromId("CATA_722"), GenerationBans.Groups.Herald),
            "a Herald card is banned until Herald is unlocked");
        Check(GenerationBans.Banned(Cards.FromId("EDR_800")) && !GenerationBans.Banned(Cards.FromId("EDR_800"), GenerationBans.Groups.Imbue),
            "an Imbue card is banned until Imbue is unlocked");
        Check(GenerationBans.Banned(Cards.FromId("OG_281")) && !GenerationBans.Banned(Cards.FromId("OG_281"), GenerationBans.Groups.Cthun),
            "a C'Thun follower is banned until C'Thun is unlocked");
        Check(GenerationBans.Banned(Cards.FromId("DRG_600")) && !GenerationBans.Banned(Cards.FromId("DRG_600"), GenerationBans.Groups.Galakrond),
            "a Galakrond hero card is banned until Galakrond is unlocked");
        Check(GenerationBans.Banned(Cards.FromId("DRG_019")) && !GenerationBans.Banned(Cards.FromId("DRG_019"), GenerationBans.Groups.Galakrond),
            "an Invoke card shares the Galakrond group");
        // Another group's unlock does not free a locked group.
        Check(GenerationBans.Banned(Cards.FromId("CATA_722"), GenerationBans.Groups.Imbue), "an Imbue deck does not unlock Herald cards");
        // The group of each starting-deck card unlocks that group, nothing more.
        Check(GenerationBans.Group(Cards.FromId("CATA_722")) == GenerationBans.Groups.Herald
            && GenerationBans.Group(Cards.FromId("EDR_800")) == GenerationBans.Groups.Imbue
            && GenerationBans.Group(Cards.FromId("OG_281")) == GenerationBans.Groups.Cthun
            && GenerationBans.Group(Cards.FromId("DRG_019")) == GenerationBans.Groups.Galakrond
            && GenerationBans.Group(Cards.FromId("TLC_446")) == GenerationBans.Groups.None
            && GenerationBans.Group(Cards.FromId("TLC_EVENT_400")) == GenerationBans.Groups.None,
            "Group() names each card's conditional group only");
        Check(GenerationBans.Unlocked(new[] { Cards.FromId("CATA_722"), Cards.FromId("DRG_600") })
            == (GenerationBans.Groups.Herald | GenerationBans.Groups.Galakrond), "a deck unlocks the union of its groups");
        Check(GenerationBans.Unlocked(new[] { Cards.FromId("CS2_179") }) == GenerationBans.Groups.None, "an ordinary deck unlocks nothing");
    }

    private static Game NewGame(string[] player1Deck)
    {
        var config = new GameConfig {
            RandomSeed = 7, StartPlayer = 1, Shuffle = false, SkipMulligan = true, Logging = false, History = true,
            FormatType = FormatType.FT_WILD, PoolFormat = GenerationFormat.Standard,
            Player1HeroClass = CardClass.MAGE, Player2HeroClass = CardClass.WARRIOR,
            Player1Deck = player1Deck.Select(Cards.FromId).ToList(),
            Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_179"), 30).ToList() };
        var game = new Game(config);
        game.StartGame();
        return game;
    }

    private static void StartingDeckUnlock()
    {
        string[] heraldAndImbue = new[] { "CATA_722", "EDR_800" }.Concat(Enumerable.Repeat("CS2_179", 28)).ToArray();
        var game = NewGame(heraldAndImbue);
        // DeckCards is the starting deck: setup fills it and mid-game adds never touch it, so the unlock is fixed.
        Check(GenerationBans.Unlocked(game.Player1) == (GenerationBans.Groups.Herald | GenerationBans.Groups.Imbue),
            "player 1's starting deck unlocks Herald and Imbue");
        Check(GenerationBans.Unlocked(game.Player2) == GenerationBans.Groups.None, "player 2's ordinary deck unlocks nothing");
        Check(GenerationBans.Unlocked((SabberStoneCore.Model.Entities.Controller)null) == GenerationBans.Groups.None,
            "no controller unlocks nothing");
        // The match random pool rolls the unlocked groups for that controller only.
        var unlocked = Cards.RandomPool(game, PoolDestination.Hand, null, game.Player1);
        Check(unlocked.All.Any(c => c.Id == "CATA_722") && unlocked.All.Any(c => c.Id == "EDR_800"),
            "the unlocked controller's pool rolls Herald and Imbue cards");
        var locked = Cards.RandomPool(game, PoolDestination.Hand, null, game.Player2);
        Check(!locked.All.Any(c => c.Id == "CATA_722" || c.Id == "EDR_800"), "the locked controller's pool still bans them");
        Check(ReferenceEquals(unlocked, Cards.RandomPool(game, PoolDestination.Hand, null, game.Player1)),
            "the unlocked pool is cached per unlocked groups");
        // OfflineCardPools follows the same rule.
        var filter = OfflinePoolFilter.Random();
        Check(OfflineCardPools.Candidates(game, CardClass.MAGE, filter, 0, controller: game.Player1)
            .Any(c => c.Id == "CATA_722" || c.Id == "EDR_800"), "Candidates rolls unlocked groups for the acting controller");
        Check(!OfflineCardPools.Candidates(game, CardClass.MAGE, filter, 0).Any(c => c.Id == "CATA_722" || c.Id == "EDR_800")
            && !OfflineCardPools.Candidates(game, CardClass.MAGE, filter, 0, controller: game.Player2)
                .Any(c => c.Id == "CATA_722" || c.Id == "EDR_800"), "Candidates keeps the groups banned without that controller");
        // A quest in the starting deck unlocks nothing: always-banned groups stay banned even for their owner.
        var questGame = NewGame(new[] { "TLC_446" }.Concat(Enumerable.Repeat("CS2_179", 29)).ToArray());
        Check(GenerationBans.Unlocked(questGame.Player1) == GenerationBans.Groups.None
            && GenerationBans.Banned(Cards.FromId("TLC_446"), GenerationBans.Unlocked(questGame.Player1)),
            "a quest deck unlocks no group and the quest stays banned");
        // Fair-view simulations redact DeckCards to UnknownCard while preserving the acting controller's unlocks via GenerationUnlocksOverride.
        var fairClone = game.CloneExact();
        fairClone.Player1.GenerationUnlocksOverride = GenerationBans.Unlocked(fairClone.Player1);
        fairClone.Player1.DeckCards.Clear();
        Check(GenerationBans.Unlocked(fairClone.Player1) == (GenerationBans.Groups.Herald | GenerationBans.Groups.Imbue),
            "GenerationUnlocksOverride preserves unlocks when DeckCards is redacted");
        Check(GenerationBans.Unlocked(fairClone.CloneExact().Player1) == (GenerationBans.Groups.Herald | GenerationBans.Groups.Imbue),
            "GenerationUnlocksOverride survives Controller cloning");
        // Unrelated cards mentioning C'Thun only in their name (Mask of C'Thun) stay unbanned and unlock nothing.
        var mask = Cards.FromId("DMF_103");
        Check(mask != null && GenerationBans.Group(mask) == GenerationBans.Groups.None && !GenerationBans.Banned(mask),
            "DMF_103 Mask of C'Thun is neither banned nor a C'Thun unlock");
        // Toki's GetRandomPastLegendary filters C'Thun / Twin Emperor Vek'lor in modern matches unless C'Thun is unlocked.
        var tokiLocked = SabberStoneCore.Tasks.SpecificTask.GetRandomPastLegendary.Candidates(GenerationBans.Groups.None);
        var tokiUnlocked = SabberStoneCore.Tasks.SpecificTask.GetRandomPastLegendary.Candidates(GenerationBans.Groups.Cthun);
        Check(tokiLocked.All(c => c.Id != "OG_280" && c.Id != "OG_131")
            && tokiUnlocked.Any(c => c.Id == "OG_280") && tokiUnlocked.Any(c => c.Id == "OG_131"),
            "Toki's past-legendary pool excludes C'Thun and Twin Emperor Vek'lor until C'Thun is unlocked");
    }

    private static void DraftAndLootPools()
    {
        // Drafts and loot buckets exclude every banned group outright: the deck is being built, not around them.
        // Sidequests, ordinary cards, and standalone Colossal minions stay draftable (Herald-group Colossals such as
        // CATA_150 stay excluded via Groups.Herald).
        foreach (string id in new[] { "TLC_446", "TIME_852", "TIME_005t1", "BE_013", "BE_283", "DRG_099", "CATA_EVENT_110",
                "CATA_722", "CATA_530", "CATA_190h", "CATA_150", "EDR_449", "END_000", "OG_303", "DRG_600", "DRG_202" })
            Check(GenerationBans.DraftExcluded(Cards.FromId(id)), id + " is excluded from drafts and loot buckets");
        foreach (string id in new[] { "DRG_008", "DRG_051", "TLC_EVENT_400", "EDR_001", "CATA_452", "CS2_182", "TSC_026", "CATA_139", "CATA_488" })
            Check(!GenerationBans.DraftExcluded(Cards.FromId(id)), id + " (sidequest, standalone Colossal, or ordinary card) stays draftable");
    }

    private static void PoolExclusions()
    {
        var manifest = OfflinePoolManifest.Installed;
        string[] bannedMembers = { "EDR_800", "CATA_722", "CATA_530" };
        foreach (string id in bannedMembers)
            Check(manifest.Standard.Any(m => m.CardId == id), id + " is an installed Standard member (the premise)");
        var generic = OfflineCardPools.Candidates(manifest, CardClass.WARLOCK, OfflinePoolFilter.Random(), 0);
        Check(bannedMembers.All(id => generic.All(c => c.Id != id)), "a pool without a controller offers no conditional-group member");
        Check(generic.Any(c => c.Id == "EDR_001") && generic.Any(c => c.Id == "CATA_452"), "the random pool still offers ordinary members");
        Check(generic.Any(c => c.Id == "TLC_EVENT_400"), "Storm the Gates remains in random pools as a printed sidequest");
        // A pool that names its picks by id still gets a banned card (curated lists are audited by hand).
        var named = OfflineCardPools.Candidates(manifest, CardClass.WARLOCK,
            new OfflinePoolFilter(cardIds: new[] { "EDR_800", "CATA_452" }), 0);
        Check(named.Select(c => c.Id).OrderBy(id => id, StringComparer.Ordinal).SequenceEqual(new[] { "CATA_452", "EDR_800" }),
            "an id list names its picks, banned or not");
        // A keyword equal to the group's marker tag asks for the group on purpose (the Old God pattern).
        var herald = OfflineCardPools.Candidates(manifest, CardClass.WARLOCK,
            OfflinePoolFilter.Random(keyword: (GameTag)4309), 0);
        Check(herald.All(c => c[(GameTag)4309] > 0) && herald.Any(c => c.Id == "CATA_722"), "a Herald-keyword pool still offers Herald cards");
        var imbue = OfflineCardPools.Candidates(manifest, CardClass.MAGE,
            OfflinePoolFilter.Random(keyword: GameTag.IMBUE), 0);
        Check(imbue.Any(c => c.Id == "EDR_800"), "an Imbue-keyword pool matches Standard Imbue consumers even when locked");
        // A keyword for another group does not free a banned card.
        var mismatch = OfflineCardPools.Candidates(manifest, CardClass.WARLOCK,
            OfflinePoolFilter.Random(keyword: GameTag.TAUNT), 0);
        Check(mismatch.All(c => c.Id != "CATA_722"), "an unrelated keyword does not reach a Herald card");
        var union = OfflineCardPools.Candidates(manifest, CardClass.WARLOCK, new OfflinePoolFilter(anyOf: new[] {
            OfflinePoolFilter.Random(type: CardType.SPELL, keyword: (GameTag)4309),
            OfflinePoolFilter.Random(type: CardType.MINION)
        }), 0);
        Check(union.All(c => c.Id != "CATA_722"), "a mismatched Herald branch does not admit a banned minion through the generic branch");
    }
}
