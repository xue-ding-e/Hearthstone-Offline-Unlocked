using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class MonsterHuntHeroesProof
{
    [GroupProof("monster-hunt-wild-echo")]
    internal static void VerifyWildEcho()
    {
        var failures = new List<string>();
        foreach (Action proof in new Action[] { EchoCostAndExpiry, GlindaHandEcho, CurseOfWeakness, EchoMinions })
        {
            try { proof(); }
            catch (Exception error) { failures.Add(proof.Method.Name + ": " + error.Message); }
        }
        Check(failures.Count == 0, string.Join("\n", failures));
    }

    private static void EchoCostAndExpiry()
    {
        var game = HeroFight("GILA_500h3", loadout: new[] { "GILA_511" }, p1Hand: new[] { "GIL_145" },
            startingBoard: new[] { "CS2_182", "EX1_608" }, wildPool: true);
        var owner = game.Player1;
        var yeti = owner.BoardZone.Single(m => m.Card.Id == "CS2_182");
        var bells = owner.HandZone.Single(c => c.Card.Id == "GIL_145");
        Check(bells.Cost == 1 && bells[GameTag.GHOSTLY] == 0, "the Apprentice's reduction floors the original at one");
        PlayCard(game, owner, bells, yeti);
        var echo = owner.HandZone.Single(c => c.Card.Id == "GIL_145");
        Check(echo.Id != bells.Id && echo[GameTag.GHOSTLY] == 1 && echo.Cost == 1,
            "the ghostly copy independently keeps its one-mana floor");
        PlayCard(game, owner, echo, yeti);
        Check(yeti.AttackDamage == 6 && yeti.Health == 9 && owner.UsedMana == 1 &&
            yeti.AppliedEnchantments.Count(e => e.Card.Id == "GIL_145e") == 2, "two plays retain two buffs and the Echo spends one mana");
        int unused = owner.HandZone.Single(c => c.Card.Id == "GIL_145").Id;
        foreach (var resumed in new[] { game, Game.LoadSnapshot(game.SaveSnapshot()) })
        {
            Check(resumed.Process(EndTurnTask.Any(resumed.Player1)) &&
                resumed.IdEntityDic[unused].Zone == resumed.Player1.SetasideZone,
                "the unplayed Echo expires at end of turn after normal play or snapshot restore");
        }
        Console.WriteLine("PASS M7 mechanic GIL_145 GIL_145e: Echo actor identity, one-mana floor, stacking, and expiry through snapshot restore");

        var repeatable = HeroFight("GILA_500h3", startingBoard: new[] { "EX1_608", "EX1_608" }, p1Hand: new[] { "DAL_432" });
        owner = repeatable.Player1;
        owner.Hero.Damage = 8;
        PlayCard(repeatable, owner, owner.HandZone.Single(c => c.Card.Id == "DAL_432"), owner.Hero);
        var brew = owner.HandZone.Single(c => c.Card.Id == "DAL_432");
        Check(brew[GameTag.GHOSTLY] == 1 && brew.Cost == 1 && owner.Hero.Damage == 4,
            "Witch's Brew respects the Apprentice floor without acquiring the Echo keyword");
    }

    private static void GlindaHandEcho()
    {
        var game = HeroFight("GILA_500h3", startingBoard: new[] { "GIL_618" }, p1Hand: new[] { "CS2_171", "CS2_029" }, wildPool: true);
        var owner = game.Player1;
        var glinda = owner.BoardZone.Single();
        var boar = owner.HandZone.Single(c => c.Card.Id == "CS2_171");
        Check(boar.IsEcho && !owner.HandZone.Single(c => c.Card.Id == "CS2_029").IsEcho, "Glinda grants Echo to hand minions only");
        PlayCard(game, owner, boar);
        var echo = owner.HandZone.Single(c => c.Card.Id == "CS2_171");
        echo.Cost = 0;
        Check(echo.IsEcho && echo[GameTag.GHOSTLY] == 1 && echo.Cost == 1, "Glinda's Echo copy also has the price floor");
        glinda.Silence();
        game.AuraUpdate();
        Check(!echo.IsEcho && echo.Cost == 1, "Silencing Glinda removes repeatability while the existing ghostly copy keeps its floor");
        PlayCard(game, owner, echo);
        Check(owner.BoardZone.Count(m => m.Card.Id == "CS2_171") == 2 &&
            owner.HandZone.All(c => c.Card.Id != "CS2_171"), "the existing Echo copy plays without producing another");
        Console.WriteLine("PASS M7 mechanic GIL_618: minion-only Echo aura, cost floor, and existing-copy behavior after Silence");
    }

    private static void CurseOfWeakness()
    {
        var game = HeroFight("GILA_500h3", p1Hand: new[] { "GIL_665" }, startingBoard: new[] { "CS2_182" },
            p2Board: new[] { "CS2_182", "CS2_120", "GILA_601" }, wildPool: true);
        var owner = game.Player1;
        var enemy = game.Player2;
        var yeti = enemy.BoardZone[0];
        var beast = enemy.BoardZone[1];
        var cannon = enemy.BoardZone[2];
        var actor = owner.HandZone.Single(c => c.Card.Id == "GIL_665");
        PlayCard(game, owner, actor);
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "GIL_665"));
        Check(yeti.AttackDamage == 0 && beast.AttackDamage == 0 && owner.BoardZone.Single().AttackDamage == 4 &&
            (cannon.AppliedEnchantments?.Count ?? 0) == 0, "both reductions hit enemy minions and exclude both the Cannon and ally");
        var continued = Game.LoadSnapshot(game.SaveSnapshot());
        foreach (var resumed in new[] { game, continued })
        {
            var affected = (Minion)resumed.IdEntityDic[yeti.Id];
            Check(resumed.Process(EndTurnTask.Any(resumed.Player1)) && affected.AttackDamage == 0,
                "the debuff remains on the opponent's turn");
            Check(resumed.Process(EndTurnTask.Any(resumed.Player2)) && affected.AttackDamage == 4 &&
                affected.AppliedEnchantments.All(e => e.Card.Id != "GIL_665e"), "both debuffs expire when the caster's turn starts");
        }
        Console.WriteLine("PASS M7 mechanic GIL_665 GIL_665e: stack both debuffs, exclude Cannon, and expire at the caster's next turn after restore");
    }

    private static void EchoMinions()
    {
        foreach (string id in new[] { "GIL_207", "GIL_607t", "GIL_680" })
        {
            var game = HeroFight("GILA_400h", p1Hand: new[] { id }, p2Board: new[] { "CS2_182" },
                startingBoard: Enumerable.Repeat("GILA_601", 5).ToArray());
            var owner = game.Player1;
            var minion = (Minion)owner.HandZone.Single(c => c.Card.Id == id);
            PlayCard(game, owner, minion);
            var echo = (Minion)owner.HandZone.Single(c => c.Card.Id == id);
            Check(echo[GameTag.GHOSTLY] == 1 && echo.Id != minion.Id && minion.HasTaunt == (id == "GIL_207") &&
                minion.IsRush == (id == "GIL_607t"), "the Echo minion has the expected printed keyword and a new ghostly actor");
            if (minion.IsRush)
                Check(minion.IsValidAttackTarget(game.Player2.BoardZone.Single()) && !minion.IsValidAttackTarget(game.Player2.Hero),
                    "Hunting Mastiff may immediately hit only a minion");
            PlayCard(game, owner, echo);
            var unused = owner.HandZone.Single(c => c.Card.Id == id);
            GiveMana(owner);
            Check(owner.BoardZone.IsFull && !PlayOptions(unused).Any() && game.Process(EndTurnTask.Any(owner)) &&
                unused.Zone == owner.SetasideZone, "the next Echo is blocked by a full board and expires on end turn");
            Console.WriteLine($"PASS M7 mechanic {id}: play and Echo actor, keyword, board capacity, and end-turn expiry");
        }

        // Finding #006 regression: Echo must not create/burn a ghostly copy when the played card fills the hand.
        var fullHand = HeroFight("GILA_500h3", p1Hand: new[] { "GIL_696" }, wildPool: true);
        var rogue = fullHand.Player1;
        while (rogue.HandZone.Count < 10) PlayToHand(rogue, "CS2_231");
        var pocket = rogue.HandZone.Single(c => c.Card.Id == "GIL_696");
        PlayCard(fullHand, rogue, pocket);
        Check(rogue.HandZone.IsFull && rogue.HandZone.All(c => c[GameTag.GHOSTLY] == 0)
            && fullHand.GhostlyCards.Count == 0
            && rogue.GraveyardZone.Count(c => c.Card.Id == "GIL_696") == 1,
            "Echo into a full hand creates no ghostly copy and burns nothing into the graveyard");
        Console.WriteLine("PASS M7 mechanic GIL_696: full-hand Echo creates no ghostly copy and does not burn");
    }
}
