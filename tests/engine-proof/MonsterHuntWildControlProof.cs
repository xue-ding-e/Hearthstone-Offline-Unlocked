using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class MonsterHuntHeroesProof
{
    [GroupProof("monster-hunt-wild-control")]
    internal static void VerifyWildControl()
    {
        VerifyControlTransfer();
        VerifyWildSilence();
        VerifyCostTransforms();
        VerifyWildFreeze();
        VerifyFrozenChampions();
    }

    private static void VerifyControlTransfer()
    {
        foreach (string id in new[] { "CS1_113", "EX1_091" })
        {
            var game = HeroFight("GILA_600h", p1Hand: new[] { id, "CS2_004", "CS2_008" }, startingBoard: new[] { "CS2_120" },
                p2Board: new[] { "CS2_182", "EX1_556", "GILA_601" });
            var friend = game.Player1;
            var enemy = game.Player2;
            var victim = enemy.BoardZone[1];
            PlayCard(game, friend, friend.HandZone.Single(c => c.Card.Id == "CS2_004"), victim);
            PlayCard(game, friend, friend.HandZone.Single(c => c.Card.Id == "CS2_008"), victim);
            int health = victim.Health;
            int[] targets = ControlSpellTargets(friend, id);
            Check(targets.ToHashSet().SetEquals(id == "CS1_113" ? new[] { enemy.BoardZone[0].Id, victim.Id } : new[] { victim.Id }),
                id + " admits only enemies, excludes the Cannon and respects the Cabal threshold");
            PlayCard(game, friend, friend.HandZone.Single(c => c.Card.Id == id), victim);
            Check(victim.Controller == friend && victim.Zone == friend.BoardZone && friend.BoardZone.Contains(victim) &&
                !enemy.BoardZone.Contains(victim) && victim.HasDeathrattle && victim.Health == health && victim.Damage == 1 &&
                victim.AppliedEnchantments.Any(e => e.Card.Id == "CS2_004e"), id + " moves the exact wounded and buffed actor");
            Console.WriteLine($"PASS M7 mechanic {id}: enemy filter, control and exact wounded Deathrattle actor with its enchantment");
        }

        var full = HeroFight("GILA_600h", p1Hand: new[] { "CS1_113" }, startingBoard: Enumerable.Repeat("GILA_601", 7).ToArray(),
            p2Board: new[] { "EX1_556" });
        Check(ControlSpellTargets(full.Player1, "CS1_113").Length == 0, "Mind Control requires one empty board slot");

        var noTarget = HeroFight("GILA_600h", p1Hand: new[] { "EX1_091" }, p2Board: new[] { "CS2_182", "GILA_601" });
        PlayCard(noTarget, noTarget.Player1, noTarget.Player1.HandZone.Single(c => c.Card.Id == "EX1_091"));
        Check(noTarget.Player1.BoardZone.Single().Card.Id == "EX1_091" && noTarget.Player2.BoardZone.Count == 2,
            "Cabal can be played without a target and leaves both ineligible actors in place");
    }

    private static int[] ControlSpellTargets(Controller controller, string id)
    {
        GiveMana(controller);
        int source = controller.HandZone.Single(c => c.Card.Id == id).Id;
        return controller.Options().Where(t => t.PlayerTaskType == PlayerTaskType.PLAY_CARD &&
            t.Source?.Id == source && t.Target != null).Select(t => t.Target.Id).Distinct().ToArray();
    }

    private static void VerifyWildSilence()
    {
        var game = HeroFight("GILA_600h", p1Hand: new[] { "KAR_013", "EX1_626", "EX1_332", "CS2_004", "CS2_004" },
            startingBoard: new[] { "EX1_556", "EX1_008", "GILA_601" }, p2Board: new[] { "EX1_556", "EX1_008", "GILA_601" });
        var friend = game.Player1;
        var golem = friend.BoardZone[0];
        var shield = friend.BoardZone[1];
        var enemy = game.Player2;
        PlayCard(game, friend, friend.HandZone.First(c => c.Card.Id == "CS2_004"), golem);
        PlayCard(game, friend, friend.HandZone.Single(c => c.Card.Id == "CS2_004"), enemy.BoardZone[0]);
        var options = ControlSpellTargets(friend, "KAR_013");
        Check(options.ToHashSet().SetEquals(new[] { golem.Id, shield.Id }), "Purify accepts only the two friendly targetable minions");
        int deck = friend.DeckZone.Count;
        PlayCard(game, friend, friend.HandZone.Single(c => c.Card.Id == "KAR_013"), golem);
        Check(!golem.HasDeathrattle && golem.Health == golem.Card.Health && friend.DeckZone.Count == deck - 1 && shield.HasDivineShield,
            "Purify removes the Deathrattle and buff from its target and draws one");
        PlayCard(game, friend, friend.HandZone.Single(c => c.Card.Id == "EX1_626"));
        Check(!enemy.BoardZone[0].HasDeathrattle && enemy.BoardZone[0].Health == enemy.BoardZone[0].Card.Health &&
            !enemy.BoardZone[1].HasDivineShield && shield.HasDivineShield && !enemy.BoardZone[2].IsSilenced &&
            friend.DeckZone.Count == deck - 2, "Mass Dispel silences only opposing minions and draws one");
        Check(ControlSpellTargets(friend, "EX1_332").ToHashSet().SetEquals(new[] { golem.Id, shield.Id, enemy.BoardZone[0].Id, enemy.BoardZone[1].Id }),
            "Silence permits either side and excludes both Cannons and heroes");
        PlayCard(game, friend, friend.HandZone.Single(c => c.Card.Id == "EX1_332"), shield);
        Check(!shield.HasDivineShield && shield.IsSilenced && friend.DeckZone.Count == deck - 2,
            "Silence removes Divine Shield without drawing a card");
        Console.WriteLine("PASS M7 mechanic KAR_013 EX1_626 EX1_332 CS2_004 CS2_004e: side and target filters, buff and keyword removal, and the two draws");
    }

    private static void VerifyCostTransforms()
    {
        foreach (var (spell, opposing, costChange) in new[] { ("OG_027", false, 1), ("CFM_696", true, -1) })
        {
            var game = HeroFight("GILA_600h", p1Hand: new[] { spell, "CS2_004", "CS2_008", "PART_005", "EX1_332" },
                startingBoard: new[] { "CS2_182", "GILA_601", "EX1_556" }, p2Board: new[] { "CS2_182", "GILA_601", "EX1_556" }, wildPool: true);
            var caster = game.Player1;
            var affected = opposing ? game.Player2 : caster;
            var other = affected.Opponent;
            var otherCards = other.BoardZone.Select(m => m.Card.Id).ToArray();
            var actors = affected.BoardZone.Select(m => m.Id).ToArray();
            var costs = affected.BoardZone.Select(m => m.Card.Cost).ToArray();
            var before = affected.BoardZone[0];
            PlayCard(game, caster, caster.HandZone.Single(c => c.Card.Id == "CS2_004"), before);
            PlayCard(game, caster, caster.HandZone.Single(c => c.Card.Id == "CS2_008"), before);
            PlayCard(game, caster, caster.HandZone.Single(c => c.Card.Id == "PART_005"), before);
            PlayCard(game, caster, caster.HandZone.Single(c => c.Card.Id == "EX1_332"), affected.BoardZone[2]);
            PlayCard(game, caster, caster.HandZone.Single(c => c.Card.Id == spell));
            Check(affected.BoardZone.Select(m => m.Id).SequenceEqual(actors) &&
                affected.BoardZone.Select(m => m.Card.Cost).SequenceEqual(new[] { costs[0] + costChange, costs[1], costs[2] + costChange }) &&
                affected.BoardZone.All(m => m.Controller == affected) && affected.BoardZone[1].Card.Id == "GILA_601" &&
                other.BoardZone.Select(m => m.Card.Id).SequenceEqual(otherCards) && !affected.GraveyardZone.Any(c => c is Minion),
                spell + " rerolls only its side at the exact cost and keeps slots, controllers and Cannon");
            Check(before.Damage == 0 && !before.IsFrozen && before.AppliedEnchantments?.Any(e => e.Card.Id == "CS2_004e") != true,
                $"{spell} resets damage, Freeze, and the buff: damage {before.Damage}, frozen {before.IsFrozen}, enchants {before.AppliedEnchantments?.Count ?? 0}");
            Check(!affected.BoardZone[2].IsSilenced, spell + " removes Silence from the replacement definition");
            Console.WriteLine($"PASS M7 mechanic {spell}: exact-cost transforms reset buffs, damage, Freeze and Silence without crossing sides");
        }

        // Target Dummy itself is in the Wild zero-cost pool. Silence makes even a same-card reroll observable.
        var emptyTier = HeroFight("GILA_600h", p1Hand: new[] { "CFM_696", "EX1_332" }, p2Board: new[] { "GVG_093" }, wildPool: true);
        var dummy = emptyTier.Player2.BoardZone.Single();
        PlayCard(emptyTier, emptyTier.Player1, emptyTier.Player1.HandZone.Single(c => c.Card.Id == "EX1_332"), dummy);
        Check(dummy.IsSilenced, "Target Dummy starts the zero-cost reroll silenced");
        var zero = Cards.RandomPool(emptyTier, PoolDestination.Transform).MinionsOfCost(0);
        var rng = emptyTier.Random.Clone();
        var expected = zero[rng.Next(zero.Count)];
        PlayCard(emptyTier, emptyTier.Player1, emptyTier.Player1.HandZone.Single(c => c.Card.Id == "CFM_696"));
        Check(dummy.Card.Cost == 0 && dummy.Zone == emptyTier.Player2.BoardZone && !dummy.IsSilenced
            && dummy.Card.Id == expected.Id && emptyTier.Random.DrawCount == rng.DrawCount,
            "Devolve rerolls at zero and clears Silence even when it rolls the same minion");

        var capped = HeroFight("GILA_600h", p1Hand: new[] { "OG_027" }, startingBoard: new[] { "EX1_620" }, wildPool: true);
        var giant = capped.Player1.BoardZone.Single();
        int cost = giant.Card.Cost;
        PlayCard(capped, capped.Player1, capped.Player1.HandZone.Single(c => c.Card.Id == "OG_027"));
        Check(cost > 10 && giant.Card.Cost == cost, "Evolve keeps the printed cost tier above ten");
    }

    private static void VerifyWildFreeze()
    {
        var game = HeroFight("GILA_600h", p1Hand: new[] { "ICC_836", "PART_005", "GIL_801", "GIL_801" },
            startingBoard: new[] { "CS2_142", "CS2_182", "GILA_601" }, p2Board: new[] { "CS2_182", "GILA_601" });
        var caster = game.Player1;
        var enemy = game.Player2.BoardZone[0];
        var friendly = caster.BoardZone[1];
        PlayCard(game, caster, caster.HandZone.Single(c => c.Card.Id == "ICC_836"));
        Check(enemy.IsFrozen && enemy.Damage == 3 && !game.Player2.BoardZone[1].IsFrozen && caster.BoardZone.All(m => !m.IsFrozen),
            "Breath uses Spell Damage, freezes the damaged actor, and ignores the Cannon and friendly minions");
        Check(ControlSpellTargets(caster, "PART_005").ToHashSet().SetEquals(new[] { caster.BoardZone[0].Id, friendly.Id, enemy.Id }),
            "Coolant targets minions on both sides and excludes the heroes and Cannons");
        PlayCard(game, caster, caster.HandZone.Single(c => c.Card.Id == "PART_005"), friendly);
        Check(friendly.IsFrozen && friendly.Damage == 0, "Coolant freezes its target without damage");
        PlayCard(game, caster, caster.HandZone.First(c => c.Card.Id == "GIL_801"), caster.BoardZone[0]);
        Check(caster.BoardZone[0].IsFrozen && caster.BoardZone[0].Damage == 0, "Snap Freeze freezes a previously unfrozen minion in place");
        PlayCard(game, caster, caster.HandZone.Single(c => c.Card.Id == "GIL_801"), friendly);
        Check(friendly.Zone == caster.GraveyardZone && enemy.IsFrozen && enemy.Zone == game.Player2.BoardZone,
            "Snap Freeze destroys its already Frozen target without affecting the other Frozen minion");
        Console.WriteLine("PASS M7 mechanic ICC_836 PART_005 GIL_801: spell-powered damage with Freeze, target filters, and Snap Freeze's two branches");
    }

    private static void VerifyFrozenChampions()
    {
        foreach (int filled in new[] { 1, 5, 6 })
        {
            var game = HeroFight("GILA_600h", p1Hand: new[] { "ICC_838", "CS2_008", "EX1_332" },
                startingBoard: Enumerable.Repeat("GILA_601", filled).ToArray(), wildPool: true);
            var owner = game.Player1;
            PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "ICC_838"), position: 1);
            var champions = owner.BoardZone.Where(m => m.Card.Id == "ICC_838t").ToArray();
            Check(champions.Length == Math.Min(2, 6 - filled) && champions.All(m => m.AttackDamage == 0 && m.Health == 1),
                "Sindragosa summons the printed Champions up to board capacity");
            if (champions.Length < 2) continue;
            int position = owner.BoardZone.Single(m => m.Card.Id == "ICC_838").ZonePosition;
            Check(champions[0].ZonePosition == position - 1 && champions[1].ZonePosition == position + 1,
                "two space-available Champions flank Sindragosa");
            PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "EX1_332"), champions[1]);
            var hand = owner.HandZone.Select(c => c.Id).ToHashSet();
            PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "CS2_008"), champions[0]);
            var legendary = owner.HandZone.Single(c => !hand.Contains(c.Id));
            Check(legendary is Minion && legendary.Card.Rarity == Rarity.LEGENDARY && !champions[1].HasDeathrattle,
                "a Champion adds one Legendary minion to its controller's hand and Silence removes the other Deathrattle");
        }
        Console.WriteLine("PASS M7 mechanic ICC_838 ICC_838t: exact Champion placement, capacity, and Legendary Deathrattle");
    }
}
