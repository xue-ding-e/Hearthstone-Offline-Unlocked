using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.PlayerTasks;
using SabberStoneCore.Tasks.SimpleTasks;
using static Core2026Proof;

public static class MammothUngoroProof
{
    private static readonly string[] CollectibleIds =
    {
        "UNG_004", "UNG_010", "UNG_011", "UNG_020", "UNG_022", "UNG_025", "UNG_027", "UNG_034",
        "UNG_057", "UNG_058", "UNG_065", "UNG_067", "UNG_086", "UNG_088", "UNG_116", "UNG_817",
        "UNG_831", "UNG_833", "UNG_834", "UNG_836", "UNG_838", "UNG_845", "UNG_846", "UNG_851",
        "UNG_910", "UNG_914", "UNG_917", "UNG_929", "UNG_940", "UNG_950", "UNG_954", "UNG_957",
        "UNG_960"
    };

    private static readonly string[] TokenIds =
    {
        "UNG_027t2", "UNG_027t4", "UNG_057t1", "UNG_065t", "UNG_067t1", "UNG_116t",
        "UNG_809t1", "UNG_834t1", "UNG_851t1", "UNG_914t1", "UNG_917t1", "UNG_940t8",
        "UNG_954t1", "UNG_957t1"
    };

    private static void ClearZone<T>(Controller player, T[] items, SabberStoneCore.Model.Zones.Zone<T> zone) where T : IPlayable
    {
        foreach (var item in items)
            player.SetasideZone.Add(zone.Remove(item));
    }

    private static Game NewGame(CardClass p1Class = CardClass.MAGE, CardClass p2Class = CardClass.MAGE,
        bool history = true, int seed = 42, bool wildPool = true)
    {
        var deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList();
        var game = new Game(new GameConfig
        {
            RandomSeed = seed,
            StartPlayer = 1,
            Shuffle = false,
            SkipMulligan = true,
            History = history,
            FormatType = FormatType.FT_WILD,
            PoolFormat = GenerationFormat.Wild,
            Player1HeroClass = p1Class,
            Player2HeroClass = p2Class,
            Player1Deck = deck,
            Player2Deck = deck,
        });
        game.StartGame();
        game.Player1.BaseMana = 10;
        game.Player2.BaseMana = 10;
        ClearZone(game.Player1, game.Player1.HandZone.ToArray(), game.Player1.HandZone);
        ClearZone(game.Player2, game.Player2.HandZone.ToArray(), game.Player2.HandZone);
        return game;
    }

    private static void Expect(bool condition, string message) => Core2026Proof.Check(condition, message);

    private static void AnswerFirstChoice(Game game, Controller player)
    {
        Expect(player.Choice != null && player.Choice.Choices.Count > 0, "expected pending choice");
        var choice = player.Choice.Choices[0];
        var decision = game.GetPendingDecisions().Single(d => d.ControllerId == player.Id);
        Expect(game.TryAnswer(new SabberStoneCore.Model.Decisions.DecisionAnswer(decision.Id, decision.ControllerId, new[] { choice }), out var error),
            $"choose option failed: {error}");
    }

    private static void DrainChoices(Game game, Controller player, int expectedCount)
    {
        int seen = 0;
        while (player.Choice != null)
        {
            seen++;
            AnswerFirstChoice(game, player);
        }
        Expect(seen == expectedCount, $"expected {expectedCount} choice prompts, got {seen}");
    }

    private static void UseHeroPower(Game game, Controller player, ICharacter target = null)
    {
        var task = HeroPowerTask.Any(player, target);
        Expect(game.Process(task), "use hero power");
    }

    public static void Run()
    {
        VerifyImplementedAndTokens();
        TestDinosize();
        TestSatedThreshadon();
        TestSatedThreshadonDeathSlot();
        TestHydrologist();
        TestArcanologist();
        TestMirageCaller();
        TestMirageCallerKhadgarJungleGiants();
        TestVolcano();
        TestPyros();
        TestRadiantElemental();
        TestRazorpetals();
        TestSherazin();
        TestCavernsBelow();
        TestGiantAnaconda();
        TestGiantAnacondaFullBoard();
        TestGiantAnacondaDeathSlot();
        TestTortollanPrimalist();
        TestJungleGiants();
        TestTidalSurge();
        TestCorruptingMist();
        TestLakkariFelhound();
        TestFeedingTime();
        TestClutchmotherZavas();
        TestTarLord();
        TestIgneousElemental();
        TestShimmeringTempest();
        TestEliseTheTrailblazer();
        TestGrievousBite();
        TestRaptorHatchling();
        TestDinomancy();
        TestMoltenBlade();
        CopiedMoltenBlade();
        MoltenBladeSelfRoll();
        TestAwakenTheMakers();
        TestVinecleaver();
        TestTheLastKaleidosaur();
        TestTheLastKaleidosaurSpellbender();
        TestStampedeColossalBeast();
        TestDirehornHatchling();
        TestLostInTheJungle();
        Console.WriteLine("PASS MammothUngoroProof: all 33 Journey to Un'Goro cards and tokens verified (incl. F4a fix regressions)");
    }

    private static void VerifyImplementedAndTokens()
    {
        foreach (var id in CollectibleIds.Concat(TokenIds))
        {
            var card = Cards.FromId(id);
            Expect(card != null, $"card {id} exists");
            Expect(card.Implemented, $"card {id} ({card.Name}) is Implemented");
        }
    }

