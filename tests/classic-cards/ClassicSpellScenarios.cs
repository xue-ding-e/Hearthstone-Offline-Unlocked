using SabberStoneCore.Actions;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class ClassicScenarios
{
    private static void SpellOutcomes()
    {
        foreach (var (id, attack, health, taunt, shield, windfury) in new[] {
            ("CS2_009", 2, 2, true, false, false), ("CS2_087", 3, 0, false, false, false),
            ("CS2_092", 4, 4, false, false, false), ("EX1_371", 0, 0, false, true, false),
            ("CS2_039", 0, 0, false, false, true) })
            Case("VAN_" + id + "-single-minion", () => {
                foreach (bool opposing in new[] { false, true }) {
                    var p = Match().Player1;
                    var m = Summon(opposing ? p.Opponent : p, "CS2_182");
                    var other = Summon(p, "CS2_182");
                    Play(p, id, m);
                    Check(m.AttackDamage == m.Card.ATK + attack && m.Health == m.Card.Health + health &&
                        m.HasTaunt == taunt && m.HasDivineShield == shield && m.HasWindfury == windfury, "selected minion");
                    m.Silence();
                    Check(m.AttackDamage == m.Card.ATK && m.Health == m.Card.Health && !m.HasTaunt &&
                        !m.HasDivineShield && !m.HasWindfury && other.AttackDamage == other.Card.ATK, "silenced minion or bystander");
                }
            });
        foreach (var (id, attack, armor) in new[] { ("CS2_005", 2, 2), ("CS2_105", 4, 0), ("EX1_570", 4, 4) })
            Case("VAN_" + id + "-turn-buff", () => {
                var g = Match(); var p = g.Player1;
                Play(p, id);
                Check(p.Hero.AttackDamage == attack && p.Hero.Armor == armor, "initial hero buff");
                End(g);
                Check(p.Hero.AttackDamage == 0 && p.Hero.Armor == armor, "only attack expires");
            });
        foreach (var (id, attack, includesHero) in new[] { ("CS2_011", 2, true), ("CS2_046", 3, false) })
            Case("VAN_" + id + "-friendly-buff", () => {
                var g = Match(); var p = g.Player1;
                var m = Summon(p, "CS2_182"); var enemy = Summon(p.Opponent, "CS2_182");
                Play(p, id);
                Check(m.AttackDamage == m.Card.ATK + attack && p.Hero.AttackDamage == (includesHero ? attack : 0) &&
                    enemy.AttackDamage == enemy.Card.ATK && p.Opponent.Hero.AttackDamage == 0, "eligible characters");
                End(g);
                Check(m.AttackDamage == m.Card.ATK && p.Hero.AttackDamage == 0, "buff expires");
            });
        foreach (var (id, damage) in new[] { ("CS2_114", 2), ("DS1_183", 3) })
            Case("VAN_" + id + "-two-enemies", () => {
                var p = Match().Player1;
                var friend = Summon(p, "CS2_182");
                var first = Summon(p.Opponent, "CS2_182"); var second = Summon(p.Opponent, "CS2_182");
                Play(p, id);
                Check(first.Damage == damage && second.Damage == damage && friend.Damage == 0 &&
                    p.Opponent.Hero.Damage == 0, "two distinct enemy minions");
            });
        Case("VAN_CS2_037-freeze", () => {
            var p = Match().Player1;
            var target = Summon(p.Opponent, "CS2_182");
            Play(p, "CS2_037", target);
            Check(target.Damage == 1 && target.IsFrozen && !p.Opponent.Hero.IsFrozen, "damage and freeze selected enemy");
        });
        Case("VAN_CS2_041-heal-and-taunt", () => {
            foreach (int missing in new[] { 0, 4 }) {
                var p = Match().Player1; var target = Summon(p.Opponent, "CS2_182");
                target.Damage = missing; Play(p, "CS2_041", target);
                Check(target.Damage == 0 && target.HasTaunt, "grant taunt even when already healthy");
            }
        });
        Case("VAN_EX1_312-destroy-all", () => {
            var p = Match().Player1;
            var friendly = Summon(p, "CS2_182"); var enemy = Summon(p.Opponent, "CS2_182");
            Play(p, "EX1_312");
            Check(p.GraveyardZone.Contains(friendly) && p.Opponent.GraveyardZone.Contains(enemy) &&
                p.Hero.Health == 30 && p.Opponent.Hero.Health == 30, "both boards destroyed");
        });
        Case("VAN_EX1_617-destroy-enemy", () => {
            var p = Match().Player1;
            var friendly = Summon(p, "CS2_182"); var enemy = Summon(p.Opponent, "CS2_182");
            Play(p, "EX1_617");
            Check(p.BoardZone.Contains(friendly) && p.Opponent.GraveyardZone.Contains(enemy), "only eligible enemy");
        });
        foreach (var (id, damage, draws) in new[] {
            ("CS1_130", 2, 0), ("CS2_008", 1, 0), ("CS2_029", 6, 0), ("DS1_185", 2, 0),
            ("EX1_279", 10, 0), ("CS2_094", 3, 1), ("EX1_173", 5, 1), ("EX1_278", 1, 1) })
            Case("VAN_" + id + "-damage", () => {
                var p = Match().Player1;
                var other = Summon(p.Opponent, "CS2_182");
                var top = p.DeckZone.TopCard;
                Play(p, id, p.Opponent.Hero);
                Check(p.Opponent.Hero.Damage == damage && other.Damage == 0 && p.Hero.Damage == 0, "targeted damage");
                Check(p.HandZone.Count == draws && (draws == 0 || p.HandZone.Contains(top)), "draw after damage");
            });

        foreach (var (id, amount, friends, heroes) in new[] {
            ("CS2_025", 1, false, false), ("CS2_032", 4, false, false), ("CS2_093", 2, false, true),
            ("EX1_400", 1, true, false), ("CS2_062", 3, true, true) })
            Case("VAN_" + id + "-area", () => {
                var p = Match().Player1;
                var friend = Summon(p, "CS2_182");
                var first = Summon(p.Opponent, "CS2_182");
                var second = Summon(p.Opponent, "CS2_182");
                Play(p, id);
                Check(first.Damage == amount && second.Damage == amount && friend.Damage == (friends ? amount : 0),
                    "minions affected by area damage");
                Check(p.Opponent.Hero.Damage == (heroes ? amount : 0) && p.Hero.Damage == (heroes && friends ? amount : 0),
                    "heroes affected by area damage");
            });
        foreach (var (id, amount, draws) in new[] { ("CS2_007", 8, 0), ("CS2_089", 6, 0), ("EX1_354", 8, 3) })
            Case("VAN_" + id + "-heal", () => {
                foreach (int missing in new[] { 0, 3, 12 }) {
                    var p = Match().Player1;
                    p.Hero.Damage = missing;
                    var deckCount = p.DeckZone.Count;
                    Play(p, id, p.Hero);
                    Check(p.Hero.Damage == Math.Max(0, missing - amount), "healing cap");
                    Check(p.HandZone.Count == draws && p.DeckZone.Count == deckCount - draws, "healing card draw");
                }
            });
        foreach (var (id, draws, armor) in new[] { ("CS2_023", 2, 0), ("CS2_077", 4, 0), ("EX1_606", 1, 5) })
            Case("VAN_" + id + "-draw", () => {
                var p = Match().Player1;
                var top = p.DeckZone.TopCard;
                var count = p.DeckZone.Count;
                Play(p, id);
                Check(p.HandZone.Count == draws && p.HandZone.Contains(top) && p.DeckZone.Count == count - draws,
                    "moved cards from deck to hand");
                Check(p.Hero.Armor == armor && p.Opponent.Hero.Armor == 0, "hero armor");
            });
        foreach (var (id, damage) in new[] { ("CS2_075", 3), ("DS1_233", 5) })
            Case("VAN_" + id + "-enemy-hero", () => {
                var p = Match().Player1;
                var enemy = Summon(p.Opponent, "CS2_182");
                Play(p, id);
                Check(p.Opponent.Hero.Damage == damage && p.Hero.Damage == 0 && enemy.Damage == 0, "enemy hero damage");
            });
    }
}
