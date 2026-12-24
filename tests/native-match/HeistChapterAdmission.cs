using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using EngineGame = SabberStoneCore.Model.Game;

internal static partial class Program
{
    private static void HeistChapterAdmission()
    {
        int before = admissionResults.Count;
        foreach (string twist in new[] { "DALA_829", "DALA_832", "DALA_833", "DALA_831" })
            HeistTwistAdmission(twist);
        foreach (string power in new[] { "DALA_BOSS_43p", "DALA_BOSS_48p", "DALA_BOSS_30p", "DALA_BOSS_67p",
            "DALA_BOSS_60p", "DALA_BOSS_60px", "DALA_BOSS_69p", "DALA_BOSS_69px" })
            HeistTwistAdmission(power == "DALA_BOSS_48p" ? "DALA_832" : power == "DALA_BOSS_30p" ? "DALA_831" : "DALA_830", power);
        for (int quest = 1; quest <= 5; quest++)
            foreach (int seat in new[] { 1, 2 }) BolanAdmission("DALA_BOSS_75e" + quest, seat);
        HeistTavernAdmission("DALA_BOSS_99h");
        HeistTavernAdmission("DALA_BOSS_98h");
        HeistTavernDiscountRoundTrip();
        HeistFinalistAdmission();
        var fixtures = admissionResults.Skip(before).ToArray();
        Check(fixtures.Any(fixture => fixture.Seat == 1) && fixtures.Any(fixture => fixture.Seat == 2),
            "Heist admission requires non-empty captures from both seats.");
        Check(fixtures.All(fixture => fixture.Faults.Count == 0), "All Heist fixtures pass native admission.");
        Console.WriteLine($"PASS Heist admission: {fixtures.Length} fixtures, both seats, R1-R7.");
    }

