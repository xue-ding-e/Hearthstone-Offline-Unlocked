using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;

internal static class ClassicPoweredUpScenarios
{
    internal static void Run(Game game)
    {
        var player = game.Player1;
        foreach (var card in player.HandZone.ToArray())
            player.SetasideZone.Add(player.HandZone.Remove(card));

        IPlayable Draw(string id)
        {
            var definition = Cards.FromId("VAN_" + id);
            Check(PoweredUp.HasCondition(definition), id + " has an inherited condition");
            return Entity.FromCard(player, definition, zone: player.HandZone);
        }
        void Expected(IPlayable card, bool expected) =>
            Check(PoweredUp.IsMet(card) == expected, card.Card.Id + " expected " + expected);
        Minion Summon(Controller owner, string id) =>
            (Minion)Entity.FromCard(owner, Cards.FromId("VAN_" + id), zone: owner.BoardZone);
        void Remove(Minion minion) => minion.Controller.SetasideZone.Add(minion.Controller.BoardZone.Remove(minion));

        Check(!PoweredUp.HasCondition(Cards.FromId("VAN_CS2_120")), "ordinary card has no condition");
        var command = Draw("EX1_539");
        var houndmaster = Draw("DS1_070");
        var tech = Draw("EX1_085");
        var strike = Draw("EX1_408");
        var upgrade = Draw("EX1_409");
        var shadowform = Draw("EX1_625");
        foreach (var card in new[] { command, houndmaster, tech, strike, upgrade, shadowform })
            Expected(card, false);

        var enemy = Summon(player.Opponent, "CS2_120");
        Expected(command, false);
        Expected(houndmaster, false);
        var beast = Summon(player, "CS2_120");
        Expected(command, true);
        Expected(houndmaster, true);
        Remove(beast);
        Expected(command, false);
        Expected(houndmaster, false);

        Summon(player.Opponent, "CS2_182");
        Summon(player.Opponent, "CS2_182");
        Expected(tech, false);
        var fourth = Summon(player.Opponent, "CS2_182");
        Expected(tech, true);
        Remove(fourth);
        Expected(tech, false);
        Remove(enemy);

        player.Hero.Damage = 18;
        Expected(strike, true);
        player.Hero.Damage = 17;
        Expected(strike, false);

        player.Hero.Weapon = (Weapon)Entity.FromCard(player, Cards.FromId("CS2_106"));
        Expected(upgrade, true);
        player.Hero.Weapon = null;
        Expected(upgrade, false);

        var startingPower = player.Hero.HeroPower;
        player.Hero.HeroPower = (HeroPower)Entity.FromCard(player, Cards.FromId("EX1_625t"));
        Expected(shadowform, true);
        player.Hero.HeroPower = startingPower;
        Expected(shadowform, false);

        player.SetasideZone.Add(player.HandZone.Remove(command));
        Summon(player, "CS2_120");
        Expected(command, false);
        Console.WriteLine("PASS synthetic Classic powered-up conditions");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
