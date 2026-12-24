using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class PoweredUpGlowTests
{
    // #366: the Beast-conditional classic cards (Kill Command, Druid of the Fang, Ram Wrangler, Fossilized Devilsaur) share
    // the Hatchet's ControlsBeast glow predicate: the cue follows a friendly Beast entering and leaving the board, an enemy
    // Beast never satisfies it, and each play outcome agrees with the pre-play glow.
    [GroupProof("powered-up-beast", ProofKind.PoweredUp)]
    private static void RunBeastConditions()
    {
        Scenario("EX1_539", (f, card, met) => {
            f.Summon("CS2_120", f.Game.Player2);   // River Crocolisk: an enemy Beast never satisfies
            if (met) f.Summon("CS2_120", f.Player);
        }, (f, card) => PlayCardTask.SpellTarget(f.Player, card, f.Game.Player2.Hero), (f, card) => {
            Check(f.Game.Player2.Hero.Damage == 3 || f.Game.Player2.Hero.Damage == 5, "Kill Command damage");
            return f.Game.Player2.Hero.Damage == 5;
        });

        Minion houndTarget = null;
        Scenario("DS1_070", (f, card, met) => {
            f.Summon("CS2_120", f.Game.Player2);
            if (met) houndTarget = f.Summon("CS2_120", f.Player);
        }, (f, card) => PlayCardTask.MinionTarget(f.Player, card, houndTarget),
            (f, card) => houndTarget != null && houndTarget.HasTaunt
                && houndTarget.AttackDamage == houndTarget.Card.ATK + 2 && houndTarget.Health == houndTarget.Card.Health + 2);

        Scenario("GVG_080", (f, card, met) => {
            f.Summon("CS2_120", f.Game.Player2);
            if (met) f.Summon("CS2_120", f.Player);
        }, (f, card) => PlayCardTask.Minion(f.Player, (Minion)card), (f, card) => {
            Check(card.Card.Id == "GVG_080t" || card.Card.Id == "GVG_080", "Druid of the Fang keeps a minion identity");
            return card.Card.Id == "GVG_080t";
        });

        Scenario("AT_010", (f, card, met) => {
            f.Summon("CS2_120", f.Game.Player2);
            if (met) f.Summon("CS2_120", f.Player);
        }, (f, card) => PlayCardTask.Minion(f.Player, (Minion)card), (f, card) => {
            int beasts = f.Player.BoardZone.Count(m => m != card && m.Card.IsRace(Race.BEAST));
            return beasts >= 2;   // itself plus a summoned random Beast
        });

        Scenario("LOE_073", (f, card, met) => {
            f.Summon("CS2_120", f.Game.Player2);
            if (met) f.Summon("CS2_120", f.Player);
        }, (f, card) => PlayCardTask.Minion(f.Player, (Minion)card), (f, card) => {
            Check(card is Minion && card.Zone?.Type == SabberStoneCore.Enums.Zone.PLAY, "Fossilized Devilsaur reaches the board");
            return ((Minion)card).HasTaunt;
        });

        foreach (string id in new[] { "CORE_TRL_111", "TRL_111" })
            Scenario(id, (f, card, met) => {
                f.Summon("CS2_120", f.Game.Player2);
                f.Summon(met ? "CS2_120" : "CS2_182", f.Player);
            }, (f, card) => PlayCardTask.Any(f.Player, card), (f, card) => {
                var weapon = (Weapon)card;
                Check(f.Player.Hero.Weapon == weapon && weapon.Durability is 2 or 3, id + " equips with two or three durability");
                return weapon.Durability == 3;
            });

        DormantBeastConditions();

        // The cue must switch live as a friendly Beast enters and leaves the board (the Discord report: it never came on).
        var fixture = new Fixture();
        var cards = new[] { "EX1_539", "DS1_070", "GVG_080", "AT_010", "LOE_073" }.Select(fixture.Draw).ToArray();
        fixture.Summon("CS2_120", fixture.Game.Player2);
        fixture.Flush();
        foreach (var card in cards) fixture.Expected(card, 0, card.Card.Id + " dark with only an enemy Beast");
        var friend = fixture.Summon("CS2_120", fixture.Player);
        fixture.Flush();
        foreach (var card in cards) fixture.Expected(card, 1, card.Card.Id + " glows with a friendly Beast");
        Check(DormantRules.Make(friend, 1, "TIME_046e", fixture.Player.Hero), "friendly Beast becomes Dormant");
        fixture.Flush();
        fixture.Expected(cards[0], 0, "Kill Command stays dark with a Dormant Beast");
        fixture.Expected(cards[1], 0, "Houndmaster stays dark with a Dormant Beast");
        Check(DormantRules.Awaken(friend), "friendly Beast awakens");
        fixture.Flush();
        fixture.Expected(cards[0], 1, "Kill Command glows when its Beast becomes targetable");
        fixture.Expected(cards[1], 1, "Houndmaster glows when its Beast becomes targetable");
        fixture.Player.SetasideZone.Add(fixture.Player.BoardZone.Remove(friend));
        fixture.Flush();
        foreach (var card in cards) fixture.Expected(card, 0, card.Card.Id + " goes dark when the friendly Beast leaves");
    }

    private static void DormantBeastConditions()
    {
        var f = new Fixture();
        var beast = f.Summon("CS2_120", f.Player);
        Check(DormantRules.Make(beast, 1, "TIME_046e", f.Player.Hero) && beast.IsDormant, "friendly Beast starts Dormant");
        var commands = new[] { f.Draw("EX1_539"), f.Draw("EX1_539") };
        var devilsaurs = new[] { (Minion)f.Draw("LOE_073"), (Minion)f.Draw("LOE_073") };
        f.Flush();
        f.Expected(commands[1], 0, "held Kill Command stays dark with a Dormant Beast");
        f.Expected(devilsaurs[1], 0, "held Fossilized Devilsaur stays dark with a Dormant Beast");
        for (int i = 0; i < commands.Length; i++)
        {
            if (i == 1)
            {
                Check(DormantRules.Awaken(beast) && !beast.IsDormant, "friendly Beast awakens");
                f.Flush();
            }
            f.Expected(commands[i], i, "Kill Command glow follows the Beast's awakening");
            f.Expected(devilsaurs[i], i, "Fossilized Devilsaur glow follows the Beast's awakening");
            var enemy = f.Game.Player2.Hero;
            int damageBefore = enemy.Damage;
            f.Mana(10);
            f.Process(PlayCardTask.SpellTarget(f.Player, commands[i], enemy));
            Check(enemy.Damage - damageBefore == (i == 0 ? 3 : 5), "Kill Command deals three before awakening and five after");
            f.Mana(10);
            f.Process(PlayCardTask.Minion(f.Player, devilsaurs[i]));
            Check(devilsaurs[i].Zone == f.Player.BoardZone && devilsaurs[i].HasTaunt == (i == 1),
                "Fossilized Devilsaur gains Taunt only after the Beast awakens");
        }
    }
}
