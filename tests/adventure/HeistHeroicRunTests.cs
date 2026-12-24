using SabberStoneCore.Enums;
using SabberStoneCore.Model;

internal static partial class RunServiceTests
{
    private static readonly string[] Finalists = { "DALA_BOSS_43h", "DALA_BOSS_67h", "DALA_BOSS_69h", "DALA_BOSS_60h" };
    private static readonly int[] BossHealth = { 10, 15, 20, 30, 40, 50, 60, 70, 75, 80, 90, 100 };

    private static void Chapters(string path, RunDefinition definition)
    {
        using var profile = new LocalProfile(path);
        var normal = Engine(definition);
        var heroic = Engine(definition, RunDifficulty.Heroic);
        var fallbacks = new[] { "DALA_BOSS_16h", "DALA_BOSS_21h", "DALA_BOSS_75h" };
        Check(definition.Bosses.Where(boss => boss.HeistDeck && boss.HeroicDeck.Count == 0)
            .Select(boss => boss.Hero).Order().SequenceEqual(fallbacks), "Only the three known lists use Normal fallback.");
        foreach (var chapter in definition.Chapters)
        {
            Reject(() => profile.StartRun(heroic, "MAGE", "DALA_Rakanishu", 11, chapter.HeroicScenario));
            PlayChapter(profile, normal, chapter);
            Check(profile.ChapterCleared(definition, chapter.Id) &&
                !profile.ChapterCleared(definition, chapter.Id, RunDifficulty.Heroic), "Normal clear unlocks matching Heroic chapter.");
            profile.MarkRunEndSeen(normal);
            PlayChapter(profile, heroic, chapter);
            Check(profile.ChapterCleared(definition, chapter.Id, RunDifficulty.Heroic), "Heroic clear is stored in its own slot.");
            profile.MarkRunEndSeen(heroic);
        }

        var run = normal.Start("MAGE", "DALA_Rakanishu", 4, chapterId: definition.Chapters[0].Id);
        foreach (string id in normal.Admission.PassiveTreasures) run.AddCard(id, passive: true);
        normal.ResolveFight(run, RunFightResult.Won);
        Check(run.Offer?.Kind == RunRewardKind.Loot, "Exhausted passive pool advances to loot.");
        normal.Choose(run, 0);
        foreach (string id in normal.Admission.ActiveTreasures) run.AddCard(id);
        normal.ResolveFight(run, RunFightResult.Won);
        normal.Choose(run, 0);
        normal.ResolveFight(run, RunFightResult.Won);
        Check(run.Offer?.Kind == RunRewardKind.Loot, "Exhausted active pool advances to loot.");
        normal.Choose(run, 0);
        Check(normal.NextEncounter(run).Kind == RunEncounterKind.Tavern, "Exhausted treasure pool leaves tavern reachable.");
    }

    private static void PlayChapter(LocalProfile profile, RunEngine engine, RunChapter chapter)
    {
        var definition = engine.Definition;
        int mission = chapter.Mission(engine.Difficulty);
        const long seed = 113;
        profile.StartRun(engine, "MAGE", "DALA_Rakanishu", seed, mission);
        var roster = new HashSet<string>();
        var levels = definition.RoundsFor(chapter.Id);
        for (int i = 0; i < levels.Count; i++)
        {
            var run = profile.RunOf(definition, engine.Difficulty);
            var encounter = engine.NextEncounter(run);
            var spec = encounter.ToSpec(definition);
            Check(roster.Add(spec.NpcHero) && levels[i].BossIds.Contains(encounter.Boss.Id), "Unique boss from its chapter and stage.");
            Check(spec.MissionId == mission && encounter.Twist == chapter.Twist && spec.NpcStartingHealth == BossHealth[i]
                && spec.PlayerStartingHealth == 15 + i * 5 && spec.NpcStartingMana == Math.Min(3, Math.Max(0, i - 4)),
                "Chapter twist, mission and starting resources.");
            if (i == 0) Check(engine.PreviewFirstBoss(seed, chapterId: chapter.Id) == encounter.Boss.Id, "Preview matches opening boss.");
            int power = Cards.FromId(spec.NpcHero)[GameTag.HEROIC_HERO_POWER];
            if (engine.Difficulty == RunDifficulty.Normal || power == 0) power = Cards.FromId(spec.NpcHero)[GameTag.HERO_POWER];
            Check(Cards.FromId(spec.NpcHeroPower).AssetId == power && (spec.NpcDeck.Count > 0 || spec.NpcHero == "DALA_BOSS_75h"),
                "Difficulty selects the appropriate boss power and deck.");
            Check(engine.NextEncounter(profile.RunOf(definition, engine.Difficulty)).Boss.Deck.SequenceEqual(encounter.Boss.Deck),
                "Opponent deck is stable across profile reads.");
            if (i >= 8)
            {
                Check(spec.NpcHero == Finalists[i - 8], "Fixed finalist order.");
                if (engine.Difficulty == RunDifficulty.Heroic)
                    Check(spec.NpcDeck.Count(id => id == new[] { "KAR_092", "BOT_604", "GIL_147", "KAR_711" }[i - 8])
                        == new[] { 2, 4, 2, 2 }[i - 8], "Heroic finalist deck.");
            }
            run = TakeRewards(profile, engine, Win(profile, engine));
            if (i == 2 || i == 4)
            {
                var visit = engine.NextEncounter(run);
                var tavern = visit.ToSpec(definition);
                Check(visit.Kind == RunEncounterKind.Tavern && visit.Twist == null && tavern.NpcHasNoDeck
                    && tavern.MissionId == (engine.Difficulty == RunDifficulty.Heroic ? 3359 : 3236),
                    "Two scheduled taverns use the difficulty's mission.");
                Win(profile, engine);
            }
        }
        Check(profile.RunOf(definition, engine.Difficulty).Status == RunStatus.Won, chapter.Name + " clear");
    }
}
