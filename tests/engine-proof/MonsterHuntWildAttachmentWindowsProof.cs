using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class MonsterHuntHeroesProof
{
    [GroupProof("monster-hunt-wild-attachment-windows")]
    internal static void VerifyWildAttachmentWindows()
    {
        var failures = new List<string>();
        foreach (Action proof in new Action[] { DrawAndEndStepCosts, InspireAttachments, SaboteurAndPreparation,
            DragonHandAttachments, WeaponBattlecryAttachments, DelayedAndTemporarySpells, GoblinsChooseOne,
            MimironFoundry, DeathrattleIdentity })
        {
            try { proof(); }
            catch (Exception error) { failures.Add(proof.Method.Name + ": " + error.Message); }
        }
        Check(failures.Count == 0, string.Join("\n", failures));
    }

    private static void DrawAndEndStepCosts()
    {
        var game = HeroFight("HERO_07", startingBoard: new[] { "AT_014", "AT_027", "BRM_028" });
        var owner = game.Player1;
        var enemy = owner.Opponent;
        var original = owner.HandZone.Last();
        PlayCard(game, owner, PlayToHand(owner, "EX1_606"));
        var drawn = owner.HandZone.Last();
        Check(drawn.Cost == drawn.Card.Cost - 1 && HasAttachment(drawn, "AT_014e") && !HasAttachment(drawn, "AT_027e"),
            "a spell draw receives only Shadowfiend's reduction");
        UseHeroPower(game, owner);
        var tapped = owner.HandZone.Last();
        Check(tapped.Id != drawn.Id && tapped.Cost == 0 && HasAttachment(tapped, "AT_014e") && HasAttachment(tapped, "AT_027e"),
            "Life Tap also applies Wilfred's zero-cost attachment to its own draw");
        Check(game.Process(EndTurnTask.Any(owner)) && HasAttachment(original, "BRM_028e") &&
            HasAttachment(tapped, "BRM_028e") && enemy.HandZone.All(c => !HasAttachment(c, "BRM_028e")),
            "Thaurissan discounts the entire friendly hand at end of turn");
        Check(game.Process(EndTurnTask.Any(enemy)) &&
            original.AppliedEnchantments.Count(e => e.Card.Id == "BRM_028e") == 1, "the opposing end step does not repeat the hand discount");
        Console.WriteLine("PASS M7 mechanic AT_014e AT_027e BRM_028e: spell draw, Life Tap's exact source, and end-step ownership");
    }

    private static void InspireAttachments()
    {
        var game = HeroFight("GILA_400h", startingBoard: new[] { "AT_039", "AT_082", "AT_090", "AT_119", "GILA_601" });
        var owner = game.Player1;
        var squire = owner.BoardZone.Single(m => m.Card.Id == "AT_082");
        var mukla = owner.BoardZone.Single(m => m.Card.Id == "AT_090");
        var raider = owner.BoardZone.Single(m => m.Card.Id == "AT_119");
        var cannon = owner.BoardZone.Single(m => m.Untouchable);
        UseHeroPower(game, owner);
        Check(owner.Hero.AttackDamage == 2 && HasAttachment(owner.Hero, "AT_039e") &&
            squire.AttackDamage == squire.Card.ATK + 2 && HasAttachment(squire, "AT_082e") && HasAttachment(squire, "AT_090e") &&
            raider.AttackDamage == raider.Card.ATK + 3 && HasAttachment(raider, "AT_119e") &&
            !HasAttachment(mukla, "AT_090e") && !HasAttachment(cannon, "AT_090e"),
            "the four Inspire sources attach to the player hero, both individual sources and eligible other minions");
        Check(game.Process(EndTurnTask.Any(owner)) && !HasAttachment(owner.Hero, "AT_039e") && owner.Hero.AttackDamage == 0 &&
            HasAttachment(squire, "AT_082e") && HasAttachment(raider, "AT_119e"), "only the hero's Attack is temporary");
        Console.WriteLine("PASS M7 mechanic AT_039e AT_082e AT_090e AT_119e: independent Inspire recipients and temporary versus lasting stats");
    }

    private static void SaboteurAndPreparation()
    {
        var game = HeroFight("GILA_500h3");
        var owner = game.Player1;
        var enemy = owner.Opponent;
        var power = enemy.Hero.HeroPower;
        int basePowerCost = power.Cost;
        PlayCard(game, owner, PlayToHand(owner, "AT_086"));
        PlayCard(game, owner, PlayToHand(owner, "EX1_145"));
        var fireball = PlayToHand(owner, "CS2_029");
        game.AuraUpdate();
        Check(owner.AppliedEnchantments.Any(e => e.Card.Id == "EX1_145o") && fireball.Cost == fireball.Card.Cost - 2,
            "Preparation gives even a later spell the two-mana discount");
        PlayCard(game, owner, fireball, enemy.Hero);
        Check(owner.AppliedEnchantments.All(e => e.Card.Id != "EX1_145o") &&
            PlayToHand(owner, "CS2_029").Cost == fireball.Card.Cost, "cast consumes the one-use discount");
        Check(game.Process(EndTurnTask.Any(owner)) && power.Cost == basePowerCost + 5 && HasAttachment(power, "AT_086e"),
            "Saboteur increases only the opponent's next Hero Power cost");
        Check(game.Process(EndTurnTask.Any(enemy)) && power.Cost == basePowerCost && !HasAttachment(power, "AT_086e"),
            "the Hero Power surcharge expires at the opposing end");
        Console.WriteLine("PASS M7 mechanic AT_086e EX1_145o: Hero Power turn surcharge and one-use spell discount with a card entering later");
    }

    private static void DragonHandAttachments()
    {
        foreach (var (card, enchant, healthBonus) in new[] {
            ("AT_017", "AT_017e", 0), ("AT_071", "AT_071e", 0), ("BRM_033", "BRM_033e", 1)
        })
        foreach (bool holding in new[] { false, true })
        {
            var game = HeroFight("GILA_900h", p1Hand: holding ? new[] { "EX1_572" } : null,
                p2Board: new[] { "EX1_572" });
            var owner = game.Player1;
            var actor = (Minion)PlayToHand(owner, card);
            PlayCard(game, owner, actor);
            Check(actor.AttackDamage == actor.Card.ATK + (holding ? 1 : 0) &&
                actor.Health == actor.Card.Health + (holding ? healthBonus : 0) && HasAttachment(actor, enchant) == holding,
                card + " only gains its attachment with a Dragon in the friendly hand");
            Check(actor.HasTaunt == (holding && card == "AT_017") && actor.HasCharge == (holding && card == "AT_071"),
                card + " grants the correct keyword for the active branch");
            if (holding) Console.WriteLine($"PASS M7 mechanic {card} {enchant}: opponent Dragon excluded, held Dragon grants the exact stats and printed keyword");
        }
    }

    private static void WeaponBattlecryAttachments()
    {
        var game = HeroFight("GILA_500h3", startingBoard: new[] { "AT_029", "EX1_020" });
        var owner = game.Player1;
        PlayCard(game, owner, PlayToHand(owner, "AT_065"));
        var weapon = owner.Hero.Weapon;
        Check(HasAttachment(weapon, "AT_029e") && !HasAttachment(weapon, "AT_065e"), "Buccaneer improves the weapon without a friendly Taunt");
        PlayCard(game, owner, PlayToHand(owner, "EX1_405"));
        PlayCard(game, owner, PlayToHand(owner, "AT_065"));
        weapon = owner.Hero.Weapon;
        Check(HasAttachment(weapon, "AT_029e") && HasAttachment(weapon, "AT_065e") &&
            weapon.AttackDamage == weapon.Card.ATK + 1 && weapon.Durability == weapon.Card[GameTag.DURABILITY] + 1,
            "a qualifying friendly Taunt activates King's Defender's separate durability boost");
        PlayCard(game, owner, PlayToHand(owner, "NEW1_024"));
        Check(HasAttachment(weapon, "NEW1_024o") && weapon.AttackDamage == weapon.Card.ATK + 2 &&
            weapon.Durability == weapon.Card[GameTag.DURABILITY] + 2, "Greenskin applies its separate +1/+1 to the equipped weapon");
        PlayCard(game, owner, PlayToHand(owner, "GVG_022"));
        Check(HasAttachment(weapon, "GVG_022a") && weapon.AttackDamage == weapon.Card.ATK + 5 &&
            owner.BoardZone.Interactable.Count(m => HasAttachment(m, "GVG_022b")) == 1, "Oil Combo buffs the weapon and exactly one friendly minion");
        Console.WriteLine("PASS M7 mechanic AT_029e AT_065e NEW1_024o GVG_022a GVG_022b: source-specific weapon and Combo buffs");
    }

    private static void DelayedAndTemporarySpells()
    {
        var game = HeroFight("GILA_500h3", startingBoard: new[] { "CS2_182" }, p2Board: new[] { "CS2_200" });
        var owner = game.Player1;
        var enemy = owner.Opponent;
        var ally = owner.BoardZone.Single();
        var ogre = enemy.BoardZone.Single();
        PlayCard(game, owner, PlayToHand(owner, "CS2_073"), ally);
        Check(ally.AttackDamage == 6 && HasAttachment(ally, "CS2_073e"), "Cold Blood's unqualified branch uses its two-Attack attachment");
        PlayCard(game, owner, PlayToHand(owner, "CS2_073"), ally);
        Check(ally.AttackDamage == 10 && HasAttachment(ally, "CS2_073e2"), "Cold Blood's Combo uses the four-Attack attachment");
        PlayCard(game, owner, PlayToHand(owner, "CS2_008"), ally);
        PlayCard(game, owner, PlayToHand(owner, "CS2_104"), ally);
        Check(ally.AttackDamage == 13 && ally.Health == 7 && HasAttachment(ally, "CS2_104e"), "Rampage buffs the wounded ally");
        PlayCard(game, owner, PlayToHand(owner, "CS2_188"), ally);
        PlayCard(game, owner, PlayToHand(owner, "CS2_063"), ogre);
        Check(ally.AttackDamage == 15 && HasAttachment(ally, "CS2_188o") && HasAttachment(ogre, "CS2_063e"),
            "Abusive Sergeant and Corruption attach to the selected minions");
        Check(game.Process(EndTurnTask.Any(owner)) && ally.AttackDamage == 13 && !HasAttachment(ally, "CS2_188o") &&
            ogre.Zone == enemy.BoardZone, "the temporary Attack expires before Corruption");
        Check(game.Process(EndTurnTask.Any(enemy)) && ogre.Zone == enemy.GraveyardZone, "Corruption resolves at the caster's turn start");
        Console.WriteLine("PASS M7 mechanic CS2_073e CS2_073e2 CS2_104e CS2_188o CS2_063e: normal and Combo stats, delayed death and temporary Attack");
    }

    private static void GoblinsChooseOne()
    {
        foreach (int branch in new[] { 1, 2 })
        {
            var game = HeroFight("GILA_900h", p1Hand: new[] { "GVG_030", "GVG_032" });
            var owner = game.Player1;
            var enemy = owner.Opponent;
            var cub = (Minion)owner.HandZone.Single(c => c.Card.Id == "GVG_030");
            var tender = owner.HandZone.Single(c => c.Card.Id == "GVG_032");
            Check(cub.ChooseOnePlayables.Select(c => c.Card.Id).SequenceEqual(new[] { "GVG_030a", "GVG_030b" }) &&
                tender.ChooseOnePlayables.Select(c => c.Card.Id).SequenceEqual(new[] { "GVG_032a", "GVG_032b" }),
                "both cards expose the two original Choose One identities in order");
            GiveMana(owner);
            Check(game.Process(PlayOptions(cub).First(p => p.ChooseOne == branch)) && cub.HasTaunt &&
                cub.AttackDamage == (branch == 1 ? 3 : 2) && cub.Health == (branch == 1 ? 2 : 3) &&
                HasAttachment(cub, branch == 1 ? "GVG_030ae" : "GVG_030be"), "the selected Cub option applies the matching attachment");
            owner.BaseMana = 5;
            owner.UsedMana = 0;
            var before = (owner.BaseMana, enemy.BaseMana, owner.DeckZone.Count, enemy.DeckZone.Count);
            Check(game.Process(PlayOptions(tender).First(p => p.ChooseOne == branch)), "Grove Tender accepts the requested option");
            var expected = branch == 1 ? (before.Item1 + 1, before.Item2 + 1, before.Item3, before.Item4)
                : (before.Item1, before.Item2, before.Item3 - 1, before.Item4 - 1);
            Check((owner.BaseMana, enemy.BaseMana, owner.DeckZone.Count, enemy.DeckZone.Count) == expected,
                "the selected Grove Tender branch changes both players' identical resource type");
        }
        Console.WriteLine("PASS M7 mechanic GVG_030a GVG_030ae GVG_030b GVG_030be GVG_032a GVG_032b: six exact option and attachment identities with observable outcomes");
    }

    private static void MimironFoundry()
    {
        var game = HeroFight("GILA_900h", startingBoard: new[] { "GVG_111", "GVG_103", "GILA_601" },
            p2Board: new[] { "GVG_103" }, playerHealth: 40);
        var owner = game.Player1;
        var enemy = owner.Opponent;
        Check(game.Process(EndTurnTask.Any(owner)) && game.Process(EndTurnTask.Any(enemy)) &&
            owner.BoardZone.Any(m => m.Card.Id == "GVG_111"), "an enemy Mech cannot complete the three friendly Mechs");
        var parts = owner.BoardZone.Interactable.ToList();
        var last = (Minion)PlayToHand(owner, "GVG_103");
        PlayCard(game, owner, last);
        parts.Add(last);
        Check(game.Process(EndTurnTask.Any(owner)) && game.Process(EndTurnTask.Any(enemy)), "reach Mimiron's next start");
        var machine = owner.BoardZone.Single(m => m.Card.Id == "GVG_111t");
        Check(parts.All(m => m.Zone == owner.GraveyardZone) && machine.HasCharge && machine[GameTag.MEGA_WINDFURY] == 1 &&
            owner.BoardZone.Any(m => m.Untouchable) && enemy.BoardZone.Single().Card.Id == "GVG_103",
            "the three friendly Mechs form V-07-TR-0N, leaving Cannon and the enemy Mech intact");
        for (int i = 0; i < 4; i++)
            Check(game.Process(MinionAttackTask.Any(owner, machine, enemy.Hero)), "the combined machine can attack four times immediately");
        Check(!owner.Options().Any(t => t.PlayerTaskType == PlayerTaskType.MINION_ATTACK && t.Source.Id == machine.Id),
            "the fifth attack is unavailable");
        Console.WriteLine("PASS M7 mechanic GVG_111t: exact combined token, friendly Mech threshold, Charge and four legal attacks");
    }

    private static void DeathrattleIdentity()
    {
        var game = HeroFight("GILA_500h3", startingBoard: new[] { "FP1_007" }, p2Board: new[] { "FP1_007", "GILA_601" });
        var owner = game.Player1;
        var egg = owner.BoardZone.Single();
        var raptor = (Minion)PlayToHand(owner, "LOE_019");
        GiveMana(owner);
        Check(PlayOptions(raptor).All(p => p.Target?.Id == egg.Id), "Raptor copies only an eligible friendly Deathrattle");
        PlayCard(game, owner, raptor, egg);
        Check(HasAttachment(raptor, "LOE_019e"), "the selected Deathrattle is represented by its explicit attachment");
        egg.Silence();
        raptor.Destroy();
        game.DeathProcessingAndAuraUpdate();
        Check(egg.Zone == owner.BoardZone && owner.BoardZone.Count(m => m.Card.Id == "FP1_007t") == 1,
            "Raptor retains its exact copied Deathrattle after the source loses it");
        Console.WriteLine("PASS M7 mechanic LOE_019e: original target filter, copied attachment and its separate Deathrattle lifetime");
    }
}
