using SabberStoneCore.Enums;
using SabberStoneCore.Model.Entities;

internal static partial class MonsterHuntHeroesProof
{
    [GroupProof("monster-hunt-wild-battlefield-buffs")]
    internal static void VerifyWildBattlefieldBuffs()
    {
        var failures = new List<string>();
        foreach (Action proof in new Action[] { FriendlyBuffTargets, GroupBuffs, ZoobotTribes })
        {
            try { proof(); }
            catch (Exception error) { failures.Add(proof.Method.Name + ": " + error.Message); }
        }
        Check(failures.Count == 0, string.Join("\n", failures));
    }

    private static void FriendlyBuffTargets()
    {
        foreach (var (id, attachment, targetId, attack, health, taunt, anyMinion) in new[] {
            ("DS1_070", "DS1_070o", "CS2_120", 2, 2, true, false),
            ("CFM_816", "CFM_816e", "CS2_120", 2, 2, false, false),
            ("UNG_073", "UNG_073e", "CS2_168", 1, 1, false, false),
            ("ICC_705", "ICC_705e", "CS2_182", 4, 4, true, true) })
        {
            foreach (bool hasTarget in new[] { false, true })
            {
                var board = hasTarget ? new[] { targetId, "GILA_601" } : new[] { "GILA_601" };
                var game = HeroFight("GILA_400h", p1Hand: new[] { id }, startingBoard: board,
                    p2Board: new[] { targetId, "GILA_601" }, wildPool: true);
                var player = game.Player1;
                var enemy = player.Opponent.BoardZone.First();
                var source = player.HandZone.Single(card => card.Card.Id == id);
                var target = hasTarget ? player.BoardZone.First() : null;
                GiveMana(player);
                var options = PlayOptions(source);
                Check(options.Length > 0 && options.All(option => (option.Target?.Id ?? 0) == (target?.Id ?? 0)),
                    id + " offers only the legal friendly target or a targetless play when none exist");
                PlayCard(game, player, source, target);
                Check(enemy.AttackDamage == enemy.Card.ATK && enemy.Health == enemy.Card.Health &&
                    player.BoardZone.Single(card => card.Card.Id == "GILA_601").Health == 3,
                    id + " leaves opponents and Cannons alone");
                if (target == null) continue;
                Check(target.AttackDamage == target.Card.ATK + attack && target.Health == target.Card.Health + health &&
                    target.HasTaunt == taunt && HasAttachment(target, attachment),
                    id + " applies the exact stats, Taunt and attachment");
            }
            if (!anyMinion)
            {
                var game = HeroFight("GILA_400h", p1Hand: new[] { id },
                    startingBoard: new[] { "CS2_182" }, wildPool: true);
                GiveMana(game.Player1);
                Check(PlayOptions(game.Player1.HandZone.Single(card => card.Card.Id == id)).All(option => option.Target == null),
                    id + " excludes a real friendly minion of the wrong tribe");
            }
            Console.WriteLine($"PASS M7 mechanic {id} {attachment}: exact friendly target filter, attachment, stats and targetless control");
        }
    }

