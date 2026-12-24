using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class MonsterHuntHeroesProof
{
    [GroupProof("monster-hunt-wild-zones")]
    internal static void VerifyWildZones()
    {
        var failures = new List<string>();
        foreach (Action proof in new Action[] { DirtyRat, MindControlTech, Vanish, FreezingTrap, RogueClassCards, OpposingClassGeneration, Nefarian, ColdlightSeer, Gnomeferatu })
        {
            try { proof(); }
            catch (Exception error) { failures.Add(proof.Method.Name + ": " + error.Message); }
        }
        Check(failures.Count == 0, string.Join("\n", failures));
    }

    private static void DirtyRat()
    {
        foreach (int filled in new[] { 0, 6, 7 })
        {
            var game = HeroFight("GILA_600h", p1Hand: new[] { "CFM_790" },
                p2Board: Enumerable.Repeat("CS2_231", filled).ToArray(), p2Deck: Enumerable.Repeat("CS2_106", 12).ToArray());
            var owner = game.Player1;
            var enemy = owner.Opponent;
            var engineer = PlayToHand(enemy, "EX1_015");
            int deck = enemy.DeckZone.Count;
            PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "CFM_790"));
            Check(owner.BoardZone.Single().HasTaunt && enemy.DeckZone.Count == deck &&
                (filled < 7 ? engineer.Zone == enemy.BoardZone : engineer.Zone == enemy.HandZone),
                "Dirty Rat moves the same minion from the opposing hand without firing its Battlecry, if it fits");
        }
        var noMinions = HeroFight("GILA_600h", p1Hand: new[] { "CFM_790" },
            p2Deck: Enumerable.Repeat("CS2_106", 12).ToArray());
        var warrior = noMinions.Player1;
        int hand = warrior.Opponent.HandZone.Count;
        PlayCard(noMinions, warrior, warrior.HandZone.Single(c => c.Card.Id == "CFM_790"));
        Check(warrior.Opponent.HandZone.Count == hand && warrior.Opponent.BoardZone.IsEmpty,
            "Dirty Rat leaves opposing weapons and spells in hand");
        Console.WriteLine("PASS M7 mechanic CFM_790: moves the existing opposing minion, skips Battlecry, respects board space and hand type");
    }

    private static void MindControlTech()
    {
        foreach (var (eligible, full) in new[] { (3, false), (4, false), (4, true) })
        {
            var game = HeroFight("GILA_600h", p1Hand: new[] { "EX1_085" },
                startingBoard: full ? Enumerable.Repeat("CS2_231", 6).ToArray() : null,
                p2Board: Enumerable.Repeat("EX1_029", eligible).Prepend("GILA_601").ToArray());
            var owner = game.Player1;
            var enemy = owner.Opponent;
            foreach (var candidate in enemy.BoardZone.Interactable) candidate.AttackDamage = 4;
            var originals = enemy.BoardZone.Interactable.ToArray();
            var tech = owner.HandZone.Single(c => c.Card.Id == "EX1_085");
            Check(tech.Cost == 5, "Mind Control Tech costs five mana");
            bool canSteal = eligible == 4 && !full;
            PlayCard(game, owner, tech, canSteal ? originals.Last() : null);
            Check(enemy.BoardZone.First().Card.Id == "GILA_601" && enemy.BoardZone.Count == eligible + 1 - (canSteal ? 1 : 0),
                "Mind Control Tech counts only interactable minions and never selects a Cannon");
            if (canSteal)
            {
                var stolen = owner.BoardZone.Single(m => m.Card.Id == "EX1_029");
                Check(stolen.Id == originals.Last().Id && stolen.Controller == owner && stolen.AttackDamage == 4,
                    "the selected actor transfers with its buffs");
            }
            else Check(owner.Hero.Damage == 0, "the modern Battlecry does not destroy a minion when there is no room to steal it");
        }
        Console.WriteLine("PASS M7 mechanic EX1_085: threshold, chosen target, Cannon exclusion and full-board control");
    }

    private static void Vanish()
    {
        var game = HeroFight("GILA_500h3", p1Hand: new[] { "NEW1_004" },
            startingBoard: new[] { "GILA_601", "CS2_182" }, p2Board: new[] { "GILA_601", "EX1_029" });
        var owner = game.Player1;
        var enemy = owner.Opponent;
        var yeti = owner.BoardZone.Last();
        yeti.Damage = 2;
        yeti.AttackDamage = 7;
        while (enemy.HandZone.FreeSpace > 0) PlayToHand(enemy, "CS2_106");
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "NEW1_004"));
        Check(yeti.Zone == owner.HandZone && yeti.Damage == 0 && yeti.AttackDamage == 4,
            "Vanish returns the existing actor with reset stats when it fits");
        Check(owner.BoardZone.Single().Card.Id == "GILA_601" && enemy.BoardZone.Single().Card.Id == "GILA_601" &&
            enemy.HandZone.IsFull && owner.Hero.Damage == 2,
            "Vanish destroys a minion that cannot return, applying its Deathrattle and leaving the Cannons");
        Console.WriteLine("PASS M7 mechanic NEW1_004 EX1_029: both sides of Vanish, full-hand Deathrattle, reset stats and Cannon exclusion");
    }

    private static void FreezingTrap()
    {
        foreach (bool full in new[] { false, true })
        {
            var game = HeroFight("GILA_400h", p1Hand: new[] { "EX1_611" }, p2Board: new[] { "EX1_029" });
            var hunter = game.Player1;
            var enemy = hunter.Opponent;
            var minion = enemy.BoardZone.Single();
            PlayCard(game, hunter, hunter.HandZone.Single(c => c.Card.Id == "EX1_611"));
            Check(game.Process(EndTurnTask.Any(hunter)), "the attacker starts its turn");
            if (full)
            {
                while (enemy.HandZone.FreeSpace > 0) PlayToHand(enemy, "CS2_106");
            }
            Check(game.Process(MinionAttackTask.Any(enemy, minion, hunter.Hero)), "the attack reaches Freezing Trap");
            Check(hunter.SecretZone.IsEmpty && enemy.BoardZone.IsEmpty && (full
                ? minion.Zone == enemy.GraveyardZone && hunter.Hero.Damage == 2
                : minion.Zone == enemy.HandZone && minion.Cost == minion.Card.Cost + 2 && hunter.Hero.Damage == 0),
                "Freezing Trap stops the attack and either increases the returned minion's cost or kills it into a full hand");
        }
        Console.WriteLine("PASS M7 mechanic EX1_611: hostile attack interrupted, +2 on return, Deathrattle on full hand");
    }

    private static void RogueClassCards()
    {
        var game = HeroFight("GILA_500h3", p1Hand: new[] { "GIL_672", "KAR_070", "CS2_182", "CS2_029", "CS2_075" },
            p1Deck: Enumerable.Repeat("CS2_231", 12).ToArray());
        var owner = game.Player1;
        var neutral = owner.HandZone.Single(c => c.Card.Id == "CS2_182");
        var mage = owner.HandZone.Single(c => c.Card.Id == "CS2_029");
        var rogue = owner.HandZone.Single(c => c.Card.Id == "CS2_075");
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "GIL_672"));
        var weapon = owner.Hero.Weapon;
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "KAR_070"));
        Check(neutral.Cost == 4 && mage.Cost == 2 && rogue.Cost == 1,
            "Peddler discounts the foreign class card and ignores neutral and Rogue cards");
        PlayCard(game, owner, neutral);
        PlayCard(game, owner, rogue);
        Check(weapon.Durability == 2, "playing Rogue and neutral cards does not upgrade the Cutlass");
        PlayCard(game, owner, mage, owner.Opponent.Hero);
        Check(weapon.Durability == 3, "playing a Mage card upgrades the equipped Cutlass");
        owner.Hero.Damage = 4;
        Check(game.Process(HeroAttackTask.Any(owner, owner.Opponent.Hero)) && owner.Hero.Damage == 2 && weapon.Durability == 2,
            "a Cutlass attack then heals its wielder and spends durability");
        Console.WriteLine("PASS M7 mechanic GIL_672 GIL_672e KAR_070: neutral and Rogue exclusions, foreign discount and Durability, Lifesteal attack");
    }

    private static void OpposingClassGeneration()
    {
        foreach (var (id, count) in new[] { ("AT_033", 2), ("KAR_069", 1), ("GIL_827", 1), ("GIL_696", 1), ("OG_330", 1) })
        {
            var game = HeroFight("GILA_500h3", p1Hand: new[] { id });
            var tess = game.Player1;
            var before = tess.HandZone.ToArray();
            PlayCard(game, tess, tess.HandZone.Single(c => c.Card.Id == id));
            if (id == "OG_330")
            {
                Check(tess.HandZone.Except(before).Count() == 0, "Huckster does not generate on play");
                tess.BoardZone.Single().Destroy();
                game.DeathProcessingAndAuraUpdate();
            }
            var added = tess.HandZone.Except(before).Where(c => c.Card.Id != id).ToArray();
            // #481 shifted some seeded picks onto multi-class printings (primary class INVALID or shared): "from
            // the opposing class" means the card's class list contains it (never Neutral).
            Check(added.Length == count && added.All(c => SabberStoneCore.Actions.CardClassRules.IsClassCard(c.Card, CardClass.WARRIOR)),
                id + " adds the expected number of opposing class cards");
            if (id == "GIL_696")
            {
                Check(tess.HandZone.Any(c => c.Card.Id == id) && game.Process(EndTurnTask.Any(tess)) &&
                    tess.HandZone.All(c => c.Card.Id != id) && added.Single().Zone == tess.HandZone,
                    "Pick Pocket's Echo expires while the generated card stays in hand");
            }
        }
        Console.WriteLine("PASS M7 mechanic AT_033 KAR_069 GIL_827 GIL_696 OG_330: opposing class generation by play, Echo and Deathrattle");
    }

    private static void Nefarian()
    {
        foreach (int seed in new[] { 1, 7, 11, 17 })
        {
            var game = HeroFight("GILA_500h3", p1Hand: new[] { "BRM_030" }, seed: seed);
            var owner = game.Player1;
            var existing = owner.HandZone.ToArray();
            var opposingHand = owner.Opponent.HandZone.ToArray();
            int deck = owner.DeckZone.Count;
            PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "BRM_030"));
            var spells = owner.HandZone.Except(existing).ToArray();
            Check(spells.Length == 2 && spells.All(c => c.Card.Type == CardType.SPELL && c.Card.Class == CardClass.WARRIOR) &&
                owner.DeckZone.Count == deck && owner.Opponent.HandZone.SequenceEqual(opposingHand),
                "Nefarian generates two eligible opposing-class spells without drawing or stealing");
        }
        Console.WriteLine("PASS M7 mechanic BRM_030: two collectible opposing-class spells across four seeds; neither deck nor opposing hand changes");
    }

    private static void ColdlightSeer()
    {
        var game = HeroFight("GILA_600h", startingBoard: new[] { "GILA_601", "CS2_168" },
            p1Hand: new[] { "EX1_103", "CS2_168" }, p2Board: new[] { "CS2_168" });
        var owner = game.Player1;
        var friendly = owner.BoardZone.Last();
        var enemy = owner.Opponent.BoardZone.Single();
        var held = (Minion)owner.HandZone.Single(c => c.Card.Id == "CS2_168");
        var seer = (Minion)owner.HandZone.Single(c => c.Card.Id == "EX1_103");
        PlayCard(game, owner, seer);
        Check(seer.Health == seer.Card.Health && friendly.Health == friendly.Card.Health + 2 &&
            enemy.Health == enemy.Card.Health && held.Health == held.Card.Health &&
            friendly.AppliedEnchantments.Any(e => e.Card.Id == "EX1_103e"),
            "Coldlight Seer buffs only other friendly Murlocs on the battlefield");
        Console.WriteLine("PASS M7 mechanic EX1_103 EX1_103e: permanent Health bonus excludes self, enemy and hand");
    }

    private static void Gnomeferatu()
    {
        var game = HeroFight("GILA_500h3", p1Hand: new[] { "ICC_407" });
        var owner = game.Player1;
        var enemy = owner.Opponent;
        var top = Entity.FromCard(enemy, Cards.FromId("LOOT_026e"));
        enemy.DeckZone.PutOnTop(top);
        int deck = enemy.DeckZone.Count, hand = enemy.HandZone.Count;
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "ICC_407"));
        Check(top.Zone == enemy.GraveyardZone && enemy.DeckZone.Count == deck - 1 && enemy.HandZone.Count == hand &&
            enemy.BoardZone.IsEmpty, "Gnomeferatu removes the exact top card without firing its on-draw Spider or replacement draw");
        foreach (var card in enemy.DeckZone.ToArray()) enemy.DeckZone.Remove(card);
        PlayCard(game, owner, PlayToHand(owner, "ICC_407"));
        Check(enemy.Hero.Damage == 0, "removing from an empty deck causes no fatigue");
        Console.WriteLine("PASS M7 mechanic ICC_407: removes an exact opposing topdeck, bypasses cast-on-draw, no empty-deck fatigue");
    }
}