    private static void TestDinosize()
    {
        var g = NewGame(CardClass.PALADIN);
        var p = g.Player1;
        var wisp = Summon(p, "CS2_231");
        Play(g, p, "UNG_004", wisp);
        Expect(wisp.AttackDamage == 10 && wisp.Health == 10 && wisp.BaseHealth == 10,
            $"UNG_004 sets 1/1 to 10/10 (got {wisp.AttackDamage}/{wisp.Health})");
    }

    private static void TestSatedThreshadon()
    {
        var g = NewGame();
        var p = g.Player1;
        var thresh = (Minion)Play(g, p, "UNG_010");
        Kill(g, thresh);
        Expect(p.BoardZone.Count == 3 && p.BoardZone.All(m => m.Card.Id == "CFM_310t" && m.AttackDamage == 1 && m.Health == 1 && m.Card.IsRace(Race.MURLOC)),
            "UNG_010 Deathrattle summons three 1/1 Murlocs");
    }

    private static void TestSatedThreshadonDeathSlot()
    {
        var g = NewGame();
        var p = g.Player1;
        var left = Summon(p, "CS2_182");
        var thresh = (Minion)Summon(p, "UNG_010");
        var right = Summon(p, "CS2_182");
        Kill(g, thresh);
        Expect(p.BoardZone.Count == 5 && p.BoardZone[0].Id == left.Id && p.BoardZone[4].Id == right.Id
            && p.BoardZone.Skip(1).Take(3).All(m => m.Card.Id == "CFM_310t"),
            $"UNG_010 fills the dying Threshadon's slot rightward (board=[{string.Join(",", p.BoardZone.Select(m => m.Card.Id == "CFM_310t" ? "m" : "ally"))}])");
    }

    private static void TestHydrologist()
    {
        var g = NewGame(CardClass.PALADIN);
        var p = g.Player1;
        Play(g, p, "UNG_011");
        Expect(p.Choice != null && p.Choice.Choices.Count == 3,
            $"UNG_011 offers 3 Secret choices (got {(p.Choice == null ? -1 : p.Choice.Choices.Count)})");
        Expect(p.Choice.Choices.All(id => g.IdEntityDic[id].Card[GameTag.SECRET] == 1),
            "UNG_011 offers only Secrets");
        var pickedCardId = g.IdEntityDic[p.Choice.Choices[0]].Card.Id;
        AnswerFirstChoice(g, p);
        Expect(p.HandZone.Count == 0 && p.SecretZone.Single().Card.Id == pickedCardId, "UNG_011 casts the chosen Secret");
    }

    private static void TestArcanologist()
    {
        var g = NewGame(CardClass.MAGE);
        var p = g.Player1;
        Play(g, p, "UNG_020");
        Expect(p.HandZone.Count == 0, "UNG_020 draws nothing when deck has no Secret");
        var secret = Entity.FromCard(p, Cards.FromId("EX1_287"));
        p.DeckZone.Add(secret);
        Play(g, p, "UNG_020");
        Expect(p.HandZone.Count == 1 && p.HandZone[0].Id == secret.Id, "UNG_020 draws Secret from deck");
    }

    private static void TestMirageCaller()
    {
        var g = NewGame(CardClass.PRIEST);
        var p = g.Player1;
        Play(g, p, "UNG_022");
        Expect(p.BoardZone.Count == 1 && p.BoardZone[0].Card.Id == "UNG_022", "UNG_022 playable on empty board");
        var yeti = Summon(p, "CS2_182");
        Play(g, p, "UNG_022", yeti);
        var copy = p.BoardZone.Single(m => m.Card.Id == "CS2_182" && m.Id != yeti.Id);
        Expect(copy.AttackDamage == 1 && copy.Health == 1,
            $"UNG_022 summons 1/1 copy (got {copy.AttackDamage}/{copy.Health})");
    }

    private static void TestMirageCallerKhadgarJungleGiants()
    {
        var g = NewGame(CardClass.PRIEST);
        var p = g.Player1;
        Summon(p, "DAL_575"); // Khadgar
        var yeti = Summon(p, "CS2_200"); // 6/7
        var quest = (Spell)Play(g, p, "UNG_116"); // Jungle Giants
        p.BaseMana = 10;
        Play(g, p, "UNG_022", yeti);
        var copies = p.BoardZone.Where(m => m.Card.Id == "CS2_200" && m.Id != yeti.Id).ToList();
        Expect(copies.Count == 2,
            $"Khadgar duplicates the Mirage Caller copy (got {copies.Count})");
        Expect(copies.All(c => c.AttackDamage == 1 && c.Health == 1),
            $"Khadgar copies are 1/1 copies (got [{string.Join(",", copies.Select(c => $"{c.AttackDamage}/{c.Health}"))}])");
        Expect(quest.QuestProgress == 0,
            $"Jungle Giants ignores 1/1 Khadgar copies (got {quest.QuestProgress})");
        Play(g, p, "CS2_200"); // a fresh 6/7
        Expect(quest.QuestProgress == 1,
            $"Jungle Giants still counts ordinary 5+ Attack summons (got {quest.QuestProgress})");
    }

