using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Xml.Serialization;
using PegasusGame;
using SabberStoneCore.Enums;

internal static class CosmeticsMatchTests
{
    private static void Check(bool ok, string label) { if (!ok) throw new Exception(label); }

    internal static void Run()
    {
        using var fixture = new CosmeticsFixture();
        string path = Path.Combine(Path.GetTempPath(), "cosmetics-match-" + Guid.NewGuid() + ".xml");
        try {
            using (var p = new LocalProfile(path)) p.SelectCardBack(0);
            var serializer = new XmlSerializer(typeof(LocalProfileData));
            LocalProfileData data;
            using (var file = File.OpenRead(path)) data = (LocalProfileData)serializer.Deserialize(file);
            data.GoldBalance = 10000;
            using (var file = File.Create(path)) serializer.Serialize(file, data);
            using var profile = new LocalProfile(path);
            var product = LocalShop.Default.Products.Single(p => p.HeroSkin == "HERO_08a");
            profile.Purchase(product.Id, 1, 1000, "match-skin");
            profile.SetFavoriteHeroSkin("HERO_08", "HERO_08a");
            NativeMatch.CosmeticsProfile = () => profile;
            profile.Purchase("cardback-122", 1, 500, "match-back");
            profile.SelectCardBack(122);
            var packets = new List<(int, IProtoBuf)>();
            var match = new NativeMatch((id, message) => packets.Add((id, message)), "mage", "warrior", 1337);
            match.Start();
            var histories = packets.Where(p => p.Item2 is PowerHistory).Select(p => (PowerHistory)p.Item2);
            var create = histories.SelectMany(h => h.List).Select(h => h.CreateGame).First(c => c != null);
            Check(create.Players.Single(p => p.Id == 1).CardBack == 122, "Match uses selected player card back");
            Check(create.Players.Single(p => p.Id == 2).CardBack != 122, "Opponent card back unchanged");
            var hero = histories.SelectMany(h => h.List).Select(h => h.FullEntity).Where(e => e != null)
                .First(e => e.Entity == match.Game.Player1.Hero.Id);
            Check(hero.Name == "HERO_08a", "Player skin reaches native hero entity");
            Check(match.Game.Player1.Hero.Card.Id == "HERO_08" && match.Game.Player1.HeroPowers.Single().Card.Id == "CS2_034", "Skin preserves engine class and power rules");
            Check(match.Game.Player2.Hero.Card.Id == "HERO_01", "Opponent hero unchanged");
            foreach (bool anduinFirst in new[] { true, false })
            {
                var coop = new NativeMatch((id, message) => packets.Add((id, message)), "mage", "warrior", 1337) {
                    Encounter = new EncounterSpec {
                        Coop = true, HotSeat = true, FirstPlayer = 1,
                        PlayerHero = anduinFirst ? "HERO_09" : "HERO_02", PlayerHeroSkin = anduinFirst ? null : "HERO_02a",
                        NpcHero = anduinFirst ? "HERO_02" : "HERO_09", NpcHeroSkin = anduinFirst ? "HERO_02a" : null
                    }
                };
                packets.Clear();
                coop.Start();
                var heroes = packets.Select(p => p.Item2).OfType<PowerHistory>().SelectMany(h => h.List)
                    .Select(row => row.FullEntity).Where(e => e != null).ToList();
                Check(heroes.First(e => e.Entity == coop.Game.Player1.Hero.Id).Name == (anduinFirst ? "HERO_09" : "HERO_02a")
                    && heroes.First(e => e.Entity == coop.Game.Player2.Hero.Id).Name == (anduinFirst ? "HERO_02a" : "HERO_09"),
                    "co-op portraits follow the definition in either seat order");
            }
            Console.WriteLine("PASS native player cosmetics and unchanged gameplay/opponent");
        } finally {
            NativeMatch.CosmeticsProfile = null;
            foreach (string file in Directory.GetFiles(Path.GetDirectoryName(path), Path.GetFileName(path) + "*")) File.Delete(file);
        }
    }

