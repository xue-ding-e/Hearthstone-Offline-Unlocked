using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using SabberStoneCore.Model;

// Arena (#6): data/npc/arena-decks-v1.json (decks drafted by the draft bot), the merged library leaving every ladder and Casual pool
// untouched, and the Arena matchmaker (determinism, record-weighted quality buckets, no repeat within a run, no rigging).
internal static class ArenaSuite
{
    // Use fixed outcomes to isolate the queue from the strength of the player and pilot.
    internal static void Schedules(string catalog, string output, int runs, bool pair)
    {
        var arena = ArenaDeckCatalog.Parse(File.ReadAllText(catalog));
        var ranked = NpcDeckLibrary.Parse(Program.Data("decks-v1.json"));
        var world = NpcWorld.Generate(new NpcWorldCatalogs(arena.MergeInto(ranked),
            SkillCatalog.Parse(Program.Data("skills-v1.json")), PersonalityCatalog.Parse(Program.Data("personalities-v1.json")),
            NpcNotables.Parse(Program.Data("notables-v1.json")), NpcNameTables.Parse(Program.Data("names-v1.json")),
            NpcCosmeticPool.Parse(Program.Data("cosmetics-v1.json"))));
        var queue = new ArenaMatchmaker(world, arena, null, SyntheticNpcWorld.StubProfile);
        using (var writer = new StreamWriter(output))
        {
            writer.WriteLine("level,run,wins,losses,deck,hero,bucket,npc,skill,rating,notable,personality,taste,seed,style,tempo,control,tribal,discover,brewer");
            foreach (var level in new[] { NpcDifficulties.Easy, NpcDifficulties.Medium, NpcDifficulties.Hard })
            {
                for (int run = 0; run < runs; run++)
                {
                    var decks = new List<string>();
                    var npcs = new List<string>();
                    int wins = 0, losses = 0;
                    while (wins < 12 && losses < 3)
                    {
                        int i = wins + losses;
                        var e = queue.Choose(new ArenaRequest(30000 + run, i, wins, losses, decks, npcs, level), pair, false);
                        var traits = arena.Preferences(e.Deck);
                        var fits = string.Join(",", Enum.GetValues(typeof(ArenaStyle)).Cast<ArenaStyle>().Skip(1)
                            .Select(style => traits.Fit(style).ToString("F4", CultureInfo.InvariantCulture)));
                        writer.WriteLine(FormattableString.Invariant($"{level.Id},{run},{wins},{losses},{e.Deck.Id},{e.Deck.Class},{arena.BucketOf(e.Deck.Id)},{e.Npc.Id},{e.Skill.Id},{e.Npc.HomeRating},{e.Npc.Notable},{e.Npc.PersonalityId},{e.Npc.Taste},{e.MatchSeed},{ArenaPreferences.Resolve(e.Npc)},{fits}"));
                        decks.Add(e.Deck.Id);
                        npcs.Add(e.Npc.Id);
                        if (StableSeed.Index(StableSeed.Derive(run, i), 100) < (run % 2 == 0 ? 50 : 90)) wins++;
                        else losses++;
                    }
                }
            }
        }
    }

    internal static void Run()
    {
        var personalities = PersonalityCatalog.Parse(Program.Data("personalities-v1.json"));
        var notables = NpcNotables.Parse(Program.Data("notables-v1.json"));
        var names = NpcNameTables.Parse(Program.Data("names-v1.json"));
        var cosmetics = NpcCosmeticPool.Parse(Program.Data("cosmetics-v1.json"));
        var skills = SkillCatalog.Parse(Program.Data("skills-v1.json"));
        var ranked = NpcDeckLibrary.Parse(Program.Data("decks-v1.json"));
        var casual = CasualDeckCatalog.Parse(Program.Data("casual-decks-v1.json"));
        var arenaData = NpcWorldJson.Object(NpcWorldJson.Parse(Program.Data("arena-decks-v1.json")));
        var arena = ArenaDeckCatalog.Load(arenaData);

        Catalog(arena, ranked, casual);
        CuratedDrafts(arena, arenaData);
        var merged = arena.MergeInto(casual.MergeInto(ranked));
        var rankedWorld = NpcWorld.Generate(new NpcWorldCatalogs(ranked, skills, personalities, notables, names, cosmetics));
        var world = NpcWorld.Generate(new NpcWorldCatalogs(merged, skills, personalities, notables, names, cosmetics));
        var casualWorld = NpcWorld.Generate(new NpcWorldCatalogs(casual.MergeInto(ranked), skills, personalities, notables, names, cosmetics));
        Pools(rankedWorld, casualWorld, world, ranked, merged, casual);
        var matchmaker = new ArenaMatchmaker(world, arena, null, SyntheticNpcWorld.StubProfile);
        Queue(world, arena, matchmaker);
        Personalities(world, arena);
        HeroSkins(world, arena, cosmetics);
        ReplyTable(arena, matchmaker);
        Console.WriteLine("arena suite passed");
    }

    private static void DiscoverSources(ArenaDeckCatalog catalog)
    {
        var game = PassivitySuite.Fixture(10, "CAP_403");
        SabberStoneCore.Model.Entities.Entity.FromCard(game.Player2, Cards.FromId("CS2_200"), zone: game.Player2.DeckZone);
        var spell = game.Player1.HandZone.Single();
        Program.Require(game.Process(game.Player1.Options().First(t => t.Source == spell)) && game.Player1.Choice != null,
            "Frame Job opens an enemy deck choice");
        var pilot = new GoldenPilot(NpcCatalog.All[0], PassivitySuite.Plan());
        pilot.Options.FairViewFactory(game, 1, 71, DeckStyle.Control);
        var inputs = pilot.PublicInputs;
        Program.Require(inputs.DiscoverSource == "CAP_403" && inputs.Offered.Count == 2, "pending Frame Job offers");
        foreach (string id in new[] { inputs.DiscoverSource, "TLC_365", "TLC_462", "TLC_483" })
        {
            var deck = catalog.Library.Decks.First(d => d.ExpandedCardIds().Contains(id));
            // Make both offers valuable so a false positive cannot pass by scoring zero.
            var prefs = new ArenaPreferences(deck, null, null, inputs.Offered.Select(o => o.Value).ToArray());
            Program.Require(inputs.Offered.All(o => prefs.For(ArenaStyle.Discover).DiscoverBonus(o.Value, id) == 0),
                "no friendly offer preference for " + id);
        }
    }