    private static void TestVolcano()
    {
        var g = NewGame(CardClass.SHAMAN);
        var p = g.Player1;
        var m1 = Summon(p.Opponent, "CS2_182");
        m1.BaseHealth = 20;
        Play(g, p, "UNG_025");
        Expect(m1.Damage == 15 && p.Hero.Damage == 0 && p.Opponent.Hero.Damage == 0,
            $"UNG_025 deals 15 to minions only (m1={m1.Damage}, p1Hero={p.Hero.Damage}, p2Hero={p.Opponent.Hero.Damage})");
        Expect(p.OverloadOwed == 2, $"UNG_025 overloads for 2 (got {p.OverloadOwed})");
    }

    private static void TestPyros()
    {
        var g = NewGame(CardClass.MAGE);
        var p = g.Player1;
        var p1 = (Minion)Play(g, p, "UNG_027");
        Expect(p1.AttackDamage == 2 && p1.Health == 2 && p1.Cost == 2, "UNG_027 base 2m 2/2");
        Kill(g, p1);
        var p2 = (Minion)p.HandZone.Single(c => c.Card.Id == "UNG_027t2");
        Expect(p2.Cost == 6 && p2.AttackDamage == 6 && p2.Health == 6, "UNG_027t2 is 6m 6/6");
        PlayEntity(g, p, p2);
        Kill(g, p2);
        var p3 = (Minion)p.HandZone.Single(c => c.Card.Id == "UNG_027t4");
        Expect(p3.Cost == 10 && p3.AttackDamage == 10 && p3.Health == 10, "UNG_027t4 is 10m 10/10");
        PlayEntity(g, p, p3);
        Kill(g, p3);
        Expect(p.HandZone.All(c => !c.Card.Id.StartsWith("UNG_027", StringComparison.Ordinal)), "UNG_027t4 is final form");
    }

    private static void TestRadiantElemental()
    {
        var g = NewGame(CardClass.PRIEST);
        var p = g.Player1;
        var spell = Add(p, "CS2_029"); // 4m Fireball
        var cheap = Add(p, "CS2_004"); // 1m PW:S
        var minion = Add(p, "CS2_182"); // 4m Yeti
        Play(g, p, "UNG_034");
        Expect(spell.Cost == 3 && cheap.Cost == 0 && minion.Cost == 4, "UNG_034 reduces spell cost by 1 only");
        Play(g, p, "UNG_034");
        Expect(spell.Cost == 2 && cheap.Cost == 0, "two UNG_034 stack and floor at 0");
    }

    private static void TestRazorpetals()
    {
        var g = NewGame(CardClass.ROGUE);
        var p = g.Player1;
        Play(g, p, "UNG_057");
        Expect(p.HandZone.Count == 2 && p.HandZone.All(c => c.Card.Id == "UNG_057t1"), "UNG_057 adds two Razorpetals");
        var petal = p.HandZone[0];
        PlayEntity(g, p, petal, p.Opponent.Hero);
        Expect(p.Opponent.Hero.Damage == 1, "UNG_057t1 deals 1 damage");

        Summon(p, "CS2_142"); // Kobold Geomancer +1 Spell Damage
        PlayEntity(g, p, p.HandZone.Single(), p.Opponent.Hero);
        Expect(p.Opponent.Hero.Damage == 3, "UNG_057t1 scales with Spell Damage");

        Play(g, p, "UNG_058");
        Expect(p.HandZone.Count == 1 && p.HandZone[0].Card.Id == "UNG_057t1", "UNG_058 Battlecry adds one Razorpetal");
    }

    private static void TestSherazin()
    {
        var g = NewGame(CardClass.ROGUE);
        var p = g.Player1;
        var sherazin = (Minion)Play(g, p, "UNG_065");
        Expect(sherazin.AttackDamage == 5 && sherazin.Health == 3, "UNG_065 is 5/3");
        Kill(g, sherazin);
        var seed = p.BoardZone.Single(m => m.Card.Id == "UNG_065t");
        Expect(seed.Untouchable, "UNG_065t is Untouchable");
        for (int i = 0; i < 3; i++) Play(g, p, "GAME_005"); // The Coin (no board slot)
        Expect(seed.Card.Id == "UNG_065t" && seed[GameTag.TAG_SCRIPT_DATA_NUM_1] == 3,
            "3 cards in one turn does not revive Sherazin");
        End(g);
        End(g);
        Expect(seed[GameTag.TAG_SCRIPT_DATA_NUM_1] == 0, "Sherazin seed counter resets at end of turn");
        for (int i = 0; i < 4; i++) Play(g, p, "GAME_005");
        Expect(p.BoardZone.Any(m => m.Card.Id == "UNG_065" && m.AttackDamage == 5 && m.Health == 3),
            "4 cards in one turn revives Sherazin as 5/3");
    }

    private static void TestCavernsBelow()
    {
        var g = NewGame(CardClass.ROGUE);
        var p = g.Player1;
        var quest = (Spell)Play(g, p, "UNG_067");
        Play(g, p, "CS2_182");
        Expect(quest.QuestProgress == 1, "first minion sets Caverns Below to 1");
        for (int i = 0; i < 3; i++) Play(g, p, "CS2_231");
        Expect(quest.QuestProgress == 3, "three Wisps advance progress to 3");
        Play(g, p, "CS2_231");
        Expect(quest.QuestProgress == 4, "fourth Wisp advances progress to 4");
        Play(g, p, "CS2_231");
        var reward = p.HandZone.Single(c => c.Card.Id == "UNG_067t1");
        Expect(reward.Cost == 5, "fifth Wisp grants Crystal Core");
        var wisp = p.BoardZone.First(m => m.Card.Id == "CS2_231");
        PlayEntity(g, p, reward);
        Expect(wisp.AttackDamage == 5 && wisp.Health == 5,
            $"Crystal Core applies engine stat set (expected 5/5 per SetAuraOverlapProof, got {wisp.AttackDamage}/{wisp.Health})");
    }

