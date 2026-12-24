using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;

internal static class B15GameSetupProof
{
    [GroupProof("b15-game-setup")]
    internal static void Run()
    {
        var g = new Game(new GameConfig { StartPlayer = 1, RandomSeed = 17, FillDecks = false,
            Shuffle = false, SkipMulligan = true, History = true, Logging = false });
        g.StartGame();
        var p = g.Player1;
        for (int i = 0; i < 99; i++) Entity.FromCard(p, Cards.FromId("CS2_182"), zone: p.DeckZone);
        Core2026Proof.Check(p.DeckZone.Count == 99 && p.DeckZone.IsFull, "retail deck grows to 99");
        foreach (var next in new[] {g.CloneExact(history:true), Game.LoadSnapshot(g.SaveSnapshot())})
            Core2026Proof.Check(next.Player1.DeckZone.Count == 99 && next.Player1.DeckZone.IsFull, "99-cap clone/snapshot");
        MalchezaarOpening(); ParityOpening(); Setup(); B15GameSetupExtraProof.Run();
        Console.WriteLine("PASS B15 setup capacity and pre-mulligan");
    }
    private static void MalchezaarOpening()
    {
        string[] expectedDeck = null;
        RngState expectedRandom = default;
        foreach (bool history in new[] {false, true})
        {
            var g = new Game(new GameConfig { StartPlayer = 1, RandomSeed = 17, Shuffle = false,
                SkipMulligan = false, History = history, Logging = false, Player1HeroClass = CardClass.MAGE,
                Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 29).Prepend(Cards.FromId("KAR_096")).ToList(),
                Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList() });
            g.StartGame();
            var owner = g.Player1;
            var source = owner.HandZone.Single(card => card.Card.Id == "KAR_096");
            Core2026Proof.Check(source[StartOfGameRules.Pending] == 1 && owner.DeckZone.Count == 27,
                "dealt Malchezaar waits until after mulligan");
            Kept(g);
            var classPool = Cards.RandomPool(g, PoolDestination.Summon, source, owner).ClassAndNeutral(owner.HeroClass);
            var generated = owner.DeckZone.Concat(owner.HandZone)
                .Where(card => card[GameTag.DISPLAYED_CREATOR] == source.Id).ToArray();
            Core2026Proof.Check(owner.DeckZone.Count + owner.HandZone.Count == 35 && generated.Length == 5
                && generated.All(card => card.Card.Type == CardType.MINION && card.Card.Rarity == Rarity.LEGENDARY
                    && classPool.Contains(card.Card))
                && generated.Select(card => card.Card.Id).Distinct().Count() == 5,
                $"Malchezaar adds five distinct class or neutral Legendary minions (deck {owner.DeckZone.Count}, hand {owner.HandZone.Count}, "
                + $"generated {string.Join(", ", generated.Select(card => card.Card.Id))})");
            StartOfGameRules.Resolve(g);
            Core2026Proof.Check(owner.DeckZone.Count + owner.HandZone.Count == 35, "Malchezaar resolves once");
            var deck = owner.DeckZone.Select(card => card.Card.Id).ToArray();
            var random = g.Random.CaptureState();
            if (history)
                Core2026Proof.Check(deck.SequenceEqual(expectedDeck) && random.Equals(expectedRandom),
                    "Malchezaar deck order, selection and RNG agree with and without history");
            expectedDeck = deck;
            expectedRandom = random;
        }
    }

    private static void ParityOpening()
    {
        foreach (bool eligible in new[] { true, false })
        {
            var evenDeck = new[] { "GIL_692", eligible ? "CS2_182" : "CS2_189" }.Concat(Enumerable.Repeat("CS2_182", 28));
            var oddDeck = new[] { "GIL_826", eligible ? "CS2_189" : "CS2_182" }.Concat(Enumerable.Repeat("CS2_189", 28));
            var g = Opening(evenDeck.ToArray(), oddDeck.ToArray());
            var genn = g.Player1.HandZone.Single(card => card.Card.Id == "GIL_692");
            var baku = g.Player2.HandZone.Single(card => card.Card.Id == "GIL_826");
            Core2026Proof.Check((genn[StartOfGameRules.Pending] == 1) == eligible && (baku[StartOfGameRules.Pending] == 1) == eligible,
                "parity uses starting deck even if the source and wrong-parity card are dealt");
            Core2026Proof.Check(g.Player1.Hero.HeroPower.Cost == 2 && g.Player2.Hero.HeroPower.Card.Id == "CS2_034",
                "parity hero powers wait until after mulligan");
            Kept(g);
            Core2026Proof.Check(g.Player1.Hero.HeroPower.Cost == (eligible ? 1 : 2)
                && g.Player2.Hero.HeroPower.Card.Id == (eligible ? "AT_132_MAGE" : "CS2_034"),
                "only eligible starting decks change their hero powers");
        }
    }
    internal static Game Opening(string[] first, string[] second = null, int seed = 7)
    {
        var g = new Game(new GameConfig { StartPlayer=1, RandomSeed=seed, Shuffle=false, SkipMulligan=false,
            History=true, Logging=false, Player1HeroClass=CardClass.DRUID,
            Player1Deck=first.Select(Cards.FromId).ToList(),
            Player2Deck=(second??Enumerable.Repeat("CS2_182",12).ToArray()).Select(Cards.FromId).ToList() });
        g.StartGame(); return g;
    }
    /// <summary>Both players keep, then the host's post-mulligan join resolves Start of Game.</summary>
    internal static Game Kept(Game g)
    {
        foreach (var p in new[]{g.Player1,g.Player2})
            Core2026Proof.Check(g.Process(SabberStoneCore.Tasks.PlayerTasks.ChooseTask.Mulligan(p,p.Choice.Choices.ToList())),"keep opening");
        g.MainBegin(); return g;
    }
    internal static Game Kept(string[] first, string[] second = null, int seed = 7) => Kept(Opening(first, second, seed));
    /// <summary>Both players keep; Start of Game resolves without entering turn one (no turn draw).</summary>
    internal static Game Resolved(string[] first, int seed = 7)
    {
        var g = Opening(first, null, seed);
        foreach (var p in new[]{g.Player1,g.Player2})
            Core2026Proof.Check(g.Process(SabberStoneCore.Tasks.PlayerTasks.ChooseTask.Mulligan(p,p.Choice.Choices.ToList())),"keep opening");
        SabberStoneCore.Actions.StartOfGameRules.Resolve(g); return g;
    }
    private static void Setup()
    {
        var g=Opening(new[]{"EDR_845","CS2_029","EDR_000","JAIL_384","CS2_182","CS2_182","CS2_182"});
        // Retail lands Start of Game gameplay after both mulligans (start-of-game/sog-timing-generic.yaml).
        Core2026Proof.Check(g.Player1[GameTag.MAXRESOURCES]!=15 && g.Player2[GameTag.MAXRESOURCES]!=15,"Ysera leaves mana caps alone during mulligan");
        Core2026Proof.Check(g.Player1.DeckZone.Count(e=>e.Card.Id=="EDR_000")==0,"Hogger copies are not mulligan replacements");
        Core2026Proof.Check(g.Player1.Choice!=null && g.Player2.Choice!=null,"both mulligans remain answerable");
        Kept(g);
        Core2026Proof.Check(g.Player1[GameTag.IMBUE]==0,"Hamuul sees non-Nature original spell even if drawn");
        Core2026Proof.Check(g.Player1[GameTag.MAXRESOURCES]==15 && g.Player2[GameTag.MAXRESOURCES]==15,"Ysera raises both mana caps after mulligan");
        Core2026Proof.Check(g.Player1.DeckZone.Concat(g.Player1.HandZone).Count(e=>e.Card.Id=="EDR_000")==2,"Hogger duplicates kept Legendary without moving original");
    }
}
