using System.Reflection;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Presentation;
using SabberStoneCore.Tasks.PlayerTasks;
using SabberStoneCore.Tasks.SimpleTasks;
using static Core2026Proof;

// Every retail 37.2 SubSpellRecipes entry must fire from its real runtime block, so no keyed recipe
// stays dead (a key that never matches the emitted block type/sub-option/keyword produces no cue at all). Each row below
// drives the card's actual implementation and checks the pinned retail prefab in the matching history block.
// CATA_471, CATA_301, BE_287 and EDR_810t stay unimplemented on purpose: their cues would need a presentation phase this
// build does not have (stat-free Deathrattle grants, next-heal conversion, per-victim Health drains).
internal static class SubSpellRecipes372Proof
{
    private const string EchoingOozePrefab = "DALFX_EchoingOoze_OverrideSpawn_Red:4fb0853065cebe941b41e7d30bcd37f7";
    private const string DeathKnightBuffPrefab = "ReuseFX_Necrotic_DeathKnight_BuffImpact_Small_Super:826a514f97c88fd47bc3fb4b526660d2";

    [GroupProof("subspell-recipes-37-2")]
    internal static void Run()
    {
        RemovedKeysStayOut();
        HeraldSpawns();
        PlaySummons();
        TriggerSummons();
        HandEntries();
        CardDraws();
        BuffImpacts();
        DamageCues();
        Console.WriteLine("PASS sub-spell recipes 37.2: every admitted key fires from its real block; four unfireable keys stay out");
    }

    private static void Verify(bool condition, string message) => Core2026Proof.Check(condition, "SubSpell 37.2: " + message);

