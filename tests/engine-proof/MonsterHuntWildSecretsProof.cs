using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Model.RandomPools;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class MonsterHuntHeroesProof
{
    [GroupProof("monster-hunt-wild-secrets")]
    internal static void VerifyWildSecrets()
    {
        var failures = new List<string>();
        foreach (Action proof in new Action[] { PlayedAndPlacedSecrets, KeysmithPlacement, SecretCostsAndTargets,
            SecretMinionDamage, ExplosiveRunesAfterFaceless, CopySecrets, DeathToHandSecrets,
            RedirectedAttacks, AttackSecretCapacity, DamagePreventionSecrets, FlareCoverage })
        {
            try { proof(); }
            catch (Exception error) { failures.Add(proof.Method.Name + ": " + error.Message); }
        }
        Check(failures.Count == 0, string.Join("\n", failures));
    }

    private static void PlayedAndPlacedSecrets()
    {
        var game = HeroFight("GILA_400h", startingBoard: new[] { "ICC_204", "GILA_507", "GILA_907" },
            p1Hand: new[] { "EX1_610", "EX1_611", "LOOT_080", "CFM_760" });
        var owner = game.Player1;
        var stone = owner.HandZone.Single(c => c.Card.Id == "LOOT_080");
        var runner = owner.HandZone.Single(c => c.Card.Id == "CFM_760");
        var hunter = owner.BoardZone.Single(m => m.Card.Id == "GILA_507");
        var clockwork = owner.BoardZone.Single(m => m.Card.Id == "GILA_907");
        int cost = runner.Cost;
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "EX1_610"));
        Check(owner.SecretZone.Count == 2 && owner.SecretZone.All(s => s.Card.Class == CardClass.HUNTER) &&
            runner.Cost == cost - 2 && hunter.SpellPower == 2 && clockwork.AttackDamage == 2 &&
            owner.HandZone.Single(c => c.Id == stone.Id).Card.Id == "LOOT_080t2",
            $"Putricide puts one distinct Secret into play. Secrets {owner.SecretZone.Count}, Runner {runner.Cost}, Hunter {hunter.SpellPower}, Clockwork {clockwork.AttackDamage}, Spellstone {game.IdEntityDic[stone.Id].Card.Id}");
        var auto = HeroFight("GILA_400h", startingBoard: new[] { "ICC_204", "GILA_507" },
            p1Hand: new[] { "LOOT_080", "CFM_760" });
        owner = auto.Player1;
        var automaticSecret = PlayToHand(owner, "EX1_610");
        Check(AutoPlayRules.Play(automaticSecret, owner.BoardZone.First()), "the automatic Secret casts normally");
        Check(owner.SecretZone.Single().Id == automaticSecret.Id && owner.HandZone.Any(c => c.Card.Id == "LOOT_080") &&
            owner.HandZone.Single(c => c.Card.Id == "CFM_760").Cost == 6,
            "a cast from an effect neither recruits Putricide nor counts as a Secret play");
        Console.WriteLine("PASS M7 mechanic ICC_204 CFM_760: one paid Secret play, generated board placement, and automatic cast control");

        foreach (int wolves in new[] { 2, 3, 4 })
        {
            var fight = HeroFight("GILA_400h", p1Hand: new[] { "LOOT_080", "EX1_610", "EX1_611" },
                startingBoard: Enumerable.Repeat("GILA_601", 7 - wolves).ToArray());
            owner = fight.Player1;
            stone = owner.HandZone.Single(c => c.Card.Id == "LOOT_080");
            string[] secrets = { "EX1_610", "EX1_611" };
            foreach (string secret in secrets.Take(wolves - 2))
                PlayCard(fight, owner, owner.HandZone.Single(c => c.Card.Id == secret));
            var upgraded = owner.HandZone.Single(c => c.Id == stone.Id);
            Check(upgraded.Card.Id == new[] { "LOOT_080", "LOOT_080t2", "LOOT_080t3" }[wolves - 2] && upgraded.Cost == 5,
                "each paid Secret upgrades the same five-mana hand actor once");
            PlayCard(fight, owner, upgraded);
            Check(owner.BoardZone.Interactable.Count(m => m.Card.Id == "LOOT_077t" && m.Health == 3 && m.AttackDamage == 3) == wolves,
                "each Spellstone form summons its exact Wolves");
        }
        Console.WriteLine("PASS M7 mechanic LOOT_080 LOOT_080t2 LOOT_080t3 LOOT_077t: both hand upgrades and all three Wolf counts");
    }

    private static void KeysmithPlacement()
    {
        var game = HeroFight("GILA_500h3", startingBoard: new[] { "GILA_507", "GILA_907" },
            p1Hand: new[] { "GIL_116", "LOOT_080", "CFM_760" }, wildPool: true);
        var owner = game.Player1;
        var keysmith = owner.HandZone.Single(c => c.Card.Id == "GIL_116");
        var pool = MatchRandomPool.For(game, PoolDestination.Other, keysmith);
        var pinned = pool.Secrets(owner.HeroClass);
        if (pinned.Count == 0) pinned = pool.Secrets(CardClass.MAGE);
        var existing = PlayToHand(owner, pinned.First().Id);
        PlayCard(game, owner, existing);
        PlayCard(game, owner, keysmith);
        Check(owner.Choice != null, "Keysmith opens a Discover in the Wild encounter pool");
        var offers = owner.Choice.Choices.Select(id => game.IdEntityDic[id]).ToArray();
        Check(offers.Length is 2 or 3 && offers.Select(c => c.Card.Id).Distinct().Count() == offers.Length &&
            offers.All(c => pinned.Contains(c.Card) && !c.Card.IsSameCardAs(existing.Card)),
            $"Tess discovers distinct pinned Secrets excluding the one already active: {string.Join(", ", offers.Select(c => c.Card.Id))}");
        foreach (var resumed in new[] { game, Game.LoadSnapshot(game.SaveSnapshot()) })
        {
            owner = resumed.Player1;
            ChooseFirst(resumed);
            Check(owner.SecretZone.Any(s => s.Id == offers[0].Id && s.ActivatedTrigger != null && s.IsExhausted) &&
                owner.BoardZone.Single(m => m.Card.Id == "GILA_507").SpellPower == 2 &&
                owner.BoardZone.Single(m => m.Card.Id == "GILA_907").AttackDamage == 2 &&
                owner.HandZone.Any(c => c.Card.Id == "LOOT_080t2") && owner.HandZone.Single(c => c.Card.Id == "CFM_760").Cost == 4,
                "Keysmith places the chosen Secret without increasing casts, plays or hand upgrades");
        }
        Console.WriteLine("PASS M7 mechanic GIL_116: class-aware distinct Discover, armed choice, no cast or play, saved-choice recovery");
    }

    private static void SecretCostsAndTargets()
    {
        var game = HeroFight("GILA_400h", startingBoard: new[] { "KAR_006" }, p2Board: new[] { "GILA_601", "CS2_182" },
            p1Hand: new[] { "EX1_610", "EX1_289", "KAR_092", "CS2_029" });
        var owner = game.Player1;
        var valet = owner.HandZone.Single(c => c.Card.Id == "KAR_092");
        GiveMana(owner);
        Check(PlayOptions(valet).Any() && PlayOptions(valet).All(t => t.Target == null),
            "Valet is playable without a target while no friendly Secret is active");
        Check(owner.HandZone.Where(c => c.Card.IsSecret).All(c => c.Cost == 0) && owner.HandZone.Single(c => c.Card.Id == "CS2_029").Cost == 4,
            "Huntress discounts Secrets across classes only");
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "EX1_610"));
        var victim = owner.Opponent.BoardZone.Single(m => !m.Untouchable);
        Check(PlayOptions(valet).Any(t => t.Target?.Id == victim.Id) && PlayOptions(valet).All(t => t.Target?.Card.Id != "GILA_601"),
            "a friendly Secret enables Valet's target while enemy Cannons stay untargetable");
        PlayCard(game, owner, valet, victim);
        Check(victim.Damage == 3, "Valet deals exactly three");
        owner.BoardZone.Single(m => m.Card.Id == "KAR_006").Silence();
        game.AuraUpdate();
        Check(owner.HandZone.Single(c => c.Card.Id == "EX1_289").Cost == 3, "Silence restores printed Secret cost");
        Console.WriteLine("PASS M7 mechanic KAR_006 KAR_092: cross-class Secret cost, Silence, and Secret-conditioned targeting");
    }

    private static void SecretMinionDamage()
    {
        foreach (var (secret, minion, spellPower, damage, survives) in new[] {
            ("EX1_609", "CS2_200", false, 0, true), ("EX1_609", "CS2_200", true, 0, false),
            ("LOOT_101", "EX1_020", false, 5, true), ("LOOT_101", "EX1_020", true, 6, true),
            ("LOOT_101", "CS2_182", false, 1, false), ("LOOT_101", "CS2_182", true, 2, false)
        })
        {
            var game = HeroFight("GILA_900h", startingBoard: spellPower ? new[] { "CS2_142" } : null,
                p2Board: new[] { "GILA_601", "EX1_284" }, p1Hand: new[] { secret });
            var owner = game.Player1;
            var trap = owner.HandZone.Single(c => c.Card.Id == secret);
            PlayCard(game, owner, trap);
            Check(game.Process(EndTurnTask.Any(owner)), "begin the opposing minion play");
            var enemy = owner.Opponent;
            var victim = (Minion)PlayToHand(enemy, minion);
            PlayCard(game, enemy, victim);
            Check((victim.Zone == enemy.BoardZone) == survives && enemy.Hero.Damage == damage && !victim.HasDivineShield &&
                enemy.BoardZone.Single(m => m.Untouchable).Damage == 0 && trap.Zone == owner.GraveyardZone,
                $"{secret} resolves against {minion} with friendly Spell Damage={spellPower}, hero damage {enemy.Hero.Damage}");
            if (secret == "EX1_609") Check(victim.Damage == (spellPower ? 7 : 6), "Snipe deals six plus the owner’s Spell Damage");
        }
        Console.WriteLine("PASS M7 mechanic EX1_609 LOOT_101: source-side Spell Damage, excess split, Divine Shield, and Cannon protection");
    }

    private static void ExplosiveRunesAfterFaceless()
    {
        foreach (int copiedHealth in new[] { 8, 4 })
        {
            var game = HeroFight("GILA_900h", p1Hand: new[] { "LOOT_101" }, p2Board: new[] { "EX1_561" });
            var owner = game.Player1;
            var enemy = owner.Opponent;
            var target = enemy.BoardZone.Single();
            target.Damage = 8 - copiedHealth;
            var secret = owner.HandZone.Single(c => c.Card.Id == "LOOT_101");
            PlayCard(game, owner, secret);
            Check(game.Process(EndTurnTask.Any(owner)), "begin the opposing Faceless play");
            var faceless = PlayToHand(enemy, "EX1_564");
            PlayCard(game, enemy, faceless, target);
            var copy = (Minion)game.IdEntityDic[faceless.Id];
            Check(secret.Zone == owner.GraveyardZone && copy.Card.Id == target.Card.Id &&
                enemy.Hero.Damage == Math.Max(0, 6 - copiedHealth) &&
                (copiedHealth == 8 ? copy.Zone == enemy.BoardZone && copy.AttackDamage == 8 && copy.Health == 2 :
                    copy.Zone == enemy.GraveyardZone),
                "Runes resolves after Faceless copies the target's current Health");
        }
        Console.WriteLine("PASS M7 mechanic LOOT_101 EX1_564: Runes uses the copied minion's current Health");
    }

    private static void CopySecrets()
    {
        var game = HeroFight("GILA_900h", p1Hand: new[] { "EX1_294", "ICC_082" });
        var owner = game.Player1;
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "EX1_294"));
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "ICC_082"));
        while (owner.HandZone.Count < 9) PlayToHand(owner, "CS2_106");
        var previousHand = owner.HandZone.Select(c => c.Id).ToHashSet();
        Check(game.Process(EndTurnTask.Any(owner)), "begin the enemy minion play");
        var enemy = owner.Opponent;
        var minion = PlayToHand(enemy, "CS2_182");
        PlayCard(game, enemy, minion);
        var mirrored = owner.BoardZone.Single();
        Check(mirrored.Id != minion.Id && mirrored.Card.Id == "CS2_182" && mirrored.Health == 5 && owner.HandZone.IsFull &&
            owner.HandZone.Single(c => !previousHand.Contains(c.Id)).Card.Id == "CS2_182" && owner.SecretZone.IsEmpty,
            "Mirror Entity summons a fresh actor and Frozen Clone fills the available hand slot");
        Console.WriteLine("PASS M7 mechanic EX1_294 ICC_082: simultaneous board copy and hand copies across a hand cap");
    }

    private static void RedirectedAttacks()
    {
        foreach (string id in new[] { "EX1_533", "LOOT_079", "LOOT_210" })
        {
            var game = HeroFight("GILA_500h3", p1Hand: new[] { id }, p2Board: new[] { "CS2_182", "CS2_231", "GILA_601" });
            var owner = game.Player1;
            var enemy = owner.Opponent;
            var trap = owner.HandZone.Single(c => c.Card.Id == id);
            PlayCard(game, owner, trap);
            Check(game.Process(EndTurnTask.Any(owner)), "begin enemy attack turn");
            var attacker = enemy.BoardZone.Single(m => m.Card.Id == "CS2_231");
            attacker[GameTag.ATK] = 2;
            Check(game.Process(MinionAttackTask.Any(enemy, attacker, owner.Hero)), "original hero attack is legal");
            Check(trap.Zone == owner.GraveyardZone && owner.Hero.Damage == 0 &&
                enemy.BoardZone.Single(m => m.Untouchable).Damage == 0, id + " redirects from hero and preserves Cannon");
            if (id == "LOOT_079")
                Check(owner.BoardZone.Concat(owner.GraveyardZone.OfType<Minion>()).Single().Card.Cost == 3,
                    "Wandering Monster summons an exact three-cost defender");
            if (id == "LOOT_210")
                Check(enemy.BoardZone.Single(m => m.Card.Id == "CS2_182").Damage == 2,
                    "Sudden Betrayal must hit the ordinary immediate neighbor");
        }
        var lone = HeroFight("GILA_500h3", p1Hand: new[] { "LOOT_210" }, p2Board: new[] { "CS2_182", "GILA_601" });
        var tess = lone.Player1;
        var betrayal = tess.HandZone.Single(c => c.Card.Id == "LOOT_210");
        PlayCard(lone, tess, betrayal);
        Check(lone.Process(EndTurnTask.Any(tess)) &&
            lone.Process(MinionAttackTask.Any(tess.Opponent, tess.Opponent.BoardZone.First(), tess.Hero)) &&
            betrayal.Zone == tess.SecretZone && tess.Hero.Damage == 4, "a lone attacker beside a Cannon leaves Sudden Betrayal armed");
        Console.WriteLine("PASS M7 mechanic EX1_533 LOOT_079 LOOT_210: attack redirects, summon cost, Cannon exclusion, and missing-neighbor control");
    }

    private static void DeathToHandSecrets()
    {
        foreach (string id in new[] { "FP1_018", "LOOT_204" })
        {
            var game = HeroFight("GILA_500h3", startingBoard: new[] { "CS2_182", "CS2_120", "CS2_171" }, p1Hand: new[] { id });
            var owner = game.Player1;
            var secret = owner.HandZone.Single(c => c.Card.Id == id);
            PlayCard(game, owner, secret);
            KillDeathrattleSubject(game, owner.BoardZone.Single(m => m.Card.Id == "CS2_171"));
            Check(secret.Zone == owner.SecretZone, id + " stays armed during its owner's turn");
            while (!owner.HandZone.IsFull) PlayToHand(owner, "CS2_106");
            Check(game.Process(EndTurnTask.Any(owner)), "begin hostile deaths");
            var discarded = owner.BoardZone.Single(m => m.Card.Id == "CS2_120");
            KillDeathrattleSubject(game, discarded);
            Check(discarded.Zone == owner.GraveyardZone && secret.Zone == owner.SecretZone && owner.HandZone.IsFull,
                id + " stays armed when there is no hand space");
            owner.HandZone.Remove(owner.HandZone.Last());
            var minion = owner.BoardZone.Single();
            var previous = owner.HandZone.Select(c => c.Id).ToHashSet();
            KillDeathrattleSubject(game, minion);
            var result = owner.HandZone.Single(c => !previous.Contains(c.Id));
            Check(secret.Zone == owner.GraveyardZone && result.Card.Id == "CS2_182" && ((Minion)result).Damage == 0 &&
                (id == "FP1_018" ? result.Id != minion.Id && minion.Zone == owner.GraveyardZone && result.Cost == 4 :
                    result.Id == minion.Id && result.Cost == 2 &&
                    result.AppliedEnchantments.Any(e => e.Card.Id == "LOOT_204e")),
                $"{id} uses the last space with the expected actor and cost");
            Console.WriteLine($"PASS M7 mechanic {id}{(id == "LOOT_204" ? " LOOT_204e" : "")}: opposing-turn death and last-slot versus full-hand behavior");
        }
    }

    private static void AttackSecretCapacity()
    {
        foreach (var (id, token) in new[] { ("EX1_130", "EX1_130a"), ("EX1_554", "EX1_554t") })
        {
            foreach (bool full in new[] { false, true })
            {
                var game = HeroFight("GILA_400h", p1Hand: new[] { id },
                    startingBoard: new[] { "CS2_182" }.Concat(Enumerable.Repeat("GILA_601", full ? 6 : 5)).ToArray(),
                    p2Board: new[] { "CS2_182" });
                var owner = game.Player1;
                var trap = owner.HandZone.Single(c => c.Card.Id == id);
                var victim = owner.BoardZone.Interactable.Single();
                PlayCard(game, owner, trap);
                Check(game.Process(EndTurnTask.Any(owner)), "begin opponent's attack turn");
                Check(game.Process(MinionAttackTask.Any(owner.Opponent, owner.Opponent.BoardZone.Single(), victim)), "attack the chosen minion");
                var created = owner.BoardZone.Concat(owner.GraveyardZone.OfType<Minion>()).Where(m => m.Card.Id == token).ToArray();
                Check(created.Length == (full ? 0 : 1) && (trap.Zone == owner.SecretZone) == full &&
                    victim.Damage == (!full && id == "EX1_130" ? 0 : 4),
                    $"{id} respects the last slot and remains armed on a full board");
            }
        }
        Console.WriteLine("PASS M7 mechanic EX1_130 EX1_130a EX1_554 EX1_554t: last-slot summon, original target, and full-board boundaries");
    }

    private static void DamagePreventionSecrets()
    {
        foreach (var (id, hp, expected, armor) in new[] {
            ("EX1_289", 20, 20, 4), ("EX1_594", 20, 20, 0), ("EX1_610", 20, 20, 0),
            ("EX1_295", 3, 3, 0), ("EX1_132", 20, 16, 0), ("LOOT_214", 20, 16, 0)
        })
        {
            var game = HeroFight("GILA_900h", p1Hand: new[] { id }, p2Board: new[] { "CS2_182", "GILA_601" }, playerHealth: hp);
            var owner = game.Player1;
            var enemy = owner.Opponent;
            var secret = owner.HandZone.Single(c => c.Card.Id == id);
            PlayCard(game, owner, secret);
            Check(game.Process(EndTurnTask.Any(owner)), "begin the opposing attack turn");
            var attacker = enemy.BoardZone.Interactable.Single();
            if (id == "EX1_610") attacker.Damage = 3;
            Check(game.Process(MinionAttackTask.Any(enemy, attacker, owner.Hero)) && secret.Zone == owner.GraveyardZone &&
                owner.Hero.Health == expected && owner.Hero.Armor == armor, id + " resolves at its advertised attack/damage boundary");
            Check(enemy.Hero.Damage == (id == "EX1_132" ? 4 : id == "EX1_610" ? 2 : 0) &&
                enemy.BoardZone.Single(m => m.Untouchable).Damage == 0, id + " applies its stated enemy damage and preserves Cannon");
            if (id is "EX1_295" or "LOOT_214")
            {
                string enchantment = id == "EX1_295" ? "EX1_295o" : "LOOT_214e";
                Check(owner.Hero.IsImmune && HasAttachment(owner.Hero, enchantment), id + " grants immunity after the triggering event");
                Check(game.Process(EndTurnTask.Any(enemy)) && !owner.Hero.IsImmune && !HasAttachment(owner.Hero, enchantment),
                    id + " expires at the attacker's turn boundary");
            }
        }
        Console.WriteLine("PASS M7 mechanic EX1_289 EX1_594 EX1_610 EX1_295 EX1_295o EX1_132 LOOT_214 LOOT_214e: armor, cancelled attack, retaliation and temporary immunity");
    }

    private static void FlareCoverage()
    {
        var game = HeroFight("GILA_900h", startingBoard: new[] { "EX1_010", "GILA_601" },
            p2Board: new[] { "EX1_010" }, p1Hand: new[] { "EX1_544", "EX1_289" });
        var owner = game.Player1;
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "EX1_289"));
        Check(game.Process(EndTurnTask.Any(owner)), "arm enemy Secret");
        PlayCard(game, owner.Opponent, PlayToHand(owner.Opponent, "EX1_610"));
        Check(game.Process(EndTurnTask.Any(owner.Opponent)), "return to Flare's turn");
        int deck = owner.DeckZone.Count;
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "EX1_544"));
        Check(owner.DeckZone.Count == deck - 1 && owner.SecretZone.Single().Card.Id == "EX1_289" &&
            owner.Opponent.SecretZone.IsEmpty && owner.BoardZone.Concat(owner.Opponent.BoardZone).All(m => !m.HasStealth),
            "Flare removes both sides' Stealth and only the enemy Secret, then draws");
        Console.WriteLine("PASS M7 mechanic EX1_544: both boards lose Stealth, friendly Secret survives, and one draw");
    }
}