    private static void HeistTwistAdmission(string twist, string power = null)
    {
        string id = power ?? twist;
        foreach (int seat in new[] { 1, 2 })
        {
            var setup = new EncounterSpec { PreOpeningSetup = game => StartOfGameRules.AddLoadout(game.Player1, new[] { twist }) };
            if (power == "DALA_BOSS_43p") setup.NpcHeroPower = power;
            else if (seat == 1) setup.PlayerHeroPower = power;
            else setup.NpcHeroPower = power;
            if (power == "DALA_BOSS_30p")
            {
                if (seat == 1) setup.PlayerHero = "DALA_BOSS_30h";
                else setup.NpcHero = "DALA_BOSS_30h";
            }
            var (match, capture) = HeistAdmissionMatch(setup, seat);
            if (power == null && twist == "DALA_832")
            {
                // A zero- or one-cost prisoner can already have emerged by the opening options.
                for (int seed = 1338; seed < 1370 && !match.Game.CurrentPlayer.BoardZone.Any(m => m.Card.Id == "DALA_832t"); seed++)
                    (match, capture) = HeistAdmissionMatch(setup, seat, seed);
            }
            var actor = match.Game.CurrentPlayer;
            if (power != null) HeistBossPowerPackets(match, capture, actor, power);
            else if (twist == "DALA_829")
            {
                var cache = match.Game.Player2.BoardZone.Single();
                Check(cache.Card.Id == "DALA_829t" && HeistVisible(capture, cache.Id, cache.Card.Id), "bank creates a public enemy Cache");
                var before = new[] { match.Game.Player1, match.Game.Player2 }.Select(p => p.HandZone.Count(c => c.Card.Id == "GAME_005")).ToArray();
                HeistPlaySpell(match, capture, actor, "CS2_029", cache);
                Check(new[] { match.Game.Player1, match.Game.Player2 }.Select((p, i) => p.HandZone.Count(c => c.Card.Id == "GAME_005") == before[i] + 2).All(v => v)
                    && History(capture, 0).Any(h => h.HasPowerStart && h.PowerStart.Source == cache.Id), "Cache Deathrattle sends two Coins to each hand");
            }
            else if (twist == "DALA_832")
            {
                var prison = actor.BoardZone.Single(m => m.Card.Id == "DALA_832t");
                Check(prison[GameTag.ALTERNATE_MOUSE_OVER_CARD] > 0 && prison[GameTag.CREATOR] != 0, "Prison binds its occupant.");
                string prisoner = Cards.FromAssetId(prison[GameTag.ALTERNATE_MOUSE_OVER_CARD]).Id;
                Check(HeistVisible(capture, prison.Id, "DALA_832t"), "prison is a public encounter summon");
                for (int turns = 0; match.Game.IdEntityDic[prison.Id].Card.Id == "DALA_832t" && turns < 32; turns++)
                    Check(match.Game.Process(EndTurnTask.Any(match.Game.CurrentPlayer)), "advance the prison timer");
                FlushFieldHistory(match);
                Check(match.Game.IdEntityDic[prison.Id].Card.Id == prisoner && History(capture, 0).Any(e => e.HasChangeEntity &&
                    e.ChangeEntity.Entity == prison.Id && e.ChangeEntity.Name == prisoner), "the same prison actor reveals the freed minion");
            }
            else if (twist == "DALA_833")
            {
                var carts = match.Game.Player1.BoardZone.Concat(match.Game.Player2.BoardZone).ToArray();
                Check(carts.Length == 6 && carts.Count(m => m.Controller == actor) == 3 &&
                    carts.All(m => m[GameTag.UNTOUCHABLE] != 0 && HeistVisible(capture, m.Id, m.Card.Id)), "both sides have three public dormant carts");
                for (int i = 0; i < 4; i++) LeaveBoardSummon(match, actor, "CS2_182");
                Check(actor.BoardZone.IsFull && actor.BoardZone.Count(m => m.Card.Id == "CS2_182") == 4, "the fourth minion fills the side");
            }
            else
            {
                var egg = (Minion)Generic.DrawCard(actor, Cards.FromId("FP1_007"));
                Check(egg.AttackDamage == 2 && egg.Health == 0 && egg.Zone == actor.HandZone, "Stench swaps the egg in hand");
                HeistPlay(match, capture, actor, egg);
                FlushFieldHistory(match);
                var hatchling = actor.BoardZone.Single(m => m.Card.Id == "FP1_007t");
                Check(egg.Zone == actor.GraveyardZone && HeistVisible(capture, hatchling.Id, hatchling.Card.Id), "one visible Nerubian hatches");
            }
            FlushFieldHistory(match);
            AdmitHeist("dalaran-chapter", id, seat, capture, match);
        }
    }

    private static (NativeMatch, Capture) HeistAdmissionMatch(EncounterSpec spec, int first, int seed = 1337)
    {
        var fallback = Enumerable.Repeat("CS2_182", 30).ToArray();
        var game = new EngineGame(new GameConfig {
            Player1HeroClass = CardClass.MAGE, Player2HeroClass = CardClass.MAGE,
            Player1HeroCard = spec.PlayerHero == null ? null : Cards.FromId(spec.PlayerHero),
            Player2HeroCard = spec.NpcHero == null ? null : Cards.FromId(spec.NpcHero),
            Player1HeroPower = spec.PlayerHeroPower == null ? null : Cards.FromId(spec.PlayerHeroPower),
            Player2HeroPower = spec.NpcHeroPower == null ? null : Cards.FromId(spec.NpcHeroPower),
            Player1Deck = (spec.PlayerDeck ?? fallback).Select(Cards.FromId).ToList(),
            Player2Deck = (spec.NpcDeck ?? fallback).Select(Cards.FromId).ToList(),
            Player1StartingHealth = spec.PlayerStartingHealth, Player2StartingHealth = spec.NpcStartingHealth,
            Player2StartingMana = spec.NpcStartingMana, Player2SkipOpeningDraws = spec.NpcHasNoDeck,
            Player1RunSlotIds = spec.PlayerDeckSlotIds?.ToArray(), Player1RunLastSlot = spec.PlayerRunLastSlot,
            PreOpeningSetup = spec.PreOpeningSetup, SkipCoin = true, FillDecks = false,
            RandomSeed = seed, StartPlayer = spec.ForceFirstPlayer ? spec.FirstPlayer.Value : first,
            ForceFirstPlayer = true, History = true, Shuffle = false, SkipMulligan = true, PoolFormat = GenerationFormat.Wild,
        });
        var capture = new Capture();
        var match = new NativeMatch(capture.Send) { Encounter = spec };
        typeof(NativeMatch).GetProperty(nameof(NativeMatch.Game)).SetValue(match, game);
        FlushFieldHistory(match);
        game.StartGame();
        if (!spec.SkipMulligan) game.CurrentPlayer.BaseMana = 10;
        FlushFieldHistory(match);
        return (match, capture);
    }

