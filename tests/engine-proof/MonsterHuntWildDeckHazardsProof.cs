using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class MonsterHuntHeroesProof
{
    [GroupProof("monster-hunt-wild-deck-hazards")]
    internal static void VerifyWildDeckHazards()
    {
        var failures = new List<string>();
        foreach (Action proof in new Action[] { NerubianAmbush, BurrowingMine, Anubarak, ScrollOfWonder })
        {
            try { proof(); }
            catch (Exception error) { failures.Add(proof.Method.Name + ": " + error.Message); }
        }
        Check(failures.Count == 0, string.Join("\n", failures));
    }

    private static void NerubianAmbush()
    {
        foreach (var (fullBoard, fullHand) in new[] { (false, false), (true, false), (false, true) })
        {
            var game = HeroFight("GILA_500h3", p1Hand: new[] { "AT_035" },
                startingBoard: fullBoard ? Enumerable.Repeat("CS2_231", 7).ToArray() : null);
            var rogue = game.Player1;
            var enemy = rogue.Opponent;
            int before = enemy.DeckZone.Count;
            PlayCard(game, rogue, rogue.HandZone.Single(c => c.Card.Id == "AT_035"));
            var hazards = enemy.DeckZone.Where(c => c.Card.Id == "AT_035t").ToArray();
            Check(hazards.Length == 3 && enemy.DeckZone.Count == before + 3 && rogue.DeckZone.All(c => c.Card.Id != "AT_035t"),
                "Beneath the Grounds installs three hazards in the opposing deck only");
            var regular = enemy.DeckZone.First(c => c.Card.Id != "AT_035t");
            enemy.DeckZone.PutOnTop(regular);
            enemy.DeckZone.PutOnTop(hazards[0]);
            if (fullHand)
            {
                while (enemy.HandZone.FreeSpace > 0) PlayToHand(enemy, "CS2_106");
            }
            Check(game.Process(EndTurnTask.Any(rogue)), "the enemy reaches its normal turn-start draw");
            Check(!enemy.HandZone.Contains(hazards[0]) && !enemy.DeckZone.Contains(hazards[0]), "the drawn hazard leaves the deck and hand");
            var nerubian = rogue.BoardZone.SingleOrDefault(m => m.Card.Id == "FP1_007t");
            Check(enemy.BoardZone.IsEmpty && (fullBoard || fullHand ? nerubian == null :
                nerubian != null && nerubian.AttackDamage == 4 && nerubian.Health == 4 && !nerubian.HasDeathrattle),
                "a resolved ambush summons a 4/4 for the Rogue only if it fits");
            Check(fullHand ? regular.Zone == enemy.DeckZone && hazards[0].Zone == enemy.GraveyardZone : regular.Zone == enemy.HandZone,
                $"the drawer receives the replacement even when the recipient board is full; a burned Ambush draws nothing (board full={fullBoard}, hand full={fullHand})");
        }
        Console.WriteLine("PASS M7 mechanic AT_035 AT_035t FP1_007t: vanilla summon, shuffle count, capacity, and natural replacement draw");
    }

    private static void BurrowingMine()
    {
        foreach (bool fullHand in new[] { false, true })
        {
            var game = HeroFight("GILA_600h", p1Hand: new[] { "GVG_056" }, p2Board: new[] { "EX1_284" });
            var owner = game.Player1;
            var enemy = owner.Opponent;
            var mineLayer = owner.HandZone.Single(c => c.Card.Id == "GVG_056");
            int before = enemy.DeckZone.Count;
            PlayCard(game, owner, mineLayer);
            var mine = enemy.DeckZone.Single(c => c.Card.Id == "GVG_056t");
            Check(enemy.DeckZone.Count == before + 1 && owner.DeckZone.All(c => c.Card.Id != "GVG_056t"),
                "the Battlecry inserts one Mine into the enemy deck");
            mineLayer.Destroy();
            game.DeathProcessingAndAuraUpdate();
            Check(enemy.DeckZone.Count(c => c.Card.Id == "GVG_056t") == 2, "the Deathrattle inserts a second Mine");
            var regular = enemy.DeckZone.First(c => c.Card.Id != "GVG_056t");
            enemy.DeckZone.PutOnTop(regular);
            enemy.DeckZone.PutOnTop(mine);
            if (fullHand)
            {
                while (enemy.HandZone.FreeSpace > 0) PlayToHand(enemy, "CS2_106");
            }
            Check(game.Process(EndTurnTask.Any(owner)), "the mine is processed during the opposing turn-start draw");
            Check(owner.Hero.Damage == 0 && enemy.Hero.Damage == (fullHand ? 0 : 10) && !enemy.HandZone.Contains(mine) &&
                (fullHand ? regular.Zone == enemy.DeckZone && mine.Zone == enemy.GraveyardZone : regular.Zone == enemy.HandZone),
                "the Mine affects the drawer for 10 regardless of Spell Damage, replaces its draw, and burns quietly into a full hand");
        }
        Console.WriteLine("PASS M7 mechanic GVG_056 GVG_056t: Battlecry and Deathrattle shuffles, drawer damage, Spell Damage exclusion, replacement and overdraw");
    }

    private static void Anubarak()
    {
        foreach (bool fullHand in new[] { false, true })
        {
            var game = HeroFight("GILA_500h3", p1Hand: new[] { "AT_036" });
            var owner = game.Player1;
            var anub = (Minion)owner.HandZone.Single(c => c.Card.Id == "AT_036");
            Check(anub.Cost == 8, "Anub'arak costs eight");
            PlayCard(game, owner, anub);
            anub.AttackDamage = 10;
            anub.Damage = 2;
            if (fullHand)
            {
                while (owner.HandZone.FreeSpace > 0) PlayToHand(owner, "CS2_106");
            }
            anub.Destroy();
            game.DeathProcessingAndAuraUpdate();
            var nerubian = owner.BoardZone.Single();
            Check(nerubian.Card.Id == "AT_036t" && nerubian.AttackDamage == 4 && nerubian.Health == 4 && nerubian.HasDeathrattle && anub.Zone == owner.GraveyardZone,
                "Anub'arak leaves a 4/4 with a Deathrattle regardless of hand capacity");
            nerubian.Destroy();
            game.DeathProcessingAndAuraUpdate();
            var reborn = owner.BoardZone.Single();
            Check(reborn.Card.Id == "AT_036" && reborn.Id != anub.Id && reborn.AttackDamage == 8 && reborn.Health == 4,
                "the Nerubian summons a fresh Anub'arak");
        }
        Console.WriteLine("PASS M7 mechanic AT_036 AT_036t: eight-mana printing, alternating Deathrattles and full-hand control");
    }

    private static void ScrollOfWonder()
    {
        foreach (int seed in new[] { 1, 4, 17 })
        {
            var game = HeroFight("GILA_900h", p1Hand: new[] { "LOOT_106" }, seed: seed, playerHealth: 60);
            var owner = game.Player1;
            int before = owner.DeckZone.Count;
            PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "LOOT_106"));
            var scrolls = owner.DeckZone.Where(c => c.Card.Id == "LOOT_106t").ToArray();
            Check(scrolls.Length == 5 && owner.DeckZone.Count == before + 5 && owner.Opponent.DeckZone.All(c => c.Card.Id != "LOOT_106t"),
                "Deck of Wonders creates five scrolls in the caster's deck");
            var original = owner.DeckZone.Where(c => c.Card.Id != "LOOT_106t").ToArray();
            foreach (var scroll in scrolls.Skip(1)) owner.DeckZone.Add(scroll.Zone.Remove(scroll), 0);
            owner.DeckZone.PutOnTop(scrolls[0]);
            Generic.Draw(owner);
            Check(!owner.HandZone.Contains(scrolls[0]) && !owner.DeckZone.Contains(scrolls[0]) &&
                original.Any(c => c.Zone == owner.HandZone), "Scroll of Wonder leaves the deck and replaces its draw");
            Check(game.HistoryFacts.Query.Casts().Any(f => f.ControllerId == owner.Id && f.CasterKind == HistoryCastKind.Effect &&
                f.Outcome == HistoryCastOutcome.Completed), "a generated spell completes for the drawer");
        }
        Console.WriteLine("PASS M7 mechanic LOOT_106 LOOT_106t: five own-deck inserts, automatic spell resolution and replacement draw across three seeds");
    }
}
