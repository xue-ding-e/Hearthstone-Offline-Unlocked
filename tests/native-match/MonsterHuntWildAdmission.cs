using System;
using System.Collections.Generic;
using System.Linq;
using PegasusGame;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.RandomPools;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class Program
{
    private static void MonsterHuntWildAdmission(string onlyCard)
    {
        if (onlyCard == null || onlyCard == "EX1_617") MonsterHuntDeadlyShotAdmission();
        if (onlyCard == null || onlyCard == "TIME_600") MonsterHuntPreciseShotAdmission();
        if (onlyCard == null || onlyCard == "NEW1_004") MonsterHuntVanishAdmission();
        if (onlyCard == null || onlyCard == "AT_035") MonsterHuntAmbushAdmission();
        if (onlyCard == null || onlyCard == "GVG_035") MonsterHuntMalorneAdmission();
        if (onlyCard == null || onlyCard is "GIL_578" or "GIL_620" or "GILA_827" or "LOOT_170")
            MonsterHuntFilteredDrawAdmission();
        if (onlyCard == null || onlyCard is "LOOT_412" or "ICC_235") MonsterHuntCopyEntryAdmission();
        if (onlyCard == null || onlyCard is "CFM_026" or "GIL_202") MonsterHuntHandBuffAdmission();
        if (onlyCard == null || onlyCard == "GIL_614") MonsterHuntVoodooDollAdmission();
        if (onlyCard == null || onlyCard == "ICC_314t1") MonsterHuntFrostmourneAdmission();
        if (onlyCard == null || onlyCard is "GILA_413" or "GILA_509" or "GILA_907") MonsterHuntTreasureCombatAdmission();
        if (onlyCard == null || onlyCard == "GILA_604") MonsterHuntExtraPowderAdmission();
        if (onlyCard == null || onlyCard == "CFM_690") MonsterHuntJadeShurikenAdmission();
        if (onlyCard == null || onlyCard is "GIL_116" or "ICC_204") MonsterHuntSecretPlacementAdmission();
        if (onlyCard == null || onlyCard is "GIL_145" or "GIL_665") MonsterHuntEchoAdmission();
        if (onlyCard == null || onlyCard == "ICC_415") MonsterHuntTrackerAdmission();
        if (onlyCard == null || onlyCard is "EX1_320" or "EX1_596" or "EX1_607" or "KAR_076") MonsterHuntSpellDamageAdmission();
        if (onlyCard == null || onlyCard is "BRM_022" or "BRM_022t") MonsterHuntDragonEggAdmission();
        if (onlyCard == null || onlyCard is "CS1_113" or "CFM_696") MonsterHuntControlTransferAdmission();
        if (onlyCard == null || onlyCard is "GIL_813" or "KAR_065" or "EX1_345" or "EX1_345t") MonsterHuntBoardCopyAdmission();
        if (onlyCard == null || onlyCard is "DS1_184" or "LOOT_389") MonsterHuntRecoveryAdmission();
        if (onlyCard == null || onlyCard is "GIL_125" or "GIL_683") MonsterHuntHatterAdmission();
        if (onlyCard == null || onlyCard is "ICC_314t4" or "EX1_586") MonsterHuntDeckCombatAdmission();
        if (onlyCard == null || onlyCard is "LOOT_537" or "LOOT_539") MonsterHuntSpellGenerationAdmission();
        if (onlyCard == null || onlyCard == "GIL_537") MonsterHuntArsenalAdmission();
        if (onlyCard == null || onlyCard == "LOOT_998k") MonsterHuntGoldenKoboldAdmission();
        if (onlyCard == null || onlyCard is "LOOT_415t1" or "LOOT_415t2") MonsterHuntSealAdmission();
        if (onlyCard == null || onlyCard == "KAR_095") MonsterHuntZoobotAdmission();
        foreach (string card in new[] { "BRM_030", "EX1_103" })
            if (onlyCard == null || onlyCard == card) MonsterHuntBattlecryAdmission(card);
    }

    [GroupProof("monster-hunt-dog-whistle", ProofKind.Native)]
    private static void DogWhistleReadiesNextTurn()
    {
        var encounter = new EncounterSpec {
            PlayerHero = "GILA_400h", PlayerStartingHealth = 15,
            PlayerDeck = Enumerable.Repeat("CS2_182", 15).ToArray(),
            PlayerBoard = new[] { "OG_313" },
            NpcHero = "GILA_BOSS_36h", NpcDeck = Enumerable.Repeat("CS2_120", 15).ToArray(),
            FirstPlayer = 1, MissionId = 2706, BoardId = 64
        };
        var capture = new Capture();
        var match = new NativeMatch(capture.Send, "warrior", "warrior", 4616535) {
            Encounter = encounter, DebugScenario = DebugScenario.Parse("humanMana=5")
        };
        match.Start();
        match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());
        var player = match.Game.Player1;
        int power = player.Hero.HeroPower.Id;
        SendCardOption(match, capture, power);
        Check(player.BoardZone.Single(card => card.Card.Id == "GILA_400t").AttackDamage == 2,
            "Addled Grizzly buffs the Bloodhound from Dog Whistle");
        var after = capture.Last<AllOptions>(14);
        Check(!after.Options.Any(option => option.MainOption?.Id == power), "Dog Whistle is spent for this turn");
        Check(!match.HasPublishedHumanOption(power), "report sees spent Dog Whistle absent from the published options");

        Check(match.Game.Process(EndTurnTask.Any(player)) && match.Game.Process(EndTurnTask.Any(player.Opponent)),
            "both turns pass");
        FlushFieldHistory(match);
        Invoke0(match, "SendHumanOptions");
        Check(capture.Last<AllOptions>(14).Options.Any(option => option.MainOption?.Id == power),
            "Dog Whistle is offered again on Shaw's next turn");
        Check(match.HasPublishedHumanOption(power), "report sees Dog Whistle in the refreshed published options");
        SendCardOption(match, capture, power);
        Check(player.BoardZone.Count(card => card.Card.Id == "GILA_400t") == 2,
            "a second native activation summons another Bloodhound");
        Console.WriteLine("PASS Dog Whistle refreshes across turns against Griselda");
    }

    private static void MonsterHuntZoobotAdmission()
    {
        var encounter = new EncounterSpec {
            PlayerHero = "GILA_500h3", PlayerStartingHealth = 30, PlayerDeck = Enumerable.Repeat("CS2_182", 15).ToArray(),
            PlayerBoard = new[] { "NEW1_023", "CS2_168", "GIL_681", "GILA_601" }, NpcHero = "GILA_BOSS_60h",
            NpcBoard = new[] { "CS2_120" }, NpcDeck = Enumerable.Repeat("CS2_120", 15).ToArray(),
            FirstPlayer = 1, MissionId = 2706, BoardId = 64
        };
        var capture = new Capture();
        var match = new NativeMatch(capture.Send, "warrior", "warrior", 4242) {
            Encounter = encounter,
            DebugScenario = DebugScenario.Parse("humanMana=10\nhumanHandClear=1\nhumanHand=KAR_095"),
            BotTrace = _ => { }
        };
        match.Start();
        match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());
        var player = match.Game.Player1;
        var recipients = player.BoardZone.Where(card => card.Card.Id != "GILA_601").ToArray();
        int cursor = capture.Packets.Count;
        SendCardOption(match, capture, player.HandZone.Single(card => card.Card.Id == "KAR_095").Id);
        var rows = NativeHistory(capture, cursor);
        var attachedTargets = rows.Where(row => SnapshotName(row) == "KAR_095e")
            .Select(row => SnapshotTag(row, GameTag.ATTACHED)).ToArray();
        Check(attachedTargets.Length == 3 && attachedTargets.ToHashSet().SetEquals(recipients.Select(card => card.Id)),
            "native history shows one named enchantment on each distinct eligible actor");
        foreach (var card in recipients)
        {
            var tags = ReplayNativeEntityTags(rows, card.Id);
            Check(tags.GetValueOrDefault((int)GameTag.ATK) == card.Card.ATK + 1 &&
                tags.GetValueOrDefault((int)GameTag.HEALTH) == card.Card.Health + 1,
                "native history reflects exactly one Zoobot buff on " + card.Card.Id);
        }
        AdmitFixture("monster-hunt-wild", "KAR_095", player.PlayerId, capture.HistorySnapshots(), match.Game);
    }

    private static void MonsterHuntSealAdmission()
    {
        var encounter = new EncounterSpec {
            PlayerHero = "GILA_500h3", PlayerStartingHealth = 30, PlayerDeck = Enumerable.Repeat("CS2_182", 15).ToArray(),
            PlayerBoard = Enumerable.Repeat("CS2_231", 7).ToArray(), NpcHero = "GILA_BOSS_60h",
            NpcDeck = Enumerable.Repeat("CS2_120", 15).ToArray(), FirstPlayer = 1, MissionId = 2706, BoardId = 64
        };
        var capture = new Capture();
        var match = new NativeMatch(capture.Send, "warrior", "warrior", 4242) {
            Encounter = encounter,
            DebugScenario = DebugScenario.Parse("humanMana=10\nhumanHandClear=1\nhumanHand=LOOT_415t1"),
            BotTrace = _ => { }
        };
        match.Start();
        match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());
        var player = match.Game.Player1;
        var firstSeal = player.HandZone.Single(card => card.Card.Id == "LOOT_415t1");
        var board = player.BoardZone.Select(card => card.Id).ToArray();
        int cursor = capture.Packets.Count;
        SendCardOption(match, capture, firstSeal.Id);
        var secondSeal = player.HandZone.Single(card => card.Card.Id == "LOOT_415t2");
        var rows = NativeHistory(capture, cursor);
        Check(rows.Any(row => row.HasShowEntity && row.ShowEntity.Entity == secondSeal.Id &&
            row.ShowEntity.Name == "LOOT_415t2") && player.BoardZone.Select(card => card.Id).SequenceEqual(board),
            "native play on a full board reveals the successor without altering the board");
        AdmitFixture("monster-hunt-wild", "LOOT_415t1", player.PlayerId, capture.HistorySnapshots(), match.Game);
    }

    private static void MonsterHuntGoldenKoboldAdmission()
    {
        var encounter = new EncounterSpec {
            PlayerHero = "GILA_500h3", PlayerStartingHealth = 30, PlayerDeck = Enumerable.Repeat("CS2_182", 15).ToArray(),
            PlayerLoadout = new[] { "GILA_511" }, NpcHero = "GILA_BOSS_60h",
            NpcDeck = Enumerable.Repeat("CS2_120", 15).ToArray(), FirstPlayer = 1, MissionId = 2706, BoardId = 64
        };
        var capture = new Capture();
        var match = new NativeMatch(capture.Send, "warrior", "warrior", 4242) {
            Encounter = encounter,
            DebugScenario = DebugScenario.Parse("humanMana=10\nhumanHand=LOOT_998k"),
            BotTrace = _ => { }
        };
        match.Start();
        match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());
        var player = match.Game.Player1;
        var kobold = player.HandZone.Single(card => card.Card.Id == "LOOT_998k");
        var before = player.HandZone.Where(card => card.Id != kobold.Id).ToArray();
        int cursor = capture.Packets.Count;
        SendCardOption(match, capture, kobold.Id);
        var after = player.HandZone.ToArray();
        var rows = NativeHistory(capture, cursor);
        Check(before.Length > 0 && after.Length == before.Length && after.All(card =>
            card.Card.Rarity == Rarity.LEGENDARY && before.All(old => old.Id != card.Id) &&
            rows.Any(row => row.HasShowEntity && row.ShowEntity.Entity == card.Id && row.ShowEntity.Name == card.Card.Id) &&
            ReplayNativeEntityTags(rows, card.Id).GetValueOrDefault((int)GameTag.COST) == card.Cost),
            "native hand replacement names fresh Legendary actors with their Sticky Fingers costs");
        Check(before.All(card => card.Zone == player.SetasideZone &&
            ReplayNativeEntityTags(rows, card.Id).GetValueOrDefault((int)GameTag.ZONE) == (int)SabberStoneCore.Enums.Zone.SETASIDE),
            "native history retires each original actor from the hand");
        AdmitFixture("monster-hunt-wild", "LOOT_998k", player.PlayerId, capture.HistorySnapshots(), match.Game);
    }

    private static void MonsterHuntSpellGenerationAdmission()
    {
        var encounter = new EncounterSpec {
            PlayerHero = "GILA_500h3", PlayerStartingHealth = 30, PlayerDeck = Enumerable.Repeat("CS2_029", 15).ToArray(),
            PlayerLoadout = new[] { "GILA_511" }, NpcHero = "GILA_BOSS_60h",
            NpcDeck = Enumerable.Repeat("CS2_120", 15).ToArray(), FirstPlayer = 1, MissionId = 2706, BoardId = 64
        };
        var capture = new Capture();
        var match = new NativeMatch(capture.Send, "warrior", "warrior", 4242) {
            Encounter = encounter,
            DebugScenario = DebugScenario.Parse("humanMana=10\nhumanHandClear=1\nhumanHand=LOOT_537,LOOT_539,CS2_029"),
            BotTrace = _ => { }
        };
        match.Start();
        match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());
        var player = match.Game.Player1;
        var fireballs = player.HandZone.Where(card => card.Card.Id == "CS2_029").ToArray();
        var original = fireballs.Single(card => match.Game.HistoryFacts.Query.StartedInDeck(card.Id, player.Id));
        var created = fireballs.Single(card => card.Id != original.Id);
        SendCardOption(match, capture, player.HandZone.Single(card => card.Card.Id == "LOOT_537").Id);
        var priceRows = NativeHistory(capture);
        Check(original.Cost == 4 && created.Cost == 1 &&
            ReplayNativeEntityTags(priceRows, original.Id).GetValueOrDefault((int)GameTag.COST) == original.Cost &&
            ReplayNativeEntityTags(priceRows, created.Id).GetValueOrDefault((int)GameTag.COST) == created.Cost,
            "native prices distinguish an original Fireball and the identical generated spell with Sticky Fingers and Leyline");

        var summoner = player.HandZone.Single(card => card.Card.Id == "LOOT_539");
        var deck = player.DeckZone.Select(card => card.Id).ToArray();
        int cursor = capture.Packets.Count;
        SendCardOption(match, capture, summoner.Id);
        int revealed = CheckDeckReveal(NativeHistory(capture, cursor).ToList(), summoner.Id, "CS2_029");
        Check(deck.Contains(revealed) && player.DeckZone.Select(card => card.Id).SequenceEqual(deck),
            "Summoner reveals a deck actor and preserves deck order");
        Check(player.BoardZone.Last().Card.Cost == 4, "native Battlecry summons a four-cost minion");
        AdmitFixture("monster-hunt-wild", "LOOT_539", player.PlayerId, capture.HistorySnapshots(), match.Game);
    }

    private static void MonsterHuntArsenalAdmission()
    {
        var encounter = new EncounterSpec {
            PlayerHero = "GILA_600h", PlayerStartingHealth = 30, PlayerDeck = Enumerable.Repeat("CS2_106", 15).ToArray(),
            PlayerBoard = new[] { "CS2_200", "GILA_601" }, NpcHero = "GILA_BOSS_60h",
            NpcBoard = new[] { "CS2_200", "GILA_601" }, NpcDeck = Enumerable.Repeat("CS2_182", 15).ToArray(),
            FirstPlayer = 1, MissionId = 2706, BoardId = 64
        };
        var capture = new Capture();
        var match = new NativeMatch(capture.Send, "warrior", "warrior", 4242) {
            Encounter = encounter,
            DebugScenario = DebugScenario.Parse("humanMana=10\nhumanHandClear=1\nhumanHand=GIL_537"),
            BotTrace = _ => { }
        };
        match.Start();
        match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());
        var player = match.Game.Player1;
        var deck = player.DeckZone.Select(card => card.Id).ToArray();
        int source = player.HandZone.Single(card => card.Card.Id == "GIL_537").Id;
        int cursor = capture.Packets.Count;
        SendCardOption(match, capture, source);
        var history = NativeHistory(capture, cursor).ToList();
        int revealed = CheckDeckReveal(history, source, "CS2_106");
        Check(deck.Contains(revealed) && player.DeckZone.Select(card => card.Id).SequenceEqual(deck),
            "Arsenal reveals a unique weapon actor and preserves deck order");
        var targets = player.BoardZone.Concat(player.Opponent.BoardZone).ToArray();
        Check(targets.All(card => ReplayNativeEntityTags(history, card.Id).GetValueOrDefault((int)GameTag.DAMAGE)
            == (card.Card.Id == "CS2_200" ? 3 : 0)), "Arsenal publishes damage on ordinary minions on both sides");
        AdmitFixture("monster-hunt-wild", "GIL_537", player.PlayerId, capture.HistorySnapshots(), match.Game);
    }

    private static int CheckDeckReveal(List<PowerHistoryData> rows, int sourceId, string cardId)
    {
        int start = rows.FindIndex(row => row.HasPowerStart && (int)row.PowerStart.Type == (int)BlockType.REVEAL_CARD &&
            row.PowerStart.Source == sourceId);
        Check(start >= 0, "native effect opens a reveal block");
        int revealed = rows[start].PowerStart.Target;
        int show = rows.FindIndex(start + 1, row => row.HasShowEntity && row.ShowEntity.Entity == revealed);
        int hide = rows.FindIndex(start + 1, row => row.HasHideEntity && row.HideEntity.Entity == revealed);
        Check(show >= 0 && hide > show && rows[show].ShowEntity.Name == cardId &&
            SnapshotTag(rows[show], GameTag.REVEALED) == 1 &&
            rows[hide].HideEntity.Zone == (int)SabberStoneCore.Enums.Zone.DECK,
            "native history names the exact deck actor and hides it again");
        return revealed;
    }

    private static void MonsterHuntDeckCombatAdmission()
    {
        var encounter = new EncounterSpec {
            PlayerHero = "GILA_600h", PlayerStartingHealth = 30, PlayerDeck = Enumerable.Repeat("CS2_182", 15).ToArray(),
            PlayerLoadout = new[] { "GILA_511" }, PlayerBoard = new[] { "GILA_601", "CS2_182" },
            NpcHero = "GILA_BOSS_60h", NpcBoard = new[] { "GILA_601", "CS2_231" },
            NpcDeck = Enumerable.Repeat("CS2_120", 15).ToArray(), FirstPlayer = 1, MissionId = 2706, BoardId = 64
        };
        var capture = new Capture();
        var match = new NativeMatch(capture.Send, "warrior", "warrior", 4242) {
            Encounter = encounter,
            DebugScenario = DebugScenario.Parse("humanMana=10\nhumanHandClear=1\nhumanHand=EX1_586,CS2_008,ICC_314t4"),
            BotTrace = _ => { }
        };
        match.Start();
        match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());
        var player = match.Game.Player1;
        var enemy = player.Opponent;
        var candidates = enemy.DeckZone.ToDictionary(c => c.Id);
        foreach (var candidate in candidates.Values)
            SabberStoneCore.Actions.Generic.AddEnchantmentBlock(match.Game, Cards.FromId("AT_045e"), enemy.Hero, candidate);
        var nativeGiant = player.HandZone.Single(c => c.Card.Id == "EX1_586");
        const int cost = (int)GameTag.COST;
        Check(ReplayNativeEntityTags(NativeHistory(capture), nativeGiant.Id).GetValueOrDefault(cost) == 7,
            "native Giant price reflects two ordinary minions and excludes both Cannons");
        SendCardOption(match, capture, player.HandZone.Single(c => c.Card.Id == "CS2_008").Id, enemy.BoardZone.Single(m => m.Card.Id == "CS2_231").Id);
        Check(ReplayNativeEntityTags(NativeHistory(capture), nativeGiant.Id).GetValueOrDefault(cost) == 8,
            "native Giant price increases immediately when one eligible minion dies");

        int cursor = capture.Packets.Count;
        SendCardOption(match, capture, player.HandZone.Single(c => c.Card.Id == "ICC_314t4").Id);
        var stolen = player.HandZone.Single(c => candidates.ContainsKey(c.Id));
        var history = NativeHistory(capture, cursor);
        Check(stolen.Zone == player.HandZone && history.Any(row => SnapshotName(row) == "CS2_120" && SnapshotEntity(row) == stolen.Id),
            "the exact opposing deck actor is revealed in the player's hand");
        var tags = ReplayNativeEntityTags(history, stolen.Id);
        Check(tags.GetValueOrDefault((int)GameTag.CONTROLLER) == player.PlayerId &&
            tags.GetValueOrDefault((int)GameTag.ATK) == 3 && tags.GetValueOrDefault((int)GameTag.HEALTH) == 4,
            "Death Grip projects the new controller and the retained buff on the hand actor");
        Check(stolen.Cost == 1 && tags.GetValueOrDefault(cost) == stolen.Cost,
            $"Death Grip publishes the Sticky Fingers discount on the stolen actor, engine {stolen.Cost}, client {tags.GetValueOrDefault(cost)}");
        AdmitFixture("monster-hunt-wild", "ICC_314t4", player.PlayerId, capture.HistorySnapshots(), match.Game);
    }

    private static void MonsterHuntHatterAdmission()
    {
        var encounter = new EncounterSpec {
            PlayerHero = "GILA_600h", PlayerStartingHealth = 30, PlayerDeck = Enumerable.Repeat("CS2_182", 15).ToArray(),
            PlayerBoard = new[] { "GILA_601" }, NpcHero = "GILA_BOSS_60h", NpcBoard = new[] { "CS2_182", "GILA_601" },
            NpcDeck = Enumerable.Repeat("CS2_106", 15).ToArray(), FirstPlayer = 1, MissionId = 2706, BoardId = 64
        };
        var capture = new Capture();
        var match = new NativeMatch(capture.Send, "warrior", "warrior", 4242) {
            Encounter = encounter,
            DebugScenario = DebugScenario.Parse("humanMana=10\nhumanHandClear=1\nhumanHand=GIL_125,GIL_683"),
            BotTrace = _ => { }
        };
        match.Start();
        match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());
        var player = match.Game.Player1;
        var enemy = player.Opponent;
        var yeti = enemy.BoardZone.Single(m => m.Card.Id == "CS2_182");
        SendCardOption(match, capture, player.HandZone.Single(c => c.Card.Id == "GIL_125").Id);
        var tags = ReplayNativeEntityTags(NativeHistory(capture), yeti.Id);
        Check(tags.GetValueOrDefault((int)GameTag.ATK) == 7 && tags.GetValueOrDefault((int)GameTag.HEALTH) == 8 &&
            yeti.AppliedEnchantments.Count(e => e.Card.Id == "GIL_125e") == 3 &&
            player.BoardZone.Concat(enemy.BoardZone).Where(m => m.Card.Id == "GILA_601").All(m => m.AttackDamage == 0 && m.Health == 3),
            "all three hats are visible on the only eligible minion and both Cannons keep their stats");

        int cursor = capture.Packets.Count;
        SendCardOption(match, capture, player.HandZone.Single(c => c.Card.Id == "GIL_683").Id);
        var drakeslayer = enemy.BoardZone.Single(m => m.Card.Id == "GIL_683t");
        var history = NativeHistory(capture, cursor);
        tags = ReplayNativeEntityTags(history, drakeslayer.Id);
        Check(history.Any(row => SnapshotName(row) == "GIL_683t" && SnapshotEntity(row) == drakeslayer.Id) &&
            tags.GetValueOrDefault((int)GameTag.CONTROLLER) == enemy.PlayerId &&
            tags.GetValueOrDefault((int)GameTag.POISONOUS) == 1,
            "the exact Poisonous Drakeslayer is shown under enemy control");
        AdmitFixture("monster-hunt-wild", "GIL_125", player.PlayerId, capture.HistorySnapshots(), match.Game);
    }

    private static void MonsterHuntRecoveryAdmission()
    {
        var encounter = new EncounterSpec {
            PlayerHero = "GILA_400h", PlayerStartingHealth = 30, PlayerDeck = Enumerable.Repeat("CS2_182", 15).ToArray(),
            NpcHero = "GILA_BOSS_60h", NpcDeck = Enumerable.Repeat("CS2_106", 15).ToArray(),
            FirstPlayer = 1, MissionId = 2706, BoardId = 64
        };
        var capture = new Capture();
        var match = new NativeMatch(capture.Send, "warrior", "warrior", 4242) {
            Encounter = encounter,
            DebugScenario = DebugScenario.Parse("humanMana=10\nhumanHandClear=1\nhumanHand=DS1_184,CS2_106,EX1_567,LOOT_389\n" +
                "humanDeckTop=CS2_182,CS2_008,LOOT_026e\nhumanHandMods=EX1_567,0,-,-,-"),
            BotTrace = _ => { }
        };
        match.Start();
        match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());
        var owner = match.Game.Player1;
        int deckCount = owner.DeckZone.Count;
        var ambush = owner.DeckZone.Single(c => c.Card.Id == "LOOT_026e");
        int tracking = owner.HandZone.Single(c => c.Card.Id == "DS1_184").Id;
        var options = capture.Last<AllOptions>(14);
        int trackingOption = options.Options.FindIndex(o => o.MainOption?.Id == tracking);
        Check(trackingOption >= 0, "native Tracking play option exists");
        match.SendOption(options.Id, trackingOption, 0, -1, 0);
        var choice = capture.Last<EntityChoices>(17);
        var wireOffers = NativeHistory(capture).Where(row => choice.Entities.Contains(SnapshotEntity(row)) &&
            !string.IsNullOrEmpty(SnapshotName(row))).GroupBy(SnapshotEntity)
            .ToDictionary(rows => rows.Key, rows => SnapshotName(rows.Last()));
        Check(choice.Entities.Count == 3 && wireOffers.Values.Order().SequenceEqual(new[] { "CS2_008", "CS2_182", "LOOT_026e" }) &&
            owner.Choice.Choices.All(id => owner.DeckZone.Any(card => card.Id == id)),
            "Tracking's Discover publishes display actors for three distinct cards in the deck");
        int ambushOffer = wireOffers.Single(offer => offer.Value == "LOOT_026e").Key;
        int cursor = capture.Packets.Count;
        match.SendChoices(choice.Id, new List<int> { ambushOffer });
        Check(owner.BoardZone.Single().Card.Id == "LOOT_026t" && owner.DeckZone.Count == deckCount - 2 &&
            owner.HandZone.Any(c => c.Card.Id == "CS2_008") && NativeHistory(capture, cursor).Any(row =>
                row.HasPowerStart && row.PowerStart.Source == ambush.Id && row.PowerStart.TriggerKeyword == (int)GameTag.TOPDECK),
            "choosing the Ambush sends its native topdeck trigger, then draws the next card without discarding the other offers");

        SendCardOption(match, capture, owner.HandZone.Single(c => c.Card.Id == "CS2_106").Id);
        var original = owner.Hero.Weapon;
        original.AttackDamage = 7;
        SendCardOption(match, capture, owner.HandZone.Single(c => c.Card.Id == "EX1_567").Id);
        SendCardOption(match, capture, owner.HandZone.Single(c => c.Card.Id == "LOOT_389").Id);
        var returned = owner.HandZone.Single(c => c.Card.Id == "CS2_106");
        SendCardOption(match, capture, returned.Id);
        var tags = ReplayNativeEntityTags(NativeHistory(capture), returned.Id);
        Check(returned.Id != original.Id && owner.Hero.Weapon.Id == returned.Id &&
            tags.GetValueOrDefault((int)GameTag.ATK) == 3 && tags.GetValueOrDefault((int)GameTag.DURABILITY) == 2,
            "Kobold recovers a fresh actor that equips with the printed weapon stats");
        AdmitFixture("monster-hunt-wild", "DS1_184", owner.PlayerId, capture.HistorySnapshots(), match.Game);
    }

    private static void MonsterHuntSpellDamageAdmission()
    {
        var encounter = new EncounterSpec {
            PlayerHero = "GILA_500h3", PlayerStartingHealth = 30, PlayerDeck = Enumerable.Repeat("CS2_182", 15).ToArray(),
            PlayerBoard = new[] { "CS2_142", "CS2_200", "CS2_065" }, NpcHero = "GILA_BOSS_60h",
            NpcBoard = new[] { "CS2_182", "GILA_601" }, NpcDeck = Enumerable.Repeat("CS2_106", 15).ToArray(),
            FirstPlayer = 1, MissionId = 2706, BoardId = 64
        };
        var capture = new Capture();
        var match = new NativeMatch(capture.Send, "warrior", "warrior", 4242) {
            Encounter = encounter,
            DebugScenario = DebugScenario.Parse("humanMana=10\nhumanHandClear=1\nhumanHand=KAR_076,EX1_320,EX1_596,EX1_596,EX1_607\nhumanHandMods=KAR_076,0,-,-,-"),
            BotTrace = _ => { }
        };
        match.Start();
        match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());
        var owner = match.Game.Player1;
        var enemy = owner.Opponent;
        var ogre = owner.BoardZone.Single(m => m.Card.Id == "CS2_200");
        var voidwalker = owner.BoardZone.Single(m => m.Card.Id == "CS2_065");
        var yeti = enemy.BoardZone.Single(m => m.Card.Id == "CS2_182");
        SendCardOption(match, capture, owner.HandZone.Single(c => c.Card.Id == "EX1_607").Id, ogre.Id);
        var ogreTags = ReplayNativeEntityTags(NativeHistory(capture), ogre.Id);
        Check(ogreTags.GetValueOrDefault((int)GameTag.DAMAGE) == 2 && ogreTags.GetValueOrDefault((int)GameTag.ATK) == 8,
            "native Inner Rage sends the amplified damage and exact Attack buff");
        SendCardOption(match, capture, owner.HandZone.First(c => c.Card.Id == "EX1_596").Id, voidwalker.Id);
        SendCardOption(match, capture, owner.HandZone.Single(c => c.Card.Id == "EX1_596").Id, yeti.Id);
        var wire = NativeHistory(capture);
        var demonTags = ReplayNativeEntityTags(wire, voidwalker.Id);
        Check(demonTags.GetValueOrDefault((int)GameTag.ATK) == 3 && demonTags.GetValueOrDefault((int)GameTag.HEALTH) == 5 &&
            ReplayNativeEntityTags(wire, yeti.Id).GetValueOrDefault((int)GameTag.DAMAGE) == 3,
            "Demonfire projects the friendly buff and amplified opposing damage on different targets");
        var before = owner.BoardZone.Select(m => m.Id).ToHashSet();
        SendCardOption(match, capture, owner.HandZone.Single(c => c.Card.Id == "EX1_320").Id, yeti.Id);
        var demon = owner.BoardZone.Single(m => !before.Contains(m.Id));
        Check(yeti.Zone == enemy.GraveyardZone && demon.Card.IsRace(Race.DEMON), "the amplified native Bane kills the Yeti and summons a Demon");
        SendCardOption(match, capture, owner.HandZone.Single(c => c.Card.Id == "KAR_076").Id, enemy.Hero.Id);
        var summoned = owner.BoardZone.Single(m => !before.Contains(m.Id) && m.Id != demon.Id);
        wire = NativeHistory(capture);
        Check(summoned.Card.Cost == 6 && ReplayNativeEntityTags(wire, enemy.Hero.Id).GetValueOrDefault((int)GameTag.DAMAGE) == 7 &&
            wire.Any(row => SnapshotName(row) == summoned.Card.Id && SnapshotEntity(row) == summoned.Id),
            "Firelands Portal publishes the amplified hero hit and six-cost minion");
        AdmitFixture("monster-hunt-wild", "EX1_320", owner.PlayerId, capture.HistorySnapshots(), match.Game);
    }

    private static void MonsterHuntDragonEggAdmission()
    {
        var encounter = new EncounterSpec {
            PlayerHero = "GILA_500h3", PlayerStartingHealth = 30, PlayerDeck = Enumerable.Repeat("CS2_182", 15).ToArray(),
            PlayerBoard = new[] { "GILA_601", "BRM_022", "CS2_182" }, NpcHero = "GILA_BOSS_60h",
            NpcDeck = Enumerable.Repeat("CS2_106", 15).ToArray(), FirstPlayer = 1, MissionId = 2706, BoardId = 64
        };
        var capture = new Capture();
        var match = new NativeMatch(capture.Send, "warrior", "warrior", 4242) {
            Encounter = encounter,
            DebugScenario = DebugScenario.Parse("humanHandClear=1\nhumanHand=CS2_008,CS2_008"),
            BotTrace = _ => { }
        };
        match.Start();
        match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());
        var owner = match.Game.Player1;
        var egg = owner.BoardZone.Single(m => m.Card.Id == "BRM_022");
        var moonfires = owner.HandZone.Where(c => c.Card.Id == "CS2_008").Select(c => c.Id).ToArray();
        SendCardOption(match, capture, moonfires[0], egg.Id);
        int first = owner.BoardZone.Single(m => m.Card.Id == "BRM_022t").Id;
        Check(egg.Zone == owner.BoardZone && egg.Health == 1, "the first Moonfire leaves the Egg alive beside its Whelp");
        SendCardOption(match, capture, moonfires[1], egg.Id);
        var board = owner.BoardZone.ToArray();
        var whelps = board.Where(m => m.Card.Id == "BRM_022t").ToArray();
        Check(egg.Zone == owner.GraveyardZone && board.Length == 4 && whelps.Length == 2 &&
            whelps.Any(whelp => whelp.Id == first) && board[1].Card.Id == "BRM_022t" && board[2].Card.Id == "BRM_022t",
            "the lethal hit creates a separate Whelp between the Cannon and the Yeti");
        var wire = NativeHistory(capture);
        foreach (var whelp in whelps)
        {
            var tags = ReplayNativeEntityTags(wire, whelp.Id);
            Check(whelp.AttackDamage == 2 && whelp.Health == 1 && tags.GetValueOrDefault((int)GameTag.ATK) == 2 &&
                tags.GetValueOrDefault((int)GameTag.HEALTH) == 1 &&
                wire.Any(row => SnapshotEntity(row) == whelp.Id && SnapshotName(row) == "BRM_022t"),
                "the engine and packets agree on each Black Whelp's identity and 2/1 stats");
        }
        AdmitFixture("monster-hunt-wild", "BRM_022", owner.PlayerId, capture.HistorySnapshots(), match.Game);
    }

    private static void MonsterHuntControlTransferAdmission()
    {
        var encounter = new EncounterSpec {
            PlayerHero = "GILA_500h3", PlayerStartingHealth = 30, PlayerDeck = Enumerable.Repeat("CS2_182", 15).ToArray(),
            PlayerBoard = new[] { "GILA_601" }, NpcHero = "GILA_BOSS_60h",
            NpcBoard = new[] { "CS2_182", "EX1_556", "EX1_084", "GILA_601" },
            NpcDeck = Enumerable.Repeat("CS2_106", 15).ToArray(), FirstPlayer = 1, MissionId = 2706, BoardId = 64
        };
        var capture = new Capture();
        var match = new NativeMatch(capture.Send, "warrior", "warrior", 4242) {
            Encounter = encounter,
            DebugScenario = DebugScenario.Parse("humanMana=10\nhumanHandClear=1\nhumanHand=CS2_008,CS1_113,PART_005,EX1_332,CFM_696\nhumanHandMods=CS1_113,0,-,-,-"),
            BotTrace = _ => { }
        };
        match.Start();
        match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());
        var owner = match.Game.Player1;
        var enemy = owner.Opponent;
        var yeti = enemy.BoardZone.Single(m => m.Card.Id == "CS2_182");
        var golem = enemy.BoardZone.Single(m => m.Card.Id == "EX1_556");
        var commander = enemy.BoardZone.Single(m => m.Card.Id == "EX1_084");
        void Play(string id, int target = 0) => SendCardOption(match, capture, owner.HandZone.Single(c => c.Card.Id == id).Id, target);

        Play("CS2_008", golem.Id);
        Play("CS1_113", golem.Id);
        var control = ReplayNativeEntityTags(NativeHistory(capture), golem.Id);
        Check(golem.Controller == owner && control.GetValueOrDefault((int)GameTag.CONTROLLER) == owner.PlayerId &&
            control.GetValueOrDefault((int)GameTag.DAMAGE) == 1, "Mind Control moves the native actor without wiping its damage");

        Play("PART_005", yeti.Id);
        Play("EX1_332", commander.Id);
        var wire = NativeHistory(capture);
        Check(ReplayNativeEntityTags(wire, yeti.Id).GetValueOrDefault((int)GameTag.FROZEN) == 1 &&
            ReplayNativeEntityTags(wire, commander.Id).GetValueOrDefault((int)GameTag.SILENCED) == 1,
            "both statuses are visible before Devolve");
        Play("CFM_696");
        wire = NativeHistory(capture);
        Check(!yeti.IsFrozen && !commander.IsSilenced &&
            ReplayNativeEntityTags(wire, yeti.Id).GetValueOrDefault((int)GameTag.FROZEN) == 0 &&
            ReplayNativeEntityTags(wire, commander.Id).GetValueOrDefault((int)GameTag.SILENCED) == 0 &&
            enemy.BoardZone.Select(m => m.Id).Take(2).SequenceEqual(new[] { yeti.Id, commander.Id }) &&
            yeti.Card.Cost == 3 && commander.Card.Id != "EX1_084" && enemy.BoardZone[2].Card.Id == "GILA_601",
            "Devolve projects the changed identities and resets both statuses without moving either actor");
        AdmitFixture("monster-hunt-wild", "CFM_696", owner.PlayerId, capture.HistorySnapshots(), match.Game);
    }

    private static void MonsterHuntBoardCopyAdmission()
    {
        var encounter = new EncounterSpec {
            PlayerHero = "GILA_500h3", PlayerStartingHealth = 30, PlayerDeck = Enumerable.Repeat("CS2_182", 15).ToArray(),
            PlayerBoard = new[] { "GILA_601", "CS2_120" }, NpcHero = "GILA_BOSS_60h",
            NpcDeck = Enumerable.Repeat("CS2_106", 15).ToArray(), FirstPlayer = 1, MissionId = 2706, BoardId = 64
        };
        var capture = new Capture();
        var match = new NativeMatch(capture.Send, "warrior", "warrior", 4242) {
            Encounter = encounter,
            DebugScenario = DebugScenario.Parse("humanMana=10\nhumanHandClear=1\nhumanHand=CS2_004,PART_005,GIL_813,KAR_065,EX1_345\n" +
                "humanHandMods=KAR_065,0,-,-,-,EX1_345,0,-,-,-"),
            BotTrace = _ => { }
        };
        match.Start();
        match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());
        var owner = match.Game.Player1;
        var original = owner.BoardZone.Single(m => m.Card.Id == "CS2_120");
        void Play(string id, int target = 0) => SendCardOption(match, capture, owner.HandZone.Single(c => c.Card.Id == id).Id, target);

        Play("CS2_004", original.Id);
        Play("PART_005", original.Id);
        foreach (var (id, damage) in new[] { ("GIL_813", 4), ("KAR_065", 0) })
        {
            var before = owner.BoardZone.Select(m => m.Id).ToHashSet();
            int cursor = capture.Packets.Count;
            Play(id, original.Id);
            var copy = owner.BoardZone.Single(m => m.Card.Id == original.Card.Id && !before.Contains(m.Id));
            var reveal = NativeHistory(capture, cursor).First(row => SnapshotName(row) == copy.Card.Id && SnapshotEntity(row) == copy.Id);
            Check(copy.BaseHealth == 5 && copy.Damage == damage && copy.IsFrozen &&
                SnapshotTag(reveal, GameTag.HEALTH) == 5 && SnapshotTag(reveal, GameTag.DAMAGE) == damage &&
                SnapshotTag(reveal, GameTag.FROZEN) == 1, id + " creates the copied actor with the displayed Health and Freeze already set");
        }

        int deckCount = owner.Opponent.DeckZone.Count;
        Play("EX1_345");
        var shadow = owner.BoardZone.Single(m => m.Card.Id == "EX1_345t");
        Check(shadow.Health == 1 && shadow.AttackDamage == 0 && owner.Opponent.DeckZone.Count == deckCount &&
            NativeHistory(capture).Any(row => SnapshotName(row) == "EX1_345t" && SnapshotEntity(row) == shadow.Id),
            "Mindgames projects the exact fallback actor from a spell-only opposing deck");
        AdmitFixture("monster-hunt-wild", "GIL_813", owner.PlayerId, capture.HistorySnapshots(), match.Game);
    }

    private static void MonsterHuntTrackerAdmission()
    {
        var encounter = new EncounterSpec {
            PlayerHero = "GILA_500h3", PlayerStartingHealth = 30, PlayerDeck = Enumerable.Repeat("CS2_029", 15).ToArray(),
            PlayerBoard = new[] { "CS2_120" }, NpcHero = "GILA_BOSS_60h", NpcDeck = Enumerable.Repeat("CS2_106", 15).ToArray(),
            FirstPlayer = 1, MissionId = 2706, BoardId = 64
        };
        var capture = new Capture();
        var match = new NativeMatch(capture.Send, "warrior", "warrior", 4242) {
            Encounter = encounter,
            DebugScenario = DebugScenario.Parse("humanMana=10\nhumanHandClear=1\nhumanHand=GIL_828,ICC_415"),
            BotTrace = _ => { }
        };
        match.Start();
        match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());
        var owner = match.Game.Player1;
        SendCardOption(match, capture, owner.HandZone.Single(c => c.Card.Id == "GIL_828").Id, owner.BoardZone.Single().Id);
        var deck = owner.DeckZone.Select(c => c.Id).ToArray();
        int tracker = owner.HandZone.Single(c => c.Card.Id == "ICC_415").Id;
        var options = capture.Last<AllOptions>(14);
        int position = options.Options.FindIndex(o => o.MainOption?.Id == tracker);
        Check(position >= 0, "native Stitched Tracker play option exists");
        match.SendOption(options.Id, position, 0, -1, 2);
        var choice = capture.Last<EntityChoices>(17);
        int offer = choice.Entities.Single();
        var wire = NativeHistory(capture);
        var preview = ReplayNativeEntityTags(wire, offer);
        Check(!deck.Contains(offer) && wire.Any(row => SnapshotEntity(row) == offer && SnapshotName(row) == "CS2_120") &&
            preview.GetValueOrDefault((int)GameTag.ATK) == 5 && preview.GetValueOrDefault((int)GameTag.HEALTH) == 6,
            "the Discover projects one distinct buffed Crocolisk on a private offer actor");
        match.SendChoices(choice.Id, new List<int> { offer });
        var copy = owner.HandZone.Single(c => c.Card.Id == "CS2_120");
        var tags = ReplayNativeEntityTags(NativeHistory(capture), copy.Id);
        Check(copy.Id != offer && !deck.Contains(copy.Id) && owner.DeckZone.Select(c => c.Id).SequenceEqual(deck) &&
            tags.GetValueOrDefault((int)GameTag.ATK) == 5 && tags.GetValueOrDefault((int)GameTag.HEALTH) == 6,
            "the chosen buffed copy enters hand on its own actor without removing a deck card");
        SendCardOption(match, capture, copy.Id);
        Check(owner.BoardZone.Any(m => m.Id == copy.Id && m.AttackDamage == 5 && m.Health == 6),
            "the exact native hand copy retains both stats when played");
        AdmitFixture("monster-hunt-wild", "ICC_415", owner.PlayerId, capture.HistorySnapshots(), match.Game);
    }

    private static void MonsterHuntEchoAdmission()
    {
        var encounter = new EncounterSpec {
            PlayerHero = "GILA_500h3", PlayerStartingHealth = 30, PlayerDeck = Enumerable.Repeat("CS2_182", 15).ToArray(),
            PlayerBoard = new[] { "CS2_182", "UNG_034", "UNG_034" }, NpcHero = "GILA_BOSS_60h",
            NpcBoard = new[] { "CS2_182" }, NpcDeck = Enumerable.Repeat("CS2_182", 15).ToArray(),
            FirstPlayer = 1, MissionId = 2706, BoardId = 64
        };
        var capture = new Capture();
        var match = new NativeMatch(capture.Send, "warrior", "warrior", 4242) {
            Encounter = encounter,
            DebugScenario = DebugScenario.Parse("humanMana=10\nhumanHandClear=1\nhumanHand=GIL_145,GIL_665"),
            BotTrace = _ => { }, SynchronousNpc = true
        };
        match.Start();
        match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());
        var owner = match.Game.Player1;
        var yeti = owner.BoardZone.Single(m => m.Card.Id == "CS2_182");
        var bells = owner.HandZone.Single(c => c.Card.Id == "GIL_145");
        Check(bells.Cost == 0, "native Echo fixture starts with a free original spell");
        SendCardOption(match, capture, bells.Id, yeti.Id);
        var copy = owner.HandZone.Single(c => c.Card.Id == "GIL_145");
        var tags = ReplayNativeEntityTags(NativeHistory(capture), copy.Id);
        Check(copy.Id != bells.Id && copy.Cost == 1 && tags.GetValueOrDefault((int)GameTag.COST) == 1 &&
            tags.GetValueOrDefault((int)GameTag.GHOSTLY) == 1, "the client receives the new ghostly actor at its one-mana floor");
        SendCardOption(match, capture, copy.Id, yeti.Id);
        Check(owner.UsedMana == 1 && yeti.AttackDamage == 6 && yeti.Health == 9, "the native Echo spends one mana and buffs the same minion");
        var unused = owner.HandZone.Single(c => c.Card.Id == "GIL_145");
        var enemy = owner.Opponent.BoardZone.Single();
        SendCardOption(match, capture, owner.HandZone.Single(c => c.Card.Id == "GIL_665").Id);
        Check(enemy.AttackDamage == 2, "the native Curse reduces the opposing minion's Attack");
        SendCardOption(match, capture, owner.HandZone.Single(c => c.Card.Id == "GIL_665").Id);
        Check(enemy.AttackDamage == 0, "the second Curse keeps the target on board through the opponent's turn");
        SendEndTurn(match, capture);
        var wire = NativeHistory(capture);
        int nativeAttack = ReplayNativeEntityTags(wire, enemy.Id).GetValueOrDefault((int)GameTag.ATK);
        Check(enemy.AttackDamage == 4 && nativeAttack == 4 && unused.Zone == owner.SetasideZone,
            $"the next native turn restores Attack and retires the unused Echo. Engine Attack {enemy.AttackDamage}, native Attack {nativeAttack}, Echo zone {unused.Zone.Type}");
        AdmitFixture("monster-hunt-wild", "GIL_145", owner.PlayerId, capture.HistorySnapshots(), match.Game);
    }

    private static void MonsterHuntSecretPlacementAdmission()
    {
        var encounter = new EncounterSpec {
            PlayerHero = "GILA_500h3", PlayerStartingHealth = 30, PlayerDeck = Enumerable.Repeat("CS2_182", 15).ToArray(),
            PlayerBoard = new[] { "ICC_204", "GILA_907" }, NpcHero = "GILA_BOSS_60h",
            NpcDeck = Enumerable.Repeat("CS2_106", 15).ToArray(), FirstPlayer = 1, MissionId = 2706, BoardId = 64
        };
        var capture = new Capture();
        var match = new NativeMatch(capture.Send, "warrior", "warrior", 4242) {
            Encounter = encounter,
            DebugScenario = DebugScenario.Parse("humanMana=10\nhumanHandClear=1\nhumanHand=GIL_116,EX1_610,LOOT_080"),
            BotTrace = _ => { }
        };
        match.Start();
        match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());
        var owner = match.Game.Player1;
        var keysmith = owner.HandZone.Single(c => c.Card.Id == "GIL_116");
        var options = capture.Last<AllOptions>(14);
        int position = options.Options.FindIndex(o => o.MainOption?.Id == keysmith.Id);
        Check(position >= 0, "native Keysmith play option exists");
        match.SendOption(options.Id, position, 0, -1, 3);
        var choice = capture.Last<EntityChoices>(17);
        var pool = MatchRandomPool.For(match.Game, PoolDestination.Other, keysmith);
        var pinned = pool.Secrets(owner.HeroClass);
        if (pinned.Count == 0) pinned = pool.Secrets(CardClass.MAGE);
        Check(choice.Entities.Count == 3 && owner.Choice.Choices.All(id => pinned.Contains(match.Game.IdEntityDic[id].Card)),
            "native Keysmith offers Secrets from the pinned class or Mage fallback");
        int chosen = choice.Entities[0], cursor = capture.Packets.Count;
        match.SendChoices(choice.Id, new List<int> { chosen });
        var fromDiscover = owner.SecretZone.Single();
        var wire = NativeHistory(capture);
        var tags = ReplayNativeEntityTags(NativeHistory(capture, cursor), chosen);
        Check(fromDiscover.Id == chosen && wire.Any(row => SnapshotEntity(row) == chosen &&
            SnapshotName(row) == fromDiscover.Card.Id) &&
            tags.GetValueOrDefault((int)GameTag.ZONE) == (int)SabberStoneCore.Enums.Zone.SECRET &&
            !wire.Any(row => row.HasPowerStart && row.PowerStart.Source == chosen &&
                (int)row.PowerStart.Type == (int)BlockType.PLAY),
            "the native choice installs the selected Secret actor without a separate cast block");
        SendCardOption(match, capture, owner.HandZone.Single(c => c.Card.Id == "EX1_610").Id);
        Check(owner.SecretZone.Count == 3 && owner.BoardZone.Single(m => m.Card.Id == "GILA_907").AttackDamage == 2 &&
            owner.HandZone.Any(c => c.Card.Id == "LOOT_080t2") &&
            match.Game.HistoryFacts.Query.Casts().Count(f => f.Outcome == HistoryCastOutcome.Started) == 1,
            "only the manually played Secret advances the Spellstone and Clockwork through the native options");
        AdmitFixture("monster-hunt-wild", "GIL_116", owner.PlayerId, capture.HistorySnapshots(), match.Game);
    }

    private static void MonsterHuntJadeShurikenAdmission()
    {
        var encounter = new EncounterSpec {
            PlayerHero = "GILA_500h3", PlayerStartingHealth = 30, PlayerDeck = Enumerable.Repeat("CS2_182", 15).ToArray(),
            PlayerBoard = new[] { "CS2_142" }.Concat(Enumerable.Repeat("GILA_601", 5)).ToArray(),
            NpcHero = "GILA_BOSS_60h", NpcDeck = Enumerable.Repeat("CS2_106", 15).ToArray(),
            NpcBoard = new[] { "CS2_182" }, FirstPlayer = 1, MissionId = 2706, BoardId = 64
        };
        var capture = new Capture();
        var match = new NativeMatch(capture.Send, "warrior", "warrior", 4242) {
            Encounter = encounter,
            DebugScenario = DebugScenario.Parse("humanMana=10\nhumanHandClear=1\nhumanHand=CFM_690,CFM_690,CFM_690,CS2_171"),
            BotTrace = _ => { }
        };
        match.Start();
        match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());
        var owner = match.Game.Player1;
        var enemy = owner.Opponent;
        var shurikens = owner.HandZone.Where(c => c.Card.Id == "CFM_690").ToArray();
        SendCardOption(match, capture, shurikens[0].Id, enemy.Hero.Id);
        Check(owner.JadeGolem == 0 && enemy.Hero.Damage == 4, "the native non-Combo cast gains Spell Damage");
        var boar = owner.HandZone.Single(c => c.Card.Id == "CS2_171");
        SendCardOption(match, capture, boar.Id);
        SendCardOption(match, capture, shurikens[1].Id, enemy.Hero.Id);
        Check(owner.JadeGolem == 1 && enemy.Hero.Damage == 8 && owner.BoardZone.IsFull,
            "the full-board native Combo gains Spell Damage and advances the Jade size");
        SendCardOption(match, capture, boar.Id, enemy.BoardZone.Single().Id);
        int cursor = capture.Packets.Count;
        SendCardOption(match, capture, shurikens[2].Id, enemy.Hero.Id);
        var jade = owner.BoardZone.Single(m => m.Card.Id == "CFM_712_t02");
        var wire = NativeHistory(capture, cursor);
        var tags = ReplayNativeEntityTags(wire, jade.Id);
        Check(enemy.Hero.Damage == 12 && jade.AttackDamage == 2 && jade.Health == 2 &&
            wire.Any(row => SnapshotName(row) == "CFM_712_t01" && SnapshotEntity(row) == jade.Id) &&
            tags.GetValueOrDefault((int)GameTag.ATK) == 2 && tags.GetValueOrDefault((int)GameTag.HEALTH) == 2,
            "the next native Combo uses the first Jade art tier with actual 2/2 stats");
        AdmitFixture("monster-hunt-wild", "CFM_690", owner.PlayerId, capture.HistorySnapshots(), match.Game);
    }

    private static void MonsterHuntExtraPowderAdmission()
    {
        foreach (bool hasCannons in new[] { true, false })
        {
            var encounter = new EncounterSpec {
                PlayerHero = "GILA_600h", PlayerStartingHealth = 30, PlayerDeck = Enumerable.Repeat("CS2_182", 15).ToArray(),
                PlayerBoard = hasCannons ? new[] { "GILA_601", "CS2_182", "GILA_601" } : new[] { "CS2_182" },
                NpcHero = "GILA_BOSS_45h", NpcDeck = Enumerable.Repeat("CS2_106", 15).ToArray(),
                FirstPlayer = 1, MissionId = 2706, BoardId = 64
            };
            var capture = new Capture();
            var match = new NativeMatch(capture.Send, "warrior", "warrior", 4242) {
                Encounter = encounter, DebugScenario = DebugScenario.Parse("humanMana=10\nhumanHand=GILA_604"),
                BotTrace = _ => { }
            };
            match.Start();
            match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());
            var owner = match.Game.Player1;
            var powder = owner.HandZone.Single(c => c.Card.Id == "GILA_604");
            int cursor = capture.Packets.Count;
            SendCardOption(match, capture, powder.Id);
            var history = NativeHistory(capture, cursor).ToArray();
            int power = Array.FindIndex(history, p => p.HasPowerStart && p.PowerStart.Source == powder.Id &&
                (int)p.PowerStart.Type == (int)BlockType.POWER);
            Check(power >= 0 && history.Skip(power + 1).Any(row => SnapshotName(row) == "GILA_604e2" &&
                SnapshotTag(row, GameTag.ATTACHED) == owner.Id) &&
                SabberStoneCore.Actions.CannonRules.CannonDamage(owner) == 3,
                "Extra Powder preserves the POWER block and projects the temporary player buff");
            AdmitFixture("monster-hunt-wild", hasCannons ? "GILA_604" : "GILA_604/no-cannon",
                owner.PlayerId, capture.HistorySnapshots(), match.Game);
        }
    }

    private static void MonsterHuntTreasureCombatAdmission()
    {
        var encounter = new EncounterSpec {
            PlayerHero = "GILA_500h3", PlayerStartingHealth = 30, PlayerDeck = Enumerable.Repeat("CS2_182", 15).ToArray(),
            PlayerBoard = new[] { "GILA_601", "GILA_507", "GILA_907", "CS2_171" },
            NpcHero = "GILA_BOSS_60h", NpcDeck = Enumerable.Repeat("CS2_106", 15).ToArray(),
            NpcBoard = new[] { "CS2_182" }, FirstPlayer = 1, MissionId = 2706, BoardId = 64
        };
        var capture = new Capture();
        var match = new NativeMatch(capture.Send, "warrior", "warrior", 4242) {
            Encounter = encounter,
            DebugScenario = DebugScenario.Parse("humanMana=10\nhumanHandClear=1\nhumanHand=GILA_413,EX1_610,GILA_509"),
            BotTrace = _ => { }
        };
        match.Start();
        match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());
        var owner = match.Game.Player1;
        int cursor = capture.Packets.Count;
        SendCardOption(match, capture, owner.HandZone.Single(c => c.Card.Id == "GILA_413").Id);
        var shank = owner.Hero.Weapon;
        var boar = owner.BoardZone.Single(m => m.Card.Id == "CS2_171");
        SendCardOption(match, capture, boar.Id, owner.Opponent.BoardZone.Single().Id);
        var displayed = NativeHistory(capture, cursor).Where(row => row.HasTagChange && row.TagChange.Entity == shank.Id
            && row.TagChange.Tag == (int)GameTag.ATK).Select(row => row.TagChange.Value).ToArray();
        Check(displayed.Contains(4) && displayed.Last() == 3 && shank.AttackDamage == 3,
            "Shank's weapon actor displays its current Attack after both equip and minion death");

        SendCardOption(match, capture, owner.HandZone.Single(c => c.Card.Id == "EX1_610").Id);
        var trapper = owner.HandZone.Single(c => c.Card.Id == "GILA_509");
        cursor = capture.Packets.Count;
        SendCardOption(match, capture, trapper.Id);
        var secrets = owner.SecretZone.Where(s => s.Card.Id != "EX1_610").ToArray();
        var native = NativeHistory(capture, cursor).ToArray();
        Check(secrets.Length == 4 && secrets.All(s => s[GameTag.CREATOR] == trapper.Id &&
            native.Any(row => SnapshotName(row) == s.Card.Id && SnapshotEntity(row) == s.Id) &&
            !native.Any(row => row.HasPowerStart && row.PowerStart.Source == s.Id)),
            "Trapper's new Secrets enter as generated actors without separate native play blocks");
        Check(match.Game.HistoryFacts.Query.Casts().Count(f => f.Outcome == HistoryCastOutcome.Started) == 1 &&
            owner.BoardZone.Single(m => m.Card.Id == "GILA_907").AttackDamage == 2,
            "only the manually played Secret scales Clockwork Assistant");
        AdmitFixture("monster-hunt-wild", "GILA_509", owner.PlayerId, capture.HistorySnapshots(), match.Game);
    }

    private static void MonsterHuntVoodooDollAdmission()
    {
        var encounter = new EncounterSpec {
            PlayerHero = "GILA_500h3", PlayerStartingHealth = 45, PlayerDeck = Enumerable.Repeat("CS2_106", 15).ToArray(),
            NpcHero = "GILA_BOSS_60h", NpcDeck = Enumerable.Repeat("CS2_106", 15).ToArray(),
            NpcBoard = new[] { "CS2_182", "CS2_120" }, FirstPlayer = 1, MissionId = 2706, BoardId = 64
        };
        var capture = new Capture();
        var match = new NativeMatch(capture.Send, "warrior", "warrior", 4242) {
            Encounter = encounter,
            DebugScenario = DebugScenario.Parse("humanMana=10\nhumanHandClear=1\nhumanHand=GIL_614,GIL_614,CS2_022,EX1_302,EX1_302\n" +
                "humanHandMods=CS2_022,0,-,-,-"),
            BotTrace = _ => { }
        };
        match.Start();
        match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());
        var owner = match.Game.Player1;
        var first = owner.HandZone.First(c => c.Card.Id == "GIL_614");
        var yeti = owner.Opponent.BoardZone.Single(m => m.Card.Id == "CS2_182");
        SendCardOption(match, capture, first.Id, yeti.Id);
        Check(NativeHistory(capture).Any(row => row.HasShowEntity && SnapshotName(row) == "GIL_614e2" &&
            SnapshotTag(row, GameTag.ATTACHED) == first.Id && SnapshotTag(row, GameTag.TAG_SCRIPT_DATA_NUM_1) == yeti.Id),
            "the Doll's visible curse names the targeted board minion");
        SendCardOption(match, capture, owner.HandZone.Single(c => c.Card.Id == "CS2_022").Id, yeti.Id);
        var sheep = owner.Opponent.BoardZone.Single(m => m.Card.Id == "CS2_tk1");
        var second = owner.HandZone.Single(c => c.Card.Id == "GIL_614");
        SendCardOption(match, capture, second.Id, sheep.Id);
        SendCardOption(match, capture, owner.HandZone.First(c => c.Card.Id == "EX1_302").Id, first.Id);
        Check(first.Zone == owner.GraveyardZone && sheep.Zone == owner.Opponent.BoardZone, "the retired first curse cannot kill the recursed Sheep");
        SendCardOption(match, capture, owner.HandZone.Single(c => c.Card.Id == "EX1_302").Id, second.Id);
        Check(second.Zone == owner.GraveyardZone && sheep.Zone == owner.Opponent.GraveyardZone && owner.Opponent.BoardZone.Single().Card.Id == "CS2_120",
            "the second curse removes only its transformed target");
        AdmitFixture("monster-hunt-wild", "GIL_614", owner.PlayerId, capture.HistorySnapshots(), match.Game);
    }

    private static void MonsterHuntFrostmourneAdmission()
    {
        var encounter = new EncounterSpec {
            PlayerHero = "GILA_500h3", PlayerStartingHealth = 45, PlayerDeck = Enumerable.Repeat("CS2_106", 15).ToArray(),
            NpcHero = "GILA_BOSS_60h", NpcDeck = Enumerable.Repeat("CS2_106", 15).ToArray(),
            NpcBoard = new[] { "CS2_182", "CS2_120", "CS2_172" }, FirstPlayer = 1, MissionId = 2706, BoardId = 64
        };
        var capture = new Capture();
        var match = new NativeMatch(capture.Send, "warrior", "warrior", 4242) {
            Encounter = encounter, DebugScenario = DebugScenario.Parse("humanMana=10\nhumanHand=ICC_314t1"),
            BotTrace = _ => { }, SynchronousNpc = true
        };
        match.Start();
        match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());
        var owner = match.Game.Player1;
        var victims = owner.Opponent.BoardZone.ToArray();
        SendCardOption(match, capture, owner.HandZone.Single(c => c.Card.Id == "ICC_314t1").Id);
        var sword = owner.Hero.Weapon;
        int cursor = capture.Packets.Count;
        for (int i = 0; i < victims.Length; i++)
        {
            SendCardOption(match, capture, owner.Hero.Id, victims[i].Id);
            Check(victims[i].Zone == owner.Opponent.GraveyardZone, "the native weapon swing kills its chosen actor");
            if (i + 1 < victims.Length) SendEndTurn(match, capture);
        }
        Check(sword.Zone == owner.GraveyardZone && owner.BoardZone.Select(m => m.Card.Id).SequenceEqual(victims.Select(m => m.Card.Id)) &&
            owner.BoardZone.All(m => victims.All(v => m.Id != v.Id)), "the last native swing releases all three fresh victims in capture order");
        var souls = NativeHistory(capture, cursor).Where(row => row.HasShowEntity && SnapshotName(row) == "ICC_314t1e").ToArray();
        Check(souls.Select(SnapshotEntity).Distinct().Count() == 3 && souls.All(row => SnapshotTag(row, GameTag.ATTACHED) == sword.Id) &&
            souls.Select(row => SnapshotTag(row, GameTag.TAG_SCRIPT_DATA_NUM_1)).SequenceEqual(victims.Select(m => m.Id)),
            "all three Trapped Soul reveals name the weapon and the exact victim in capture order");
        AdmitFixture("monster-hunt-wild", "ICC_314t1", owner.PlayerId, capture.HistorySnapshots(), match.Game);
    }

    private static void MonsterHuntHandBuffAdmission()
    {
        var encounter = new EncounterSpec {
            PlayerHero = "GILA_500h3", PlayerStartingHealth = 30, PlayerDeck = Enumerable.Repeat("CS2_106", 15).ToArray(),
            NpcHero = "GILA_BOSS_60h", NpcStartingMana = 1, NpcDeck = Enumerable.Repeat("CS2_106", 15).ToArray(),
            FirstPlayer = 1, MissionId = 2706, BoardId = 64
        };
        var capture = new Capture();
        var match = new NativeMatch(capture.Send, "warrior", "warrior", 4242) {
            Encounter = encounter,
            DebugScenario = DebugScenario.Parse("humanMana=10\nhumanHandClear=1\nhumanHand=CFM_026,CS2_023\n" +
                "humanDeckTop=CS2_029,GIL_202,CFM_753,CS2_106\nnpcHand=CS2_172\nnpcDeckTop=CS2_106,CS2_120\nnpcPlayNext=CS2_172,CS2_120"),
            BotTrace = _ => { }, SynchronousNpc = true
        };
        match.Start();
        match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());
        var human = match.Game.Player1;
        var secret = human.HandZone.Single(c => c.Card.Id == "CFM_026");
        SendCardOption(match, capture, secret.Id);
        int cursor = capture.Packets.Count;
        SendEndTurn(match, capture);
        Check(human.Opponent.BoardZone.Any(m => m.Card.Id == "CS2_172") && secret.Zone == human.SecretZone &&
            NativeHistory(capture, cursor).All(row => !row.HasPowerStart || row.PowerStart.Source != secret.Id),
            "the first opposing play publishes no Hidden Cache trigger when the hand has no minion");
        int guardId = human.HandZone.Single(c => c.Card.Id == "GIL_202").Id;
        SendCardOption(match, capture, human.HandZone.Single(c => c.Card.Id == "CS2_023").Id);
        SendCardOption(match, capture, human.HandZone.Single(c => c.Card.Id == "CFM_753").Id);
        SendEndTurn(match, capture);
        var guard = human.HandZone.OfType<SabberStoneCore.Model.Entities.Minion>().Single(m => m.Id == guardId);
        Check(secret.Zone == human.GraveyardZone && guard.Card.Id == "GIL_202t" && guard.AttackDamage == 11 && guard.Health == 6,
            "the next opposing minion reveals Hidden Cache and buffs the original hand actor after its stat swap");
        Check(NativeHistory(capture, cursor).Any(row => row.HasChangeEntity && SnapshotEntity(row) == guardId && SnapshotName(row) == "GIL_202t"),
            "the native hand identity changes in place");
        SendCardOption(match, capture, guardId);
        Check(human.BoardZone.Any(m => m.Id == guardId && m.AttackDamage == 11 && m.Health == 6), "the buffed form is playable");
        AdmitFixture("monster-hunt-wild", "hand-stat-swap", human.PlayerId, capture.HistorySnapshots(), match.Game);
    }

    private static void MonsterHuntCopyEntryAdmission()
    {
        var encounter = new EncounterSpec {
            PlayerHero = "GILA_500h3", PlayerStartingHealth = 30, PlayerDeck = Enumerable.Repeat("CS2_182", 15).ToArray(),
            NpcHero = "GILA_BOSS_60h", NpcDeck = Enumerable.Repeat("CS2_106", 15).ToArray(),
            FirstPlayer = 1, MissionId = 2706, BoardId = 64
        };
        var capture = new Capture();
        var match = new NativeMatch(capture.Send, "warrior", "warrior", 4242) {
            Encounter = encounter,
            DebugScenario = DebugScenario.Parse("humanMana=10\nhumanHandClear=1\nhumanHand=UNG_116,LOOT_412,EX1_303,CS2_200,ICC_235\n" +
                "humanHandMods=UNG_116,0,-,-,-,LOOT_412,0,-,-,-,EX1_303,0,-,-,-\nhumanDeckTop=CS2_029"),
            BotTrace = _ => { }
        };
        match.Start();
        match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());
        var human = match.Game.Player1;
        var quest = human.HandZone.Single(c => c.Card.Id == "UNG_116");
        var original = human.HandZone.Single(c => c.Card.Id == "CS2_200");
        SendCardOption(match, capture, quest.Id);
        SendCardOption(match, capture, human.HandZone.Single(c => c.Card.Id == "LOOT_412").Id);
        int cursor = capture.Packets.Count;
        SendCardOption(match, capture, human.HandZone.Single(c => c.Card.Id == "EX1_303").Id, human.BoardZone.Single().Id);
        var first = human.BoardZone.Single();
        Check(first.Id == original.Id && first.AttackDamage == 1 && first.Health == 1 &&
            original.Zone == human.BoardZone && quest[GameTag.QUEST_PROGRESS] == 0,
            "Illusionist moves the original actor into play as a 1/1 and skips quest progress");
        var updates = NativeHistory(capture, cursor).Where(row => row.HasTagChange && row.TagChange.Entity == original.Id).ToList();
        Check(updates.Any(row => row.TagChange.Tag == (int)GameTag.ATK && row.TagChange.Value == 1) &&
            updates.Any(row => row.TagChange.Tag == (int)GameTag.HEALTH && row.TagChange.Value == 1) &&
            updates.Any(row => row.TagChange.Tag == (int)GameTag.ZONE && row.TagChange.Value == (int)SabberStoneCore.Enums.Zone.PLAY),
            "the native updates move and set both stats on the same actor");
        SendCardOption(match, capture, human.HandZone.Single(c => c.Card.Id == "ICC_235").Id);
        var second = human.BoardZone.Single(c => c.Id != first.Id);
        Check(second.Card.Id == "CS2_182" && second.AttackDamage == 5 && second.Health == 5 && quest[GameTag.QUEST_PROGRESS] == 1,
            "Shadow Essence enters as a 5/5 from the deck and advances the same quest once");
        AdmitFixture("monster-hunt-wild", "copy-entry-stats", human.PlayerId, capture.HistorySnapshots(), match.Game);
    }

    private static void MonsterHuntFilteredDrawAdmission()
    {
        var encounter = new EncounterSpec {
            PlayerHero = "GILA_500h3", PlayerStartingHealth = 30, PlayerDeck = Enumerable.Repeat("CS2_182", 15).ToArray(),
            NpcHero = "GILA_BOSS_60h", NpcDeck = Enumerable.Repeat("CS2_106", 15).ToArray(),
            FirstPlayer = 1, MissionId = 2706, BoardId = 64
        };
        var capture = new Capture();
        var match = new NativeMatch(capture.Send, "warrior", "warrior", 4242) {
            Encounter = encounter,
            DebugScenario = DebugScenario.Parse("humanMana=10\nhumanHandClear=1\nhumanHand=GIL_578,GIL_620,GILA_827,CS2_023,LOOT_170\n" +
                "humanHandMods=GIL_620,0,-,-,-,GILA_827,0,-,-,-,CS2_023,0,-,-,-,LOOT_170,0,-,-,-\n" +
                "humanDeckTop=CS2_182,CS2_029,CS2_200,CS2_032,GIL_143,GIL_155,EX1_029\nnpcDeckTop=EX1_284,CS2_075"),
            BotTrace = _ => { }
        };
        match.Start();
        match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());
        var human = match.Game.Player1;
        var opponent = human.Opponent;
        int cursor = capture.Packets.Count;
        Play("GIL_578");
        Check(new[] { "GIL_143", "GIL_155", "EX1_029" }.All(id => human.HandZone.Any(c => c.Card.Id == id)),
            "Ashmore draws all three distinct matches into the native hand");
        Play("GIL_620");
        Play("CS2_023");
        var doll = human.BoardZone.Single(c => c.Card.Id == "CS2_200");
        Check(doll.AttackDamage == 1 && doll.Health == 1 && human.HandZone.Any(c => c.Card.Id == "CS2_200" && c.Id != doll.Id),
            "the draw emits a 1/1 copy while the original stays in the hand");
        Play("GILA_827");
        var ownSpell = human.DeckZone.Single(c => c.Card.Id == "CS2_032");
        var otherSpell = opponent.DeckZone.Single(c => c.Card.Id == "CS2_075");
        Play("LOOT_170");
        Check(ownSpell.Zone == human.HandZone && otherSpell.Zone == opponent.DeckZone &&
            NativeHistory(capture, cursor).Any(row => row.HasMetaData && (int)row.MetaData.Type == (int)MetaDataType.JOUST &&
                row.MetaData.Info.SequenceEqual(new[] { ownSpell.Id, otherSpell.Id })), "the native Joust metadata names the revealed spells, then the winner enters hand");

        SendEndTurn(match, capture);
        var original = opponent.HandZone.Single(c => c.Card.Id == "EX1_284");
        var copy = human.HandZone.Single(c => c.Card.Id == "EX1_284");
        Check(copy.Id != original.Id && human.BoardZone.All(c => c.Card.Id != "EX1_284"),
            "the enemy draw creates a separate Holmes hand actor without creating a Dorian doll");
        Check(NativeHistory(capture, cursor).Any(row => SnapshotName(row) == "EX1_284" && SnapshotEntity(row) == copy.Id),
            "the player's copy has a visible native identity");
        AdmitFixture("monster-hunt-wild", "filtered-draws", human.PlayerId, capture.HistorySnapshots(), match.Game);

        void Play(string id) => SendCardOption(match, capture, human.HandZone.Single(c => c.Card.Id == id).Id);
    }

    private static void MonsterHuntPreciseShotAdmission()
    {
        const string preciseShot = "TIME_600";
        var encounter = new EncounterSpec {
            PlayerHero = "GILA_400h", PlayerStartingHealth = 30, PlayerDeck = MageRunDeck.Split(','),
            PlayerHand = new[] { preciseShot }, NpcHero = "GILA_BOSS_47h",
            NpcDeck = Enumerable.Repeat("CS2_182", 15).ToArray(), NpcBoard = new[] { "ICC_466" },
            FirstPlayer = 1, MissionId = 2706, BoardId = 64
        };
        var capture = new Capture();
        var match = new NativeMatch(capture.Send, "warrior", "warrior", 4242) {
            Encounter = encounter, DebugScenario = DebugScenario.Parse("humanMana=10"), BotTrace = _ => { }
        };
        match.Start();
        match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());
        var human = match.Game.Player1;
        var boss = match.Game.Player2;
        var spell = human.HandZone.Single(c => c.Card.Id == preciseShot);
        var victim = boss.BoardZone.Single();
        int cursor = capture.Packets.Count;
        SendCardOption(match, capture, spell.Id, victim.Id);
        Check(boss.GraveyardZone.Contains(victim), "Precise Shot still kills its selected minion");
        var history = NativeHistory(capture, cursor).ToArray();
        Check(history.Any(row => row.HasPowerStart && (int)row.PowerStart.Type == (int)BlockType.POWER &&
            row.PowerStart.Source == spell.Id && row.PowerStart.Target == victim.Id)
            && history.All(row => !row.HasSubSpellStart && !row.HasSubSpellEnd),
            "Monster Hunt preserves Precise Shot's POWER block without its substitute missile");
        AdmitFixture("monster-hunt-wild", preciseShot, human.PlayerId, capture.HistorySnapshots(), match.Game);
    }

    private static void MonsterHuntDeadlyShotAdmission()
    {
        const string deadlyShot = "EX1_617";
        var encounter = new EncounterSpec {
            PlayerHero = "GILA_600h", PlayerStartingHealth = 30, PlayerDeck = MageRunDeck.Split(','),
            PlayerHand = new[] { deadlyShot }, PlayerBoard = new[] { "GILA_601" },
            NpcHero = "GILA_BOSS_59h", NpcDeck = Enumerable.Repeat("CS2_182", 15).ToArray(),
            NpcBoard = new[] { "GILA_601", "CS2_182" }, FirstPlayer = 1, MissionId = 2706, BoardId = 64
        };
        var capture = new Capture();
        var match = new NativeMatch(capture.Send, "warrior", "warrior", 4242) {
            Encounter = encounter, DebugScenario = DebugScenario.Parse("humanMana=10"), BotTrace = _ => { }
        };
        match.Start();
        match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());
        var human = match.Game.Player1;
        var boss = match.Game.Player2;
        var spell = human.HandZone.Single(c => c.Card.Id == deadlyShot);
        var victim = boss.BoardZone.Single(c => c.Card.Id == "CS2_182");
        int cursor = capture.Packets.Count;
        SendCardOption(match, capture, spell.Id);
        Check(boss.BoardZone.Single().Card.Id == "GILA_601", "Deadly Shot skips the enemy Cannon");
        var history = NativeHistory(capture, cursor).ToArray();
        Check(history.Any(row => row.HasPowerStart && (int)row.PowerStart.Type == (int)BlockType.POWER &&
            row.PowerStart.Source == spell.Id && row.PowerStart.Target == victim.Id),
            "Deadly Shot points the native POWER block at the resolved victim");
        Check(history.Any(row => row.HasMetaData &&
            (int)row.MetaData.Type == (int)MetaDataType.TARGET && row.MetaData.Info.SequenceEqual(new[] { victim.Id })),
            "Deadly Shot gives PowerSpellController the resolved missile target");
        AdmitFixture("monster-hunt-wild", deadlyShot, human.PlayerId, capture.HistorySnapshots(), match.Game);
    }

    private static void MonsterHuntVanishAdmission()
    {
        const string vanish = "NEW1_004";
        var encounter = new EncounterSpec {
            PlayerHero = "GILA_500h3", PlayerStartingHealth = 30, PlayerDeck = MageRunDeck.Split(','),
            PlayerBoard = new[] { "CS2_182", "EX1_029" },
            NpcHero = "GILA_BOSS_60h", NpcDeck = Enumerable.Repeat("CS2_106", 15).ToArray(),
            FirstPlayer = 1, MissionId = 2706, BoardId = 64
        };
        var capture = new Capture();
        var match = new NativeMatch(capture.Send, "warrior", "warrior", 4242) {
            Encounter = encounter,
            DebugScenario = DebugScenario.Parse("humanSeat=first\nhumanMana=10\nhumanHand=NEW1_004,CS2_023,CS2_106,CS2_106,CS2_106"),
            BotTrace = _ => { }
        };
        match.Start();
        match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());
        var human = match.Game.Player1;
        var boss = human.Opponent;
        SendCardOption(match, capture, human.HandZone.Single(c => c.Card.Id == "CS2_023").Id);
        Check(human.HandZone.IsFull, "Vanish admission fixture starts with a full hand");
        var ally = human.BoardZone.First();
        var gnome = human.BoardZone.Last();
        SendCardOption(match, capture, human.HandZone.Single(c => c.Card.Id == vanish).Id);
        Check(ally.Zone == human.HandZone && gnome.Zone == human.GraveyardZone && boss.Hero.Damage == 2,
            "Vanish fills the last hand slot, then the blocked return resolves as a Deathrattle");
        AdmitFixture("monster-hunt-wild", vanish, human.PlayerId, capture.HistorySnapshots(), match.Game);
    }

    private static void MonsterHuntBattlecryAdmission(string id)
    {
        var encounter = new EncounterSpec {
            PlayerHero = "GILA_500h3", PlayerStartingHealth = 30, PlayerDeck = MageRunDeck.Split(','),
            PlayerHand = new[] { id }, PlayerBoard = new[] { "CS2_168" },
            NpcHero = "GILA_BOSS_60h", NpcDeck = Enumerable.Repeat("CS2_106", 15).ToArray(),
            NpcBoard = new[] { "CS2_168" }, FirstPlayer = 1, MissionId = 2706, BoardId = 64
        };
        var capture = new Capture();
        var match = new NativeMatch(capture.Send, "warrior", "warrior", 4242) {
            Encounter = encounter, DebugScenario = DebugScenario.Parse("humanMana=10"), BotTrace = _ => { }
        };
        match.Start();
        match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());
        var human = match.Game.Player1;
        var oldHand = human.HandZone.ToArray();
        var source = human.HandZone.Single(c => c.Card.Id == id);
        SendCardOption(match, capture, source.Id);
        if (id == "BRM_030")
        {
            var generated = human.HandZone.Except(oldHand).ToArray();
            Check(generated.Length == 2 && generated.All(c => c.Card.Type == CardType.SPELL && c.Card.Class == human.Opponent.HeroClass),
                "Nefarian generates two opposing-class spells in the native encounter");
        }
        else
        {
            var ally = human.BoardZone.Single(m => m.Card.Id == "CS2_168");
            Check(ally.Health == 3 && ((SabberStoneCore.Model.Entities.Minion)source).Health == 3 && human.Opponent.BoardZone.Single().Health == 1,
                "Coldlight Seer changes only the other friendly Murloc's Health");
        }
        AdmitFixture("monster-hunt-wild", id, human.PlayerId, capture.HistorySnapshots(), match.Game);
    }

    private static void MonsterHuntAmbushAdmission()
    {
        const string beneath = "AT_035";
        var encounter = new EncounterSpec {
            PlayerHero = "GILA_500h3", PlayerStartingHealth = 30, PlayerDeck = MageRunDeck.Split(','),
            PlayerHand = new[] { beneath }, PlayerBoard = Enumerable.Repeat("CS2_231", 7).ToArray(),
            NpcHero = "GILA_BOSS_60h", NpcDeck = Enumerable.Repeat("CS2_106", 15).ToArray(),
            FirstPlayer = 1, MissionId = 2706, BoardId = 64
        };
        var capture = new Capture();
        var match = new NativeMatch(capture.Send, "warrior", "warrior", 4242) {
            Encounter = encounter,
            DebugScenario = DebugScenario.Parse("humanMana=10\nnpcDeckTop=AT_035t,CS2_200"),
            BotTrace = _ => { }
        };
        match.Start();
        match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());
        var human = match.Game.Player1;
        var boss = human.Opponent;
        int cursor = capture.Packets.Count;
        SendCardOption(match, capture, human.HandZone.Single(c => c.Card.Id == beneath).Id);
        Check(boss.DeckZone.Count(c => c.Card.Id == "AT_035t") == 4, "Beneath the Grounds adds three hidden deck hazards");
        SendEndTurn(match, capture);
        Check(boss.HandZone.Any(c => c.Card.Id == "CS2_200") && human.BoardZone.All(c => c.Card.Id != "FP1_007t"),
            "the opponent draws its replacement even when the hunter has no slot for the summon");
        Check(NativeHistory(capture, cursor).Any(row => row.HasPowerStart && row.PowerStart.TriggerKeyword == (int)GameTag.TOPDECK),
            "the opponent's hazard draw publishes a native TOPDECK trigger");
        AdmitFixture("monster-hunt-wild", beneath, human.PlayerId, capture.HistorySnapshots(), match.Game);
    }

    private static void MonsterHuntMalorneAdmission()
    {
        const string malorne = "GVG_035";
        var encounter = new EncounterSpec {
            PlayerHero = "GILA_500h3", PlayerStartingHealth = 30, PlayerDeck = MageRunDeck.Split(','),
            NpcHero = "GILA_BOSS_60h", NpcDeck = Enumerable.Repeat("CS2_106", 15).ToArray(),
            FirstPlayer = 1, MissionId = 2706, BoardId = 64
        };
        var capture = new Capture();
        var match = new NativeMatch(capture.Send, "warrior", "warrior", 4242) {
            Encounter = encounter,
            DebugScenario = DebugScenario.Parse("humanMana=10\nhumanHand=GVG_035,EX1_312\nhumanHandMods=EX1_312,0,-,-,-"),
            BotTrace = _ => { }
        };
        match.Start();
        match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());
        var human = match.Game.Player1;
        SendCardOption(match, capture, human.HandZone.Single(c => c.Card.Id == malorne).Id);
        Check(human.DeckZone.All(c => c.Card.Id != malorne), "playing Malorne publishes no deck copy");
        int cursor = capture.Packets.Count;
        SendCardOption(match, capture, human.HandZone.Single(c => c.Card.Id == "EX1_312").Id);
        var dormant = human.BoardZone.Single(c => c.Card.Id == malorne);
        var history = NativeHistory(capture, cursor);
        Check(dormant.IsDormant && human.DeckZone.All(c => c.Card.Id != malorne) &&
            history.Any(row => SnapshotName(row) == malorne && SnapshotEntity(row) == dormant.Id) &&
            ReplayNativeEntityTags(history, dormant.Id).GetValueOrDefault((int)GameTag.DORMANT) == 1,
            "the Deathrattle publishes the Dormant Malorne actor on the board");
        AdmitFixture("monster-hunt-wild", malorne, human.PlayerId, capture.HistorySnapshots(), match.Game);
    }
}
