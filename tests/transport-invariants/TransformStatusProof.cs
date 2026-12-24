using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

namespace TransportInvariants;
using Entity = SabberStoneCore.Model.Entities.Entity;
using Game = SabberStoneCore.Model.Game;

internal static class TransformStatusProof
{
    internal static void Run()
    {
        var filler = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList();
        var game = new Game(new GameConfig { StartPlayer = 1, Shuffle = false, SkipMulligan = true, History = true,
            Player1Deck = filler, Player2Deck = filler });
        game.StartGame();
        NativeSession session = null;
        var match = new NativeMatch((id, packet) => session.Receive(id, packet));
        typeof(NativeMatch).GetProperty(nameof(NativeMatch.Game)).SetValue(match, game);
        session = new(match);
        session.Flush();
        var player = game.CurrentPlayer;
        player.BaseMana = 10;
        var victim = (Minion)Entity.FromCard(player.Opponent, Cards.FromId("CS2_182"), zone: player.Opponent.BoardZone);
        victim.Silence();
        victim.IsFrozen = true;
        victim.Damage = 1;
        var hex = Generic.DrawCard(player, Cards.FromId("EX1_246"));
        session.Flush();
        var shown = session.Client.Entities[victim.Id];
        SelfChecks.Check(shown.Get(GameTag.FROZEN) == 1 && shown.Get(GameTag.DAMAGE) == 1 && shown.Get(GameTag.SILENCED) == 1,
            "#726 wire starts with a Frozen, damaged, Silenced minion");
        var position = shown.Get(GameTag.ZONE_POSITION);
        session.Packets.Clear();

        session.Process(PlayCardTask.Any(player, hex, victim));
        var change = session.Packets.Where(p => p.Id == 19).SelectMany(p =>
        {
            var history = new PegasusGame.PowerHistory();
            using var stream = new MemoryStream(Convert.FromBase64String(p.Base64));
            history.Deserialize(stream);
            return history.List;
        }).Single(row => row.HasChangeEntity && row.ChangeEntity.Entity == victim.Id).ChangeEntity;

        foreach (var tag in new[] { GameTag.FROZEN, GameTag.DAMAGE, GameTag.SILENCED })
            SelfChecks.Check(change.Tags.Any(t => t.Name == (int)tag && t.Value == 0), "#726 native CHANGE_ENTITY resets " + tag);
        SelfChecks.Check(!victim.IsFrozen && change.Name == "hexfrog" && shown.CardId == "hexfrog"
            && shown.Get(GameTag.FROZEN) == 0 && shown.Get(GameTag.DAMAGE) == 0
            && shown.Get(GameTag.SILENCED) == 0 && shown.Get(GameTag.TAUNT) == 1
            && shown.Get(GameTag.CONTROLLER) == victim.Controller.PlayerId && shown.Get(GameTag.ZONE_POSITION) == position,
            "#726 Hex updates the same board actor and clears its frozen and damaged state");
        var violations = Invariants.Compare(game, session.Client).ToArray();
        SelfChecks.Check(violations.Length == 0, "#726 strict transform parity: " + string.Join("; ", violations.Select(v => v.ToString())));
        Console.WriteLine("PASS #726 native transform status");
    }
}
