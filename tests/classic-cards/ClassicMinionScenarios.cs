using SabberStoneCore.Actions;
using SabberStoneCore.Model.Entities;

internal static partial class ClassicScenarios
{
    private static void MinionOutcomes()
    {
        foreach (var (id, bonus) in new[] { ("CS2_142", 1), ("CS2_155", 1), ("CS2_197", 1),
            ("EX1_582", 1), ("EX1_563", 5) })
            Case("VAN_" + id + "-spell-damage", () => {
                var p = Match().Player1; var minion = (Minion)Play(p, id);
                Play(p, "CS2_008", p.Opponent.Hero);
                Check(p.Opponent.Hero.Damage == 1 + bonus, "spell damage before silence");
                minion.Silence(); Play(p, "CS2_008", p.Opponent.Hero);
                Check(p.Opponent.Hero.Damage == 2 + bonus, "spell damage after silence");
            });
        foreach (var (id, damage) in new[] { ("CS2_042", 3), ("CS2_141", 1), ("CS2_150", 2), ("CS2_189", 1) })
            Case("VAN_" + id + "-battlecry-target", () => {
                foreach (bool opposing in new[] { false, true }) {
                    var p = Match().Player1; var hero = opposing ? p.Opponent.Hero : p.Hero;
                    Summon(p, id);
                    Check(hero.Damage == 0, "summoned without playing");
                    Play(p, id, hero);
                    Check(hero.Damage == damage && (opposing ? p.Hero : p.Opponent.Hero).Damage == 0, "damage selected hero");
                }
            });
        foreach (var (id, damage, self) in new[] { ("EX1_593", 3, false), ("EX1_313", 5, true), ("EX1_319", 3, true) })
            Case("VAN_" + id + "-battlecry-hero", () => {
                var p = Match().Player1; var ally = Summon(p, id);
                Play(p, id);
                Check(ally.Damage == 0 && p.Hero.Damage == (self ? damage : 0) &&
                    p.Opponent.Hero.Damage == (self ? 0 : damage), "damage designated hero once");
            });
        foreach (var (id, amount, targeted) in new[] { ("CS2_088", 6, false), ("EX1_583", 4, false),
            ("EX1_011", 2, true), ("CS2_117", 3, true) })
            Case("VAN_" + id + "-battlecry-heal", () => {
                foreach (int missing in new[] { 0, 1, 10 }) {
                    var p = Match().Player1; var hero = targeted ? p.Opponent.Hero : p.Hero;
                    hero.Damage = missing; Summon(p, id);
                    Check(hero.Damage == missing, "summon does not heal");
                    Play(p, id, targeted ? hero : null);
                    Check(hero.Damage == Math.Max(0, missing - amount), "restore health up to maximum");
                }
            });
        foreach (string id in new[] { "CS2_147", "EX1_015" })
            Case("VAN_" + id + "-battlecry-draw", () => {
                var p = Match().Player1; var top = p.DeckZone.TopCard;
                Summon(p, id);
                Check(p.HandZone.Count == 0 && p.DeckZone.TopCard == top, "summon did not draw");
                Play(p, id);
                Check(p.HandZone.Count == 1 && p.HandZone.Contains(top), "top card drawn");
            });
        foreach (var (id, token, attack, health) in new[] { ("CS2_196", "CS2_boar", 1, 1),
            ("EX1_025", "EX1_025t", 2, 1), ("EX1_506", "EX1_506a", 1, 1), ("CS2_151", "CS2_152", 2, 2) })
            Case("VAN_" + id + "-battlecry-token", () => {
                var p = Match().Player1; Summon(p, id);
                Check(p.BoardZone.Count == 1, "summon lacks battlecry");
                var parent = (Minion)Play(p, id);
                var child = p.BoardZone[parent.ZonePosition + 1];
                var expected = SabberStoneCore.Model.Cards.All.Any(c => c.Id == "VAN_" + token) ? "VAN_" + token : token;
                Check(p.BoardZone.Count == 3 && child.Card.Id == expected && child.AttackDamage == attack && child.Health == health,
                    "token owner, printing, position and stats");
            });
        foreach (var (id, draw, remove) in new[] { ("EX1_066", false, 2), ("EX1_558", true, 2), ("NEW1_025", false, 1) })
            Case("VAN_" + id + "-weapon-battlecry", () => {
                foreach (bool equipped in new[] { false, true }) {
                    var g = Match(); var p = g.Player1;
                    End(g); if (equipped) Play(p.Opponent, "CS2_106"); End(g);
                    var own = (Weapon)Play(p, "CS2_106"); int hand = p.HandZone.Count;
                    Play(p, id);
                    Check(p.Hero.Weapon == own && own.Durability == 2 &&
                        (p.Opponent.Hero.Weapon?.Durability ?? 0) == (equipped ? 2 - remove : 0), "opposing weapon durability");
                    Check(p.HandZone.Count == hand + (equipped && draw ? 2 : 0), "weapon-dependent draw");
                }
            });
    }
}
