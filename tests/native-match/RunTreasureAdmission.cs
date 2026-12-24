using System;
using System.Collections.Generic;
using System.Linq;
using PegasusGame;
using SabberStoneCore.Actions;
using SabberStoneCore.Model;
using SabberStoneCore.Tasks.PlayerTasks;
using Minion = SabberStoneCore.Model.Entities.Minion;
using SabberStoneCore.Enums;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class Program
{
    private static void TrackerFacts()
    {
        var capture = new Capture();
        var match = new NativeMatch(capture.Send, Cards.FromId("HERO_08"), Enumerable.Repeat(Cards.FromId("CS2_182"), 30), 97) { StartingPlayer = 1 };
        match.Start();
        match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());
        var game = match.Game; var me = game.Player1; var them = game.Player2;
        var original = me.HandZone.First(card => card.Card.Id == "CS2_182");
        var wisp = HandProgressRules.TransformHeld(original, Cards.FromId("CS2_231"));
        Check(wisp.Id == original.Id && game.Process(PlayCardTask.Any(me, wisp)), "play transformed starting card without changing entity id");
        // An in-place deck transform (like Envoy of the Glade) drawn afterwards must not credit Drawn to the original card.
        int drawnBeforeDeckTransform = match.CardStats.Drawn.Count;
        var deckCard = me.DeckZone[0];
        Generic.ChangeEntityBlock(me, deckCard, Cards.FromId("CS2_231"), true);
        var drawnDeckCard = Generic.Draw(me, deckCard);
        Check(drawnDeckCard.Id == deckCard.Id && drawnDeckCard.Card.Id == "CS2_231"
            && match.CardStats.Drawn.Count == drawnBeforeDeckTransform,
            "drawing a deck-transformed starting card does not credit Drawn to the original card");
        them.Hero.Card = Cards.FromId(them.BaseClass == CardClass.MAGE ? "HERO_01" : "HERO_08");
        Check(match.CardStats.OpponentClass == them.BaseClass.ToString() && match.CardStats.Played.Count == 0,
            "matchup uses the starting hero class and does not credit the original hand card for the transformed play");

        var ogre = (Minion)SabberStoneCore.Model.Entities.Entity.FromCard(them, Cards.FromId("CS2_200"));
        Generic.SummonBlock(game, ogre, -1, null);
        Check(Generic.TransformBlock(them, Cards.FromId("CS2_tk1"), ogre), "Polymorph fixture");
        var sheep = them.BoardZone.Interactable.Single(m => m.Card.Id == "CS2_tk1");
        Check(Generic.ReturnToHandBlock(them, sheep), "return public Sheep");
        sheep[TemporaryRules.Temporary] = 1;
        // Private returns can rotate the client actor independently of the engine entity.
        var alias = (int)typeof(NativeMatch).GetMethod("NewPrivateReturnId", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            .Invoke(match, new object[] { sheep.Id, them.PlayerId });
        var chips = new Dictionary<int, Chip>();
        // Hidden Temporary tags that native transport never exposed must not leak into OpponentHandChips.
        OpponentHandChips.Collect(game, match, chips);
        Check(!chips.ContainsKey(sheep.Id) && chips.TryGetValue(alias, out var hiddenChip) && !hiddenChip.Tags.Contains(ChipTag.Temporary)
            && hiddenChip.Detail.Contains("It is Sheep."), "wire actor keeps last public form without leaking hidden Temporary");
        // Once native transport exposes GHOSTLY on the visible entity, the red Temporary chip appears.
        var clientTags = (Dictionary<int, Dictionary<int, int>>)typeof(NativeMatch)
            .GetField("clientTransportTags", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(match);
        clientTags[sheep.Id] = new Dictionary<int, int> { [(int)GameTag.GHOSTLY] = 1 };
        chips.Clear();
        OpponentHandChips.Collect(game, match, chips);
        Check(!chips.ContainsKey(sheep.Id) && chips.TryGetValue(alias, out var visibleChip) && visibleChip.Tags.Contains(ChipTag.Temporary)
            && visibleChip.Detail.Contains("It is Sheep."), "wire actor shows Temporary when exposed by native transport");
        // Privately transforming an opponent opening-hand card into The Coin must not leak "Coin" onto its chip.
        var realCoin = them.HandZone.Single(c => c.Card.Id == "GAME_005");
        var hiddenNonCoin = them.HandZone.First(c => c.Id != realCoin.Id && c.Id != sheep.Id);
        var transformedCoin = HandProgressRules.TransformHeld(hiddenNonCoin, Cards.FromId("GAME_005"));
        chips.Clear();
        OpponentHandChips.Collect(game, match, chips);
        Check(chips.TryGetValue(realCoin.Id, out var coinChip) && coinChip.Label == "Coin", "real second-player Coin keeps Coin chip");
        Check(chips.TryGetValue(transformedCoin.Id, out var fakeCoinChip) && fakeCoinChip.Label != "Coin",
            "privately transformed opening-hand Coin must not leak Coin chip");
        Console.WriteLine("PASS tracker facts: transformed play/draw, base class, transport-visible Temporary, and hidden Coin privacy");
    }

    private static void RunTreasureAdmission(string onlyCard = null)
    {
        if (onlyCard == null || onlyCard == "EX1_407") MillhouseBrawlAdmission();
        foreach (string id in new[] { "LOOTA_834", "LOOTA_836", "LOOTA_805", "LOOTA_813", "LOOTA_843", "LOOTA_820", "LOOTA_839", "EX1_279" })
        {
            if (onlyCard != null && onlyCard != id) continue;
            bool takeover = id == "EX1_279";
            var encounter = new EncounterSpec {
                PlayerHero = "HERO_08", PlayerDeck = MageRunDeck.Split(','), PlayerStartingHealth = 25,
                PlayerHand = new[] { id }, NpcHero = takeover ? "LOOTA_BOSS_15h" : "LOOTA_BOSS_18h",
                NpcDeck = GiantRatDeck.Split(','), NpcBoard = new[] { "CS2_120", "CS2_171" },
                NpcCoin = false, FirstPlayer = 1, MissionId = 2663,
            };
            var capture = new Capture();
            var match = new NativeMatch(capture.Send, "warrior", "warrior", 4242) {
                Encounter = encounter, DebugScenario = DebugScenario.Parse("humanMana=10\nhumanSeat=first"), BotTrace = _ => { },
            };
            match.Start();
            Check(match.PlayerDeckName == "Dungeon Run", "run tracker must not display the placeholder Warrior deck");
            match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());

            var game = match.Game;
            var human = game.Player1;
            var boss = game.Player2;
            var card = human.HandZone.Single(other => other.Card.Id == id);
            var minion = boss.BoardZone.First();
            int hand = human.HandZone.Count;
            var previousDeck = human.DeckZone.Select(other => other.Id).ToHashSet();
            if (takeover)
            {
                boss.Hero.Damage = boss.Hero.BaseHealth - 10;
                FlushFieldHistory(match);
            }
            var options = capture.Last<AllOptions>(14);
            int play = options.Options.FindIndex(option => option.MainOption?.Id == card.Id);
            Check(play >= 0, "run admission offers " + id);
            int target = takeover ? boss.Hero.Id : id is "LOOTA_805" or "LOOTA_813" ? minion.Id : 0;
            match.SendOption(options.Id, play, target, -1, 0);

            bool resolved = id switch {
                "LOOTA_834" => human.HandZone.Count == hand + 2,
                "LOOTA_836" => human.HandZone.IsFull,
                "LOOTA_805" => minion.Controller == human,
                "LOOTA_813" => human.BoardZone.Any(copy => copy.Card.Id == minion.Card.Id && copy.Id != minion.Id),
                "LOOTA_843" => boss.BoardZone.IsEmpty && human.DeckZone.Any(shuffled => shuffled.Card.Id == id),
                "LOOTA_820" => human.DeckZone.Any(redealt => !previousDeck.Contains(redealt.Id)),
                "LOOTA_839" => human.BoardZone.Count > 0,
                "EX1_279" => game.State == State.RUNNING && boss.Hero.Card.Id == "LOOTA_BOSS_32h"
                    && game[GameTag.MISSION_EVENT] == 103,
                _ => false,
            };
            Check(resolved, "the run admission fixture exercises " + id);
            AdmitFixture("dungeon-run", id, human.PlayerId, capture.HistorySnapshots(), game);
        }
        MonsterHuntTreasureAdmission(onlyCard);
        MonsterHuntRoundOneAdmission(onlyCard);
        MonsterHuntRoundsTwoAndThreeAdmission(onlyCard);
        MonsterHuntLaterAdmission(onlyCard);
        MonsterHuntFinalAdmission(onlyCard);
        MonsterHuntWildAdmission(onlyCard);
    }

    private static void MillhouseBrawlAdmission()
    {
        var capture = new Capture();
        var match = new NativeMatch(capture.Send, "warrior", "warrior", 4242) {
            Encounter = new EncounterSpec {
                PlayerHero = "HERO_01", PlayerDeck = MageRunDeck.Split(','),
                PlayerHand = new[] { "CFM_653", "EX1_407" },
                NpcHero = "LOOTA_BOSS_19h", NpcDeck = Enumerable.Repeat("CS2_200", 15).ToArray(),
                FirstPlayer = 1, NpcCoin = false, MissionId = 2663,
            },
            DebugScenario = DebugScenario.Parse("humanMana=2\nnpcMana=2\nnpcHand=NEW1_029\nnpcPlayNext=NEW1_029"),
            BotTrace = _ => { },
        };
        match.Start();
        match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());
        CompleteNpcTurn(match, capture);

        var game = match.Game;
        var player = game.Player1;
        var brawl = player.HandZone.Single(card => card.Card.Id == "EX1_407");
        var hiredGun = player.HandZone.Single(card => card.Card.Id == "CFM_653");
        int Find(AllOptions options, IPlayable card) => options.Options.FindIndex(o => o.MainOption?.Id == card.Id);
        var before = capture.Last<AllOptions>(14);
        Check(game.Player2.BoardZone.Single().Card.Id == "NEW1_029" && brawl.Cost == 0 && Find(before, brawl) < 0,
            "#482 Millhouse makes Brawl free but the client gets no Brawl option while only Millhouse is in play");
        int hiredGunIndex = Find(before, hiredGun);
        Check(hiredGunIndex >= 0, "#482 client gets the Hired Gun option");
        match.SendOption(before.Id, hiredGunIndex, 0, -1, 1);
        var after = capture.Last<AllOptions>(14);
        int brawlIndex = Find(after, brawl);
        Check(after.Id != before.Id && player.RemainingMana == 0 && brawlIndex >= 0
            && after.Options[brawlIndex].MainOption.Targets.Count == 0,
            "#482 the next native options offer untargeted Brawl after Hired Gun spends the remaining mana");
        match.SendOption(after.Id, brawlIndex, 0, -1, 0);
        Check(brawl.Zone == player.GraveyardZone && player.RemainingMana == 0,
            "#482 the published native Brawl option executes for zero mana");
        Check(AdmitFixture("dungeon-run", "EX1_407", player.PlayerId, capture.HistorySnapshots(), game).Count == 0,
            "#482 Dungeon Run Brawl packet admission");
        Console.WriteLine("PASS #482 native Millhouse/Brawl: offer refresh, zero-mana play, R1-R7");
    }

    private static void MonsterHuntRoundsTwoAndThreeAdmission(string onlyCard)
    {
        var fixtures = new (string Suffix, string PlayerMinion, string BossMinion, bool TargetPlayer, bool TargetBoss)[] {
            ("22", "CS2_182", null, true, false),    // Shank
            ("23", null, "GVG_065", false, true),   // Chuck
            ("29", "CS2_231", null, false, false),  // Infatuation
            ("31", null, null, false, false),       // Splinter
            ("32", "CS2_182", null, false, false),  // Unstable Growth
            ("36", "CS2_182", null, false, false),  // Witch's Kiss
            ("37", null, null, false, false),       // It's Raining Fin
            ("38", null, null, false, false),       // Call of the Raven
            ("43", "FP1_007", "FP1_007", false, false), // Grave Mistake
            ("44", "CS2_231", null, true, false),   // Hollow Needle
            ("45", null, null, false, false),       // Poisoned Drink
            ("66", "CS2_179", null, true, false),   // Silence
        };
        foreach (var fixture in fixtures)
        {
            string id = "GILA_BOSS_" + fixture.Suffix + "p";
            if (onlyCard != null && id != onlyCard) continue;
            bool cultist = fixture.Suffix == "45";
            var encounter = new EncounterSpec {
                PlayerHero = "GILA_600h", PlayerDeck = MageRunDeck.Split(','), PlayerStartingHealth = 20,
                PlayerHand = cultist ? new[] { "EX1_050" } : null,
                PlayerBoard = fixture.PlayerMinion == null ? new[] { "GILA_601" } : new[] { "GILA_601", fixture.PlayerMinion },
                NpcHero = "GILA_BOSS_" + fixture.Suffix + "h",
                NpcDeck = Enumerable.Repeat(fixture.Suffix == "37" ? "EX1_509" : "CS2_182", 15).ToArray(),
                NpcBoard = fixture.BossMinion == null ? null : new[] { fixture.BossMinion },
                NpcStartingMana = 3, NpcCoin = false, FirstPlayer = 1, MissionId = 2706, BoardId = 64, NpcCardBack = 131,
            };
            var capture = new Capture();
            var match = new NativeMatch(capture.Send, "warrior", "warrior", 4242) {
                Encounter = encounter, DebugScenario = cultist ? DebugScenario.Parse("humanMana=10") : null, BotTrace = _ => { },
            };
            match.Start();
            match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());
            var game = match.Game;
            var human = game.Player1;
            var boss = game.Player2;
            if (cultist)
            {
                int humanBefore = human.Hero.Health, bossBefore = boss.Hero.Health;
                var oracle = human.HandZone.Single(card => card.Card.Id == "EX1_050");
                SendCardOption(match, capture, oracle.Id);
                Check(human.Hero.Health == humanBefore - 2 && boss.Hero.Health == bossBefore - 2,
                    "Poisoned Drink deals one damage per Coldlight Oracle draw on both sides");
                AdmitFixture("monster-hunt", id, human.PlayerId, capture.HistorySnapshots(), game);
                continue;
            }
            SendEndTurn(match, capture);
            int humanHealth = human.Hero.Health, bossHealth = boss.Hero.Health, deck = boss.DeckZone.Count, hand = boss.HandZone.Count;
            Minion friendly = human.BoardZone.SingleOrDefault(minion => minion.Card.Id != "GILA_601");
            Minion enemy = boss.BoardZone.SingleOrDefault();
            if (fixture.Suffix == "44")
            {
                boss.Hero.Damage = 5;
                FlushFieldHistory(match);
            }
            int? target = fixture.TargetPlayer ? friendly.Id : fixture.TargetBoss ? enemy.Id : null;
            var task = boss.Options().Single(option => option.PlayerTaskType == PlayerTaskType.HERO_POWER && option.Target?.Id == target);
            match.ActNpc(new GoldenDecision(BotAction.From(task), 0, 1, 1, "Exhausted", null, null));
            bool resolved = fixture.Suffix switch {
                "22" => friendly.Damage == 1 && boss.HandZone.Count == hand + 1,
                "23" => enemy.Zone == boss.GraveyardZone && human.Hero.Health == humanHealth - 4,
                "29" => friendly.Controller == boss && friendly.Zone == boss.BoardZone,
                "31" => boss.Hero.Health == bossHealth - 2 && boss.BoardZone.Single().Card.Id == "EX1_158t",
                "32" => friendly.AttackDamage == 5 && friendly.Health == 6,
                "36" => human.BoardZone.Any(minion => minion.Card.Id == "hexfrog" && minion.HasTaunt),
                "37" => boss.HandZone.Count == hand + 3 && boss.DeckZone.Count == deck - 3,
                "38" => boss.HandZone.Count == hand + 1 && boss.DeckZone.Count == deck,
                "43" => human.BoardZone.Count(minion => minion.Card.Id == "FP1_007t") == 2
                    && boss.BoardZone.Count(minion => minion.Card.Id == "FP1_007t") == 2,
                "44" => friendly.Zone == human.GraveyardZone && boss.Hero.Damage == 2,
                "66" => friendly.IsSilenced && !friendly.HasTaunt,
                _ => false
            };
            var cannon = human.BoardZone.Single(minion => minion.Card.Id == "GILA_601");
            Check(resolved && cannon.AttackDamage == 0 && cannon.Health == 3, "the native run fixture exercises " + id);
            AdmitFixture("monster-hunt", id, human.PlayerId, capture.HistorySnapshots(), game);
        }
    }

    private static void MonsterHuntRoundOneAdmission(string onlyCard)
    {
        var bosses = new[] {
            (Hero: "GILA_BOSS_20h", Power: "GILA_BOSS_20p"),
            (Hero: "GILA_BOSS_65h", Power: "GILA_BOSS_65p"),
            (Hero: "GILA_BOSS_21h", Power: "GILA_BOSS_21p")
        };
        foreach (var boss in bosses)
        {
            if (onlyCard != null && onlyCard != boss.Power) continue;
            bool gobbles = boss.Hero == "GILA_BOSS_65h";
            var encounter = new EncounterSpec {
                PlayerHero = "GILA_900h", PlayerDeck = MageRunDeck.Split(','), PlayerStartingHealth = 10,
                PlayerHand = gobbles ? new[] { "CS2_029" } : null,
                NpcHero = boss.Hero, NpcDeck = Enumerable.Repeat("CS2_182", 10).ToArray(),
                NpcBoard = gobbles ? new[] { "DS1_178" } : null, NpcStartingMana = 1,
                NpcCoin = false, FirstPlayer = 1, MissionId = 2706, BoardId = 64, NpcCardBack = 131,
            };
            var capture = new Capture();
            var match = new NativeMatch(capture.Send, "warrior", "warrior", 4242) {
                Encounter = encounter, DebugScenario = DebugScenario.Parse("humanMana=10\nhumanSeat=first"), BotTrace = _ => { },
            };
            match.Start();
            match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());
            var game = match.Game;
            var opponent = game.Player2;
            int packetCursor = capture.WirePackets.Count;
            if (gobbles)
            {
                int hand = opponent.HandZone.Count;
                int fireball = game.Player1.HandZone.First(card => card.Card.Id == "CS2_029").Id;
                SendCardOption(match, capture, fireball, opponent.BoardZone.Single().Id);
                Check(opponent.BoardZone.IsEmpty && opponent.HandZone.Count == hand + 1,
                    "Starving triggers a native draw after a friendly Beast dies");
            }
            else
            {
                SendEndTurn(match, capture);
                var task = opponent.Options().Single(option => option.PlayerTaskType == PlayerTaskType.HERO_POWER);
                match.ActNpc(new GoldenDecision(BotAction.From(task), 0, 1, 1, "Exhausted", null, null));
                Check(boss.Hero == "GILA_BOSS_20h"
                    ? opponent.HandZone.OfType<Minion>().Count(minion => minion.AttackDamage == 5 && minion.Health == 6) == 1
                    : opponent.Hero.AttackDamage == 2, "the native boss power resolves for " + boss.Hero);
            }
            Check(capture.HistorySnapshots(packetCursor).Any(), boss.Hero + " emits native history for the boss power");
            AdmitFixture("monster-hunt-round-one", boss.Power, opponent.PlayerId, capture.HistorySnapshots(), game);
        }
    }

    private static void MonsterHuntTreasureAdmission(string onlyCard = null)
    {
        foreach (string id in new[] { "GILA_510", "GILA_812", "GILA_804", "GILA_825", "GILA_913", "GILA_911", "GILA_900p" })
        {
            if (onlyCard != null && id != onlyCard) continue;
            bool rewind = id == "GILA_911", doubleTime = id == "GILA_913", temporalLoop = id == "GILA_900p";
            string playId = rewind || temporalLoop ? "CS2_029" : doubleTime ? "CS2_075" : id;
            var encounter = new EncounterSpec {
                PlayerHero = rewind || doubleTime || temporalLoop ? "GILA_900h" : "GILA_500h3",
                PlayerDeck = MageRunDeck.Split(','), PlayerStartingHealth = rewind ? 34 : 20,
                PlayerHand = id == "GILA_825" ? new[] { id, "CS2_029" } : new[] { playId },
                PlayerBoard = id == "GILA_825" ? new[] { "CS2_171", "CS2_182" } : null,
                PlayerLoadout = rewind ? new[] { id, "GILA_813" } : doubleTime ? new[] { id } : null,
                NpcHero = "LOOTA_BOSS_18h", NpcDeck = GiantRatDeck.Split(','), NpcBoard = new[] { "CS2_120", "CS2_171" },
                NpcCoin = false, FirstPlayer = 1, MissionId = 2706,
            };
            var capture = new Capture();
            string staging = "humanMana=10\nhumanSeat=first" + (rewind ? "\nhumanHeroDamage=29" : "");
            var match = new NativeMatch(capture.Send, "warrior", "warrior", 4242) {
                Encounter = encounter, DebugScenario = DebugScenario.Parse(staging), BotTrace = _ => { },
            };
            match.Start();
            match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());
            if (rewind)
            {
                SendHuntOption(match.Game.Player1.Hero.HeroPower.Id, 0);
                Check(match.Game.Player1.Hero.Health == 5, "Temporal Loop restores the staged Health before lethal damage");
            }
            int before = match.Game.Player2.Hero.Health;
            int carrier = id == "GILA_825" ? match.Game.Player1.BoardZone.First().Id : 0;
            int target = rewind ? match.Game.Player1.Hero.Id : temporalLoop ? match.Game.Player2.Hero.Id
                : id == "GILA_804" ? match.Game.Player2.BoardZone.First().Id : carrier;
            PlayHuntCard(playId, target);
            if (id == "GILA_510")
            {
                var choice = capture.Last<EntityChoices>(17);
                match.SendChoices(choice.Id, new List<int> { choice.Entities[0] });
            }
            if (id == "GILA_825") PlayHuntCard("CS2_029", carrier);
            if (temporalLoop)
            {
                Check(match.Game.Player2.Hero.Health == before - 6, "Fireball hits before the native Temporal Loop");
                SendHuntOption(match.Game.Player1.Hero.HeroPower.Id, 0);
            }
            var game = match.Game;
            var human = game.Player1;
            bool resolved = id switch {
                "GILA_510" => human.Hero.Weapon?.Card.Id == "GILA_500t" && human.HandZone.Any(card => card.Card.Id == id),
                "GILA_812" => human.BoardZone.IsFull,
                "GILA_804" => human.BoardZone.Single().Health == 10 && human.BoardZone.Single().AttackDamage == 10,
                "GILA_825" => human.BoardZone.Single().AttackDamage == 6,
                "GILA_913" => game.Player2.Hero.Health == before - 6,
                "GILA_911" => human.Hero.Health == 34 && human.AppliedEnchantments.Any(actor => actor.Card.Id == "GILA_813e") &&
                    human.AppliedEnchantments.All(actor => actor.Card.Id != "GILA_911e") && capture.HistorySnapshots().SelectMany(packet => packet.List)
                    .Any(entry => entry.ResetGame != null && !entry.ResetGame.SourceIsRewind),
                "GILA_900p" => human.Hero.HeroPower.IsExhausted && game.Player2.Hero.Health == before &&
                    capture.HistorySnapshots().SelectMany(packet => packet.List)
                        .Any(entry => entry.ResetGame != null && !entry.ResetGame.SourceIsRewind),
                _ => false,
            };
            Check(resolved, "the native Monster Hunt admission fixture exercises " + id);
            AdmitFixture("monster-hunt", id, human.PlayerId, capture.HistorySnapshots(), game);

            void PlayHuntCard(string cardId, int targetId)
                => SendHuntOption(match.Game.Player1.HandZone.First(other => other.Card.Id == cardId).Id, targetId);

            void SendHuntOption(int sourceId, int targetId)
            {
                var options = capture.Last<AllOptions>(14);
                int play = options.Options.FindIndex(option => option.MainOption?.Id == sourceId);
                Check(play >= 0, "Monster Hunt admission offers " + id);
                match.SendOption(options.Id, play, targetId, -1, 0);
            }
        }
    }
}