    private static void Personalities(NpcWorld world, ArenaDeckCatalog catalog)
    {
        var filtered = catalog.Keep(_ => true);
        foreach (var deck in catalog.Library.Decks)
        {
            var before = catalog.Preferences(deck);
            var after = filtered.Preferences(deck);
            Program.Require(before.Fit(ArenaStyle.Brewer) == after.Fit(ArenaStyle.Brewer), "boot keeps synergy " + deck.Id);
        }
        var food = filtered.Library.Decks.First(d => d.ExpandedCardIds().Contains("TLC_830"));
        var opening = new MulliganView(new[] { new MulliganCard(1, "CS2_231", 1), new MulliganCard(2, "TLC_822", 2) },
            false, food.ExpandedCardIds(), SabberStoneCore.Enums.CardClass.MAGE);
        foreach (var source in new[] { catalog, filtered })
            Program.Require(source.Preferences(food).For(ArenaStyle.Brewer).Opening(opening, AutoDeckPlan.Derive(food),
                new List<int> { 1 }).Contains(2), "boot keeps Beast Ladder support");

        var classic = new ArenaMatchmaker(world, ArenaDeckCatalog.Parse(Program.Data("arena-classic-decks-v1.json")));
        for (int seed = 0; seed < 12; seed++)
        {
            var request = new ArenaRequest(seed, 0, 0, 0, null, null);
            var encounter = classic.Choose(request);
            Program.Require(encounter.Profile.Arena == null && encounter.Npc == classic.Choose(request, false, false).Npc,
                "Classic Arena retains its original pilot and opponent");
        }
        DiscoverSources(filtered);
        var queue = new ArenaMatchmaker(world, filtered);
        var styles = new HashSet<ArenaStyle>();
        int switched = 0;
        for (int seed = 0; seed < 240; seed++)
        {
            var level = new[] { NpcDifficulties.Easy, NpcDifficulties.Medium, NpcDifficulties.Hard }[seed % 3];
            var request = new ArenaRequest(70000 + seed, seed / 3 % 12, seed / 3 % 12, 0, null, null, level);
            var baseline = queue.Choose(request, false, false);
            var paired = queue.Choose(request, true, false);
            var played = queue.Choose(request, false, true);
            var styled = queue.Choose(request);
            Program.Require(baseline.Deck == styled.Deck && baseline.MatchSeed == styled.MatchSeed &&
                baseline.Skill.Id == styled.Skill.Id && baseline.Npc.Notable == styled.Npc.Notable &&
                Math.Abs(styled.Rating - baseline.Rating) < 40, "pairing preserves the encounter stratum");
            Program.Require(baseline.Npc == played.Npc && styled.Npc == paired.Npc &&
                paired.Profile.Arena == null && baseline.Profile.Arena == null, "independent Arena controls");
            if (baseline.Npc != styled.Npc) switched++;
            foreach (var encounter in new[] { paired, styled })
            {
                var pilotProfile = encounter.WithReplyPrior(ReplyPrior.Arena).Profile;
                var tuned = SkilledPilot.Tune(pilotProfile, null, SkilledVariant.NoReply);
                Program.Require((tuned.SkillRollId ?? tuned.Id) == baseline.Profile.Id &&
                    tuned.Id == encounter.Npc.Id, "Arena pairing preserves skill rolls and visible identity");
            }
            var style = ArenaPreferences.Resolve(styled.Npc);
            styles.Add(style);
            var profile = styled.WithReplyPrior(ReplyPrior.Arena).Profile;
            Program.Require((profile.Arena?.Style ?? ArenaStyle.Neutral) == style &&
                profile.Arena == styled.Profile.Arena && profile.WithFixes(profile.Fixes).Arena == profile.Arena &&
                SkilledPilot.Tune(profile, null, SkilledVariant.NoReply).Arena == profile.Arena, "encounter keeps Arena preference");
            var normal = NpcEncounterProfiles.Build(styled.Npc, styled.Deck, styled.Personality, styled.Skill);
            Program.Require(normal.Arena == null, "ordinary profile unchanged");
        }
        Program.Require(switched > 0 && styles.Count == Enum.GetValues(typeof(ArenaStyle)).Length, "Arena preference coverage");

        var view = PassivitySuite.View(PassivitySuite.Fixture(10, "CS2_231", "CS2_200"));
        var plays = view.Actions.Where(a => a.Type == SabberStoneCore.Tasks.PlayerTasks.PlayerTaskType.PLAY_CARD)
            .GroupBy(a => a.Source).Select(g => g.First()).ToArray();
        Program.Require(plays.Length == 2, "two different playable minions");
        TurnLine Line(int index, double score) => new TurnLine { State = view.Apply(plays[index]), Completed = true,
            PublicBoardSafe = true, Value = score, Actions = new List<BotAction> { plays[index] } };
        var best = Line(0, 20);
        var other = Line(1, 17);
        var preferred = view.Facts.Own.Hand.Single(c => c.EntityId == plays[1].Source).CardId;
        var hint = new ArenaPlay(ArenaStyle.Tribal, new[] { preferred });
        var lines = new List<TurnLine> { best, other };
        TurnLine Pick() => hint.Pick(best, lines, view.Facts);
        Program.Require(Pick() == best, "one tribal member alone cannot justify three points");
        other.Value = 18.6;
        Program.Require(Pick() == other && other.Value == 18.6 && best.Value == 20, "primary preference keeps scores");
        other.Value = 18.4;
        Program.Require(Pick() == best, "primary bonus is limited to 1.5");
        var first = view.Facts.Own.Hand.Single(c => c.EntityId == plays[0].Source).CardId;
        var brewer = new ArenaPlay(ArenaStyle.Brewer, new[] { preferred }, new[] { first });
        var combo = Line(1, 17.1);
        combo.Actions.Add(plays[0]);
        var combos = new List<TurnLine> { best, combo };
        Program.Require(brewer.Pick(best, combos, view.Facts) == combo, "setup before payoff earns the full bonus");
        combo.Actions.Reverse();
        Program.Require(brewer.Pick(best, combos, view.Facts) == best, "reversed sequence gets no combo bonus");
        var questView = PassivitySuite.View(PassivitySuite.Fixture(10, "TLC_830", "CS2_171"));
        var actions = questView.Actions.Where(a => a.Type == SabberStoneCore.Tasks.PlayerTasks.PlayerTaskType.PLAY_CARD)
            .GroupBy(a => a.Source).Select(g => g.First()).OrderByDescending(a =>
                QuestValue.IsQuest(questView.Facts.Own.Hand.Single(c => c.EntityId == a.Source).CardId)).ToList();
        Program.Require(actions.Count == 2, "Quest and Beast playable");
        TurnLine Sequence(List<BotAction> order) => new TurnLine {
            State = questView.Apply(order[0]).Apply(order[1]), Actions = order,
            Completed = true, PublicBoardSafe = true, Value = 20 };
        var questFirst = Sequence(actions);
        var beastFirst = Sequence(actions.AsEnumerable().Reverse().ToList());
        foreach (var style in new[] { ArenaStyle.Tribal, ArenaStyle.Brewer })
        {
            var quest = new ArenaPlay(style, new[] { "CS2_171" }, new[] { "TLC_830" });
            Program.Require(quest.Pick(beastFirst, new List<TurnLine> { beastFirst, questFirst }, questView.Facts) == questFirst,
                "Quest before its trigger " + style);
        }
        var discover = new ArenaPlay(ArenaStyle.Discover, new[] { first }, null, id => id == preferred ? 1 : 0);
        Program.Require(discover.DiscoverBonus(preferred, first) == 1 && discover.DiscoverBonus(preferred, null) == 0,
            "only recognized Discover sources get offer preferences");
        var early = Line(1, 20);
        early.Actions.Add(plays[0]);
        var late = Line(0, 20);
        late.Actions.Add(plays[1]);
        var orders = new List<TurnLine> { late, early };
        var draw = new ArenaPlay(ArenaStyle.Discover, Array.Empty<string>(), drawCards: new[] { preferred });
        Program.Require(hint.Pick(late, orders, view.Facts) == early &&
            draw.Pick(late, orders, view.Facts) == early, "lead with tribe or draw on tied orders");
        early.Value = 19.99;
        Program.Require(hint.Pick(late, orders, view.Facts) == late &&
            draw.Pick(late, orders, view.Facts) == late, "ordering cannot spend score");
        var plan = PassivitySuite.Plan();
        var hand = new MulliganView(new[] { new MulliganCard(10, first, 1), new MulliganCard(11, preferred, 3),
            new MulliganCard(12, "GAME_005", 0), new MulliganCard(13, preferred, 5) }, true,
            new[] { first, preferred }, SabberStoneCore.Enums.CardClass.MAGE);
        Program.Require(brewer.Opening(hand, plan, new List<int> { 10 }).SequenceEqual(new[] { 10, 11 }),
            "package support with early curve, never the coin or expensive duplicate");
        Program.Require(!brewer.Opening(hand, plan, new List<int>()).Any(), "no unsupported slow keep");
        Program.Require(new ArenaPlay(ArenaStyle.Discover, new[] { preferred }).Opening(hand, plan,
            new List<int> { 10 }).SequenceEqual(new[] { 10, 11 }), "one affordable generator");
        other.Value = 16.99;
        Program.Require(Pick() == best, "outside the three-point band");
        other.Value = 19;
        other.PublicBoardSafe = false;
        Program.Require(Pick() == best, "unsafe alternative");
        other.PublicBoardSafe = true;
        other.Survival = .9;
        Program.Require(Pick() == best, "survival comparison");
        other.Survival = null;
        other.Completed = false;
        Program.Require(Pick() == best, "partial line");
        other.Completed = true;
        best.UnverifiedWin = true;
        Program.Require(Pick() == best, "uncertain win");
        best.UnverifiedWin = false;
        best.Value = 1000000;
        Program.Require(Pick() == best, "terminal win");
        best.Value = 20;
        var pass = new TurnLine { Value = 19.5, Completed = true, PublicBoardSafe = true };
        lines.Add(pass);
        Program.Require(Pick() == best && hint.Pick(pass, lines, view.Facts) == pass, "pass boundary");
    }