    private static void BolanAdmission(string id, int first)
    {
        var setup = new EncounterSpec { MissionId = 3332, NpcHero = "DALA_BOSS_75h", NpcHeroPower = "DALA_BOSS_75p",
            NpcDeck = Array.Empty<string>(), NpcHasNoDeck = true,
            PreOpeningSetup = game => StartOfGameRules.AddLoadout(game.Player1, new[] { "DALA_830" }) };
        for (int seed = 1; seed <= 64; seed++)
        {
            var (match, capture) = HeistAdmissionMatch(setup, first, seed);
            var boss = match.Game.Player2;
            Check(boss.Hero.IsImmune && HeistVisible(capture, boss.Hero.Id, boss.Hero.Card.Id), "Bolan's native hero appears");
            if (first == 1) Check(match.Game.Process(EndTurnTask.Any(match.Game.Player1)), "Bolan's turn starts");
            boss.BaseMana = 10;
            FlushFieldHistory(match);
            Check(match.Game.Process(HeroPowerTask.Any(boss)), "Bolan offers a quest");
            FlushFieldHistory(match);
            var quest = boss.Hero.AppliedEnchantments.Single(e => e.Card.Id.StartsWith("DALA_BOSS_75e"));
            if (id.StartsWith("DALA_BOSS_75e") && quest.Card.Id != id) continue;
            Check(HeistVisible(capture, quest.Id, quest.Card.Id) && quest[GameTag.TAG_SCRIPT_DATA_NUM_2] > 0
                && History(capture, 0).Any(h => h.HasPowerStart && h.PowerStart.Source == boss.Hero.HeroPower.Id),
                "hero power and its attached quest reach the client");
            if (quest.Card.Id == "DALA_BOSS_75e5")
            {
                Check(boss.BoardZone.Any(m => m.Card.Id == "NEW1_040t" && HeistVisible(capture, m.Id, m.Card.Id)),
                    "the gnoll appears when the Hogger quest is assigned");
                Check(match.Game.Process(EndTurnTask.Any(boss)) && match.Game.Process(EndTurnTask.Any(boss.Opponent)),
                    "the next Bolan turn starts");
                FlushFieldHistory(match);
            }
            var summons = boss.BoardZone.Concat(match.Game.Player1.BoardZone).Where(m => m.AppliedEnchantments?.Any(e => e.Card == quest.Card) == true).ToArray();
            Check(summons.Length > 0 && summons.All(m => HeistVisible(capture, m.Id, m.Card.Id)), "quest targets appear on their boards");
            AdmitHeist("dalaran-bolan-quest", id, first, capture, match);
            return;
        }
        throw new InvalidOperationException("No Heroic Bolan encounter granted " + id);
    }

    private static bool HeistVisible(Capture capture, int entity, string card) =>
        History(capture, 0).Any(e => SnapshotEntity(e) == entity && SnapshotName(e) == card);

    private static void HeistPlaySpell(NativeMatch match, Capture capture, Controller actor, string cardId, ICharacter target)
    {
        var spell = Generic.DrawCard(actor, Cards.FromId(cardId));
        HeistPlay(match, capture, actor, spell, target);
        FlushFieldHistory(match);
    }