    private static void TestGiantAnaconda()
    {
        var g = NewGame(CardClass.DRUID);
        var p = g.Player1;
        var small = Add(p, "CS2_182"); // 4/5
        var big = Add(p, "CS2_200"); // 6/7
        var anaconda = (Minion)Play(g, p, "UNG_086");
        Kill(g, anaconda);
        Expect(big.Zone == p.BoardZone && small.Zone == p.HandZone,
            "UNG_086 summons 5+ Attack minion from hand and leaves <5 Attack minion");
    }

    private static void TestGiantAnacondaFullBoard()
    {
        var g = NewGame(CardClass.DRUID);
        var p = g.Player1;
        Summon(p, "UNG_900"); // Spiritsinger Umbra triggers Anaconda's Deathrattle when played into slot 7
        for (int i = 0; i < 5; i++)
            Summon(p, "CS2_182");
        var big = Add(p, "CS2_200"); // 6/7
        p.BaseMana = 10;
        Play(g, p, "UNG_086");
        Expect(p.BoardZone.Count == 7 && big.Zone == p.HandZone,
            $"UNG_086 on a full board keeps the 5+ Attack minion in hand (board={p.BoardZone.Count}, big={big.Zone?.Type})");
    }

    private static void TestGiantAnacondaDeathSlot()
    {
        var g = NewGame(CardClass.DRUID);
        var p = g.Player1;
        var left = Summon(p, "CS2_182");
        var anaconda = (Minion)Summon(p, "UNG_086");
        var right = Summon(p, "CS2_182");
        var big = Add(p, "CS2_200"); // 6/7
        Kill(g, anaconda);
        var summoned = p.BoardZone.OfType<Minion>().Single(m => m.Id == big.Id);
        Expect(p.BoardZone.Count == 3 && p.BoardZone[0].Id == left.Id && p.BoardZone[1].Id == big.Id && p.BoardZone[2].Id == right.Id,
            $"UNG_086 summons into the dying Anaconda's death slot (board=[{string.Join(",", p.BoardZone.Select(m => m.Id == big.Id ? "big" : "ally"))}])");
        Expect(summoned.Card.Id == "CS2_200", "UNG_086 summons the hand minion itself");
    }

    private static void TestTortollanPrimalist()
    {
        var g = NewGame(CardClass.MAGE);
        var p = g.Player1;
        Summon(p.Opponent, "CS2_182");
        var primalist = (Minion)Play(g, p, "UNG_088");
        Expect(primalist.AttackDamage == 5 && primalist.Health == 5,
            $"UNG_088 is 5/5 (got {primalist.AttackDamage}/{primalist.Health})");
        Expect(p.Choice != null && p.Choice.Choices.Count == 3, "UNG_088 offers 3 spells");
        var offers = p.Choice.Choices.Select(id => g.IdEntityDic[id]).ToArray();
        Expect(offers.All(e => e.Card.Type == CardType.SPELL), "UNG_088 offers only spells");
        AnswerFirstChoice(g, p);
        Expect(p.HandZone.Count == 0, "UNG_088 casts picked spell instead of adding to hand");
        Expect(g.HistoryFacts.Query.Casts().Any(f => f.EntityId == offers[0].Id && f.Outcome == HistoryCastOutcome.Started),
            "UNG_088 records cast of chosen spell");
    }

    private static void TestJungleGiants()
    {
        var g = NewGame(CardClass.DRUID);
        var p = g.Player1;
        var quest = (Spell)Play(g, p, "UNG_116");
        Play(g, p, "CS2_182"); // 4/5 - does not count
        Summon(p.Opponent, "CS2_200"); // opponent 6/7 - does not count
        Expect(quest.QuestProgress == 0, "UNG_116 ignores <5 Attack and opponent summons");
        for (int i = 0; i < 5; i++)
        {
            ClearZone(p, p.BoardZone.ToArray(), p.BoardZone);
            Play(g, p, "CS2_200"); // 6/7
        }
        var barnabus = p.HandZone.Single(c => c.Card.Id == "UNG_116t");
        Expect(barnabus.Cost == 5, "UNG_116 rewards Barnabus");
        var handMinion = Add(p, "CS2_200");
        ClearZone(p, p.DeckZone.ToArray(), p.DeckZone);
        var deckMinion = Entity.FromCard(p, Cards.FromId("CS2_200"));
        var deckSpell = Entity.FromCard(p, Cards.FromId("CS2_029"));
        p.DeckZone.Add(deckMinion);
        p.DeckZone.Add(deckSpell);
        PlayEntity(g, p, barnabus);
        Expect(deckMinion.Cost == 0 && deckSpell.Cost == 4 && handMinion.Cost == 6,
            "UNG_116t reduces only minions in deck to (0)");
    }

