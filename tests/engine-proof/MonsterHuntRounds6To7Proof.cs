using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static MonsterHuntRounds2To3Proof;
using static MonsterHuntRounds4To5Proof;

internal static class MonsterHuntRounds6To7Proof
{
    [GroupProof("monster-hunt-rounds-six-to-seven")]
    internal static void Run()
    {
        Powers();
        MonsterHuntRound1Proof.VerifyBossPairings(6, 7, 44);
    }

    [GroupProof("monster-hunt-rounds-six-to-seven-mechanics")]
    internal static void Powers()
    {
        var azalina = Fight("55h", humanBoard: new[] { "CS2_182", "GILA_601" });
        Use(azalina);
        Check(azalina.Player2.BoardZone.Count == 3 && azalina.Player2.BoardZone.All(m => m.Card.Id == "GILA_BOSS_55t"),
            "Unfinished Business fills three slots with Wisps");
        Play(azalina, "GILA_BOSS_55t2");
        Check(azalina.Player2.BoardZone.Count == 1 && azalina.Player2.BoardZone.Single().Card.Id == "CS2_182"
            && azalina.Player1.BoardZone.Single().Card.Id == "GILA_601", "Soul Assimilation sacrifices Wisps and won't steal Cannon");
        Console.WriteLine("PASS M7 mechanic GILA_BOSS_55t GILA_BOSS_55t2: Wisp creation, sacrifice, and protected Cannon ineligible for theft");

        var cragtorr = Fight("54h");
        var minion = Generic.DrawCard(cragtorr.Player2, Cards.FromId("CS2_182"));
        var spell = Generic.DrawCard(cragtorr.Player2, Cards.FromId("CS2_029"));
        Use(cragtorr);
        Check(minion.Cost == 3 && minion.AppliedEnchantments.Any(e => e.Card.Id == "GILA_BOSS_54e") && spell.Cost == 4,
            "One with the Trees discounts only minions");
        Console.WriteLine("PASS M7 mechanic GILA_BOSS_54e: One with the Trees attaches its discount only to the minion in hand");

        var face = Fight("56h", humanBoard: new[] { "CS2_182" });
        Use(face, face.Player1.BoardZone.Single());
        Check(face.Player1.BoardZone.Single().Card.Cost == 6, "A New Face transforms the chosen minion in place");

        var lovers = Fight("39h", humanBoard: new[] { "CS2_231" }, bossBoard: new[] { "CS2_231" });
        int deck = lovers.Player2.DeckZone.Count;
        lovers.Player1.BoardZone.Single().Destroy();
        lovers.Player2.BoardZone.Single().Destroy();
        lovers.DeathProcessingAndAuraUpdate();
        Check(lovers.Player2.DeckZone.Count == deck + 1 && lovers.Player2.DeckZone.Any(c => c.Card.Id == "CS2_231"),
            "Together Forever copies a friendly death into its deck");

        Sack();

        var groddo = Fight("24h", humanBoard: new[] { "CS2_231", "GILA_601" });
        var cannon = groddo.Player1.BoardZone[1];
        groddo.Player1.BoardZone[0].Destroy();
        groddo.DeathProcessingAndAuraUpdate();
        var zombie = groddo.Player2.BoardZone.Single();
        Check(zombie.Card.Id == "GILA_BOSS_24t" && zombie.Health == 3, "From the Swamp summons a Bloated Zombie");
        int health = groddo.Player2.Hero.Health;
        int enemyHealth = groddo.Player1.Hero.Health;
        zombie.Destroy();
        groddo.DeathProcessingAndAuraUpdate();
        Check(groddo.Player2.Hero.Health == health - 1 && groddo.Player1.Hero.Health == enemyHealth - 1 &&
            groddo.Player2.BoardZone.IsEmpty && cannon.Damage == 0, "the Zombie damages both heroes and does not replace itself or hit the Cannon");
        Console.WriteLine("PASS M7 mechanic GILA_BOSS_24t: exact Zombie creation, Deathrattle damage to both heroes and Cannon protection");

        var raeth = Fight("57h", humanBoard: new[] { "CS2_231", "CS2_182", "GILA_601" });
        Use(raeth);
        Check(!raeth.Player2.Hero.HeroPower.IsExhausted && raeth.Player1.BoardZone.Count == 2, "Desecrate refreshes after a death");
        Use(raeth);
        Check(raeth.Player2.Hero.HeroPower.IsExhausted && raeth.Player1.BoardZone.Last().Health == 3,
            "Desecrate stays spent without a death and leaves Cannon alone");

        Echo();

        var vitus = Fight("46h", new[] { "CS2_182" }, new[] { "CS2_182" });
        Check(vitus.Player2.BoardZone.Single().AttackDamage == 5 && vitus.Player1.BoardZone.Single().AttackDamage == 4 &&
            vitus.Player2.BoardZone.Single().AppliedEnchantments.Any(e => e.Card.Id == "GILA_BOSS_46e"),
            "Monstrous Aura buffs Vitus's minions");
        Console.WriteLine("PASS M7 mechanic GILA_BOSS_46e: Monstrous Aura adds its attachment and stats on Vitus's side only");

        var experiment = Fight("27h", bossBoard: new[] { "CS2_182" });
        int held = experiment.Player2.HandZone.Count;
        Use(experiment, experiment.Player2.BoardZone.Single());
        Check(experiment.Player2.BoardZone.IsEmpty && experiment.Player2.HandZone.Count == held + 3, "Consume sacrifices a friendly minion to draw three");

        var scarecrow = Fight("33h", humanBoard: new[] { "CS2_231" }, bossBoard: new[] { "CS2_182" }, weapon: "GILA_BOSS_33t");
        var owner = scarecrow.Player2;
        var scythe = owner.Hero.Weapon;
        int durability = scythe.Durability;
        Check(scarecrow.Process(HeroAttackTask.Any(owner, scarecrow.Player1.BoardZone.Single())), "Scythe attack accepted");
        Check(scythe.Durability == durability && scythe.AttackDamage == 2, "Scythe grows from a kill without losing durability");
        Check(scythe.AppliedEnchantments.Any(e => e.Card.Id == "GILA_BOSS_33e2"), "the Scythe growth uses its attached Attack modifier");
        Console.WriteLine("PASS M7 mechanic GILA_BOSS_33t GILA_BOSS_33e2: lethal attack adds Attack and spends no durability");
        owner.Hero.Damage = 11;
        Use(scarecrow, owner.BoardZone.Single());
        Check(owner.BoardZone.IsEmpty && owner.Hero.Damage == 3, "Harvest heals eight after destroying a friendly minion");
    }

