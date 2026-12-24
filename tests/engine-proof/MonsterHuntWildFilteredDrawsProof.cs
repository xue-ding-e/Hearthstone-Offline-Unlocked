using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class MonsterHuntHeroesProof
{
    [GroupProof("monster-hunt-wild-filtered-draws")]
    internal static void VerifyWildFilteredDraws()
    {
        var failures = new List<string>();
        foreach (Action proof in new Action[] { TypedDraws, CountessAshmore, TheCurator, ElvenMinstrel, Wrathion,
            RavenFamiliar, RollTheBones, BookOfSpecters, DollmasterDorian, MurlocHolmes })
        {
            try { proof(); }
            catch (Exception error) { failures.Add(proof.Method.Name + ": " + error.Message); }
        }
        Check(failures.Count == 0, string.Join("\n", failures));
    }

    private static void TypedDraws()
    {
        foreach (var (source, target, filler) in new[] { ("LOOT_033", "CS2_106", "EX1_287"), ("UNG_020", "EX1_287", "CS2_106") })
        foreach (bool hasMatch in new[] { false, true })
        {
            var game = HeroFight("GILA_500h3", p1Hand: new[] { source }, p1Deck: Enumerable.Repeat(filler, 12).ToArray());
            var owner = game.Player1;
            var qualified = hasMatch ? StageDraws(owner, target).Single() : null;
            var original = owner.DeckZone.Where(c => c != qualified).ToArray();
            int hand = owner.HandZone.Count;
            PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == source));
            Check(owner.HandZone.Count == hand - 1 + (hasMatch ? 1 : 0) && owner.DeckZone.SequenceEqual(original) &&
                (!hasMatch || qualified.Zone == owner.HandZone), source + " draws the exact matching actor and skips all nonmatches");
        }
        Console.WriteLine("PASS M7 mechanic LOOT_033 UNG_020: one matching weapon or Secret, no draw when the filter is empty");
    }

    private static void CountessAshmore()
    {
        foreach (var wanted in new[] { new[] { "GIL_558", "EX1_029" }, new[] { "GIL_155", "GIL_143", "EX1_029" },
            new[] { "GIL_143", "GIL_143", "EX1_029" } })
        foreach (int seed in new[] { 1, 7, 11 })
        {
            var game = HeroFight("GILA_400h", p1Hand: new[] { "GIL_578" }, p1Deck: Enumerable.Repeat("CS2_106", 12).ToArray(), seed: seed);
            var owner = game.Player1;
            var expected = StageDraws(owner, wanted);
            int hand = owner.HandZone.Count;
            PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "GIL_578"));
            Check(owner.HandZone.Count == hand - 1 + expected.Length && expected.All(c => c.Zone == owner.HandZone),
                $"Ashmore seed {seed} should draw {string.Join(", ", wanted)}; zones: {string.Join(", ", expected.Select(c => c.Zone?.Type))}");
        }
        Console.WriteLine("PASS M7 mechanic GIL_578: missing leading category and maximum distinct draws with overlapping keywords");
    }

    private static void TheCurator()
    {
        foreach (var wanted in new[] { new[] { "EX1_284", "CS2_168" }, new[] { "CS2_171", "EX1_284", "CS2_168" } })
        {
            var game = HeroFight("GILA_400h", p1Hand: new[] { "KAR_061" }, p1Deck: Enumerable.Repeat("CS2_106", 12).ToArray());
            var owner = game.Player1;
            var expected = StageDraws(owner, wanted);
            var curator = (Minion)owner.HandZone.Single(c => c.Card.Id == "KAR_061");
            int hand = owner.HandZone.Count;
            PlayCard(game, owner, curator);
            Check(curator.HasTaunt && owner.HandZone.Count == hand - 1 + expected.Length && expected.All(c => c.Zone == owner.HandZone),
                "the authored Curator draws the available type matches in the absence of a Beast");
        }
        Console.WriteLine("PASS M7 mechanic KAR_061: authored Taunt, three type filters and missing Beast still draws later matches");
    }

    private static void ElvenMinstrel()
    {
        foreach (bool combo in new[] { false, true })
        {
            var game = HeroFight("GILA_500h3", p1Hand: new[] { "LOOT_211", "CFM_630" }, p1Deck: Enumerable.Repeat("CS2_106", 12).ToArray());
            var owner = game.Player1;
            var minions = StageDraws(owner, "CS2_182", "EX1_029");
            if (combo) PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "CFM_630"));
            int hand = owner.HandZone.Count;
            PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "LOOT_211"));
            Check(owner.HandZone.Count == hand - 1 + (combo ? 2 : 0) &&
                minions.All(c => combo ? c.Zone == owner.HandZone : c.Zone == owner.DeckZone), "Elven Minstrel filters minions only when Combo is active");
        }
        Console.WriteLine("PASS M7 mechanic LOOT_211: Combo versus first play, two distinct minion draws, no weapons drawn");
    }

    private static void Wrathion()
    {
        var game = HeroFight("GILA_500h3", p1Hand: new[] { "CFM_806" });
        var owner = game.Player1;
        var sequence = StageDraws(owner, "EX1_284", "EX1_284", "CS2_106", "CS2_182");
        var source = (Minion)owner.HandZone.Single(c => c.Card.Id == "CFM_806");
        PlayCard(game, owner, source);
        Check(source.HasTaunt && owner.HandZone.TakeLast(3).SequenceEqual(sequence.Take(3)) && owner.DeckZone.TopCard == sequence.Last(),
            "Wrathion draws the two Dragons and stops after the first non-Dragon");
        Console.WriteLine("PASS M7 mechanic CFM_806: draw order, inclusive stopping card and Taunt");
    }

    private static void RavenFamiliar()
    {
        foreach (var (ownSpell, opposingSpell, wins) in new[] {
            ("CS2_029", "CS2_075", true), ("CS2_029", "CS2_029", false), ("CS2_029", "CS2_032", false),
            ("CS2_029", "", true), ("", "CS2_075", false)
        })
        {
            var game = HeroFight("GILA_500h3", p1Hand: new[] { "LOOT_170" },
                p1Deck: Enumerable.Repeat("CS2_182", 12).ToArray(), p2Deck: Enumerable.Repeat("CS2_106", 12).ToArray());
            var owner = game.Player1;
            var own = ownSpell.Length == 0 ? null : StageDraws(owner, ownSpell).Single();
            var other = opposingSpell.Length == 0 ? null : StageDraws(game.Player2, opposingSpell).Single();
            var raven = owner.HandZone.Single(c => c.Card.Id == "LOOT_170");
            PlayCard(game, owner, raven);
            var reveal = game.PowerHistory.Full.OfType<PowerHistoryMetaData>().LastOrDefault(row => row.Type == MetaDataType.JOUST);
            var revealed = new[] { own, other }.Where(card => card != null).Select(card => card.Id).ToArray();
            Check(reveal != null && reveal.Info.SequenceEqual(revealed),
                $"the Familiar should reveal {string.Join(", ", revealed)}, got {(reveal == null ? "no Joust" : string.Join(", ", reveal.Info))}; power: {raven.Power?.PowerTask?.GetType().Name}");
            Check((own == null || (wins ? own.Zone == owner.HandZone : own.Zone == owner.DeckZone)) &&
                (other == null || other.Zone == owner.Opponent.DeckZone),
                $"the Familiar outcome against '{opposingSpell}' should be win={wins}; own {own?.Cost} {own?.Zone?.Type}, other {other?.Cost} {other?.Zone?.Type}");
        }
        Console.WriteLine("PASS M7 mechanic LOOT_170: spell-only reveal, strict cost comparison, no-opponent-spell win");

    }

    private static void RollTheBones()
    {
        var game = HeroFight("GILA_500h3", p1Hand: new[] { "ICC_201" });
        var owner = game.Player1;
        var sequence = StageDraws(owner, "EX1_029", "EX1_096", "CS2_106", "EX1_029");
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "ICC_201"));
        Check(owner.HandZone.TakeLast(3).SequenceEqual(sequence.Take(3)) && owner.DeckZone.TopCard == sequence.Last(),
            "Roll the Bones continues through each Deathrattle and stops on a non-Deathrattle");
        Console.WriteLine("PASS M7 mechanic ICC_201: draw through two Deathrattles and include the first stopping card");
    }

    private static void BookOfSpecters()
    {
        var game = HeroFight("GILA_900h", p1Hand: new[] { "GIL_548" });
        var owner = game.Player1;
        var sequence = StageDraws(owner, "CS2_182", "CS2_029", "CS2_106", "EX1_029");
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "GIL_548"));
        Check(sequence[0].Zone == owner.HandZone && sequence[1].Zone == owner.GraveyardZone && sequence[2].Zone == owner.HandZone &&
            owner.DeckZone.TopCard == sequence[3], "Book of Specters draws exactly three and discards only the drawn spell");
        Console.WriteLine("PASS M7 mechanic GIL_548: drawn minion and weapon stay, drawn spell discards, next card remains");
    }

    private static void DollmasterDorian()
    {
        var game = HeroFight("GILA_500h3", p1Hand: new[] { "CS2_023", "GIL_620", "UNG_116" });
        var owner = game.Player1;
        var quest = owner.HandZone.Single(c => c.Card.Id == "UNG_116");
        PlayCard(game, owner, quest);
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "GIL_620"));
        var sequence = StageDraws(owner, "CS2_029", "CS2_200");
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "CS2_023"));
        var doll = owner.BoardZone.Single(m => m.Card.Id == "CS2_200");
        Check(doll.Id != sequence[1].Id && doll.AttackDamage == 1 && doll.Health == 1 && sequence.All(c => c.Zone == owner.HandZone) &&
            doll.AppliedEnchantments?.Any(e => e.Card.Id == "GIL_620e") == true, $"the distinct copy of a friendly minion draw should be an enchanted 1/1, got {doll.AttackDamage}/{doll.Health}");
        Check(quest[GameTag.QUEST_PROGRESS] == 0, "Jungle Giants sees Dorian's 1/1 as it enters play");
        var opponentDraw = StageDraws(game.Player2, "EX1_029").Single();
        Check(game.Process(EndTurnTask.Any(owner)) && opponentDraw.Zone == game.Player2.HandZone && owner.BoardZone.Count == 2,
            "the opposing minion draw does not produce a doll");
        Check(game.Process(EndTurnTask.Any(game.Player2)), "return to the friendly turn");
        while (!owner.BoardZone.IsFull) PutOnBoard(owner, "CS2_171");
        var fullBoardDraw = StageDraws(owner, "EX1_284").Single();
        PlayCard(game, owner, PlayToHand(owner, "CS2_023"));
        Check(fullBoardDraw.Zone == owner.HandZone && owner.BoardZone.IsFull && owner.BoardZone.All(c => c.Card.Id != "EX1_284"),
            "a full board still allows the original minion to be drawn normally");
        Console.WriteLine("PASS M7 mechanic GIL_620 GIL_620e: own minion draws enter play as 1/1s before summon listeners; spell, enemy-draw and full-board controls");
    }

    private static void MurlocHolmes()
    {
        var game = HeroFight("GILA_500h3", p1Hand: new[] { "CS2_023", "GILA_827", "EX1_050" });
        var owner = game.Player1;
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "GILA_827"));
        int hand = owner.HandZone.Count;
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "CS2_023"));
        Check(owner.HandZone.Count == hand + 1, "Holmes ignores friendly draws");
        var oracleDraws = StageDraws(game.Player2, "CS2_029", "EX1_284");
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "EX1_050"));
        foreach (var draw in oracleDraws) CheckCopy(draw);
        PlayCard(game, owner, owner.HandZone.First(c => c.Card.Id == "CS2_182"));
        var source = StageDraws(game.Player2, "CS2_106").Single();
        Check(game.Process(EndTurnTask.Any(owner)), "the opponent draws its staged weapon");
        CheckCopy(source);
        var overCap = StageDraws(game.Player2, "CS2_200").Single();
        PlayCard(game, game.Player2, PlayToHand(game.Player2, "CS2_023"));
        Check(overCap.Zone == game.Player2.HandZone && owner.HandZone.IsFull && owner.HandZone.All(c => c.Card.Id != "CS2_200"),
            "a full hand prevents Holmes from receiving a copy and the original draw succeeds");
        Console.WriteLine("PASS M7 mechanic GILA_827: enemy draws copy on either turn, friendly draw and full-hand controls");

        void CheckCopy(IPlayable original)
        {
            var copy = owner.HandZone.SingleOrDefault(c => c.Card.Id == original.Card.Id);
            Check(copy != null && copy.Id != original.Id && copy.Controller == owner && original.Zone == owner.Opponent.HandZone,
                $"Holmes should copy enemy card {original.Card.Id} on turn {game.Turn}; original zone is {original.Zone?.Type}; board {string.Join(", ", owner.BoardZone.Select(c => c.Card.Id))}; hand {string.Join(", ", owner.HandZone.Select(c => c.Card.Id))}");
        }
    }

    private static IPlayable[] StageDraws(Controller owner, params string[] ids)
    {
        var cards = ids.Select(id => Entity.FromCard(owner, Cards.FromId(id))).ToArray();
        foreach (var card in cards.Reverse()) owner.DeckZone.PutOnTop(card);
        return cards;
    }
}
