using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class MonsterHuntHeroesProof
{
    [GroupProof("monster-hunt-wild-hand-effects")]
    internal static void VerifyWildHandEffects()
    {
        var failures = new List<string>();
        foreach (Action proof in new Action[] { MedivhFullBoard, VossSpellReplacement, MillhouseCostWindow,
            NightmareCasterTurn, CommandingShoutWindow, TanglefurBothHands })
        {
            try { proof(); }
            catch (Exception error) { failures.Add(proof.Method.Name + ": " + error.Message); }
        }
        Check(failures.Count == 0, string.Join("\n", failures));
    }

    private static void MedivhFullBoard()
    {
        var game = HeroFight("GILA_900h", startingBoard: Enumerable.Repeat("GILA_601", 6).ToArray());
        var owner = game.Player1;
        PlayCard(game, owner, PlayToHand(owner, "KAR_097"));
        var weapon = owner.Hero.Weapon;
        Check(weapon?.Card.Id == "KAR_097t" && weapon.Durability == 3 && owner.BoardZone.IsFull,
            "Medivh equips a fresh Atiesh and fills the last slot");
        PlayCard(game, owner, PlayToHand(owner, "CS2_029"), owner.Opponent.Hero);
        Check(owner.BoardZone.IsFull && weapon.Durability == 3,
            "a resolved spell with no summon space preserves Atiesh");
        owner.BoardZone.Single(m => m.Card.Id == "KAR_097").Destroy();
        game.DeathProcessingAndAuraUpdate();
        var fireball = PlayToHand(owner, "CS2_029");
        fireball.Cost = 2;
        PlayCard(game, owner, fireball, owner.Opponent.Hero);
        var summon = owner.BoardZone.Interactable.Single();
        Check(summon.Card.Cost == 2 && weapon.Durability == 2, "an eligible summon consumes one durability");
        Console.WriteLine("PASS M7 mechanic KAR_097 KAR_097t: equips fresh Atiesh, preserves durability on a full board, then summons at paid cost");
    }

    private static void VossSpellReplacement()
    {
        var game = HeroFight("GILA_500h3", p2Board: new[] { "CS2_182" }, wildPool: true);
        var owner = game.Player1;
        var minion = PlayToHand(owner, "CS2_182");
        var fireball = PlayToHand(owner, "CS2_029");
        var secret = PlayToHand(owner, "EX1_287");
        var weapon = PlayToHand(owner, "CS2_080");
        PlayCard(game, owner, PlayToHand(owner, "KAR_070"));
        Check(fireball.Cost == fireball.Card.Cost - 2 && secret.Cost == secret.Card.Cost - 2,
            "Ethereal Peddler discounts the two foreign spells before the replacement");
        PlayCard(game, owner, PlayToHand(owner, "GIL_506"), owner.Opponent.BoardZone.Single());
        var ghost = owner.HandZone.Single(c => c[GameTag.GHOSTLY] == 1);
        var handCount = owner.HandZone.Count;
        var firstIndex = owner.HandZone.ToList().IndexOf(fireball);
        var secondIndex = owner.HandZone.ToList().IndexOf(secret);
        var voss = PlayToHand(owner, "ICC_811");
        var pool = Cards.RandomPool(game, PoolDestination.Hand, voss);
        PlayCard(game, owner, voss);
        var first = owner.HandZone[firstIndex];
        var second = owner.HandZone[secondIndex];
        Check(owner.HandZone.Count == handCount && minion.Zone == owner.HandZone && weapon.Zone == owner.HandZone &&
            minion.Card.Id == "CS2_182" && weapon.Card.Id == "CS2_080",
            "Voss keeps the hand size and preserves both the minion and the weapon");
        var replacements = new[] { first, second, ghost };
        Check(replacements.All(c => c.Card.Type == CardType.SPELL && c.Card.Collectible &&
            (pool.Legacy ? c.Card.Class == CardClass.WARRIOR : pool.InClass(c.Card, CardClass.WARRIOR))),
            "Voss replaces all spell slots, including the Secret, with spells from the opponent's class");
        // A rolled replacement can carry a live dynamic cost (ForGlory counts the opposing board), so
        // the retained discount is measured against a fresh, undiscounted copy of the same card.
        owner.SetasideZone.Add(weapon);
        var freshFirst = PlayToHand(owner, first.Card.Id);
        var firstExpected = Math.Max(0, freshFirst.Cost - 2);
        owner.HandZone.Remove(freshFirst);
        var freshSecond = PlayToHand(owner, second.Card.Id);
        var secondExpected = Math.Max(0, freshSecond.Cost - 2);
        owner.HandZone.Remove(freshSecond);
        owner.HandZone.Add(weapon);
        Check(first.Cost == firstExpected && second.Cost == secondExpected,
            "the replacement spells retain their original two-mana discounts");
        Check(ghost[GameTag.GHOSTLY] == 0 && !game.GhostlyCards.Contains(ghost.Id) &&
            game.Process(EndTurnTask.Any(owner)) && ghost.Zone == owner.HandZone,
            "Voss's replacement for the Echo copy survives end of turn");

        foreach (var missingClass in new[] { CardClass.INVALID, CardClass.NEUTRAL })
        {
            var classless = HeroFight("GILA_500h3", p2Board: new[] { "CS2_182" }, wildPool: true);
            var rogue = classless.Player1;
            rogue.Opponent.Hero[GameTag.CLASS] = (int)missingClass;
            PlayCard(classless, rogue, PlayToHand(rogue, "GIL_506"), rogue.Opponent.BoardZone.Single());
            var ghostlyShot = rogue.HandZone.Single(c => c[GameTag.GHOSTLY] == 1);
            PlayCard(classless, rogue, PlayToHand(rogue, "ICC_811"));
            Check(ghostlyShot.Card.Id == "GIL_506" && ghostlyShot[GameTag.GHOSTLY] == 1 &&
                classless.Process(EndTurnTask.Any(rogue)) && ghostlyShot.Zone == rogue.SetasideZone,
                "Voss has no replacement or effect on the original Echo deadline against a classless hero");
        }
        Console.WriteLine("PASS M7 mechanic ICC_811: opposite-class spells, classless no-op, retained discounts, unchanged non-spells and permanent Echo replacement");
    }

    private static void MillhouseCostWindow()
    {
        var game = HeroFight("GILA_900h", p2Deck: Enumerable.Repeat("EX1_606", 12).ToArray());
        var owner = game.Player1;
        var enemy = owner.Opponent;
        var originalSpell = PlayToHand(enemy, "CS2_029");
        var enemyMinion = PlayToHand(enemy, "CS2_182");
        var friendlySpell = PlayToHand(owner, "CS2_029");
        PlayCard(game, owner, PlayToHand(owner, "NEW1_029"));
        Check(game.Process(EndTurnTask.Any(owner)), "start the turn affected by Millhouse");
        var drawnSpell = enemy.HandZone.Last();
        Check(drawnSpell.Card.Id == "EX1_606" && drawnSpell.Cost == 0 && originalSpell.Cost == 0 &&
            enemyMinion.Cost == enemyMinion.Card.Cost && friendlySpell.Cost == friendlySpell.Card.Cost,
            "only opposing spells become free, including the spell drawn at turn start");
        var armor = enemy.Hero.Armor;
        var cast = enemy.Options().Single(t => t.PlayerTaskType == PlayerTaskType.PLAY_CARD && t.Source.Id == drawnSpell.Id);
        var used = enemy.UsedMana;
        Check(game.Process(cast) && enemy.UsedMana == used && enemy.Hero.Armor == armor + 5,
            "the opponent legally plays the drawn spell without spending mana");
        Check(game.Process(EndTurnTask.Any(enemy)) && originalSpell.Cost == originalSpell.Card.Cost,
            "the unspent spell regains its regular cost after the opposing turn");
        Console.WriteLine("PASS M7 mechanic NEW1_029 NEW1_029t: a spell drawn on the opponent's next turn is free, minions are unaffected, and spell costs recover");
    }

    private static void NightmareCasterTurn()
    {
        var game = HeroFight("GILA_900h", p2Board: new[] { "CS2_182", "CS2_182" });
        var owner = game.Player1;
        var enemy = owner.Opponent;
        var marked = enemy.BoardZone[0];
        var silenced = enemy.BoardZone[1];
        var printedAttack = marked.AttackDamage;
        var printedHealth = marked.Health;
        PlayCard(game, owner, PlayToHand(owner, "DREAM_05"), marked);
        PlayCard(game, owner, PlayToHand(owner, "DREAM_05"), silenced);
        Check(HasAttachment(marked, "DREAM_05e") && marked.AttackDamage == printedAttack + 5 && marked.Health == printedHealth + 5,
            "Nightmare attaches its equal Attack and Health bonus to the targeted enemy");
        PlayCard(game, owner, PlayToHand(owner, "EX1_332"), silenced);
        Check(!HasAttachment(silenced, "DREAM_05e") && silenced.AttackDamage == printedAttack && silenced.Health == printedHealth,
            "Silence removes Nightmare's bonus and delayed destruction");
        Check(game.Process(EndTurnTask.Any(owner)) && marked.Zone == enemy.BoardZone,
            "the marked enemy survives the start of its own turn");
        Check(game.Process(EndTurnTask.Any(enemy)) && marked.Zone == enemy.GraveyardZone && silenced.Zone == enemy.BoardZone,
            "the marked enemy dies at the caster's next turn start");
        Console.WriteLine("PASS M7 mechanic DREAM_05 DREAM_05e: opposing targets die on the caster's next turn and Silence cancels the effect");
    }

    private static void CommandingShoutWindow()
    {
        var game = HeroFight("GILA_900h", startingBoard: new[] { "CS2_231" }, p2Board: new[] { "CS2_231" });
        var owner = game.Player1;
        var enemy = owner.Opponent;
        var old = owner.BoardZone.Single();
        var opposing = enemy.BoardZone.Single();
        var initialHand = owner.HandZone.Count;
        PlayCard(game, owner, PlayToHand(owner, "NEW1_036"));
        Check(owner.HandZone.Count == initialHand + 1, "Commanding Shout draws one card");
        PlayCard(game, owner, PlayToHand(owner, "CS2_231"));
        var newcomer = owner.BoardZone.Single(m => m.Id != old.Id);
        PlayCard(game, owner, PlayToHand(owner, "CS2_062"));
        Check(old.Health == 1 && old.Zone == owner.BoardZone && newcomer.Health == 1 && newcomer.Zone == owner.BoardZone &&
            opposing.Zone == enemy.GraveyardZone,
            "the floor protects friendly minions already in play and played later, while the enemy dies");
        PlayCard(game, owner, PlayToHand(owner, "EX1_316"), newcomer);
        Check(newcomer.AttackDamage == 5 && newcomer.Health == 5, "Power Overwhelming raises the protected Wisp to 5/5");
        Check(game.Process(EndTurnTask.Any(owner)) && newcomer.Zone == owner.GraveyardZone &&
            old[GameTag.HEALTH_MINIMUM] == 0, "Power Overwhelming destroys its target at end of turn and the floor expires");
        PlayCard(game, enemy, PlayToHand(enemy, "CS2_062"));
        Check(old.Zone == owner.GraveyardZone, "the opposing turn's spell can kill the surviving Wisp");
        Check(game.Process(EndTurnTask.Any(enemy)), "begin a fresh friendly turn");
        PlayCard(game, owner, PlayToHand(owner, "CS2_231"));
        var next = owner.BoardZone.Single();
        PlayCard(game, owner, PlayToHand(owner, "CS2_062"));
        Check(next.Zone == owner.GraveyardZone, "the expired controller effect cannot protect later arrivals");
        Console.WriteLine("PASS M7 mechanic NEW1_036 NEW1_036e NEW1_036e2 EX1_316 EX1_316e: friendly damage floor, draw, new arrivals, independent destruction and expiry");
    }

    private static void TanglefurBothHands()
    {
        var game = HeroFight("GILA_900h", wildPool: true);
        var owner = game.Player1;
        var enemy = owner.Opponent;
        var original = owner.HandZone.ToArray();
        var opposing = enemy.HandZone.ToArray();
        PlayCard(game, owner, PlayToHand(owner, "GIL_213"));
        var friendlyRoll = owner.HandZone.Except(original).Single();
        var opposingRoll = enemy.HandZone.Except(opposing).Single();
        Check(friendlyRoll.Id != opposingRoll.Id && friendlyRoll.Controller == owner && opposingRoll.Controller == enemy &&
            new[] { friendlyRoll, opposingRoll }.All(c => c.Card.Type == CardType.MINION && c.Card.Cost == 2 && c.Card.Collectible),
            "Mystic creates a distinct collectible two-cost minion for each hand");
        while (!enemy.HandZone.IsFull) PlayToHand(enemy, "CS2_182");
        original = owner.HandZone.ToArray();
        opposing = enemy.HandZone.ToArray();
        PlayCard(game, owner, PlayToHand(owner, "GIL_213"));
        Check(enemy.HandZone.SequenceEqual(opposing) && owner.HandZone.Except(original).Single().Card.Cost == 2,
            "a full opposing hand does not displace its cards or block the friendly result");
        Console.WriteLine("PASS M7 mechanic GIL_213: separate collectible two-cost minions per owner and opposing full-hand isolation");
    }
}