    private static void Sack()
    {
        var full = Fight("26h", humanBoard: new[] { "FP1_007", "GILA_601" },
            bossBoard: Enumerable.Repeat("CS2_231", 7).ToArray());
        var egg = full.Player1.BoardZone.First();
        var originalBoard = full.Player2.BoardZone.ToArray();
        full.Player2.BaseMana = 2;
        int mana = full.Player2.RemainingMana;
        var target = full.Player2.Options().Single(task => task.PlayerTaskType == PlayerTaskType.HERO_POWER);
        Check(target.Target == egg && full.Process(target), "full-board Nab offers the opposing Egg and excludes the Cannon");
        Check(full.Player2.RemainingMana == mana - 2 && full.Player2.BoardZone.SequenceEqual(originalBoard) &&
            egg.Zone == full.Player1.GraveyardZone && full.Player1.BoardZone.Count(m => m.Card.Id == "FP1_007t") == 1 &&
            full.Player1.BoardZone.Any(m => m.Card.Id == "GILA_601"),
            "full-board Nab spends two mana and destroys the target with its Deathrattle, without summoning a sack");
        var gnomenapper = Fight("26h", humanBoard: new[] { "CS2_182", "GILA_601" });
        var kidnapped = gnomenapper.Player1.BoardZone.First();
        kidnapped.Damage = 2;
        Use(gnomenapper, kidnapped);
        Check(gnomenapper.Player1.BoardZone.Single().Card.Id == "GILA_601"
            && gnomenapper.Player2.BoardZone.Single().Card.Id == "GILA_BOSS_26t", "Nab makes one sack and leaves Cannon untouched");
        var snapshot = Game.LoadSnapshotWithPools(gnomenapper.SaveSnapshot(), gnomenapper.OfflinePools);
        foreach (var run in new[] { gnomenapper, snapshot })
        {
            run.Player2.BoardZone.Single().Destroy();
            run.DeathProcessingAndAuraUpdate();
            Check(run.Player1.BoardZone.Any(m => m.Card.Id == "CS2_182" && m.Damage == 2)
                && run.Player2.BoardZone.IsEmpty, "Stuffed Sack returns the same card state to the stolen side after a snapshot");
        }
        Console.WriteLine("PASS M7 mechanic GILA_BOSS_26p GILA_BOSS_26t: full-board destruction, Cannon exclusion and captured-state return");
    }

    private static void Echo()
    {
        var whisperer = Fight("50h", humanFirst: true);
        foreach (var owner in new[] { whisperer.Player1, whisperer.Player2 })
        {
            var spell = Generic.DrawCard(owner, Cards.FromId("CS2_023"));
            var minion = Generic.DrawCard(owner, Cards.FromId("CS2_182"));
            whisperer.AuraUpdate();
            Check(spell.IsEcho && !minion.IsEcho, "Echoes buffs spells in both hands");
        }
        whisperer.Player1.BaseMana = 10;
        Play(whisperer, "CS2_023");
        Check(whisperer.Player1.HandZone.Count(card => card[GameTag.GHOSTLY] != 0) == 1, "a cast adds one playable Echo copy");
        End(whisperer);
        Check(whisperer.Player1.HandZone.All(card => card[GameTag.GHOSTLY] == 0), "the Echo copy expires when the turn ends");
    }

    private static void Check(bool result, string details) => MonsterHuntRounds4To5Proof.Check(result, details);
}
