using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class MonsterHuntHeroesProof
{
    [GroupProof("monster-hunt-wild-printings")]
    internal static void VerifyWildPrintings()
    {
        var failures = new List<string>();
        foreach (Action proof in new Action[] { DefenderOfArgus, AzureDrake, BlackwingCorruptor, Undertaker, RottenApplebaum, WarriorDamageListeners })
        {
            try { proof(); }
            catch (Exception error) { failures.Add(proof.Method.Name + ": " + error.Message); }
        }
        Check(failures.Count == 0, string.Join("\n", failures));
    }

    private static void DefenderOfArgus()
    {
        var game = HeroFight("GILA_600h", p1Hand: new[] { "EX1_093" },
            startingBoard: new[] { "CS2_231", "CS2_182", "CS2_231" }, p2Board: new[] { "CS2_182" });
        var owner = game.Player1;
        var far = owner.BoardZone[0];
        var defender = (Minion)owner.HandZone.Single(c => c.Card.Id == "EX1_093");
        PlayCard(game, owner, defender, position: 2);
        var left = owner.BoardZone[1];
        var right = owner.BoardZone[3];
        Check(owner.BoardZone[2] == defender && defender.AttackDamage == 3 && defender.Health == 3 &&
            defender.IsRace(Race.DRAENEI) && !defender.HasTaunt,
            "the 3/3 Draenei occupies the chosen position without buffing itself");
        Check(left.AttackDamage == 5 && left.Health == 6 && left.HasTaunt && right.AttackDamage == 2 && right.Health == 2 && right.HasTaunt &&
            left.AppliedEnchantments.Any(e => e.Card.Id == "EX1_093e") && right.AppliedEnchantments.Any(e => e.Card.Id == "EX1_093e") &&
            !far.HasTaunt && far.Health == 1 && !owner.Opponent.BoardZone.Single().HasTaunt,
            "only the two adjacent minions gain +1/+1 and Taunt");
        defender.Destroy();
        game.DeathProcessingAndAuraUpdate();
        Check(left.HasTaunt && right.HasTaunt, "the buff survives the Defender");
        Console.WriteLine("PASS M7 mechanic EX1_093 EX1_093e: 3/3, native play position, adjacent buffs and persistence");
    }

    private static void AzureDrake()
    {
        var game = HeroFight("GILA_900h", p1Hand: new[] { "EX1_284" }, p2Board: new[] { "CS2_182" });
        var mage = game.Player1;
        var enemy = mage.Opponent.BoardZone.Single();
        int deck = mage.DeckZone.Count;
        var drake = (Minion)mage.HandZone.Single(c => c.Card.Id == "EX1_284");
        PlayCard(game, mage, drake);
        Check(drake.AttackDamage == 4 && drake.Health == 5 && drake.Card.IsRace(Race.DRAGON) && mage.DeckZone.Count == deck - 1,
            "the 4/5 Dragon draws once on play");
        PlayCard(game, mage, PlayToHand(mage, "CS2_025"));
        Check(enemy.Damage == 2, "the Drake adds one spell damage");
        drake.Silence();
        game.AuraUpdate();
        PlayCard(game, mage, PlayToHand(mage, "CS2_025"));
        Check(enemy.Damage == 3, "silencing the Drake removes its spell damage");
        Console.WriteLine("PASS M7 mechanic EX1_284: 4/5 Dragon, one Battlecry draw and spell damage toggled by Silence");
    }

    private static void BlackwingCorruptor()
    {
        foreach (bool holdingDragon in new[] { false, true })
        {
            var game = HeroFight("GILA_600h", p1Hand: new[] { "BRM_034" }, p2Board: new[] { "EX1_284" });
            var owner = game.Player1;
            var corruptor = owner.HandZone.Single(c => c.Card.Id == "BRM_034");
            if (holdingDragon) PlayToHand(owner, "EX1_284");
            GiveMana(owner);
            var options = PlayOptions(corruptor);
            Check(holdingDragon ? options.Any(t => t.Target?.Id == owner.Opponent.Hero.Id) : options.All(t => t.Target == null),
                "the optional damage target requires a Dragon in the caster's hand");
            PlayCard(game, owner, corruptor, holdingDragon ? owner.Opponent.Hero : null);
            Check(owner.Opponent.Hero.Damage == (holdingDragon ? 5 : 0), "Blackwing Corruptor deals five if activated");
        }
        Console.WriteLine("PASS M7 mechanic BRM_034: five damage, legal targets and holding-Dragon condition");
    }

    private static void Undertaker()
    {
        var game = HeroFight("GILA_600h", p1Hand: new[] { "FP1_028", "EX1_029", "CS2_231" });
        var owner = game.Player1;
        var keeper = (Minion)owner.HandZone.Single(c => c.Card.Id == "FP1_028");
        PlayCard(game, owner, keeper);
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "CS2_231"));
        Check(keeper.AttackDamage == 1 && keeper.Health == 2, "ordinary friendly minions do not buff Undertaker");
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "EX1_029"));
        Check(keeper.AttackDamage == 2 && keeper.Health == 3, "a friendly Deathrattle grants one Attack and one Health");
        Check(game.Process(EndTurnTask.Any(owner)), "the enemy starts its turn");
        PlayCard(game, owner.Opponent, PlayToHand(owner.Opponent, "EX1_029"));
        Check(keeper.AttackDamage == 2, "enemy Deathrattles do not buff Undertaker");
        Check(game.Process(EndTurnTask.Any(owner.Opponent)), "Undertaker's owner gets another turn");
        owner.BoardZone.Single(m => m.Card.Id == "EX1_029").Destroy();
        game.DeathProcessingAndAuraUpdate();
        PlayCard(game, owner, PlayToHand(owner, "BRM_017"));
        Check(owner.BoardZone.Any(m => m.Card.Id == "EX1_029") && keeper.AttackDamage == 3 && keeper.Health == 4 &&
            keeper.AppliedEnchantments.Any(e => e.Card.Id == "FP1_028e"),
            "a Deathrattle summoned by Resurrect also gives +1/+1");
        Console.WriteLine("PASS M7 mechanic FP1_028 FP1_028e: +1/+1 from played and summoned Deathrattles, opposing control");
    }

    private static void RottenApplebaum()
    {
        foreach (bool silenced in new[] { false, true })
        {
            var game = HeroFight("GILA_400h", startingBoard: new[] { "GIL_667" });
            var owner = game.Player1;
            var apple = owner.BoardZone.Single();
            Check(apple.HasTaunt, "Applebaum starts with Taunt");
            owner.Hero.Damage = 2;
            owner.Opponent.Hero.Damage = 5;
            if (silenced) apple.Silence();
            apple.Destroy();
            game.DeathProcessingAndAuraUpdate();
            Check(owner.Hero.Damage == (silenced ? 2 : 0) && owner.Opponent.Hero.Damage == 5,
                "the Deathrattle heals the injured friendly hero up to full and Silence suppresses it");
        }
        Console.WriteLine("PASS M7 mechanic GIL_667: Taunt, capped friendly healing and the Silence control");
    }

    private static void WarriorDamageListeners()
    {
        var game = HeroFight("GILA_600h", p1Hand: new[] { "EX1_400" },
            startingBoard: new[] { "GILA_601", "EX1_402", "EX1_604" }, p2Board: new[] { "CS2_182", "CS2_231" });
        var owner = game.Player1;
        var berserker = owner.BoardZone.Last();
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "EX1_400"));
        Check(owner.Hero.Armor == 2 && berserker.AttackDamage == 6 && HasAttachment(berserker, "EX1_604o") &&
            owner.Opponent.BoardZone.Count == 1 &&
            owner.BoardZone.First().Damage == 0 && owner.Hero.Damage == 0 && owner.Opponent.Hero.Damage == 0,
            "Whirlwind hits four minions; both sides grow Frothing, only friendly hits give Armorsmith armor, and Cannon is immune");
        Console.WriteLine("PASS M7 mechanic EX1_400 EX1_402 EX1_604 EX1_604o: damage on both boards, friendly-only Armor and four Frothing triggers");
    }
}
