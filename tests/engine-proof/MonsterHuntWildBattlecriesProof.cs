using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class MonsterHuntHeroesProof
{
    [GroupProof("monster-hunt-wild-battlecries")]
    internal static void VerifyWildBattlecries()
    {
        var failures = new List<string>();
        foreach (Action proof in new Action[] { ComboTargets, ComboBodies, WeaponBattlecries, HandSizeEffects })
        {
            try { proof(); }
            catch (Exception error) { failures.Add(proof.Method.Name + ": " + error.Message); }
        }
        Check(failures.Count == 0, string.Join("\n", failures));
    }

    private static bool HasAttachment(IPlayable playable, string cardId) =>
        playable.AppliedEnchantments?.Any(effect => effect.Card.Id == cardId) == true;

    private static void ComboTargets()
    {
        foreach (string id in new[] { "EX1_134", "ICC_809", "UNG_064" })
        foreach (bool combo in new[] { false, true })
        {
            var game = HeroFight("GILA_400h", p1Hand: new[] { id, "CS2_008" }, startingBoard: new[] { "CS2_182", "GILA_601" },
                p2Board: new[] { "GILA_601", "CS2_200" }, wildPool: true);
            var player = game.Player1;
            var enemy = player.Opponent;
            var yeti = player.BoardZone.First();
            var ogre = enemy.BoardZone.Last();
            var source = player.HandZone.Single(c => c.Card.Id == id);
            UseHeroPower(game, player);
            if (combo) PlayCard(game, player, player.HandZone.Single(c => c.Card.Id == "CS2_008"), enemy.Hero);
            GiveMana(player);
            var targets = PlayOptions(source).Select(option => option.Target?.Id ?? 0).ToHashSet();
            ICharacter target = id == "ICC_809" ? yeti : ogre;
            Check(targets.Count > 0 && (combo ? targets.Contains(target.Id) && !targets.Contains(0) &&
                    !targets.Overlaps(player.BoardZone.Concat(enemy.BoardZone).Where(m => m.Card.Id == "GILA_601").Select(m => m.Id))
                : targets.SetEquals(new[] { 0 })), id + " exposes only eligible targets after a card play, and ignores a Hero Power");
            if (combo) Check(id == "EX1_134" ? targets.Contains(enemy.Hero.Id) : !targets.Contains(enemy.Hero.Id), id + " uses its authored target type");
            if (id == "ICC_809") Check(!targets.Contains(ogre.Id), "Plague Scientist excludes opposing minions");
            PlayCard(game, player, source, combo ? target : null);
            Check(id switch {
                "EX1_134" => ogre.Damage == (combo ? 2 : 0),
                "ICC_809" => yeti.Poisonous == combo && HasAttachment(yeti, "ICC_809e") == combo,
                _ => (ogre.Zone == enemy.GraveyardZone) == combo
            }, id + " applies the correct Combo outcome to the chosen actor");
        }
        Console.WriteLine("PASS M7 mechanic EX1_134 ICC_809 ICC_809e UNG_064: active and inactive targets, Cannon exclusion, damage, Poisonous and destruction");
    }

    private static void ComboBodies()
    {
        foreach (string id in new[] { "EX1_131", "EX1_613", "OG_070" })
        foreach (bool combo in new[] { false, true })
        {
            var game = HeroFight("GILA_400h", p1Hand: new[] { id, "CS2_008", "GAME_005" }, startingBoard: new[] { "CS2_182" });
            var player = game.Player1;
            var enemy = player.Opponent;
            var source = player.HandZone.Single(c => c.Card.Id == id);
            if (combo)
            {
                ComplexTask.PlaceSecret((Spell)Entity.FromCard(enemy, Cards.FromId("EX1_287")));
                PlayCard(game, player, player.HandZone.Single(c => c.Card.Id == "CS2_008"), enemy.Hero);
                Check(enemy.Hero.Damage == 0 && enemy.SecretZone.IsEmpty, "Counterspell stops Moonfire but the action was played");
                PlayCard(game, player, player.HandZone.Single(c => c.Card.Id == "GAME_005"));
            }
            else
            {
                PlayCard(game, player, player.HandZone.Single(c => c.Card.Id == "GAME_005"));
                Check(game.Process(EndTurnTask.Any(player)) && game.Process(EndTurnTask.Any(enemy)), "turn advances to clear Combo");
            }
            PlayCard(game, player, source, position: 0);
            var minion = (Minion)source;
            switch (id)
            {
                case "EX1_131":
                    Check(combo ? player.BoardZone[1].Card.Id == "EX1_131t" && player.BoardZone[1].AttackDamage == 2 &&
                        player.BoardZone[1].Health == 1 : player.BoardZone.Count == 2,
                        "Defias Ringleader puts the 2/1 Bandit immediately to its right only after a prior play");
                    break;
                case "EX1_613":
                    Check(minion.AttackDamage == minion.Card.ATK + (combo ? 4 : 0) && minion.Health == minion.Card.Health + (combo ? 4 : 0) &&
                        HasAttachment(minion, "EX1_613e") == combo, "Edwin counts the countered spell and Coin, and excludes itself and earlier turns");
                    break;
                case "OG_070":
                    Check(minion.AttackDamage == minion.Card.ATK + (combo ? 1 : 0) && minion.Health == minion.Card.Health + (combo ? 1 : 0) &&
                        HasAttachment(minion, "OG_070e") == combo, "Bladed Cultist gains its printed Combo enchantment only on the active turn");
                    break;
            }
        }
        Console.WriteLine("PASS M7 mechanic EX1_131 EX1_131t EX1_613 EX1_613e OG_070 OG_070e: countered plays count, turn boundaries reset Combo, and the Bandit enters on the right");
    }

    private static void WeaponBattlecries()
    {
        foreach (bool equipped in new[] { false, true })
        {
            var game = HeroFight("GILA_500h3", p1Hand: new[] { "GIL_902", "ICC_018", "CS2_106", "CS2_074" });
            var player = game.Player1;
            if (equipped)
            {
                PlayCard(game, player, player.HandZone.Single(c => c.Card.Id == "CS2_106"));
                PlayCard(game, player, player.HandZone.Single(c => c.Card.Id == "CS2_074"));
                Check(game.Process(HeroAttackTask.Any(player, player.Opponent.Hero)), "first swing spends one Durability");
            }
            PlayCard(game, player, player.HandZone.Single(c => c.Card.Id == "GIL_902"));
            var weapon = player.Hero.Weapon;
            Check(equipped ? weapon.AttackDamage == 6 && weapon.Durability == 1 && HasAttachment(weapon, "GIL_902e") : weapon == null,
                "Cutthroat Buccaneer strengthens only the currently equipped weapon");
            var pirate = (Minion)player.HandZone.Single(c => c.Card.Id == "ICC_018");
            PlayCard(game, player, pirate);
            Check(pirate.AttackDamage == pirate.Card.ATK + (equipped ? 6 : 0) && pirate.Health == pirate.Card.Health + (equipped ? 1 : 0) &&
                (!equipped || HasAttachment(pirate, "ICC_018e")), "Phantom Freebooter gains current Attack and remaining Durability");
        }
        Console.WriteLine("PASS M7 mechanic GIL_902 GIL_902e ICC_018 ICC_018e: missing weapon control and buffed current stats after a swing");
    }

    private static void HandSizeEffects()
    {
        foreach (string id in new[] { "EX1_043", "GIL_623", "GIL_553", "GIL_637", "ICC_837" })
        {
            var game = HeroFight("GILA_900h", p1Hand: new[] { id, "CS2_008", "CS2_029" },
                startingBoard: Enumerable.Repeat("CS2_231", 5).ToArray());
            var player = game.Player1;
            var enemy = player.Opponent;
            var opposingMinion = PlayToHand(enemy, "CS2_200");
            var opposingSpell = PlayToHand(enemy, "CS2_029");
            var own = player.HandZone.Single(c => c.Card.Id == id);
            int hand = player.HandZone.Count;
            int opposingHand = enemy.HandZone.Count;
            int deck = player.DeckZone.Count;
            GiveMana(player);
            Check(PlayOptions(own).Length > 0 && PlayOptions(own).All(task => task.Target == null), id + " requires no target");
            PlayCard(game, player, own);
            switch (id)
            {
                case "EX1_043":
                    Check(((Minion)own).Health == own.Card.Health + hand - 1 && HasAttachment(own, "EX1_043e"), "Twilight Drake excludes itself from its hand count");
                    break;
                case "GIL_623":
                    Check(((Minion)own).Health == own.Card.Health - opposingHand && ((Minion)own).Damage == 0 && HasAttachment(own, "GIL_623e"),
                        "Witchwood Grizzly loses maximum Health based on the enemy hand");
                    break;
                case "GIL_553":
                    var wisps = player.BoardZone.Skip(5).ToArray();
                    Check(wisps.Length == Math.Min(2, hand - 1) && wisps.All(w => w.Card.Id == "GIL_553t" && w.AttackDamage == 1 && w.Health == 1),
                        "Wispering Woods counts the remaining hand and stops when the board is full");
                    break;
                case "GIL_637":
                    Check(player.HandZone.Count == hand && player.DeckZone.Count == deck - 1 && player.Hero.Armor == hand,
                        "Ferocious Howl draws before counting hand size for Armor");
                    break;
                case "ICC_837":
                    Check(player.Hero.Armor == 10 && opposingMinion.Cost == opposingMinion.Card.Cost - 2 && HasAttachment(opposingMinion, "ICC_837e") &&
                        opposingSpell.Cost == opposingSpell.Card.Cost && player.HandZone.All(c => !HasAttachment(c, "ICC_837e")),
                        "Bring It On! discounts only minions already in the opposing hand");
                    break;
            }
        }
        Console.WriteLine("PASS M7 mechanic EX1_043 EX1_043e GIL_623 GIL_623e GIL_553 GIL_553t GIL_637 ICC_837 ICC_837e: relevant hand size, actual draw, and limited summon spaces");
    }

    [GroupProof("monster-hunt-wild-summon-battlecries")]
    internal static void VerifyWildSummonBattlecries()
    {
        var failures = new List<string>();
        foreach (Action proof in new Action[] { HatterTargets, AdjacentSummons, OpposingSummons, MultiSummonLimits, AnimalCompanions })
        {
            try { proof(); }
            catch (Exception error) { failures.Add(proof.Method.Name + ": " + error.Message); }
        }
        Check(failures.Count == 0, string.Join("\n", failures));
    }

    private static void HatterTargets()
    {
        foreach (string[] eligible in new[] { Array.Empty<string>(), new[] { "CS2_182" }, new[] { "CS2_182", "CS2_200" } })
        {
            var game = HeroFight("GILA_600h", p1Hand: new[] { "GIL_125" }, startingBoard: new[] { "GILA_601" },
                p2Board: new[] { "GILA_601" }.Concat(eligible).ToArray());
            var player = game.Player1;
            var hatter = (Minion)player.HandZone.Single(c => c.Card.Id == "GIL_125");
            PlayCard(game, player, hatter);
            var enemies = player.Opponent.BoardZone.Where(m => eligible.Contains(m.Card.Id)).ToArray();
            int totalHats = eligible.Length == 0 ? 0 : 3;
            Check(enemies.Sum(m => m.AttackDamage - m.Card.ATK) == totalHats &&
                enemies.Sum(m => m.Health - m.Card.Health) == totalHats &&
                enemies.Sum(m => m.AppliedEnchantments?.Count(e => e.Card.Id == "GIL_125e") ?? 0) == totalHats &&
                hatter.AttackDamage == hatter.Card.ATK && hatter.Health == hatter.Card.Health &&
                player.BoardZone.Concat(player.Opponent.BoardZone).Where(m => m.Card.Id == "GILA_601").All(m => !HasAttachment(m, "GIL_125e")),
                "the Hatter tosses all three hats when a recipient exists, can reuse a recipient, and skips itself and Cannons");
        }
        Console.WriteLine("PASS M7 mechanic GIL_125 GIL_125e: all three hats can stack on the only eligible minion, excluding the Hatter and Cannons");
    }

    private static void AdjacentSummons()
    {
        foreach (var (sourceId, token, attack, health) in new[] { ("CFM_315", "CFM_315t", 1, 1), ("LOOT_069", "LOOT_069t", 2, 3),
            ("ICC_466", "ICC_466", 2, 3), ("EX1_506", "EX1_506a", 1, 1) })
        foreach (int filled in new[] { 1, 6 })
        {
            var game = HeroFight("GILA_600h", p1Hand: new[] { sourceId }, startingBoard: Enumerable.Repeat("CS2_182", filled).ToArray());
            var player = game.Player1;
            var source = (Minion)player.HandZone.Single(c => c.Card.Id == sourceId);
            var old = player.BoardZone.First();
            source.AttackDamage = 8;
            PlayCard(game, player, source, position: 0);
            Check(filled == 6 ? player.BoardZone.Count == 7 && player.BoardZone[1] == old
                : player.BoardZone.Count == 3 && player.BoardZone[1] is Minion summoned && summoned.Card.Id == token &&
                  summoned.AttackDamage == attack && summoned.Health == health && summoned.Id != source.Id && player.BoardZone[2] == old,
                sourceId + " summons the exact token on the right, with printed stats, only if a slot remains");
        }
        Console.WriteLine("PASS M7 mechanic CFM_315 CFM_315t LOOT_069 LOOT_069t ICC_466 EX1_506 EX1_506a: fixed adjacent summons, fresh stats, and full boards");
    }

    private static void OpposingSummons()
    {
        foreach (string id in new[] { "GIL_683", "LOOT_154" })
        foreach (int filled in new[] { 6, 7 })
        {
            var game = HeroFight("GILA_600h", p1Hand: new[] { id }, p2Board: Enumerable.Repeat("GILA_601", filled).ToArray(), wildPool: true);
            var player = game.Player1;
            var old = player.Opponent.BoardZone.Select(m => m.Id).ToHashSet();
            PlayCard(game, player, player.HandZone.Single(c => c.Card.Id == id));
            var added = player.Opponent.BoardZone.Where(m => !old.Contains(m.Id)).ToArray();
            Check(player.BoardZone.Count == 1 && player.Opponent.BoardZone.Count == 7 && added.Length == 7 - filled &&
                (filled == 7 || (id == "GIL_683" ? added[0].Card.Id == "GIL_683t" && added[0].Poisonous &&
                    added[0].AttackDamage == 2 && added[0].Health == 1 : added[0].Card.Cost == 1)),
                id + " adds an eligible minion under the enemy's control when there is room");
        }
        Console.WriteLine("PASS M7 mechanic GIL_683 GIL_683t LOOT_154: opposing control, exact Drakeslayer, one-cost filter, and full board");
    }

    private static void MultiSummonLimits()
    {
        foreach (var (spell, tokens, enemyCount) in new[] { ("AT_062", new[] { "FP1_011", "FP1_011", "FP1_011" }, 0),
            ("OG_211", new[] { "NEW1_034", "NEW1_033", "NEW1_032" }, 0),
            ("EX1_538", new[] { "EX1_538t", "EX1_538t", "EX1_538t" }, 3),
            ("EX1_571", new[] { "EX1_158t", "EX1_158t", "EX1_158t" }, 0) })
        foreach (int filled in new[] { 0, 5, 6 })
        {
            var game = HeroFight("GILA_400h", p1Hand: new[] { spell }, startingBoard: Enumerable.Repeat("CS2_231", filled).ToArray(),
                p2Board: new[] { "GILA_601" }.Concat(Enumerable.Repeat("CS2_182", enemyCount)).ToArray());
            var player = game.Player1;
            PlayCard(game, player, player.HandZone.Single(c => c.Card.Id == spell));
            var summoned = player.BoardZone.Skip(filled).ToArray();
            Check(summoned.Select(m => m.Card.Id).SequenceEqual(tokens.Take(7 - filled)) &&
                (spell != "EX1_538" || summoned.All(m => m.HasCharge && m.AttackDamage == 1 && m.Health == 1)) &&
                (spell != "EX1_571" || summoned.All(m => !m.HasCharge && m.AttackDamage == 2 && m.Health == 2)),
                spell + " summons the authored roster in order and stops at capacity");
        }
        Console.WriteLine("PASS M7 mechanic AT_062 OG_211 EX1_538 EX1_571: exact ordered summons, opposing Cannon exclusion for Hounds, and one or two open slots");
    }

    private static void AnimalCompanions()
    {
        var summoned = new HashSet<string>();
        foreach (int seed in Enumerable.Range(1, 16))
        {
            var game = HeroFight("GILA_400h", p1Hand: new[] { "NEW1_031" }, startingBoard: new[] { "CS2_182" },
                p2Board: new[] { "CS2_182" }, seed: seed);
            var player = game.Player1;
            PlayCard(game, player, player.HandZone.Single(c => c.Card.Id == "NEW1_031"));
            var companion = player.BoardZone.Last();
            summoned.Add(companion.Card.Id);
            Check(player.BoardZone.Count == 2 && (companion.Card.Id switch {
                "NEW1_032" => companion.HasTaunt && companion.AttackDamage == 4 && companion.Health == 4,
                "NEW1_033" => companion.AttackDamage == 2 && companion.Health == 4 && player.BoardZone.First().AttackDamage == 5 &&
                    player.Opponent.BoardZone.Single().AttackDamage == 4,
                "NEW1_034" => companion.HasCharge && companion.AttackDamage == 4 && companion.Health == 2,
                _ => false
            }), "Animal Companion delivers only a printed Beast with the authored Taunt, aura or Charge");
        }
        Check(summoned.SetEquals(new[] { "NEW1_032", "NEW1_033", "NEW1_034" }), "all three printed choices are reachable");
        Console.WriteLine("PASS M7 mechanic NEW1_031 NEW1_032 NEW1_033 NEW1_034 NEW1_033o: exact random roster and friendly-only Leokk aura");
    }
}