    private static void HeistBossPowerPackets(NativeMatch match, Capture capture, Controller actor, string power)
    {
        if (power == "DALA_BOSS_43p")
        {
            var human = match.Game.Player1;
            if (match.Game.CurrentPlayer != human) Check(match.Game.Process(EndTurnTask.Any(actor)), "complete Norroa's first turn");
            match.PlayerTurnTimerEnabled = true;
            match.NativeHumanInputReady = () => true;
            match.TickTurnTimer(0);
            match.TickTurnTimer(5000);
            Check(human.Opponent.TimeOut == 75 && human.TimeOut == 30 &&
                capture.Last<PegasusGame.TurnTimer>(9).Seconds == 20 &&
                History(capture, 0).Any(e => e.HasTagChange && e.TagChange.Entity == human.Id &&
                    e.TagChange.Tag == (int)GameTag.TIMEOUT && e.TagChange.Value == 30), "Norroa publishes the other seat's shortened timer");
            return;
        }
        var hp = actor.Hero.HeroPower;
        if (power == "DALA_BOSS_48p")
        {
            var chow = LeaveBoardSummon(match, actor.Opponent, "FP1_001");
            actor.Hero.Damage = 10;
            Check(match.Game.Process(HeroPowerTask.Any(actor, chow)), "banish an enemy Zombie Chow");
            FlushFieldHistory(match);
            Check(chow[GameTag.ZONE] == (int)SabberStoneCore.Enums.Zone.REMOVEDFROMGAME && actor.Hero.Damage == 10,
                "banishing a minion leaves its Deathrattle unspent");
            HeistPlaySpell(match, capture, actor, "DALA_BOSS_48t", null);
            var returned = actor.Opponent.BoardZone.Single(m => m.Card.Id == "FP1_001");
            Check(returned.Id != chow.Id && HeistVisible(capture, returned.Id, returned.Card.Id), "Void Shift summons a fresh actor on the original side");
            return;
        }
        Check(match.Game.Process(HeroPowerTask.Any(actor)), "activate " + power);
        FlushFieldHistory(match);
        Check(History(capture, 0).Any(e => e.HasPowerStart && e.PowerStart.Source == hp.Id), "hero power is the packet source");
        if (power == "DALA_BOSS_30p")
        {
            var rat = actor.BoardZone.Single(m => m.Card.Id == "DALA_BOSS_30t");
            Check(HeistVisible(capture, rat.Id, rat.Card.Id) && rat.Health == 10, "rat inherits swapped body");
            rat.Damage = 3;
            actor.Hero.Damage = actor.Hero.BaseHealth - 1;
            HeistPlaySpell(match, capture, actor, "CS2_008", actor.Hero);
            Check(actor.Hero.Health == 7 && !actor.BoardZone.Contains(rat), "rat leaves play when it succeeds the hero");
        }
        else if (power == "DALA_BOSS_67p")
        {
            Check(actor.HandZone.Any(p => p[GameTag.CREATOR] == hp.Id && p.Card.Type == CardType.SPELL), "Vargoth generates an Arcane spell");
        }
        else
        {
            if (power.StartsWith("DALA_BOSS_60"))
            {
                var elemental = actor.BoardZone.Single(m => m.Card.Id == "DALA_504");
                Check(HeistVisible(capture, elemental.Id, elemental.Card.Id), "Khadgar's elemental appears on the wire");
            }
            else Check(actor.Hero[GameTag.SPELLPOWER] == 1, "Kalec gains Spell Damage");
            int health = actor.Opponent.Hero.Health;
            HeistPlaySpell(match, capture, actor, "CS2_008", actor.Opponent.Hero);
            Check(actor.Opponent.Hero.Health == health - 2, "the hero power changes the next spell's damage");
        }
    }

    private static void HeistPlay(NativeMatch match, Capture capture, Controller actor, IPlayable card, ICharacter target = null)
    {
        FlushFieldHistory(match);
        if (actor == match.Game.Player1) SendCardOption(match, capture, card.Id, target?.Id ?? 0);
        else Check(match.Game.Process(PlayCardTask.Any(actor, card, target)), "cast " + card.Card.Id);
    }

