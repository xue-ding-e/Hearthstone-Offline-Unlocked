using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Model.RandomPools;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class MonsterHuntHeroesProof
{
    [GroupProof("monster-hunt-treasure-rewards")]
    internal static void VerifyTreasureRewards()
    {
        var failures = new List<string>();
        foreach (Action proof in new Action[] { CoinPouch, SurlyMob, MilitiaHorn, GilneanTracker, Amalgamate, EnchantingTune,
            VampiricFangs, GraveMistake, ShallowGraves, Exterminate, BloodMoon, HallowedWater, HuntersInsight, ImpetuousCompanion })
        {
            try { proof(); }
            catch (Exception error) { failures.Add(proof.Method.Name + ": " + error.Message); }
        }
        Check(failures.Count == 0, string.Join("\n", failures));
    }

    private static void CoinPouch()
    {
        var game = HeroFight("GILA_500h3", p1Hand: new[] { "GILA_816a" },
            startingBoard: Enumerable.Repeat("GILA_601", 4).ToArray(), wildPool: true, seed: 1);
        var owner = game.Player1;
        var pouch = owner.HandZone.Single(c => c.Card.Id == "GILA_816a");
        int deck = owner.DeckZone.Count;
        PlayCard(game, owner, pouch);
        Check(owner.BoardZone.Interactable.Single().Card.Cost == 3 && owner.DeckZone.Count == deck + 1,
            "Coin Pouch summons a 3-Cost minion and shuffles Sack of Coins");
        var eligible = MatchRandomPool.For(game, PoolDestination.Summon, pouch).All;
        Check(eligible.Contains(owner.BoardZone.Interactable.Single().Card),
            "Coin Pouch selects from this match's pinned summon pool");
        var sack = owner.DeckZone.Single(c => c.Card.Id == "GILA_816b");
        Generic.Draw(owner, sack);
        PlayCard(game, owner, sack);
        Check(owner.BoardZone.Interactable.Select(m => m.Card.Cost).SequenceEqual(new[] { 3, 6 }) && owner.DeckZone.Count == deck + 1,
            "Sack of Coins summons a 6-Cost minion and shuffles its next stage");
        var hefty = owner.DeckZone.Single(c => c.Card.Id == "GILA_816c");
        Generic.Draw(owner, hefty);
        PlayCard(game, owner, hefty);
        Check(owner.BoardZone.IsFull && owner.BoardZone.Interactable.Select(m => m.Card.Cost).SequenceEqual(new[] { 3, 6, 3 }) &&
            owner.DeckZone.Count == deck, "Hefty Sack uses the only remaining slot for its first summon and does not upgrade");

        Check(owner.BoardZone.Interactable.All(m => eligible.Contains(m.Card)),
            "both Coin Pouch upgrades use the pinned summon pool");
        game = HeroFight("GILA_500h3", p1Hand: new[] { "GILA_816c" });
        owner = game.Player1;
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "GILA_816c"));
        Check(owner.BoardZone.Select(m => m.Card.Cost).SequenceEqual(new[] { 3, 6, 9 }), "Hefty Sack summons all three costs in order if they fit");
        Console.WriteLine("PASS M7 mechanic GILA_816a GILA_816b GILA_816c: ordered summons, shuffling each upgrade and scarce board space");
    }

    private static void SurlyMob()
    {
        var game = HeroFight("GILA_500h3", p1Hand: new[] { "GILA_821a" }, p2Board: new[] { "GILA_601" });
        var owner = game.Player1;
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "GILA_821a"));
        var angry = owner.DeckZone.Single(c => c.Card.Id == "GILA_821b");
        Check(owner.Opponent.BoardZone.Single().Card.Id == "GILA_601", "Surly Mob upgrades even with no interactable enemies");
        foreach (string id in new[] { "CS2_231", "CS2_182" }) PutOnBoard(owner.Opponent, id);
        Generic.Draw(owner, angry);
        PlayCard(game, owner, angry);
        Check(owner.Opponent.BoardZone.Single().Card.Id == "GILA_601", "Angry Mob destroys two distinct interactable minions");
        var crazed = owner.DeckZone.Single(c => c.Card.Id == "GILA_821c");
        PutOnBoard(owner.Opponent, "EX1_029");
        Generic.Draw(owner, crazed);
        PlayCard(game, owner, crazed);
        Check(owner.Opponent.BoardZone.Single().Card.Id == "GILA_601" && owner.Hero.Damage == 0,
            "Crazed Mob silences Deathrattles and preserves the opposing Cannon");
        Console.WriteLine("PASS M7 mechanic GILA_821a GILA_821b GILA_821c: upgrades without a victim, distinct kills, and Silence before destruction");
    }

    private static void MilitiaHorn()
    {
        var game = HeroFight("GILA_600h", p1Hand: new[] { "GILA_852a" },
            startingBoard: new[] { "GILA_601", "CS2_182" }, p2Board: new[] { "CS2_182" });
        var owner = game.Player1;
        var yeti = owner.BoardZone.Last();
        var horn = owner.HandZone.Single(c => c.Card.Id == "GILA_852a");
        foreach (var (amount, attachment, next) in new[] { (1, "GILA_852ae", "GILA_852b"), (2, "GILA_852be", "GILA_852c"), (4, "GILA_852ce", (string)null) })
        {
            int attack = yeti.AttackDamage, health = yeti.Health;
            PlayCard(game, owner, horn);
            Check(yeti.AttackDamage == attack + amount && yeti.Health == health + amount && yeti.HasTaunt &&
                yeti.HasDivineShield == (amount == 4) && yeti.AppliedEnchantments.Any(e => e.Card.Id == attachment) &&
                owner.Opponent.BoardZone.Single().AttackDamage == 4 && owner.BoardZone.First().AttackDamage == 0,
                "the Horn applies the current stage to friendly interactable minions only");
            if (next != null)
            {
                horn = owner.DeckZone.Single(c => c.Card.Id == next);
                Generic.Draw(owner, horn);
            }
        }
        Console.WriteLine("PASS M7 mechanic GILA_852a GILA_852ae GILA_852b GILA_852be GILA_852c GILA_852ce: all levels, Cannon exclusion and final Divine Shield");
    }

    private static void GilneanTracker()
    {
        var game = HeroFight("GILA_500h3", p1Hand: new[] { "GILA_851a" }, p2Board: new[] { "CS2_182" });
        var owner = game.Player1;
        var baseForm = owner.HandZone.Single(c => c.Card.Id == "GILA_851a");
        PlayCard(game, owner, baseForm);
        Check(AttackTargets((Minion)baseForm).SequenceEqual(new[] { owner.Opponent.BoardZone.Single().Id }), "the first form has Rush");
        Check(game.Process(EndTurnTask.Any(owner)) && owner.BoardZone.Single().Card.Id == "GILA_851a",
            "the first Tracker ignores the opposing turn start");
        Check(game.Process(EndTurnTask.Any(owner.Opponent)), "the first owner's turn starts");
        var first = owner.BoardZone.Single();
        Check(first.Id == baseForm.Id && first.Card.Id == "GILA_851b" && first.AttackDamage == 5 && first.Health == 5 && first.IsRush,
            "the same actor becomes a fresh 5/5 Tracker");
        Check(game.Process(EndTurnTask.Any(owner)) && owner.BoardZone.Single().Card.Id == "GILA_851b" &&
            game.Process(EndTurnTask.Any(owner.Opponent)), "the middle Tracker also waits for its owner's turn");
        var last = owner.BoardZone.Single();
        Check(last.Id == baseForm.Id && last.Card.Id == "GILA_851c" && last.AttackDamage == 7 && last.Health == 7 && last.IsRush && last.HasWindfury,
            "the final Tracker is a 7/7 with Rush and Windfury");
        Console.WriteLine("PASS M7 mechanic GILA_851a GILA_851b GILA_851c: both transformations on the owner's turns and final combat keywords");
    }

    private static void Amalgamate()
    {
        var game = HeroFight("GILA_600h", p1Hand: new[] { "GILA_BOSS_27t" },
            startingBoard: new[] { "GILA_601", "CS2_182" }, p2Board: new[] { "EX1_029" });
        var owner = game.Player1;
        owner.BoardZone.Last().Damage = 2;
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "GILA_BOSS_27t"));
        var amalgamation = owner.BoardZone.Interactable.Single();
        Check(amalgamation.Card.Id == "GILA_BOSS_27t2" && amalgamation.AttackDamage == 6 && amalgamation.Health == 4 &&
            owner.BoardZone.First().Card.Id == "GILA_601" && owner.Opponent.BoardZone.IsEmpty && owner.Hero.Damage == 2,
            "Amalgamate sums current stats, resolves the opposing Deathrattle, and ignores the Cannon");
        Check(amalgamation.Card.IsRace(Race.BEAST) && amalgamation.Card.IsRace(Race.MURLOC) && amalgamation.Card.IsRace(Race.DRAGON),
            "the summoned Amalgamation participates in multiple tribes");
        Console.WriteLine("PASS M7 mechanic GILA_BOSS_27t GILA_BOSS_27t2: current stats, Deathrattle timing, Cannon exclusion and multiple tribes");
    }

    private static void EnchantingTune()
    {
        var game = HeroFight("GILA_600h", p1Hand: new[] { "GILA_BOSS_29t" },
            startingBoard: Enumerable.Repeat("CS2_231", 6).ToArray(), p2Board: new[] { "GILA_601", "CS2_182", "CS2_200" });
        var owner = game.Player1;
        var stolen = owner.Opponent.BoardZone.Single(m => m.Card.Id == "CS2_182");
        stolen.Damage = 2;
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "GILA_BOSS_29t"));
        Check(owner.BoardZone.IsFull && owner.BoardZone.Contains(stolen) && stolen.Controller == owner &&
            stolen.AttackDamage == 1 && stolen.Health == 1 && stolen.AppliedEnchantments.Any(e => e.Card.Id == "GILA_BOSS_29e") &&
            owner.Opponent.BoardZone.Select(m => m.Card.Id).SequenceEqual(new[] { "GILA_601", "CS2_200" }),
            "Enchanting Tune moves the existing minion into the only free slot, sets it to 1/1 and leaves the rest");
        Console.WriteLine("PASS M7 mechanic GILA_BOSS_29t GILA_BOSS_29e: actor control, stats override and board capacity");
    }

    private static void VampiricFangs()
    {
        var game = HeroFight("GILA_500h3", p1Hand: new[] { "GILA_BOSS_35t" }, p2Board: new[] { "GILA_601", "CS2_182" });
        var owner = game.Player1;
        owner.Hero.Damage = 8;
        var victim = owner.Opponent.BoardZone.Last();
        victim.Damage = 2;
        var fangs = owner.HandZone.Single(c => c.Card.Id == "GILA_BOSS_35t");
        GiveMana(owner);
        Check(PlayOptions(fangs).Single().Target.Id == victim.Id, "Vampiric Fangs does not target Cannons");
        PlayCard(game, owner, fangs, victim);
        Check(owner.Hero.Damage == 5 && victim.Zone == owner.Opponent.GraveyardZone, "Fangs heal for remaining Health and destroy the victim");
        Console.WriteLine("PASS M7 mechanic GILA_BOSS_35t: targeting and healing for the victim's current Health");
    }

    private static void GraveMistake()
    {
        var game = HeroFight("GILA_500h3", p1Hand: new[] { "GILA_BOSS_43t" },
            startingBoard: new[] { "EX1_029" }, p2Board: new[] { "EX1_096" });
        var owner = game.Player1;
        int deck = owner.Opponent.DeckZone.Count;
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "GILA_BOSS_43t"));
        Check(owner.Opponent.Hero.Damage == 4 && owner.Hero.Damage == 0 && owner.Opponent.DeckZone.Count == deck - 2 &&
            owner.BoardZone.Count == 1 && owner.Opponent.BoardZone.Count == 1, "both sides trigger twice under their controllers without dying");
        Console.WriteLine("PASS M7 mechanic GILA_BOSS_43t EX1_096: twice per side, controller attribution and no death");
    }

    private static void ShallowGraves()
    {
        var game = HeroFight("GILA_500h3", p1Hand: new[] { "GILA_BOSS_57t" },
            startingBoard: Enumerable.Repeat("GILA_601", 5).Append("EX1_015").ToArray(), p2Board: new[] { "CS2_182" });
        var owner = game.Player1;
        var original = owner.BoardZone.Last();
        original.AttackDamage = 6;
        original.Destroy();
        owner.Opponent.BoardZone.Single().Destroy();
        game.DeathProcessingAndAuraUpdate();
        int deck = owner.DeckZone.Count;
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "GILA_BOSS_57t"));
        var summoned = owner.BoardZone.Interactable.ToDictionary(m => m.Card.Id);
        Check(owner.BoardZone.IsFull && summoned.Keys.ToHashSet().SetEquals(new[] { "EX1_015", "CS2_182" }) &&
            summoned["EX1_015"].Id != original.Id && summoned["EX1_015"].AttackDamage == 1 && owner.DeckZone.Count == deck,
            "Shallow Graves summons fresh deaths from both sides into the available slots without Battlecries");
        Console.WriteLine("PASS M7 mechanic GILA_BOSS_57t: both sides' death history, fresh copies and Summon versus Battlecry");
    }

    private static void Exterminate()
    {
        var game = HeroFight("GILA_500h3", p1Hand: new[] { "GILA_501" }, p2Board: new[] { "CS2_182", "EX1_008" });
        var owner = game.Player1;
        var enemy = owner.Opponent;
        var shielded = enemy.BoardZone.Last();
        var execution = owner.HandZone.Single(c => c.Card.Id == "GILA_501");
        PlayCard(game, owner, execution, shielded);
        Check(!shielded.HasDivineShield && shielded.Damage == 0 && enemy.Hero.Damage == 0,
            "a shielded target absorbs Exterminate without overflow");
        var echo = owner.HandZone.Single(c => c.Card.Id == "GILA_501");
        var yeti = enemy.BoardZone.First();
        yeti.Damage = 1;
        PlayCard(game, owner, echo, yeti);
        Check(yeti.Zone == enemy.GraveyardZone && enemy.Hero.Damage == 6 && owner.HandZone.Any(c => c.Card.Id == "GILA_501") &&
            game.Process(EndTurnTask.Any(owner)) && owner.HandZone.All(c => c.Card.Id != "GILA_501"), "excess damage uses current Health and Echo expires");
        Console.WriteLine("PASS M7 mechanic GILA_501: shield absorption, current-Health overflow and Echo expiry");
    }

    private static void BloodMoon()
    {
        var game = HeroFight("GILA_600h", p1Hand: new[] { "GILA_412" },
            startingBoard: new[] { "GILA_601", "CS2_182" }, p2Board: new[] { "CS2_182" });
        var owner = game.Player1;
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "GILA_412"));
        var yeti = owner.BoardZone.Last();
        owner.Hero.Damage = 8;
        Check(yeti.AttackDamage == 5 && yeti.Health == 6 && yeti.HasLifeSteal && !owner.BoardZone.First().HasLifeSteal &&
            !owner.Opponent.BoardZone.Single().HasLifeSteal && game.Process(MinionAttackTask.Any(owner, yeti, owner.Opponent.Hero)) &&
            owner.Hero.Damage == 3, "Blood Moon buffs only friendly minions and heals for their damage");
        Console.WriteLine("PASS M7 mechanic GILA_412 GILA_412e: +1/+1, Lifesteal combat, no buff on enemies or Cannon");
    }

    private static void HallowedWater()
    {
        var game = HeroFight("GILA_500h3", p1Hand: new[] { "GILA_850b" });
        var owner = game.Player1;
        owner.Hero.Damage = 10;
        while (owner.HandZone.FreeSpace > 0) PlayToHand(owner, "CS2_106");
        int deck = owner.DeckZone.Count, graves = owner.GraveyardZone.Count;
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "GILA_850b"));
        Check(owner.Hero.Damage == 0 && owner.DeckZone.Count == deck - 5 && owner.HandZone.IsFull &&
            owner.GraveyardZone.Count == graves + 5, "Hallowed Water fully heals and draws five even when four cards burn");
        Console.WriteLine("PASS M7 mechanic GILA_850b: full heal and five attempted draws through an almost-full hand");
    }

    private static void HuntersInsight()
    {
        var game = HeroFight("GILA_500h3", p1Hand: new[] { "GILA_503", "CS2_106", "EX1_029" },
            p1Deck: Enumerable.Repeat("CS2_182", 12).ToArray());
        var owner = game.Player1;
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "GILA_503"));
        Check(owner.HandZone.Where(c => c.Card.Id == "CS2_182").All(c => c.Cost == 1) &&
            owner.HandZone.Single(c => c.Card.Id == "CS2_106").Cost == 0 && owner.HandZone.Single(c => c.Card.Id == "EX1_029").Cost == 0 &&
            Generic.Draw(owner).Cost == 4, "Hunter's Insight discounts only the current hand and clamps small costs");
        Console.WriteLine("PASS M7 mechanic GILA_503 GILA_503e: a three-mana discount with zero floor, no discount on a later draw");
    }

    private static void ImpetuousCompanion()
    {
        var game = HeroFight("GILA_900h", p1Hand: new[] { "GILA_906", "CS2_029" });
        var owner = game.Player1;
        var enemy = owner.Opponent;
        var swap = owner.HandZone.Single(c => c.Card.Id == "GILA_906");
        var ownCards = owner.HandZone.Where(c => c != swap).ToArray();
        var foreignCards = enemy.HandZone.ToArray();
        PlayCard(game, owner, swap);
        Check(owner.HandZone.SequenceEqual(foreignCards) && enemy.HandZone.SequenceEqual(ownCards) &&
            owner.HandZone.All(c => c.Controller == owner && c[GameTag.CONTROLLER] == owner.PlayerId) &&
            enemy.HandZone.All(c => c.Controller == enemy && c[GameTag.CONTROLLER] == enemy.PlayerId),
            "Impetuous Companion exchanges both whole hands in order and transfers each entity's controller");
        Console.WriteLine("PASS M7 mechanic GILA_906: full hand exchange, ordering and Controller tags");
    }
}
