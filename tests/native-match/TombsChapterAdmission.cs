using System;
using System.Collections.Generic;
using System.Linq;
using PegasusGame;
using SabberStoneCore.Actions;
using SabberStoneCore.CardSets.Client.Adventures.SharedAdventure;
using SabberStoneCore.CardSets.Client.Adventures.TombsOfTerror;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using EngineGame = SabberStoneCore.Model.Game;

internal static partial class Program
{
    private static void TombsChapterAdmission()
    {
        int first = admissionResults.Count;
        foreach (int mission in new[] { 3438, 3439 }) BazaarBobWire(TombsCampaign.Host, mission);
        foreach (int mission in new[] { 3432, 3437 }) TombsRelayWire(TombsCampaign.Team, mission);
        foreach (string twist in new[] { "ULDA_802", "ULDA_803", "ULDA_804" })
            foreach (int seat in new[] { 1, 2 }) TombsTwistWire(twist, twist, seat);
        MurlocPlagueAdmission("ULDA_801");
        SurpriseDrawAdmission("ULDA_801t");
        foreach (string card in new[] { "ULDA_BOSS_67p1", "ULDA_BOSS_67p2", "ULDA_BOSS_67p3", "ULDA_BOSS_67t", "ULDA_033" })
            foreach (int seat in new[] { 1, 2 }) TombsSanctumWire(card, seat);
        foreach (string card in new[] { "ULD_172", "ULD_715", "ULD_718", "ULD_707" })
            Check(AdmitPlagueLordPhase(card), "missing Plague Lord spell fixture " + card);
        foreach (string lord in new[] { "ULDA_BOSS_39h", "ULDA_BOSS_38h", "ULDA_BOSS_37h", "ULDA_BOSS_40h" })
            foreach (string hero in new[] { lord, lord + "2", lord + "3" })
                Check(AdmitPlagueLordPhase(hero), "missing Plague Lord phase fixture " + hero);
        var results = admissionResults.Skip(first).ToArray();
        foreach (var group in results.GroupBy(r => (r.Family, r.Card)))
        {
            // The two asymmetric fixtures record one side each at the same mission.
            if (group.Key.Family is "tombs-bazaar-host" or "tombs-bazaar-visitor" or "tombs-relay-player-choice" or "tombs-relay-boss-lethal")
                Check(group.Count() == 2, "missing Normal or Heroic fixture for " + group.Key);
            else Check(group.Select(r => r.Seat).Distinct().Count() == 2, "missing paired Tombs seat for " + group.Key);
        }
        Check(results.Select(r => r.Family).Distinct().Count() == 10 && results.Length >= 60,
            "Tombs admission ran all chapter, tavern, phase, and relay fixture families");
    }

    private static void TombsAdmit(string family, string card, int seat, IEnumerable<PegasusGame.PowerHistory> packets, EngineGame game)
    {
        var sent = packets.ToArray();
        Check(seat is 1 or 2 && sent.Any(packet => packet.List.Count > 0), "empty Tombs history fixture " + family + "/" + card);
        AdmitFixture(family, card, seat, sent, game);
    }

    private static bool TombsVisible(Capture capture, int entity, string id) =>
        History(capture, 0).Any(row => SnapshotEntity(row) == entity && SnapshotName(row) == id);

    private static RunEngine TombsFixtureEngine(RunDifficulty difficulty)
    {
        NpcWorldJson.Parser ??= MiniJSON.Json.Deserialize;
        var definition = TombsCampaign.Load();
        return new RunEngine(RunAdmission.Evaluate(definition,
            id => Cards.TryFromId(id, out var card) && card.Implemented, id => Cards.TryFromId(id, out _)), difficulty: difficulty);
    }

    private static bool TombsWireTag(List<PowerHistoryData> history, int entity, GameTag tag, int value) =>
        history.Any(e => e.HasTagChange && e.TagChange.Entity == entity && e.TagChange.Tag == (int)tag && e.TagChange.Value == value
            || SnapshotEntity(e) == entity && SnapshotTag(e, tag) == value);