    private static void AdmitHeist(string group, string id, int seat, Capture capture, NativeMatch match)
    {
        var packets = capture.HistorySnapshots().ToArray();
        Check(packets.Length > 0 && packets.Any(packet => packet.List.Count > 0), group + "/" + id + " sent no history");
        var faults = AdmitFixture(group, id, seat, packets, match.Game);
        Check(faults.All(fault => fault.Rule != "R7"), group + "/" + id + "/seat" + seat + " R7");
    }

    private static RunEngine HeistFixtureEngine(RunDifficulty difficulty = RunDifficulty.Normal)
    {
        NpcWorldJson.Parser ??= EmbeddedJson.Parse;
        using var reader = new System.IO.StreamReader(typeof(Program).Assembly.GetManifestResourceStream("SoloStone.Runs.dalaran-heist-v1.json"));
        var definition = RunDefinition.Parse(reader.ReadToEnd());
        return new RunEngine(RunAdmission.Evaluate(definition, id => Cards.TryFromId(id, out var card) && card.Implemented,
            id => Cards.TryFromId(id, out _)), difficulty: difficulty);
    }

    private static void HeistTavernAdmission(string id)
    {
        var engine = HeistFixtureEngine();
        var definition = engine.Definition;
        var chapter = definition.Chapters[0];
        // Three wins enter the scheduled tavern. A Mech deck and the seeded rare roll select Bartendotron.
        long seed = Enumerable.Range(1, 1000).First(value =>
            (new Random(StableSeed.Derive(value, 4, 0x54415645)).Next(20) == 0) == (id == "DALA_BOSS_98h"));
        var loadout = new RunLoadout {
            HeroId = "DALA_Rakanishu", Deck = Enumerable.Repeat("GVG_085", 10).ToArray()
        };
        var run = engine.Start("MAGE", loadout.HeroId, seed, chapterId: chapter.Id, loadout: loadout);
        for (int level = 1; level <= 3; level++)
        {
            engine.ResolveFight(run, RunFightResult.Won);
            while (run.Offer != null) engine.Choose(run, 0);
        }
        var tavern = engine.NextEncounter(run);
        Check(tavern.Kind == RunEncounterKind.Tavern && tavern.Boss.Hero == id, "The run selected " + id);
        // Tavern always starts with the human. Exercise recruitment and exits for both host variants.
        var (match, capture) = HeistAdmissionMatch(tavern.ToSpec(definition), 1);
        var human = match.Game.Player1;
        var host = match.Game.Player2;
        Check(match.Game.CurrentPlayer == human && human.BaseMana == 2 && human.HandZone.Count == 5
            && human.HeroPowerDisabled && host.HeroPowerDisabled && HeistVisible(capture, host.Hero.Id, id),
            $"{id} friendly opening (first={match.Game.CurrentPlayer?.PlayerId}, mana={human.BaseMana}, hand={human.HandZone.Count}, " +
            $"powers disabled={human.HeroPowerDisabled}/{host.HeroPowerDisabled}, host visible={HeistVisible(capture, host.Hero.Id, id)})");
        Check(host.BoardZone.Count == 4 && host.BoardZone.All(minion => HeistVisible(capture, minion.Id, minion.Card.Id)
            && (id != "DALA_BOSS_98h" || minion.IsRace(Race.MECHANICAL))), "four recruitment offers arrive as public actors");
        HeistPlaySpell(match, capture, human, "DALA_901", host.BoardZone.First());
        Check(RunDeckRules.EditsOf(human).Any(edit => edit.Kind == RunDeckRules.EditKind.AddCard), "Recruit records a run slot.");
        Check(match.Game.Process(EndTurnTask.Any(human)), "leave the tavern");
        FlushFieldHistory(match);
        Check(human.PlayState == PlayState.WON && match.Game[GameTag.MISSION_EVENT] == 102, "express departure and win without fighting the host");
        AdmitHeist("dalaran-tavern", id, 1, capture, match);
    }