    internal static void RunArena()
    {
        using var fixture = new CosmeticsFixture();
        string directory = Directory.CreateTempSubdirectory("arena-cosmetics-").FullName;
        var previousProfile = NativeMatch.CosmeticsProfile;
        var previousDeck = LocalDecks.ArenaDeck;
        try
        {
            using (var defaults = new LocalProfile(Path.Combine(directory, "defaults.xml")))
            {
                var run = DraftArenaDeck(defaults);
                CheckArenaOpening(defaults, run, run.Hero, 0, "unowned golden hero");
            }

            const int firstBack = 122, secondBack = 2;
            string path = Path.Combine(directory, "favorites.xml");
            ArenaRun originalRun;
            string firstSkin, secondSkin;
            using (var profile = new LocalProfile(path))
            {
                originalRun = DraftArenaDeck(profile);
                var skins = LocalShop.Default.Products.Where(p => p.Class == originalRun.Hero && p.HeroSkin != null
                    && p.HeroSkin != originalRun.Hero && HeroSkinData.All.TryGetValue(p.HeroSkin, out var skin) && skin.Power.Length > 0).Take(2).ToArray();
                Check(skins.Length == 2, "Arena cosmetics fixture needs two skins for " + originalRun.Hero);
                firstSkin = skins[0].HeroSkin;
                secondSkin = skins[1].HeroSkin;
                foreach (string product in new[] { skins[0].Id, skins[1].Id, "cardback-122", "cardback-2" })
                    profile.Purchase(product, 1, profile.PurchasePrice(product), "arena-cosmetics-" + product);
                profile.CommitChange(next => {
                    next.PremiumCollection.Add(new LocalCardCount { Id = originalRun.Hero, Premium = 1, Count = 1, Acquired = 1 });
                    return true;
                });
                profile.SetFavoriteHeroSkin(originalRun.Hero, originalRun.Hero);
                profile.SelectCardBack(firstBack);
                CheckArenaOpening(profile, originalRun, originalRun.Hero, firstBack, "owned golden vanilla hero", expectedPremium: 1);
                CheckArenaOpening(profile, originalRun, originalRun.Hero, firstBack, "plain cards", plainCards: true);
                profile.SetFavoriteHeroSkin(originalRun.Hero, firstSkin);
                CheckArenaOpening(profile, originalRun, firstSkin, firstBack, "alternate skin with owned golden vanilla hero", result: "Won");
            }

            using var reopened = new LocalProfile(path);
            var resumed = reopened.ArenaRun;
            Check(resumed.RunId == originalRun.RunId && resumed.Phase == ArenaPhase.Ready && resumed.Wins == 1
                && resumed.Hero == originalRun.Hero && resumed.Deck.SequenceEqual(originalRun.Deck), "Arena match resumes the same draft from XML");
            CheckArenaOpening(reopened, resumed, firstSkin, firstBack, "resumed run");

            reopened.SetFavoriteHeroSkin(resumed.Hero, secondSkin);
            reopened.SetCardBackFavorite(secondBack, true);
            reopened.SetCardBackFavorite(firstBack, false);
            CheckArenaOpening(reopened, reopened.ArenaRun, secondSkin, secondBack, "favorites changed mid-run");
            Console.WriteLine("PASS native Arena cosmetics: hero and hero-power premium, Plain Cards, new and XML-resumed runs, mid-run favorites");
        }
        finally
        {
            NativeMatch.CosmeticsProfile = previousProfile;
            LocalDecks.ArenaDeck = previousDeck;
            Directory.Delete(directory, recursive: true);
        }
    }

    private static ArenaRun DraftArenaDeck(LocalProfile profile)
    {
        profile.CommitChange(next => { next.GoldBalance = 10000; return true; });
        var service = new ArenaService(profile, () => true);
        var view = service.Begin("arena-cosmetics");
        Check(view.Error == null, "Arena cosmetics entry: " + view.Error);
        view = service.Choose(0, 0);
        Check(view.Error == null, "Arena cosmetics hero pick: " + view.Error);
        for (int slot = 1; slot <= view.MaxSlot; slot++)
        {
            view = service.Choose(slot, 0);
            Check(view.Error == null, "Arena cosmetics card pick: " + view.Error);
        }
        Check(view.Phase == ArenaPhase.Ready, "Arena cosmetics deck is ready");
        return profile.ArenaRun;
    }

    private static void CheckArenaOpening(LocalProfile profile, ArenaRun run, string expectedHero, int expectedBack, string scenario,
        string result = "Tied", int expectedPremium = 0, bool plainCards = false)
    {
        // Stage by Arena key, as StartArenaMatch and PrepareLocalMatch do on every launch.
        const string opponent = "warrior";
        const int seed = 1337;
        string deckKey = ArenaRules.DeckKey(run.RunId);
        LocalDecks.ArenaDeck = LocalDecks.ArenaDeckFor(deckKey, run.Hero, run.Deck);
        NativeMatch.CosmeticsProfile = () => profile;
        var packets = new List<PowerHistory>();
        var match = new NativeMatch((_, packet) => { if (packet is PowerHistory history) packets.Add(history); }, deckKey, opponent, seed)
            { PlainCards = plainCards };
        var record = profile.BeginLaunch(deckKey, opponent, seed, "npc.g.0001", opponent, 1300, null, ArenaRules.Mode, pending => {
            match.MatchId = pending.Id;
            match.StartingPlayer = pending.FirstPlayer;
            match.Start();
            profile.MarkStarted(pending.Id);
        });
        try
        {
            var history = packets.SelectMany(packet => packet.List).ToArray();
            var create = history.Single(entry => entry.HasCreateGame).CreateGame;
            var player = match.Game.Player1;
            var hero = history.First(entry => entry.HasFullEntity && entry.FullEntity.Entity == player.Hero.Id).FullEntity;
            var power = player.HeroPowers.Single();
            var wirePower = history.First(entry => entry.HasFullEntity && entry.FullEntity.Entity == power.Id).FullEntity;
            string expectedPower = HeroSkinData.All[expectedHero].Power;
            Check(hero.Name == expectedHero && wirePower.Name == expectedPower,
                $"{scenario}: expected Arena portrait/power {expectedHero}/{expectedPower}, got {hero.Name}/{wirePower.Name}");
            int Premium(PowerHistoryEntity entity) => entity.Tags.SingleOrDefault(tag => tag.Name == (int)GameTag.PREMIUM)?.Value ?? 0;
            Check(Premium(hero) == expectedPremium && Premium(wirePower) == expectedPremium,
                $"{scenario}: expected hero and hero power PREMIUM = {expectedPremium}, got {Premium(hero)} and {Premium(wirePower)}");
            Check(create.Players.Single(seat => seat.Id == player.PlayerId).CardBack == expectedBack, scenario + ": Arena opening uses the expected card back");
            Check(player.Hero.Card.Id == run.Hero && record.DeckHero == run.Hero && record.ArenaRunId == run.RunId,
                scenario + ": the engine and match record preserve the drafted class");
        }
        finally { match.StopNpc(); }
        profile.Settle(record.Id, result, 0, false);
        Check(profile.AcknowledgeRewardPresentation(record.Id), scenario + ": acknowledge Arena match result");
    }
}
