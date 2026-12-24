using SabberStoneCore.Enums;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class MonsterHuntHeroesProof
{
    [GroupProof("monster-hunt-wild-recruitment")]
    internal static void VerifyWildRecruitment()
    {
        var failures = new List<string>();
        foreach (Action proof in new Action[] { CoffinCrasher, GiantAnaconda, MeatWagon, Yshaarj, SicEm, KoboldIllusionist, DeckCopiesUseEntryStats })
        {
            try { proof(); }
            catch (Exception error) { failures.Add(proof.Method.Name + ": " + error.Message); }
        }
        Check(failures.Count == 0, string.Join("\n", failures));
    }

    private static void CoffinCrasher()
    {
        var game = HeroFight("GILA_500h3", p1Hand: new[] { "GIL_805", "ICC_025", "CS2_182" },
            startingBoard: Enumerable.Repeat("CS2_171", 6).ToArray());
        var owner = game.Player1;
        var crasher = (Minion)owner.HandZone.Single(c => c.Card.Id == "GIL_805");
        var rascal = owner.HandZone.Single(c => c.Card.Id == "ICC_025");
        PlayCard(game, owner, crasher);
        Check(owner.BoardZone.IsFull && rascal.Zone == owner.HandZone, "Coffin Crasher summons only on death");
        crasher.Destroy();
        game.DeathProcessingAndAuraUpdate();
        Check(rascal.Zone == owner.BoardZone && owner.BoardZone.IsFull && owner.BoardZone.All(c => c.Card.Id != "ICC_025t"),
            "the exact Deathrattle minion takes the vacated slot without its Battlecry");
        Console.WriteLine("PASS M7 mechanic GIL_805: the Deathrattle-only hand filter moves the original into the last slot");
    }

    private static void GiantAnaconda()
    {
        var game = HeroFight("GILA_400h", p1Hand: new[] { "UNG_086", "EX1_016", "CS2_112" });
        var owner = game.Player1;
        var anaconda = (Minion)owner.HandZone.Single(c => c.Card.Id == "UNG_086");
        var eligible = owner.HandZone.Single(c => c.Card.Id == "EX1_016");
        var weapon = owner.HandZone.Single(c => c.Card.Id == "CS2_112");
        PlayCard(game, owner, anaconda);
        anaconda.Destroy();
        game.DeathProcessingAndAuraUpdate();
        Check(owner.BoardZone.Single().Id == eligible.Id && owner.BoardZone.Single().AttackDamage == 5 && weapon.Zone == owner.HandZone &&
            owner.HandZone.Any(c => c.Card.Id == "CS2_182"), "Anaconda includes exactly five Attack and excludes weaker minions and weapons");
        Console.WriteLine("PASS M7 mechanic UNG_086: inclusive five-Attack threshold, same minion actor, weapon and lower-Attack controls");
    }

    private static void MeatWagon()
    {
        var game = HeroFight("GILA_500h3", p1Hand: new[] { "ICC_812" }, p1Deck: Enumerable.Repeat("CS2_106", 12).ToArray());
        var owner = game.Player1;
        var wagon = (Minion)owner.HandZone.Single(c => c.Card.Id == "ICC_812");
        var deck = StageDraws(owner, "ICC_025", "CS2_182", "CS2_200", "CS2_029");
        PlayCard(game, owner, wagon);
        wagon[GameTag.ATK] = 4;
        wagon.Destroy();
        game.DeathProcessingAndAuraUpdate();
        Check(owner.BoardZone.Single().Id == deck[0].Id && deck.Skip(1).All(c => c.Zone == owner.DeckZone),
            "Meat Wagon uses its changed Attack at death, excludes equal Attack and recruits the qualifying minion without its Battlecry");
        Console.WriteLine("PASS M7 mechanic ICC_812: current Attack on death, strict comparison, exact entity and no Battlecry");
    }

    private static void Yshaarj()
    {
        var game = HeroFight("GILA_500h3", p1Hand: new[] { "OG_042" }, p1Deck: Enumerable.Repeat("CS2_106", 12).ToArray());
        var owner = game.Player1;
        var source = owner.HandZone.Single(c => c.Card.Id == "OG_042");
        var eligible = StageDraws(owner, "CS2_106", "ICC_025")[1];
        PlayCard(game, owner, source);
        while (!owner.BoardZone.IsFull) PutOnBoard(owner, "CS2_171");
        Check(game.Process(EndTurnTask.Any(owner)) && eligible.Zone == owner.DeckZone,
            "Y'Shaarj leaves the eligible minion in the deck when all board slots are occupied");
        owner.BoardZone.First(m => m.Card.Id == "CS2_171").Destroy();
        game.DeathProcessingAndAuraUpdate();
        Check(game.Process(EndTurnTask.Any(owner.Opponent)) && eligible.Zone == owner.DeckZone && !owner.BoardZone.IsFull,
            "opposing end turn does not recruit even with a free slot");
        Check(game.Process(EndTurnTask.Any(owner)) && eligible.Zone == owner.BoardZone && owner.BoardZone.IsFull &&
            owner.BoardZone.All(c => c.Card.Id != "ICC_025t"), "friendly end turn recruits the exact candidate without its Battlecry");
        Console.WriteLine("PASS M7 mechanic OG_042: own end-turn filtered recruit, opposing end and full-board controls");
    }

    private static void SicEm()
    {
        foreach (int freeSlots in new[] { 1, 7 })
        {
            var game = HeroFight("GILA_400h", p1Hand: new[] { "GILA_401" },
                startingBoard: Enumerable.Repeat("CS2_171", 7 - freeSlots).ToArray(), p1Deck: Enumerable.Repeat("CS2_106", 12).ToArray());
            var owner = game.Player1;
            var candidates = StageDraws(owner, "ICC_025", "CS2_200", "EX1_016", "CS2_182", "CS2_029");
            candidates[0][GameTag.ATK] = 9;
            int summoned = Math.Min(3, freeSlots);
            PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "GILA_401"));
            Check(owner.BoardZone.TakeLast(summoned).Select(c => c.Id).SequenceEqual(candidates.Take(summoned).Select(c => c.Id)) &&
                candidates.Skip(summoned).All(c => c.Zone == owner.DeckZone) && owner.BoardZone.Count == 7 - freeSlots + summoned,
                "Sic 'Em recruits by current Attack with no Battlecries and leaves blocked candidates in deck");
        }
        Console.WriteLine("PASS M7 mechanic GILA_401: ranked exact-actor recruit, normal and last-slot capacity, no Battlecries");
    }

    private static void KoboldIllusionist()
    {
        var game = HeroFight("GILA_500h3", p1Hand: new[] { "LOOT_412", "CS2_200", "UNG_116" },
            p1Deck: Enumerable.Repeat("CS2_106", 12).ToArray());
        var owner = game.Player1;
        var quest = owner.HandZone.Single(c => c.Card.Id == "UNG_116");
        var illusionist = (Minion)owner.HandZone.Single(c => c.Card.Id == "LOOT_412");
        var original = owner.HandZone.Single(c => c.Card.Id == "CS2_200");
        PlayCard(game, owner, quest);
        PlayCard(game, owner, illusionist);
        illusionist.Destroy();
        game.DeathProcessingAndAuraUpdate();
        var summoned = owner.BoardZone.Single();
        Check(summoned.Id == original.Id && summoned.AttackDamage == 1 && summoned.Health == 1 &&
            original.Zone == owner.BoardZone && summoned.AppliedEnchantments?.Any(e => e.Card.Id == "LOOT_412e") == true,
            "the Deathrattle summons the original actor out of hand and sets its stats to 1/1");
        Check(quest[GameTag.QUEST_PROGRESS] == 0, "Jungle Giants sees the summoned original at one Attack");
        Console.WriteLine("PASS M7 mechanic LOOT_412 LOOT_412e: the original hand actor moves into play as a 1/1 before summon listeners");
    }

    private static void DeckCopiesUseEntryStats()
    {
        foreach (var (source, originalId, enchantment, stats, progress) in new[] {
            ("KAR_114", "CS2_200", "KAR_114e", 1, 0), ("ICC_235", "ICC_025", "ICC_235e", 5, 1)
        })
        {
            var game = HeroFight("GILA_500h3", p1Hand: new[] { source, "UNG_116" },
                p1Deck: Enumerable.Repeat("CS2_106", 12).ToArray());
            var owner = game.Player1;
            var original = StageDraws(owner, originalId).Single();
            var quest = owner.HandZone.Single(c => c.Card.Id == "UNG_116");
            PlayCard(game, owner, quest);
            PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == source));
            var copy = owner.BoardZone.Single(c => c.Card.Id == originalId);
            Check(original.Zone == owner.DeckZone && copy.Id != original.Id && copy.AttackDamage == stats && copy.Health == stats &&
                copy.AppliedEnchantments?.Any(e => e.Card.Id == enchantment) == true && owner.BoardZone.All(c => c.Card.Id != "ICC_025t"),
                "the deck copy enters at the stated size without moving the original or triggering a Battlecry");
            Check(quest[GameTag.QUEST_PROGRESS] == progress, "Jungle Giants counts the copy's entry Attack");
            Console.WriteLine($"PASS M7 mechanic {source} {enchantment}: deck actor remains; a distinct {stats}/{stats} enters and summon listeners see its final stats");
        }
    }
}