    private static void HeistTavernDiscountRoundTrip()
    {
        const string spell = "DALA_903", upgrade = "DALA_903e", target = "CS2_029";
        var definition = HeistFixtureEngine().Definition;
        bool Known(string id) => PinnedClientIds.Value.Contains(NativeMatch.TransportCardId(id));
        var admission = RunAdmission.Evaluate(definition,
            id => Known(id) && Cards.TryFromId(id, out var card) && card.Implemented, Known, RunClassCards.ClassCards);
        foreach (string id in new[] { upgrade, "DALA_905e", "DALA_906e", "DALA_908e", "DALA_913e", "DALA_914e", "DALA_907" })
            Check(admission.CanPlay(id), id + " passes the engine and pinned-client admission predicates");
        var engine = new RunEngine(admission);
        var deck = Enumerable.Repeat("CS2_231", 10).ToArray();
        deck[5] = target;
        var loadout = new RunLoadout { HeroId = "DALA_Rakanishu", Deck = deck };
        var run = engine.Start("MAGE", loadout.HeroId, 42, chapterId: definition.Chapters[0].Id, loadout: loadout);
        for (int level = 1; level <= 3; level++)
        {
            engine.ResolveFight(run, RunFightResult.Won);
            while (run.Offer != null) engine.Choose(run, 0);
        }
        // Isolate one eligible card and make its stable slot differ from its position in the deck tray.
        run.DeckSlots.RemoveAll(slot => slot.SlotId == 1 || slot.SlotId > deck.Length);
        var tavern = engine.NextEncounter(run);
        Check(tavern.Kind == RunEncounterKind.Tavern && tavern.Boss.Hero == "DALA_BOSS_99h", "enter Bob's Tavern");
        var (match, capture) = StartHeistUntil(tavern.ToSpec(definition),
            game => game.Player1.HandZone.Any(card => card.Card.Id == spell));
        var owner = match.Game.Player1;
        var card = owner.DeckZone.Single(card => card.Card.Id == target);
        int slotId = RunDeckRules.Slot(owner, card);
        var offer = owner.HandZone.Single(card => card.Card.Id == spell);
        int cursor = capture.Packets.Count;
        SendCardOption(match, capture, offer.Id, 0);
        var edit = RunDeckRules.EditsOf(owner).Single();
        Check(edit == (RunDeckRules.EditKind.AddEnchantment, slotId, Cards.FromId(upgrade)) && card.Cost == 0,
            "Take a Chance upgrades the positive-cost deck card instead of a Wisp");
        var reveal = History(capture, cursor);
        Check(reveal.Any(row => row.HasPowerStart && row.PowerStart.Source == offer.Id
                && row.PowerStart.Target == card.Id && (int)row.PowerStart.Type == (int)BlockType.REVEAL_CARD)
            && reveal.Any(row => SnapshotEntity(row) == card.Id && SnapshotName(row) == target
                && row.HasShowEntity && row.ShowEntity.Tags.Any(tag => tag.Name == (int)GameTag.COST && tag.Value == 0))
            && reveal.Any(row => row.HasHideEntity && row.HideEntity.Entity == card.Id),
            "the tavern play reveals the discounted card, then hides it again");
        Check(match.Game.Process(EndTurnTask.Any(owner)) && owner.PlayState == PlayState.WON, "leave Bob's Tavern");
        FlushFieldHistory(match);
        AdmitHeist("dalaran-tavern-upgrade", spell, 1, capture, match);

        engine.ResolveFight(run, RunFightResult.Won, edits: new[] {
            new RunDeckEdit { Kind = RunDeckEditKind.Enchant, SlotId = edit.Slot, CardId = edit.Card.Id }
        });
        var slots = run.VisibleSlots.ToList();
        int position = slots.FindIndex(slot => slot.SlotId == slotId) + 1;
        var save = RunSaveData.Project(definition, run, null, tavern.PlayerHealth, id => Cards.FromId(id).AssetId,
            _ => (int)CardClass.MAGE, id => Cards.FromId(id).Health);
        Check(position != slotId && slots[position - 1].EnchantmentIds.SequenceEqual(new[] { upgrade })
            && save[RunSaveData.EnchantSlots].SequenceEqual(new long[] { position })
            && save[RunSaveData.Enchantments].SequenceEqual(new long[] { Cards.FromId(upgrade).AssetId }),
            "settlement stores the upgrade by slot and projects its one-based deck position");

        var boss = engine.NextEncounter(run);
        Check(boss.Kind != RunEncounterKind.Tavern, "the next run encounter is a boss fight");
        var (next, nextCapture) = StartHeistUntil(boss.ToSpec(definition), game =>
            game.Player1.Choice != null && game.Player1.HandZone.Any(c => RunDeckRules.Slot(game.Player1, c) == slotId));
        var nextOwner = next.Game.Player1;
        var upgraded = nextOwner.HandZone.Single(c => RunDeckRules.Slot(nextOwner, c) == slotId);
        Check(upgraded.Card.Id == RunEncounterSpec.CurrentPrinting(target) && upgraded.Cost == 0,
            "boss setup attaches the upgrade to the correct opening card after shuffle");
        var opening = nextCapture.Last<PegasusGame.EntityChoices>(17);
        cursor = nextCapture.Packets.Count;
        next.SendChoices(opening.Id, opening.Entities.Where(id => id != upgraded.Id).ToList());
        if (upgraded.Zone == nextOwner.DeckZone)
        {
            Check(Generic.Draw(nextOwner, upgraded) == upgraded, "redraw the same physical run card after mulligan");
            FlushFieldHistory(next);
        }
        Check(upgraded.Zone == nextOwner.HandZone && upgraded.Cost == 0
            && upgraded.AppliedEnchantments.Any(attachment => attachment.Card.Id == upgrade),
            "the discounted card and its enchantment survive mulligan and redraw");
        Check(History(nextCapture, cursor).Any(row => row.HasShowEntity && SnapshotEntity(row) == upgraded.Id
                && SnapshotName(row) == NativeMatch.TransportCardId(upgraded.Card.Id)
                && row.ShowEntity.Tags.Any(tag => tag.Name == (int)GameTag.COST && tag.Value == 0)),
            "the drawn card's native SHOW_ENTITY carries COST=0");
        nextCapture.SerializeAll();
    }

