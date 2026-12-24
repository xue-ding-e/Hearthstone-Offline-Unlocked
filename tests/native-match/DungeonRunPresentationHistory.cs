using System;
using System.Linq;
using System.Reflection;
using System.Xml.Linq;
using PegasusGame;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using EngineEntity = SabberStoneCore.Model.Entities.Entity;
using EngineZone = SabberStoneCore.Enums.Zone;

internal static partial class Program
{
    [GroupProof("dungeon-run-presentation-history", ProofKind.Native)]
    private static void DungeonRunPresentationHistory()
    {
        FledglingChoiceBacks();
        FyrakkDiscoverDoesNotOpenPrompt();
        TwilightElderRitualHistory();
    }

    private static void FledglingChoiceBacks()
    {
        var (capture, match) = OpposingChoiceMatch();
        var game = match.Game;
        var boss = game.Player2;
        var fledgling = (Minion)EngineEntity.FromCard(boss, Cards.FromId("UNG_075"), zone: boss.BoardZone);
        fledgling.IsExhausted = false;
        FlushFieldHistory(match);
        InvokeProcess(match, MinionAttackTask.Any(boss, fledgling, game.Player1.Hero));
        FlushFieldHistory(match);
        var shown = capture.Last<EntityChoices>(17);
        var picks = boss.Choice.Choices.ToArray();
        Check(shown.HideChosen && shown.PlayerId == boss.PlayerId && shown.Source == fledgling.Id
            && shown.Entities.Count == 3 && !shown.Entities.Intersect(picks).Any(), "Fledgling deals three temporary NPC backs");
        OpposingChoiceHidden(capture, shown.Entities, "Fledgling");

        bool received = false;
        match.NativeOpposingChoiceReceived = id => id == shown.Id && received;
        int cursor = capture.Packets.Count;
        InvokeProcess(match, ChooseTask.Pick(boss, picks[0]));
        FlushFieldHistory(match);
        Check(game.IdEntityDic[picks[0]].Zone == boss.GraveyardZone && match.DeferredOpposingChosen == 1,
            "Adapt resolves to GRAVEYARD before a slow client registers its prompt");
        Check(!capture.Packets.Skip(cursor).Any(p => p.Id == 13) && !History(capture, cursor).Any(row =>
            shown.Entities.Any(id => IsZone(row, id, EngineZone.REMOVEDFROMGAME))), "backs survive until their choice is received");
        received = true;
        int receipt = capture.Packets.Count;
        InvokeProcess(match, EndTurnTask.Any(boss));
        FlushFieldHistory(match);
        var chosen = capture.Last<EntitiesChosen>(13);
        Check(capture.Packets[receipt].Message == chosen && chosen.ChooseEntities.Id == shown.Id
            && chosen.ChooseEntities.Entities.SequenceEqual(new[] { shown.Entities[0] }), "receipt acknowledges the picked back first");
        Check(shown.Entities.All(id => History(capture, receipt).Count(row => IsZone(row, id, EngineZone.REMOVEDFROMGAME)) == 1),
            "all Adapt backs retire after acknowledgement, including the selected back");
        Check(game.CurrentPlayer == game.Player1 && boss.Choice == null, "Fledgling choice closes before the next turn");
        capture.SerializeAll();
        Console.WriteLine("PASS #485 native: Fledgling Adapt, late receipt, all three backs retired");
    }