    private static void TestTidalSurge()
    {
        var g = NewGame(CardClass.SHAMAN);
        var p = g.Player1;
        p.Hero.Damage = 10;
        var victim = Summon(p.Opponent, "CS2_200"); // 6/7
        var card = Add(p, "UNG_817");
        Expect(card.Cost == 3 && card.Card[GameTag.LIFESTEAL] == 1,
            $"UNG_817 carries Wild rebalance 3m Lifesteal (cost={card.Cost}, lifesteal={card.Card[GameTag.LIFESTEAL]})");
        PlayEntity(g, p, card, victim);
        Expect(victim.Damage == 5 && p.Hero.Damage == 5,
            $"UNG_817 deals 5 and heals 5 via Lifesteal (victimDmg={victim.Damage}, heroDmg={p.Hero.Damage})");
    }

    private static void TestCorruptingMist()
    {
        var g = NewGame(CardClass.WARLOCK);
        var p = g.Player1;
        var mine = Summon(p, "CS2_182");
        var silenced = Summon(p, "CS2_120");
        var enemy = Summon(p.Opponent, "CS2_182");
        Play(g, p, "UNG_831");
        Expect(new[] { mine, silenced, enemy }.All(m => m.AppliedEnchantments.Any(e => e.Card.Id == "UNG_831e")),
            "UNG_831 corrupts all minions");
        silenced.Silence();
        var later = Summon(p, "CS2_231");
        End(g);
        Expect(mine.Zone == p.BoardZone && enemy.Zone == p.Opponent.BoardZone,
            "UNG_831 waits until caster's next turn");
        End(g);
        Expect(mine.Zone == p.GraveyardZone && enemy.Zone == p.Opponent.GraveyardZone
            && silenced.Zone == p.BoardZone && later.Zone == p.BoardZone,
            "UNG_831 destroys only unsilenced originally-corrupted minions");
    }

    private static void TestLakkariFelhound()
    {
        var g = NewGame(CardClass.WARLOCK);
        var p = g.Player1;
        Add(p, "CS2_231");
        Add(p, "CS2_231");
        Add(p, "CS2_231");
        var felhound = (Minion)Play(g, p, "UNG_833");
        Expect(felhound.HasTaunt && felhound.AttackDamage == 3 && felhound.Health == 8, "UNG_833 is 3/8 Taunt");
        Expect(p.HandZone.Count == 1, $"UNG_833 discards two random cards (remaining={p.HandZone.Count})");
        Play(g, p, "UNG_833");
        Expect(p.HandZone.Count == 0, "UNG_833 safely discards when only 1 card remains");
    }

    private static void TestFeedingTime()
    {
        var g = NewGame(CardClass.WARLOCK);
        var p = g.Player1;
        var target = Summon(p.Opponent, "CS2_182");
        Play(g, p, "UNG_834", target);
        Expect(target.Damage == 3, "UNG_834 deals 3 damage to target minion");
        Expect(p.BoardZone.Count == 3 && p.BoardZone.All(m => m.Card.Id == "UNG_834t1" && m.AttackDamage == 1 && m.Health == 1 && m.Card.IsRace(Race.BEAST)),
            "UNG_834 summons three 1/1 Beast Pterrordaxes");
    }

    private static void TestClutchmotherZavas()
    {
        var g = NewGame(CardClass.WARLOCK);
        var p = g.Player1;
        var zavas = (Minion)Add(p, "UNG_836");
        Expect(zavas.AttackDamage == 2 && zavas.Health == 2, "UNG_836 starts 2/2");
        Generic.DiscardBlock(p, zavas);
        var once = (Minion)p.HandZone.Single(c => c.Card.Id == "UNG_836");
        Expect(once.AttackDamage == 4 && once.Health == 4, $"UNG_836 returns as 4/4 (got {once.AttackDamage}/{once.Health})");
        Generic.DiscardBlock(p, once);
        var twice = (Minion)p.HandZone.Single(c => c.Card.Id == "UNG_836");
        Expect(twice.AttackDamage == 6 && twice.Health == 6, $"UNG_836 returns as 6/6 on second discard (got {twice.AttackDamage}/{twice.Health})");
        PlayEntity(g, p, twice);
        Expect(twice.Zone == p.BoardZone && twice.AttackDamage == 6 && twice.Health == 6, "UNG_836 plays with buffed 6/6 stats");
    }

    private static void TestTarLord()
    {
        var g = NewGame(CardClass.WARRIOR);
        var p = g.Player1;
        var tar = (Minion)Play(g, p, "UNG_838");
        Expect(tar.HasTaunt && tar.AttackDamage == 1 && tar.Health == 11,
            $"UNG_838 is 1/11 Taunt on owner turn (got {tar.AttackDamage}/{tar.Health})");
        End(g);
        Expect(tar.AttackDamage == 5 && tar.Health == 11,
            $"UNG_838 is 5/11 on opponent turn (got {tar.AttackDamage}/{tar.Health})");
        End(g);
        Expect(tar.AttackDamage == 1, "UNG_838 returns to 1 Attack on owner turn");
    }

    private static void TestIgneousElemental()
    {
        var g = NewGame();
        var p = g.Player1;
        var igneous = (Minion)Play(g, p, "UNG_845");
        Kill(g, igneous);
        Expect(p.HandZone.Count == 2 && p.HandZone.All(c => c.Card.Id == "UNG_809t1" && c[GameTag.ATK] == 1 && c[GameTag.HEALTH] == 2 && c.Card.IsRace(Race.ELEMENTAL)),
            "UNG_845 adds two 1/2 Flame Elementals to hand");
    }