    private static (NativeMatch, Capture) StartHeistUntil(EncounterSpec spec, Func<EngineGame, bool> condition)
    {
        for (int seed = 1; seed <= 32; seed++)
        {
            var capture = new Capture();
            var match = new NativeMatch(capture.Send, "mage", "warrior", seed) { Encounter = spec };
            match.Start();
            if (condition(match.Game)) return (match, capture);
        }
        throw new InvalidOperationException("No seeded Heist opening matched the fixture.");
    }

    private static void HeistFinalistAdmission()
    {
        var finalists = new[] { "DALA_BOSS_43h", "DALA_BOSS_67h", "DALA_BOSS_69h", "DALA_BOSS_60h" };
        foreach (var difficulty in new[] { RunDifficulty.Normal, RunDifficulty.Heroic })
        {
            var engine = HeistFixtureEngine(difficulty);
            var definition = engine.Definition;
            var run = engine.Start("MAGE", "DALA_Rakanishu", 113, chapterId: definition.Chapters[4].Id);
            for (int stage = 1; stage <= 12; stage++)
            {
                var encounter = engine.NextEncounter(run);
                if (stage >= 9)
                {
                    Check(encounter.Twist == "DALA_830" && encounter.Boss.Hero == finalists[stage - 9], "Finale stage " + stage);
                    foreach (int seat in new[] { 1, 2 })
                    {
                        var (match, capture) = HeistAdmissionMatch(encounter.ToSpec(definition), seat);
                        var boss = match.Game.Player2.Hero;
                        Check(boss.Health == encounter.BossHealth && HeistVisible(capture, boss.Id, encounter.Boss.Hero), "The finalist appears.");
                        AdmitHeist("dalaran-finalist-" + difficulty, encounter.Boss.Hero, seat, capture, match);
                    }
                }
                engine.ResolveFight(run, RunFightResult.Won);
                while (run.Offer != null) engine.Choose(run, 0);
                if (run.PendingTavernId != null) engine.ResolveFight(run, RunFightResult.Won);
            }
            Check(run.Status == RunStatus.Won, "The finale ends after 12 bosses.");
        }
    }
}
