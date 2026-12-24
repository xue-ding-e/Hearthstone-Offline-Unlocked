// SPDX-License-Identifier: AGPL-3.0-only
#if ENGINE_SOURCE
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.CardSets.Client.Adventures.TombsOfTerror;
using SabberStoneCore.CardSets.Client.Adventures.SharedAdventure;
using SabberStoneCore.Enums;
using SabberStoneCore.Identity;
using SabberStoneCore.Model;
using EngineCard = SabberStoneCore.Model.Card;

internal sealed class TombsCampaign
{
    internal const string Resource = "SoloStone.Runs.tombs-of-terror-v1.json";
    internal const string Team = "ULDA_Explorers";
    internal const string Host = "ULDA_BOSS_99h";
    internal const string LordDamage = "plague-lord-damage";
    internal const string BossWins = "boss-wins", Clears = "chapter-clears", DifferentLords = "different-plague-lords";
    internal static readonly int[] Thresholds = { 200, 100 };

    internal sealed class Explorer
    {
        internal readonly string Class, Hero, RandomMarker;
        internal readonly int FirstDeck, PowerSubkey, DamageSubkey, LordSubkey;
        internal readonly string[] Treasures, Counters, Powers;
        internal readonly int[] Targets;

        internal Explorer(string cls, string name, string randomMarker, int firstDeck, int powerSubkey, int damageSubkey, int lordSubkey,
            string counter2, int target2, string counter3, int target3, params string[] treasures)
        {
            Class = cls;
            Hero = "ULDA_" + name;
            RandomMarker = randomMarker;
            FirstDeck = firstDeck;
            PowerSubkey = powerSubkey;
            DamageSubkey = damageSubkey;
            LordSubkey = lordSubkey;
            Counters = new[] { counter2, counter3 };
            Targets = new[] { target2, target3 };
            Powers = Enumerable.Range(1, 3).Select(i => Hero + "_HP" + i).ToArray();
            Treasures = treasures;
        }

        internal IEnumerable<string> EarnedPowers(Func<string, long> progress) =>
            Powers.Take(1).Concat(Powers.Skip(1).Where((_, i) => progress(Counters[i]) >= Targets[i]));

        internal IEnumerable<string> EarnedTreasures(Func<string, long> progress)
        {
            yield return Treasures[0];
            if (progress(BossWins) >= 5) yield return Treasures[1];
            if (progress(LordDamage) >= 50) yield return Treasures[2];
            long clears = progress(Clears);
            if (clears >= 1) yield return Treasures[progress(DifferentLords) >= 4 ? 4 : 3];
            if (clears >= 2) yield return Treasures[5];
            if (clears >= 3) yield return Treasures[6];
        }
    }

    internal static readonly Explorer[] Explorers = {
        new Explorer("MAGE", "Reno", "ULDA_901", 2572, 318, 487, 491,
            "combos", 30, "spell-damage", 250, "ULDA_203", "ULDA_201", "ULDA_204", "ULDA_016", "ULDA_021", "ULDA_206", "ULDA_207"),
        new Explorer("PALADIN", "Finley", "ULDA_902", 2578, 320, 489, 493,
            "one-health-summons", 50, "overload", 50, "ULDA_502", "ULDA_501", "ULDA_505", "ULDA_015", "ULDA_020", "ULDA_507", "ULDA_010"),
        new Explorer("DRUID", "Elise", "ULDA_900", 2569, 314, 488, 492,
            "spells", 100, "armor", 100, "ULDA_303", "ULDA_305", "ULDA_003", "ULDA_017", "ULDA_022", "ULDA_302", "ULDA_304"),
        new Explorer("HUNTER", "Brann", "ULDA_903", 2575, 316, 486, 490,
            "hero-damage", 300, "weapon-attacks", 50, "ULDA_401", "ULDA_402", "ULDA_404", "ULDA_018", "ULDA_023", "ULDA_002", "ULDA_405"),
    };

    private readonly Dictionary<string, IDictionary<string, object>> decks;
    private readonly Dictionary<string, string> twists = new Dictionary<string, string>(StringComparer.Ordinal);
    private readonly int[] normalHealth, heroicHealth, deckSizes;