    private static void TestShimmeringTempest()
    {
        var g = NewGame(CardClass.MAGE);
        var p = g.Player1;
        var tempest = (Minion)Play(g, p, "UNG_846");
        Kill(g, tempest);
        Expect(p.HandZone.Count == 1 && p.HandZone[0].Card.Type == CardType.SPELL && CardClassRules.IsClassCard(p.HandZone[0].Card, CardClass.MAGE),
            "UNG_846 adds a random Mage spell to hand");
    }

    private static void TestEliseTheTrailblazer()
    {
        var g = NewGame();
        var p = g.Player1;
        int deckBefore = p.DeckZone.Count;
        Play(g, p, "UNG_851");
        Expect(p.DeckZone.Count == deckBefore + 1 && p.DeckZone.Any(c => c.Card.Id == "UNG_851t1"),
            "UNG_851 shuffles Un'Goro Pack into deck");
        var pack = p.DeckZone.Single(c => c.Card.Id == "UNG_851t1");
        p.DeckZone.Remove(pack);
        p.HandZone.Add(pack);
        PlayEntity(g, p, pack);
        Expect(p.HandZone.Count == 5 && p.HandZone.All(c => c.Card.Set == CardSet.UNGORO),
            "UNG_851t1 adds 5 Journey to Un'Goro cards to hand");
    }

    private static void TestGrievousBite()
    {
        var g = NewGame(CardClass.HUNTER);
        var p = g.Player1;
        var left = Summon(p.Opponent, "CS2_182");
        var mid = Summon(p.Opponent, "CS2_182");
        var right = Summon(p.Opponent, "CS2_182");
        var far = Summon(p.Opponent, "CS2_182");
        Play(g, p, "UNG_910", mid);
        Expect(left.Damage == 1 && mid.Damage == 2 && right.Damage == 1 && far.Damage == 0,
            $"UNG_910 deals 2/1/1 cleave (got {left.Damage}/{mid.Damage}/{right.Damage}/{far.Damage})");
    }

    private static void TestRaptorHatchling()
    {
        var g = NewGame(CardClass.HUNTER);
        var p = g.Player1;
        int deckBefore = p.DeckZone.Count;
        var hatchling = (Minion)Play(g, p, "UNG_914");
        Kill(g, hatchling);
        var patriarch = p.DeckZone.Single(c => c.Card.Id == "UNG_914t1");
        Expect(p.DeckZone.Count == deckBefore + 1 && patriarch.Cost == 1 && patriarch.Card.ATK == 4 && patriarch.Card.Health == 3 && patriarch.Card.IsRace(Race.BEAST),
            "UNG_914 shuffles 1m 4/3 Beast Raptor Patriarch into deck");
    }

    private static void TestDinomancy()
    {
        var g = NewGame(CardClass.HUNTER);
        var p = g.Player1;
        var beast = Summon(p, "CS2_120"); // 2/3 River Crocolisk
        Play(g, p, "UNG_917");
        Expect(p.Hero.HeroPower.Card.Id == "UNG_917t1", "UNG_917 replaces Hero Power with Dinomancy");
        UseHeroPower(g, p, beast);
        Expect(beast.AttackDamage == 4 && beast.Health == 5, "UNG_917t1 gives Beast +2/+2");
    }

    private static void CopiedMoltenBlade()
    {
        var game = DragonsProof.NewGame(CardClass.MAGE);
        var owner = game.Player1;
        var original = Add(owner, "UNG_929");
        End(game);
        End(game);
        var shifted = game.IdEntityDic[original.Id];
        foreach (var other in owner.HandZone.Where(c => c.Id != original.Id).ToArray())
            owner.SetasideZone.Add(owner.HandZone.Remove(other));
        End(game);
        var opponent = owner.Opponent;
        Play(game, opponent, "CS2_003"); // Mind Vision has exactly one possible copy.
        var copy = opponent.HandZone.Single(c => c.AppliedEnchantments?.Any(e => e.Card.Id == "UNG_929e") == true);
        Expect(copy.Card.Id == shifted.Card.Id, "Mind Vision copies the current MoltenBlade form");
        int generation = copy[HandProgressRules.Residence];
        End(game);
        Expect(copy[HandProgressRules.Residence] == generation, "copied MoltenBlade waits for its owner's turn");
        End(game);
        Expect(game.IdEntityDic[copy.Id][HandProgressRules.Residence] == generation + 1,
            "copied MoltenBlade shifts once at the start of its owner's turn");

        // Equip the copy: playing it removes UNG_929e and the SHIFTING_WEAPON tag.
        var playedCopy = game.IdEntityDic[copy.Id];
        opponent.BaseMana = 10;
        PlayEntity(game, opponent, playedCopy);
        var weapon = opponent.Hero.Weapon;
        Expect(weapon != null && weapon.Card.Id == playedCopy.Card.Id,
            "copied MoltenBlade equips as its shifted weapon");
        Expect(weapon[GameTag.SHIFTING_WEAPON] == 0
            && weapon.AppliedEnchantments.All(e => e.Card.Id != "UNG_929e"),
            $"playing the copied MoltenBlade removes UNG_929e and SHIFTING_WEAPON (tag={weapon[GameTag.SHIFTING_WEAPON]}, " +
            $"enchants=[{string.Join(",", weapon.AppliedEnchantments.Select(e => e.Card.Id))}])");
        End(game);
        End(game);
        Expect(opponent.Hero.Weapon != null && opponent.Hero.Weapon.Card.Id == weapon.Card.Id,
            "equipped copied MoltenBlade never transforms again");
    }

