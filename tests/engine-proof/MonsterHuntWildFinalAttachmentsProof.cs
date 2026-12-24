using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class MonsterHuntHeroesProof
{
    [GroupProof("monster-hunt-wild-final-attachments")]
    internal static void VerifyWildFinalAttachments()
    {
        var failures = new List<string>();
        foreach (Action proof in new Action[] { TribalBattlecries, MechBuffAttachments, SpellAndDamageAttachments,
            SecretAttachments, DeathAttachments, SpellCostWindows, AdjacencyAttachments })
        {
            try { proof(); }
            catch (Exception error) { failures.Add(proof.Method.Name + ": " + error.Message); }
        }
        Check(failures.Count == 0, string.Join("\n", failures));
    }

    private static void TribalBattlecries()
    {
        var game = HeroFight("GILA_400h", startingBoard: new[] { "CS2_120", "EX1_509", "GILA_601" },
            p2Board: new[] { "CS2_120", "CS2_146", "EX1_029", "FP1_007" });
        var owner = game.Player1;
        var enemy = owner.Opponent;
        var beast = owner.BoardZone[0];
        var tidecaller = owner.BoardZone[1];
        var unqualified = (Minion)PlayToHand(owner, "AT_032");
        PlayCard(game, owner, unqualified);
        Check(!HasAttachment(unqualified, "AT_032e"), "opposing Pirate does not qualify Shady Dealer");
        PlayCard(game, owner, PlayToHand(owner, "CS2_146"));
        var dealer = (Minion)PlayToHand(owner, "AT_032");
        PlayCard(game, owner, dealer);
        Check(dealer.AttackDamage == dealer.Card.ATK + 1 && dealer.Health == dealer.Card.Health + 1 && HasAttachment(dealer, "AT_032e"),
            "a friendly Pirate enables the Dealer's attachment");
        var wildwalker = PlayToHand(owner, "AT_040");
        GiveMana(owner);
        Check(PlayOptions(wildwalker).Select(p => p.Target?.Id).ToHashSet().SetEquals(new int?[] { beast.Id }),
            "Wildwalker only offers the friendly Beast");
        PlayCard(game, owner, wildwalker, beast);
        Check(beast.Health == 6 && HasAttachment(beast, "AT_040e"), "Wildwalker gives the friendly Beast three Health");
        var murloc = (Minion)PlayToHand(owner, "CS2_168");
        dealer.Destroy();
        game.DeathProcessingAndAuraUpdate();
        PlayCard(game, owner, murloc);
        Check(tidecaller.AttackDamage == tidecaller.Card.ATK + 1 && HasAttachment(tidecaller, "EX1_509e"),
            "the friendly Murloc applies Tidecaller's bonus");
        var everyfin = PlayToHand(owner, "LOE_113");
        Check(everyfin.Cost == everyfin.Card.Cost - 2, "the two friendly Murlocs discount Everyfin");
        PlayCard(game, owner, everyfin);
        Check(owner.BoardZone.Interactable.All(m => HasAttachment(m, "LOE_113e")) &&
            enemy.BoardZone.All(m => !HasAttachment(m, "LOE_113e")) && !HasAttachment(owner.BoardZone.Single(m => m.Untouchable), "LOE_113e"),
            "Everyfin attaches only to the ordinary friendly minions");
        var exorcist = (Minion)PlayToHand(owner, "GVG_097");
        unqualified.Destroy();
        game.DeathProcessingAndAuraUpdate();
        PlayCard(game, owner, exorcist);
        Check(exorcist.AttackDamage == exorcist.Card.ATK + 2 && exorcist.Health == exorcist.Card.Health + 2 &&
            exorcist.AppliedEnchantments.Count(e => e.Card.Id == "GVG_102e") == 2, "only the two opposing Deathrattles add to Exorcist");
        Console.WriteLine("PASS M7 mechanic AT_032e AT_040e EX1_509e LOE_113e GVG_102e: friendly tribal conditions, enemy Deathrattle count and exact recipients");
    }

    private static void MechBuffAttachments()
    {
        var game = HeroFight("GILA_900h", startingBoard: new[] { "GVG_103", "GILA_601" }, p2Board: new[] { "GVG_103" });
        var owner = game.Player1;
        var enemy = owner.Opponent;
        var machine = owner.BoardZone.First();
        int machineAttack = machine.AttackDamage;
        PlayCard(game, owner, PlayToHand(owner, "GVG_043"));
        Check(machine.AttackDamage == machineAttack + 1 && HasAttachment(machine, "GVG_043e"),
            "Glaivezooka chooses the only eligible ally rather than Cannon or the enemy Mech");
        PlayCard(game, owner, PlayToHand(owner, "GVG_104"));
        var wisp = (Minion)PlayToHand(owner, "CS2_231");
        PlayCard(game, owner, wisp);
        Check(wisp.AttackDamage == 3 && wisp.Health == 3 && HasAttachment(wisp, "GVG_104a"),
            "Hobgoblin buffs the newly played one-Attack minion");
        PlayCard(game, owner, PlayToHand(owner, "AT_096"), machine);
        PlayCard(game, owner, PlayToHand(owner, "GVG_083"), machine);
        var leaper = (Minion)PlayToHand(owner, "GVG_048");
        PlayCard(game, owner, leaper);
        Check(machine.Health == 7 && HasAttachment(machine, "GVG_069a") && HasAttachment(machine, "AT_096e") &&
            machine.AttackDamage == machineAttack + 4 && HasAttachment(machine, "GVG_048e") &&
            !HasAttachment(leaper, "GVG_048e") && !HasAttachment(wisp, "GVG_048e") &&
            !HasAttachment(enemy.BoardZone.Single(), "GVG_048e"),
            "the three Mech effects retain their exact attack, Health and recipient controls");

        var senseiGame = HeroFight("GILA_900h", startingBoard: new[] { "GVG_027", "GVG_103", "GILA_601" },
            p2Board: new[] { "GVG_103" });
        owner = senseiGame.Player1;
        var sensei = owner.BoardZone.First();
        machine = owner.BoardZone[1];
        Check(senseiGame.Process(EndTurnTask.Any(owner)) && HasAttachment(machine, "GVG_027e") &&
            machine.Health == machine.Card.Health + 2 && !HasAttachment(sensei, "GVG_027e") &&
            !HasAttachment(owner.Opponent.BoardZone.Single(), "GVG_027e"),
            "Sensei picks the other friendly Mech at end of turn");
        Console.WriteLine("PASS M7 mechanic GVG_043e GVG_104a AT_096e GVG_069a GVG_048e GVG_027e: weapon buff, played one-Attack trigger and Mech-only recipients");
    }

    private static void SpellAndDamageAttachments()
    {
        var game = HeroFight("GILA_900h", startingBoard: new[] { "GVG_049", "GVG_100", "GVG_067", "GVG_068" });
        var owner = game.Player1;
        var enemy = owner.Opponent;
        var beast = owner.BoardZone[0];
        var watcher = owner.BoardZone[1];
        var trogg = owner.BoardZone[2];
        var rockjaw = owner.BoardZone[3];
        for (int count = 1; count <= 2; count++)
        {
            PlayCard(game, owner, PlayToHand(owner, "CS2_008"), beast);
            Check(beast.AttackDamage == (beast.Card.ATK << count) && HasAttachment(beast, "GVG_049e"),
                "each real damage instance doubles the current Attack");
        }
        PlayCard(game, owner, PlayToHand(owner, "CS2_008"), owner.Hero);
        Check(watcher.AttackDamage == watcher.Card.ATK + 2 && watcher.Health == watcher.Card.Health + 2 && HasAttachment(watcher, "GVG_100e") &&
            !HasAttachment(trogg, "GVG_067a") && !HasAttachment(rockjaw, "GVG_068a"),
            "friendly spell and hero damage activate only the appropriate Watcher");
        Check(game.Process(EndTurnTask.Any(owner)), "begin the opposing spell turn");
        PlayCard(game, enemy, PlayToHand(enemy, "CS2_008"), owner.Hero);
        Check(trogg.AttackDamage == trogg.Card.ATK + 1 && HasAttachment(trogg, "GVG_067a") &&
            rockjaw.AttackDamage == rockjaw.Card.ATK + 2 && HasAttachment(rockjaw, "GVG_068a") &&
            watcher.AttackDamage == watcher.Card.ATK + 2, "both Troggs respond to the opposing cast and Watcher ignores the off-turn damage");
        Console.WriteLine("PASS M7 mechanic GVG_049e GVG_100e GVG_067a GVG_068a: repeated Attack doubling, own-turn hero damage and opposing cast buffs");
    }

    private static void SecretAttachments()
    {
        var game = HeroFight("GILA_900h", startingBoard: new[] { "FP1_005", "EX1_080", "EX1_274", "GILA_601" });
        var owner = game.Player1;
        var enemy = owner.Opponent;
        var shade = owner.BoardZone[0];
        var keeper = owner.BoardZone[1];
        var arcanist = owner.BoardZone[2];
        var cannon = owner.BoardZone[3];
        int shadeHealth = shade.Health;
        PlayCard(game, owner, PlayToHand(owner, "AT_073"));
        Check(keeper.AttackDamage == keeper.Card.ATK + 1 && HasAttachment(keeper, "EX1_080o"), "Secretkeeper reacts to its own player's Secret");
        Check(game.Process(EndTurnTask.Any(owner)) && arcanist.AttackDamage == arcanist.Card.ATK + 2 && HasAttachment(arcanist, "EX1_274e") &&
            shade.Health == shadeHealth && !HasAttachment(shade, "AT_073e"), "friendly end and opposing start have separate effects");
        PlayCard(game, enemy, PlayToHand(enemy, "EX1_610"));
        Check(keeper.AttackDamage == keeper.Card.ATK + 2, "Secretkeeper also reacts to a Secret played by the opponent");
        Check(game.Process(EndTurnTask.Any(enemy)) && HasAttachment(shade, "FP1_005e") && HasAttachment(shade, "AT_073e") &&
            shade.Health == shadeHealth + 2 && !HasAttachment(cannon, "AT_073e") && owner.SecretZone.IsEmpty,
            "the next friendly start applies Shade's own stats and Competitive Spirit's separate board buff");
        Console.WriteLine("PASS M7 mechanic FP1_005e EX1_080o EX1_274e AT_073e: both players' Secret plays, end-step Secret check, friendly start and Cannon exclusion");
    }

    private static void DeathAttachments()
    {
        var game = HeroFight("GILA_900h", startingBoard: new[] { "CS2_120", "FP1_023" }, p2Board: new[] { "GILA_601" });
        var owner = game.Player1;
        var enemy = owner.Opponent;
        var beast = owner.BoardZone.First();
        var cultist = owner.BoardZone.Last();
        PlayCard(game, owner, PlayToHand(owner, "FP1_020"));
        Check(game.Process(EndTurnTask.Any(owner)), "arm Avenge for the opposing turn");
        PlayCard(game, enemy, PlayToHand(enemy, "EX1_309"), cultist);
        Check(beast.Health == beast.Card.Health + 5 && beast.AttackDamage == beast.Card.ATK + 3 &&
            HasAttachment(beast, "FP1_023e") && HasAttachment(beast, "FP1_020e"),
            "the same death applies the distinct Cultist and Avenge enchantments to the only survivor");

        var boards = HeroFight("GILA_900h", startingBoard: new[] { "CS2_182", "CS2_120", "GILA_601" });
        owner = boards.Player1;
        var yeti = owner.BoardZone[0];
        beast = owner.BoardZone[1];
        PlayCard(boards, owner, PlayToHand(owner, "CS2_008"), yeti);
        var terror = (Minion)PlayToHand(owner, "EX1_304");
        PlayCard(boards, owner, terror, position: 1);
        Check(yeti.Zone == owner.GraveyardZone && beast.Zone == owner.GraveyardZone && HasAttachment(terror, "EX1_304e") &&
            terror.AttackDamage == terror.Card.ATK + 6 && terror.Health == terror.Card.Health + 7 &&
            owner.BoardZone.Any(m => m.Untouchable), "Void Terror consumes both physical neighbors and takes their actual stats");
        Console.WriteLine("PASS M7 mechanic FP1_020e FP1_023e EX1_304e: separate death reactions and a wounded adjacent sacrifice's exact stats");
    }

    private static void SpellCostWindows()
    {
        var game = HeroFight("GILA_400h", wildPool: true);
        var owner = game.Player1;
        var enemy = owner.Opponent;
        var blast = PlayToHand(enemy, "CS2_029");
        PlayCard(game, owner, PlayToHand(owner, "FP1_030"));
        PlayCard(game, owner, PlayToHand(owner, "AT_061"));
        var original = owner.HandZone.ToArray();
        PlayCard(game, owner, PlayToHand(owner, "GAME_005"));
        var generated = owner.HandZone.Except(original).Single();
        Check(owner.AppliedEnchantments.Any(e => e.Card.Id == "AT_061e") && generated.Card.Collectible &&
            (generated.Card.Class == CardClass.HUNTER ||
              Cards.RandomPool(game, PoolDestination.Hand, generated).InClass(generated.Card, CardClass.HUNTER)),
            "Lock and Load's controller attachment grants one collectible Hunter card for each later friendly spell");
        Check(game.Process(EndTurnTask.Any(owner)) && owner.AppliedEnchantments.All(e => e.Card.Id != "AT_061e") &&
            enemy.AppliedEnchantments.Any(e => e.Card.Id == "FP1_030e") && blast.Cost == blast.Card.Cost + 5,
            "one attachment expires as Loatheb's opposing spell cost remains active");
        Check(game.Process(EndTurnTask.Any(enemy)) && blast.Cost == blast.Card.Cost &&
            enemy.AppliedEnchantments.All(e => e.Card.Id != "FP1_030e"), "Loatheb's enchantment expires at the opposing end");
        Console.WriteLine("PASS M7 mechanic AT_061e FP1_030e: typed Hunter generation, one-turn source lifecycle and Loatheb's cost surcharge");
    }

    private static void AdjacencyAttachments()
    {
        var game = HeroFight("GILA_900h", startingBoard: new[] { "CS2_182", "EX1_162", "GILA_601", "CS2_120" },
            p2Board: new[] { "CS2_182" });
        var owner = game.Player1;
        var enemy = owner.Opponent;
        var yeti = owner.BoardZone[0];
        var beast = owner.BoardZone.Last();
        var opposing = enemy.BoardZone.Single();
        Check(yeti.AttackDamage == 5 && HasAttachment(yeti, "EX1_162o") && !HasAttachment(beast, "EX1_162o") &&
            !HasAttachment(owner.BoardZone.Single(m => m.Untouchable), "EX1_162o"), "Dire Wolf only applies to eligible physical neighbors");
        PlayCard(game, owner, PlayToHand(owner, "EX1_046"), opposing);
        PlayCard(game, owner, PlayToHand(owner, "AT_069"), opposing);
        Check(opposing.AttackDamage == 6 && opposing.HasTaunt && HasAttachment(opposing, "EX1_046e") && HasAttachment(opposing, "AT_069e"),
            "both Battlecries may attach to an ordinary opposing minion");
        Check(game.Process(EndTurnTask.Any(owner)) && opposing.AttackDamage == 4 && opposing.HasTaunt &&
            !HasAttachment(opposing, "EX1_046e") && HasAttachment(opposing, "AT_069e"), "only the temporary Attack expires");
        var full = HeroFight("GILA_900h", startingBoard: Enumerable.Repeat("CS2_231", 6).ToArray());
        var seeker = (Minion)PlayToHand(full.Player1, "LOE_116");
        PlayCard(full, full.Player1, seeker);
        Check(HasAttachment(seeker, "LOE_009e") && seeker.AttackDamage == 5 && seeker.Health == 5,
            "Reliquary Seeker is the source of the Sinister Power enchantment when six ordinary allies are present");
        Console.WriteLine("PASS M7 mechanic EX1_162o EX1_046e AT_069e LOE_009e: physical adjacency, temporary Attack, persistent Taunt and six-ally Battlecry");
    }
}
