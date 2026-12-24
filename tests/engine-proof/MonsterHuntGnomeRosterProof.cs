using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class MonsterHuntHeroesProof
{
    [GroupProof("monster-hunt-gnome-roster")]
    internal static void VerifyGnomeRoster()
    {
        var failures = new List<string>();
        foreach (Action proof in new Action[] { GnomeAuras, GnomeBattlecries, GnomeDeathrattles, GnomeRitual })
        {
            try { proof(); }
            catch (Exception error) { failures.Add(proof.Method.Name + ": " + error.Message); }
        }
        Check(failures.Count == 0, string.Join("\n", failures));
    }

    private static void GnomeAuras()
    {
        var game = HeroFight("GILA_600h", startingBoard: new[] { "CFM_325", "EX1_076", "EX1_582" });
        var owner = game.Player1;
        var enemy = owner.Opponent;
        var pirate = owner.BoardZone[0];
        var mage = owner.BoardZone[2];
        var minion = PlayToHand(owner, "CS2_182");
        var spell = PlayToHand(owner, "CS2_029");
        game.AuraUpdate();
        Check(minion.Cost == minion.Card.Cost - 1 && spell.Cost == spell.Card.Cost &&
            pirate.AttackDamage == pirate.Card.ATK && pirate.Power.InfoCardId == "CFM_325e",
            $"Pint-Sized Summoner discounts only minions and Equipped describes Buccaneer's dormant bonus (minion {minion.Cost}, spell {spell.Cost}, Attack {pirate.AttackDamage}, aura {pirate.Power.InfoCardId})");
        PlayCard(game, owner, PlayToHand(owner, "CS2_106"));
        Check(pirate.AttackDamage == pirate.Card.ATK + 2 && minion.Cost == minion.Card.Cost - 1,
            "equipping the weapon gives Buccaneer two Attack and keeps the unspent minion discount");
        PlayCard(game, owner, spell, enemy.Hero);
        Check(enemy.Hero.Damage == 7, "Dalaran Mage adds one Spell Damage");
        PlayCard(game, owner, minion);
        var next = PlayToHand(owner, "CS2_182");
        game.AuraUpdate();
        Check(next.Cost == next.Card.Cost, "the second minion of the turn has normal cost");
        owner.Hero.Weapon.Destroy();
        mage.Silence();
        game.DeathProcessingAndAuraUpdate();
        Check(pirate.AttackDamage == pirate.Card.ATK && owner.CurrentSpellPower == 0,
            "weapon loss and Silence remove their respective bonuses");
        Check(game.Process(EndTurnTask.Any(owner)) && game.Process(EndTurnTask.Any(enemy)) &&
            next.Cost == next.Card.Cost - 1, "the first-minion discount returns for the next turn");
        VerifySharedMinion("GVG_070", Array.Empty<GameTag>());
        Console.WriteLine("PASS M7 mechanic CFM_325 CFM_325e EX1_076 EX1_582 GVG_070: weapon and first-minion auras, Spell Damage, and Salty Dog's printed body and attacks");
    }

    private static void GnomeBattlecries()
    {
        var game = HeroFight("GILA_600h", startingBoard: new[] { "GILA_601" });
        var owner = game.Player1;
        owner.Hero.Damage = 4;
        PlayCard(game, owner, PlayToHand(owner, "CFM_659"), owner.Hero, position: 1);
        Check(owner.Hero.Damage == 2, "Gadgetzan Socialite restores two Health to the selected hero");
        PlayCard(game, owner, PlayToHand(owner, "EX1_025"), position: 1);
        PlayCard(game, owner, PlayToHand(owner, "KAR_710"), position: 1);
        var board = owner.BoardZone.ToArray();
        Check(board.Select(m => m.Card.Id).SequenceEqual(new[] { "GILA_601", "KAR_710", "KAR_710m", "EX1_025", "EX1_025t", "CFM_659" }) &&
            board[2].HasTaunt && board[2].AttackDamage == 0 && board[2].Health == 5 &&
            board[4].Card.IsRace(Race.MECHANICAL) && board[4].AttackDamage == 2 && board[4].Health == 1,
            "Arcanosmith and Dragonling Mechanic each create the exact token immediately to their right. Board: " +
            string.Join(", ", board.Select(m => $"{m.Card.Id} {m.AttackDamage}/{m.Health} Taunt={m.HasTaunt}")));
        var before = owner.HandZone.ToArray();
        PlayCard(game, owner, PlayToHand(owner, "GIL_549"));
        var legend = owner.HandZone.Except(before).Single();
        Check(legend.Card.Type == CardType.MINION && legend.Card.Collectible && legend.Card.Rarity == Rarity.LEGENDARY &&
            LegacyGenerationV1.Get("PastLegendary").Any(c => c.Id == legend.Card.Id),
            "Toki adds a collectible Legendary minion from the dedicated past pool");
        Console.WriteLine("PASS M7 mechanic CFM_659 EX1_025 EX1_025t KAR_710 KAR_710m GIL_549: targeted healing, named right-side summons and the past Legendary pool");
    }

    private static void GnomeDeathrattles()
    {
        var game = HeroFight("GILA_600h", startingBoard: new[] { "CFM_341", "OG_323", "CS2_182" },
            p2Board: new[] { "CS2_182", "GILA_601" });
        var owner = game.Player1;
        var enemy = owner.Opponent;
        var sally = owner.BoardZone[0];
        var hoarder = owner.BoardZone[1];
        var other = enemy.BoardZone[0];
        PlayCard(game, owner, PlayToHand(owner, "PART_007"), sally);
        int deck = owner.DeckZone.Count;
        sally.Destroy();
        hoarder.Destroy();
        game.DeathProcessingAndAuraUpdate();
        Check(other.Damage == 2 && enemy.Hero.Damage == 0 && enemy.BoardZone[1].Damage == 0 &&
            owner.BoardZone.Single().Damage == 0, "Sally deals her buffed Attack only to eligible enemy minions");
        Check(owner.DeckZone.Count == deck - 1 && hoarder.Zone == owner.GraveyardZone,
            "Polluted Hoarder's Deathrattle draws one card for its controller");
        Console.WriteLine("PASS M7 mechanic CFM_341 OG_323: Attack-based opposing minion damage and controller draw on death");
    }

    private static void GnomeRitual()
    {
        var game = HeroFight("GILA_600h", startingBoard: new[] { "OG_286", "OG_302", "CS2_231" },
            p2Board: new[] { "GILA_601", "CS2_231" });
        var owner = game.Player1;
        var enemy = owner.Opponent;
        var cthun = (Minion)PlayToHand(owner, "OG_280");
        int printedAttack = cthun.Card.ATK;
        PlayCard(game, owner, PlayToHand(owner, "CS2_008"), enemy.BoardZone.Last());
        Check(cthun.AttackDamage == printedAttack, "an opposing death does not trigger Usher of Souls");
        PlayCard(game, owner, PlayToHand(owner, "CS2_008"), owner.BoardZone.Last());
        Check(cthun.AttackDamage == printedAttack + 1, "a friendly death activates Usher");
        Check(game.Process(EndTurnTask.Any(owner)) && cthun.AttackDamage == printedAttack + 2 &&
            cthun.BaseHealth == cthun.Card.Health + 2, "Twilight Elder buffs the held C'Thun at the friendly end of turn");
        Check(game.Process(EndTurnTask.Any(enemy)) && cthun.AttackDamage == printedAttack + 2,
            "the opposing end of turn adds no buff");
        PlayCard(game, owner, cthun);
        Check(enemy.Hero.Damage == printedAttack + 2 && enemy.BoardZone.Single().Damage == 0,
            "C'Thun deals damage equal to its current Attack and excludes Cannon");
        Console.WriteLine("PASS M7 mechanic OG_286 OG_302 OG_280: friendly triggers, held buffs and exact Battlecry damage");
    }
}