    private static void Catalog(ArenaDeckCatalog arena, NpcDeckLibrary ranked, CasualDeckCatalog casual)
    {
        Program.Require(arena.Decks.Count == 200, "Arena deck count: " + arena.Decks.Count);
        Program.Require(arena.Library.ActiveMeta == ranked.ActiveMeta, "Arena decks share the active meta");
        Program.Require(arena.Decks.All(d => d.Admission == "arena" && !d.Admitted && d.Origin == "arena-drafted"), "every Arena deck is admission arena");
        Program.Require(arena.Decks.All(d => ranked.Find(d.Id) == null && casual.Library.Find(d.Id) == null), "Arena ids never collide with ranked or Casual decks");
        Program.Require(arena.Buckets.Count == ArenaDeckCatalog.BucketCount && arena.Buckets.All(b => b.Count == 40), "five equal quality buckets");
        for (int b = 1; b < arena.Buckets.Count; b++)
            Program.Require(arena.Buckets[b].Min(d => arena.Quality[d.Id]) >= arena.Buckets[b - 1].Max(d => arena.Quality[d.Id]), "buckets ordered by quality");
        int built = 0;
        foreach (var entry in arena.Decks)
        {
            var deck = NpcDeckLibrary.ToLocalDeck(entry, entry.Name);
            var cards = deck.Build();
            Program.Require(cards.Count == 30 && cards.All(c => c != null && c.Implemented && c.Collectible), "Arena deck loads in the engine: " + entry.Id);
            Program.Require(LocalDecks.PlayerHeroes.Contains(entry.Hero) && Cards.FromId(entry.Hero) != null, "Arena deck hero valid: " + entry.Id);
            Program.Require(AutoDeckPlan.Derive(entry) != null, "Arena deck derives a plan: " + entry.Id);
            built++;
        }
        Program.Require(built == 200, "all Arena decks checked");
        var bad = new List<string>();
        try { ArenaDeckCatalog.Parse(Program.Data("decks-v1.json")); } catch (System.IO.InvalidDataException) { bad.Add("ranked"); }
        try { ArenaDeckCatalog.Parse(Program.Data("casual-decks-v1.json")); } catch (System.IO.InvalidDataException) { bad.Add("casual"); }
        Program.Require(bad.Count == 2, "a ranked or Casual library is refused as an Arena catalog");
    }

