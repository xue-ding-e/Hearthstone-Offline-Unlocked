using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class MonsterHuntHeroesProof
{
    [GroupProof("monster-hunt-shared-minions")]
    internal static void VerifySharedMinions()
    {
        // Generated tokens are tested after creation here. Their generating cards have separate proofs.
        const string plain = "AT_036t AT_099t BRM_004t BRM_022t CFM_310t CFM_315t CFM_712_t01 CS2_101t DREAM_03 " +
            "EX1_110t EX1_116t EX1_130a EX1_131t EX1_158t EX1_506a EX1_554t EX1_598 EX1_finkle EX1_tk28 EX1_tk29 EX1_tk9 " +
            "FP1_014t FP1_019t GILA_818t GILA_854t GILA_BOSS_55t GIL_191t GIL_508t GIL_553t GIL_616t2 GVG_045t GVG_080t GVG_092t " +
            "ICC_019t ICC_025t ICC_085t ICC_900t LOOT_069t LOOT_153t1 LOOT_203t4 LOOT_415t1t LOOT_415t2t LOOT_415t3t LOOT_415t4t " +
            "LOOT_415t5t LOOT_535t NEW1_026t OG_061t OG_114a OG_173a OG_216a OG_241a OG_249a OG_272t OG_314b UNG_027t4 UNG_076t1 " +
            "UNG_083t1 UNG_201t UNG_809t1 ds1_whelptoken skele21 AT_037t CS2_231 OG_195c";
        var groups = new (string Cards, GameTag[] Keywords)[] {
            (plain, Array.Empty<GameTag>()),
            ("CS2_065 CS2_mirror FP1_012t ICC_832t4 LOE_009t LOOT_131t1 NEW1_032 OG_318t UNG_957t1", new[] { GameTag.TAUNT }),
            ("EX1_538t NEW1_034", new[] { GameTag.CHARGE }),
            ("GILA_819t GIL_558 ICC_212 ICC_905", new[] { GameTag.LIFESTEAL }),
            ("GIL_683t", new[] { GameTag.POISONOUS }),
            ("KAR_004a", new[] { GameTag.STEALTH }),
            ("EX1_522 UNG_814", new[] { GameTag.STEALTH, GameTag.POISONOUS }),
            ("GIL_545", new[] { GameTag.DIVINE_SHIELD, GameTag.RUSH }),
            ("GIL_562", new[] { GameTag.POISONOUS, GameTag.RUSH }),
            ("GVG_085 OG_145", new[] { GameTag.TAUNT, GameTag.DIVINE_SHIELD }),
            ("ICC_820", new[] { GameTag.CHARGE, GameTag.LIFESTEAL }),
            ("LOOT_125", new[] { GameTag.DIVINE_SHIELD, GameTag.POISONOUS }),
            ("UNG_808", new[] { GameTag.TAUNT, GameTag.POISONOUS })
        };
        foreach (var (ids, keywords) in groups)
        {
            foreach (string id in ids.Split(' ')) VerifySharedMinion(id, keywords);
            string rule = keywords.Length == 0 ? "printed stats, summon turn restriction and next-turn attack" : string.Join(" and ", keywords);
            Console.WriteLine($"PASS M7 shared {ids}: {rule}");
        }
    }

    private static void VerifySharedMinion(string id, GameTag[] keywords)
    {
        var game = HeroFight("GILA_600h", p2Board: new[] { "CS2_200" });
        var owner = game.Player1;
        var enemy = owner.Opponent;
        var card = Cards.FromId(id);
        var minion = (Minion)Entity.FromCard(owner, card);
        Generic.SummonBlock(game, minion, -1, owner.Hero);
        game.DeathProcessingAndAuraUpdate();
        Check(minion.Zone == owner.BoardZone && minion.AttackDamage == card.ATK && minion.Health == card.Health,
            id + " enters play with its printed stats");
        var ogre = enemy.BoardZone.Single();
        var immediateAttacks = AttackTargets(minion);
        Check(keywords.Contains(GameTag.CHARGE) ? immediateAttacks.Contains(enemy.Hero.Id) :
            keywords.Contains(GameTag.RUSH) ? immediateAttacks.SequenceEqual(new[] { ogre.Id }) : immediateAttacks.Length == 0,
            id + " has the correct attack options on its summon turn");

        Check(game.Process(EndTurnTask.Any(owner)), id + " reaches the opposing turn");
        var opposingAttacks = AttackTargets(ogre);
        if (keywords.Contains(GameTag.TAUNT))
            Check(opposingAttacks.SequenceEqual(new[] { minion.Id }), id + " forces the opposing attacker to target Taunt");
        if (keywords.Contains(GameTag.STEALTH))
            Check(!opposingAttacks.Contains(minion.Id) && opposingAttacks.Contains(owner.Hero.Id), id + " cannot be attacked through Stealth");
        if (keywords.Contains(GameTag.DIVINE_SHIELD))
        {
            Check(minion.HasDivineShield, id + " starts with Divine Shield");
            minion.TakeDamage(ogre, 1);
            Check(!minion.HasDivineShield && minion.Damage == 0, id + " loses the shield and prevents the first hit");
        }

        Check(game.Process(EndTurnTask.Any(enemy)), id + " reaches its owner's next turn");
        Check(AttackTargets(minion).Contains(enemy.Hero.Id) == (minion.AttackDamage > 0), id + " can attack on the next turn if it has Attack");
        if (keywords.Contains(GameTag.POISONOUS))
        {
            Check(minion.AttackDamage < ogre.Health && game.Process(MinionAttackTask.Any(owner, minion, ogre)) &&
                ogre.Zone == enemy.GraveyardZone, id + " destroys the higher-Health defender with Poisonous");
        }
        if (keywords.Contains(GameTag.LIFESTEAL))
        {
            int amount = minion.AttackDamage;
            owner.Hero.Damage = amount + 1;
            Check(game.Process(MinionAttackTask.Any(owner, minion, enemy.Hero)) && owner.Hero.Damage == 1,
                id + " heals its controller for the damage dealt");
        }
    }

    private static int[] AttackTargets(Minion attacker) => attacker.Controller.Options()
        .Where(task => task.PlayerTaskType == PlayerTaskType.MINION_ATTACK && task.Source?.Id == attacker.Id)
        .Select(task => task.Target.Id).ToArray();
}