    private static void BazaarBobWire(string id, int scenario)
    {
        var engine = TombsFixtureEngine(scenario == 3439 ? RunDifficulty.Heroic : RunDifficulty.Normal);
        var chapter = engine.Definition.Chapters[1];
        var explorer = TombsCampaign.Explorers[1];
        var run = engine.Start(explorer.Class, explorer.Hero, 1337, chapterId: chapter.Id,
            loadout: new RunLoadout { HeroId = explorer.Hero, HeroPowerId = explorer.Powers[0], SignatureTreasureId = explorer.Treasures[0] },
            starterDeck: Enumerable.Repeat("CS2_182", 10).ToArray());
        run.BossesDefeated = 3;
        run.PendingTavernId = "first-visit";
        var capture = new Capture();
        var match = new NativeMatch(capture.Send, "paladin", "mage", 1337) { Encounter = engine.NextEncounter(run).ToSpec(engine.Definition) };
        match.Start();
        var game = match.Game;
        var host = game.Player2;
        var player = game.Player1;
        var opening = History(capture, 0);
        Check(host.Hero.Card.Id == id && host.HeroPowerDisabled && host.BoardZone.Count == 4 && host.BoardZone.All(m =>
            opening.Any(e => SnapshotEntity(e) == m.Id && SnapshotName(e) == m.Card.Id)), "Bob's seat offers four visible guests at the bazaar");
        TombsAdmit("tombs-bazaar-host", id, 2, capture.HistorySnapshots(), game);
        Check(player.HeroPowerDisabled && player.BoardZone.Count == 4 && player.HandZone.Count == 5 && player.BaseMana == 2,
            "Finley starts with two gold and five tavern spells");
        int cursor = capture.Packets.Count;
        SendEndTurn(match, capture);
        Check(game.State == State.COMPLETE && player.PlayState == PlayState.WON && TombsWireTag(History(capture, cursor), player.Id,
            GameTag.PLAYSTATE, (int)PlayState.WON), "leaving through the client's end-turn option records the explorer's win");
        TombsAdmit("tombs-bazaar-visitor", id, 1, capture.HistorySnapshots(), game);
    }

