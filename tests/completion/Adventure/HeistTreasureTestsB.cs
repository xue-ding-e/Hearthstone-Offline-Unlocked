using System.Linq;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Model.RandomPools;
using static HK;

/// <summary>The Dalaran Heist: the cards that need SoloStone's own rules (in-hand shifting, Fatigue immunity, extra turns, the
/// Robes' cost and play limit, Discover picks).</summary>
internal static class HeistTreasureTestsB
{
    [CardTest("DALA_Hunter_HP2", "DALA_Hunter_HP2t", "DALA_Hunter_HP2e")]
    private static void PetTrainingAddsAShiftingChameleon()
    {
        Game game = H.NewGame(p1: CardClass.HUNTER);
        Use(game, "DALA_Hunter_HP2");
        IPlayable chameleon = game.Player1.HandZone.Single();
        H.Eq("DALA_Hunter_HP2t", chameleon.Card.Id, "a Shifting Chameleon");
        Round(game);
        IPlayable now = game.Player1.HandZone.First();
        H.Check(now.Card.Id != "DALA_Hunter_HP2t" && now.Card.Type == CardType.MINION && now.Card.Cost == 1, "a random 1-Cost minion: " + now.Card.Id);
        H.Check(Has(now, "DALA_Hunter_HP2e"), "still shifting");
        string first = now.Card.Id;
        bool changedAgain = false;
        for (int i = 0; i < 4 && !changedAgain; i++)
        {
            Round(game);
            IPlayable shape = game.Player1.HandZone.First();
            H.Check(shape.Card.Cost == 1 && shape.Card.Type == CardType.MINION, "each turn a 1-Cost minion");
            if (shape.Card.Id != first) changedAgain = true;
        }
        H.Check(changedAgain, "it keeps shifting each turn");
        var played = (Minion)game.Player1.HandZone.First();
        H.Play(game, played);
        H.Check(!Has(played, "DALA_Hunter_HP2e"), "played: the shifting ends");
    }

    [CardTest("LOOTA_832", "LOOTA_832e", "LOOTA_832e2")]
    private static void CloakOfInvisibilityGivesPermanentStealth()
    {
        Game game = H.NewGame();
        // Upstream 0.5.0: each friendly minion is stealthed as it arrives (the board is empty at the start of a game).
        Passive(game, game.Player1, "LOOTA_832");
        var yeti = (Minion)H.Play(game, Yeti);
        H.Check(yeti.HasStealth, "a new minion");
        yeti.IsExhausted = false;
        H.Attack(game, yeti, game.Player2.Hero);
        H.Check(yeti.HasStealth, "attacking doesn't break it");
        Minion enemy = H.Summon(game.Player2, Yeti);
        H.Check(!enemy.HasStealth, "not the opponent's");
    }

    [CardTest("LOOTA_833")]
    private static void MysteriousTomePlaysThreeSecrets()
    {
        Game game = H.NewGame();
        Passive(game, game.Player1, "LOOTA_833");
        H.Eq(3, game.Player1.SecretZone.Count, "three Secrets");
        H.Eq(3, game.Player1.SecretZone.Select(s => s.Card.Id).Distinct().Count(), "different ones");
    }

    [CardTest("DALA_747", "DALA_747e")]
    private static void ElixirOfVimDrawsTwoMoreAndIgnoresFatigue()
    {
        Game game = H.NewGame();
        Passive(game, game.Player1, "DALA_747");
        Round(game);
        H.Eq(3, game.Player1.HandZone.Count, "the turn's card and two more");
        SetDeck(game.Player1);
        Round(game);
        H.Eq(30, game.Player1.Hero.Health, "an empty deck: no Fatigue");
        H.Eq(0, game.Player1.Hero.Fatigue, "nothing counted");
    }

    [CardTest("DALA_700")]
    private static void ContinuumColliderGivesBothPlayersAnExtraTurn()
    {
        Game game = H.NewGame();
        H.Play(game, "DALA_700");
        H.EndTurn(game);
        H.Eq(game.Player1, game.CurrentPlayer, "my extra turn");
        H.EndTurn(game);
        H.Eq(game.Player2, game.CurrentPlayer, "the opponent's turn");
        H.EndTurn(game);
        H.Eq(game.Player2, game.CurrentPlayer, "and its extra turn");
        H.EndTurn(game);
        H.Eq(game.Player1, game.CurrentPlayer, "then turns alternate");
    }

    [CardTest("DALA_701", "DALA_701e")]
    private static void TheBoxShiftsIntoTreasures()
    {
        Game game = H.NewGame();
        IPlayable box = H.Give(game.Player1, "DALA_701");
        H.Check(!H.CanPlay(game, box), "it can't be played");
        Round(game);
        IPlayable now = game.Player1.HandZone.First();
        H.Check(now.Card.Id.StartsWith("DALA_7") && now.Card.Id != "DALA_701", "a random treasure: " + now.Card.Id);
        H.Check(Has(now, "DALA_701e"), "still shifting");
    }

