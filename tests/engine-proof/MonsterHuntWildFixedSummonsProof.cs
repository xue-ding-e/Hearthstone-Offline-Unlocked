using SabberStoneCore.Model.Entities;

internal static partial class MonsterHuntHeroesProof
{
    [GroupProof("monster-hunt-wild-fixed-summons")]
    internal static void VerifyWildFixedSummons()
    {
        var deathrattles = new[] {
            ("EX1_110", "EX1_110t", 1, 4, 5), ("EX1_556", "skele21", 1, 2, 1),
            ("GIL_616", "GIL_616t", 2, 2, 2), ("GIL_616t", "GIL_616t2", 2, 1, 1),
            ("LOOT_153", "LOOT_153t1", 7, 1, 1), ("LOOT_368", "CS2_065", 3, 1, 3),
            ("OG_216", "OG_216a", 2, 1, 1), ("OG_241", "OG_241a", 1, 1, 1),
            ("OG_249", "OG_249a", 1, 2, 2), ("OG_272", "OG_272t", 1, 5, 5),
            ("UNG_076", "UNG_076t1", 2, 1, 1), ("UNG_083", "UNG_083t1", 1, 5, 5)
        };
        foreach (var (sourceId, tokenId, count, attack, health) in deathrattles)
        {
            foreach (var (occupied, silenced) in new[] { (0, false), (6, false), (0, true) })
            {
                var game = HeroFight("GILA_600h", startingBoard: Enumerable.Repeat("CS2_231", occupied).Append(sourceId).ToArray());
                var owner = game.Player1;
                var source = owner.BoardZone.Single(m => m.Card.Id == sourceId);
                if (silenced) source.Silence();
                source.Destroy();
                game.DeathProcessingAndAuraUpdate();
                var summoned = owner.BoardZone.Where(m => m.Card.Id == tokenId).ToArray();
                int expected = silenced ? 0 : Math.Min(count, 7 - occupied);
                Check(summoned.Length == expected && summoned.All(m => m.AttackDamage == attack && m.Health == health &&
                    (tokenId != "CS2_065" || m.HasTaunt)) && owner.BoardZone.Count == occupied + expected && owner.Opponent.BoardZone.IsEmpty,
                    $"{sourceId} creates {expected} exact friendly bodies (occupied={occupied}, silenced={silenced})");
            }
            Console.WriteLine($"PASS M7 mechanic {sourceId} {tokenId}: friendly Deathrattle summon, printed token stats, one-slot limit and Silence");
        }

        foreach (int occupied in new[] { 0, 7 })
        {
            var game = HeroFight("GILA_600h", startingBoard: new[] { "EX1_577" },
                p2Board: Enumerable.Repeat("CS2_231", occupied).ToArray());
            var owner = game.Player1;
            owner.BoardZone.Single().Destroy();
            game.DeathProcessingAndAuraUpdate();
            Check(owner.BoardZone.IsEmpty && (occupied == 7 ? owner.Opponent.BoardZone.All(c => c.Card.Id == "CS2_231") :
                owner.Opponent.BoardZone.Single() is Minion gift && gift.Card.Id == "EX1_finkle" && gift.AttackDamage == 3 && gift.Health == 3),
                "the Beast summons the 3/3 only onto an opposing board with space");
        }
        Console.WriteLine("PASS M7 mechanic EX1_577 EX1_finkle: hostile Deathrattle summon, fixed 3/3 and full-board exclusion");

        var scene = HeroFight("GILA_600h", p1Hand: new[] { "ICC_025" });
        var warrior = scene.Player1;
        var enforcer = (Minion)warrior.HandZone.Single(c => c.Card.Id == "ICC_025");
        PlayCard(scene, warrior, enforcer);
        Check(warrior.BoardZone.Any(m => m.Card.Id == "ICC_025t" && m.AttackDamage == 5 && m.Health == 5) &&
            warrior.Opponent.BoardZone.IsEmpty, "the first Skeletal Enforcer belongs to the caster");
        enforcer.Destroy();
        scene.DeathProcessingAndAuraUpdate();
        var opponent = warrior.Opponent.BoardZone.Single();
        Check(opponent.Card.Id == "ICC_025t" && opponent.AttackDamage == 5 && opponent.Health == 5 && warrior.BoardZone.Count == 1,
            "the Deathrattle summons the second Skeletal Enforcer on the opposing side");
        Console.WriteLine("PASS M7 mechanic ICC_025 ICC_025t: opposing and friendly 5/5s resolve at different trigger phases");
    }
}
