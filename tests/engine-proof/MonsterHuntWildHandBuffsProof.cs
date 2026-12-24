using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class MonsterHuntHeroesProof
{
    [GroupProof("monster-hunt-wild-hand-buffs")]
    internal static void VerifyWildHandBuffs()
    {
        var failures = new List<string>();
        foreach (Action proof in new Action[] { RandomHandStats, GrimestreetOutfitter, HiddenCache, BrassKnuckles, WorgenHandForms })
        {
            try { proof(); }
            catch (Exception error) { failures.Add(proof.Method.Name + ": " + error.Message); }
        }
        Check(failures.Count == 0, string.Join("\n", failures));
    }

    private static void RandomHandStats()
    {
        foreach (var (source, enchantment, amount, beastOnly) in new[] {
            ("CFM_334", "CFM_334e", 2, true), ("CFM_338", "CFM_338e", 1, true),
            ("CFM_685", "CFM_685e", 5, false), ("CFM_853", "CFM_853e", 1, false)
        })
        {
            var game = HeroFight("GILA_400h", p1Hand: (beastOnly ? new[] { source, "CS2_168", "CS2_171" } : new[] { source, "CS2_168" }),
                p1Deck: Enumerable.Repeat("CS2_106", 12).ToArray());
            var owner = game.Player1;
            var target = (Minion)owner.HandZone.Single(c => c.Card.Id == (beastOnly ? "CS2_171" : "CS2_168"));
            var nonBeast = beastOnly ? (Minion)owner.HandZone.Single(c => c.Card.Id == "CS2_168") : null;
            var board = PutOnBoard(owner, "CS2_172");
            int attack = target.AttackDamage, health = target.Health;
            PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == source));
            Check(target.Zone == owner.HandZone && target.AttackDamage == attack + amount && target.Health == health + amount &&
                target.AppliedEnchantments?.Any(e => e.Card.Id == enchantment) == true && board.AttackDamage == 3 &&
                (nonBeast == null || nonBeast.AttackDamage == 2 && nonBeast.Health == 1), "the buff affects only the eligible hand minion");
            PlayCard(game, owner, target);
            Check(target.Zone == owner.BoardZone && target.AttackDamage == attack + amount && target.Health == health + amount,
                "the hand buff follows the same minion onto the board");
            Console.WriteLine($"PASS M7 mechanic {source} {enchantment}: hand and tribe filters, printed magnitude, exact actor retains the buff on play");
        }
    }

    private static void GrimestreetOutfitter()
    {
        var game = HeroFight("GILA_400h", p1Hand: new[] { "CFM_753", "CS2_168", "CS2_171" },
            p1Deck: Enumerable.Repeat("CS2_106", 12).ToArray());
        var owner = game.Player1;
        var candidates = owner.HandZone.OfType<Minion>().Where(m => m.Card.Id != "CFM_753")
            .Select(m => (Minion: m, Attack: m.AttackDamage, Health: m.Health)).ToArray();
        var outfitter = (Minion)owner.HandZone.Single(m => m.Card.Id == "CFM_753");
        var weapon = owner.HandZone.First(c => c is Weapon);
        PlayCard(game, owner, outfitter);
        Check(candidates.Length == 2 && candidates.All(c => c.Minion.AttackDamage == c.Attack + 1 && c.Minion.Health == c.Health + 1 &&
            c.Minion.AppliedEnchantments?.Any(e => e.Card.Id == "CFM_753e") == true) && outfitter.AttackDamage == 1 && outfitter.Health == 1 &&
            weapon.AppliedEnchantments?.Any(e => e.Card.Id == "CFM_753e") != true, "Outfitter buffs all hand minions across tribes");
        Console.WriteLine("PASS M7 mechanic CFM_753 CFM_753e: all hand minions gain +1/+1, excluding the source and a hand weapon");
    }

    private static void HiddenCache()
    {
        var game = HeroFight("GILA_400h", p1Hand: new[] { "CFM_026", "CS2_182", "CS2_171" },
            p1Deck: Enumerable.Repeat("CS2_106", 12).ToArray());
        var owner = game.Player1;
        var hidden = owner.HandZone.Single(c => c.Card.Id == "CFM_026");
        var eligible = (Minion)owner.HandZone.Single(c => c.Card.Id == "CS2_182");
        PlayCard(game, owner, hidden);
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "CS2_171"));
        Check(owner.SecretZone.Contains(hidden) && eligible.AttackDamage == 4 && eligible.Health == 5,
            "the owner's minion play does not reveal the Secret");
        Check(game.Process(EndTurnTask.Any(owner)), "the opponent can act");
        PlayCard(game, owner.Opponent, PlayToHand(owner.Opponent, "NEW1_031"));
        Check(owner.SecretZone.Contains(hidden) && owner.Opponent.BoardZone.Count == 1 && eligible.AttackDamage == 4,
            "summoning through a spell does not count as a minion play");
        PlayCard(game, owner.Opponent, PlayToHand(owner.Opponent, "CS2_172"));
        Check(hidden.Zone == owner.GraveyardZone && eligible.AttackDamage == 6 && eligible.Health == 7 &&
            eligible.AppliedEnchantments?.Any(e => e.Card.Id == "CFM_026e") == true, "the opponent's minion play spends the Secret and buffs the held actor");
        Check(game.Process(EndTurnTask.Any(owner.Opponent)), "return to the hunter turn");
        var next = PlayToHand(owner, "CFM_026");
        PlayCard(game, owner, next);
        Check(game.Process(EndTurnTask.Any(owner)), "the opponent can play a minion that transforms as it enters");
        var claw = PlayToHand(owner.Opponent, "EX1_165");
        GiveMana(owner.Opponent);
        var transform = owner.Opponent.Options().First(t => t.Source?.Id == claw.Id && t.ChooseOne == 2);
        Check(game.Process(transform) && owner.Opponent.BoardZone.Any(m => m.Id == claw.Id && m.Card.Id != "EX1_165") &&
            next.Zone == owner.GraveyardZone && eligible.AttackDamage == 8 && eligible.Health == 9,
            "Druid of the Claw's on-play transformation still reveals Hidden Cache");
        var noTarget = HeroFight("GILA_400h", p1Hand: new[] { "CFM_026" }, p1Deck: Enumerable.Repeat("CS2_106", 12).ToArray());
        var hunter = noTarget.Player1;
        var armed = hunter.HandZone.Single(c => c.Card.Id == "CFM_026");
        PlayCard(noTarget, hunter, armed);
        Check(noTarget.Process(EndTurnTask.Any(hunter)), "the opponent can act with no minion to buff");
        PlayCard(noTarget, hunter.Opponent, PlayToHand(hunter.Opponent, "CS2_172"));
        Check(hunter.SecretZone.Contains(armed), "Hidden Cache stays armed with no minion in hand");
        Console.WriteLine("PASS M7 mechanic CFM_026 CFM_026e: enemy play and on-play transformation trigger a +2/+2 hand buff, friendly play, spell summon and empty-filter controls");
    }

    private static void BrassKnuckles()
    {
        var game = HeroFight("GILA_600h", p1Hand: new[] { "CFM_631", "CS2_182", "CS2_171" },
            p1Deck: Enumerable.Repeat("CS2_106", 12).ToArray());
        var owner = game.Player1;
        var weapon = (Weapon)owner.HandZone.Single(c => c.Card.Id == "CFM_631");
        var eligible = (Minion)owner.HandZone.Single(c => c.Card.Id == "CS2_182");
        var boar = (Minion)owner.HandZone.Single(c => c.Card.Id == "CS2_171");
        PlayCard(game, owner, weapon);
        PlayCard(game, owner, boar);
        Check(game.Process(MinionAttackTask.Any(owner, boar, owner.Opponent.Hero)) && eligible.AttackDamage == 4,
            "a minion attack does not trigger Brass Knuckles");
        Check(game.Process(HeroAttackTask.Any(owner, owner.Opponent.Hero)) && eligible.AttackDamage == 5 && eligible.Health == 6,
            "the wielder's hero attack grants +1/+1 to the held minion");
        Check(game.Process(EndTurnTask.Any(owner)), "the opponent can attack");
        PlayCard(game, owner.Opponent, PlayToHand(owner.Opponent, "CS2_106"));
        Check(game.Process(HeroAttackTask.Any(owner.Opponent, owner.Hero)) && eligible.AttackDamage == 5,
            "an opposing weapon attack leaves the hand stats unchanged");
        Check(game.Process(EndTurnTask.Any(owner.Opponent)), "the wielder receives another turn");
        weapon[GameTag.DAMAGE] = weapon[GameTag.DURABILITY] - 1;
        Check(game.Process(HeroAttackTask.Any(owner, owner.Opponent.Hero)) && weapon.Zone == owner.GraveyardZone &&
            eligible.AttackDamage == 6 && eligible.Health == 7 && eligible.AppliedEnchantments?.Count(e => e.Card.Id == "CFM_631e") == 2,
            "the attack that breaks the weapon still buffs the minion once");
        Console.WriteLine("PASS M7 mechanic CFM_631 CFM_631e: friendly hero attack including the last durability, minion and opposing attack controls");
    }

    private static void WorgenHandForms()
    {
        foreach (var (normal, attack, health) in new[] { ("GIL_200", 2, 5), ("GIL_201", 2, 4), ("GIL_202", 3, 8),
            ("GIL_528", 2, 6), ("GIL_529", 1, 4) })
        {
            var game = HeroFight("GILA_400h", p1Hand: new[] { normal });
            var owner = game.Player1;
            var original = (Minion)owner.HandZone.Single(c => c.Card.Id == normal);
            int id = original.Id, slot = original.ZonePosition;
            Generic.AddEnchantmentBlock(game, Cards.FromId("CFM_626e"), original, original);
            original.Cost = 1;
            Check(game.Process(EndTurnTask.Any(owner)), "owner turn ends");
            CheckForm(normal + "t", health + 3, attack);
            Check(game.Process(EndTurnTask.Any(owner.Opponent)), "opposing turn ends");
            CheckForm(normal + "t", health + 3, attack);
            Check(game.Process(EndTurnTask.Any(owner)), "next owner turn ends");
            CheckForm(normal, attack, health + 3);
            Console.WriteLine($"PASS M7 mechanic {normal} {normal}t GIL_200e: both hand forms preserve actor, slot, discounted cost and swap modified stats");

            void CheckForm(string expectedId, int expectedAttack, int expectedHealth)
            {
                var form = (Minion)owner.HandZone.Single(c => c.Id == id);
                Check(form.Card.Id == expectedId && form.AttackDamage == expectedAttack && form.Health == expectedHealth &&
                    form.Cost == 1 && form.ZonePosition == slot,
                    $"expected {expectedId} {expectedAttack}/{expectedHealth} at one mana in slot {slot}, got {form.Card.Id} {form.AttackDamage}/{form.Health} at {form.Cost} in slot {form.ZonePosition}");
            }
        }
    }
}
