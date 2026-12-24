using SabberStoneCore.Enums;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class MonsterHuntHeroesProof
{
    [GroupProof("monster-hunt-wild-auras")]
    internal static void VerifyWildAuras()
    {
        var failures = new List<string>();
        foreach (Action proof in new Action[] { BoardStatAuras, BoardChargeAura, AdjacentAttackAura })
        {
            try { proof(); }
            catch (Exception error) { failures.Add(proof.Method.Name + ": " + error.Message); }
        }
        Check(failures.Count == 0, string.Join("\n", failures));
    }

    private static void BoardStatAuras()
    {
        foreach (var (id, aura, recipientId, attack, health, restricted) in new[] {
            ("DS1_175", "DS1_175o", "CS2_120", 1, 0, true),
            ("GIL_119", "GIL_119e", "UNG_809", 2, 0, true),
            ("NEW1_027", "NEW1_027e", "CS2_146", 1, 1, true),
            ("EX1_507", "EX1_507e", "CS2_168", 2, 0, true),
            ("CS2_222", "CS2_222o", "CS2_231", 1, 1, false),
            ("LOOT_136", "LOOT_136e", "CS2_231", 1, 0, false) })
        {
            var game = HeroFight("GILA_400h", p1Hand: new[] { id }, startingBoard: new[] { recipientId, "CS2_182", "GILA_601" },
                p2Board: new[] { recipientId }, wildPool: true);
            var player = game.Player1;
            var recipient = player.BoardZone.First();
            var yeti = player.BoardZone[1];
            var enemy = player.Opponent.BoardZone.Single();
            var cannon = player.BoardZone.Last();
            var source = (Minion)player.HandZone.Single(card => card.Card.Id == id);
            PlayCard(game, player, source);
            Check(recipient.AttackDamage == recipient.Card.ATK + attack && recipient.Health == recipient.Card.Health + health &&
                source.AttackDamage == source.Card.ATK && source.Health == source.Card.Health &&
                yeti.AttackDamage == yeti.Card.ATK + (restricted ? 0 : attack) && yeti.Health == yeti.Card.Health + (restricted ? 0 : health) &&
                cannon.Health == 3 && cannon.AttackDamage == 0 &&
                enemy.AttackDamage == enemy.Card.ATK && enemy.Health == enemy.Card.Health,
                id + " applies its continuous bonus to exactly the eligible friendly minions");
            if (id == "LOOT_136")
                Check(source[GameTag.STEALTH] == 1, "Sneaky Devil keeps its printed Stealth");
            source.Silence();
            game.AuraUpdate();
            Check(recipient.AttackDamage == recipient.Card.ATK && recipient.Health == recipient.Card.Health &&
                yeti.AttackDamage == yeti.Card.ATK && yeti.Health == yeti.Card.Health,
                id + " withdraws its aura from all recipients when Silenced");
            Console.WriteLine($"PASS M7 mechanic {id} {aura}: continuous allied bonus, source and enemy controls, Cannon exclusion, and Silence rollback");
        }
    }

    private static void BoardChargeAura()
    {
        var game = HeroFight("GILA_400h", p1Hand: new[] { "DS1_178", "CS2_120", "CS2_231" },
            p2Board: new[] { "CS2_120" }, wildPool: true);
        var player = game.Player1;
        var enemy = player.Opponent;
        var rhino = (Minion)player.HandZone.Single(card => card.Card.Id == "DS1_178");
        var beast = (Minion)player.HandZone.Single(card => card.Card.Id == "CS2_120");
        var wisp = (Minion)player.HandZone.Single(card => card.Card.Id == "CS2_231");
        PlayCard(game, player, rhino);
        PlayCard(game, player, beast);
        PlayCard(game, player, wisp);
        var attackers = player.Options().Where(option => option.PlayerTaskType == PlayerTaskType.MINION_ATTACK)
            .Select(option => option.Source.Id).ToHashSet();
        Check(attackers.SetEquals(new[] { rhino.Id, beast.Id }) && enemy.BoardZone.Single()[GameTag.CHARGE] == 0,
            "Rhino and a newly played allied Beast can attack immediately while other minions gain no Charge");
        rhino.Silence();
        game.AuraUpdate();
        Check(!player.Options().Any(option => option.PlayerTaskType == PlayerTaskType.MINION_ATTACK),
            "losing the Charge aura before the attack removes the immediate attack options");
        Console.WriteLine("PASS M7 mechanic DS1_178 DS1_178e: immediate self and allied Beast attacks, wrong tribe and side controls, and Silence rollback");
    }

    private static void AdjacentAttackAura()
    {
        var game = HeroFight("GILA_400h", p1Hand: new[] { "EX1_565" }, startingBoard: new[] { "CS2_182", "CS2_120", "GILA_601", "CS2_231" },
            p2Board: new[] { "CS2_182" }, wildPool: true);
        var player = game.Player1;
        var yeti = player.BoardZone[0];
        var croc = player.BoardZone[1];
        var cannon = player.BoardZone[2];
        var wisp = player.BoardZone[3];
        var totem = (Minion)player.HandZone.Single(card => card.Card.Id == "EX1_565");
        PlayCard(game, player, totem, position: 2);
        Check(croc.AttackDamage == 4 && cannon.AttackDamage == 0 && wisp.AttackDamage == 1 && yeti.AttackDamage == 4,
            "Flametongue buffs adjacent interactable slots while the Cannon blocks reach to the minion past it");
        croc.Destroy();
        game.DeathProcessingAndAuraUpdate();
        Check(yeti.AttackDamage == 6 && wisp.AttackDamage == 1 && player.Opponent.BoardZone.Single().AttackDamage == 4,
            "the bonus moves to the new physical neighbour after a death");
        totem.Silence();
        game.AuraUpdate();
        Check(yeti.AttackDamage == 4, "Silence withdraws the adjacent attack aura");
        Console.WriteLine("PASS M7 mechanic EX1_565 EX1_565o: physical neighbours around a Cannon, recalculation after death, and Silence");
    }
}
