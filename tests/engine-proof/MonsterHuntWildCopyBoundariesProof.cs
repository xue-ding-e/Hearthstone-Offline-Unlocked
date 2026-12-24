using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class MonsterHuntHeroesProof
{
    [GroupProof("monster-hunt-wild-copy-boundaries")]
    internal static void VerifyWildCopyBoundaries()
    {
        var failures = new List<string>();
        foreach (Action proof in new Action[] { CopyBoardMinions, DoppelgangsterCopies, DoppelgangsterValanyr, MindgamesCopies,
            OpposingPrivateCopies, HandCopies, SonyaAndZola, ReturnToHandCopies })
        {
            try { proof(); }
            catch (Exception error) { failures.Add(proof.Method.Name + ": " + error.Message); }
        }
        Check(failures.Count == 0, string.Join("\n", failures));
    }

    private static void CopyBoardMinions()
    {
        var failures = new List<string>();
        foreach (string id in new[] { "UNG_948", "EX1_564", "KAR_065", "GIL_813" })
        {
            var game = HeroFight("GILA_600h", p1Hand: new[] { id, "CS2_004", "PART_005", "CS2_008" },
                startingBoard: new[] { "GILA_601", "CS2_120", "CS2_182" }, p2Board: new[] { "CS2_120", "GILA_601" });
            var owner = game.Player1;
            var target = id == "EX1_564" ? game.Player2.BoardZone[0] : owner.BoardZone[1];
            PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "CS2_004"), target);
            PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "CS2_008"), target);
            PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "PART_005"), target);
            var previous = owner.BoardZone.Select(m => m.Id).ToHashSet();
            var card = owner.HandZone.Single(c => c.Card.Id == id);
            GiveMana(owner);
            int[] targets = PlayOptions(card).Where(t => t.Target != null).Select(t => t.Target.Id).Distinct().ToArray();
            Check(targets.Contains(target.Id) && !targets.Contains(owner.BoardZone[0].Id) &&
                (id != "KAR_065" || targets.SequenceEqual(new[] { target.Id })), id + " honors target side and type and excludes Cannons");
            int healthOnSummon = -1;
            game.TriggerManager.AfterSummonTrigger += entity => {
                if (entity is Minion m && m.Card.Id == target.Card.Id && m.Controller == owner) healthOnSummon = m.Health;
            };
            PlayCard(game, owner, card, target);
            var copy = owner.BoardZone.Single(m => !previous.Contains(m.Id) && m.Card.Id == target.Card.Id);
            int expected = id == "GIL_813" ? 1 : 4;
            if (copy.Id == target.Id || copy.Health != expected || healthOnSummon != expected || copy.BaseHealth != 5 ||
                !copy.IsFrozen || copy.AppliedEnchantments?.Any(e => e.Card.Id == "CS2_004e") != true || target.Health != 4)
            {
                failures.Add($"{id} copies the buff and Freeze at entry: health {copy.Health}/{copy.BaseHealth}, at summon {healthOnSummon}, frozen {copy.IsFrozen}");
                continue;
            }
            Console.WriteLine($"PASS M7 mechanic {id}: target filtering and copied damage, Freeze, and attachment present when the actor enters play");
        }
        Check(failures.Count == 0, string.Join("\n", failures));
    }

    private static void DoppelgangsterValanyr()
    {
        foreach (int total in new[] { 2, 3 })
        {
            string[] board = new[] { "UNG_900" }.Concat(Enumerable.Repeat("CS2_231", 6 - total)).ToArray();
            var game = HeroFight("GILA_600h", p1Hand: new[] { "CFM_668" }, startingBoard: board);
            var owner = game.Player1;
            var original = owner.HandZone.Single(c => c.Card.Id == "CFM_668");
            var weapon = Entity.FromCard(owner, Cards.FromId("LOOT_500"));
            Generic.AddEnchantmentBlock(game, Cards.FromId("LOOT_500e"), weapon, original);
            PlayCard(game, owner, original);
            var gang = owner.BoardZone.Where(m => m.Card.Id is "CFM_668" or "CFM_668t" or "CFM_668t2").ToArray();
            int equipped = game.IdEntityDic.Values.OfType<Weapon>().Count(w => w.Id != weapon.Id && w.Card.Id == "LOOT_500");
            Check(gang.Length == total && gang.All(m => m.AttackDamage == 6 && m.Health == 4 && HasAttachment(m, "LOOT_500e")) &&
                equipped == total && owner.Hero.Weapon?.Card.Id == "LOOT_500",
                "each successful Doppelgangster summon inherits the 6/4 buff and triggers one Val'anyr equip");
        }
        Console.WriteLine("PASS M7 mechanic CFM_668 LOOT_500 LOOT_500e UNG_900: one Val'anyr equip per original or copied actor that enters");
    }

    private static void DoppelgangsterCopies()
    {
        foreach (int filled in new[] { 1, 5, 6 })
        {
            var game = HeroFight("GILA_600h", p1Hand: new[] { "CFM_668", "CFM_305" },
                startingBoard: Enumerable.Repeat("GILA_601", filled).ToArray());
            var owner = game.Player1;
            var source = owner.HandZone.Single(c => c.Card.Id == "CFM_668");
            Generic.AddEnchantmentBlock(game, Cards.FromId("CFM_305e"), owner.HandZone.Single(c => c.Card.Id == "CFM_305"), source);
            var seen = new List<(string Id, int Attack, int Health)>();
            game.TriggerManager.AfterSummonTrigger += entity => {
                if (entity is Minion m && m.Card.Id is "CFM_668t" or "CFM_668t2") seen.Add((m.Card.Id, m.AttackDamage, m.Health));
            };
            PlayCard(game, owner, source, position: 1);
            int copies = Math.Min(2, 6 - filled);
            var gang = owner.BoardZone.Where(m => m.Card.Id.StartsWith("CFM_668", StringComparison.Ordinal)).ToArray();
            Check(gang.Length == copies + 1 && gang.All(m => m.AttackDamage == 3 && m.Health == 3) &&
                gang.All(m => m.AppliedEnchantments.Any(e => e.Card.Id == "CFM_305e")) && seen.Count == copies &&
                seen.All(m => m.Attack == 3 && m.Health == 3),
                $"Doppelgangster has buffed copies at summon with {filled} occupied slots: observed {string.Join(", ", seen)}; board {string.Join(", ", gang.Select(m => m.AttackDamage))}");
        }
        Console.WriteLine("PASS M7 mechanic CFM_668 CFM_668t CFM_668t2: two distinct buffed bodies at summon and last-slot controls");
    }

    private static void MindgamesCopies()
    {
        foreach (bool withMinion in new[] { true, false })
        {
            var game = HeroFight("GILA_500h3", p1Hand: new[] { "EX1_345" }, startingBoard: new[] { "GILA_601" },
                p2Deck: Enumerable.Repeat("CS2_029", 12).ToArray());
            var owner = game.Player1;
            var spell = owner.HandZone.Single(c => c.Card.Id == "EX1_345");
            if (withMinion)
            {
                var original = (Minion)Entity.FromCard(owner.Opponent, Cards.FromId("EX1_015"), zone: owner.Opponent.DeckZone);
                Generic.AddEnchantmentBlock(game, Cards.FromId("CS2_004e"), spell, original);
            }
            var deck = owner.Opponent.DeckZone.Select(c => c.Id).ToArray();
            int hand = owner.HandZone.Count;
            PlayCard(game, owner, spell);
            var copied = owner.BoardZone.SingleOrDefault(m => m.Card.Id != "GILA_601");
            Check(copied != null && copied.Card.Id == (withMinion ? "EX1_015" : "EX1_345t") &&
                copied.Health == (withMinion ? 3 : 1) && copied.AttackDamage == (withMinion ? 1 : 0) &&
                !deck.Contains(copied.Id) && owner.Opponent.DeckZone.Select(c => c.Id).SequenceEqual(deck) && owner.HandZone.Count == hand - 1,
                "Mindgames summons the buffed minion without its Battlecry or the 0/1 Shadow when there are no eligible minions");
        }
        Console.WriteLine("PASS M7 mechanic EX1_345 EX1_345t: copied deck buff, no Battlecry, source stays in deck, and exact 0/1 fallback");
    }

    private static void OpposingPrivateCopies()
    {
        foreach (var (id, count, sourceHand) in new[] { ("CS2_003", 1, true), ("EX1_339", 2, false), ("ICC_207", 3, false), ("OG_335", 1, false) })
        {
            var game = HeroFight("GILA_600h", p1Hand: new[] { id, "CS2_008" }, p2Deck: Enumerable.Repeat("CS2_008", 10).ToArray());
            var owner = game.Player1;
            var source = owner.HandZone.Single(c => c.Card.Id == id);
            var opposing = owner.Opponent.ControlledZones[sourceHand ? Zone.HAND : Zone.DECK];
            foreach (var old in opposing.GetAll) opposing.Remove(old);
            foreach (string card in new[] { "CS2_120", "CS2_182", "EX1_556" }.Take(count))
            {
                var minion = (Minion)Entity.FromCard(owner.Opponent, Cards.FromId(card), zone: opposing);
                Generic.AddEnchantmentBlock(game, Cards.FromId("CS2_004e"), source, minion);
            }
            var originals = opposing.GetAll.Select(c => c.Id).ToArray();
            var hand = owner.HandZone.Select(c => c.Id).ToHashSet();
            PlayCard(game, owner, source);
            if (id == "OG_335")
            {
                var shade = (Minion)source;
                shade.Damage = shade.BaseHealth - 1;
                PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "CS2_008"), shade);
            }
            var copies = owner.HandZone.Where(c => !hand.Contains(c.Id)).OfType<Minion>().ToArray();
            Check(copies.Length == count && copies.All(m => !originals.Contains(m.Id) && m.Health == m.Card.Health + 2 &&
                m.AppliedEnchantments.Any(e => e.Card.Id == "CS2_004e")) && opposing.GetAll.Select(c => c.Id).SequenceEqual(originals),
                id + " creates the expected copies with buffs and leaves the hidden source actors in order");
            Console.WriteLine($"PASS M7 mechanic {id}: copied private identities keep buffs, without moving or consuming source actors");
        }
    }

    private static void HandCopies()
    {
        var sim = HeroFight("GILA_900h", p1Hand: new[] { "ICC_823", "CS2_008", "CS2_120", "CS2_182" });
        var mage = sim.Player1;
        var yeti = (Minion)mage.HandZone.First(c => c.Card.Id == "CS2_182");
        yeti.Cost = 1;
        yeti.AttackDamage = 8;
        var hand = mage.HandZone.Select(c => c.Id).ToHashSet();
        PlayCard(sim, mage, mage.HandZone.Single(c => c.Card.Id == "ICC_823"));
        var copy = (Minion)mage.HandZone.Single(c => !hand.Contains(c.Id));
        Check(copy.Card.Id == yeti.Card.Id && copy.Cost == 1 && copy.AttackDamage == 8 && mage.HandZone.Contains(yeti),
            "Simulacrum uses effective cost and ignores cheaper spells");
        Console.WriteLine("PASS M7 mechanic ICC_823: copies the cheapest effective minion with its stats and cost");

        foreach (var (id, count, filled) in new[] { ("OG_073", 3, 5), ("OG_073", 2, 8), ("LOOT_998h", 6, 4), ("LOOT_998h", 1, 9) })
        {
            var game = HeroFight("GILA_500h3", p1Hand: new[] { id });
            var owner = game.Player1;
            while (owner.HandZone.Count < filled + 1) PlayToHand(owner, "CS2_008");
            var drawn = (Minion)owner.DeckZone.TopCard;
            drawn.AttackDamage = 9;
            var held = owner.HandZone.Select(c => c.Id).ToHashSet();
            PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == id));
            var copies = owner.HandZone.Where(c => !held.Contains(c.Id)).OfType<Minion>().ToArray();
            Check(copies.Length == count && copies.Any(c => c.Id == drawn.Id) && copies.All(c => c.AttackDamage == 9) &&
                copies.Select(c => c.Id).Distinct().Count() == count, id + " draws the real card and makes distinct copies only up to the hand cap");
        }
        Console.WriteLine("PASS M7 mechanic OG_073 LOOT_998h: actual deck draw plus buffed copies, with full-hand controls");
    }

    private static void SonyaAndZola()
    {
        var game = HeroFight("GILA_500h3", p1Hand: new[] { "LOOT_516", "CS2_008" },
            startingBoard: new[] { "LOOT_165", "EX1_556", "GILA_601" }, p2Board: new[] { "CS2_182" });
        var owner = game.Player1;
        var victim = owner.BoardZone[1];
        var zola = owner.HandZone.Single(c => c.Card.Id == "LOOT_516");
        Generic.AddEnchantmentBlock(game, Cards.FromId("CS2_004e"), zola, victim);
        PlayCard(game, owner, zola, victim);
        var gold = (Minion)owner.HandZone.Single(c => c.Card.Id == "EX1_556");
        Check(gold.Id != victim.Id && gold[GameTag.PREMIUM] == 1 && gold.Health == 3 && victim.Health == 5 && gold.HasDeathrattle,
            "Zola's backward copy drops the battlefield buff and keeps printed Deathrattle and Golden premium");
        victim.Damage = victim.BaseHealth - 1;
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "CS2_008"), victim);
        var shadow = (Minion)owner.HandZone.Single(c => c.Card.Id == "EX1_556" && c.Id != gold.Id);
        Check(shadow.Id != victim.Id && shadow.AttackDamage == 1 && shadow.Health == 1 && shadow.Cost == 1 && shadow.HasDeathrattle &&
            owner.BoardZone.Any(m => m.Card.Id == "skele21"), "Sonya generates the 1/1 one-cost minion while the original Deathrattle still resolves");
        Console.WriteLine("PASS M7 mechanic LOOT_165 LOOT_165e LOOT_516: Golden backward copy, original Deathrattle, and Sonya's exact 1/1/1 copy");
    }

    private static void ReturnToHandCopies()
    {
        foreach (var (id, friendly, discount) in new[] { ("DREAM_04", false, 0), ("EX1_581", false, 0),
            ("EX1_049", true, 0), ("PART_002", true, 0), ("OG_080c", true, 2), ("NEW1_005", false, 0) })
        {
            var game = HeroFight("GILA_600h", p1Hand: new[] { id, "CS2_008" }, startingBoard: new[] { "CS2_182", "GILA_601" },
                p2Board: new[] { "CS2_182", "GILA_601" });
            var player = game.Player1;
            var owner = friendly ? player : game.Player2;
            var target = owner.BoardZone.First();
            target.AttackDamage = 9;
            target.Damage = 2;
            target.HasDivineShield = true;
            if (id == "NEW1_005") PlayCard(game, player, player.HandZone.Single(c => c.Card.Id == "CS2_008"), game.Player2.Hero);
            var source = player.HandZone.Single(c => c.Card.Id == id);
            GiveMana(player);
            Check(!PlayOptions(source).Any(t => t.Target?.Card.Id == "GILA_601"), id + " offers no Cannon target");
            PlayCard(game, player, source, target);
            Check(target.Zone == owner.HandZone && target.Controller == owner && target.Health == 5 && target.AttackDamage == 4 &&
                target.Cost == 4 - discount && !target.HasDivineShield && owner.BoardZone.Any(m => m.Card.Id == "GILA_601"),
                id + " returns the exact actor, resets damage and grants, and applies the authored cost");
            if (id == "OG_080c") Check(target.AppliedEnchantments?.Any(e => e.Card.Id == "OG_080ae") == true,
                "Bloodthistle Toxin attaches its exact discount enchantment");
            Console.WriteLine($"PASS M7 mechanic {(id == "OG_080c" ? id + " OG_080ae" : id)}: exact return actor, old stat reset, legal side and Cannon exclusion");
        }
    }

    [GroupProof("monster-hunt-wild-recovery")]
    internal static void VerifyWildRecovery()
    {
        var failures = new List<string>();
        foreach (Action proof in new Action[] { DiamondSpellstones, RummagingKobold, GoldenMonkey, LegacyTrackingDraw })
        {
            try { proof(); }
            catch (Exception error) { failures.Add(proof.Method.Name + ": " + error.Message); }
        }
        Check(failures.Count == 0, string.Join("\n", failures));
    }

    private static void DiamondSpellstones()
    {
        foreach (var (card, count) in new[] { ("LOOT_507t", 3), ("LOOT_507t2", 4) })
        foreach (int filled in new[] { 1, 5 })
        {
            string[] deadIds = { "CS2_182", "CS2_182", "CS2_120", "EX1_556", "CS2_231" };
            var game = HeroFight("GILA_600h", p1Hand: new[] { card }, startingBoard: deadIds, p2Board: new[] { "CS2_200" });
            var owner = game.Player1;
            var dead = owner.BoardZone.ToDictionary(m => m.Id, m => m.Card.Id);
            foreach (var minion in owner.BoardZone.ToArray()) { minion.AttackDamage = 9; minion.Destroy(); }
            game.Player2.BoardZone.Single().Destroy();
            game.DeathProcessingAndAuraUpdate();
            foreach (var token in owner.BoardZone.ToArray()) { token.Destroy(); }
            game.DeathProcessingAndAuraUpdate();
            var eligible = owner.GraveyardZone.OfType<Minion>().Select(m => m.Card.Id).ToHashSet();
            for (int i = 0; i < filled; i++) PutOnBoard(owner, "GILA_601");
            PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == card));
            var corpses = owner.BoardZone.Skip(filled).ToArray();
            Check(corpses.Length == Math.Min(count, 7 - filled) && corpses.Select(c => c.Card.Id).Distinct().Count() == corpses.Length &&
                corpses.All(c => !dead.ContainsKey(c.Id) && eligible.Contains(c.Card.Id) && c.Health == c.Card.Health && c.AttackDamage == c.Card.ATK),
                card + " resurrects distinct fresh friendly minions only, up to the open slots");
        }
        Console.WriteLine("PASS M7 mechanic LOOT_507t LOOT_507t2: distinct friendly deaths, fresh printed bodies, and board capacity");
    }

    private static void RummagingKobold()
    {
        foreach (bool destroyed in new[] { false, true })
        {
            var game = HeroFight("GILA_600h", p1Hand: new[] { "LOOT_389", "CS2_106", "EX1_567", "EX1_411" });
            var player = game.Player1;
            PlayCard(game, player, player.HandZone.Single(c => c.Card.Id == "CS2_106"));
            var weapon = player.Hero.Weapon;
            weapon.AttackDamage = 7;
            if (destroyed) PlayCard(game, player, player.HandZone.Single(c => c.Card.Id == "EX1_567"));
            Check(Generic.DiscardBlock(player, player.HandZone.Single(c => c.Card.Id == "EX1_411")),
                "the control weapon was discarded without being equipped");
            game = Game.LoadSnapshotWithPools(game.SaveSnapshot(), game.OfflinePools);
            player = game.Player1;
            PlayCard(game, player, player.HandZone.Single(c => c.Card.Id == "LOOT_389"));
            var recovered = player.HandZone.OfType<Weapon>().Where(w => w.Card.Id != "EX1_567").ToArray();
            Check(recovered.Length == (destroyed ? 1 : 0) && (!destroyed || recovered[0].Card.Id == "CS2_106" && recovered[0].Id != weapon.Id &&
                recovered[0].AttackDamage == weapon.Card.ATK && recovered[0].Durability == weapon.Card[GameTag.DURABILITY]),
                "the Kobold retrieves a fresh destroyed friendly weapon after restore and ignores equipped and discarded weapons");
        }
        Console.WriteLine("PASS M7 mechanic LOOT_389: replaced weapon recovery at printed stats and equipped-only control");
    }

    private static void GoldenMonkey()
    {
        var game = HeroFight("GILA_600h", p1Hand: new[] { "LOE_019t", "CS2_008" }, wildPool: true);
        var owner = game.Player1;
        int deck = owner.DeckZone.Count, hand = owner.HandZone.Count;
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "LOE_019t"));
        var monkey = owner.HandZone.Concat(owner.DeckZone).Single(c => c.Card.Id == "LOE_019t2");
        Check(monkey is Minion m && m.HasTaunt && m.Card.ATK == 6 && m.Card.Health == 6 &&
            owner.DeckZone.Count == deck && owner.HandZone.Count == hand, "the Map first adds the exact Monkey then draws a real card");
        if (monkey.Zone == owner.DeckZone) Generic.Draw(owner, monkey);
        int count = owner.DeckZone.Count + owner.HandZone.Count;
        var originalDeck = owner.Opponent.DeckZone.Select(c => c.Id).ToArray();
        PlayCard(game, owner, monkey);
        Check(owner.BoardZone.Single().Id == monkey.Id && owner.HandZone.Concat(owner.DeckZone).Count() == count - 1 &&
            owner.HandZone.Concat(owner.DeckZone).All(c => c is Minion && c.Card.Rarity == Rarity.LEGENDARY) &&
            owner.Opponent.DeckZone.Select(c => c.Id).SequenceEqual(originalDeck), "the Monkey converts both friendly zones and leaves the other side alone");
        Console.WriteLine("PASS M7 mechanic LOE_019t LOE_019t2: shuffle before draw, exact 6/6 Taunt, and both friendly zones become Legendary minions");
    }

    private static void LegacyTrackingDraw()
    {
        var game = HeroFight("GILA_400h", p1Hand: new[] { "DS1_184" },
            p1Deck: Enumerable.Repeat("CS2_029", 12).ToArray());
        var owner = game.Player1;
        var ambush = Entity.FromCard(owner, Cards.FromId("LOOT_026e"), zone: owner.DeckZone);
        var replacement = Entity.FromCard(owner, Cards.FromId("CS2_008"), zone: owner.DeckZone);
        int[] remaining = owner.DeckZone.Where(c => c.Id != ambush.Id && c.Id != replacement.Id).Select(c => c.Id).ToArray();
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "DS1_184"));
        Check(owner.Choice.Choices.Select(id => game.IdEntityDic[id].Card.Id).Order().SequenceEqual(
            new[] { "CS2_008", "CS2_029", "LOOT_026e" }), "Tracking offers three distinct definitions from the deck");
        var restored = Game.LoadSnapshotWithPools(game.SaveSnapshot(), game.OfflinePools);
        foreach (var branch in new[] { game, restored })
        {
            var hunter = branch.Player1;
            Check(branch.Process(ChooseTask.Pick(hunter, ambush.Id)), "Tracking selection is legal after restore");
            Check(hunter.Choice == null && hunter.BoardZone.SingleOrDefault()?.Card.Id == "LOOT_026t" &&
                hunter.HandZone.Any(c => c.Id == replacement.Id) && hunter.DeckZone.Select(c => c.Id).SequenceEqual(remaining),
                "the selected Ambush casts when drawn and draws the next real card without discarding the other offers");
        }
        Console.WriteLine("PASS M7 mechanic DS1_184: distinct deck Discover, Cast When Drawn, deck retention and snapshot restore");
    }
}
