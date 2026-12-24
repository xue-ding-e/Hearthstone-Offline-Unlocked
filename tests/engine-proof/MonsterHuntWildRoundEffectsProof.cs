using SabberStoneCore.Enums;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class MonsterHuntHeroesProof
{
    [GroupProof("monster-hunt-wild-round-effects")]
    internal static void VerifyWildRoundEffects()
    {
        var failures = new List<string>();
        foreach (Action proof in new Action[] { CoinProvenance, BothTurnGrowth, ElementalChain, OverloadAndEndTurnTotem,
            GeneratedSpells, DreamsAndElusive, UnattackableMinions })
        {
            try { proof(); }
            catch (Exception error) { failures.Add(proof.Method.Name + ": " + error.Message); }
        }
        Check(failures.Count == 0, string.Join("\n", failures));
    }

    private static void CoinProvenance()
    {
        var game = HeroFight("GILA_500h3", startingBoard: new[] { "GVG_028" }, p2Board: new[] { "GVG_028" });
        var owner = game.Player1;
        var enemy = owner.Opponent;
        int originalOwnerHand = owner.HandZone.Count;
        int originalEnemyHand = enemy.HandZone.Count;
        PlayCard(game, owner, PlayToHand(owner, "GAME_005"));
        Check(owner.BaseMana == 10 && owner.TemporaryMana == 1 && owner.HandZone.Count == originalOwnerHand + 1 &&
            enemy.HandZone.Count == originalEnemyHand + 1 && enemy.HandZone.Last().Card.Id == "GAME_005",
            "The Coin grants temporary mana and the opposing Gallywix copies it and pays out his Coin");
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "GVG_028t"));
        Check(owner.BaseMana == 10 && owner.TemporaryMana == 2 && owner.HandZone.Count == originalOwnerHand &&
            enemy.HandZone.Count == originalEnemyHand + 1 && enemy.HandZone.All(c => c.Card.Id != "GVG_028t"),
            "Gallywix's Coin grants temporary mana without generating copies or payments");
        Check(game.Process(EndTurnTask.Any(owner)) && game.Process(EndTurnTask.Any(enemy)) &&
            owner.TemporaryMana == 0 && owner.BaseMana == 10, "both crystals expire");
        Console.WriteLine("PASS M7 mechanic GAME_005 GVG_028t: temporary mana, opposing Gallywix copy and payment, special Coin suppresses recursion");
    }

    private static void BothTurnGrowth()
    {
        var game = HeroFight("GILA_900h", startingBoard: new[] { "NEW1_038", "tt_004", "CS2_231" },
            p2Board: new[] { "CS2_231" });
        var owner = game.Player1;
        var enemy = owner.Opponent;
        var machine = (Minion)PlayToHand(owner, "GVG_103");
        var gruul = owner.BoardZone.Single(m => m.Card.Id == "NEW1_038");
        var ghoul = owner.BoardZone.Single(m => m.Card.Id == "tt_004");
        PlayCard(game, owner, machine);
        int machineAttack = machine.AttackDamage;
        PlayCard(game, owner, PlayToHand(owner, "CS2_008"), owner.BoardZone.Single(m => m.Card.Id == "CS2_231"));
        Check(ghoul.AttackDamage == ghoul.Card.ATK + 1 && HasAttachment(ghoul, "tt_004o"),
            "a friendly death activates Ghoul and attaches Cannibalize");
        PlayCard(game, owner, PlayToHand(owner, "CS2_008"), enemy.BoardZone.Single());
        Check(ghoul.AttackDamage == ghoul.Card.ATK + 2, "an opposing death increases the Ghoul's Attack again");
        Check(game.Process(EndTurnTask.Any(owner)) && machine.AttackDamage == machineAttack + 1 &&
            HasAttachment(machine, "GVG_076a") && gruul.AttackDamage == gruul.Card.ATK + 1 && HasAttachment(gruul, "NEW1_038o"),
            "Gruul grows at the friendly end and Micro Machine at the opposing start");
        Check(game.Process(EndTurnTask.Any(enemy)) && machine.AttackDamage == machineAttack + 2 &&
            gruul.AttackDamage == gruul.Card.ATK + 2 && gruul.BaseHealth == gruul.Card.Health + 2,
            "the paired start and end triggers also resolve in the other direction");
        Console.WriteLine("PASS M7 mechanic GVG_103 GVG_076a NEW1_038 NEW1_038o tt_004 tt_004o: exact growth across both turn boundaries and minion death");
    }

    private static void ElementalChain()
    {
        var game = HeroFight("GILA_900h", startingBoard: new[] { "CS2_142" }, p2Board: new[] { "GILA_601", "CS2_182" });
        var owner = game.Player1;
        var enemy = owner.Opponent;
        var stoneshaper = (Minion)PlayToHand(owner, "UNG_070");
        PlayCard(game, owner, stoneshaper);
        Check(!stoneshaper.HasTaunt && !stoneshaper.HasDivineShield, "no prior Elemental leaves Stoneshaper unbuffed");
        PlayCard(game, owner, PlayToHand(owner, "UNG_021"));
        Check(owner.HandZone.All(c => c.Card.Id != "UNG_018"), "Steam Surger cannot use its own Elemental play");
        Check(game.Process(EndTurnTask.Any(owner)) && game.Process(EndTurnTask.Any(enemy)), "begin a turn after Steam Surger");
        stoneshaper = (Minion)PlayToHand(owner, "UNG_070");
        PlayCard(game, owner, stoneshaper);
        Check(stoneshaper.HasTaunt && stoneshaper.HasDivineShield && HasAttachment(stoneshaper, "UNG_070e"),
            "the previous turn's Elemental gives the distinct Taunt and shield attachment");
        var surger = PlayToHand(owner, "UNG_021");
        PlayCard(game, owner, surger);
        var flame = owner.HandZone.Single(c => c.Card.Id == "UNG_018");
        var health = enemy.Hero.Health;
        PlayCard(game, owner, flame, enemy.Hero);
        var token = owner.HandZone.Single(c => c.Card.Id == "UNG_809t1");
        Check(enemy.Hero.Health == health - 3 && token.Card.ATK == 1 && token.Card.Health == 2 &&
            token.Card.IsRace(Race.ELEMENTAL), "Flame Geyser scales the damage and creates the printed Elemental token");
        var blazecaller = PlayToHand(owner, "UNG_847");
        GiveMana(owner);
        Check(!PlayOptions(blazecaller).Any(p => p.Target is Minion m && m.Untouchable), "Blazecaller cannot select the Cannon");
        PlayCard(game, owner, blazecaller, enemy.Hero);
        Check(enemy.Hero.Health == health - 8, "Blazecaller deals exactly five independently of Spell Damage");
        Console.WriteLine("PASS M7 mechanic UNG_070 UNG_070e UNG_021 UNG_018 UNG_847: prior-turn Elemental provenance, defensive attachment, generated damage and target filtering");
    }

    private static void OverloadAndEndTurnTotem()
    {
        var game = HeroFight("GILA_900h", startingBoard: Enumerable.Repeat("GILA_601", 4).ToArray());
        var owner = game.Player1;
        var enemy = owner.Opponent;
        var golem = (Minion)PlayToHand(owner, "AT_052");
        PlayCard(game, owner, golem);
        Check(golem.Card.IsRace(Race.TOTEM) && golem.AttackDamage == 3 && golem.Health == 4 && owner.OverloadOwed == 1,
            "Totem Golem enters with the printed tribe and stats and accrues one Overload");
        PlayCard(game, owner, PlayToHand(owner, "UNG_201"));
        Check(game.Process(EndTurnTask.Any(owner)) && owner.BoardZone.Single(m => m.Card.Id == "UNG_201t").Health == 1,
            "Primalfin's end-turn Murloc uses the last available slot");
        Check(game.Process(EndTurnTask.Any(enemy)) && owner.OverloadLocked == 1 && owner.OverloadOwed == 0 &&
            owner.BoardZone.Count(m => m.Card.Id == "UNG_201t") == 1, "Overload moves to the next turn and the opposing end summons nothing");
        Check(game.Process(EndTurnTask.Any(owner)) && owner.BoardZone.Count(m => m.Card.Id == "UNG_201t") == 1,
            "a full board denies a second Murloc");
        Check(game.Process(EndTurnTask.Any(enemy)) && owner.OverloadLocked == 0, "the spent Overload lock expires");
        Console.WriteLine("PASS M7 mechanic AT_052 UNG_201 UNG_201t: exact Overload cycle, friendly end-step summon and board capacity");
    }

    private static void GeneratedSpells()
    {
        var game = HeroFight("GILA_900h", startingBoard: new[] { "CS2_142" });
        var owner = game.Player1;
        PlayCard(game, owner, PlayToHand(owner, "ICC_069"));
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "CS2_027"));
        Check(owner.BoardZone.Count(m => m.Card.Id == "CS2_mirror" && m.HasTaunt && m.AttackDamage == 0 && m.Health == 2) == 2,
            "Conjurer produces the spell that summons the pair of Taunt tokens");
        PlayCard(game, owner, PlayToHand(owner, "UNG_058"));
        var petal = owner.HandZone.Single(c => c.Card.Id == "UNG_057t1");
        var opponent = owner.Opponent.Hero;
        var health = opponent.Health;
        PlayCard(game, owner, petal, opponent);
        Check(opponent.Health == health - 2 && petal.Zone == owner.GraveyardZone, "the generated Razorpetal deals one plus Spell Damage");
        Console.WriteLine("PASS M7 mechanic ICC_069 UNG_058 UNG_057t1: generated Mirror Image and Razorpetal play correctly through their actual legal tasks");
    }

    private static void DreamsAndElusive()
    {
        var game = HeroFight("GILA_900h", startingBoard: new[] { "EX1_572", "CS2_142" },
            p2Board: new[] { "CS2_200", "GILA_601" });
        var owner = game.Player1;
        var enemy = owner.Opponent;
        var ysera = owner.BoardZone.First();
        var ogre = enemy.BoardZone.First();
        var cannon = enemy.BoardZone.Last();
        foreach (string id in new[] { "DREAM_01", "NEW1_023", "UNG_852" })
        {
            var elusive = PlayToHand(owner, id);
            PlayCard(game, owner, elusive);
            var fireball = PlayToHand(owner, "CS2_029");
            GiveMana(owner);
            Check(!PlayOptions(fireball).Any(p => p.Target?.Id == elusive.Id), id + " cannot be targeted by a friendly spell");
            owner.HandZone.Remove(fireball);
        }
        var awake = PlayToHand(owner, "DREAM_02");
        PlayCard(game, owner, awake);
        Check(ysera.Damage == 0 && cannon.Damage == 0 && ogre.Damage == 6 &&
            owner.Hero.Damage == 6 && enemy.Hero.Damage == 6 &&
            owner.BoardZone.All(m => m.Card.Id is "EX1_572" or "UNG_852"),
            "the untargeted spell hits Elusive characters, both heroes and the Ogre, while excluding Ysera and the Cannon");
        Console.WriteLine("PASS M7 mechanic DREAM_01 DREAM_02 NEW1_023 UNG_852: Elusive blocks targeted spells but not area damage, Ysera and Cannon exclusions");
    }

    private static void UnattackableMinions()
    {
        foreach (string id in new[] { "EX1_045", "UNG_844" })
        {
            var game = HeroFight("GILA_900h");
            var owner = game.Player1;
            var minion = (Minion)PlayToHand(owner, id);
            PlayCard(game, owner, minion);
            Check(game.Process(EndTurnTask.Any(owner)) && game.Process(EndTurnTask.Any(owner.Opponent)), "clear summoning sickness");
            Check(!owner.Options().Any(t => t.PlayerTaskType == PlayerTaskType.MINION_ATTACK && t.Source.Id == minion.Id),
                id + " remains unable to attack");
            PlayCard(game, owner, PlayToHand(owner, "EX1_332"), minion);
            Check(owner.Options().Any(t => t.PlayerTaskType == PlayerTaskType.MINION_ATTACK && t.Source.Id == minion.Id),
                id + " can legally attack once Silenced");
            Console.WriteLine($"PASS M7 mechanic {id}: attack option is blocked after summoning sickness and restored by Silence");
        }
    }
}