    private static void CuratedDrafts(ArenaDeckCatalog arena, IDictionary<string, object> arenaData)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "data", "arena", "legendary-groups-v1.json");
        var groupData = NpcWorldJson.Object(NpcWorldJson.Parse(File.ReadAllText(path)));
        var groups = NpcWorldJson.List(groupData, "groups").Cast<object>().Select(NpcWorldJson.Object)
            .ToDictionary(row => NpcWorldJson.Text(row, "legendary"), StringComparer.Ordinal);
        var drafts = NpcWorldJson.List(arenaData, "decks").Cast<object>().Select(NpcWorldJson.Object)
            .ToDictionary(row => NpcWorldJson.Text(row, "id"), StringComparer.Ordinal);
        var classCounts = arena.Decks.GroupBy(deck => deck.Class).OrderBy(g => g.Key.ToString(), StringComparer.Ordinal).ToArray();
        Program.Require(classCounts.Length == 11 && classCounts.All(g => g.Count() >= 15 && g.Count() <= 22),
            "all eleven Arena classes are well represented");
        var usedGroups = new HashSet<string>(StringComparer.Ordinal);
        foreach (var deck in arena.Decks)
        {
            var draft = drafts[deck.Id];
            string legendary = NpcWorldJson.Text(draft, "legendaryGroup");
            Program.Require(NpcWorldJson.Integer(draft, "rulesVersion") == 3 && groups.ContainsKey(legendary), "v3 curated group " + deck.Id);
            var group = groups[legendary];
            string hero = NpcWorldJson.Text(group, "hero", false);
            var supports = NpcWorldJson.Strings(group, "cards", true);
            var traits = NpcWorldJson.Object(group["synergy"]);
            var archetype = NpcDeckLibrary.ParseEnum<DeckArchetype>(NpcWorldJson.Text(traits, "curve"));
            var cards = new HashSet<string>(deck.Cards.Select(card => card.Id), StringComparer.Ordinal);
            Program.Require((hero == null || hero == deck.Hero) && cards.Contains(legendary) && supports.Count == 3 && supports.All(cards.Contains)
                && deck.Tags.Archetype == archetype, "deck contains its chosen, class-legal group and uses its archetype " + deck.Id);
            double synergy = NpcWorldJson.Number(draft, "synergy");
            Program.Require(synergy >= 0 && synergy <= 2.4, "valid synergy score " + deck.Id);
            usedGroups.Add(legendary);
        }
        var top = arena.Buckets.Last();
        int topGroups = top.Select(d => NpcWorldJson.Text(drafts[d.Id], "legendaryGroup")).Distinct().Count();
        int twoLargest = top.GroupBy(d => d.Class).Select(g => g.Count()).OrderByDescending(n => n).Take(2).Sum();
        Program.Require(topGroups >= 28 && twoLargest <= 16, "top Arena variety: " + topGroups + " groups, top two classes " + twoLargest);
        Program.Require(usedGroups.Count >= 100, "broad legendary group coverage: " + usedGroups.Count);
        var skillGroups = drafts.Values.GroupBy(row => NpcWorldJson.Number(row, "skill")).OrderBy(g => g.Key).ToArray();
        Program.Require(skillGroups.Length == 5 && skillGroups.All(g => g.Count() == 40), "five equal drafter skill samples");
        double MeanSynergy(IEnumerable<IDictionary<string, object>> rows) => rows.Average(row => NpcWorldJson.Number(row, "synergy"));
        double MeanQuality(IEnumerable<IDictionary<string, object>> rows) => rows.Average(row => NpcWorldJson.Number(row, "quality"));
        double BucketSynergy(int bucket) => MeanSynergy(arena.Buckets[bucket].Select(deck => drafts[deck.Id]));
        for (int i = 1; i < skillGroups.Length; i++)
            Program.Require(MeanQuality(skillGroups[i]) > MeanQuality(skillGroups[i - 1])
                && MeanSynergy(skillGroups[i]) > MeanSynergy(skillGroups[i - 1]), "quality and synergy rise at skill " + skillGroups[i].Key);
        Program.Require(MeanSynergy(skillGroups[4]) > MeanSynergy(skillGroups[0]) + 0.15,
            "top-skill drafters make more synergistic regular picks");
        Program.Require(BucketSynergy(4) > BucketSynergy(0) + 0.15, "top quality bucket has more synergistic decks");
        string Number(double value) => value.ToString("0.0000", CultureInfo.InvariantCulture);
        Console.WriteLine("Arena classes: " + string.Join(", ", classCounts.Select(g => g.Key + "=" + g.Count()))
            + ". Distinct groups: " + usedGroups.Count + ", top 40: " + topGroups + ", two largest top-40 classes: " + twoLargest);
        Console.WriteLine("Arena bucket quality (low to high): " + string.Join(", ", arena.Buckets.Select(bucket =>
            Number(bucket.Min(deck => arena.Quality[deck.Id])) + "-" + Number(bucket.Max(deck => arena.Quality[deck.Id])))));
        Console.WriteLine("Arena quality/synergy by skill: " + string.Join(", ", skillGroups.Select(g =>
            g.Key.ToString(CultureInfo.InvariantCulture) + "=" + Number(MeanQuality(g)) + "/" + Number(MeanSynergy(g)))));
    }

    // The merged library adds only non-admitted decks: generation, deck pools, skills, inference and both queues see the same world.
    private static void Pools(NpcWorld rankedWorld, NpcWorld casualWorld, NpcWorld world, NpcDeckLibrary ranked, NpcDeckLibrary merged, CasualDeckCatalog casual)
    {
        Program.Require(casualWorld.All.Count == world.All.Count, "same NPC count");
        for (int i = 0; i < world.All.Count; i++)
        {
            var a = casualWorld.All[i]; var b = world.All[i];
            Program.Require(a.Id == b.Id && a.DisplayName == b.DisplayName && a.HomeRating == b.HomeRating && a.PersonalityId == b.PersonalityId
                && a.Taste == b.Taste && a.SkillId == b.SkillId && a.DeckIds.SequenceEqual(b.DeckIds) && a.CardBack == b.CardBack, "Arena decks change no NPC: " + a.Id);
        }
        Program.Require(ranked.Population().Select(p => p.Id).SequenceEqual(merged.Population().Select(p => p.Id)), "deck inference population is unchanged");
        Program.Require(merged.Admitted.Select(d => d.Id).SequenceEqual(ranked.Admitted.Select(d => d.Id)), "admitted decks are unchanged");
        Program.Require(world.All.All(n => n.DeckIds.All(id => !id.StartsWith("npc-arena-", StringComparison.Ordinal))), "no NPC owns an Arena deck");
        Program.Require(casual.Decks.All(d => !d.Id.StartsWith("npc-arena-", StringComparison.Ordinal)), "Casual catalog holds no Arena deck");
        // Neither queue ever serves an Arena deck.
        var ladder = new LadderMatchmaker(world, null, SyntheticNpcWorld.StubProfile);
        var casualQueue = new CasualMatchmaker(world, casual, null, null, SyntheticNpcWorld.StubProfile);
        int served = 0;
        for (int i = 0; i < 300; i++)
        {
            double rating = 800 + i * 5;
            var l = ladder.Next(new MatchRequest(77 + i, i, Math.Min(150, i / 2), rating, null, new PastEncounter[0]));
            var c = casualQueue.Next(new CasualRequest(78 + i, i, 0, rating, new PastEncounter[0]));
            Program.Require(!l.Deck.Id.StartsWith("npc-arena-", StringComparison.Ordinal) && !c.Deck.Id.StartsWith("npc-arena-", StringComparison.Ordinal), "queues never serve an Arena deck");
            served++;
        }
        Program.Require(served == 300, "queues sampled");
    }

    // The Arena reply prior: a table of the drafted decks, used by an Arena encounter only (every other encounter keeps the object
    // it was given, so Ranked and Casual search exactly as before).
    private static void ReplyTable(ArenaDeckCatalog arena, ArenaMatchmaker matchmaker)
    {
        var saved = NpcWorldHooks.ArenaPopulation;
        try
        {
            var population = arena.Library.ArenaPopulation();
            Program.Require(population.Count == 200 && population.All(p => p.Cards.Count == 30), "Arena population: 200 lists of 30 cards");
            NpcWorldHooks.ArenaPopulation = null;
            Program.Require(ReferenceEquals(ArenaReplyTable.For(SabberStoneCore.Enums.CardClass.MAGE), CardFrequencies.ForOrEmpty(SabberStoneCore.Enums.CardClass.MAGE)),
                "no Arena population: the class prior");
            NpcWorldHooks.ArenaPopulation = () => population;
            foreach (var heroClass in population.Select(p => p.Class).Distinct())
            {
                var table = ArenaReplyTable.For(heroClass);
                Program.Require(ReferenceEquals(table, ArenaReplyTable.For(heroClass)), "the table is built once");
                Program.Require(table.All(f => f.Weight > 0 && !double.IsNaN(f.Weight)) && table.Select(f => f.CardId).Distinct().Count() == table.Count, "table rows are unique and positive: " + heroClass);
                Program.Require(table.All(f => LocalDecks.IsAllowedInDeck(SabberStoneCore.Model.Cards.FromId(f.CardId), heroClass)), "the table holds only cards the class may play: " + heroClass);
                Program.Require(table.Count >= CardFrequencies.ForOrEmpty(heroClass).Count, "every legal card stays possible: " + heroClass);
                var seen = new HashSet<string>(population.Where(p => p.Class == heroClass).SelectMany(p => p.Cards));
                double drafted = seen.Sum(id => table.First(f => f.CardId == id).Weight), rest = table.Where(f => !seen.Contains(f.CardId)).Sum(f => f.Weight);
                Program.Require(drafted > rest, "weight sits on drafted cards: " + heroClass);
            }
            // A card a draft holds three times is a legal triple in the table (constructed tables cap at 2).
            var triple = population.SelectMany(p => p.Cards.GroupBy(c => c).Where(g => g.Count() >= 3).Select(g => (p.Class, g.Key))).First();
            Program.Require(ArenaReplyTable.For(triple.Item1).First(f => f.CardId == triple.Item2).Copies >= 3, "a triple copy is kept");
            Program.Require(CardFrequencies.Sample(ArenaReplyTable.For(SabberStoneCore.Enums.CardClass.MAGE), 3, 6, 6, 5).Count > 0, "the table samples hands");

            // The Arena encounter alone reads it.
            var chosen = matchmaker.Choose(new ArenaRequest(31, 0, 0, 0, null, null));   // the suite's stub builder gives no profile
            var arenaEncounter = new NpcEncounter(chosen.Npc, chosen.Deck, chosen.Skill, chosen.Personality, NpcCatalog.All[0], chosen.Rating, chosen.MatchSeed, chosen.Reason);
            NpcWorldRuntime.InferredReplyPrior = null;
            NpcWorldRuntime.Begin(arenaEncounter);
            var live = NpcWorldRuntime.Active;
            Program.Require(live != arenaEncounter && live.Profile.Budget.Brain.ReplyPrior == ReplyPrior.Arena && live.Deck == arenaEncounter.Deck && live.Reason == "arena"
                && live.MatchSeed == arenaEncounter.MatchSeed && ReferenceEquals(live.Profile.Fixes, arenaEncounter.Profile.Fixes), "an Arena match reads the Arena table and nothing else changes");
            var other = new NpcEncounter(arenaEncounter.Npc, arenaEncounter.Deck, arenaEncounter.Skill, arenaEncounter.Personality, arenaEncounter.Profile, arenaEncounter.Rating, arenaEncounter.MatchSeed, "hidden-rating");
            NpcWorldRuntime.Begin(other);
            Program.Require(ReferenceEquals(NpcWorldRuntime.Active, other), "a ranked or Casual encounter keeps its own prior");
            NpcWorldRuntime.InferredReplyPrior = () => true;
            NpcWorldRuntime.Begin(arenaEncounter);
            Program.Require(NpcWorldRuntime.Active.Profile.Budget.Brain.ReplyPrior == ReplyPrior.Arena, "an Arena match keeps the Arena table when the inference option is on");
            NpcWorldHooks.ArenaPopulation = () => new[] { new PopulationDeck("arena-bad", SabberStoneCore.Enums.CardClass.MAGE, new[] { "NOT_A_CARD_ID" }) };
            var badTable = ArenaReplyTable.For(SabberStoneCore.Enums.CardClass.MAGE);   // must not throw
            Program.Require(badTable.Count > 0 && badTable.All(f => f.CardId != "NOT_A_CARD_ID"),
                "an unreadable Arena population falls back to the class prior instead of throwing in search");
            NpcWorldHooks.ArenaPopulation = null;
            NpcWorldRuntime.InferredReplyPrior = null;
            NpcWorldRuntime.Begin(arenaEncounter);
            Program.Require(ReferenceEquals(NpcWorldRuntime.Active, arenaEncounter), "no Arena population: the Arena match keeps the encounter itself");
            // The prior never reaches the evaluator of another brain: Class stays the default.
            Program.Require(new BrainOptions().ReplyPrior == ReplyPrior.Class && arenaEncounter.Profile.Budget.Brain?.ReplyPrior != ReplyPrior.Arena, "Class remains the default prior");
        }
        finally { NpcWorldHooks.ArenaPopulation = saved; NpcWorldRuntime.InferredReplyPrior = null; NpcWorldRuntime.End(); }
    }

    private static void Queue(NpcWorld world, ArenaDeckCatalog arena, ArenaMatchmaker matchmaker)
    {
        var request = new ArenaRequest(123456789012345L, 3, 2, 1, new[] { "npc-arena-0007" }, new[] { "npc.g.0001" });
        var a = matchmaker.Choose(request); var b = new ArenaMatchmaker(world, arena, null, SyntheticNpcWorld.StubProfile).Choose(request);
        Program.Require(a.Npc.Id == b.Npc.Id && a.Deck.Id == b.Deck.Id && a.MatchSeed == b.MatchSeed && a.Reason == "arena" && a.Deck.Admission == "arena",
            "same inputs, same opponent");
        Program.Require(a.Deck.Id != "npc-arena-0007" && a.Npc.Id != "npc.g.0001", "a used deck or NPC is not met again");
        // The pick depends on the run and the match index, not on anything else.
        Program.Require(Enumerable.Range(0, 20).Select(i => matchmaker.Choose(new ArenaRequest(1000 + i, 0, 0, 0, null, null)).Deck.Id).Distinct().Count() > 10, "runs differ");

        // Bucket weights follow the record: more wins weigh the high-quality buckets, losses the low ones.
        var even = matchmaker.BucketWeights(0, 0); var hot = matchmaker.BucketWeights(9, 0); var cold = matchmaker.BucketWeights(0, 2);
        Program.Require(even.Select((w, i) => new { w, i }).OrderByDescending(x => x.w).First().i == 2, "0-0 favours the middle bucket");
        Program.Require(hot.Select((w, i) => new { w, i }).OrderByDescending(x => x.w).First().i == 4 && cold.Select((w, i) => new { w, i }).OrderByDescending(x => x.w).First().i == 1,
            "wins favour the top bucket, losses the lower one");
        Program.Require(hot[4] / hot.Sum() > even[4] / even.Sum() && cold[0] / cold.Sum() > even[0] / even.Sum(), "weights move with the record");
        var oneSwap = matchmaker.BucketWeights(0, 1, redraftOnLoss: true);
        var twoSwaps = matchmaker.BucketWeights(0, 2, redraftOnLoss: true);
        Program.Require(oneSwap[4] / oneSwap.Sum() > even[4] / even.Sum() && twoSwaps[4] / twoSwaps.Sum() > oneSwap[4] / oneSwap.Sum(),
            "Underground rivals improve their decks after each redraft");
        double MeanBucket(int wins, int losses)
        {
            double sum = 0; int n = 600;
            for (int i = 0; i < n; i++)
                sum += arena.BucketOf(matchmaker.Choose(new ArenaRequest(5000 + i, wins + losses, wins, losses, null, null)).Deck.Id);
            return sum / n;
        }
        double low = MeanBucket(0, 2), mid = MeanBucket(0, 0), high = MeanBucket(10, 0);
        Program.Require(low < mid && mid < high && high - low > 1, "drawn decks get stronger with the record: " + low.ToString("F2") + " < " + mid.ToString("F2") + " < " + high.ToString("F2"));

        // Opponents get stronger with the wins: the NPC field's centre climbs per win.
        double MeanRating(int wins, int losses, NpcDifficultyLevel level = null)
        {
            double sum = 0; int n = 400;
            for (int i = 0; i < n; i++)
                sum += matchmaker.Choose(new ArenaRequest(7000 + i, wins + losses, wins, losses, null, null, level)).Npc.HomeRating;
            return sum / n;
        }
        double fresh = MeanRating(0, 0), climbing = MeanRating(5, 0), deep = MeanRating(10, 0);
        Program.Require(fresh < climbing && climbing < deep && deep - fresh > 250,
            "NPC rating climbs with the wins: " + fresh.ToString("F0") + " < " + climbing.ToString("F0") + " < " + deep.ToString("F0"));
        // Losses lower the NPC field a little (NpcRatingPerLoss per loss).
        double Mean(int wins, int losses, int n)
        {
            double sum = 0;
            for (int i = 0; i < n; i++) sum += matchmaker.Choose(new ArenaRequest(11000 + i, wins + losses, wins, losses, null, null)).Npc.HomeRating;
            return sum / n;
        }
        double clean = Mean(5, 0, 1500), bruised = Mean(5, 2, 1500);
        Program.Require(bruised < clean - 20, "losses lower the NPC field: " + bruised.ToString("F0") + " < " + clean.ToString("F0"));

        // A deep run (10+ wins) meets the strongest field: mostly Master and Elite pilots, a few Experts, almost nobody below,
        // and about nine drafts in ten from the top bucket.
        foreach (int wins in new[] { 10, 11 })
        {
            int n = 2000, strong = 0, expert = 0, weak = 0, top = 0;
            for (int i = 0; i < n; i++)
            {
                var e = matchmaker.Choose(new ArenaRequest(30000 + i, wins + 1, wins, 1, null, null));
                int tier = e.Skill.Tier;
                if (tier >= 6) strong++; else if (tier == 5) expert++; else weak++;
                if (arena.BucketOf(e.Deck.Id) == ArenaDeckCatalog.BucketCount - 1) top++;
            }
            Program.Require(strong >= n * 0.75 && expert <= n * 0.22 && weak <= n * 0.05,
                wins + "-1 meets mostly Master and Elite: " + strong + " master+, " + expert + " expert, " + weak + " below of " + n);
            Program.Require(top >= n * 0.8, wins + "-1 draws the top drafts: " + top + " of " + n);
        }
        Difficulty(world, arena, matchmaker, MeanBucket, MeanRating);

        // No repeat within a run (the caller passes the run's earlier opponents), whatever the record path.
        for (int run = 0; run < 40; run++)
        {
            var decks = new List<string>(); var npcs = new List<string>(); int wins = 0, losses = 0;
            for (int m = 0; m < 14; m++)
            {
                var e = matchmaker.Choose(new ArenaRequest(9000 + run, m, wins, losses, decks, npcs));
                Program.Require(!decks.Contains(e.Deck.Id) && !npcs.Contains(e.Npc.Id), "no repeat in a run");
                decks.Add(e.Deck.Id); npcs.Add(e.Npc.Id);
                if ((run + m) % 3 == 0) losses = Math.Min(2, losses + 1); else wins = Math.Min(11, wins + 1);
            }
        }
        // No rigging: the choice reads only the run's seed, index, record, rating and earlier opponents. (The request has no deck, hand or
        // collection field to read; the result of the match being chosen never exists yet.)
        var props = typeof(ArenaRequest).GetProperties().Select(p => p.Name).OrderBy(n => n).ToArray();
        Program.Require(string.Join(",", props) == "Difficulty,Losses,MatchIndex,PlayerRating,RedraftOnLoss,RunSeed,UsedDeckIds,UsedNpcIds,Wins", "Arena request carries no player deck state");
        double MeanOpponent(double rating) => Enumerable.Range(0, 100).Average(i =>
            matchmaker.Choose(new ArenaRequest(83000 + i, 0, 0, 0, null, null, playerRating: rating)).Npc.HomeRating);
        Program.Require(MeanOpponent(1600) > MeanOpponent(1000) + 200, "Regular rating shifts the opening field at equal records");
        // NPC skill is today's default scale: the NPC's own tier, no Arena difficulty levels.
        var picked = matchmaker.Choose(request);
        var expectedSkill = picked.Npc.SkillId != null ? world.Catalogs.Skills.Find(picked.Npc.SkillId) : NpcPopulationRules.SkillFor(world.Catalogs.Skills, picked.Npc.HomeRating);
        Program.Require(picked.Skill.Id == expectedSkill.Id, "the Arena NPC plays at its own skill tier");
    }

    // NPC difficulty (#305): Hard is the queue unchanged; Easy and Medium meet a lower field, weaker drafts and a boosted
    // (more mistake-prone) NPC that fades as the run's wins climb; every level still climbs with the wins.
    private static void Difficulty(NpcWorld world, ArenaDeckCatalog arena, ArenaMatchmaker matchmaker,
        Func<int, int, double> meanBucket, Func<int, int, NpcDifficultyLevel, double> meanRating)
    {
        var easy = NpcDifficulties.Easy; var medium = NpcDifficulties.Medium; var hard = NpcDifficulties.Hard;
        for (int i = 0; i < 60; i++)
        {
            var plain = new ArenaRequest(4000 + i, i % 13, i % 12, i % 3, new[] { "npc-arena-0003" }, null);
            var stated = new ArenaRequest(4000 + i, i % 13, i % 12, i % 3, new[] { "npc-arena-0003" }, null, hard);
            var a = matchmaker.Choose(plain); var b = matchmaker.Choose(stated);
            Program.Require(a.Npc.Id == b.Npc.Id && a.Deck.Id == b.Deck.Id && a.Skill.Id == b.Skill.Id && a.MatchSeed == b.MatchSeed
                && a.Difficulty == null && b.Difficulty == null, "Hard is the Arena queue unchanged");
        }

        double Bucket(int wins, int losses, NpcDifficultyLevel level)
        {
            double sum = 0; int n = 600;
            for (int i = 0; i < n; i++)
                sum += arena.BucketOf(matchmaker.Choose(new ArenaRequest(5000 + i, wins + losses, wins, losses, null, null, level)).Deck.Id);
            return sum / n;
        }
        foreach (int wins in new[] { 0, 6 })
        {
            double e = Bucket(wins, 0, easy), m = Bucket(wins, 0, medium), h = meanBucket(wins, 0);
            Program.Require(e < m && m < h, "Easy and Medium draw weaker drafts at " + wins + " wins: " + e.ToString("F2") + " < " + m.ToString("F2") + " < " + h.ToString("F2"));
            double re = meanRating(wins, 0, easy), rm = meanRating(wins, 0, medium), rh = meanRating(wins, 0, null);
            Program.Require(re < rm && rm < rh, "Easy and Medium meet a lower NPC field at " + wins + " wins: " + re.ToString("F0") + " < " + rm.ToString("F0") + " < " + rh.ToString("F0"));
        }
        foreach (var level in new[] { easy, medium })
        {
            Program.Require(Bucket(0, 0, level) < Bucket(10, 0, level) && meanRating(0, 0, level) + 250 < meanRating(10, 0, level),
                level.Name + ": winning runs still meet stronger opponents");
            var shaped = matchmaker.Choose(new ArenaRequest(31, 0, 0, 0, null, null, level));
            var own = shaped.Npc.SkillId != null ? world.Catalogs.Skills.Find(shaped.Npc.SkillId) : NpcPopulationRules.SkillFor(world.Catalogs.Skills, shaped.Npc.HomeRating);
            Program.Require(shaped.Difficulty == level.Id && shaped.Skill.Id == own.Id + "+" + level.Id && shaped.Reason == "arena"
                && shaped.Deck.Admission == "arena", level.Name + " shapes the NPC's play, never its drafted deck");
        }
        // The boost fades with the wins: Easy at 0 wins plays with more room for mistakes than Easy deep in a run.
        int early = easy.RatingPosition(matchmaker.Rules.NpcTargetFor(0)), late = easy.RatingPosition(matchmaker.Rules.NpcTargetFor(11));
        Program.Require(easy.BoostAt(early).MistakeScale > easy.BoostAt(late).MistakeScale, "Easy's boost fades as the run's wins climb");
        Program.Require(medium.BoostAt(medium.RatingPosition(matchmaker.Rules.NpcTargetFor(11))).MistakeScale == 1, "Medium deep in a run plays at the NPC's own tier");
    }

    // Arena opponent hero skins: skinned NPCs get a valid curated skin even when drafting an off-class Arena deck,
    // consistently across runs and Easy/Medium/Hard; base-hero NPCs stay unskinned; NpcWorld ladder skins stay untouched.
    private static void HeroSkins(NpcWorld world, ArenaDeckCatalog arena, NpcCosmeticPool cosmetics)
    {
        var ladderSnapshot = world.All.ToDictionary(n => n.Id, n => n.HeroSkins.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Key + "=" + p.Value).ToArray(), StringComparer.Ordinal);
        var defaultMm = new ArenaMatchmaker(world, arena);
        var explicitMm = new ArenaMatchmaker(world, arena, null, NpcEncounterProfiles.Build);
        var seen = new Dictionary<string, (string Skin, string Power)>(StringComparer.Ordinal);
        int offClassSkinned = 0, onClassSkinned = 0, baseHeroCount = 0;

        foreach (var level in new NpcDifficultyLevel[] { null, NpcDifficulties.Hard, NpcDifficulties.Medium, NpcDifficulties.Easy })
        {
            for (int i = 0; i < 150; i++)
            {
                int wins = (i % 3) * 5;
                var req = new ArenaRequest(60000 + i, wins, wins, 0, null, null, level);
                var e = defaultMm.Choose(req);
                var e2 = explicitMm.Choose(req);
                Program.Require(e.Profile != null && e.Profile.HeroSkin == e2.Profile.HeroSkin && e.Profile.HeroSkinPower == e2.Profile.HeroSkinPower,
                    "default and explicit NpcEncounterProfiles.Build produce identical Arena skins");

                bool isSkinned = e.Npc.HeroSkins.Values.Any(s => !string.IsNullOrEmpty(s));
                if (!isSkinned)
                {
                    baseHeroCount++;
                    Program.Require(e.Profile.HeroSkin == null && e.Profile.HeroSkinPower == null,
                        "base-hero NPC stays unskinned in Arena: " + e.Npc.Id);
                    continue;
                }

                string expectedLadderSkin;
                if (e.Npc.HeroSkins.TryGetValue(e.Deck.Hero, out expectedLadderSkin) && !string.IsNullOrEmpty(expectedLadderSkin))
                {
                    onClassSkinned++;
                    Program.Require(e.Profile.HeroSkin == expectedLadderSkin,
                        "on-class Arena deck keeps the NPC's ladder skin: " + e.Npc.Id + " " + e.Deck.Hero);
                    string expectedLadderPower;
                    e.Npc.HeroSkinPowers.TryGetValue(expectedLadderSkin, out expectedLadderPower);
                    Program.Require(e.Profile.HeroSkinPower == expectedLadderPower,
                        "on-class Arena deck keeps the NPC's ladder skin hero power: " + e.Npc.Id);
                }
                else
                {
                    offClassSkinned++;
                    var curated = cosmetics.HeroSkinsByHero[e.Deck.Hero];
                    Program.Require(!string.IsNullOrEmpty(e.Profile.HeroSkin) && curated.Contains(e.Profile.HeroSkin),
                        "skinned NPC gets a valid curated off-class Arena skin: " + e.Npc.Id + " " + e.Deck.Hero + " -> " + e.Profile.HeroSkin);
                    string expectedPower;
                    cosmetics.HeroSkinPowers.TryGetValue(e.Profile.HeroSkin, out expectedPower);
                    Program.Require(e.Profile.HeroSkinPower == expectedPower,
                        "off-class Arena skin carries its curated hero power override: " + e.Profile.HeroSkin);
                }

                string key = e.Npc.Id + ":" + e.Deck.Hero;
                (string Skin, string Power) prior;
                if (seen.TryGetValue(key, out prior))
                    Program.Require(prior.Skin == e.Profile.HeroSkin && prior.Power == e.Profile.HeroSkinPower,
                        "same (npc, hero) keeps the same Arena skin across runs and difficulties: " + key);
                else
                    seen[key] = (e.Profile.HeroSkin, e.Profile.HeroSkinPower);
            }
        }
        Program.Require(offClassSkinned >= 100 && onClassSkinned > 0 && baseHeroCount > 0,
            "sampled off-class (" + offClassSkinned + "), on-class (" + onClassSkinned + "), and base-hero (" + baseHeroCount + ") Arena encounters");

        // Targeted same-(npc, deck) check across Hard, Medium and Easy, including a heroSkinPower override.
        var warriorDecks = arena.Decks.Where(d => d.Hero == "HERO_01").Take(ArenaDeckCatalog.BucketCount).ToList();
        var warriorCatalog = new ArenaDeckCatalog(
            new NpcDeckLibrary(arena.Library.Schema, arena.Library.LibraryVersion, arena.Library.ActiveMeta, warriorDecks),
            warriorDecks.ToDictionary(d => d.Id, d => arena.Quality[d.Id], StringComparer.Ordinal));
        var skinnedNonWarrior = world.All.First(n => n.HeroSkins.Count > 0 && !n.HeroSkins.ContainsKey("HERO_01"));
        var baseNpc = world.All.First(n => n.HeroSkins.Count == 0);
        var powerCosmetics = new NpcCosmeticPool(
            new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal) { ["HERO_01"] = new[] { "HERO_01c" } },
            new Dictionary<string, string>(StringComparer.Ordinal) { ["HERO_01c"] = "CS2_102_H3" },
            cosmetics.CardBacks);
        var powerWorld = new NpcWorld(world.WorldVersion, world.WorldSeed,
            new NpcWorldCatalogs(world.Catalogs.Decks, world.Catalogs.Skills, world.Catalogs.Personalities, world.Catalogs.Notables, world.Catalogs.Names, powerCosmetics),
            new[] { skinnedNonWarrior });
        var powerMm = new ArenaMatchmaker(powerWorld, warriorCatalog);
        var hardE = powerMm.Choose(new ArenaRequest(999, 0, 0, 0, null, null, NpcDifficulties.Hard));
        var medE = powerMm.Choose(new ArenaRequest(999, 0, 0, 0, null, null, NpcDifficulties.Medium));
        var easyE = powerMm.Choose(new ArenaRequest(999, 0, 0, 0, null, null, NpcDifficulties.Easy));
        Program.Require(hardE.Profile.HeroSkin == "HERO_01c" && hardE.Profile.HeroSkinPower == "CS2_102_H3"
            && medE.Profile.HeroSkin == "HERO_01c" && medE.Profile.HeroSkinPower == "CS2_102_H3"
            && easyE.Profile.HeroSkin == "HERO_01c" && easyE.Profile.HeroSkinPower == "CS2_102_H3"
            && medE.Difficulty == NpcDifficulties.MediumId && easyE.Difficulty == NpcDifficulties.EasyId,
            "same skinned NPC keeps off-class Arena skin and hero power across Hard, Medium and Easy");

        var baseWorld = new NpcWorld(world.WorldVersion, world.WorldSeed, powerWorld.Catalogs, new[] { baseNpc });
        var baseMm = new ArenaMatchmaker(baseWorld, warriorCatalog);
        foreach (var level in new[] { NpcDifficulties.Hard, NpcDifficulties.Medium, NpcDifficulties.Easy })
        {
            var be = baseMm.Choose(new ArenaRequest(999, 0, 0, 0, null, null, level));
            Program.Require(be.Profile.HeroSkin == null && be.Profile.HeroSkinPower == null,
                "base-hero NPC stays unskinned on " + level.Id);
        }

        // NpcWorld ladder HeroSkins remain completely unchanged.
        foreach (var npc in world.All)
        {
            var after = npc.HeroSkins.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Key + "=" + p.Value).ToArray();
            Program.Require(ladderSnapshot[npc.Id].SequenceEqual(after), "NpcWorld ladder HeroSkins unchanged for " + npc.Id);
        }
    }
}
