using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class ClassicScenarios
{
    private static void TimingOutcomes()
    {
        foreach (var (id,charge,taunt,shield,windfury,blocked) in new[]{
            ("EX1_032",false,true,true,false,false), ("NEW1_010",true,true,true,true,false),
            ("EX1_543",true,false,false,false,false), ("EX1_045",false,false,false,false,true) })
            Case("VAN_"+id+"-attack-eligibility", () => {
                var g=Match();var p=g.Player1;
                var m=(Minion)Play(p,id);
                bool Offered() => p.Options().Any(t=>t.PlayerTaskType==PlayerTaskType.MINION_ATTACK && t.Source==m);
                Check(m.HasCharge==charge && m.HasTaunt==taunt && m.HasDivineShield==shield && m.HasWindfury==windfury && Offered()==charge,"keywords and attack on entry");
                End(g); End(g);
                Check(Offered()!=blocked,"ready attack restriction");
                if (windfury) {
                    Check(g.Process(MinionAttackTask.Any(p,m,p.Opponent.Hero)) && Offered(),"second attack available");
                    Check(g.Process(MinionAttackTask.Any(p,m,p.Opponent.Hero)) && !Offered(),"two attack limit");
                    End(g); End(g);
                }
                m.Silence();
                Check(Offered() && !m.HasTaunt && !m.HasDivineShield && !m.HasWindfury,"silenced normal attacker");
            });
        Case("VAN_EX1_560-turn-limit", () => {
            var g=Match();var p=g.Player1;
            Check(p.TimeOut==75 && p.Opponent.TimeOut==75,"normal duration");
            var dragon=(Minion)Play(p,"EX1_560");
            Check(p.TimeOut==15 && p.Opponent.TimeOut==15,"both players receive the short turn");
            End(g);Check(p.TimeOut==15 && p.Opponent.TimeOut==15,"opposing turn remains short");
            dragon.Silence();g.DeathProcessingAndAuraUpdate();
            Check(p.TimeOut==75 && p.Opponent.TimeOut==75,"silence restores both turn lengths");
        });
        Case("VAN_CS2_003-hand-copy", () => {
            var p=Match().Player1; var other=p.Opponent;
            Play(p,"CS2_003"); Check(p.HandZone.Count==0,"empty opposing hand");
            var orig=Generic.DrawCard(other,Cards.FromId("VAN_CS2_182"));
            Play(p,"CS2_003");var copy=p.HandZone.Single();
            Check(copy.Id!=orig.Id && copy.Card.Id==orig.Card.Id && copy.Controller==p && other.HandZone.Single()==orig,"copy changes ownership without moving original");
        });
        Case("VAN_CS2_013-mana-growth", () => {
            var g=Match();var p=g.Player1;p.BaseMana=4;
            Play(p,"CS2_013");Check(p.BaseMana==5 && p.RemainingMana==2 && !p.HandZone.Any(),"gain an empty crystal after paying two");
            p.BaseMana=10;Play(p,"CS2_013");var excess=p.HandZone.Single();
            Check(p.BaseMana==10 && excess.Card.Id.EndsWith("CS2_013t") && excess.Cost==0,"generate excess mana at cap");
            var top=p.DeckZone.TopCard;Check(g.Process(PlayCardTask.Any(p,excess)) && p.HandZone.Single()==top,"excess mana draws top card");
        });
        Case("VAN_EX1_055-own-spells", () => {
            var g=Match();var p=g.Player1;var m=(Minion)Play(p,"EX1_055");int baseAtk=m.AttackDamage;
            Play(p,"CS2_120");Check(m.AttackDamage==baseAtk,"minion play");
            Play(p,"CS2_008",p.Opponent.Hero);Play(p,"CS2_008",p.Opponent.Hero);
            Check(m.AttackDamage==baseAtk+4,"stacks once per spell");
            End(g);Play(p.Opponent,"CS2_008",p.Hero);
            Check(m.AttackDamage==baseAtk,"expiry and opposing spell");
        });
        Case("VAN_EX1_062-other-murlocs", () => {
            var p=Match().Player1;var left=Summon(p,"EX1_509");var enemy=Summon(p.Opponent,"EX1_509");
            var m=(Minion)Play(p,"EX1_062");int printed=m.Card.ATK;
            Check(m.HasCharge && m.AttackDamage==printed+2,"friendly and opposing Murlocs");
            Summon(p,"CS2_182");Check(m.AttackDamage==printed+2,"other races");
            enemy.ToBeDestroyed=true;p.Game.DeathProcessingAndAuraUpdate();Check(m.AttackDamage==printed+1,"opposing Murloc leaves");
            left.ToBeDestroyed=true;p.Game.DeathProcessingAndAuraUpdate();Check(m.AttackDamage==printed,"does not count self");
        });
        Case("VAN_EX1_161-destroy-draw", () => {
            foreach(bool opposing in new[]{false,true}) {
                var p=Match().Player1;var target=Summon(opposing?p.Opponent:p,"CS2_182");
                int deck=p.Opponent.DeckZone.Count;
                Play(p,"EX1_161",target);
                Check(target.Zone.Type==Zone.GRAVEYARD && p.Opponent.HandZone.Count==2 && p.Opponent.DeckZone.Count==deck-2 && p.HandZone.Count==0,"selected minion dies; opponent draws two");
            }
        });
        Case("VAN_EX1_384-split", () => {
            var p=Match().Player1;var ally=Summon(p,"CS2_182");
            Play(p,"EX1_384");Check(p.Opponent.Hero.Damage==8 && p.Hero.Damage==0 && ally.Damage==0,"eight damage to only eligible enemy");
            var enemy=Summon(p.Opponent,"CS2_200");Play(p,"EX1_384");
            Check(enemy.Damage>0 && enemy.Damage+p.Opponent.Hero.Damage==16 && ally.Damage==0,"eight damage distributed across enemies");
        });
        Case("VAN_EX1_408-health-threshold", () => {
            foreach(int hp in new[]{11,12,13}) {
                var p=Match().Player1;p.Hero.Damage=30-hp;p.Hero.Armor=20;
                Play(p,"EX1_408",p.Opponent.Hero);
                Check(p.Opponent.Hero.Damage==(hp<=12?6:4),"health threshold independent of armor");
            }
        });
        Case("VAN_EX1_414-enrage", () => {
            var p=Match().Player1;var m=(Minion)Play(p,"EX1_414");int atk=m.AttackDamage;
            Check(m.HasCharge && p.Options().Any(t=>t.PlayerTaskType==PlayerTaskType.MINION_ATTACK && t.Source==m),"charge attack");
            Play(p,"CS2_008",m);Check(m.AttackDamage==atk+6,"damage enables enrage");
            Play(p,"CS2_008",m);Check(m.AttackDamage==atk+6,"additional damage does not stack");
            Play(p,"CS2_041",m);Check(m.Damage==0 && m.AttackDamage==atk,"healing ends enrage");
        });
        Case("VAN_EX1_578-hero-attack", () => {
            foreach(bool armed in new[]{false,true}) {
                var p=Match().Player1;var m=Summon(p.Opponent,"CS2_200");var ally=Summon(p,"CS2_182");
                if(armed) Play(p,"CS2_106");int atk=p.Hero.TotalAttackDamage;
                Play(p,"EX1_578",m);
                Check(m.Damage==atk && ally.Damage==0 && p.Opponent.Hero.Damage==0,"uses caster attack on selected minion only");
            }
        });
        Case("VAN_EX1_626-opposing-silence", () => {
            foreach(int count in new[]{0,2}) {
                var p=Match().Player1;var ally=Summon(p,"EX1_008");
                for(int i=0;i<count;i++) Summon(p.Opponent,"EX1_008");
                var top=p.DeckZone.TopCard;Play(p,"EX1_626");
                Check(p.HandZone.Single()==top && ally.HasDivineShield && p.Opponent.BoardZone.All(m=>!m.HasDivineShield),"all opposing minions silenced; one card drawn");
            }
        });
        Case("VAN_NEW1_024-own-weapon", () => {
            foreach(bool equipped in new[]{false,true}) {
                var g=Match();var p=g.Player1;End(g);var enemy=Play(p.Opponent,"CS2_106");End(g);
                if(equipped) Play(p,"CS2_106");
                var own=p.Hero.Weapon;int attack=own?.AttackDamage??0, durability=own?.Durability??0;
                Summon(p,"NEW1_024");Check(own==null || own.Durability==durability,"summoning without battlecry");
                Play(p,"NEW1_024");
                Check(p.Hero.Weapon==own && (own==null || own.AttackDamage==attack+1 && own.Durability==durability+1) && p.Opponent.Hero.Weapon==enemy && p.Opponent.Hero.Weapon.Durability==2,"buff own equipped weapon only");
            }
        });
    }
}