    private static void FyrakkDiscoverDoesNotOpenPrompt()
    {
        var (capture, match) = OpposingChoiceMatch();
        var game = match.Game;
        var boss = game.Player2;
        var original = game.OfflinePools;
        var xml = XDocument.Load("engine/SabberStoneCore/resources/Data/OfflinePoolCatalog.xml");
        var members = xml.Root.Element("Members");
        var ids = new[] { "FIR_920", "CORE_CS2_189", "CORE_EX1_011", "CORE_EX1_010" };
        members.ReplaceNodes(members.Elements("Card").Where(row => ids.Contains((string)row.Attribute("cardId"))).ToArray());
        var policy = (OfflinePoolPolicy)typeof(OfflinePoolPolicy).GetMethod("Parse", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
            .Invoke(null, new object[] { xml });
        var property = typeof(SabberStoneCore.Model.Game).GetProperty(nameof(game.OfflinePools));
        try
        {
            property.SetValue(game, policy.BuildManifest());
            var fyrakk = EngineEntity.FromCard(boss, Cards.FromId("FIR_959"), zone: boss.HandZone);
            FlushFieldHistory(match);
            int cursor = capture.Packets.Count;
            InvokeProcess(match, PlayCardTask.Any(boss, fyrakk));
            FlushFieldHistory(match);
            var generated = boss.HandZone.Where(card => ids.Skip(1).Contains(card.Card.Id)).Select(card => card.Id).ToArray();
            Check(generated.Length > 0 && boss.Choice == null, "Fyrakk auto-resolves Smoke Bomb and delivers its picks");
            Check(!capture.Packets.Skip(cursor).Any(p => p.Id is 13 or 17), "auto-resolved Discover emits no choice UI packets");
            var state = DeckDiscoverWireState(DeckDiscoverWireHistory(capture, 0));
            Check(generated.All(id => state[id] == ("", (int)EngineZone.HAND)), "generated picks arrive as ordinary hidden hand cards");
            capture.SerializeAll();
        }
        finally { property.SetValue(game, original); }
        Console.WriteLine("PASS #309 native: opponent Fyrakk auto-casts Discover with hidden hand delivery and no prompt");
    }

    private static void TwilightElderRitualHistory()
    {
        const string ritual = "test-elder-ritual";
        var savedPrefab = NativeMatch.CthunRitualPrefab;
        NativeMatch.CthunRitualPrefab = () => ritual;
        try
        {
            foreach (bool bot in new[] { false, true })
            {
                var (match, capture) = AnimationMatch(botTurn: bot);
                var owner = match.Game.CurrentPlayer;
                owner.BaseMana = 10;
                owner.UsedMana = 0;
                var elder = EngineEntity.FromCard(owner, Cards.FromId("OG_286"), zone: owner.HandZone);
                FlushFieldHistory(match);
                InvokeProcess(match, PlayCardTask.Any(owner, elder));
                FlushFieldHistory(match);
                for (int bonus = 1; bonus <= 3; bonus++)
                {
                    int cursor = capture.Packets.Count;
                    InvokeProcess(match, EndTurnTask.Any(owner));
                    FlushFieldHistory(match);
                    var rows = History(capture, cursor);
                    int start = rows.FindIndex(row => row.HasSubSpellStart && row.SubSpellStart.SpellPrefabGuid == ritual);
                    Check(start > 0 && rows[start].SubSpellStart.SourceEntityId == elder.Id && rows[start + 1].HasSubSpellEnd,
                        "each Elder trigger opens and closes one explicitly sourced ritual");
                    Check(rows.Take(start).Any(row => row.HasPowerStart && row.PowerStart.Source == elder.Id
                        && row.PowerStart.Type == HistoryBlock.Type.TRIGGER && row.PowerStart.TriggerKeyword == (int)GameTag.TRIGGER_VISUAL),
                        "Elder's trigger animation is present on every turn");
                    Check(rows.Take(start).Any(row => row.HasTagChange && row.TagChange.Entity == owner.Id
                        && row.TagChange.Tag == (int)GameTag.CTHUN_ATTACK_BUFF && row.TagChange.Value == bonus),
                        "cumulative ritual bonus precedes the animation");
                    InvokeProcess(match, EndTurnTask.Any(owner.Opponent));
                    FlushFieldHistory(match);
                }
                capture.SerializeAll();
            }
        }
        finally { NativeMatch.CthunRitualPrefab = savedPrefab; }
        Console.WriteLine("PASS #486 native: three sourced Twilight Elder rituals on each seat");
    }
}
