using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class ClassicScenarios
{
    private static void ResourceAndZoneOutcomes()
    {
        foreach (var (id, locked) in new[] { ("EX1_238",1), ("EX1_241",2), ("EX1_243",2), ("EX1_247",1), ("EX1_248",2), ("EX1_250",3), ("EX1_251",2), ("EX1_259",2), ("EX1_567",2) })
            Case("VAN_" + id + "-overload", () => {
                var g = Match(); var p = g.Player1; var other = p.Opponent;
                var first = Summon(other,"CS2_182"); var second = Summon(other,"CS2_182");
                var friend = Summon(p,"CS2_182");
                var played = Play(p,id,id is "EX1_238" or "EX1_241" ? other.Hero : null);
                switch (id) {
                    case "EX1_238": Check(other.Hero.Damage == 3 && first.Damage == 0,"selected hero damage"); break;
                    case "EX1_241": Check(other.Hero.Damage == 5 && first.Damage == 0,"selected hero damage"); break;
                    case "EX1_243": Check(((Minion)played).HasWindfury,"Windfury"); break;
                    case "EX1_247": Check(p.Hero.Weapon == played && p.Hero.Weapon.AttackDamage == 2 && p.Hero.Weapon.Durability == 3,"equipped weapon"); break;
                    case "EX1_248": Check(p.BoardZone.Count == 3 && p.BoardZone.Count(m => m.HasTaunt && m.AttackDamage == 2 && m.Health == 3) == 2,"friendly wolves"); break;
                    case "EX1_250": Check(((Minion)played).HasTaunt,"Taunt"); break;
                    case "EX1_251": Check(first.Damage == 2 && second.Damage == 2 && friend.Damage == 0 && other.Hero.Damage == 0,"two distinct opposing minions"); break;
                    case "EX1_259": Check(first.Damage is 2 or 3 && second.Damage is 2 or 3 && other.Hero.Damage == 0 && friend.Damage == 0,"enemy minions only"); break;
                    case "EX1_567": Check(p.Hero.Weapon == played && p.Hero.Weapon.AttackDamage == 2 && p.Hero.Weapon.Durability == 8 && p.Hero.HasWindfury,"Windfury weapon"); break;
                }
                Check(p.OverloadOwed == locked && p.OverloadLocked == 0,"overload deferred");
                End(g); End(g);
                Check(p.OverloadOwed == 0 && p.OverloadLocked == locked && p.RemainingMana == 10 - locked && other.OverloadLocked == 0,"next friendly turn");
                End(g); End(g);
                Check(p.OverloadLocked == 0 && p.RemainingMana == 10,"mana released");
            });
        foreach (var (id,count,attack,health,token) in new[] {
            ("EX1_534",2,2,2,"EX1_534t"), ("EX1_556",1,2,1,"VAN_skele21"), ("EX1_110",1,4,5,"VAN_EX1_110t") })
            Case("VAN_" + id + "-deathrattle", () => {
                foreach (bool silenced in new[] {false,true}) {
                    var g = Match(); var p = g.Player1; var m = Summon(p,id); var other = Summon(p.Opponent,"CS2_182");
                    if (silenced) m.Silence();
                    m.ToBeDestroyed = true; g.DeathProcessingAndAuraUpdate();
                    Check(m.Zone.Type == Zone.GRAVEYARD && p.BoardZone.Count == (silenced ? 0 : count) && p.Opponent.BoardZone.Single() == other,"death and token count");
                    Check(p.BoardZone.All(t => t.Card.Id == token && t.AttackDamage == attack && t.Health == health),"token identity and stats");
                }
            });
        Case("VAN_NEW1_030-destroy-discard", () => {
            var p = Match().Player1; var friend = Summon(p,"CS2_182"); var enemy = Summon(p.Opponent,"CS2_182");
            var hand = Generic.DrawCard(p,Cards.FromId("VAN_CS2_120")); var opposingHand = Generic.DrawCard(p.Opponent,Cards.FromId("VAN_CS2_120"));
            var dragon = Play(p,"NEW1_030");
            Check(p.BoardZone.Single() == dragon && p.Opponent.BoardZone.Count == 0 && friend.Zone.Type == Zone.GRAVEYARD && enemy.Zone.Type == Zone.GRAVEYARD,"only other minions destroyed");
            Check(p.HandZone.Count == 0 && hand.Zone.Type == Zone.GRAVEYARD && p.Opponent.HandZone.Single() == opposingHand,"only owner's hand discarded");
        });
        Case("VAN_EX1_398-equip", () => {
            var p = Match().Player1; Summon(p,"EX1_398"); Check(p.Hero.Weapon == null,"summoning without battlecry");
            var axe = Play(p,"CS2_106"); Play(p,"EX1_398");
            Check(axe.Zone.Type == Zone.GRAVEYARD && p.Hero.Weapon.AttackDamage == 2 && p.Hero.Weapon.Durability == 2 && p.Opponent.Hero.Weapon == null,"replace own weapon");
        });
        Case("VAN_EX1_562-fill-board", () => {
            for (int initial=0;initial<=6;initial++) {
                var p=Match().Player1;
                for (int i=0;i<initial;i++) Summon(p,"CS2_182");
                Play(p,"EX1_562");
                Check(p.BoardZone.Count == 7 && p.BoardZone.Count(m => m.Card.Id=="EX1_116t" && m.AttackDamage==1 && m.Health==1) == 6-initial &&
                    p.Opponent.BoardZone.Count == 0,"fill available friendly spaces with Whelps");
            }
        });
    }
}