    [CardTest("DALA_704")]
    private static void SuperSimianSphereSummonsAnImmuneElusiveMukla()
    {
        Game game = H.NewGame();
        H.Play(game, "DALA_704");
        Minion mukla = game.Player1.BoardZone.Single();
        H.Eq("EX1_014", mukla.Card.Id, "King Mukla");
        H.Check(mukla.IsImmune, "Immune");
        H.Check(mukla.CantBeTargetedBySpells && mukla.CantBeTargetedByHeroPowers, "Elusive");
        H.Eq(0, game.Player2.HandZone.Count, "summoned: no Battlecry (no Bananas for the opponent)");
    }

    [CardTest("DALA_735", "DALA_735e")]
    private static void RobesOfGaudinessHalveCostsButAllowOnlyTwoCards()
    {
        Game game = H.NewGame();
        Passive(game, game.Player1, "DALA_735");
        IPlayable ball = H.Give(game.Player1, Fireball), yeti = H.Give(game.Player1, Yeti), raptor = H.Give(game.Player1, Raptor),
            five = H.Give(game.Player1, "CS2_032");
        H.Eq(2, ball.Cost, "4 → 2");
        H.Eq(3, five.Cost, "7 → 3 (rounded down)");
        H.Play(game, ball, game.Player2.Hero);
        H.Eq(8, game.Player1.RemainingMana, "it was paid at half");
        H.Play(game, yeti);
        H.Check(!H.CanPlay(game, raptor), "a third card can't be played");
        Round(game);
        H.Check(H.CanPlay(game, raptor), "a new turn: two more");
    }

    [CardTest("DALA_740", "DALA_740e")]
    private static void WondrousWisdomballSometimesHelps()
    {
        int helped = 0;
        for (int seed = 1; seed <= 30; seed++)
        {
            Game game = H.NewGame(seed: seed);
            Passive(game, game.Player1, "DALA_740");
            H.Check(Has(game.Player1, "DALA_740e"), "its enchantment on the player");
            for (int i = 0; i < 3; i++)
            {
                game.Player1.UsedMana = 0;
                H.Play(game, Moonfire, game.Player2.Hero);
                H.Play(game, Wisp);
            }
            int damage = 30 - game.Player2.Hero.Health + (30 - game.Player1.Hero.Health);
            if (damage > 3 || game.Player1.BoardZone.Any(m => m.Card.Rarity == Rarity.LEGENDARY)) helped++;
        }
        H.Check(helped > 0 && helped < 30, "occasionally: " + helped + " of 30");
    }

    [CardTest("DALA_740e")]
    private static void WisdomballTauntAdviceExcludesColossalBodies()
    {
        var game = H.NewGame(poolFormat: GenerationFormat.Wild);
        H.EndTurn(game);
        var enemy = H.Summon(game.Player2, Wisp);
        Passive(game, game.Player1, "DALA_740");
        var handPool = MatchRandomPool.For(game, PoolDestination.Hand).All;
        const GameTag colossal = (GameTag)2247;
        var body = handPool.First(card => card[colossal] > 0 && card.ColossalAppendageIds != null);
        // The pinned pool admits Colossal bodies, but currently none have printed Taunt.
        var tauntProperty = typeof(Card).GetProperty(nameof(Card.Taunt));
        bool originalTaunt = body.Taunt;
        try
        {
            tauntProperty.SetValue(body, true);
            var handTaunts = handPool.Where(card => card.Type == CardType.MINION && card.Taunt).ToList();
            int bodyIndex = handTaunts.IndexOf(body);
            H.Check(bodyIndex >= 0, "the hand generation pool can select the fixture Colossal Taunt");
            int seed = Enumerable.Range(1, 10000).First(seed =>
            {
                var random = new Util.DeepCloneableRandom(seed);
                return random.Next(100) < 15 && random.Next(handTaunts.Count) == bodyIndex;
            });
            game.SetRandomSeed(seed);
            H.Attack(game, enemy, game.Player1.Hero);
            H.Eq(3, game.Player1.BoardZone.Count, "Taunt advice summons three minions");
            H.Check(game.Player1.BoardZone.All(minion => minion.HasTaunt && minion.Card[colossal] == 0),
                "all three are non-Colossal Taunts");
        }
        finally
        {
            tauntProperty.SetValue(body, originalTaunt);
        }
    }

    [CardTest("DALA_711")]
    private static void DreamgroveRingSummonsFiveCopiesOfADiscoveredLegendary()
    {
        Game game = H.NewGame();
        H.Play(game, "DALA_711");
        H.Check(game.Player1.Choice != null, "a Discover");
        H.Check(game.Player1.Choice.Choices.All(id => game.IdEntityDic[id].Card.Rarity == Rarity.LEGENDARY), "Legendary minions");
        H.Choose(game);
        H.Eq(5, game.Player1.BoardZone.Count, "five copies");
        H.Eq(1, game.Player1.BoardZone.Select(m => m.Card.Id).Distinct().Count(), "of the one picked");
    }

    [CardTest("DALA_717")]
    private static void CaseStudyDiscoversAQuestReward()
    {
        string[] rewards = { "UNG_940t8", "UNG_116t", "UNG_067t1", "UNG_954t1", "UNG_942t", "UNG_829t1", "UNG_920t1", "UNG_934t1", "UNG_028t" };
        Game game = H.NewGame();
        H.Play(game, "DALA_717");
        H.Choose(game);
        H.Check(rewards.Contains(game.Player1.HandZone.Single().Card.Id), "a Quest Reward in hand");
    }
}