    private static void MoltenBladeSelfRoll()
    {
        var g = NewGame(CardClass.WARRIOR);
        var blade = Add(g.Player1, "UNG_929");
        End(g);
        End(g);
        var shifted = g.IdEntityDic[blade.Id];
        var recurrence = shifted.AppliedEnchantments.Single(e => e.Card.Id == "UNG_929e");
        // Force a roll back into the original definition, independent of pool ordering.
        var self = HandProgressRules.TransformHeld(shifted, Cards.FromId("UNG_929"), recurrence);
        int generation = self[HandProgressRules.Residence];
        End(g);
        End(g);
        var next = g.IdEntityDic[blade.Id];
        Expect(next[HandProgressRules.Residence] == generation + 1 &&
            next.AppliedEnchantments.Count(e => e.Card.Id == "UNG_929e") == 1,
            "Molten Blade rolling itself still shifts exactly once next turn");
    }

    private static void TestMoltenBlade()
    {
        var g = NewGame(CardClass.WARRIOR);
        var p = g.Player1;
        var blade = Add(p, "UNG_929");
        Expect(blade.Cost == 1 && blade.Card.Type == CardType.WEAPON && blade[GameTag.ATK] == 1 && blade[GameTag.DURABILITY] == 1,
            "UNG_929 starts as 1m 1/1 weapon");
        End(g); // opponent turn start
        Expect(blade.Card.Id == "UNG_929", "UNG_929 does not transform on opponent turn start");
        End(g); // owner turn start -> first transform
        var current = p.HandZone.Single(c => c.Id == blade.Id);
        string form1 = current.Card.Id;
        Expect(form1 != "UNG_929" && current.Card.Type == CardType.WEAPON,
            $"UNG_929 transforms into another weapon on owner turn start (got {form1})");
        Expect(current.AppliedEnchantments.Any(e => e.Card.Id == "UNG_929e"),
            "UNG_929 enrolls UNG_929e held-form recurrence");

        End(g);
        Expect(p.HandZone.Single(c => c.Id == blade.Id).Card.Id == form1,
            "UNG_929e does not transform on opponent turn start");
        End(g); // owner turn start -> second transform
        current = p.HandZone.Single(c => c.Id == blade.Id);
        string form2 = current.Card.Id;
        Expect(form2 != form1 && current.Card.Type == CardType.WEAPON,
            $"UNG_929e transforms again on next owner turn start (form1={form1}, form2={form2})");
        Expect(current.AppliedEnchantments.Any(e => e.Card.Id == "UNG_929e"),
            "UNG_929e is retained after HeldForm transform");

        // Moving the shifted weapon out of hand must prevent further transformations.
        p.HandZone.Remove(current);
        p.DeckZone.Add(current);
        // Add a card on top so p's turn-start draw doesn't pull current back into hand.
        p.DeckZone.Add(Entity.FromCard(p, Cards.FromId("CS2_182")));
        End(g);
        End(g);
        Expect(current.Zone == p.DeckZone && current.Card.Id == form2,
            $"UNG_929e does not transform in deck (zone={current.Zone?.Type}, got {current.Card.Id})");

        // Playing a shifted Molten Blade removes UNG_929e.
        var g2 = NewGame(CardClass.WARRIOR, seed: 77);
        var q = g2.Player1;
        var b2 = Add(q, "UNG_929");
        End(g2);
        End(g2);
        var shifted = q.HandZone.Single(c => c.Id == b2.Id);
        string playedId = shifted.Card.Id;
        q.BaseMana = 10;
        PlayEntity(g2, q, shifted);
        Expect(q.Hero.Weapon != null && q.Hero.Weapon.Card.Id == playedId,
            "shifted Molten Blade equips as its transformed weapon");
        End(g2);
        End(g2);
        Expect(q.Hero.Weapon.Card.Id == playedId,
            "equipped Molten Blade never transforms again");
    }

    private static void TestAwakenTheMakers()
    {
        var g = NewGame(CardClass.PRIEST);
        var p = g.Player1;
        var quest = (Spell)Play(g, p, "UNG_940");
        Play(g, p, "CS2_182"); // non-Deathrattle
        Summon(p.Opponent, "EX1_012"); // opponent Deathrattle (Bloodmage Thalnos)
        Expect(quest.QuestProgress == 0, "UNG_940 ignores non-Deathrattle and opponent Deathrattle minions");
        for (int i = 0; i < 7; i++)
        {
            ClearZone(p, p.BoardZone.ToArray(), p.BoardZone);
            Play(g, p, "EX1_012"); // 2m Deathrattle
        }
        var amara = p.HandZone.Single(c => c.Card.Id == "UNG_940t8");
        p.Hero.Damage = 25;
        PlayEntity(g, p, amara);
        Expect(amara.Zone == p.BoardZone && ((Minion)amara).HasTaunt && p.Hero.Health == 40 && p.Hero.Damage == 0,
            $"UNG_940t8 is Taunt and sets hero Health to 40 (got {p.Hero.Health}, dmg={p.Hero.Damage})");
    }

