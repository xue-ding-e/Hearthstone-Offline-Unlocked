using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class MonsterHuntHeroesProof
{
    [GroupProof("monster-hunt-wild-deathrattles")]
    internal static void VerifyWildDeathrattles()
    {
        var failures = new List<string>();
        foreach (Action proof in new Action[] { SimpleDeathrattles, DeathrattleConditions, DeathrattleHandRewards,
            TriggerWithoutDeath, CopiedDeathrattles, BoundVoodooDolls, SpiritEchoAndCorpseRaiser, FrostmourneVictims,
            FrostmourneTemporalLoop, FrostmourneRetaliation, ResurrectByKeyword, WeaponDeathrattles, GrantedDeathrattleSummons, PyrosAndXaril })
        {
            try { proof(); }
            catch (Exception error) { failures.Add(proof.Method.Name + ": " + error.Message); }
        }
        Check(failures.Count == 0, string.Join("\n", failures));
    }

    private static void SimpleDeathrattles()
    {
        foreach (var (id, enchantment, friendlyDamage, enemyDamage, armor, attack, health, enemyBoardDamage) in new[] {
            ("CFM_120", "", 1, 2, 0, 4, 5, 0), ("CFM_646", "", 5, 8, 0, 4, 5, 0),
            ("LOOT_413", "", 5, 6, 3, 4, 5, 0), ("GIL_513", "GIL_513e", 5, 6, 0, 5, 5, 0),
            ("GIL_608", "GIL_608e", 5, 6, 0, 4, 7, 0), ("OG_256", "OG_256e", 5, 6, 0, 5, 6, 0),
            ("ICC_021", "", 5, 6, 0, 4, 5, 2)
        })
        {
            foreach (bool silenced in new[] { false, true })
            {
                var game = HeroFight("GILA_400h", startingBoard: new[] { id, "CS2_182" }, p2Board: new[] { "CS2_182", "EX1_284" });
                var owner = game.Player1;
                var source = owner.BoardZone.Single(m => m.Card.Id == id);
                var ally = owner.BoardZone.Single(m => m.Id != source.Id);
                owner.Hero.Damage = 5;
                owner.Opponent.Hero.Damage = 6;
                if (silenced) source.Silence();
                KillDeathrattleSubject(game, source);
                Check(owner.Hero.Damage == (silenced ? 5 : friendlyDamage) && owner.Opponent.Hero.Damage == (silenced ? 6 : enemyDamage) &&
                    owner.Hero.Armor == (silenced ? 0 : armor) && ally.AttackDamage == (silenced ? 4 : attack) && ally.Health == (silenced ? 5 : health) &&
                    owner.Opponent.BoardZone.All(m => m.Damage == (silenced ? 0 : enemyBoardDamage)) &&
                    (enchantment.Length == 0 || (ally.AppliedEnchantments?.Any(e => e.Card.Id == enchantment) == true) != silenced),
                    $"{id} resolves the printed amount and side, silence={silenced}");
            }
            Console.WriteLine($"PASS M7 mechanic {id}{(enchantment.Length == 0 ? "" : " " + enchantment)}: printed amount, affected side and Silence control");
        }
    }

    private static void DeathrattleConditions()
    {
        foreach (bool enemyTurn in new[] { false, true })
        {
            var game = HeroFight("GILA_400h", startingBoard: new[] { "ICC_019", "ICC_062" });
            var owner = game.Player1;
            if (enemyTurn) Check(game.Process(EndTurnTask.Any(owner)), "enter the opposing turn");
            foreach (var source in owner.BoardZone.ToArray()) KillDeathrattleSubject(game, source);
            Check(owner.Hero.Armor == (enemyTurn ? 6 : 0) && owner.BoardZone.Count == (enemyTurn ? 1 : 0) &&
                owner.BoardZone.All(m => m.Card.Id == "ICC_019t" && m.AttackDamage == 8 && m.Health == 8),
                "Skelemancer and Mountainfire Armor pay out only on the opponent's turn");
        }
        Console.WriteLine("PASS M7 mechanic ICC_019 ICC_019t ICC_062: opposing-turn 8/8 and armor; own-turn negative control");

        foreach (int attack in new[] { 1, 2 })
        {
            var game = HeroFight("GILA_400h", startingBoard: new[] { "CFM_759" });
            var owner = game.Player1;
            var top = owner.DeckZone.TopCard;
            var marshal = owner.BoardZone.Single();
            marshal[GameTag.ATK] = attack;
            KillDeathrattleSubject(game, marshal);
            Check(attack == 2 ? top.Zone == owner.HandZone : top.Zone == owner.DeckZone, "Marshal's threshold uses its Attack at death");
        }
        var eggGame = HeroFight("GILA_400h", startingBoard: new[] { "KAR_029" });
        var hunter = eggGame.Player1;
        var card = hunter.DeckZone.TopCard;
        KillDeathrattleSubject(eggGame, hunter.BoardZone.Single());
        Check(card.Zone == hunter.HandZone, "Runic Egg draws the exact top actor");
        Console.WriteLine("PASS M7 mechanic CFM_759 KAR_029: exact draw at death, including Marshal at one and two Attack");
    }

    private static void DeathrattleHandRewards()
    {
        foreach (var (id, count, filter, extra) in new (string, int, Func<IPlayable, bool>, string)[] {
            ("ICC_027", 1, c => c is Minion m && m.IsRace(Race.DRAGON), ""),
            ("GIL_816", 1, c => c is Minion m && m.IsRace(Race.DRAGON), ""),
            ("ICC_702", 1, c => c is Minion && c.HasDeathrattle, ""),
            ("UNG_846", 1, c => c is Spell && c.Card.Class != CardClass.NEUTRAL && CardClassRules.IsAllowedInDeck(c.Card, CardClass.MAGE), ""),
            ("UNG_845", 2, c => c is Minion m && c.Card.Id == "UNG_809t1" && m.AttackDamage == 1 && m.Health == 2, " UNG_809t1"),
            ("ICC_854", 1, c => c.Card.Id is "ICC_314t1" or "ICC_314t2" or "ICC_314t3" or "ICC_314t4" or "ICC_314t5" or "ICC_314t6" or "ICC_314t7" or "ICC_314t8", "")
        })
        {
            foreach (var (limit, seed) in new[] { (0, 13), (1, 17), (3, 23), (3, 31) })
            {
                var game = HeroFight("GILA_400h", startingBoard: new[] { id }, seed: seed);
                var owner = game.Player1;
                while (owner.HandZone.Count < 10 - limit) PlayToHand(owner, "CS2_106");
                var previous = owner.HandZone.ToArray();
                KillDeathrattleSubject(game, owner.BoardZone.Single());
                var added = owner.HandZone.Except(previous).ToArray();
                Check(added.Length == Math.Min(count, limit) && added.All(filter) && previous.All(c => c.Zone == owner.HandZone),
                    $"{id} adds eligible rewards within hand capacity {limit}; got {string.Join(", ", added.Select(c => c.Card.Id))}");
            }
            Console.WriteLine($"PASS M7 mechanic {id}{extra}: Deathrattle reward filter, distinct hand actors and zero/one free slots");
        }
    }

    private static void TriggerWithoutDeath()
    {
        foreach (string trigger in new[] { "ICC_052", "OG_309", "UNG_900" })
        {
            var game = HeroFight("GILA_400h", p1Hand: new[] { trigger, "EX1_029" }, p2Board: new[] { "EX1_029" });
            var owner = game.Player1;
            var leper = (Minion)owner.HandZone.Single(c => c.Card.Id == "EX1_029");
            var source = owner.HandZone.Single(c => c.Card.Id == trigger);
            if (trigger == "UNG_900") PlayCard(game, owner, source);
            PlayCard(game, owner, leper);
            if (trigger != "UNG_900")
            {
                Check(!owner.Options().Any(t => t.Source?.Id == source.Id && t.Target?.Controller == owner.Opponent), "a hostile Deathrattle is ineligible");
                PlayCard(game, owner, source, leper);
            }
            else
            {
                Check(game.Process(EndTurnTask.Any(owner)), "the opponent can summon its own Deathrattle minion");
                PlayCard(game, owner.Opponent, PlayToHand(owner.Opponent, "EX1_029"));
                Check(owner.Hero.Damage == 0, "Umbra ignores enemy summons");
                Check(game.Process(EndTurnTask.Any(owner.Opponent)), "return to the friendly turn");
            }
            Check(leper.Zone == owner.BoardZone && owner.Opponent.Hero.Damage == 2, "a friendly effect fires while the actor stays in play");
            KillDeathrattleSubject(game, leper);
            Check(leper.Zone == owner.GraveyardZone && owner.Opponent.Hero.Damage == 4, "the same actor fires again when it actually dies");
            Console.WriteLine($"PASS M7 mechanic {trigger}: trigger friendly printed Deathrattle without killing it and resolve actual death separately");
        }
    }

    private static void CopiedDeathrattles()
    {
        foreach (var (id, enchant, donors) in new[] { ("LOOT_520", "LOOT_520e", new[] { "LOOT_413" }),
            ("GILA_411", "GILA_411e", new[] { "LOOT_413", "EX1_029", "UNG_845" }) })
        foreach (bool silenced in new[] { false, true })
        {
            var game = HeroFight("GILA_400h", p1Hand: new[] { id });
            var owner = game.Player1;
            var deckActors = StageDraws(owner, donors);
            var copier = (Minion)owner.HandZone.Single(c => c.Card.Id == id);
            PlayCard(game, owner, copier);
            Check(copier.AppliedEnchantments.Where(e => e.Card.Id == enchant).Select(e => e.CapturedCard?.Id).Order().SequenceEqual(donors.Order()) &&
                deckActors.All(m => m.Zone == owner.DeckZone) && owner.Hero.Armor == 0, "Battlecry captures eligible Deathrattles without summoning, drawing or firing them");
            game = Game.LoadSnapshot(game.SaveSnapshot());
            owner = game.Player1;
            copier = (Minion)game.IdEntityDic[copier.Id];
            if (silenced) copier.Silence();
            KillDeathrattleSubject(game, copier);
            Check(owner.Hero.Armor == (silenced ? 0 : 3) && owner.Opponent.Hero.Damage == (!silenced && donors.Length == 3 ? 2 : 0) &&
                owner.HandZone.Count(c => c.Card.Id == "UNG_809t1") == (!silenced && donors.Length == 3 ? 2 : 0) &&
                deckActors.All(p => ((IPlayable)game.IdEntityDic[p.Id]).Zone == owner.DeckZone), "copied effects fire independently after snapshot and remain on their original deck actors");
            if (silenced) Console.WriteLine($"PASS M7 mechanic {id} {enchant}: exact multiple captured Deathrattles, intact deck, save/load, Silence control");
        }
    }

    private static void BoundVoodooDolls()
    {
        foreach (bool history in new[] { false, true })
        foreach (string protection in new[] { "none", "silenced before curse", "silent target", "silent doll", "transform", "recurse" })
        {
            var game = HeroFight("GILA_400h", p1Hand: new[] { "GIL_614" }, p2Board: new[] { "CS2_182", "CS2_182" }, history: history);
            var owner = game.Player1;
            var target = owner.Opponent.BoardZone.First();
            var other = owner.Opponent.BoardZone.Last();
            var doll = (Minion)owner.HandZone.Single(c => c.Card.Id == "GIL_614");
            if (protection == "silenced before curse") target.Silence();
            PlayCard(game, owner, doll, target);
            Check(doll.AppliedEnchantments?.Any(e => e.Card.Id == "GIL_614e2") == true &&
                target.AppliedEnchantments?.Any(e => e.Card.Id == "GIL_614e1") == true, "both ends of the curse are attached");
            if (protection == "silent target") target.Silence();
            if (protection == "silent doll") doll.Silence();
            if (protection == "transform") PlayCard(game, owner, PlayToHand(owner, "CS2_022"), target);
            if (protection == "recurse")
            {
                PlayCard(game, owner, PlayToHand(owner, "CS2_022"), target);
                PlayCard(game, owner, PlayToHand(owner, "GIL_614"), (Minion)game.IdEntityDic[target.Id]);
            }
            KillDeathrattleSubject(game, doll);
            var current = (Minion)game.IdEntityDic[target.Id];
            Check(current.Zone?.Type == (protection is "none" or "silenced before curse" ? Zone.GRAVEYARD : Zone.PLAY) && other.Zone == owner.Opponent.BoardZone,
                $"Voodoo Doll kills only the minion still bound to that Doll, case {protection}, history={history}");
            if (protection == "recurse")
            {
                KillDeathrattleSubject(game, owner.BoardZone.Single(m => m.Card.Id == "GIL_614"));
                Check(current.Zone == owner.Opponent.GraveyardZone && other.Zone == owner.Opponent.BoardZone,
                    "the second Doll can still kill the minion it cursed");
            }
        }
        Console.WriteLine("PASS M7 mechanic GIL_614 GIL_614e1 GIL_614e2: exact curse ownership, target and source Silence, transform, independent second curse");
    }

    private static void SpiritEchoAndCorpseRaiser()
    {
        foreach (bool full in new[] { false, true })
        {
            var game = HeroFight("GILA_400h", startingBoard: new[] { "CS2_182" }, p1Hand: new[] { "UNG_956" });
            var owner = game.Player1;
            var subject = owner.BoardZone.Single();
            PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "UNG_956"));
            if (full) while (!owner.HandZone.IsFull) PlayToHand(owner, "CS2_106");
            KillDeathrattleSubject(game, subject);
            Check(owner.BoardZone.IsEmpty && (full ? subject.Zone == owner.GraveyardZone : subject.Zone == owner.HandZone) &&
                subject.AppliedEnchantments?.Any(e => e.Card.Id == "UNG_956e") != true, "Spirit Echo returns its actor if there is room, without a reusable attachment");
        }
        Console.WriteLine("PASS M7 mechanic UNG_956 UNG_956e: return on death, clear attachment and full-hand control");

        var r = HeroFight("GILA_400h", startingBoard: new[] { "CS2_182" }, p1Hand: new[] { "ICC_257" });
        var knight = r.Player1;
        var target = knight.BoardZone.Single();
        PlayCard(r, knight, knight.HandZone.Single(c => c.Card.Id == "ICC_257"), target);
        Check(target.AppliedEnchantments?.Any(e => e.Card.Id == "ICC_257e") == true, "Corpse Raiser grants the resurrection attachment");
        target[GameTag.ATK] = 9;
        KillDeathrattleSubject(r, target);
        var revived = knight.BoardZone.Single(c => c.Card.Id == "CS2_182");
        Check(revived.Id != target.Id && target.Zone == knight.GraveyardZone && revived.AttackDamage == 4 && revived.Health == 5 &&
            revived.AppliedEnchantments?.Any(e => e.Card.Id == "ICC_257e") != true, "resummon creates a fresh body without the old buff or the resummon effect");
        Console.WriteLine("PASS M7 mechanic ICC_257 ICC_257e: fresh resummon, no copied buff or repeated resurrection");
    }

    private static void FrostmourneVictims()
    {
        foreach (int slots in new[] { 1, 2 })
        {
            var game = HeroFight("GILA_600h", p1Hand: new[] { "ICC_314t1" }, p2Board: new[] { "CS2_120", "CS2_182", "CS2_171" },
                startingBoard: Enumerable.Repeat("CS2_231", 7 - slots).ToArray());
            var owner = game.Player1;
            var hunter = owner.Opponent;
            var weapon = (Weapon)owner.HandZone.Single(c => c.Card.Id == "ICC_314t1");
            var first = hunter.BoardZone.Single(m => m.Card.Id == "CS2_182");
            var final = hunter.BoardZone.Single(m => m.Card.Id == "CS2_120");
            KillDeathrattleSubject(game, hunter.BoardZone.Single(m => m.Card.Id == "CS2_171"));
            PlayCard(game, owner, weapon);
            Check(game.Process(HeroAttackTask.Any(owner, first)) && first.Zone == hunter.GraveyardZone &&
                weapon.AppliedEnchantments?.Single(e => e.Card.Id == "ICC_314t1e").CapturedCard == first.Card,
                "Frostmourne records the first combat kill in a visible soul attachment");
            End(game);
            weapon.Damage = weapon[GameTag.DURABILITY] - 1;
            Check(game.Process(HeroAttackTask.Any(owner, final)) && final.Zone == hunter.GraveyardZone && weapon.Zone == owner.GraveyardZone,
                "Frostmourne kills a minion on its last swing");
            var copies = owner.BoardZone.Where(m => m.Card.Id != "CS2_231").ToArray();
            Check(copies.Length == slots && copies.All(m => m.Id != first.Id && m.Id != final.Id) && copies[0].Card.Id == first.Card.Id &&
                (slots == 1 || copies[1].Card.Id == final.Card.Id),
                $"expected up to {slots} Frostmourne victims in kill order; got {string.Join(", ", copies.Select(c => c.Card.Id))}; trapped {string.Join(", ", weapon.AppliedEnchantments?.Select(e => e.CapturedCard?.Id) ?? Array.Empty<string>())}");
        }
        Console.WriteLine("PASS M7 mechanic ICC_314t1 ICC_314t1e: real combat kills, final swing, no unrelated death and board capacity");
    }

    private static void FrostmourneTemporalLoop()
    {
        var game = HeroFight("GILA_900h", p1Hand: new[] { "ICC_314t1" }, p2Board: new[] { "CS2_182", "CS2_120", "CS2_172" });
        var owner = game.Player1;
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "ICC_314t1"));
        Strike("CS2_182");
        End(game);
        Strike("CS2_120");
        Check(owner.Hero.Weapon.Durability == 1, "the discarded turn used a second swing");
        UseHeroPower(game, owner);
        owner = game.Player1;
        Check(owner.Hero.Weapon.Durability == 2 && owner.Opponent.BoardZone.Any(m => m.Card.Id == "CS2_120") &&
            owner.Hero.Weapon.AppliedEnchantments?.Single(e => e.Card.Id == "ICC_314t1e").CapturedCard.Id == "CS2_182",
            "Temporal Loop preserves the pre-turn soul and removes the undone kill");
        Strike("CS2_172");
        End(game);
        Strike("CS2_120");
        Check(owner.Hero.Weapon == null && owner.BoardZone.Select(m => m.Card.Id).SequenceEqual(new[] { "CS2_182", "CS2_172", "CS2_120" }),
            "breaking Frostmourne summons the retained and replacement timeline victims exactly once");
        Console.WriteLine("PASS M7 mechanic ICC_314t1 ICC_314t1e: Temporal Loop retains only souls already trapped at the start of the discarded turn");

        void Strike(string id)
        {
            Check(game.Process(HeroAttackTask.Any(owner, owner.Opponent.BoardZone.Single(m => m.Card.Id == id))), "Frostmourne strikes " + id);
        }
    }

    private static void FrostmourneRetaliation()
    {
        var game = HeroFight("GILA_600h", p1Hand: new[] { "ICC_314t1" }, startingBoard: new[] { "CS2_231" });
        var owner = game.Player1;
        var wisp = owner.BoardZone.Single();
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "ICC_314t1"));
        Check(game.Process(EndTurnTask.Any(owner)), "the opponent can play Misdirection");
        PlayCard(game, owner.Opponent, PlayToHand(owner.Opponent, "EX1_533"));
        Check(game.Process(EndTurnTask.Any(owner.Opponent)) && game.Process(MinionAttackTask.Any(owner, wisp, owner.Opponent.Hero)),
            "Misdirection sends the Wisp into its own armed hero");
        var sword = owner.Hero.Weapon;
        Check(wisp.Zone == owner.GraveyardZone && sword.Durability == 3 && sword.AppliedEnchantments?.Single(e => e.Card.Id == "ICC_314t1e").CapturedCard == wisp.Card,
            "the hero's retaliation on its own turn traps the combat victim without spending Durability");
        sword.Destroy();
        game.DeathProcessingAndAuraUpdate();
        Check(owner.BoardZone.Single().Card.Id == "CS2_231" && owner.BoardZone.Single().Id != wisp.Id,
            "an unswung weapon can release its retaliation victim");
        Console.WriteLine("PASS M7 mechanic ICC_314t1 ICC_314t1e: redirected friendly combat is captured when the armed hero deals lethal retaliation");
    }

    private static void ResurrectByKeyword()
    {
        foreach (var (sourceId, eligibleId) in new[] { ("OG_133", "LOOT_413"), ("ICC_835", "CS2_179") })
        {
            var game = HeroFight("GILA_400h", p1Hand: new[] { sourceId }, startingBoard: new[] { eligibleId, "CS2_182" }, p2Board: new[] { eligibleId });
            var owner = game.Player1;
            var friendly = owner.BoardZone.Single(m => m.Card.Id == eligibleId);
            friendly[GameTag.ATK] = 8;
            KillDeathrattleSubject(game, friendly);
            KillDeathrattleSubject(game, owner.BoardZone.Single());
            KillDeathrattleSubject(game, owner.Opponent.BoardZone.Single());
            var source = (Minion)owner.HandZone.Single(c => c.Card.Id == sourceId);
            PlayCard(game, owner, source);
            if (sourceId == "ICC_835") KillDeathrattleSubject(game, source);
            var revived = owner.BoardZone.Single(m => m.Id != source.Id);
            Check(revived.Card.Id == eligibleId && revived.Id != friendly.Id && friendly.Zone == owner.GraveyardZone &&
                revived.AttackDamage == revived.Card.ATK && revived.Health == revived.Card.Health && owner.Opponent.BoardZone.IsEmpty,
                "resurrection filters friendly historical deaths by keyword, creates a fresh copy, and excludes enemies and vanilla minions");
            Console.WriteLine($"PASS M7 mechanic {sourceId}: keyword-filtered friendly fresh resurrection with same-card opposing death control");
        }
    }

    private static void WeaponDeathrattles()
    {
        foreach (bool full in new[] { false, true })
        {
            var g = HeroFight("GILA_600h", p1Hand: new[] { "OG_033" });
            var owner = g.Player1;
            PlayCard(g, owner, owner.HandZone.Single(c => c.Card.Id == "OG_033"));
            var weapon = owner.Hero.Weapon;
            weapon.Damage = 1;
            if (full) while (!owner.HandZone.IsFull) PlayToHand(owner, "CS2_106");
            Check(g.Process(HeroAttackTask.Any(owner, owner.Opponent.Hero)) && weapon.Zone == owner.GraveyardZone && owner.Hero.Weapon == null,
                "the last swing breaks Tentacles for Arms");
            var returned = owner.HandZone.OfType<Weapon>().Where(c => c.Card.Id == "OG_033").ToArray();
            Check(returned.Length == (full ? 0 : 1) && returned.All(w => w.AttackDamage == 2 && w.Durability == 2),
                "the broken weapon returns at printed stats when there is a free hand slot");
        }
        Console.WriteLine("PASS M7 mechanic OG_033: last-durability return at full stats and full-hand control");

        var game = HeroFight("GILA_600h", p1Hand: new[] { "GIL_653", "ICC_064", "CS2_106", "GIL_155" },
            startingBoard: new[] { "GIL_155", "CS2_182" }, p2Board: new[] { "GIL_155", "CS2_182" });
        var player = game.Player1;
        var rush = player.BoardZone.Single(m => m.Card.Id == "GIL_155");
        int attack = rush.AttackDamage, health = rush.BaseHealth;
        PlayCard(game, player, player.HandZone.Single(c => c.Card.Id == "GIL_653"));
        Check(rush.AttackDamage == attack && rush.BaseHealth == health, "the axe gives no buff on equip");
        PlayCard(game, player, player.HandZone.Single(c => c.Card.Id == "ICC_064"));
        Check(rush.BaseHealth == health + 1 && rush.AppliedEnchantments?.Any(e => e.Card.Id == "GIL_653e") == true &&
            player.Opponent.BoardZone.Single(c => c.Card.Id == "GIL_155").AppliedEnchantments?.Any(e => e.Card.Id == "GIL_653e") != true &&
            player.HandZone.Single(c => c.Card.Id == "GIL_155").AppliedEnchantments?.Any(e => e.Card.Id == "GIL_653e") != true,
            "axe replacement buffs only the friendly Rush actor in play");
        var damaged = player.BoardZone.Concat(player.Opponent.BoardZone).Where(m => m.Card.Id == "CS2_182").ToArray();
        Check(damaged.All(c => c.Damage == 1), "Blood Razor's Battlecry damages both sides");
        PlayCard(game, player, player.HandZone.Single(c => c.Card.Id == "CS2_106"));
        Check(damaged.All(c => c.Damage == 2) && player.Hero.Damage == 0 && player.Opponent.Hero.Damage == 0,
            "Blood Razor's Deathrattle damages both sides again and leaves both heroes alone");
        Console.WriteLine("PASS M7 mechanic GIL_653 GIL_653e ICC_064: friendly in-play Rush filter and both Blood Razor damage phases");
    }

    private static void GrantedDeathrattleSummons()
    {
        foreach (var (spell, attachment) in new[] { ("EX1_158", "EX1_158e"), ("LOOT_344", "LOOT_344e") })
        {
            var game = HeroFight("GILA_400h", startingBoard: new[] { "CS2_182", "CS2_120" }, p2Board: new[] { "CS2_182" },
                p1Hand: new[] { spell });
            var owner = game.Player1;
            var members = owner.BoardZone.ToArray();
            var opponent = owner.Opponent.BoardZone.Single();
            PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == spell));
            Check(members.All(c => c.AppliedEnchantments?.Any(e => e.Card.Id == attachment) == true) &&
                opponent.AppliedEnchantments?.Any(e => e.Card.Id == attachment) != true,
                "the spell grants the attachment to each present friendly minion only");
            var later = PutOnBoard(owner, "CS2_171");
            members[1].Silence();
            foreach (var body in members.Append(later)) body.Destroy();
            game.DeathProcessingAndAuraUpdate();
            var summoned = owner.BoardZone.Single();
            Check(spell == "EX1_158" ? summoned.Card.Id == "EX1_158t" && summoned.AttackDamage == 2 && summoned.Health == 2
                : summoned.Card.Id is "CS2_050" or "CS2_051" or "CS2_052" or "NEW1_009", "only the unsilenced, originally enchanted death produces the correct token");
            Console.WriteLine($"PASS M7 mechanic {spell} {attachment}: current friendly grant, simultaneous deaths, Silence and later arrival controls");
        }
    }

    private static void PyrosAndXaril()
    {
        var game = HeroFight("GILA_900h", p1Hand: new[] { "UNG_027" });
        var owner = game.Player1;
        foreach (var (id, stats, cost) in new[] { ("UNG_027", 2, 2), ("UNG_027t2", 6, 6), ("UNG_027t4", 10, 10) })
        {
            var body = (Minion)owner.HandZone.Single(c => c.Card.Id == id);
            Check(body.AttackDamage == stats && body.Health == stats && body.Cost == cost, "Pyros has the printed stats and cost of this stage");
            PlayCard(game, owner, body);
            KillDeathrattleSubject(game, body);
        }
        Check(owner.BoardZone.IsEmpty && owner.HandZone.All(c => !c.Card.Id.StartsWith("UNG_027", StringComparison.Ordinal)), "the 10/10 is the third and final form");
        Console.WriteLine("PASS M7 mechanic UNG_027 UNG_027t2 UNG_027t4: both Deathrattle transitions, printed hand stats and final-form control");

        var x = HeroFight("GILA_500h3", p1Hand: new[] { "OG_080" });
        var rogue = x.Player1;
        var xaril = (Minion)rogue.HandZone.Single(c => c.Card.Id == "OG_080");
        PlayCard(x, rogue, xaril);
        var first = rogue.HandZone.Single(IsToxin);
        KillDeathrattleSubject(x, xaril);
        Check(rogue.HandZone.Count(IsToxin) == 2 && first.Zone == rogue.HandZone, "the two phases add two independent Toxins without consuming the first");
        Console.WriteLine("PASS M7 mechanic OG_080: unique generated actors from the exact Toxin entourage on play and death");

        static bool IsToxin(IPlayable card) => card.Card.Id is "OG_080b" or "OG_080c" or "OG_080d" or "OG_080e" or "OG_080f";
    }

    private static void KillDeathrattleSubject(Game game, Minion source)
    {
        source.Destroy();
        game.DeathProcessingAndAuraUpdate();
    }
}