    private static void RemovedKeysStayOut()
    {
        var recipes = (System.Collections.IDictionary)typeof(SubSpellRecipes)
            .GetField("Recipes", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
        string[] removed = { "CATA_471", "CATA_301", "BE_287", "EDR_810t" };
        var present = new HashSet<string>();
        foreach (var key in recipes.Keys) present.Add(((ValueTuple<string, BlockType, int, int, int, VisualPhase>)key).Item1);
        Verify(removed.All(id => !present.Contains(id)), "unfireable 37.2 recipes stay removed: " + string.Join(",", removed.Where(present.Contains)));
    }

    // CATAFX_Herald_OverrideSpawn: the four cards whose Herald resolution summons the Soldier in their own POWER block.
    // A Shaman opponent guarantees branch (a) or (c) always finds a Soldier class for neutral cards.
    private static void HeraldSpawns()
    {
        foreach (string card in new[] { "CATA_497", "CATA_561", "CATA_722", "CATA_780" })
        {
            var g = New(PlayableClass(card), opponent: CardClass.SHAMAN); var p = g.Player1;
            Play(g, p, card);
            Verify(p.BoardZone.Any(m => HeraldRules.IsSoldier(m.Card)), card + " resolves its Herald Soldier");
            Cue(g, card, "CATAFX_Herald_OverrideSpawn_Super:743ad9355a1776f448601d9b65586c95");
        }
    }

    private static void PlaySummons()
    {
        var g = New(Cards.FromId("EDR_810").Class); var p = g.Player1;
        Play(g, p, "EDR_810");
        Cue(g, "EDR_810", EchoingOozePrefab);

        g = New(Cards.FromId("EDR_814").Class); p = g.Player1;
        var victim = Summon(p.Opponent, "CS2_182");
        Play(g, p, "EDR_814", victim);
        Cue(g, "EDR_814", EchoingOozePrefab);

        foreach (var (card, prefab) in new[] {
            ("CATA_465", "ReuseFX_Necrotic_DeathKnight_OverrideSpawn_FromGround_Super:18936aca8a333214ba05320a8816a173"),
            ("CORE_RLK_118", "ReuseFX_Necrotic_DeathKnight_OverrideSpawn_FromGround_Super_Random:42069975192ed4a4fb2d84d4925509b7")
        })
        {
            g = New(card, corpses: true); p = g.Player1;
            Play(g, p, card);
            Cue(g, card, prefab);
        }

        // JAIL_451's funded copy summons inside its still-open DecisionSpell POWER block after the pick.
        g = New(CardClass.DEATHKNIGHT, corpses: true); p = g.Player1;
        CorpseRules.Gain(p, 5);
        Play(g, p, "JAIL_451");
        Verify(p.Choice != null, "JAIL_451 waits for its Discover pick");
        PlayerDecisionProof.Answer(g, p.Choice.Choices[0]);
        Verify(p.BoardZone.Any(m => m.Card.Cost == 5), "JAIL_451 summons the chosen 5-Cost copy");
        Cue(g, "JAIL_451", EchoingOozePrefab);
    }

    // JAIL_440's Ghouls rise in its TAKE_DAMAGE TRIGGER block, not its play POWER block.
    private static void TriggerSummons()
    {
        var g = New("JAIL_440"); var p = g.Player1;
        var tower = (Minion)Play(g, p, "JAIL_440");
        tower.TakeDamage(p.Opponent.Hero, 1);
        g.DeathProcessingAndAuraUpdate();
        Verify(p.BoardZone.Count(m => m.Card.Id == "HERO_11bpt") == 2, "JAIL_440 summons its two Ghouls");
        Cue(g, "JAIL_440", "ReuseFX_Generic_OverrideSpawn_Hop_Super:0b5c0fba1e5808f4481267e5a53279bf", BlockType.TRIGGER);
    }

    // SpawnToHand cues: battlecry Create, Deathrattle Create in a DEATHRATTLE-keyed TRIGGER block, the Soldier's own
    // AFTER_SUMMON TRIGGER block, and the two DecisionSpell continuations (hero-power sub-option 0, spell sub-option -1).
    private static void HandEntries()
    {
        var g = New("JAIL_986"); var p = g.Player1;
        Play(g, p, "JAIL_986");
        Verify(p.HandZone.Count > 0, "JAIL_986 forges a spell into hand");
        Cue(g, "JAIL_986", "ReuseFX_Arcane_SpawnToHand_Book_Super:8f581f7ccd7bcc640b9b3884a7f24eec");

        g = New("JAIL_460"); p = g.Player1;
        var confection = Summon(p, "JAIL_460");
        Kill(g, confection);
        Verify(p.HandZone.Any(c => c.Card.Type == CardType.WEAPON), "JAIL_460 draws a weapon on death");
        Cue(g, "JAIL_460", "ReuseFX_Generic_SpawnToHand_NoFX_Super:c61f30a3c08282d43ad7008c180d9e4c",
            BlockType.TRIGGER, keyword: (int)GameTag.DEATHRATTLE);

        g = New(CardClass.DEATHKNIGHT); p = g.Player1;
        Summon(p, "CATA_780t");
        Verify(p.HandZone.Count > 0, "Soldier of Onyxia stocks a Herald minion on arrival");
        Cue(g, "CATA_780t", "ReuseFX_Shadow_SpawnToHand_Super:a9d757d1dd2445340b973453f552679a", BlockType.TRIGGER);

        g = New("CATA_464"); p = g.Player1;
        var experiment = Summon(p, "CATA_464");
        Kill(g, experiment);
        Verify(p.HandZone.Any(c => c.Card.Id == "CATA_464t"), "Blackwing Experiment dies into its Breath");
        Cue(g, "CATA_464", "ReuseFX_Frost_DeathKnight_SpawnToHand_Super:413b47febba1e9243b77f96fab87f0f9",
            BlockType.TRIGGER, keyword: (int)GameTag.DEATHRATTLE);

        // EDR_449p: the after-choice continuation re-opens the hero power's POWER block with index 0.
        g = New(CardClass.PRIEST); p = g.Player1;
        p.Hero.HeroPower = (HeroPower)Entity.FromCard(p, Cards.FromId("EDR_449p"));
        p.UsedMana = 0;
        Verify(g.Process(HeroPowerTask.Any(p)), "EDR_449p activation accepted");
        Verify(p.Choice != null, "EDR_449p waits for its pick");
        PlayerDecisionProof.Answer(g, p.Choice.Choices[0]);
        Verify(p.HandZone.Count > 0, "EDR_449p grants the chosen minion");
        Cue(g, "EDR_449p", "ReuseFX_Holy_SpawnToHand_Super_HeroPower:451c7a431e622c048915917a1848f0ef", subOption: 0);

        // TLC_435: the chosen rune enters hand through the still-open DecisionSpell POWER block (sub-option -1).
        g = New(CardClass.DEATHKNIGHT); p = g.Player1;
        Play(g, p, "TLC_435");
        Verify(p.Choice != null, "TLC_435 waits for its pick");
        PlayerDecisionProof.Answer(g, p.Choice.Choices[0]);
        Verify(p.HandZone.Any(c => c.Card.Type == CardType.SPELL || c.Card.Type == CardType.MINION), "TLC_435 hands the chosen rune");
        Cue(g, "TLC_435", "ReuseFX_Frost_DeathKnight_BuffImpact_CardDraw_Super:2084d102cd356b04ca792130b749cc21");
    }

    private static void CardDraws()
    {
        var g = New(CardClass.DEATHKNIGHT); var p = g.Player1;
        Summon(p, "CORE_RLK_121");
        var ghoul = Summon(p, "HERO_11bpt");
        int hand = p.HandZone.Count;
        Kill(g, ghoul);
        Verify(p.HandZone.Count == hand + 1, "Acolyte of Death draws on the friendly undead death");
        Cue(g, "CORE_RLK_121", "ReuseFX_Necrotic_DeathKnight_BuffImpact_CardDraw_Super:b0fa1a09507a2a9418b972e342434875", BlockType.TRIGGER);
    }

    private static void BuffImpacts()
    {
        // CATA_467: the weapon's AFTER_ATTACK trigger enchants a random friendly minion in its TRIGGER block.
        var g = New("CATA_467"); var p = g.Player1;
        Summon(p, "CS2_182");
        Play(g, p, "CATA_467");
        Verify(g.Process(p.Options().Single(t => t.PlayerTaskType == PlayerTaskType.HERO_ATTACK && t.Target == p.Opponent.Hero)),
            "CATA_467 hero attack accepted");
        Cue(g, "CATA_467", DeathKnightBuffPrefab, BlockType.TRIGGER);

        // RLK_707 enchants every friendly minion in its own POWER block.
        g = New(CardClass.DEATHKNIGHT, corpses: true); p = g.Player1;
        Summon(p, "HERO_11bpt");
        Play(g, p, "RLK_707");
        Cue(g, "RLK_707", DeathKnightBuffPrefab);

        // RLK_958 enchants its targeted friendly undead in its own POWER block.
        g = New(CardClass.DEATHKNIGHT, corpses: true); p = g.Player1;
        var buffed = Summon(p, "HERO_11bpt");
        Play(g, p, "RLK_958", buffed);
        Cue(g, "RLK_958", DeathKnightBuffPrefab);
    }

    private static void DamageCues()
    {
        // BE_283's corpse-funded full-board waves play the area pulse in its POWER block.
        var g = New(CardClass.DEATHKNIGHT, corpses: true); var p = g.Player1;
        CorpseRules.Gain(p, 4);
        Summon(p.Opponent, "CS2_182");
        Summon(p.Opponent, "CS2_182");
        Play(g, p, "BE_283");
        Verify(p.Opponent.BoardZone.All(m => m.Damage == 4), "BE_283 four corpse-funded waves each hit every enemy minion");
        Cue(g, "BE_283", "ReuseFX_Blood_AE_CorpseExplosion_Fullboard_Super:ffabaeb59c5e9d94e94c06c0cb3af31c");

        // RLK_706e3's end-of-turn missile fires from the enchantment's TURN_END TRIGGER block.
        g = New(CardClass.DEATHKNIGHT); p = g.Player1;
        Play(g, p, "CORE_RLK_706");
        End(g);
        Verify(p.Opponent.Hero.Damage >= 3, "Alexandros Mograine's enchantment hits the enemy hero");
        Cue(g, "RLK_706e3", "RLKFX_AlexandrosMograine_EndOfTurn_Super:4cd7b03423057614981460913e10e20b", BlockType.TRIGGER);
    }

    private static void Cue(Game g, string card, string prefab, BlockType block = BlockType.POWER,
        int subOption = -1, int keyword = 0)
    {
        var blocks = new Stack<PowerHistoryBlockStart>();
        var fired = new HashSet<string>();
        foreach (var entry in g.PowerHistory.Full)
        {
            if (entry is PowerHistoryBlockStart start)
                blocks.Push(start);
            else if (entry is PowerHistoryBlockEnd)
                blocks.Pop();
            else if (entry is PowerHistorySubSpellStart cue && blocks.TryPeek(out var current)
                && current.BlockType == block && current.EffectIndex.GetValueOrDefault() == 0
                && current.Index == subOption && current.TriggerKeyword.GetValueOrDefault() == keyword)
            {
                string effectCard = string.IsNullOrEmpty(current.EffectCardId)
                    ? g.IdEntityDic[current.Source].Card.Id : current.EffectCardId;
                if (effectCard == card) fired.Add(cue.SpellPrefabGuid);
            }
        }
        Verify(fired.Contains(prefab), $"{card} fired {prefab} inside its {block} block"
            + $" (seen in matching blocks: {(fired.Count == 0 ? "none" : string.Join(",", fired))})");
    }

    private static Game New(CardClass cls, bool corpses = false, CardClass opponent = CardClass.MAGE)
    {
        var game = new Game(new GameConfig { RandomSeed = 7, StartPlayer = 1, Shuffle = false,
            SkipMulligan = true, History = true, Logging = false, EnableCorpses = corpses,
            Player1HeroClass = cls, Player2HeroClass = opponent,
            Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList(),
            Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList() });
        game.StartGame();
        foreach (var player in new[] { game.Player1, game.Player2 })
        {
            foreach (var card in player.HandZone.ToArray()) player.SetasideZone.Add(player.HandZone.Remove(card));
            player.BaseMana = 10;
        }
        return game;
    }

    private static Game New(string cardId, bool corpses = false) => New(PlayableClass(cardId), corpses);

    private static CardClass PlayableClass(string cardId)
    {
        var cls = Cards.FromId(cardId).Class;
        return cls == CardClass.NEUTRAL || cls == CardClass.INVALID ? CardClass.SHAMAN : cls;
    }
}
