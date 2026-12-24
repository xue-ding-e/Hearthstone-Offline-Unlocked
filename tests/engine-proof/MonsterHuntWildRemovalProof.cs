using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class MonsterHuntHeroesProof
{
    [GroupProof("monster-hunt-wild-removal")]
    internal static void VerifyWildRemoval()
    {
        var failures = new List<string>();
        foreach (Action proof in new Action[] { CrushingWalls, GodfreyWaves, ClearAndConsume, CorruptingMist,
            FilteredBoardDamage, AttackThresholdRemoval, DamageOutcomeRewards, SacrificeAndObliterate, AdjacentDamage,
            BaneOfDoom, OnyxSpellstone, DeathCoilAndLash, FirelandsPortal, Demonfire, InnerRage, CheapShot })
        {
            try { proof(); }
            catch (Exception error) { failures.Add(proof.Method.Name + ": " + error.Message); }
        }
        Check(failures.Count == 0, string.Join("\n", failures));
    }

    private static void CrushingWalls()
    {
        foreach (var (formation, casualties) in new[] {
            (new[] { "GILA_601" }, Array.Empty<int>()),
            (new[] { "CS2_182" }, new[] { 0 }),
            (new[] { "GILA_601", "CS2_182" }, new[] { 1 }),
            (new[] { "CS2_182", "GILA_601" }, new[] { 0 }),
            (new[] { "GILA_601", "CS2_182", "CS2_120" }, new[] { 2 }),
            (new[] { "CS2_182", "GILA_601", "CS2_120" }, new[] { 0, 2 }),
            (new[] { "GILA_601", "CS2_182", "GILA_601" }, Array.Empty<int>()),
        })
        {
            var game = HeroFight("GILA_400h", p1Hand: new[] { "LOOT_522" }, p2Board: formation);
            var owner = game.Player1;
            var enemy = game.Player2;
            var minions = enemy.BoardZone.ToArray();
            PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "LOOT_522"));
            Check(minions.Where(m => m.Zone == enemy.GraveyardZone).Select(m => Array.IndexOf(minions, m)).SequenceEqual(casualties) &&
                minions.Where((m, i) => !casualties.Contains(i)).All(m => m.Zone == enemy.BoardZone),
                "Crushing Walls removes eligible physical edges only: " + string.Join(", ", formation));
        }
        Console.WriteLine("PASS M7 mechanic LOOT_522: one-, two-, and three-slot boards with Cannon protections at both edges");
    }

    private static void GodfreyWaves()
    {
        var game = HeroFight("GILA_600h", p1Hand: new[] { "GIL_825" }, startingBoard: new[] { "EX1_572", "CS2_142" },
            p2Board: new[] { "FP1_007", "CS2_182", "GILA_601" });
        var owner = game.Player1;
        var ysera = owner.BoardZone[0];
        var enemy = game.Player2;
        enemy.BoardZone[1].Damage = 2;
        var godfrey = (Minion)owner.HandZone.Single(c => c.Card.Id == "GIL_825");
        PlayCard(game, owner, godfrey);
        var hits = game.HistoryFacts.Query.Damage().Where(f => f.SourceId == godfrey.Id && f.VictimId == ysera.Id).ToArray();
        Check(hits.Length == 4 && ysera.Damage == 8 && godfrey.Damage == 0 && enemy.BoardZone.Single().Card.Id == "GILA_601" &&
            enemy.GraveyardZone.Any(c => c.Card.Id == "FP1_007t"),
            "Godfrey repeats through the Egg Deathrattle, hits the Nerubian in later waves and stops when nobody dies");
        Check(owner.Hero.Damage == 0 && enemy.Hero.Damage == 0, "Godfrey only damages other eligible minions");
        Console.WriteLine("PASS M7 mechanic GIL_825: four two-damage waves bridge a Deathrattle summon; caster, Cannon and heroes survive untouched");
    }

    private static void ClearAndConsume()
    {
        foreach (string id in new[] { "OG_239", "ICC_314t3" })
        foreach (bool shortDeck in new[] { false, true })
        {
            var game = HeroFight("GILA_600h", p1Hand: new[] { id }, startingBoard: new[] { "FP1_007", "GILA_601" }, p2Board: new[] { "CS2_171" });
            var owner = game.Player1;
            if (shortDeck)
                while (owner.DeckZone.Count > 1) owner.SetasideZone.Add(owner.DeckZone.Remove(owner.DeckZone.TopCard));
            var deck = owner.DeckZone.Select(c => c.Id).ToArray();
            var hand = owner.HandZone.Count;
            PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == id));
            Check(owner.BoardZone.Any(m => m.Card.Id == "FP1_007t" && m.Health == 4) && owner.BoardZone.Any(m => m.Card.Id == "GILA_601") &&
                game.Player2.BoardZone.IsEmpty && owner.DeckZone.Count == Math.Max(0, deck.Length - 2),
                "only the two destroyed minions count, with both the Nerubian and Cannon left over");
            if (id == "OG_239")
                Check(owner.HandZone.Count == hand - 1 + Math.Min(deck.Length, 2) && owner.Hero.Damage == (shortDeck ? 1 : 0),
                    "DOOM! draws two times, including fatigue when a draw has no card");
            else Check(owner.HandZone.Count == hand - 1 && owner.Hero.Damage == 0 &&
                owner.GraveyardZone.Count(c => deck.Contains(c.Id)) == Math.Min(deck.Length, 2),
                "Doom Pact removes the counted deck cards without drawing or fatigue");
        }
        Console.WriteLine("PASS M7 mechanic OG_239 ICC_314t3: destroy both sides, exclude the Cannon and the summoned replacement, and distinguish draws from deck removal");
    }

    private static void CorruptingMist()
    {
        var game = HeroFight("GILA_400h", p1Hand: new[] { "UNG_831" }, startingBoard: new[] { "CS2_182", "CS2_120" },
            p2Board: new[] { "CS2_182", "GILA_601" });
        var owner = game.Player1;
        var enemy = game.Player2;
        var marked = owner.BoardZone[0];
        var cleansed = owner.BoardZone[1];
        var opposing = enemy.BoardZone[0];
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "UNG_831"));
        Check(new[] { marked, cleansed, opposing }.All(m => m.AppliedEnchantments.Any(e => e.Card.Id == "UNG_831e")),
            "the original eligible minions all receive Mist");
        cleansed.Silence();
        var newcomer = PutOnBoard(owner, "CS2_171");
        Check(game.Process(EndTurnTask.Any(owner)) && marked.Zone == owner.BoardZone && opposing.Zone == enemy.BoardZone,
            "Mist stays on both sides through the opponent's next start");
        foreach (var resumed in new[] { game, Game.LoadSnapshot(game.SaveSnapshot()) })
        {
            var first = resumed.Player1;
            var second = resumed.Player2;
            Check(resumed.Process(EndTurnTask.Any(second)) && first.BoardZone.Select(m => m.Id).SequenceEqual(new[] { cleansed.Id, newcomer.Id }) &&
                second.BoardZone.Single().Card.Id == "GILA_601" && first.GraveyardZone.Any(m => m.Id == marked.Id) &&
                second.GraveyardZone.Any(m => m.Id == opposing.Id), "only the original unsilenced minions die at the caster's next start");
        }
        Console.WriteLine("PASS M7 mechanic UNG_831 UNG_831e: next-caster-turn destruction, Silence, later summons, both sides and snapshot recovery");
    }

    private static void FilteredBoardDamage()
    {
        foreach (var (id, damage, hits, hitsFriendly) in new (string, int, Func<Minion, bool>, bool)[] {
            ("BRM_008", 2, m => m.Damage == 0, false),
            ("CFM_662", 6, m => !m.Card.IsRace(Race.DRAGON), true),
            ("CFM_716", 4, m => m.Damage > 0, true),
            ("CFM_065", 3, m => true, true),
            ("CS2_032", 6, m => true, false),
            ("OG_149", 1, m => true, true),
            ("OG_161", 2, m => !m.Card.IsRace(Race.MURLOC), true)
        })
        {
            string[] formation = { "CS2_182", "NEW1_023", "CS2_168", "GILA_601" };
            var game = HeroFight("GILA_400h", p1Hand: new[] { id }, startingBoard: formation.Append("CS2_142").ToArray(), p2Board: formation);
            var owner = game.Player1;
            var enemy = game.Player2;
            foreach (var side in new[] { owner, enemy }) side.BoardZone[0].Damage = 1;
            var expected = owner.BoardZone.Concat(enemy.BoardZone).ToDictionary(m => m.Id,
                m => m.Damage + (!m.Untouchable && (hitsFriendly || m.Controller == enemy) && hits(m) ? damage : 0));
            var actor = owner.HandZone.Single(c => c.Card.Id == id);
            PlayCard(game, owner, actor);
            Check(expected.All(pair => ((Minion)game.IdEntityDic[pair.Key]).Damage == pair.Value) &&
                (actor is not Minion added || added.Damage == 0) && owner.Hero.Damage == 0 && enemy.Hero.Damage == 0,
                id + " hits only the expected side, race, and injury state with the correct scaled damage");
            Console.WriteLine($"PASS M7 mechanic {id}: damage flags checked against enemy and ally, wounded and healthy, Dragon, Murloc, Cannon and heroes");
        }
    }

    private static void AttackThresholdRemoval()
    {
        foreach (var (id, minimum, maximum, enemyOnly, taunt) in new[] {
            ("CS2_234", 0, 3, false, false), ("EX1_005", 7, int.MaxValue, false, false), ("EX1_002", 0, int.MaxValue, true, true)
        })
        {
            var board = new[] { "CS2_171", "CS2_120", "CS2_179", "CS2_182", "CS2_200", "EX1_561", "GILA_601" };
            var game = HeroFight("GILA_400h", startingBoard: board.Take(6).ToArray(), p2Board: board, p1Hand: new[] { id });
            var owner = game.Player1;
            var enemy = game.Player2;
            var spell = owner.HandZone.Single(c => c.Card.Id == id);
            owner.BoardZone[2][GameTag.ATK] = 3;
            enemy.BoardZone[4][GameTag.ATK] = 7;
            var eligible = owner.BoardZone.Concat(enemy.BoardZone).Where(m => !m.Untouchable &&
                (!enemyOnly || m.Controller == enemy) && m.AttackDamage >= minimum && m.AttackDamage <= maximum && (!taunt || m.HasTaunt)).ToArray();
            GiveMana(owner);
            Check(PlayOptions(spell).Select(t => t.Target?.Id ?? 0).Distinct().OrderBy(n => n).SequenceEqual(eligible.Select(m => m.Id).OrderBy(n => n)),
                id + " exposes exactly its live Attack, Taunt and side requirements");
            PlayCard(game, owner, spell, eligible[0]);
            Check(eligible[0].Zone == eligible[0].Controller.GraveyardZone && eligible.Skip(1).All(m => m.Zone == m.Controller.BoardZone),
                id + " destroys the selected actor only");
            Console.WriteLine($"PASS M7 mechanic {id}: exact threshold and legal target filtering, selected destruction");
        }

        foreach (string id in new[] { "NEW1_041", "OG_100", "UNG_933" })
        {
            var game = HeroFight("GILA_400h", p1Hand: new[] { id }, startingBoard: new[] { "CS2_120", "CS2_182" },
                p2Board: new[] { "CS2_120", "CS2_182", "GILA_601" });
            var owner = game.Player1;
            var enemy = game.Player2;
            var allies = owner.BoardZone.ToArray();
            var opponents = enemy.BoardZone.ToArray();
            allies[1].Damage = opponents[1].Damage = 1;
            PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == id));
            int index = id == "UNG_933" ? 1 : 0;
            Check(opponents[index].Zone == enemy.GraveyardZone && opponents[1 - index].Zone == enemy.BoardZone &&
                opponents[2].Zone == enemy.BoardZone && allies[index].Zone.Type == (id == "NEW1_041" ? Zone.PLAY : Zone.GRAVEYARD) &&
                allies[1 - index].Zone == owner.BoardZone, id + " preserves ineligible actors and the Cannon");
            Console.WriteLine($"PASS M7 mechanic {id}: filtered multi-target or random destruction and surviving actors");
        }
    }

    private static void DamageOutcomeRewards()
    {
        foreach (var (id, baseDamage) in new[] { ("EX1_302", 1), ("EX1_391", 2), ("GIL_687", 3), ("OG_314", 1), ("ICC_049", 2) })
        foreach (int kind in new[] { 0, 1, 2 })
        {
            var targetId = kind == 2 ? "EX1_020" : "CS2_182";
            var game = HeroFight("GILA_400h", p1Hand: new[] { id }, startingBoard: new[] { "CS2_142" }, p2Board: new[] { targetId, "GILA_601" });
            var owner = game.Player1;
            var enemy = game.Player2;
            var target = enemy.BoardZone[0];
            if (kind == 0) target.Damage = target.Health - baseDamage - 1;
            int oldDamage = target.Damage;
            int beforeDeck = owner.DeckZone.Count;
            bool killed = kind == 0;
            PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == id), target);
            Check(target.Zone.Type == (killed ? Zone.GRAVEYARD : Zone.PLAY) &&
                target.Damage == oldDamage + (kind == 2 ? 0 : baseDamage + 1), id + " resolves exact damage, lethality and Divine Shield");
            bool draws = id == "EX1_302" && killed || id == "EX1_391" && !killed;
            Check(owner.DeckZone.Count == beforeDeck - (draws ? 1 : 0) &&
                owner.HandZone.Any(c => c.Card.Id == "GAME_005") == (id == "GIL_687" && killed) &&
                owner.BoardZone.Any(m => m.Card.Id == "OG_314b" && m.AttackDamage == 2 && m.Health == 2) == (id == "OG_314" && !killed) &&
                target.Poisonous == (id == "ICC_049" && !killed) && HasAttachment(target, "ICC_049e") == (id == "ICC_049" && !killed),
                id + " grants the correct reward for the actual outcome");
            if (kind == 2) Check(!target.HasDivineShield, "the absorbed hit removes Divine Shield");
            string identities = id == "ICC_049" ? "ICC_049 ICC_049e" : id;
            if (kind == 2) Console.WriteLine($"PASS M7 mechanic {identities}: damage scales with Spell Damage and the three lethal, surviving and Divine Shield branches resolve correctly");
        }
    }

    private static void SacrificeAndObliterate()
    {
        var game = HeroFight("GILA_400h", p1Hand: new[] { "EX1_303", "ICC_314t6" }, startingBoard: new[] { "EX1_029", "CS2_142" },
            p2Board: new[] { "CS2_200", "CS2_182", "GILA_601" });
        var owner = game.Player1;
        var enemy = game.Player2;
        var sacrifice = owner.BoardZone[0];
        sacrifice[GameTag.ATK] = 3;
        var ogre = enemy.BoardZone[0];
        var yeti = enemy.BoardZone[1];
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "EX1_303"), sacrifice);
        Check(sacrifice.Zone == owner.GraveyardZone && owner.BoardZone.Single().Health == 2 && ogre.Damage == 4 && yeti.Damage == 4 &&
            enemy.Hero.Damage == 2 && enemy.BoardZone[2].Health == 3, "Shadowflame reads Attack before sacrifice, scales with Spell Damage and resolves its Deathrattle");
        owner.Hero.Armor = 1;
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "ICC_314t6"), ogre);
        Check(ogre.Zone == enemy.GraveyardZone && owner.Hero.Armor == 0 && owner.Hero.Damage == 2 && yeti.Zone == enemy.BoardZone,
            "Obliterate deals the target's remaining three Health to its caster through Armor");
        Console.WriteLine("PASS M7 mechanic EX1_303 ICC_314t6: sacrifice Attack snapshot, friendly Deathrattle, Spell Damage and self-damage based on remaining Health");
    }

    private static void AdjacentDamage()
    {
        foreach (var (id, primary, side) in new[] { ("EX1_537", 6, 3), ("UNG_955", 16, 5) })
        {
            var game = HeroFight("GILA_900h", p1Hand: new[] { id }, startingBoard: new[] { "CS2_142" },
                p2Board: new[] { "CS2_200", "GILA_601", "CS2_182", "CS2_200", "CS2_200" });
            var owner = game.Player1;
            var board = game.Player2.BoardZone.ToArray();
            PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == id), board[2]);
            Check(board[2].Zone == game.Player2.GraveyardZone && board[2].Damage == primary && board[3].Damage == side &&
                board[1].Damage == 0 && board[0].Damage == 0 && board[4].Damage == 0,
                id + " deals lethal primary damage and splashes only the adjacent eligible actor; the Cannon blocks propagation to the next slot");
            Console.WriteLine($"PASS M7 mechanic {id}: lethal hit, amplified adjacent damage, and a Cannon in the other adjacent slot");
        }
    }

    private static void BaneOfDoom()
    {
        foreach (bool full in new[] { false, true })
        {
            var game = HeroFight("GILA_900h", p1Hand: new[] { "EX1_320" }, startingBoard: new[] { "CS2_142" }.Concat(
                Enumerable.Repeat("GILA_601", full ? 6 : 0)).ToArray(), p2Board: new[] { "CS2_182", "GILA_601" }, wildPool: true);
            var owner = game.Player1;
            var target = game.Player2.BoardZone[0];
            target.Damage = 2;
            PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "EX1_320"), target);
            Check(target.Zone == game.Player2.GraveyardZone && target.Damage == 6 &&
                owner.BoardZone.Count(m => m.Card.IsRace(Race.DEMON)) == (full ? 0 : 1),
                "Bane deals the amplified lethal damage and summons one eligible Demon when space is available");
        }
        Console.WriteLine("PASS M7 mechanic EX1_320: Spell Damage makes the hit lethal, and a full board only blocks the Demon");
    }

    private static void OnyxSpellstone()
    {
        foreach (int wanted in new[] { 1, 2, 3 })
        foreach (int enemies in new[] { 1, 4 })
        {
            var game = HeroFight("GILA_500h3", p1Hand: new[] { "LOOT_503" }, p2Board: new[] { "GILA_601" }.Concat(
                Enumerable.Repeat("CS2_182", enemies)).ToArray());
            var owner = game.Player1;
            int stoneId = owner.HandZone.Single(c => c.Card.Id == "LOOT_503").Id;
            PutOnBoard(owner, "EX1_029");
            for (int i = 0; i < (wanted - 1) * 3; i++)
            {
                PlayCard(game, owner, PlayToHand(owner, "EX1_029"));
                var card = owner.HandZone.Single(c => c.Id == stoneId);
                string expected = new[] { "LOOT_503", "LOOT_503t", "LOOT_503t2" }[(i + 1) / 3];
                Check(card.Card.Id == expected, "only played Deathrattles advance the same Onyx Spellstone actor every three plays");
            }
            PlayCard(game, owner, owner.HandZone.Single(c => c.Id == stoneId));
            Check(game.Player2.BoardZone.Count == Math.Max(0, enemies - wanted) + 1 &&
                game.Player2.BoardZone.Count(m => m.Card.Id == "GILA_601") == 1, "each tier removes at most its count from eligible enemies, even in a short pool");
        }
        Console.WriteLine("PASS M7 mechanic LOOT_503 LOOT_503t LOOT_503t2: two three-play upgrades and exact removals with short and full eligible pools");
    }

    private static void DeathCoilAndLash()
    {
        var game = HeroFight("GILA_600h", p1Hand: new[] { "ICC_314t5", "ICC_314t5", "ICC_314t8", "ICC_802" },
            startingBoard: new[] { "CS2_182", "CS2_142", "GILA_601" }, p2Board: new[] { "CS2_200", "EX1_020", "GILA_601" });
        var owner = game.Player1;
        var enemy = game.Player2;
        var ogre = enemy.BoardZone[0];
        var shielded = enemy.BoardZone[1];
        var yeti = owner.BoardZone[0];
        owner.Hero.Damage = 9;
        PlayCard(game, owner, owner.HandZone.First(c => c.Card.Id == "ICC_314t5"), owner.Hero);
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "ICC_314t5"), enemy.Hero);
        Check(owner.Hero.Damage == 4 && enemy.Hero.Damage == 6, "Death Coil heals the ally by five and boosts enemy damage only");
        Console.WriteLine("PASS M7 mechanic ICC_314t5: friendly healing and enemy damage with Spell Damage on the enemy branch only");

        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "ICC_314t8"));
        Check(enemy.Hero.Damage == 10 && ogre.Damage == 4 && !shielded.HasDivineShield && shielded.Damage == 0 && yeti.Damage == 0 &&
            enemy.BoardZone[2].Damage == 0, "Death and Decay damages the enemy hero and eligible minions only");
        Console.WriteLine("PASS M7 mechanic ICC_314t8: enemy side only, amplified with Spell Damage, respects Divine Shield and Cannon");

        owner.Hero.Damage = 12;
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "ICC_802"));
        Check(owner.Hero.Damage == 4 && ogre.Damage == 6 && yeti.Damage == 2 && shielded.Zone == enemy.GraveyardZone &&
            owner.BoardZone.Single(m => m.Card.Id == "GILA_601").Damage == 0 && enemy.Hero.Damage == 10,
            "Spirit Lash heals from each of four eligible minion hits on both sides, including overkill");
        Console.WriteLine("PASS M7 mechanic ICC_802: amplified Lifesteal heals for all four hits, excludes Cannon and faces");
    }

    private static void FirelandsPortal()
    {
        foreach (bool full in new[] { false, true })
        {
            var game = HeroFight("GILA_900h", p1Hand: new[] { "KAR_076" }, startingBoard: new[] { "CS2_142" }.Concat(
                Enumerable.Repeat("GILA_601", full ? 6 : 0)).ToArray(), wildPool: true);
            var owner = game.Player1;
            PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "KAR_076"), game.Player2.Hero);
            Check(game.Player2.Hero.Damage == 7 && (full ? owner.BoardZone.Count == 7 : owner.BoardZone.Count == 2 &&
                owner.BoardZone.Last().Card.Cost == 6), "Firelands Portal deals seven with Spell Damage and summons a six-cost minion if space permits");
        }
        Console.WriteLine("PASS M7 mechanic KAR_076: amplified hit and six-cost minion selection, with full-board control");
    }

    private static void Demonfire()
    {
        var game = HeroFight("GILA_900h", p1Hand: new[] { "EX1_596", "EX1_596" }, startingBoard: new[] { "CS2_142", "CS2_065" },
            p2Board: new[] { "LOOT_368" });
        var owner = game.Player1;
        var voidwalker = owner.BoardZone[1];
        var voidlord = game.Player2.BoardZone.Single();
        PlayCard(game, owner, owner.HandZone.First(c => c.Card.Id == "EX1_596"), voidwalker);
        Check(voidwalker.AttackDamage == 3 && voidwalker.Health == 5 && voidwalker.Damage == 0 &&
            voidwalker.AppliedEnchantments.Any(e => e.Card.Id == "EX1_596e"), "Demonfire gives an exact +2/+2 to a friendly Demon");
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "EX1_596"), voidlord);
        Check(voidlord.Damage == 3 && voidlord.AttackDamage == 3, "an opposing Demon takes the amplified three damage");
        Console.WriteLine("PASS M7 mechanic EX1_596 EX1_596e: friendly Demon gets the buff and opposing Demon takes amplified damage");
    }

    private static void InnerRage()
    {
        var game = HeroFight("GILA_600h", p1Hand: new[] { "EX1_607" }, startingBoard: new[] { "CS2_142", "CS2_200" }, p2Board: new[] { "GILA_601" });
        var owner = game.Player1;
        var ogre = owner.BoardZone[1];
        var rage = owner.HandZone.Single(c => c.Card.Id == "EX1_607");
        GiveMana(owner);
        Check(PlayOptions(rage).Select(t => t.Target?.Id).OrderBy(n => n).SequenceEqual(owner.BoardZone.Select(m => (int?)m.Id).OrderBy(n => n)),
            "Inner Rage offers only eligible minions, excluding both heroes and the Cannon");
        PlayCard(game, owner, rage, ogre);
        Check(ogre.Damage == 2 && ogre.AttackDamage == 8 && ogre.AppliedEnchantments.Any(e => e.Card.Id == "EX1_607e"),
            "Inner Rage deals amplified damage while the Attack buff remains exactly two");
        Console.WriteLine("PASS M7 mechanic EX1_607 EX1_607e: eligible minions, amplified damage and exact Attack buff");
    }

    private static void CheapShot()
    {
        var game = HeroFight("GILA_500h3", p1Hand: new[] { "GIL_506" }, startingBoard: new[] { "CS2_142" },
            p2Board: new[] { "CS2_182", "GILA_601" });
        var owner = game.Player1;
        var target = game.Player2.BoardZone[0];
        var original = owner.HandZone.Single(c => c.Card.Id == "GIL_506");
        PlayCard(game, owner, original, target);
        var echo = owner.HandZone.Single(c => c.Card.Id == "GIL_506");
        Check(echo.Id != original.Id && echo[GameTag.GHOSTLY] == 1 && target.Damage == 3,
            "Cheap Shot scales damage and generates a new ghostly actor");
        PlayCard(game, owner, echo, target);
        Check(target.Zone == game.Player2.GraveyardZone && target.Damage == 6 && game.Player2.BoardZone.Single().Card.Id == "GILA_601",
            "the second cast uses Spell Damage again and leaves the Cannon intact");
        Console.WriteLine("PASS M7 mechanic GIL_506: both casts inherit Spell Damage while each Echo receives its own actor");
    }
}
