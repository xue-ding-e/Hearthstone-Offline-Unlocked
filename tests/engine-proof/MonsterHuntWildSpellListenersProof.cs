using SabberStoneCore.Enums;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class MonsterHuntHeroesProof
{
    [GroupProof("monster-hunt-wild-spell-listeners")]
    internal static void VerifyWildSpellListeners()
    {
        var failures = new List<string>();
        foreach (Action proof in new Action[] { SpellStatGrowth, SpellSummons, SpellDamageAndGeneration,
            SpellRefreshAndAtiesh, ManaBindAndCatTrick, WaygateProvenance })
        {
            try { proof(); }
            catch (Exception error) { failures.Add(proof.Method.Name + ": " + error.Message); }
        }
        Check(failures.Count == 0, string.Join("\n", failures));
    }

    private static void SpellStatGrowth()
    {
        var game = HeroFight("GILA_900h", startingBoard: new[] { "CFM_060", "EX1_055", "KAR_036", "NEW1_012" });
        var owner = game.Player1;
        var red = owner.BoardZone.Single(m => m.Card.Id == "CFM_060");
        var addict = owner.BoardZone.Single(m => m.Card.Id == "EX1_055");
        var anomaly = owner.BoardZone.Single(m => m.Card.Id == "KAR_036");
        var manaWyrm = owner.BoardZone.Single(m => m.Card.Id == "NEW1_012");
        for (int i = 1; i <= 2; i++)
        {
            PlayCard(game, owner, PlayToHand(owner, "GAME_005"));
            Check(red.AttackDamage == red.Card.ATK + 2 * i && addict.AttackDamage == addict.Card.ATK + 2 * i &&
                anomaly.Health == anomaly.Card.Health + i && manaWyrm.AttackDamage == manaWyrm.Card.ATK + i &&
                HasAttachment(red, "CFM_060e") && HasAttachment(addict, "EX1_055o") &&
                HasAttachment(anomaly, "KAR_036e") && HasAttachment(manaWyrm, "NEW1_012o"),
                "each friendly cast adds precisely its printed stat bonus");
        }
        Check(game.Process(EndTurnTask.Any(owner)), "begin the opposing turn");
        PlayCard(game, owner.Opponent, PlayToHand(owner.Opponent, "GAME_005"));
        Check(red.AttackDamage == red.Card.ATK + 4 && addict.AttackDamage == addict.Card.ATK &&
            anomaly.Health == anomaly.Card.Health + 2 && manaWyrm.AttackDamage == manaWyrm.Card.ATK + 2,
            "enemy spells do not grow friendly spell listeners and only the Addict's gains expire");
        Console.WriteLine("PASS M7 mechanic CFM_060 CFM_060e EX1_055 EX1_055o KAR_036 KAR_036e NEW1_012 NEW1_012o: permanent versus temporary stat growth and opposing-cast control");
    }

    private static void SpellSummons()
    {
        foreach (var (id, expected) in new (string, Func<Minion, bool>)[] {
            ("NEW1_026", m => m.Card.Id == "NEW1_026t" && m.AttackDamage == 1 && m.Health == 1),
            ("GIL_664", m => m.Card.Type == CardType.MINION && m.Card.Cost == 2 && m.Card.Collectible)
        })
        {
            var game = HeroFight("GILA_900h", startingBoard: new[] { id }.Concat(Enumerable.Repeat("GILA_601", 5)).ToArray());
            var owner = game.Player1;
            PlayCard(game, owner, PlayToHand(owner, "GAME_005"));
            Check(owner.BoardZone.IsFull && expected(owner.BoardZone.Interactable.Single(m => m.Card.Id != id)),
                id + " creates its eligible actor in the last slot");
            var intact = owner.BoardZone.Select(m => m.Id).ToArray();
            PlayCard(game, owner, PlayToHand(owner, "GAME_005"));
            Check(owner.BoardZone.Select(m => m.Id).SequenceEqual(intact), id + " leaves a full board intact on another spell");
        }
        Console.WriteLine("PASS M7 mechanic NEW1_026 NEW1_026t GIL_664: generated definition, final board slot and full board");
    }

    private static void SpellDamageAndGeneration()
    {
        var game = HeroFight("GILA_900h", startingBoard: new[] { "BRM_002", "EX1_559", "CFM_669", "CS2_142" },
            p2Board: new[] { "GILA_601", "CS2_182" });
        var owner = game.Player1;
        var enemy = owner.Opponent;
        var cannon = enemy.BoardZone.Single(m => m.Untouchable);
        var yeti = enemy.BoardZone.Single(m => m.Id != cannon.Id);
        PlayCard(game, owner, PlayToHand(owner, "GAME_005"));
        Check(owner.HandZone.Count(c => c.Card.Id == "CS2_029") == 1 && owner.HandZone.All(c => c.Card.Id != "GAME_005") &&
            enemy.Hero.Damage + yeti.Damage == 2 && cannon.Damage == 0 && owner.BoardZone.All(m => m.Damage == 0),
            "Antonidas creates one Fireball and Flamewaker deals exactly two unscaled enemy damage");
        Check(game.Process(EndTurnTask.Any(owner)), "begin the opposing turn");
        PlayCard(game, enemy, PlayToHand(enemy, "GAME_005"));
        Check(owner.HandZone.Count(c => c.Card.Id == "CS2_029") == 1 && owner.HandZone.Count(c => c.Card.Id == "GAME_005") == 1 &&
            enemy.Hero.Damage + yeti.Damage == 2 && owner.BoardZone.All(m => m.Damage == 0),
            "only Burgly Bully responds to an enemy spell");
        Console.WriteLine("PASS M7 mechanic BRM_002 EX1_559 CFM_669: enemy-only unscaled pings, Cannon exclusion, Fireball and Coin controller filters");
    }

    private static void SpellRefreshAndAtiesh()
    {
        var game = HeroFight("GILA_400h", startingBoard: new[] { "CFM_807" },
            p1Hand: new[] { "KAR_097t", "CS2_029" });
        var owner = game.Player1;
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "KAR_097t"));
        var atiesh = owner.Hero.Weapon;
        UseHeroPower(game, owner);
        Check(owner.Hero.HeroPower.IsExhausted, "Dog Whistle is used once");
        var fireball = owner.HandZone.Single(c => c.Card.Id == "CS2_029");
        fireball.Cost = 2;
        var old = owner.BoardZone.ToArray();
        PlayCard(game, owner, fireball, owner.Opponent.Hero);
        var summon = owner.BoardZone.Except(old).Single();
        Check(!owner.Hero.HeroPower.IsExhausted && owner.Options().Any(t => t.PlayerTaskType == PlayerTaskType.HERO_POWER) &&
            atiesh.Durability == 2 && summon.Card.Cost == 2 && summon.Card.Collectible,
            "Beardo gives a legal second power use and Atiesh uses the actual discounted spell cost");
        UseHeroPower(game, owner);
        Check(owner.BoardZone.Count(m => m.Card.Id == "GILA_400t") == 2 && atiesh.Durability == 2,
            "using the refreshed Hero Power does not consume Atiesh");
        Console.WriteLine("PASS M7 mechanic CFM_807 KAR_097t: legal hero-power refresh and summon at paid spell cost");
    }

    private static void ManaBindAndCatTrick()
    {
        var game = HeroFight("GILA_900h", p1Hand: new[] { "UNG_024", "KAR_004", "EX1_287" });
        var owner = game.Player1;
        var enemy = owner.Opponent;
        var bind = owner.HandZone.Single(c => c.Card.Id == "UNG_024");
        var trick = owner.HandZone.Single(c => c.Card.Id == "KAR_004");
        var counter = owner.HandZone.Single(c => c.Card.Id == "EX1_287");
        // Counterspell entered before Mana Bind and Cat Trick, so the first spell never resolves.
        PlayCard(game, owner, counter);
        PlayCard(game, owner, bind);
        PlayCard(game, owner, trick);
        while (!owner.HandZone.IsFull) PlayToHand(owner, "CS2_106");
        Check(game.Process(EndTurnTask.Any(owner)), "begin the opposing turn with the full hand");
        PlayCard(game, enemy, PlayToHand(enemy, "EX1_606"));
        Check(counter.Zone == owner.GraveyardZone && enemy.Hero.Armor == 0 && bind.Zone == owner.SecretZone &&
            trick.Zone == owner.SecretZone && owner.BoardZone.IsEmpty,
            "Counterspell stops the first spell and keeps the remaining Secrets armed");
        PlayCard(game, enemy, PlayToHand(enemy, "EX1_606"));
        var cat = owner.BoardZone.Single();
        Check(bind.Zone == owner.SecretZone && trick.Zone == owner.GraveyardZone && enemy.Hero.Armor == 5 &&
            cat.Card.Id == "KAR_004a" && cat.AttackDamage == 4 && cat.Health == 2 && cat.HasStealth,
            "Cat Trick creates a 4/2 Stealth Beast after the successful cast while Mana Bind waits for hand space");
        owner.HandZone.Remove(owner.HandZone.First());
        var original = PlayToHand(enemy, "EX1_606");
        PlayCard(game, enemy, original);
        var copy = owner.HandZone.Single(c => c.Card.Id == "EX1_606");
        Check(bind.Zone == owner.GraveyardZone && original.Zone == enemy.GraveyardZone && enemy.Hero.Armor == 10 &&
            copy.Id != original.Id && copy.Cost == 0, "Mana Bind captures an independent zero-cost copy without countering the third spell");
        Console.WriteLine("PASS M7 mechanic EX1_287 UNG_024 KAR_004 KAR_004a: ordered Secrets, full-hand hold, uncountered cast and discounted copy");
    }

    private static void WaygateProvenance()
    {
        var game = HeroFight("GILA_900h", p1Hand: new[] { "UNG_028" },
            p1Deck: Enumerable.Repeat("GAME_005", 16).ToArray());
        var owner = game.Player1;
        var quest = (Spell)owner.HandZone.Single(c => c.Card.Id == "UNG_028");
        PlayCard(game, owner, quest);
        PlayCard(game, owner, owner.HandZone.First(c => c.Card.Id == "GAME_005"));
        Check(quest.QuestProgress == 0, "a spell from the original deck adds no progress");
        for (int i = 1; i <= 8; i++)
        {
            PlayCard(game, owner, PlayToHand(owner, "GAME_005"));
            if (i < 8)
                Check(quest.QuestProgress == i && owner.HandZone.All(c => c.Card.Id != "UNG_028t"),
                    "each generated spell advances once, even with the same definition as an original card");
        }
        var warp = owner.HandZone.Single(c => c.Card.Id == "UNG_028t");
        Check(quest.Zone != owner.SecretZone, "the eighth generated spell completes the Quest once");
        PlayCard(game, owner, warp);
        Check(game.Process(EndTurnTask.Any(owner)) && game.CurrentPlayer == owner, "Time Warp inserts a real extra turn");
        PlayCard(game, owner, PlayToHand(owner, "UNG_028t"));
        Check(game.Process(EndTurnTask.Any(owner)) && game.CurrentPlayer == owner.Opponent,
            "the shared reward's once-per-game rule blocks another extra turn from an independent copy");
        Console.WriteLine("PASS M7 mechanic UNG_028 UNG_028t: original deck provenance, eight generated casts, one reward and once-per-game extra turn");
    }
}