    private TombsCampaign(Dictionary<string, string[]> pools, Dictionary<string, IDictionary<string, object>> decks)
    {
        this.decks = decks;
        normalHealth = pools["health normal"].Select(int.Parse).ToArray();
        heroicHealth = pools["health heroic"].Select(int.Parse).ToArray();
        deckSizes = pools["deck-size"].Select(int.Parse).ToArray();
    }

    private static string Read(string name)
    {
        using (var stream = typeof(TombsCampaign).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidDataException("Missing Tombs resource " + name))
        using (var reader = new StreamReader(stream))
            return reader.ReadToEnd();
    }

    private static IEnumerable<IDictionary<string, object>> Rows(object list) =>
        NpcWorldJson.Array(list).Cast<object>().Select(NpcWorldJson.Object);

    private static string BossId(string hero) => hero.ToLowerInvariant().Replace("_", "-");

    internal static RunDefinition Load() => Parse(Read(Resource));

    internal static RunDefinition Parse(string text)
    {
        var root = NpcWorldJson.Object(NpcWorldJson.Parse(text));
        var pools = Read("SoloStone.Tombs.uldum-pools.txt").Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Split((char[])null, StringSplitOptions.RemoveEmptyEntries))
            .Where(fields => fields.Length > 0 && !fields[0].StartsWith("#", StringComparison.Ordinal))
            .ToDictionary(fields => string.Join(" ", fields.Take(fields[0] == "boss" ? 3 : fields[0] == "health" ? 2 : 1)),
                fields => fields.Skip(fields[0] == "boss" ? 3 : fields[0] == "health" ? 2 : 1).ToArray());
        var decks = Rows(NpcWorldJson.Parse(Read("SoloStone.Tombs.boss-decks.json"))).ToDictionary(row => NpcWorldJson.Text(row, "id"));
        var campaign = new TombsCampaign(pools, decks);
        var chapters = Rows(root["chapters"]).ToArray();
        var rosters = chapters.Select((_, i) => Enumerable.Range(1, i == 4 ? 1 : 8)
            .Select(round => pools["boss " + (i + 1) + " " + round]).ToArray()).ToArray();

        var returning = pools["passive"].Concat(pools["tavern"]).Concat(decks.Values.SelectMany(DeckReferences))
            .Where(id => id.StartsWith("DALA_", StringComparison.Ordinal)).Distinct(StringComparer.Ordinal).ToArray();
        foreach (string id in returning)
            if (!Implemented(id)) throw new InvalidDataException("Tombs returning card has no working definition: " + id);

        string source = NpcWorldJson.Text(root, "source");
        var health = pools["hero-health"].Select(long.Parse).ToArray();
        root["playerHealth"] = new Dictionary<string, object> { ["base"] = health[0], ["perWin"] = health[1] };
        root["classes"] = Explorers.Select(e => new Dictionary<string, object> {
            ["class"] = e.Class, ["hero"] = e.Hero, ["deck"] = campaign.FinaleDeck(e.Hero),
        }).ToArray();
        var bosses = rosters.SelectMany(roster => roster.SelectMany((heroes, i) => heroes.Select(hero => (Hero: hero, Round: i + 1))))
            .GroupBy(row => row.Hero, StringComparer.Ordinal).Select(group => {
                string hero = group.Key;
                bool lord = IsPhaseBoss(hero);
                return new Dictionary<string, object> {
                    ["id"] = BossId(hero), ["hero"] = hero, ["heroPower"] = PhasePower(hero, 0, false),
                    ["heroicHeroPower"] = PhasePower(hero, 0, true),
                    ["source"] = decks.TryGetValue(hero, out var deck) ? NpcWorldJson.Text(deck, "source") : source,
                    ["rounds"] = group.Select(row => (long)row.Round).Distinct().ToArray(),
                    ["deck"] = Array.Empty<object>(), ["health"] = lord ? 300L : 0L,
                    ["phaseThresholds"] = lord ? Thresholds.Select(hp => (long)hp).ToArray() : Array.Empty<long>(),
                    ["preserveBossVoice"] = true,
                };
            }).ToList();
        bosses.Add(new Dictionary<string, object> {
            ["id"] = "bazaar-bob", ["hero"] = Host, ["heroPower"] = "ULDA_Finley_HP1", ["health"] = 40L,
            ["source"] = "https://hearthstone.wiki.gg/wiki/Bazaar_Bob", ["rounds"] = Array.Empty<object>(),
            ["deck"] = Array.Empty<object>(), ["tavernHost"] = true, ["skipMulligan"] = true, ["preserveBossVoice"] = true,
        });
        root["bosses"] = bosses;
        for (int i = 0; i < chapters.Length; i++)
            chapters[i]["bosses"] = rosters[i].SelectMany(row => row).Distinct().Select(BossId).ToArray();

