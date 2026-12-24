using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using PegasusGame;
using SabberStoneCore.Enums;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class Program
{
    private static void MonsterHuntFinalAdmission(string onlyCard)
    {
        const string timeline = "GILA_BOSS_48t", shaw = "GILA_400h";
        if (onlyCard == null || onlyCard == timeline)
        {
            var (match, capture) = StartMonsterHuntFinal("GILA_900h", "GILA_BOSS_48h", 2706, null,
                debug: "npcMana=10\nnpcOpeningHand=GILA_BOSS_48t,CS2_182,CS2_182,CS2_182");
            var game = match.Game;
            game.Player1.Hero.Damage = 11;
            game.Player2.Hero.Damage = 6;
            FlushFieldHistory(match);
            SendEndTurn(match, capture);
            int reused = game.Player1.HandZone.First().Id;
            Dictionary<int, int> Cache(string field) => (Dictionary<int, int>)typeof(NativeMatch)
                .GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(match);
            var premiums = Cache("derivedPremiums");
            var temporaryOrigins = Cache("temporaryHandOrigins");
            premiums[reused] = 2;
            temporaryOrigins[reused] = game.Player2.PlayerId;
            var play = game.Player2.Options().First(option => option.Source?.Card.Id == timeline);
            match.ActNpc(new GoldenDecision(BotAction.From(play), 0, 1, 1, "Exhausted", null, null));
            Check(game.IdEntityDic.ContainsKey(reused) && !premiums.ContainsKey(reused) && !temporaryOrigins.ContainsKey(reused),
                "Alternate Timeline discards derived presentation state for reused IDs");
            var history = NativeHistory(capture, 0).ToList();
            int resetIndex = history.FindIndex(row => row.HasResetGame && !row.ResetGame.SourceIsRewind);
            Check(game.Turn == 1 && game.Player1.Hero.Health == 19 && game.Player2.Hero.Health == 60 &&
                resetIndex >= 0,
                "Monster Hunt native Alternate Timeline reset and retained health");
            Check(history[resetIndex].ResetGame.CreateGame.GameEntity.Tags.Any(tag =>
                tag.Name == (int)GameTag.NEXT_STEP && tag.Value == (int)Step.MAIN_START) &&
                history.Skip(resetIndex + 1).Any(row => row.HasTagChange && row.TagChange.Entity == game.Id &&
                    row.TagChange.Tag == (int)GameTag.NEXT_STEP && row.TagChange.Value == (int)Step.MAIN_ACTION),
                "Monster Hunt native reset completes the mission turn-start input transition");
            Check(capture.Last<AllOptions>(14) != null, "Monster Hunt reset offers the hunter new options");
            AdmitFixture("monster-hunt-finals", timeline, game.Player1.PlayerId, capture.HistorySnapshots(), game);
        }

        string[] swaps = { "GILA_900h2", "GILA_600h2", "GILA_500h4" };
        if (onlyCard == null || swaps.Contains(onlyCard) || onlyCard == shaw)
        {
            var (match, capture) = StartMonsterHuntFinal(shaw, "GILA_BOSS_61h", 2821, swaps, "humanMana=10");
            var human = match.Game.Player1;
            void Pick(int option)
            {
                var offers = capture.Last<EntityChoices>(17);
                Check(offers.Entities.Count == 3, "Hagatha's fixed passive offer has exactly three cards");
                match.SendChoices(offers.Id, new List<int> { offers.Entities[option] });
            }
            Pick(1);
            for (int i = 0; i < swaps.Length; i++)
            {
                string id = swaps[i];
                var source = human.HandZone.Single(c => c.Card.Id == id);
                var before = human.Hero;
                human.UsedMana = 0;
                FlushFieldHistory(match);
                typeof(NativeMatch).GetMethod("SendHumanOptions",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(match, null);
                var options = capture.Last<AllOptions>(14);
                var index = options.Options.FindIndex(option => option.MainOption?.Id == source.Id);
                Check(index >= 0, "native hero option for " + id);
                match.SendOption(options.Id, index, 0, -1, 0);
                Check(human.Hero.Id == source.Id && human.Hero.Armor == (i + 1) * 5,
                    "the native hero swap installs in PLAY before the passive prompt");
                Pick(i == 2 ? 2 : 1);
                Check(human.Hero.Id == source.Id && human.Hero.Armor == (i + 1) * 5,
                    "the native passive choice keeps the installed hero and resolves its package");
            }
            Check(human.BoardZone.Any(m => m.Card.Id == "GILA_601"), "native Darius swap keeps his Cannon in play");
            AdmitFixture("monster-hunt-finals", onlyCard ?? "GILA_500h4", human.PlayerId, capture.HistorySnapshots(), match.Game);
        }
    }

    private static (NativeMatch Match, Capture Capture) StartMonsterHuntFinal(string hero, string boss, int mission,
        string[] playerHand, string debug = null)
    {
        var encounter = new EncounterSpec {
            PlayerHero = hero, PlayerStartingHealth = 30, PlayerDeck = MageRunDeck.Split(','),
            PlayerHand = playerHand, NpcHero = boss, NpcDeck = Enumerable.Repeat("CS2_182", 30).ToArray(),
            NpcCoin = false, FirstPlayer = 1, MissionId = mission, BoardId = 64, NpcCardBack = 131
        };
        var capture = new Capture();
        var match = new NativeMatch(capture.Send, "mage", "mage", 4242) {
            Encounter = encounter, DebugScenario = debug == null ? null : DebugScenario.Parse(debug), BotTrace = _ => { }
        };
        match.Start();
        match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());
        return (match, capture);
    }
}
