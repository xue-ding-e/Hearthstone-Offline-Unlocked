using System.Reflection;
using EngineZone = SabberStoneCore.Enums.Zone;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
namespace TransportInvariants;

internal static class DiscoverRealProof
{
    // A hero-power offer stays private until chosen. The active ability must be named for both viewers
    // before entering PLAY. Validate each of the three selections in either direction on fresh games.
    internal static void HeroPowerOffers()
    {
        foreach (bool opposite in new[] { false, true })
        foreach (int index in new[] { 0, 1, 2 })
        {
            var game = OfflinePoolTestRecipes.NewGame(opposite);
            var owner = game.CurrentPlayer;
            int oldPower = owner.Hero.HeroPower.Id;
            NativeSession session = null;
            var match = new NativeMatch((number, packet) => session.Receive(number, packet));
            typeof(NativeMatch).GetProperty(nameof(NativeMatch.Game)).SetValue(match, game);
            session = new NativeSession(match);
            session.Flush();
            game.PowerHistory.Last.Clear();
            var finley = Generic.DrawCard(owner, Cards.FromId("LOE_076"));
            session.Flush();
            game.PowerHistory.Last.Clear();
            session.Process(PlayCardTask.Any(owner, finley));
            var offers = owner.Choice.Choices.ToArray();
            SelfChecks.Check(offers.Length == 3 && offers.All(id => opposite
                ? string.IsNullOrEmpty(session.Client.Entities[id].CardId)
                : session.Client.Entities[id].CardId == NativeMatch.TransportCardId(game.IdEntityDic[id].Card.Id)),
                "only chooser sees the hero-power offers");
            int selected = offers[index];
            int start = session.Packets.Count;
            session.PublishDecision(owner);
            session.Process(ChooseTask.Pick(owner, selected));
            var active = session.Client.Entities[selected];
            SelfChecks.Check(owner.Hero.HeroPower.Id == selected &&
                active.CardId == NativeMatch.TransportCardId(owner.Hero.HeroPower.Card.Id) &&
                active.Get(GameTag.ZONE) == (int)EngineZone.PLAY &&
                active.Get(GameTag.CONTROLLER) == owner.PlayerId &&
                session.Client.Entities[oldPower].Get(GameTag.ZONE) == (int)EngineZone.SETASIDE,
                "selected hero power replaces the old actor on both views");
            SelfChecks.Check(!HeroPowerSlotInvariant.Inspect(session.Client).Any(), "one power per slot after choice");
            if (opposite)
            {
                var wire = session.Packets.Skip(start).Where(p => p.Id == 19).SelectMany(p =>
                {
                    var history = new PegasusGame.PowerHistory();
                    using var stream = new MemoryStream(Convert.FromBase64String(p.Base64));
                    history.Deserialize(stream);
                    return history.List;
                }).ToList();
                int reveal = wire.FindIndex(row => row.HasShowEntity && row.ShowEntity.Entity == selected &&
                    row.ShowEntity.Name == active.CardId);
                int promote = wire.FindIndex(row => row.HasTagChange && row.TagChange.Entity == selected &&
                    row.TagChange.Tag == (int)GameTag.ZONE && row.TagChange.Value == (int)EngineZone.PLAY);
                SelfChecks.Check(reveal >= 0 && promote > reveal, "reveal the chosen power before its PLAY move");
                SelfChecks.Check(!wire.Select(row => row.ShowEntity ?? row.FullEntity ?? row.ChangeEntity)
                    .Any(e => e != null && e.Entity != selected && offers.Contains(e.Entity) && !string.IsNullOrEmpty(e.Name)),
                    "rejected hero-power offers never named on the opposing wire");
            }
            session.History.Finish();
        }
        Console.WriteLine("PASS revealed only the selected hero power, both sides and all three offer positions");
    }

    internal static void Run()
    {
        HeroPowerOffers();
        foreach (bool opponent in new[] { false, true })
        foreach (string id in new[] { "JAIL_734", "CAP_403", "JAIL_303", "JAIL_851", "TIME_041", "TIME_701", "CATA_591", "BE_555" })
        {
            var game = OfflinePoolTestRecipes.NewGame(opponent, hero: CardClass.HUNTER); var owner = game.CurrentPlayer;
            foreach (var p in new[] { owner, owner.Opponent })
            {
                foreach (var held in p.HandZone.ToArray()) p.SetasideZone.Add(p.HandZone.Remove(held));
                foreach (string card in new[] { "CS2_182", "CS2_029", "CS2_200" })
                {
                    Generic.DrawCard(p, Cards.FromId(card));
                    SabberStoneCore.Model.Entities.Entity.FromCard(p, Cards.FromId(card), zone: p.DeckZone);
                }
            }
            NativeSession session = null;
            var match = new NativeMatch((number, packet) => session.Receive(number, packet));
            typeof(NativeMatch).GetProperty(nameof(NativeMatch.Game)).SetValue(match, game);
            session = new NativeSession(match); session.Flush(); game.PowerHistory.Last.Clear();
            var source = Generic.DrawCard(owner, Cards.FromId(id)); owner.BaseMana = 10;
            session.Flush(); game.PowerHistory.Last.Clear();
            session.Process(PlayCardTask.Any(owner, source));
            if (id == "CATA_591") { session.Process(EndTurnTask.Any(owner)); session.Process(EndTurnTask.Any(owner.Opponent)); }
            var offers = owner.Choice.Choices.ToArray();
            SelfChecks.Check(offers.All(i => opponent ? session.Client.Entities[i].CardId == "" : session.Client.Entities[i].CardId == game.IdEntityDic[i].Card.Id),
                "real entity offers private to chooser " + id);
            session.PublishDecision(owner);
            int picks = 0;
            while (owner.Choice != null)
            {
                if (id == "BE_555") game.IdEntityDic[owner.Choice.Choices[0]].Cost = 8;
                session.Process(ChooseTask.Pick(owner, owner.Choice.Choices[0]));
                SelfChecks.Check(++picks <= 10, "real choice makes progress " + id);
            }
            var violations = Invariants.Compare(game, session.Client).ToArray();
            SelfChecks.Check(violations.Length == 0, "real Discover transport " + id + ": " + string.Join("; ", violations.Select(v => v.ToString())));
            if (id != "BE_555")
                SelfChecks.Check(offers.All(i => opponent ? session.Client.Entities[i].CardId == "" : session.Client.Entities[i].CardId.Length != 0),
                    "retired offers retain privacy " + id);
            session.History.Finish();
        }
        Console.WriteLine("PASS real entity Discover transport: 8 cards, both choosers, private state and movement");
    }
}
