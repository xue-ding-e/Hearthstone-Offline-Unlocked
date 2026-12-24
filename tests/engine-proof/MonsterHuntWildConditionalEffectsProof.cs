using SabberStoneCore.Enums;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class MonsterHuntHeroesProof
{
    [GroupProof("monster-hunt-wild-conditional-effects")]
    internal static void VerifyWildConditionalEffects()
    {
        var failures = new List<string>();
        foreach (Action proof in new Action[] { AttackHealthSwitches, BuccaneerWeaponThreshold, ProwlerSolitude,
            SacrificeAndCarrionDrake, DamageMissiles, InfestationResources, SpareParts, ExplorersHatOwnership })
        {
            try { proof(); }
            catch (Exception error) { failures.Add(proof.Method.Name + ": " + error.Message); }
        }
        Check(failures.Count == 0, string.Join("\n", failures));
    }

    private static void AttackHealthSwitches()
    {
        foreach (var (card, enchant) in new[] { ("CFM_063", "CFM_063e"), ("EX1_059", "EX1_059e"), ("PART_006", "PART_006a") })
        {
            var game = HeroFight("GILA_900h", p2Board: new[] { "CS2_182", "FP1_007", "GILA_601" });
            var owner = game.Player1;
            var enemy = owner.Opponent;
            var yeti = enemy.BoardZone[0];
            var egg = enemy.BoardZone[1];
            var cannon = enemy.BoardZone[2];
            PlayCard(game, owner, PlayToHand(owner, "CS2_008"), yeti);
            Check(yeti.Health == 4, "Moonfire wounds the Yeti before the swap");
            PlayCard(game, owner, PlayToHand(owner, "CS2_008"), yeti);
            PlayCard(game, owner, PlayToHand(owner, card), yeti);
            Check(yeti.AttackDamage == 3 && yeti.Health == 4 && yeti.BaseHealth == 4 && HasAttachment(yeti, enchant),
                card + " uses current Health, sets maximum Health from old Attack and exposes the swap attachment");
            PlayCard(game, owner, PlayToHand(owner, card), egg);
            Check(egg.Zone == enemy.GraveyardZone && enemy.BoardZone.Any(m => m.Card.Id == "FP1_007t") && cannon.Damage == 0,
                card + " sends a zero-Attack egg to death processing and leaves the other actors alone");
            Console.WriteLine($"PASS M7 mechanic {card} {enchant}: wounded stat swap, native attachment, and zero-Attack deathrattle");
        }
    }

    private static void BuccaneerWeaponThreshold()
    {
        var game = HeroFight("GILA_500h3");
        var owner = game.Player1;
        var noWeapon = (Minion)PlayToHand(owner, "CFM_342");
        PlayCard(game, owner, noWeapon);
        PlayCard(game, owner, PlayToHand(owner, "CS2_080"));
        var below = (Minion)PlayToHand(owner, "CFM_342");
        PlayCard(game, owner, below);
        Check(owner.Hero.Weapon.AttackDamage == 2 && noWeapon.Health == noWeapon.Card.Health &&
            below.AttackDamage == below.Card.ATK && !HasAttachment(below, "CFM_342e"),
            "no weapon and a two-Attack weapon leave Luckydo unbuffed");
        PlayCard(game, owner, PlayToHand(owner, "GVG_023"));
        var boosted = (Minion)PlayToHand(owner, "CFM_342");
        PlayCard(game, owner, boosted);
        Check(owner.Hero.Weapon.AttackDamage == 3 && HasAttachment(owner.Hero.Weapon, "GVG_023a") &&
            boosted.AttackDamage == boosted.Card.ATK + 4 &&
            boosted.Health == boosted.Card.Health + 4 && HasAttachment(boosted, "CFM_342e"),
            "Auto-Barber gives the weapon three Attack and qualifies it");
        Console.WriteLine("PASS M7 mechanic CFM_342 CFM_342e GVG_023a: no weapon and low-Attack controls, then Auto-Barber makes the weapon reach the exact threshold");
    }

    private static void ProwlerSolitude()
    {
        foreach (var (enemyBoard, expectedBuff) in new[] {
            (Array.Empty<string>(), true), (new[] { "GILA_601" }, true), (new[] { "CS2_182" }, false)
        })
        {
            var game = HeroFight("GILA_900h", startingBoard: new[] { "GILA_601" }, p2Board: enemyBoard);
            var owner = game.Player1;
            var prowler = (Minion)PlayToHand(owner, "GIL_624");
            PlayCard(game, owner, prowler);
            int bonus = expectedBuff ? 3 : 0;
            Check(prowler.AttackDamage == prowler.Card.ATK + bonus && prowler.Health == prowler.Card.Health + bonus &&
                HasAttachment(prowler, "GIL_624e") == expectedBuff,
                "Prowler counts other interactable minions on both sides, excluding Cannons");
        }
        Console.WriteLine("PASS M7 mechanic GIL_624 GIL_624e: sole-minion bonus, opposing-minion control and Cannons on both sides");
    }

    private static void SacrificeAndCarrionDrake()
    {
        var game = HeroFight("GILA_900h", startingBoard: new[] { "GILA_601", "CS2_231" },
            p2Board: new[] { "CS2_182", "GILA_601" });
        var owner = game.Player1;
        var enemy = owner.Opponent;
        var first = (Minion)PlayToHand(owner, "GIL_905");
        PlayCard(game, owner, first);
        Check(first[GameTag.POISONOUS] == 0, "Carrion Drake has no Poisonous before a death");
        var sacrifice = PlayToHand(owner, "ICC_469");
        var ally = owner.BoardZone.Single(m => m.Card.Id == "CS2_231");
        var victim = enemy.BoardZone.Single(m => m.Card.Id == "CS2_182");
        GiveMana(owner);
        Check(PlayOptions(sacrifice).Select(p => p.Target.Id).ToHashSet().SetEquals(new[] { ally.Id, first.Id }),
            "only the two interactable friendly minions are valid sacrifice targets");
        PlayCard(game, owner, sacrifice, ally);
        Check(ally.Zone == owner.GraveyardZone && victim.Zone == enemy.GraveyardZone &&
            owner.BoardZone.Any(m => m.Untouchable) && enemy.BoardZone.Single().Untouchable,
            "sacrifice destroys its selected ally and the only eligible opposing minion");
        var drake = (Minion)PlayToHand(owner, "GIL_905");
        PlayCard(game, owner, drake);
        Check(drake[GameTag.POISONOUS] == 1 && HasAttachment(drake, "GIL_905e"),
            "the same-turn death grants Carrion Drake its Poisonous attachment");
        Check(game.Process(EndTurnTask.Any(owner)) && game.Process(EndTurnTask.Any(enemy)), "begin a turn without deaths");
        var later = (Minion)PlayToHand(owner, "GIL_905");
        PlayCard(game, owner, later);
        Check(later[GameTag.POISONOUS] == 0 && drake[GameTag.POISONOUS] == 1, "the death condition resets and the granted keyword remains");
        Console.WriteLine("PASS M7 mechanic ICC_469 GIL_905 GIL_905e: legal friendly target, opposing destruction, Cannon controls, and same-turn death tracking");
    }

    private static void DamageMissiles()
    {
        var game = HeroFight("GILA_900h", startingBoard: new[] { "CS2_142" }, p2Board: new[] { "GILA_601", "GVG_103" });
        var owner = game.Player1;
        var enemy = owner.Opponent;
        var cannon = enemy.BoardZone.Single(m => m.Untouchable);
        var opposingMech = enemy.BoardZone.Single(m => m.Card.Id == "GVG_103");
        PlayCard(game, owner, PlayToHand(owner, "GVG_004"));
        Check(enemy.Hero.Damage == 0 && opposingMech.Damage == 0, "an opposing Mech cannot activate Blastmage");
        PlayCard(game, owner, PlayToHand(owner, "GVG_103"));
        PlayCard(game, owner, PlayToHand(owner, "GIL_147"));
        Check(enemy.Hero.Damage + opposingMech.Damage == 6 && cannon.Damage == 0 &&
            owner.BoardZone.All(m => m.Damage == 0),
            "Cinderstorm distributes six one-damage missiles with one Spell Damage, excluding the Cannons and allies");
        int previous = enemy.Hero.Damage + opposingMech.Damage;
        PlayCard(game, owner, PlayToHand(owner, "GVG_004"));
        Check(enemy.Hero.Damage + opposingMech.Damage == previous + 4 && cannon.Damage == 0,
            "friendly Mech enables exactly four unscaled Blastmage missiles");
        Console.WriteLine("PASS M7 mechanic GIL_147 GVG_004: damage distribution, Spell Damage, opposing-Mech control, and Cannon exclusion");
    }

    private static void InfestationResources()
    {
        foreach (int fixtures in new[] { 5, 6 })
        {
            var game = HeroFight("GILA_900h", startingBoard: new[] { "CS2_142" }.Concat(Enumerable.Repeat("GILA_601", fixtures)).ToArray());
            var owner = game.Player1;
            var enemy = owner.Opponent;
            var deck = owner.DeckZone.Count;
            var hand = owner.HandZone.Count;
            PlayCard(game, owner, PlayToHand(owner, "ICC_085"), enemy.Hero);
            Check(enemy.Hero.Damage == 6 && owner.Hero.Armor == 5 && owner.DeckZone.Count == deck - 5 &&
                owner.HandZone.Count == hand + 5 && owner.BoardZone.IsFull,
                "Infestation deals Spell Damage, gains five Armor, and draws five even when the board is full");
            var ghoul = owner.BoardZone.SingleOrDefault(m => m.Card.Id == "ICC_085t");
            Check(fixtures == 6 ? ghoul == null : ghoul != null && ghoul.AttackDamage == 5 && ghoul.Health == 5,
                "Infestation summons its exact 5/5 Ghoul only when a board slot exists");
        }
        Console.WriteLine("PASS M7 mechanic ICC_085 ICC_085t: damage, armor, five draws and conditional 5/5 summon at seven slots");
    }

    private static void SpareParts()
    {
        var game = HeroFight("GILA_900h", startingBoard: new[] { "CS2_182" }, p2Board: new[] { "CS2_182", "GILA_601" });
        var owner = game.Player1;
        var enemy = owner.Opponent;
        var friend = owner.BoardZone.Single();
        var opposing = enemy.BoardZone.Single(m => m.Card.Id == "CS2_182");
        PlayCard(game, owner, PlayToHand(owner, "PART_001"), opposing);
        PlayCard(game, owner, PlayToHand(owner, "PART_007"), friend);
        PlayCard(game, owner, PlayToHand(owner, "PART_003"), opposing);
        var cloak = PlayToHand(owner, "PART_004");
        GiveMana(owner);
        Check(PlayOptions(cloak).Select(p => p.Target.Id).SequenceEqual(new[] { friend.Id }), "Cloakfield accepts only friendly minions");
        PlayCard(game, owner, cloak, friend);
        Check(opposing.Health == 6 && opposing.HasTaunt && friend.AttackDamage == 5 && friend.HasStealth &&
            HasAttachment(opposing, "PART_001e") && HasAttachment(friend, "PART_007e") && HasAttachment(friend, "PART_004e"),
            "the parts grant one Health, one Attack, Taunt and temporary Stealth under their target rules");
        Check(game.Process(EndTurnTask.Any(owner)) && friend.HasStealth &&
            game.Process(EndTurnTask.Any(enemy)) && !friend.HasStealth &&
            friend.AttackDamage == 5 && opposing.Health == 6 && opposing.HasTaunt,
            "only Cloakfield expires at the beginning of the owner's next turn");
        Console.WriteLine("PASS M7 mechanic PART_001 PART_001e PART_003 PART_004 PART_004e PART_007 PART_007e: stats, Taunt, friendly target restriction and Stealth expiry");
    }

    private static void ExplorersHatOwnership()
    {
        var game = HeroFight("GILA_400h", p2Board: new[] { "CS2_182", "CS2_182" });
        var owner = game.Player1;
        var enemy = owner.Opponent;
        var marked = enemy.BoardZone[0];
        var silenced = enemy.BoardZone[1];
        PlayCard(game, owner, PlayToHand(owner, "LOE_105"), marked);
        PlayCard(game, owner, PlayToHand(owner, "LOE_105"), silenced);
        Check(marked.AttackDamage == 5 && marked.Health == 6 && HasAttachment(marked, "LOE_105e"),
            "the Hat grants its attachment and +1/+1 to the actual recipient");
        silenced.Silence();
        marked.Destroy();
        silenced.Destroy();
        game.DeathProcessingAndAuraUpdate();
        Check(owner.HandZone.All(c => c.Card.Id != "LOE_105") && enemy.HandZone.Count(c => c.Card.Id == "LOE_105") == 1,
            "only the unsilenced enemy minion grants a Hat to its controller");
        Console.WriteLine("PASS M7 mechanic LOE_105 LOE_105e: +1/+1, enemy deathrattle ownership, and Silence control");
    }
}
