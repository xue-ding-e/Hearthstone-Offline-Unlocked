using System;
using System.Collections.Generic;
using System.Linq;

// Wild Ranked/Casual skins: InstallWild keeps each NPC's Standard hero skins, gives skinned NPCs (all Legend NPCs
// included) a deterministic curated skin for their Wild-only classes, and leaves unskinned NPCs unskinned; Classic
// stays base-hero. Standard World.All cosmetics are untouched.
internal static class WildSuite
{
    internal static void Run()
    {
        var personalities = PersonalityCatalog.Parse(Program.Data("personalities-v1.json"));
        var notables = NpcNotables.Parse(Program.Data("notables-v1.json"));
        var names = NpcNameTables.Parse(Program.Data("names-v1.json"));
        var cosmetics = NpcCosmeticPool.Parse(Program.Data("cosmetics-v1.json"));
        var skills = SkillCatalog.Parse(Program.Data("skills-v1.json"));
        var library = NpcDeckLibrary.Parse(Program.Data("decks-v1.json"));
        var world = NpcWorld.Generate(new NpcWorldCatalogs(library, skills, personalities, notables, names, cosmetics));
        try
        {
            NpcWorldRuntime.Install(world, new LadderMatchmaker(world));
            NpcWorldRuntime.InstallWild(NpcDeckLibrary.Parse(Program.Data("wild-decks-v1.json")));

            var standard = world.All.ToDictionary(n => n.Id, n => n);
            var wild = NpcWorldRuntime.WildRanked.World.All.ToDictionary(n => n.Id, n => n);
            Program.Require(standard.Count == wild.Count, "wild keeps the same identities");
            Program.Require(NpcWorldRuntime.World.All.Select((n, i) => ReferenceEquals(n, world.All[i])).All(b => b),
                "Standard World.All is the installed world");

            int skinned = 0, wildOnlySkinned = 0, unskinned = 0;
            foreach (var pair in standard)
            {
                var s = pair.Value; var w = wild[pair.Key];

                // 1. Overlapping classes keep exactly the Standard skin (including an explicit "" base choice).
                foreach (var skin in s.HeroSkins)
                    Program.Require(w.HeroSkins.TryGetValue(skin.Key, out var value) && value == skin.Value,
                        "Wild preserves Standard skin on " + pair.Key + "/" + skin.Key);
                foreach (var power in s.HeroSkinPowers)
                    Program.Require(w.HeroSkinPowers.TryGetValue(power.Key, out var value) && value == power.Value,
                        "Wild preserves Standard skin power on " + pair.Key + "/" + power.Key);

                // 3. Unskinned NPCs stay unskinned in Wild.
                bool standardSkinned = s.HeroSkins.Values.Any(v => !string.IsNullOrEmpty(v));
                bool wildSkinned = w.HeroSkins.Values.Any(v => !string.IsNullOrEmpty(v));
                if (standardSkinned) skinned++; else { unskinned++; Program.Require(!wildSkinned, "unskinned NPC stays unskinned in Wild: " + pair.Key); }

                // 2. Skinned NPCs get valid curated skins for Wild-only classes (deck base heroes), with matching powers.
                var wildHeroes = NpcWorldRuntime.WildRanked.World.Catalogs.Decks.Admitted
                    .Where(d => w.FavoriteClasses.Contains(d.Class)).Select(d => d.Hero).Distinct().ToList();
                Program.Require(wildHeroes.Count >= 2, "wild identity has deck heroes: " + pair.Key);
                if (standardSkinned)
                    foreach (string hero in wildHeroes)
                    {
                        if (s.HeroSkins.TryGetValue(hero, out var standardSkin))
                        {
                            Program.Require(w.HeroSkins.TryGetValue(hero, out var kept) && kept == standardSkin,
                                "overlap hero " + hero + " keeps Standard skin for " + pair.Key);
                            continue;
                        }
                        Program.Require(w.HeroSkins.TryGetValue(hero, out var skin) && !string.IsNullOrEmpty(skin),
                            "wild-only hero " + hero + " skinned for " + pair.Key);
                        wildOnlySkinned++;
                        Program.Require(cosmetics.HeroSkinsByHero.TryGetValue(hero, out var options) && options.Contains(skin),
                            "wild-only skin is curated for " + pair.Key + "/" + hero);
                        if (w.HeroSkinPowers.TryGetValue(skin, out var power))
                            Program.Require(cosmetics.HeroSkinPowers.TryGetValue(skin, out var expected) && expected == power,
                                "wild-only skin power matches the pool: " + pair.Key + "/" + skin);
                    }
                foreach (var skin in w.HeroSkins)
                    if (!string.IsNullOrEmpty(skin.Value))
                        Program.Require(cosmetics.HeroSkinsByHero.TryGetValue(skin.Key, out var options) && options.Contains(skin.Value),
                            "every wild skin is curated: " + pair.Key + "/" + skin.Key);
            }
            Program.Require(skinned > 0 && unskinned > 0 && wildOnlySkinned > 0, "population exercises all three skin groups");
            var legendIds = standard.Values.Where(n => NpcWorld.BandForRating(n.HomeRating) >= LadderBand.Legend).ToList();
            Program.Require(legendIds.Count > 0, "world has Legend NPCs");
            Program.Require(legendIds.All(n => wild[n.Id].HeroSkins.Values.Any(v => !string.IsNullOrEmpty(v))),
                "every Legend NPC is skinned in Wild");

            // Determinism: a second InstallWild produces identical skin maps.
            NpcWorldRuntime.InstallWild(NpcDeckLibrary.Parse(Program.Data("wild-decks-v1.json")));
            var again = NpcWorldRuntime.WildRanked.World.All.ToDictionary(n => n.Id, n => n);
            foreach (var pair in wild)
                Program.Require(SameMap(pair.Value.HeroSkins, again[pair.Key].HeroSkins)
                    && SameMap(pair.Value.HeroSkinPowers, again[pair.Key].HeroSkinPowers),
                    "reinstall is deterministic: " + pair.Key);

            // 5. Standard World.All HeroSkins are unchanged by both installs.
            foreach (var npc in NpcWorldRuntime.World.All)
            {
                var s = standard[npc.Id];
                Program.Require(SameMap(npc.HeroSkins, s.HeroSkins) && SameMap(npc.HeroSkinPowers, s.HeroSkinPowers),
                    "Standard cosmetics untouched: " + npc.Id);
            }
            Console.WriteLine("wild skins suite passed (" + skinned + " skinned, " + unskinned + " unskinned, "
                + wildOnlySkinned + " wild-only skins)");
        }
        finally { NpcWorldRuntime.Uninstall(); }
    }

    private static bool SameMap(IReadOnlyDictionary<string, string> a, IReadOnlyDictionary<string, string> b) =>
        a.Count == b.Count && a.All(p => b.TryGetValue(p.Key, out var value) && value == p.Value);
}
