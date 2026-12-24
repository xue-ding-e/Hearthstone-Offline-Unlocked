using SabberStoneCore.Actions;
using SabberStoneCore.CardSets.Client.Adventures.MonsterHunt;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Decisions;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class MonsterHuntHeroesProof
{
    [GroupProof("monster-hunt-card-sweep")]
    internal static void VerifyCardSweep()
    {
        ParrotDraw();
        HulkAttack();
        CrossZoneDeathrattles();
        CannonExclusions();
        ScavengeChoices();
        SackOfGnomesPool();
        DiamondSpellstone();
        RecklessFlurry();
        ShiftingScroll();
        UnidentifiedShield();
        RewindAfterTemporalLoop();
    }

    private static void ParrotDraw()
    {
        foreach (bool hasPirate in new[] { true, false })
        {
            var game = HeroFight("GILA_500h3", p1Hand: new[] { "NEW1_016" });
            var owner = game.Player1;
            if (hasPirate) Entity.FromCard(owner, Cards.FromId("CS2_146"), zone: owner.DeckZone);
            int before = owner.DeckZone.Count;
            PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "NEW1_016"));
            Check(owner.HandZone.Count(c => c.Card.Id == "CS2_146") == (hasPirate ? 1 : 0)
                && owner.DeckZone.Count == before - (hasPirate ? 1 : 0),
                "Captain's Parrot draws one Pirate, and draws nothing when the deck has no Pirate");
        }
        Console.WriteLine("PASS M7 mechanic NEW1_016: only the Pirate in deck is drawn; no-match control");
    }

    private static void HulkAttack()
    {
        var game = HeroFight("GILA_600h", startingBoard: new[] { "GILA_601", "GIL_655", "CS2_171" },
            p2Board: new[] { "CS2_171" });
        var warrior = game.Player1;
        var hulk = warrior.BoardZone.Single(m => m.Card.Id == "GIL_655");
        var boar = warrior.BoardZone.Single(m => m.Card.Id == "CS2_171");
        Attack(game, boar, game.Player2.Hero);
        Check(hulk.AttackDamage == 3, "a friendly minion attack grows Festeroot Hulk after combat");
        Attack(game, hulk, game.Player2.Hero);
        Check(hulk.AttackDamage == 4 && game.Player2.Hero.Health == 26, "Festeroot Hulk grows from its own attack after damage");
        warrior.Hero.AddWeapon((Weapon)Entity.FromCard(warrior, Cards.FromId("CS2_106")));
        Check(game.Process(HeroAttackTask.Any(warrior, game.Player2.Hero)) && hulk.AttackDamage == 4,
            "a hero attack does not grow Festeroot Hulk");
        Check(game.Process(EndTurnTask.Any(warrior)), "the opposing minion gets its turn");
        Attack(game, game.Player2.BoardZone.Single(), game.Player1.Hero);
        Check(hulk.AttackDamage == 4, "an enemy minion's attack does not grow Festeroot Hulk");
        var restored = Game.LoadSnapshotWithPools(game.SaveSnapshot(), game.OfflinePools);
        Check(((Minion)restored.IdEntityDic[hulk.Id]).AttackDamage == 4, "Grown enchantments persist in a snapshot");
        Console.WriteLine("PASS M7 mechanic GIL_655 GIL_655e: allied/self attacks; enemy/hero controls; restore");
    }

    private static void CrossZoneDeathrattles()
    {
        var game = HeroFight("GILA_400h", loadout: new[] { "GILA_415", "GILA_805" },
            p1Hand: new[] { "FP1_002", "FP1_007", "EX1_312" }, p2Board: new[] { "GILA_601", "CS2_182" });
        var owner = game.Player1;
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "FP1_002"), position: 0);
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "FP1_007"), position: owner.BoardZone.Count);
        var afterPlay = owner.BoardZone.Select(c => c.Card.Id).ToArray();
        Check(afterPlay.Count(id => id == "FP1_002t") == 2 && afterPlay.Count(id => id == "FP1_007t") == 1
            && afterPlay.Contains("FP1_002") && afterPlay.Contains("FP1_007"),
            "Lunar Signet resolves Haunted Creeper's Spiders and Nerubian Egg replacement (" + string.Join(", ", afterPlay) + ")");
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "EX1_312"));
        var afterDeath = owner.BoardZone.Select(c => c.Card.Id).ToArray();
        Check(afterDeath.Count(id => id == "FP1_002t") == 2 && afterDeath.Count(id => id == "FP1_007t") == 1 && afterDeath.Length == 3
            && game.Player2.BoardZone.Single().Card.Id == "GILA_601",
            "Twisting Nether spares Cannon and both Deathrattles resolve");
        Console.WriteLine("PASS M7 mechanic FP1_002 FP1_002t FP1_007 FP1_007t EX1_312 GILA_415 GILA_805: deathrattles and Cannon exclusion");
    }

    private static void CannonExclusions()
    {
        var game = HeroFight("GILA_600h", startingBoard: new[] { "GILA_601" },
            p2Board: new[] { "GILA_601", "CS2_182" }, p1Hand: new[] { "EX1_617", "EX1_083" });
        var owner = game.Player1;
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "EX1_083"));
        Check(game.Player2.BoardZone.First().Card.Id == "GILA_601" &&
            game.Player2.BoardZone.Last().Card.Id is "EX1_tk29" or "EX1_tk28",
            "Tinkmaster transforms the only other interactable minion");
        int victim = game.Player2.BoardZone.Last().Id;
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "EX1_617"));
        Check(game.Player2.BoardZone.Single().Card.Id == "GILA_601", "Deadly Shot skips Cannon and destroys its only eligible target");
        Check(game.PowerHistory.Last.OfType<SabberStoneCore.Kettle.PowerHistoryMetaData>().Any(metadata =>
            metadata.Type == MetaDataType.TARGET && metadata.Info.SequenceEqual(new[] { victim })),
            "Deadly Shot publishes the actual victim for its native effect");
        Console.WriteLine("PASS M7 mechanic EX1_083 EX1_617 GILA_601: random transform and destroy ignore Cannons");
    }

    private static void ScavengeChoices()
    {
        var game = HeroFight("GILA_500h3", p1Hand: new[] { "CS2_029", "EX1_278", "GILA_500p2t" },
            loadout: new[] { "GILA_511", "GILA_513" });
        var owner = game.Player1;
        var enemy = game.Player2.Hero;
        foreach (string id in new[] { "CS2_029", "EX1_278", "GILA_500p2t" })
            PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == id), enemy);
        UseHeroPower(game, owner);
        var offer = owner.Choice.Choices.Select(id => game.IdEntityDic[id]).ToArray();
        Check(offer.Select(c => c.Card.Id).ToHashSet().SetEquals(new[] { "CS2_029", "EX1_278" }),
            "Scavenge only offers played class spells, excluding the neutral Small Rock");
        int selected = offer.Single(c => c.Card.Id == "CS2_029").Id;
        var pending = game.GetPendingDecisions().Single(d => d.ControllerId == owner.Id);
        Check(game.TryAnswer(new DecisionAnswer(pending.Id, pending.ControllerId, new[] { selected }), out _),
            "the Scavenge Discover choice resolves");
        Check(owner.HandZone.Single(c => c.Id == selected).Cost == 3 && !owner.Hero.HeroPower.IsExhausted,
            "Sticky Fingers discounts the selected spell and Cult of the Wolf permits a second use");
        UseHeroPower(game, owner);
        Check(owner.Hero.HeroPower.IsExhausted, "a third Scavenge is refused");
        Console.WriteLine("PASS M7 mechanic GILA_500p2 GILA_500p2t GILA_511 GILA_513 CS2_029 EX1_278: generated spell, cost, choice and exclusions");
    }

    private static void SackOfGnomesPool()
    {
        var pool = MonsterHuntActiveTreasures.Gnomes;
        var invalid = pool.Where(id => Cards.FromId(id) is not { Implemented: true, Collectible: true, Type: CardType.MINION }).ToArray();
        Check(pool.Count == 52 && pool.Distinct().Count() == pool.Count && invalid.Length == 0,
            "Sack has 52 unique implemented collectible minions. Invalid: " + string.Join(", ", invalid));
        foreach (string observed in new[] { "AT_096", "GVG_098", "ICC_083", "LOOT_306", "LOOT_415", "GVG_122" })
            Check(pool.Contains(observed), "Sack of Gnomes includes reported retail summon " + observed);
        var seen = new HashSet<string>();
        bool repeated = false;
        foreach (int seed in Enumerable.Range(1, 96))
        {
            bool includeCannon = seed % 2 == 0;
            var game = HeroFight("GILA_600h", seed: seed,
                startingBoard: includeCannon ? new[] { "GILA_601" } : null,
                p1Hand: new[] { "GILA_BOSS_26t2" });
            var owner = game.Player1;
            var sack = owner.HandZone.Single(c => c.Card.Id == "GILA_BOSS_26t2");
            int playerDeck = owner.DeckZone.Count, opponentDeck = owner.Opponent.DeckZone.Count;
            int hand = owner.HandZone.Count;
            PlayCard(game, owner, sack);
            var gnomes = owner.BoardZone.Interactable.Select(m => m.Card.Id).ToArray();
            Check(owner.BoardZone.IsFull && gnomes.Length == (includeCannon ? 6 : 7) && gnomes.All(pool.Contains) &&
                owner.Opponent.BoardZone.IsEmpty && owner.Hero.Armor == 0 && owner.HandZone.Count == hand - 1 &&
                owner.DeckZone.Count == playerDeck && owner.Opponent.DeckZone.Count == opponentDeck &&
                game.HistoryFacts.Query.Plays().All(f => f.EntityId == sack.Id),
                "Sack fills every open slot by summoning without Battlecries");
            seen.UnionWith(gnomes);
            repeated |= gnomes.Distinct().Count() < gnomes.Length;
        }
        Check(seen.SetEquals(pool) && repeated, "every roster member can be summoned in a Warrior's Standard-configured match, including repeats");
        Console.WriteLine("PASS M7 mechanic GILA_BOSS_26t2: all 52 roster members, repeats, empty and Cannon boards, no Battlecries");
    }

    private static void Attack(Game game, Minion minion, ICharacter target)
    {
        var attack = minion.Controller.Options().Single(t => t.PlayerTaskType == PlayerTaskType.MINION_ATTACK
            && t.Source.Id == minion.Id && t.Target.Id == target.Id);
        Check(game.Process(attack), minion.Card.Id + " attacks");
    }

    private static void DiamondSpellstone()
    {
        const string spell = "LOOT_507";
        var empty = HeroFight("GILA_900h", p1Hand: new[] { spell });
        PlayCard(empty, empty.Player1, empty.Player1.HandZone.Single(c => c.Card.Id == spell));
        Check(empty.Player1.BoardZone.IsEmpty, "Diamond Spellstone does nothing before any friendly deaths");

        var game = HeroFight("GILA_900h", p1Hand: new[] { spell },
            startingBoard: new[] { "CS2_171", "CS2_171", "CS2_182" }, p2Board: new[] { "CS2_231" });
        foreach (var minion in game.Player1.BoardZone.Concat(game.Player2.BoardZone).ToArray()) minion.Destroy();
        game.DeathProcessingAndAuraUpdate();
        PlayCard(game, game.Player1, game.Player1.HandZone.Single(c => c.Card.Id == spell));
        Check(game.Player1.BoardZone.Select(c => c.Card.Id).OrderBy(id => id).SequenceEqual(new[] { "CS2_171", "CS2_182" }),
            "Diamond Spellstone resurrects two different friendly minions, excluding enemy deaths and duplicates");
        Console.WriteLine("PASS M7 mechanic LOOT_507: empty graveyard and distinct friendly resurrection");
    }

    private static void RecklessFlurry()
    {
        foreach (int armor in new[] { 0, 3 })
        {
            var game = HeroFight("GILA_600h", p1Hand: new[] { "LOOT_364" },
                startingBoard: new[] { "GILA_601", "CS2_182" }, p2Board: new[] { "CS2_182" });
            var owner = game.Player1;
            owner.Hero.Armor = armor;
            PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "LOOT_364"));
            Check(owner.Hero.Armor == 0 && owner.BoardZone.First().Damage == 0 &&
                owner.BoardZone.Last().Damage == armor && game.Player2.BoardZone.Single().Damage == armor,
                "Reckless Flurry spends all armor and damages both boards while excluding the Cannon");
        }
        Console.WriteLine("PASS M7 mechanic LOOT_364: both boards take damage based on armor; no damage at zero armor");
    }

    private static void ShiftingScroll()
    {
        var game = HeroFight("GILA_900h");
        var owner = game.Player1;
        var scroll = PlayToHand(owner, "LOOT_104");
        Check(owner.Options().All(t => t.Source?.Id != scroll.Id), "Shifting Scroll cannot be played before its first shift");
        Check(game.Process(EndTurnTask.Any(owner)) && game.IdEntityDic[scroll.Id].Card.Id == "LOOT_104",
            "Shifting Scroll does not transform on the opponent's turn");
        Check(game.Process(EndTurnTask.Any(owner.Opponent)), "begin the Scroll owner's next turn");
        var shifted = game.IdEntityDic[scroll.Id];
        int mageClass = 1 << ((int)CardClass.MAGE - 1);
        Check(shifted.Card.Id != "LOOT_104" && (OfflineCardPools.PrintedClassMask(shifted.Card) & mageClass) != 0 && shifted.Card.Type == CardType.SPELL &&
            shifted.Zone == owner.HandZone,
            $"Shifting Scroll becomes a Mage spell in the same hand slot ({shifted.Card.Id}, {shifted.Card.Class}, {shifted.Zone?.Type})");
        Check(shifted.AppliedEnchantments?.Any(actor => actor.Card.Id == "LOOT_104e") == true,
            "Shifting Scroll retains the enchantment that schedules its next shift");
        Console.WriteLine("PASS M7 mechanic LOOT_104 LOOT_104e: only shifts in hand on the owner's turn, into a Mage spell");
    }

    private static void UnidentifiedShield()
    {
        var seen = new HashSet<string>();
        for (int seed = 1; seed <= 32 && seen.Count < 4; seed++)
        {
            var game = HeroFight("GILA_600h", p1Hand: new[] { "LOOT_285" }, seed: seed);
            var owner = game.Player1;
            var shield = owner.HandZone.Single(c => c.Card.Id.StartsWith("LOOT_285t", StringComparison.Ordinal));
            string variant = shield.Card.Id;
            if (!seen.Add(variant)) continue;
            PlayCard(game, owner, shield, variant == "LOOT_285t2" ? owner.Opponent.Hero : null);
            Check(owner.Hero.Armor == (variant == "LOOT_285t" ? 15 : 5)
                && owner.Opponent.Hero.Health == (variant == "LOOT_285t2" ? 25 : 30),
                variant + " grants the right armor and applies damage only for Serrated Shield");
            Check(variant == "LOOT_285t3" ? owner.BoardZone.Single().Card.Id == "LOOT_285t3t" : owner.BoardZone.IsEmpty,
                variant + " summons a Golem only for Runed Shield");
            Check(variant == "LOOT_285t4" ? owner.Hero.Weapon?.Card.Id == "LOOT_285t4t" : owner.Hero.Weapon == null,
                variant + " equips a weapon only for Spiked Shield");
        }
        Check(seen.Count == 4, "Unidentified Shield can reveal each of the four variants");
        Console.WriteLine("PASS M7 mechanic LOOT_285 LOOT_285t LOOT_285t2 LOOT_285t3 LOOT_285t3t LOOT_285t4 LOOT_285t4t: all four hand transforms and effects");
    }

    private static void RewindAfterTemporalLoop()
    {
        var game = HeroFight("GILA_900h", p1Hand: new[] { "CS2_029" }, p2Board: new[] { "CS2_120" },
            loadout: new[] { "GILA_911", "GILA_813" }, playerHealth: 45);
        game = Game.LoadSnapshotWithPools(game.SaveSnapshot(), game.OfflinePools);
        UseHeroPower(game, game.Player1);
        Check(game.Player1.Hero.HeroPower.IsExhausted, "Temporal Loop reaches a playable restored turn");
        game.Player1.Hero.Damage = 43;
        PlayCard(game, game.Player1, game.Player1.HandZone.Single(c => c.Card.Id == "CS2_029"), game.Player1.Hero);
        var owner = game.Player1;
        Check(game.State == State.RUNNING && game.Turn == 1 && owner.Hero.Health == 45 &&
            game.Player2.BoardZone.Single().Card.Id == "CS2_120", "Rewind restarts with encounter Health and its starting actors");
        Check(RunDeckRules.RemovedPassives(owner).SequenceEqual(new[] { "GILA_911" }) &&
            owner.AppliedEnchantments.All(e => e.Card.Id != "GILA_911e") &&
            owner.HandZone.Where(c => c.Card.Id == "CS2_182").Any(c => c.Cost == 3),
            "Rewind consumes itself and preserves the other passive from the encounter setup");
        Console.WriteLine("PASS M7 mechanic GILA_900p GILA_911 GILA_911e GILA_813 GILA_813e: turn reset, snapshot reload and lethal restart preserve encounter setup");
    }
}