    private static void GroupBuffs()
    {
        foreach (var (id, attachment, attack, health, tauntOnly, targetOnly) in new[] {
            ("CFM_614", "CFM_614e", 1, 1, false, false),
            ("LOOT_152", "LOOT_152e", 0, 1, false, false),
            ("ICC_807", "ICC_807e", 2, 2, true, false),
            ("OG_223", "OG_223e", 1, 2, false, true),
            ("OG_094", "OG_094e", 2, 6, false, true) })
        {
            var game = HeroFight("GILA_400h", p1Hand: new[] { id }, wildPool: true,
                startingBoard: new[] { "CS2_179", "CS2_182", "GILA_601" },
                p2Board: new[] { "CS2_179", "GILA_601" });
            var player = game.Player1;
            var source = player.HandZone.Single(card => card.Card.Id == id);
            var target = player.BoardZone.First();
            var yeti = player.BoardZone[1];
            var enemy = player.Opponent.BoardZone.First();
            GiveMana(player);
            if (targetOnly)
                Check(PlayOptions(source).Select(option => option.Target.Id).ToHashSet().SetEquals(new[] { target.Id, yeti.Id, enemy.Id }),
                    id + " can target either side and excludes Cannons");
            PlayCard(game, player, source, targetOnly ? target : null);
            Check(target.HasTaunt && target.AttackDamage == target.Card.ATK + attack &&
                target.Health == target.Card.Health + health && HasAttachment(target, attachment),
                id + " attaches its authored bonus to the intended Taunt minion");
            bool affectsYeti = !tauntOnly && !targetOnly;
            Check(yeti.AttackDamage == yeti.Card.ATK + (affectsYeti ? attack : 0) &&
                yeti.Health == yeti.Card.Health + (affectsYeti ? health : 0) &&
                HasAttachment(yeti, attachment) == affectsYeti && !HasAttachment(source, attachment) &&
                !HasAttachment(enemy, attachment) && player.BoardZone.Concat(player.Opponent.BoardZone)
                    .Where(card => card.Card.Id == "GILA_601").All(card => card.Health == 3 && !HasAttachment(card, attachment)),
                id + " applies only to its intended group or chosen target");
            Console.WriteLine($"PASS M7 mechanic {id} {attachment}: exact stat and attachment changes, side rules, and Cannon exclusion");
        }
    }

    private static void ZoobotTribes()
    {
        foreach (string[] tribes in new[] {
            Array.Empty<string>(), new[] { "NEW1_023" }, new[] { "CS2_168" }, new[] { "GIL_681" },
            new[] { "CS2_120", "NEW1_023", "CS2_168" }, new[] { "CS2_120", "CS2_168", "GIL_681" } })
        {
            var game = HeroFight("GILA_400h", p1Hand: new[] { "KAR_095" },
                startingBoard: tribes.Concat(new[] { "CS2_182", "GILA_601" }).ToArray(),
                p2Board: new[] { "GIL_681" }, wildPool: true);
            var player = game.Player1;
            var source = player.HandZone.Single(card => card.Card.Id == "KAR_095");
            PlayCard(game, player, source);
            foreach (var minion in player.BoardZone.Concat(player.Opponent.BoardZone))
            {
                bool receives = minion.Controller == player && tribes.Contains(minion.Card.Id);
                int buffs = minion.AppliedEnchantments?.Count(effect => effect.Card.Id == "KAR_095e") ?? 0;
                Check(buffs == (receives ? 1 : 0) && minion.AttackDamage == minion.Card.ATK + buffs &&
                    minion.Health == minion.Card.Health + buffs,
                    "Zoobot gives each matched friendly Beast, Dragon or Murloc one buff with " + string.Join(", ", tribes));
            }
            var amalgam = player.BoardZone.SingleOrDefault(card => card.Card.Id == "GIL_681");
            if (amalgam == null) continue;
            Race[] types = { Race.BEAST, Race.DEMON, Race.DRAGON, Race.ELEMENTAL, Race.MECHANICAL, Race.MURLOC,
                Race.PIRATE, Race.TOTEM, Race.QUILBOAR, Race.NAGA, Race.UNDEAD, Race.DRAENEI };
            amalgam.Silence();
            game.AuraUpdate();
            Check(types.All(amalgam.Card.IsRace) && !HasAttachment(amalgam, "KAR_095e") &&
                amalgam.AttackDamage == amalgam.Card.ATK && amalgam.Health == amalgam.Card.Health,
                "Silence removes the buff and leaves the Amalgam's tribes");
        }
        Console.WriteLine("PASS M7 mechanic KAR_095 KAR_095e GIL_681: independently eligible tribes, one buff per actor, full matching and Silence");
    }
}
