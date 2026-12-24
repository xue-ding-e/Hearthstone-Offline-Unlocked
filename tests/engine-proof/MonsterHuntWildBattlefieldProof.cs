using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class MonsterHuntHeroesProof
{
    [GroupProof("monster-hunt-wild-battlefield")]
    internal static void VerifyWildBattlefield()
    {
        foreach (bool alliedBeast in new[] { false, true })
        {
            var game = HeroFight("GILA_400h", p1Hand: new[] { "EX1_539" },
                startingBoard: alliedBeast ? new[] { "CS2_171" } : new[] { "GILA_601" }, p2Board: new[] { "CS2_171" });
            PlayCard(game, game.Player1, game.Player1.HandZone.Single(c => c.Card.Id == "EX1_539"), game.Player2.Hero);
            Check(game.Player2.Hero.Damage == (alliedBeast ? 5 : 3),
                "Kill Command's increased damage depends on a friendly Beast");
        }
        Console.WriteLine("PASS M7 mechanic EX1_539: friendly Beast damage bonus, opposing Beast and Cannon controls");

        var warriorGame = HeroFight("GILA_600h", p1Hand: new[] { "CS2_108", "EX1_392" },
            startingBoard: new[] { "GILA_601", "CS2_182" }, p2Board: new[] { "GILA_601", "CS2_182" });
        var warrior = warriorGame.Player1;
        GiveMana(warrior);
        var execute = warrior.HandZone.Single(c => c.Card.Id == "CS2_108");
        warrior.BoardZone.Last().Damage = 1;
        Check(PlayOptions(execute).Length == 0, "an injured ally does not make Execute available");
        var victim = warrior.Opponent.BoardZone.Last();
        victim.Damage = 1;
        Check(PlayOptions(execute).Single().Target.Id == victim.Id, "Execute offers the injured enemy minion only");
        warrior.Hero.Damage = 2;
        int deck = warrior.DeckZone.Count;
        PlayCard(warriorGame, warrior, warrior.HandZone.Single(c => c.Card.Id == "EX1_392"));
        Check(warrior.DeckZone.Count == deck - 2, "Battle Rage counts the injured friendly hero and minion only");
        PlayCard(warriorGame, warrior, execute, victim);
        Check(victim.Zone == warrior.Opponent.GraveyardZone && warrior.Opponent.BoardZone.Single().Card.Id == "GILA_601",
            "Execute destroys the injured enemy and leaves the Cannon");
        Console.WriteLine("PASS M7 mechanic CS2_108 EX1_392: damaged-enemy targeting and friendly injury count");

        var drakeGame = HeroFight("GILA_600h", p1Hand: new[] { "UNG_848" },
            startingBoard: new[] { "GILA_601", "CS2_182" }, p2Board: new[] { "GILA_601", "CS2_182" });
        warrior = drakeGame.Player1;
        var drake = (Minion)warrior.HandZone.Single(c => c.Card.Id == "UNG_848");
        PlayCard(drakeGame, warrior, drake);
        var boards = warrior.BoardZone.Concat(warrior.Opponent.BoardZone).ToArray();
        Check(drake.Damage == 0 && drake.HasTaunt &&
            boards.Where(m => m.Card.Id == "CS2_182").All(m => m.Damage == 2) &&
            boards.Where(m => m.Card.Id == "GILA_601").All(m => m.Damage == 0),
            "Primordial Drake hits both boards, excluding itself and both Cannons");
        Console.WriteLine("PASS M7 mechanic UNG_848: both sides of the Battlecry and three protected actors");

        foreach (int filled in new[] { 0, 6, 7 })
        {
            var game = HeroFight("GILA_400h", p1Hand: new[] { "GIL_682" },
                p2Board: Enumerable.Repeat("CS2_231", filled).ToArray());
            var hunter = game.Player1;
            PlayCard(game, hunter, hunter.HandZone.Single(c => c.Card.Id == "GIL_682"));
            var mucklings = hunter.Opponent.BoardZone.Where(m => m.Card.Id == "GIL_682t").ToArray();
            Check(hunter.BoardZone.Single().IsRush && mucklings.Length == Math.Min(2, 7 - filled) &&
                mucklings.All(m => m.AttackDamage == 2 && m.Health == 1),
                "Muck Hunter summons up to two Mucklings on the opponent's board, respecting capacity");
        }
        Console.WriteLine("PASS M7 mechanic GIL_682 GIL_682t: hostile summon and board-capacity boundary");

        var highmaneGame = HeroFight("GILA_400h", startingBoard: new[] { "EX1_534" },
            loadout: new[] { "GILA_415" }, p1Hand: new[] { "EX1_534" });
        var highmaneOwner = highmaneGame.Player1;
        PlayCard(highmaneGame, highmaneOwner, highmaneOwner.HandZone.Single(c => c.Card.Id == "EX1_534"));
        Check(highmaneOwner.BoardZone.Count(m => m.Card.Id == "EX1_534t") == 2,
            "Lunar Signet activates played Highmane, leaving the starting copy's Deathrattle unused");
        highmaneOwner.BoardZone.First(m => m.Card.Id == "EX1_534").Destroy();
        highmaneGame.DeathProcessingAndAuraUpdate();
        Check(highmaneOwner.BoardZone.Count(m => m.Card.Id == "EX1_534t" && m.AttackDamage == 2 && m.Health == 2) == 4,
            "Highmane summons two additional Hyenas when it dies");
        Console.WriteLine("PASS M7 mechanic EX1_534 EX1_534t: normal death plus Lunar Signet activation");
    }

    [GroupProof("monster-hunt-wild-support")]
    internal static void VerifyWildSupport()
    {
        var sylvanasGame = HeroFight("GILA_600h", startingBoard: new[] { "EX1_016" },
            p2Board: new[] { "GILA_601", "CS2_182" });
        var owner = sylvanasGame.Player1;
        var stolen = owner.Opponent.BoardZone.Last();
        stolen.Damage = 2;
        owner.BoardZone.Single().Destroy();
        sylvanasGame.DeathProcessingAndAuraUpdate();
        Check(owner.BoardZone.Single() == stolen && stolen.Controller == owner && stolen.Health == 3 &&
            owner.Opponent.BoardZone.Single().Card.Id == "GILA_601",
            "Sylvanas steals the existing eligible minion with its damage and leaves the Cannon");
        Console.WriteLine("PASS M7 mechanic EX1_016: Cannon exclusion and control transfer preserves the wounded actor");

        var oracleGame = HeroFight("GILA_500h3", p1Hand: new[] { "EX1_050" });
        owner = oracleGame.Player1;
        var rival = owner.Opponent;
        while (rival.HandZone.FreeSpace > 0) PlayToHand(rival, "CS2_231");
        int firstDeck = owner.DeckZone.Count, secondDeck = rival.DeckZone.Count, firstHand = owner.HandZone.Count;
        int graveyard = rival.GraveyardZone.Count;
        PlayCard(oracleGame, owner, owner.HandZone.Single(c => c.Card.Id == "EX1_050"));
        Check(owner.HandZone.Count == firstHand + 1 && owner.DeckZone.Count == firstDeck - 2 &&
            rival.HandZone.IsFull && rival.DeckZone.Count == secondDeck - 2 && rival.GraveyardZone.Count == graveyard + 2,
            "Coldlight Oracle draws two per side and burns only the overdrawn cards");
        Console.WriteLine("PASS M7 mechanic EX1_050: asymmetric hand capacity and overdraw on the opposing side");

        foreach (bool full in new[] { false, true })
        {
            var flanking = HeroFight("GILA_400h", p1Hand: new[] { "LOOT_077" }, p2Board: new[] { "CS2_171" },
                startingBoard: Enumerable.Repeat("CS2_231", full ? 7 : 0).ToArray());
            owner = flanking.Player1;
            PlayCard(flanking, owner, owner.HandZone.Single(c => c.Card.Id == "LOOT_077"), owner.Opponent.BoardZone.Single());
            Check(owner.Opponent.BoardZone.IsEmpty && owner.BoardZone.Count(m => m.Card.Id == "LOOT_077t" &&
                m.AttackDamage == 3 && m.Health == 3) == (full ? 0 : 1),
                "Flanking Strike destroys its target and summons a Wolf when there is room");
        }
        Console.WriteLine("PASS M7 mechanic LOOT_077 LOOT_077t: lethal hit still summons, and full board still allows damage");

        var artificer = HeroFight("GILA_900h", startingBoard: new[] { "LOOT_231" }, p1Hand: new[] { "CS2_029" });
        owner = artificer.Player1;
        var discounted = owner.HandZone.Single(c => c.Card.Id == "CS2_029");
        discounted.Cost = 2;
        PlayCard(artificer, owner, discounted, owner.Opponent.Hero);
        Check(owner.Hero.Armor == 2, "Arcane Artificer uses the discounted spell cost");
        Check(artificer.Process(EndTurnTask.Any(owner)), "the opposing spell happens on its caster's turn");
        PlayCard(artificer, owner.Opponent, PlayToHand(owner.Opponent, "CS2_029"), owner.Hero);
        Check(owner.Hero.Armor == 0 && owner.Hero.Damage == 4, "an opposing spell consumes Armor without granting any");
        Console.WriteLine("PASS M7 mechanic LOOT_231: scaled armor from paid spell cost and opposing spell control");

        // Finding #010 regression: AuraEffects minion-only slots must not index out of range on spells, weapons, or heroes.
        foreach (var type in new[] { CardType.SPELL, CardType.WEAPON, CardType.HERO, CardType.LOCATION })
        {
            var aura = new SabberStoneCore.Enchants.AuraEffects(type);
            if (type == CardType.HERO) aura[GameTag.IMMUNE_WHILE_ATTACKING] = 1;
            Check(!aura.Rush && !aura.Lifesteal && !aura.CantAttack
                && aura[GameTag.RUSH] == 0 && aura[GameTag.LIFESTEAL] == 0,
                $"non-minion AuraEffects({type}) returns 0/false for minion-only tags without throwing or aliasing");
        }
        Console.WriteLine("PASS AuraEffects non-minion tag bounds (SPELL, WEAPON, HERO, LOCATION)");
    }

    [GroupProof("monster-hunt-wild-generation")]
    internal static void VerifyWildGeneration()
    {
        foreach (bool full in new[] { false, true })
        {
            var game = HeroFight("GILA_400h", startingBoard: new[] { "GVG_114", "FP1_011" });
            var owner = game.Player1;
            if (full)
            {
                while (owner.HandZone.FreeSpace > 0) PlayToHand(owner, "CS2_231");
            }
            var originalHand = owner.HandZone.ToArray();
            foreach (var minion in owner.BoardZone.ToArray()) minion.Destroy();
            game.DeathProcessingAndAuraUpdate();
            Check(owner.BoardZone.Single().Card.Rarity == Rarity.LEGENDARY,
                "the Wild Shredder Deathrattle summons one Legendary to its own side");
            var generated = owner.HandZone.Except(originalHand).ToArray();
            Check(full ? generated.Length == 0 : generated.Length == 1 && generated[0].Card.IsRace(Race.BEAST),
                "Webspinner generates one Beast only when its owner has hand space");
        }
        Console.WriteLine("PASS M7 mechanic GVG_114 FP1_011: simultaneous Wild Deathrattles and generation into board and hand");

        foreach (int filled in new[] { 6, 7 })
        {
            var game = HeroFight("GILA_400h", p1Hand: new[] { "LOOT_383" },
                p2Board: Enumerable.Repeat("CS2_231", filled).ToArray());
            var owner = game.Player1;
            PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "LOOT_383"));
            var enemy = owner.Opponent;
            Check(owner.BoardZone.Single().Card.Id == "LOOT_383" && enemy.BoardZone.Count == 7 &&
                (filled == 7 || enemy.BoardZone.Last().Card.Cost == 2),
                "Hungry Ettin generates only the opposing 2-Cost minion, and needs an opposing slot");
        }
        Console.WriteLine("PASS M7 mechanic LOOT_383: opposing capacity and generated minion cost");

        var companionIds = new HashSet<string> { "NEW1_032", "NEW1_033", "NEW1_034" };
        var companions = HeroFight("GILA_400h", p1Hand: new[] { "NEW1_031" },
            startingBoard: Enumerable.Repeat("CS2_231", 6).ToArray());
        var hunter = companions.Player1;
        PlayCard(companions, hunter, hunter.HandZone.Single(c => c.Card.Id == "NEW1_031"));
        var companion = hunter.BoardZone.Last();
        Check(companionIds.Contains(companion.Card.Id) && companion.Card.IsRace(Race.BEAST) &&
            PlayOptions(PlayToHand(hunter, "NEW1_031")).Length == 0,
            "Animal Companion summons an authored Beast and then requires another open slot");
        Console.WriteLine("PASS M7 mechanic NEW1_031: fixed Beast pool and full-board play restriction");
    }
}
