using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using PegasusGame;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using EngineEntity = SabberStoneCore.Model.Entities.Entity;

internal static partial class Program
{
    private static void CoopPrintedStats()
    {
        var capture = new Capture();
        var match = new NativeMatch(capture.Send, "mage", "warrior", 42) {
            Encounter = new EncounterSpec {
                Coop = true, HotSeat = true, FirstPlayer = 1, PlayerHero = "HERO_02", NpcHero = "HERO_09",
                PlayerDeck = Enumerable.Repeat("EX1_110", 30).ToArray(),
                NpcDeck = Enumerable.Repeat("CS2_182", 30).ToArray(),
                NpcBoard = new[] { "TB_CoOpv3_Boss" }
            }
        };
        match.Start();
        var hand = match.Game.Player1.HandZone.Where(c => c.Card.Id == "EX1_110").ToArray();
        Check(hand.Length == 3, "Cairne opening hand");
        foreach (var card in hand)
        {
            var shown = NativeHistory(capture).Select(row => row.HasFullEntity ? row.FullEntity : row.ShowEntity)
                .Last(row => row != null && row.Entity == card.Id && row.Name == "EX1_110");
            Check(card.Card.ATK == 5 && shown.DefTags.Any(t => t.Name == (int)GameTag.ATK && t.Value == 5),
                "Cairne has five printed Attack at mulligan");
        }
    }

    private static void CoopSeatTransport()
    {
        var capture = new Capture();
        CoopPrintedStats();
        var match = new NativeMatch(capture.Send, "mage", "mage", 42) {
            DebugScenario = DebugScenario.Parse("hotSeat=1\nhumanSeat=first"), StartingPlayer = 1 };
        match.Start();
        match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());
        SendEndTurn(match, capture);
        var game = match.Game;
        var owner = game.Player2;
        Check(match.LocalSeat == 2 && game.CurrentPlayer == owner, "handoff selects player two");

        void Play(string id, int position = 0)
        {
            owner.BaseMana = 10;
            owner.UsedMana = 0;
            var source = Generic.DrawCard(owner, Cards.FromId(id));
            FlushFieldHistory(match);
            typeof(NativeMatch).GetMethod("SendHumanOptions", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(match, null);
            var options = capture.Last<AllOptions>(14);
            int index = options.Options.FindIndex(o => o.MainOption?.Id == source.Id && o.MainOption.PowerKeyword == 0);
            Check(index >= 0, "seat two can play " + id);
            match.SendOption(options.Id, index, 0, -1, position);
        }

        Play("JAIL_877", 1);
        Play("CS2_182", 2);
        Check(owner.BoardZone.Interactable.Single(m => m.Card.Id == "CS2_182").ZonePosition == 1,
            "seat two minion placed after the location");
        foreach (string id in new[] { "CS2_120", "CS2_231", "CS2_172" })
        {
            var minion = (Minion)EngineEntity.FromCard(owner, Cards.FromId(id), zone: owner.BoardZone);
            minion.Destroy();
            game.DeathProcessingAndAuraUpdate();
        }
        FlushFieldHistory(match);
        Play("ICC_213");
        var discover = capture.Last<EntityChoices>(17);
        var wire = DeckDiscoverWireState(DeckDiscoverWireHistory(capture, 0));
        Check(discover.PlayerId == 2 && discover.Entities.Count > 1 && discover.Entities.All(id =>
            wire[id].Card == game.IdEntityDic[id].Card.Id), "seat two sees its private Eternal Servitude offers");
        int pick = owner.Choice.Choices.First();
        var recovered = match.ValidateRecoveryChoice(discover.Id, new[] { pick });
        match.SendChoices(discover.Id, recovered.ToList());
        Check(owner.Choice == null, "seat two recover-choice resolves");

        Play("TIME_770");
        var target = capture.Last<EntityChoices>(17);
        Check(target.PlayerId == 2 && target.ChoiceType == (int)ChoiceType.TARGET && ChoiceWireTag(capture, target.Source, 1508) > 0,
            "seat two hand target carries the native capability");
        match.SendChoices(target.Id, new List<int> { target.Entities.First() });
        Check(owner.Choice == null, "seat two hand target settles");

        System.Action stale = null;
        bool dismissed = false;
        match.HandoverPrompt = (_, proceed) => stale = proceed;
        match.DismissHandover = () => dismissed = true;
        SendEndTurn(match, capture);
        Check(match.HandoverPending && stale != null, "next handoff is waiting");
        match.Concede();
        stale();
        Check(dismissed && !match.HandoverPending && match.LocalSeat == 2 && game.State == State.COMPLETE,
            "concede dismisses the handoff and a stale Continue cannot advance the match");
    }
}