    private static void TombsTwistWire(string id, string twist, int seat)
    {
        var deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 20).ToList();
        var game = new EngineGame(new GameConfig { Player1HeroClass = CardClass.MAGE, Player2HeroClass = CardClass.MAGE,
            Player1Deck = deck, Player2Deck = deck.ToList(), Shuffle = false, SkipMulligan = true, StartPlayer = seat, History = true, RandomSeed = 1337,
            PreOpeningSetup = g => { TombsRules.InstallRun(g, 0); StartOfGameRules.AddLoadout(g.Player1, new[] { twist }); } });
        game.StartGame();
        var capture = new Capture();
        var match = new NativeMatch(capture.Send);
        typeof(NativeMatch).GetProperty(nameof(NativeMatch.Game)).SetValue(match, game);
        FlushFieldHistory(match);
        var owner = game.CurrentPlayer;
        if (twist == "ULDA_802")
        {
            LeaveBoardSummon(match, owner, "CS2_182");
            var last = LeaveBoardSummon(match, owner, "CS2_231");
            int health = owner.Opponent.Hero.Health, cursor = capture.Packets.Count;
            Check(game.Process(EndTurnTask.Any(owner)), "the attacking seat ends its turn");
            FlushFieldHistory(match);
            var rows = History(capture, cursor);
            Check(owner.Opponent.Hero.Health == health - last.AttackDamage &&
                rows.Any(e => e.HasPowerStart && e.PowerStart.Source == last.Id) &&
                TombsWireTag(rows, owner.Opponent.Hero.Id, GameTag.DAMAGE, owner.Opponent.Hero.Damage), "rightmost minion's attack and damage reach the wire");
        }
        else if (twist == "ULDA_803")
        {
            var target = LeaveBoardSummon(match, owner, "CS2_182");
            int cursor = capture.Packets.Count;
            Generic.DamageCharFunc(owner.Opponent.Hero, target, 1, false);
            game.DeathProcessingAndAuraUpdate();
            FlushFieldHistory(match);
            Check(target.AttackDamage == 5 && TombsWireTag(History(capture, cursor), target.Id, GameTag.ATK, 5), "damage on this seat sends the wrath attack bonus");
        }
        else
        {
            var tomb = owner.BoardZone.Single(m => m.Card.Id == "ULDA_804t");
            var enemyTomb = owner.Opponent.BoardZone.Single(m => m.Card.Id == "ULDA_804t");
            int before = tomb[GameTag.TAG_SCRIPT_DATA_NUM_1], enemyBefore = enemyTomb[GameTag.TAG_SCRIPT_DATA_NUM_1];
            var promised = Cards.FromAssetId(tomb[GameTag.ALTERNATE_MOUSE_OVER_CARD]);
            Check(before == promised.Cost && promised[GameTag.DEATHRATTLE] != 0, "a Deathrattle card appears on the tomb");
            int cursor = capture.Packets.Count;
            for (int i = 0; i < before; i++)
            {
                var sacrifice = LeaveBoardSummon(match, owner, "CS2_231");
                Generic.DamageCharFunc(owner.Opponent.Hero, sacrifice, 1, false);
                game.DeathProcessingAndAuraUpdate();
                FlushFieldHistory(match);
            }
            var raised = owner.BoardZone.Single(m => m.Card == promised);
            Check(enemyBefore == enemyTomb[GameTag.TAG_SCRIPT_DATA_NUM_1] &&
                History(capture, cursor).Any(e => SnapshotEntity(e) == raised.Id && SnapshotName(e) == promised.Id),
                "the player's tomb publicly releases the promised minion after friendly deaths");
        }
        TombsAdmit("tombs-chapter", id, owner.PlayerId, capture.HistorySnapshots(), game);
    }

    private static void TombsSanctumWire(string id, int seat)
    {
        var (match, capture) = AnimationMatch(botTurn: seat == 2);
        var game = match.Game;
        var owner = game.CurrentPlayer;
        int cursor = capture.Packets.Count;
        void UsePower(string power, Minion target)
        {
            AdventureHeroPowers.Replace(owner, owner.Hero, Cards.FromId(power));
            FlushFieldHistory(match);
            var option = owner.Options().OfType<HeroPowerTask>().Single(o => o.Target == target);
            Check(game.Process(option), "use the selected Sanctum hero power");
            FlushFieldHistory(match);
        }
        void Play(string cardId)
        {
            var card = Generic.DrawCard(owner, Cards.FromId(cardId));
            FlushFieldHistory(match);
            Check(game.Process(owner.Options().OfType<PlayCardTask>().First(o => o.Source == card)), "play " + cardId);
            FlushFieldHistory(match);
        }
        if (id is "ULDA_BOSS_67p1" or "ULDA_031" or "ULDA_032")
        {
            UsePower("ULDA_BOSS_67p1", LeaveBoardSummon(match, owner, "ULDA_031"));
            var ignited = owner.BoardZone.Single(m => m.Card.Id == "ULDA_032");
            var other = LeaveBoardSummon(match, owner.Opponent, "CS2_182");
            Generic.DamageCharFunc(owner.Hero, ignited, 6, false);
            game.DeathProcessingAndAuraUpdate();
            FlushFieldHistory(match);
            var golem = owner.BoardZone.Single(m => m.Card.Id == "ULDA_031");
            Check(other.Damage == 3 && History(capture, cursor).Any(e => SnapshotEntity(e) == golem.Id && SnapshotName(e) == golem.Card.Id),
                "the ignited golem deals three damage and summons a visible replacement");
        }
        else if (id is "ULDA_BOSS_67p2" or "ULDA_BOSS_67p2e")
        {
            UsePower("ULDA_BOSS_67p2", LeaveBoardSummon(match, owner.Opponent, "CS2_182"));
            int health = owner.Hero.Health;
            Check(game.Process(EndTurnTask.Any(owner)), "end the caster's turn");
            Check(owner.Hero.Health == health && game.Process(EndTurnTask.Any(owner.Opponent)), "the opponent has time to remove the curse");
            FlushFieldHistory(match);
            Check(owner.Hero.Health == health - 5 &&
                TombsWireTag(History(capture, cursor), owner.Hero.Id, GameTag.DAMAGE, owner.Hero.Damage), "the delayed curse hits and projects");
        }
        else if (id == "ULDA_BOSS_67p3")
        {
            AdventureHeroPowers.Replace(owner, owner.Hero, Cards.FromId(id));
            int health = owner.Hero.Health;
            Play("CS2_182");
            Check(owner.Hero.Health == health - 4 && TombsWireTag(History(capture, cursor), owner.Hero.Id, GameTag.DAMAGE, owner.Hero.Damage),
                "Soul Pyre sends the cost as damage to the acting seat");
        }
        else if (id == "ULDA_BOSS_67t")
        {
            Play(id);
            foreach (var god in new[] { "OG_042", "OG_133", "OG_134", "OG_280" })
            {
                var risen = owner.BoardZone.Single(m => m.Card.Id == god);
                Check(History(capture, cursor).Any(e => SnapshotEntity(e) == risen.Id && SnapshotName(e) == god), "visible Old God " + god);
            }
        }
        else
        {
            var lackey = LeaveBoardSummon(match, owner, "DAL_614");
            Play("ULDA_033");
            Check(lackey.Health == 4 && lackey.AttackDamage == 4 && TombsWireTag(History(capture, cursor), lackey.Id, GameTag.ATK, 4),
                "Rakanishu projects the empowered friendly Lackey");
        }
        TombsAdmit("tombs-sanctum", id, owner.PlayerId, capture.HistorySnapshots(), game);
    }

    private static void TombsRelayWire(string id, int scenario)
    {
        var engine = TombsFixtureEngine(scenario == 3437 ? RunDifficulty.Heroic : RunDifficulty.Normal);
        var run = engine.Start("MAGE", TombsCampaign.Team, 1337, chapterId: engine.Definition.Chapters.Last().Id);
        long Progress(string hero, string key) => TombsCampaign.Explorers.Any(e => e.Hero == hero && e.Counters[0] == key) ? 300 : 0;
        var capture = new Capture();
        var match = new NativeMatch(capture.Send, "mage", "mage", 1337) { Encounter = engine.NextEncounter(run, Progress).ToSpec(engine.Definition) };
        match.Start();
        void Pick(string cardId, int offerCount)
        {
            var shown = capture.Last<EntityChoices>(17);
            Check(shown.PlayerId == 1 && shown.Entities.Count == offerCount, "the client receives a selection of " + offerCount);
            var picked = shown.Entities.Single(entity => match.Game.IdEntityDic[entity].Card.Id == cardId);
            int cursor = capture.Packets.Count;
            match.SendChoices(shown.Id, new List<int> { picked });
            Check(capture.Packets.Skip(cursor).Any(e => e.Id == 13 && ((EntitiesChosen)e.Message).ChooseEntities.Entities.Contains(picked)),
                "the native client receives its selection acknowledgement for " + cardId);
        }
        Pick("ULDA_Reno", 4);
        Pick("ULDA_Reno_HP2", 2);
        var game = match.Game;
        Check(game.Player2.Hero.HeroPower.Cost == (scenario == 3437 ? 0 : 2), "Tekahn's initial Hero Power has the scenario's cost");
        Check(game.Player1.Hero.Card.Id == "ULDA_Reno" && game.Player1.Hero.HeroPower.Card.Id == "ULDA_Reno_HP2" && game.Player1.Hero.Health == 50 && game.Player1.HandZone.Count == 4,
            "the explorer's seat receives its chosen hero, power, health and opening cards");
        TombsAdmit("tombs-relay-player-choice", id, 1, capture.HistorySnapshots(), game);
        int bossCursor = capture.Packets.Count;
        Check(game.Process(EndTurnTask.Any(game.Player1)), "the boss's seat gets the turn");
        Generic.DamageCharFunc(game.Player2.Hero, game.Player1.Hero, 60, false);
        game.DeathProcessingAndAuraUpdate();
        FlushFieldHistory(match);
        Check(game.Player2.Hero.Card.Id == "ULDA_BOSS_67h" && game.Player1.Hero.IsImmune &&
            TombsWireTag(History(capture, bossCursor), game.Player1.Hero.Id, GameTag.IMMUNE, 1), "a lethal hit from Tekahn's seat announces the relay");
        int kept = game.Player1.HandZone.Count;
        Check(game.Process(EndTurnTask.Any(game.Player2)), "Tekahn ends his turn");
        FlushFieldHistory(match);
        typeof(NativeMatch).GetMethod("DriveUntilHumanInput", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(match, null);
        Pick("ULDA_Elise", 3);
        Pick("ULDA_Elise_HP1", 2);
        Check(game.Player1.Hero.Card.Id == "ULDA_Elise" && game.Player1.Hero.Health == 50 && game.Player1.HandZone.Count >= kept,
            "the player's chosen successor takes over and retains the hand");
        TombsAdmit("tombs-relay-boss-lethal", id, 2, capture.HistorySnapshots(), game);
    }
    private static void MurlocPlagueAdmission(string id)
    {
        foreach (int seat in new[] { 1, 2 })
        {
            var deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 20).ToList();
            var game = new SabberStoneCore.Model.Game(new GameConfig { Player1HeroClass = CardClass.MAGE, Player2HeroClass = CardClass.MAGE,
                Player1Deck = deck.ToList(), Player2Deck = deck.ToList(), Shuffle = false, StartPlayer = seat,
                RandomSeed = 1337, SkipMulligan = false, History = true,
                PreOpeningSetup = g => { TombsRules.InstallRun(g, 0); StartOfGameRules.AddLoadout(g.Player1, new[] { id }); } });
            game.StartGame();
            var capture = new Capture();
            var match = new NativeMatch(capture.Send);
            typeof(NativeMatch).GetProperty(nameof(NativeMatch.Game)).SetValue(match, game);
            FlushFieldHistory(match);
            foreach (var player in new[] { game.Player1, game.Player2 })
            {
                Check(!game.IdEntityDic.Values.Any(p => p.Card.Id == "ULDA_801t"), "no Surprises during mulligan");
                Check(game.Process(ChooseTask.Mulligan(player, new List<int>())), "exchange opening hand");
                FlushFieldHistory(match);
            }
            int cursor = capture.Packets.Count;
            game.MainBegin();
            FlushFieldHistory(match);
            var history = History(capture, cursor);
            foreach (var player in new[] { game.Player1, game.Player2 })
            {
                var surprise = game.IdEntityDic.Values.Single(p => p.Card.Id == "ULDA_801t" && p.Controller == player);
                Check(history.Any(e => e.HasPowerStart && e.PowerStart.Source == surprise[GameTag.CREATOR]),
                    "chapter spell is broadcast after both seats finish the mulligan");
            }
            TombsAdmit("tombs-chapter-mulligan", id, seat, capture.HistorySnapshots(), game);
        }
    }

    private static void SurpriseDrawAdmission(string id)
    {
        foreach (bool bot in new[] { false, true })
        {
            var (match, capture) = AnimationMatch(botTurn: bot);
            var owner = match.Game.CurrentPlayer;
            var card = SabberStoneCore.Model.Entities.Entity.FromCard(owner, Cards.FromId(id), zone: owner.DeckZone);
            FlushFieldHistory(match);
            int cursor = capture.Packets.Count;
            Generic.Draw(owner, card);
            FlushFieldHistory(match);
            var history = History(capture, cursor);
            var tinyfin = owner.BoardZone.Single(m => m[GameTag.CREATOR] == card.Id);
            Check(tinyfin.Card.Id == "LOEA10_3" && history.Any(e => SnapshotEntity(e) == tinyfin.Id && SnapshotName(e) == tinyfin.Card.Id),
                "first-round Surprise sends the visible Tinyfin to the board");
            Check(history.Any(e => e.HasPowerStart && e.PowerStart.Source == card.Id), "the drawn spell has its own trigger block");
            TombsAdmit("tombs-cast-when-drawn", id, owner.PlayerId, capture.HistorySnapshots(), match.Game);
        }
    }

}
