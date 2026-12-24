using System.Collections.Generic;
using System.Linq;
using PegasusGame;
using SabberStoneCore.Enums;
using EngineZone = SabberStoneCore.Enums.Zone;

internal static partial class Program
{
    [GroupProof("corpse-cannon-turn-history", ProofKind.Native)]
    private static void CorpseCannonTurnHistory()
    {
        var capture = new Capture();
        var match = new NativeMatch(capture.Send, "mage", "warrior", 4242) {
            StartingPlayer = 1,
            DebugScenario = DebugScenario.Parse("npcSkin=HERO_11\nnpcHand=JAIL_450\nnpcPlayNext=JAIL_450\nnpcMana=2")
        };
        match.Start();
        match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());
        var game = match.Game;
        var options = capture.Last<AllOptions>(14);
        int cursor = capture.Packets.Count;
        int lastTurn = game.Turn;
        SendEndTurn(match, capture);

        var weapon = game.Player2.Hero.Weapon;
        Check(weapon?.Card.Id == "JAIL_450", "NPC equipped Corpse Cannon");
        var ghoul = game.Player2.GraveyardZone.SingleOrDefault(card => card.Card.Id == "HERO_11bpt"
            && card[GameTag.DISPLAYED_CREATOR] == weapon.Id);
        Check(ghoul != null && game.Player1.Hero.Damage >= 2, "Corpse Cannon's Frail Ghoul hit face and expired");
        var next = capture.Last<AllOptions>(14);
        Check(next.Id != options.Id && next.Options.Any(option => option.Type_ == PegasusGame.Option.Type.END_TURN)
            && game.CurrentPlayer == game.Player1 && game.Turn == lastTurn + 2, "the next human turn has a fresh native option set");

        var history = capture.HistorySnapshots(cursor).SelectMany(packet => packet.List).ToList();
        int created = history.FindIndex(entry => SnapshotEntity(entry) == ghoul.Id && SnapshotName(entry) == "HERO_11bpt");
        int attack = history.FindIndex(entry => entry.HasPowerStart && (int)entry.PowerStart.Type == (int)BlockType.ATTACK
            && entry.PowerStart.Source == ghoul.Id && entry.PowerStart.Target == game.Player1.Hero.Id);
        int died = history.FindIndex(entry => entry.HasTagChange && entry.TagChange.Entity == ghoul.Id
            && entry.TagChange.Tag == (int)GameTag.ZONE && entry.TagChange.Value == (int)EngineZone.GRAVEYARD);
        int humanTurn = history.FindIndex(entry => entry.HasTagChange && entry.TagChange.Entity == game.Id
            && entry.TagChange.Tag == (int)GameTag.TURN && entry.TagChange.Value == game.Turn);
        Check(created >= 0 && created < attack && attack < died && died < humanTurn,
            "native history presents Ghoul creation, attack, end-of-turn death and the next turn in order");
    }
}
