using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class MonsterHuntHeroesProof
{
    [GroupProof("monster-hunt-wild-conditions")]
    internal static void VerifyWildCardConditions()
    {
        WeaponSpells();
        TargetedSpells();
        ResurrectionSpells();
        GiantCosts();
    }

    private static void WeaponSpells()
    {
        foreach (string id in new[] { "CS2_074", "CS2_233", "ICC_221", "ICC_233", "UNG_823" })
        {
            var game = HeroFight("GILA_500h3", p1Hand: new[] { id }, startingBoard: new[] { "CS2_182" },
                p2Board: new[] { "GILA_601", "CS2_182" });
            var owner = game.Player1;
            var spell = owner.HandZone.Single(c => c.Card.Id == id);
            var enemy = owner.Opponent.BoardZone.Last();
            GiveMana(owner);
            Check(PlayOptions(spell).Length == 0, id + " is unavailable without an equipped weapon");
            var weapon = (Weapon)Entity.FromCard(owner, Cards.FromId("CS2_106"));
            owner.Hero.AddWeapon(weapon);
            owner.Hero.Damage = 6;
            PlayCard(game, owner, spell, id == "ICC_233" ? enemy : null);
            switch (id)
            {
                case "CS2_074":
                    Check(weapon.AttackDamage == 5 && weapon.Durability == 2, "Deadly Poison adds two Attack");
                    break;
                case "CS2_233":
                    Check(owner.Hero.Weapon == null && enemy.Damage == 3 && owner.BoardZone.Single().Damage == 0 &&
                        owner.Opponent.BoardZone.First().Damage == 0 && owner.Opponent.Hero.Damage == 0,
                        "Blade Flurry spends the weapon and hits eligible enemy minions only");
                    break;
                case "ICC_221":
                    Check(HasAttachment(weapon, "ICC_221e") && game.Process(HeroAttackTask.Any(owner, owner.Opponent.Hero)) && owner.Hero.Damage == 3 &&
                        owner.Opponent.Hero.Damage == 3, "Leeching Poison heals from weapon damage");
                    Check(game.Process(EndTurnTask.Any(owner)) && !weapon.HasLifeSteal && !HasAttachment(weapon, "ICC_221e"),
                        "Leeching Poison expires at end of turn");
                    break;
                case "ICC_233":
                    Check(enemy.Damage == 3 && owner.Hero.Damage == 6 && owner.Hero.Weapon == null && weapon.Zone == owner.HandZone,
                        "Doomerang throws the weapon for its damage and returns it to hand");
                    break;
                case "UNG_823":
                    Check(HasAttachment(weapon, "UNG_823e") && game.Process(HeroAttackTask.Any(owner, enemy)) && enemy.Zone == owner.Opponent.GraveyardZone &&
                        owner.Opponent.BoardZone.Single().Card.Id == "GILA_601", "Envenom Weapon kills a minion with more Health than the weapon's Attack");
                    break;
            }
        }
        Console.WriteLine("PASS M7 mechanic CS2_074 CS2_233 ICC_221 ICC_221e ICC_233 UNG_823 UNG_823e: weapon conditions, damage, healing, and hand return");
    }

    private static void TargetedSpells()
    {
        var game = HeroFight("GILA_400h", p1Hand: new[] { "EX1_549", "EX1_622" },
            startingBoard: new[] { "CS2_171", "CS2_182" }, p2Board: new[] { "CS2_200", "CS2_171" });
        var owner = game.Player1;
        GiveMana(owner);
        var beast = owner.BoardZone.First();
        var wrath = owner.HandZone.Single(c => c.Card.Id == "EX1_549");
        Check(PlayOptions(wrath).Single().Target.Id == beast.Id, "Bestial Wrath only targets the friendly Beast");
        PlayCard(game, owner, wrath, beast);
        Check(beast.AttackDamage == 3 && beast.IsImmune && HasAttachment(beast, "EX1_549o"), "Bestial Wrath grants +2 Attack and Immune");
        var word = owner.HandZone.Single(c => c.Card.Id == "EX1_622");
        var ogre = owner.Opponent.BoardZone.First();
        Check(PlayOptions(word).Single().Target.Id == ogre.Id, "Shadow Word: Death excludes lower-Attack minions on both sides");
        PlayCard(game, owner, word, ogre);
        Check(ogre.Zone == owner.Opponent.GraveyardZone, "Shadow Word: Death destroys its qualifying target");
        Check(game.Process(EndTurnTask.Any(owner)) && beast.AttackDamage == 1 && !beast.IsImmune,
            "Bestial Wrath's temporary effects expire at end of turn");
        Console.WriteLine("PASS M7 mechanic EX1_549 EX1_549o EX1_622: target exclusions, destruction, and temporary immunity");
    }

    private static void ResurrectionSpells()
    {
        var game = HeroFight("GILA_400h", p1Hand: new[] { "BRM_017", "LOOT_187" },
            startingBoard: new[] { "CS2_182", "EX1_029", "EX1_096" }, p2Board: new[] { "FP1_007" });
        var owner = game.Player1;
        GiveMana(owner);
        var resurrect = owner.HandZone.Single(c => c.Card.Id == "BRM_017");
        var twilight = owner.HandZone.Single(c => c.Card.Id == "LOOT_187");
        Check(PlayOptions(resurrect).Length == 0 && PlayOptions(twilight).Length == 0,
            "the two resurrection spells require friendly deaths");
        owner.BoardZone.First().Destroy();
        game.DeathProcessingAndAuraUpdate();
        PlayCard(game, owner, resurrect);
        Check(owner.BoardZone.Last().Card.Id == "CS2_182" && owner.BoardZone.Last().Health == 5,
            "Resurrect summons the one friendly casualty at its printed stats");
        foreach (var minion in owner.BoardZone.Concat(owner.Opponent.BoardZone).ToArray()) minion.Destroy();
        game.DeathProcessingAndAuraUpdate();
        PlayCard(game, owner, twilight);
        Check(owner.BoardZone.Select(c => c.Card.Id).OrderBy(id => id).SequenceEqual(new[] { "EX1_029", "EX1_096" }) &&
            owner.BoardZone.All(c => c.AttackDamage == 1 && c.Health == 1 && HasAttachment(c, "LOOT_187e")),
            "Twilight's Call summons 1/1 copies of the friendly Deathrattles and excludes enemy and non-Deathrattle deaths");
        Console.WriteLine("PASS M7 mechanic BRM_017 LOOT_187 LOOT_187e: friendly casualties, Deathrattle eligibility, and fresh summons");
    }

    private static void GiantCosts()
    {
        var game = HeroFight("GILA_900h", p1Hand: new[] { "EX1_620", "KAR_711", "CS2_029" }, playerHealth: 45);
        var owner = game.Player1;
        var molten = owner.HandZone.Single(c => c.Card.Id == "EX1_620");
        var arcane = owner.HandZone.Single(c => c.Card.Id == "KAR_711");
        Check(molten.Cost == molten.Card.Cost && arcane.Cost == arcane.Card.Cost, "both Giants start at printed cost");
        owner.Hero.Damage = 7;
        game.AuraUpdate();
        Check(molten.Cost == molten.Card.Cost - 7 && arcane.Cost == arcane.Card.Cost,
            "only Molten Giant discounts based on Health lost");
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "CS2_029"), owner.Opponent.Hero);
        Check(molten.Cost == molten.Card.Cost - 7 && arcane.Cost == arcane.Card.Cost - 1,
            "only Arcane Giant discounts when its owner casts a spell");
        owner.Hero.Damage = 0;
        game.AuraUpdate();
        Check(molten.Cost == molten.Card.Cost && arcane.Cost == arcane.Card.Cost - 1,
            "healing removes the damage discount without affecting the cast count");
        Console.WriteLine("PASS M7 mechanic EX1_620 KAR_711: Giants track damage and spells independently");
    }

    private static PlayerTask[] PlayOptions(IPlayable spell) => spell.Controller.Options()
        .Where(task => task.PlayerTaskType == PlayerTaskType.PLAY_CARD && task.Source.Id == spell.Id).ToArray();
}