    private static void TestVinecleaver()
    {
        var g = NewGame(CardClass.PALADIN);
        var p = g.Player1;
        Play(g, p, "UNG_950");
        Expect(p.Hero.Weapon != null && p.Hero.Weapon.AttackDamage == 4 && p.Hero.Weapon.Durability == 3,
            "UNG_950 is a 4/3 weapon");
        Expect(g.Process(HeroAttackTask.Any(p, p.Opponent.Hero)), "UNG_950 hero attack");
        Expect(p.BoardZone.Count == 2 && p.BoardZone.All(m => m.Card.Id == "CS2_101t"),
            "UNG_950 summons two Silver Hand Recruits after hero attacks");
    }

    private static void TestTheLastKaleidosaur()
    {
        var g = NewGame(CardClass.PALADIN);
        var p = g.Player1;
        var quest = (Spell)Play(g, p, "UNG_954");
        var minion = Summon(p, "CS2_182");
        var enemy = Summon(p.Opponent, "CS2_182");
        p.Hero.Damage = 5;
        Play(g, p, "CS2_089", p.Hero); // Holy Light on friendly hero -> must NOT count
        Play(g, p, "CS2_004", enemy); // PW:S on enemy minion -> must NOT count
        Expect(quest.QuestProgress == 0, "UNG_954 ignores spells targeting friendly hero or enemy minions");
        for (int i = 0; i < 6; i++)
        {
            p.BaseMana = 10;
            Play(g, p, "CS2_004", minion); // PW:S on friendly minion
        }
        var galvadon = p.HandZone.Single(c => c.Card.Id == "UNG_954t1");
        Expect(galvadon.Cost == 5 && galvadon[GameTag.ATK] == 8 && galvadon[GameTag.HEALTH] == 8,
            $"UNG_954t1 Galvadon is 5m 8/8 (got {galvadon.Cost}m {galvadon[GameTag.ATK]}/{galvadon[GameTag.HEALTH]})");
        PlayEntity(g, p, galvadon);
        DrainChoices(g, p, 5);
    }

    private static void TestTheLastKaleidosaurSpellbender()
    {
        var g = NewGame(CardClass.PALADIN, CardClass.MAGE);
        var p = g.Player1;
        var quest = (Spell)Play(g, p, "UNG_954");
        var minion = Summon(p, "CS2_182");
        End(g); // Mage's turn: play Spellbender
        g.Player2.BaseMana = 10;
        Play(g, g.Player2, "tt_010"); // Spellbender
        End(g); // Back to Paladin's turn
        p.BaseMana = 10;
        Play(g, p, "CS2_004", minion); // PW:S redirected onto the enemy Spellbender token
        Expect(quest.QuestProgress == 0,
            $"UNG_954 ignores a spell redirected to an enemy minion by Spellbender (progress={quest.QuestProgress})");
        for (int i = 0; i < 6; i++)
        {
            p.BaseMana = 10;
            Play(g, p, "CS2_004", minion);
        }
        Expect(p.HandZone.Any(c => c.Card.Id == "UNG_954t1"),
            "UNG_954 still completes on spells that land on friendly minions");
    }

    private static void TestStampedeColossalBeast()
    {
        var g = NewGame(CardClass.HUNTER);
        var p = g.Player1;
        // The hand pool includes Colossal Beasts; the summon pool excludes them.
        var handPool = RandomCardTask.GetCardList(p.Hero, CardType.MINION, CardClass.INVALID, race: Race.BEAST, controller: p);
        Expect(handPool.Any(c => c.Id == "TSC_950"),
            "Beast hand pool contains Colossal Hydralodon (TSC_950)");
        var summonPool = Cards.RandomPool(g, PoolDestination.Summon, p.Hero, p).All
            .Where(c => c.Type == CardType.MINION && c.IsRace(Race.BEAST)).ToList();
        Expect(summonPool.All(c => c.Id != "TSC_950"),
            "Beast summon pool still excludes Colossal Hydralodon (TSC_950)");

        Play(g, p, "UNG_916"); // Stampede
        p.BaseMana = 10;
        Play(g, p, "CS2_120"); // River Crocolisk (a Beast)
        var added = p.HandZone.Single();
        Expect(added.Card.Type == CardType.MINION && added.Card.IsRace(Race.BEAST),
            $"UNG_916e adds a random Beast to hand after playing a Beast (got {added.Card.Id})");
    }

    private static void TestDirehornHatchling()
    {
        var g = NewGame(CardClass.WARRIOR);
        var p = g.Player1;
        int deckBefore = p.DeckZone.Count;
        var hatchling = (Minion)Play(g, p, "UNG_957");
        Expect(hatchling.HasTaunt && hatchling.AttackDamage == 3 && hatchling.Health == 6, "UNG_957 is 3/6 Taunt");
        Kill(g, hatchling);
        var matriarch = p.DeckZone.Single(c => c.Card.Id == "UNG_957t1");
        Expect(p.DeckZone.Count == deckBefore + 1 && matriarch.Cost == 5 && matriarch.Card.ATK == 6 && matriarch.Card.Health == 9
            && matriarch.Card[GameTag.TAUNT] == 1 && matriarch.Card.IsRace(Race.BEAST),
            "UNG_957 shuffles 5m 6/9 Taunt Beast Direhorn Matriarch into deck");
    }

    private static void TestLostInTheJungle()
    {
        var g = NewGame(CardClass.PALADIN);
        var p = g.Player1;
        Play(g, p, "UNG_960");
        Expect(p.BoardZone.Count == 2 && p.BoardZone.All(m => m.Card.Id == "CS2_101t" && m.AttackDamage == 1 && m.Health == 1),
            "UNG_960 summons two 1/1 Silver Hand Recruits");
    }
}