        root["buckets"] = Rows(NpcWorldJson.Parse(Read("SoloStone.Tombs.loot-bundles.json"))).Select(row => {
            string title = NpcWorldJson.Text(row, "id");
            return new Dictionary<string, object> {
                ["id"] = BossId(title), ["class"] = NpcWorldJson.Text(row, "class"), ["title"] = title,
                ["source"] = NpcWorldJson.Text(row, "source"), ["cards"] = NpcWorldJson.Strings(row, "cards", true).Distinct().ToArray(),
            };
        }).ToArray();
        root["treasures"] = new Dictionary<string, object> { ["passive"] = pools["passive"], ["active"] = pools["treasure"] };
        root["distinctLootCards"] = true;
        root["extraCards"] = returning.Concat(pools["tavern"]).Concat(pools["tavern-vip"].Where(id => id != "ULDA_607"))
            .Concat(chapters.Take(4).Select(row => NpcWorldJson.Text(row, "twist")))
            .Concat(Explorers.SelectMany(explorer => explorer.Powers.Concat(explorer.Treasures)))
            .Concat(rosters.Take(4).SelectMany(roster => roster.Last()).Append(TombsFinale.BossId)
                .SelectMany(hero => Enumerable.Range(0, 3).SelectMany(phase => new[] { PhaseHero(hero, phase),
                    PhasePower(hero, phase, false), PhasePower(hero, phase, true) })))
            .Append(Team).Append("ULDA_BOSS_67d").Distinct().ToArray();
        RunDefinition definition = RunDefinition.Parse(root);
        definition.UsesCardPortraits = true;
        definition.UsesDynamicLoadouts = true;
        definition.SupportsSignatureTreasure = true;
        definition.AllowRepeatEscapeTaverns = true;
        definition.PreserveCheckpointBossOnEscape = true;
        definition.LoseOnEscapeWithoutTavern = true;
        definition.RetainBossDamageUntilPersistent = true;
        definition.UseExplicitStartHero = true;
        definition.ExcludeTiesFromXp = true;
        definition.SuppressNonCombatCounters = true;
        definition.ClampCheckpointHealth = true;
        definition.HeroChapterClearsCounterId = DifferentLords;
        definition.BossWinCounterId = BossWins;
        definition.ChapterClearCounterId = Clears;
        definition.ResolveStartingDeck = campaign.StartingDeck;
        definition.PrepareEncounter = campaign.Prepare;
        definition.OrdinaryBossHealthOverride = campaign.OrdinaryHealth;
        definition.OrdinaryBossDeck = campaign.OrdinaryDeck;
        definition.BossPhaseHeroResolver = PhaseHero;
        definition.BuildDynamicLoadout = BuildLoadout;
        definition.PopulateClientSaveData = campaign.PopulateSaveData;
        definition.SettleMatch = Settle;
        foreach (var chapter in definition.Chapters)
            if (IsFinale(chapter))
            {
                chapter.ExcludeFromHeroChapterClears = true;
                chapter.FixedHeroId = Team;
                chapter.FixedClass = "MAGE";
            }
        for (int i = 0; i < 4; i++)
        {
            var chapter = definition.Chapters[i];
            chapter.BossesByRound = rosters[i].Select(row => row.Select(BossId).ToArray()).ToArray();
            campaign.twists.Add(chapter.Id, NpcWorldJson.Text(chapters[i], "twist"));
        }
        return definition;
    }

    private static IEnumerable<string> DeckReferences(IDictionary<string, object> row) =>
        Entries(row, "normal").Concat(Entries(row, "heroic"))
            .Concat(Rows(NpcWorldJson.List(row, "phases", false)).SelectMany(phase =>
                new[] { "normal", "heroic", "normalExtra", "heroicExtra" }.SelectMany(key => Entries(phase, key))))
            .Concat(Rows(NpcWorldJson.List(row, "playerDecks", false)).SelectMany(deck => Entries(deck, "cards")));

    private static IEnumerable<string> Entries(IDictionary<string, object> row, string key) =>
        Rows(NpcWorldJson.List(row, key, false)).SelectMany(entry =>
            Enumerable.Repeat(NpcWorldJson.Text(entry, "id"), NpcWorldJson.Integer(entry, "count")));

    private static bool Implemented(string id) => Cards.TryFromId(id, out var card) && card.Implemented;

    internal static EngineCard BossPower(string heroId, bool heroic)
    {
        EngineCard hero = Cards.FromId(heroId);
        int heroicPower = heroic ? hero[GameTag.HEROIC_HERO_POWER] : 0;
        return Cards.FromAssetId(heroicPower > 0 ? heroicPower : hero[GameTag.HERO_POWER])
            ?? throw new InvalidDataException("Missing hero power for " + heroId);
    }

    private static bool IsPhaseBoss(string hero) => hero == TombsFinale.BossId ||
        hero == "ULDA_BOSS_37h" || hero == "ULDA_BOSS_38h" || hero == "ULDA_BOSS_39h" || hero == "ULDA_BOSS_40h";

    internal static string PhaseHero(string hero, int phase) => phase == 0 || hero == TombsFinale.BossId ? hero : hero + (phase + 1);

    private static string PhasePower(string hero, int phase, bool heroic) =>
        hero == TombsFinale.BossId ? "ULDA_BOSS_67p" + (phase + 1) : BossPower(PhaseHero(hero, phase), heroic).Id;

    private string[] FinaleDeck(string hero)
    {
        var row = Rows(NpcWorldJson.List(decks[TombsFinale.BossId], "playerDecks")).Single(deck => NpcWorldJson.Text(deck, "hero") == hero);
        return Entries(row, "cards").Where(Implemented).ToArray();
    }

    internal static bool IsFinale(RunChapter chapter) => chapter?.Id == "sanctum-of-the-sun";

    internal IReadOnlyList<string> StartingDeck(RunChapter chapter, RunClassStart start, string hero, RunLoadout loadout,
        Func<string, string, long> progress, IReadOnlyList<string> deck, RunAdmission admission, long seed, RunDifficulty difficulty)
    {
        if (IsFinale(chapter))
        {
            if (hero != Team || loadout != null) throw new InvalidOperationException("The Sanctum starts with the explorer team.");
            return Array.Empty<string>();
        }
        Explorer explorer = Explorers.SingleOrDefault(e => e.Hero == hero && e.Class == start.Class);
        if (explorer == null || loadout?.HeroId != hero || loadout.Difficulty.HasValue && loadout.Difficulty != difficulty)
            throw new InvalidOperationException("Choose a Tombs explorer loadout.");
        long Earned(string counter) => progress?.Invoke(hero, counter) ?? 0;
        if (!explorer.EarnedPowers(Earned).Contains(loadout.HeroPowerId)
            || !explorer.EarnedTreasures(Earned).Contains(loadout.SignatureTreasureId)
            || !admission.CanUse(loadout))
            throw new InvalidOperationException("This explorer power or signature treasure is locked or unavailable.");
        if (deck == null || deck.Count == 0) throw new InvalidOperationException("Choose a Tombs starter deck.");
        if (deck.Count == 1 && deck[0] == explorer.RandomMarker)
            return RandomStart(explorer, admission, new Random(StableSeed.Derive(seed, 0, 0x554C4441)));
        if (!deck.All(admission.CanPlay)) throw new InvalidOperationException("This Tombs starter deck contains an unavailable card.");
        return deck;
    }

    internal static string[] RandomStart(Explorer explorer, RunAdmission admission, Random random)
    {
        int mask = Cards.FromId(explorer.Hero)[GameTag.MULTIPLE_CLASSES];
        var cls = (CardClass)Enum.Parse(typeof(CardClass), explorer.Class);
        var pool = RunClassCards.EligibleCards(c => c.Type == CardType.MINION || c.Type == CardType.SPELL || c.Type == CardType.WEAPON,
            c => admission.CanPlay(c.Id));
        var own = pool.Where(c => c.Class == cls || (mask & (1 << ((int)c.Class - 1))) != 0 && c.Class != CardClass.NEUTRAL);
        var cards = Sample(own, 6, random).Concat(Sample(pool.Where(c => c.Class == CardClass.NEUTRAL), 4, random));
        var result = Sample(cards, 10, random).Select(c => c.Id).ToArray();
        if (result.Length != 10) throw new InvalidOperationException("Too few legal Tombs starter cards.");
        return result;
    }

    private static T[] Sample<T>(IEnumerable<T> pool, int size, Random random)
    {
        var cards = pool.ToArray();
        for (int i = 0; i < Math.Min(size, cards.Length); i++)
        {
            int choice = random.Next(i, cards.Length);
            T card = cards[choice];
            cards[choice] = cards[i];
            cards[i] = card;
        }
        return cards.Take(size).ToArray();
    }

    internal static string[] Fallback(string hero, int size, RunAdmission admission, Random random)
    {
        var cls = Cards.FromId(hero).Class;
        return Sample(RunClassCards.EligibleCards(c => (c.Class == cls || c.Class == CardClass.NEUTRAL)
            && (c.Type == CardType.SPELL || c.Type == CardType.MINION), c => admission.CanPlay(c.Id)), size, random)
            .Select(c => c.Id).ToArray();
    }

    private static string[] Playable(IEnumerable<string> ids, RunAdmission admission) => ids.Where(id => {
        if (admission.CanPlay(id)) return true;
        if (id.StartsWith("DALA_", StringComparison.Ordinal))
            throw new InvalidDataException("Tombs returning card is unavailable: " + id);
        return false;
    }).Select(RunEncounterSpec.CurrentPrinting).ToArray();

    internal string[] OrdinaryDeck(string hero, int round, string mode, RunAdmission admission, Random random)
    {
        int size = deckSizes[round - 1];
        if (!decks.TryGetValue(hero, out var row)) return Fallback(hero, size, admission, random);
        var cards = Playable(Entries(row, mode), admission);
        if (cards.Length == 0) return Fallback(hero, size, admission, random);
        if (row.TryGetValue("hasQuantity", out object quantities) && NpcWorldJson.Boolean(NpcWorldJson.Object(quantities), mode))
            return Sample(cards, size, random);
        var result = new List<string>(size);
        while (result.Count < size) result.AddRange(Sample(cards, size - result.Count, random));
        return result.ToArray();
    }

    internal int OrdinaryHealth(int round, RunDifficulty difficulty) =>
        (difficulty == RunDifficulty.Heroic ? heroicHealth : normalHealth)[round - 1];

    internal void Prepare(RunEncounter encounter, RunState state, RunAdmission admission, Func<string, string, long> progress)
    {
        string hero = encounter.Boss.Hero;
        bool heroic = encounter.Difficulty == RunDifficulty.Heroic;
        bool finale = hero == TombsFinale.BossId;
        if (!encounter.Boss.TavernHost && !IsPhaseBoss(hero))
            encounter.BossHealth = OrdinaryHealth(encounter.Round, encounter.Difficulty);
        if (encounter.Boss.TavernHost) encounter.PlayerHealth = Cards.FromId(state.Hero).Health;
        var random = new Random(StableSeed.Derive(state.Seed, state.Step, 0x544F4D42));
        string mode = heroic ? "heroic" : "normal";
        var phases = new List<TombsBossPhase>();
        int phase = RunEncounterSpec.PhaseAt(encounter.BossHealth, encounter.Boss.PhaseThresholds);
        string[] deck;
        if (IsPhaseBoss(hero))
        {
            var rows = Rows(NpcWorldJson.List(decks[hero], "phases")).ToArray();
            deck = Playable(Entries(rows[phase], mode), admission);
            for (int i = phase + 1; i < Thresholds.Length + 1; i++)
                phases.Add(new TombsBossPhase {
                    HealthAtOrBelow = Thresholds[i - 1], HeroPowerCardId = PhasePower(hero, i, heroic),
                    Deck = Playable(Entries(rows[i], mode), admission), ExtraCards = Playable(Entries(rows[i], mode + "Extra"), admission),
                });
            if (deck.Length == 0 || phases.Any(p => p.Deck.Length == 0))
                throw new InvalidDataException("Missing Tombs phase deck for " + hero);
        }
        else deck = encounter.Boss.TavernHost ? Array.Empty<string>() : OrdinaryDeck(hero, encounter.Round, mode, admission, random);

        string power = IsPhaseBoss(hero) ? PhasePower(hero, phase, heroic) : encounter.Boss.TavernHost ? encounter.Boss.HeroPower : BossPower(hero, heroic).Id;
        if (!admission.CanPlay(power)) throw new InvalidDataException("Unavailable Tombs power " + power);
        bool vip = state.Passives.Contains("ULDA_011");
        bool twist = twists.TryGetValue(encounter.ChapterId, out string twistId) && !encounter.Boss.TavernHost;
        var party = finale ? Explorers.Select(explorer => {
            long Earned(string key) => progress?.Invoke(explorer.Hero, key) ?? 0;
            return new TombsFinaleExplorer {
                Hero = explorer.Hero, Powers = explorer.EarnedPowers(Earned).ToArray(),
                Deck = Playable(FinaleDeck(explorer.Hero).Concat(explorer.EarnedTreasures(Earned)), admission),
            };
        }).ToArray() : null;
        encounter.PrepareSpec = spec => {
            spec.NpcHero = PhaseHero(hero, phase);
            spec.NpcHeroPower = power;
            spec.NpcDeck = deck.ToList();
            spec.NpcHasNoDeck = deck.Length == 0;
            spec.FirstPlayer = 1;
            spec.ForceFirstPlayer = true;
            spec.SkipMulligan = finale || encounter.Boss.TavernHost;
            spec.NpcCoin = !encounter.Boss.TavernHost;
            if (finale) spec.PlayerHeroPower = Explorers[0].Powers[0];
            spec.PreOpeningSetup = game => {
                TombsRules.InstallRun(game, state.BossesDefeated, vip);
                AdventureHeroPowers.Activate(game.Player2);
                if (encounter.Boss.TavernHost)
                {
                    game.Player1.HeroPowerDisabled = true;
                    game.Player2.HeroPowerDisabled = true;
                }
                if (twist) StartOfGameRules.AddLoadout(game.Player1, new[] { twistId });
                TombsBossPhases.Install(game.Player2, phases);
                if (encounter.Boss.PhaseThresholds.Count > 0)
                {
                    int phaseMax = phase > 0 ? Thresholds[phase - 1] : encounter.Boss.Health;
                    if (phaseMax > 0 && encounter.BossHealth > 0 && encounter.BossHealth <= phaseMax)
                    {
                        game.Player2.Hero.BaseHealth = phaseMax;
                        game.Player2.Hero.Damage = phaseMax - encounter.BossHealth;
                    }
                }
                if (finale) TombsFinale.Initialize(game, party, heroic);
            };
            if (finale) spec.OpeningChoice = game => TombsFinale.OfferExplorer(game);
        };
    }

    internal static RunLoadout BuildLoadout(string heroId, RunDifficulty difficulty, int deckId,
        IReadOnlyList<string> deckCards, string heroPowerId, string signatureTreasureId)
    {
        var explorer = Explorers.SingleOrDefault(e => e.Hero == heroId)
            ?? throw new InvalidOperationException("Choose a Tombs explorer.");
        bool isRandom = deckCards != null && deckCards.Count == 1 && deckCards[0] == explorer.RandomMarker;
        if (deckId <= 0 || deckCards == null || (!isRandom && deckCards.Count != 10))
            throw new InvalidOperationException("Choose a starter deck for this explorer.");
        return new RunLoadout {
            HeroId = heroId, Difficulty = difficulty,
            StarterDeckId = deckId.ToString(System.Globalization.CultureInfo.InvariantCulture),
            HeroPowerId = heroPowerId ?? explorer.Powers[0],
            SignatureTreasureId = signatureTreasureId ?? explorer.Treasures[0],
        };
    }

    private void PopulateSaveData(Dictionary<int, long[]> values, RunDifficulty difficulty, bool previewIdle,
        Func<string, string, long> progress, Func<string, string[]> previewChapterBosses, Func<string, int> dbf)
    {
        foreach (var explorer in Explorers)
        {
            long Progress(string counter) => progress(explorer.Hero, counter);
            for (int i = 0; i < explorer.Counters.Length; i++)
                values[explorer.PowerSubkey + i] = new[] { Progress(explorer.Counters[i]) };
            var winKeys = RunSaveData.ClassWinSubkeys[explorer.Class];
            values[winKeys[0]] = new[] { Progress(BossWins) };
            values[winKeys[1]] = new[] { Progress(Clears) };
            values[explorer.DamageSubkey] = new[] { Progress(LordDamage) };
            values[explorer.LordSubkey] = new[] { Progress(DifferentLords) };
        }
        if (previewIdle)
        {
            values[RunSaveData.NextBossFight] = previewChapterBosses(null)
                .Select(id => id == null ? 0L : dbf(id)).ToArray();
            values[RunSaveData.NextBossHealth] = new long[] { OrdinaryHealth(1, difficulty) };
        }
    }

    private static void Settle(SabberStoneCore.Model.Game game, int startingCheckpointHealth,
        ref RunFightResult result, ref int? bossHealth, List<RunDeckEdit> edits,
        out IReadOnlyDictionary<string, long> counters)
    {
        if (TombsRules.Escaped(game))
        {
            result = RunFightResult.Escaped;
            bossHealth = TombsRules.EscapeHealth(game);
        }
        var power = TombsRules.HeroPowerChoice(game.Player1);
        if (power != null) edits.Add(new RunDeckEdit { Kind = RunDeckEditKind.HeroPower, CardId = power.Id });
        int damage = TombsRules.PlagueLordDamage(game);
        if (damage > 0) edits.Add(new RunDeckEdit { Kind = RunDeckEditKind.BossDamage, Amount = damage });
        foreach (var bonus in TombsRules.NextBossBonus(game))
            if (bonus.Id == "ULDA_504")
            {
                edits.Add(new RunDeckEdit { Kind = RunDeckEditKind.NextBossMana, Amount = 4 });
                edits.Add(new RunDeckEdit { Kind = RunDeckEditKind.NextBossDraws, Amount = 2 });
            }
        counters = Counters(game, startingCheckpointHealth, result);
    }

    internal static IReadOnlyDictionary<string, long> Counters(SabberStoneCore.Model.Game game, int startingLordHealth, RunFightResult result)
    {
        // Ties preserve the checkpoint only. Taverns, escapes, and Tekahn do not advance explorer unlocks.
        if (result != RunFightResult.Won && result != RunFightResult.Lost || TombsRules.IsTavern(game)
            || game.Player2.Hero.Card.Id == TombsFinale.BossId) return null;
        var player = game.Player1;
        var boss = game.Player2;
        var query = game.HistoryFacts.Query;
        var damage = query.Damage().Where(f => f.SourceControllerId == player.Id).ToArray();
        return new Dictionary<string, long> {
            ["spells"] = player.PlayHistory.Count(play => play.SourceCard?.Type == CardType.SPELL),
            ["armor"] = query.ArmorGains().Where(f => f.ControllerId == player.Id).Sum(f => (long)f.Amount),
            ["hero-damage"] = damage.Where(f => f.VictimType == CardType.HERO && f.VictimControllerId == boss.Id).Sum(f => (long)f.Amount),
            ["weapon-attacks"] = TombsRules.WeaponAttacks(player),
            ["combos"] = query.Combos().Count(f => f.ControllerId == player.Id) + TombsRules.ExtraCombos(player),
            ["spell-damage"] = damage.Where(f => f.SourceKind == CardType.SPELL).Sum(f => (long)f.Amount),
            ["one-health-summons"] = query.Summons().Count(f => f.ControllerId == player.Id && f.DefinitionKnown && Cards.FromAssetId(f.DbfId)?.Health == 1),
            ["overload"] = player.OverloadThisGame,
            [LordDamage] = Math.Max(0, startingLordHealth - Math.Max(0, boss.Hero.Health)),
        };
    }
}
#endif
