using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class MonsterHuntHeroesProof
{
    [GroupProof("monster-hunt-active-treasures")]
    internal static void VerifyActiveTreasures()
    {
        using var definition = JsonDocument.Parse(File.ReadAllText("data/runs/gil-v1.json"));
        var treasures = definition.RootElement.GetProperty("treasures");
        string[] passive = treasures.GetProperty("passive").EnumerateArray().Select(p => p.GetString()).ToArray();
        string[] active = treasures.GetProperty("active").EnumerateArray().Select(p => p.GetString()).ToArray();
        Check(passive.Length == 21 && passive.All(id => SabberStoneCore.Actions.StartOfGameRules.HasEffect(Cards.FromId(id))),
            "all 21 configured passive treasures have Start of Game effects");

        foreach (string id in active)
        {
            Check(Cards.FromId(id).Implemented, id + " is registered");
            var game = HeroFight("GILA_500h3", startingBoard: new[] { "CS2_171" }, p2Board: new[] { "CS2_182", "EX1_029" },
                p1Hand: new[] { id, "CS2_120", "CS2_029" });
            var owner = game.Player1;
            GiveMana(owner);
            var card = owner.HandZone.Single(p => p.Card.Id == id);
            var option = owner.Options().FirstOrDefault(task => task.PlayerTaskType == PlayerTaskType.PLAY_CARD && task.Source.Id == card.Id);
            Check(option != null && game.Process(option), id + " resolves through a legal play");
            for (int i = 0; owner.Choice != null && i < 10; i++) ChooseFirst(game);
            Check(owner.Choice == null, id + " completes its decisions");
        }

        var forge = HeroFight("GILA_500h3", p1Hand: new[] { "GILA_510" });
        PlayCard(forge, forge.Player1, forge.Player1.HandZone.Single(card => card.Card.Id == "GILA_510"));
        var offered = forge.Player1.Choice.Choices.Select(id => forge.IdEntityDic[id].Card.Id).ToArray();
        Check(offered.SequenceEqual(new[] { "GILA_500t", "GILA_500t2", "GILA_500t3" }), "Tools of the Trade offers all three weapons");
        ChooseFirst(forge);
        Check(forge.Player1.Hero.Weapon?.Card.Id == "GILA_500t" && forge.Player1.HandZone.Any(card => card.Card.Id == "GILA_510"),
            "Tools of the Trade equips the choice and returns to hand");

        var book = HeroFight("GILA_500h3", p1Hand: new[] { "GILA_804" }, p2Board: new[] { "EX1_029" });
        PlayCard(book, book.Player1, book.Player1.HandZone.Single(card => card.Card.Id == "GILA_804"), book.Player2.BoardZone.Single());
        var creation = book.Player1.BoardZone.Single();
        Check(creation.Card.Id == "EX1_029" && creation.AttackDamage == 10 && creation.Health == 10 &&
            creation.AppliedEnchantments.Any(e => e.Card.Id == "GILA_804e") &&
            book.Player2.BoardZone.IsEmpty && book.Player1.Hero.Health == 20,
            $"Holy Book silences, destroys and summons a fresh 10/10 copy ({creation.Card.Id} {creation.AttackDamage}/{creation.Health}, opponent board {book.Player2.BoardZone.Count}, hero health {book.Player1.Hero.Health})");
        creation.Silence();
        Check(creation.AttackDamage == creation.Card.ATK && creation.Health == creation.Card.Health,
            "Silence removes Holy Essence from the copy");
        Console.WriteLine("PASS M7 mechanic GILA_804 GILA_804e: silenced source, fresh 10/10 and dispellable enchantment");

        var hat = HeroFight("GILA_500h3", startingBoard: new[] { "CS2_120", "CS2_182", "EX1_284", "GILA_601" },
            p1Hand: new[] { "GILA_825", "CS2_029" }, p2Board: new[] { "CS2_182" });
        var carrier = hat.Player1.BoardZone.Single(m => m.Card.Id == "CS2_120");
        PlayCard(hat, hat.Player1, hat.Player1.HandZone.Single(card => card.Card.Id == "GILA_825"), carrier);
        Check(carrier.AttackDamage == 4 && carrier.Health == 5 && carrier.HasDeathrattle, "the Top Hat gives +2/+2 and Deathrattle");
        PlayCard(hat, hat.Player1, hat.Player1.HandZone.Single(card => card.Card.Id == "CS2_029"), carrier);
        var next = hat.Player1.BoardZone.Interactable.Single(m => m.HasDeathrattle);
        Check(next.AttackDamage == next.Card.ATK + 2 && next.AppliedEnchantments.Any(e => e.Card.Id == "GILA_825e"),
            "the first Deathrattle reapplies the same Top Hat to one friendly minion");
        KillDeathrattleSubject(hat, next);
        Check(hat.Player1.BoardZone.Interactable.Single().AttackDamage == 6 &&
            hat.Player1.BoardZone.Single(m => m.Untouchable).AttackDamage == 0 &&
            hat.Player2.BoardZone.Single().AttackDamage == 4, "the second Deathrattle moves the Hat again, excluding Cannons and enemies");
        Console.WriteLine("PASS M7 mechanic GILA_825 GILA_825e: +2/+2 and two consecutive friendly-only Deathrattle transfers");

        var curio = HeroFight("GILA_900h", p1Hand: new[] { "GILA_817" });
        PlayCard(curio, curio.Player1, curio.Player1.HandZone.Single(card => card.Card.Id == "GILA_817"));
        Check(curio.Player1.BoardZone.Count(m => m.Card.Id == "GILA_817t") == 3 &&
            curio.Player1.DeckZone.Any(card => card.Card.Id == "GILA_818"), "Creepy Curio summons three ghosts and shuffles its upgrade");

        var bestiary = HeroFight("GILA_500h3", p1Hand: new[] { "GILA_812" });
        PlayCard(bestiary, bestiary.Player1, bestiary.Player1.HandZone.Single(card => card.Card.Id == "GILA_812"));
        Check(bestiary.Player1.BoardZone.IsFull && bestiary.Player1.BoardZone.All(minion => minion.Card.Id == "CS2_120") &&
            bestiary.Player2.DeckZone.Count > 0, "Bestiary fills the board with copies from the opposing deck");
        Console.WriteLine("PASS Monster Hunt active treasures");
    }

    [GroupProof("monster-hunt-treasure-conditions")]
    internal static void VerifyTreasureConditions()
    {
        var harbor = HeroFight("GILA_600h", p1Hand: new[] { "GILA_608" }, p2Board: new[] { "GILA_601", "CS2_182" });
        var warrior = harbor.Player1;
        GiveMana(warrior);
        var safeHarbor = warrior.HandZone.Single(c => c.Card.Id == "GILA_608");
        var passenger = warrior.Opponent.BoardZone.Last();
        passenger.Damage = 2;
        Check(PlayOptions(safeHarbor).Single().Target.Id == passenger.Id, "Safe Harbor cannot choose the opposing Cannon");
        PlayCard(harbor, warrior, safeHarbor, passenger);
        var captured = warrior.HandZone.Single(c => c.Id == passenger.Id);
        Check(captured.Controller == warrior && captured.Cost == 0 && ((Minion)captured).Damage == 0 &&
            warrior.Opponent.BoardZone.Single().Card.Id == "GILA_601",
            "Safe Harbor transfers the chosen minion to the caster's hand without its board damage");
        Console.WriteLine("PASS M7 mechanic GILA_608: targeting, cross-controller movement and zero cost");

        var sneak = HeroFight("GILA_600h", startingBoard: Enumerable.Repeat("GILA_601", 6).ToArray(),
            p1Hand: new[] { "GILA_810", "EX1_015", "CS2_182" });
        warrior = sneak.Player1;
        int deckCount = warrior.DeckZone.Count;
        PlayCard(sneak, warrior, warrior.HandZone.Single(c => c.Card.Id == "GILA_810"));
        var recruit = warrior.BoardZone.Interactable.Single();
        Check(warrior.BoardZone.Count == 7 && (recruit.Card.Id is "EX1_015" or "CS2_182") &&
            recruit.HasCharge && warrior.DeckZone.Count == deckCount &&
            warrior.Options().Any(t => t.PlayerTaskType == PlayerTaskType.MINION_ATTACK && t.Source.Id == recruit.Id &&
                t.Target.Id == warrior.Opponent.Hero.Id),
            "Sneak Attack uses only the one open slot, grants Charge and skips summon Battlecries");
        Console.WriteLine("PASS M7 mechanic GILA_810 GILA_810e: scarce board space, summon without Battlecry, immediate attack");

        var spyglass = HeroFight("GILA_500h3", p1Hand: new[] { "GILA_811" },
            p2Deck: Enumerable.Repeat("CS2_182", 12).ToArray());
        var tess = spyglass.Player1;
        var opposingHand = tess.Opponent.HandZone.Select(c => c.Id).ToArray();
        var seenHand = tess.HandZone.Select(c => c.Id).ToHashSet();
        PlayCard(spyglass, tess, tess.HandZone.Single(c => c.Card.Id == "GILA_811"));
        var copied = tess.HandZone.Single(c => !seenHand.Contains(c.Id) && c.Card.Id == "CS2_182");
        Check(copied.Cost == 1 && tess.Opponent.HandZone.Select(c => c.Id).SequenceEqual(opposingHand) &&
            tess.HandZone.Any(c => c.Card.Id == "GILA_811"), "Spyglass discounts a copy and produces its Echo play");
        Check(spyglass.Process(EndTurnTask.Any(tess)) && tess.HandZone.All(c => c.Card.Id != "GILA_811") &&
            tess.HandZone.Contains(copied), "the unused Echo expires while the copied card remains");
        Console.WriteLine("PASS M7 mechanic GILA_811: hand copy and discount, unchanged source, Echo expiry");

        var compass = HeroFight("GILA_500h3", p1Hand: new[] { "GILA_853b" });
        tess = compass.Player1;
        var beforeDraw = tess.HandZone.Select(c => c.Id).ToHashSet();
        deckCount = tess.DeckZone.Count;
        PlayCard(compass, tess, tess.HandZone.Single(c => c.Card.Id == "GILA_853b"));
        var draws = tess.HandZone.Where(c => !beforeDraw.Contains(c.Id)).ToArray();
        Check(tess.DeckZone.Count == deckCount - 1 && draws.Length == 3 && draws.All(c => c.Card.Id == "CS2_182") &&
            draws.Select(c => c.Cost).OrderBy(cost => cost).SequenceEqual(new[] { 0, 0, 4 }),
            "Pristine Compass draws one card at normal cost and puts its two independent zero-cost copies in hand");
        Console.WriteLine("PASS M7 mechanic GILA_853b: draw, two copies and only the copies cost zero");

        var lantern = HeroFight("GILA_500h3", p1Hand: new[] { "GILA_806" },
            p1Deck: Enumerable.Repeat(new[] { "CS2_182", "EX1_015", "CS2_029" }, 5).SelectMany(ids => ids).ToArray());
        tess = lantern.Player1;
        var intactDeck = tess.DeckZone.Select(c => c.Id).ToArray();
        int handCount = tess.HandZone.Count;
        PlayCard(lantern, tess, tess.HandZone.Single(c => c.Card.Id == "GILA_806"));
        for (int i = 0; i < 3; i++)
        {
            Check(tess.Choice?.Choices.Select(id => lantern.IdEntityDic[id].Card.Id).Distinct().Count() == 3,
                "each Brass Lantern Discover offers the three distinct cards left in the deck");
            ChooseFirst(lantern);
        }
        Check(tess.Choice == null && tess.HandZone.Count == handCount + 2 && tess.DeckZone.Select(c => c.Id).SequenceEqual(intactDeck),
            "Brass Lantern resolves three choices, each a copy, while leaving its source deck intact");
        Console.WriteLine("PASS M7 mechanic GILA_806: three sequential Discover choices copy cards without removing them");
    }
}
