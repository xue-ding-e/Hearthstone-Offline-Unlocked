using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class ClassicScenarios
{
    private static void ChoiceAndTriggerOutcomes()
    {
        foreach(string id in new[]{"EX1_154","EX1_164","EX1_166","NEW1_007"})
            Case("VAN_"+id+"-both-choices", () => {
                foreach(int choice in new[]{1,2}) {
                    var p=Match().Player1;var other=p.Opponent;
                    var m=Summon(other,"CS2_200");var second=Summon(other,"EX1_008");var ally=Summon(p,"CS2_182");
                    switch(id) {
                        case "EX1_154":
                            Play(p,id,m,choice);
                            Check(m.Damage==(choice==1?3:1) && p.HandZone.Count==(choice==1?0:1),"damage and draw branch");
                            break;
                        case "EX1_164":
                            p.BaseMana=6;Play(p,id,choice:choice);
                            Check(p.BaseMana==(choice==1?8:6) && p.HandZone.Count==(choice==1?0:3),"crystals or draw three");
                            break;
                        case "EX1_166":
                            Play(p,id,choice==1?m:second,choice);
                            Check(m.Damage==(choice==1?2:0) && second.HasDivineShield==(choice==1),"damage or silence");
                            break;
                        default:
                            Play(p,id,choice==2?m:null,choice);
                            Check(m.Damage==(choice==2?5:2) && second.HasDivineShield==(choice==2) && ally.Damage==0 && other.Hero.Damage==0,"single target or enemy board");
                            break;
                    }
                }
            });
        foreach(string id in new[]{"EX1_134","NEW1_005"})
            Case("VAN_"+id+"-combo", () => {
                foreach(bool combo in new[]{true,false}) {
                    var p=Match().Player1;var m=Summon(p.Opponent,"CS2_182");
                    if(combo)Play(p,"CS2_120");
                    Play(p,id,combo?m:null);
                    if(id=="EX1_134")Check(m.Damage==(combo?2:0),"damage requires prior card");
                    else Check(combo ? p.Opponent.HandZone.Single().Card.Id==m.Card.Id && p.Opponent.BoardZone.Count==0 : p.Opponent.BoardZone.Single()==m && !p.Opponent.HandZone.Any(),"return requires prior card");
                }
            });
        Case("VAN_EX1_310-discard", () => {
            foreach(int held in new[]{0,1,3}) {
                var p=Match().Player1;
                for(int i=0;i<held;i++)Generic.DrawCard(p,Cards.FromId("VAN_CS2_120"));
                var cards=p.HandZone.ToArray();Summon(p,"EX1_310");
                Check(p.HandZone.Count==held,"summoning without discard");
                var m=(Minion)Play(p,"EX1_310");
                Check(m.HasCharge && p.Options().Any(t=>t.PlayerTaskType==PlayerTaskType.MINION_ATTACK && t.Source==m) &&
                    p.HandZone.Count==Math.Max(0,held-2) && cards.Count(c=>c.Zone.Type==Zone.GRAVEYARD)==Math.Min(2,held),"charge and discard up to two");
            }
        });
        Case("VAN_EX1_334-control-ends", () => {
            var g=Match();var p=g.Player1;var other=p.Opponent;
            var exact=Summon(other,"CS2_120");var large=Summon(other,"CS2_182");var mine=Summon(p,"CS2_120");
            exact.AttackDamage=3;var card=Generic.DrawCard(p,Cards.FromId("VAN_EX1_334"));
            var opts=p.Options().Where(t=>t.PlayerTaskType==PlayerTaskType.PLAY_CARD && t.Source==card).ToArray();
            Check(opts.Any(t=>t.Target==exact) && opts.All(t=>t.Target!=large && t.Target!=mine),"only opposing targets through three attack");
            Check(g.Process(opts.First(t=>t.Target==exact)) && exact.Controller==p && p.BoardZone.Contains(exact),"control changes");
            End(g);Check(other.BoardZone.Contains(exact) && exact.Controller==other && other.BoardZone.Contains(large) && p.BoardZone.Contains(mine),"original controller restored");
        });
        Case("VAN_EX1_544-reveal", () => {
            var g=Match();var p=g.Player1;var other=p.Opponent;
            var a=Summon(p,"CS2_059");var b=Summon(other,"CS2_059");Play(p,"EX1_289");End(g);Play(other,"EX1_289");End(g);
            var top=p.DeckZone.TopCard;Play(p,"EX1_544");
            Check(!a.HasStealth && !b.HasStealth && other.SecretZone.Count==0 && p.SecretZone.Count==1 && p.HandZone.Contains(top),"both sides revealed, enemy secret removed and card drawn");
        });
        Case("VAN_EX1_612-next-secret", () => {
            foreach(bool expire in new[]{false,true}) {
                var g=Match();var p=g.Player1;
                var first=Generic.DrawCard(p,Cards.FromId("VAN_EX1_289"));
                var second=Generic.DrawCard(p,Cards.FromId("VAN_EX1_287"));
                Summon(p,"EX1_612"); Check(first.Cost==3,"summon alone");
                Play(p,"EX1_612");Play(p,"CS2_008",p.Opponent.Hero);Check(first.Cost==0 && second.Cost==0,"ordinary spell preserves discount");
                if(expire){End(g);End(g);Check(first.Cost==3 && second.Cost==3,"discount expires");}
                else {Check(g.Process(PlayCardTask.Any(p,first)) && p.SecretZone.Count==1 && second.Cost==3,"first secret consumes discount");}
            }
        });
        Case("VAN_NEW1_003-demon", () => {
            foreach(bool opposing in new[]{true,false}){
                var g=Match();var p=g.Player1;var side=opposing?p.Opponent:p;
                var demon=Summon(side,"EX1_301");var plain=Summon(side,"CS2_182");p.Hero.Damage=8;
                var card=Generic.DrawCard(p,Cards.FromId("VAN_NEW1_003"));
                var opts=p.Options().Where(t=>t.PlayerTaskType==PlayerTaskType.PLAY_CARD && t.Source==card).ToArray();
                Check(opts.Any(t=>t.Target==demon) && opts.All(t=>t.Target!=plain),"Demon-only targeting");
                Check(g.Process(opts.First(t=>t.Target==demon)) && demon.Zone.Type==Zone.GRAVEYARD && p.Hero.Damage==3 && side.BoardZone.Contains(plain),"destroy selected demon and heal caster");
            }
        });
        Case("VAN_EX1_557-start-draw", () => {
            var amounts=new HashSet<int>();
            for(int seed=1;seed<=24;seed++){
                var g=Match(seed:seed);var p=g.Player1;Play(p,"EX1_557");int deck=p.DeckZone.Count;
                End(g);Check(p.DeckZone.Count==deck,"no opposing turn trigger");
                End(g);amounts.Add(deck-p.DeckZone.Count);
            }
            Check(amounts.SetEquals(new[]{1,2}),"seeded success and miss at own turn start");
        });
        Case("VAN_EX1_130-redirect", () => {
            var g=Match();var p=g.Player1;var other=p.Opponent;var attacker=Summon(other,"CS2_182");
            Play(p,"EX1_130");Check(p.SecretZone.Count==1 && p.BoardZone.Count==0,"armed until enemy attacks");
            End(g);Check(g.Process(MinionAttackTask.Any(other,attacker,p.Hero)),"enemy attack");
            Check(p.Hero.Damage==0 && p.SecretZone.Count==0 && attacker.Damage==2 && p.GraveyardZone.Any(x=>x.Card.Id.EndsWith("EX1_130a")),"defender intercepts and deals two");
        });
        Case("VAN_EX1_112-inventions", () => {
            var outcomes=new HashSet<string>();
            for(int seed=1;seed<=48;seed++){
                var p=Match(seed:seed).Player1;Summon(p,"EX1_112");Check(p.BoardZone.Count==1,"summoning has no battlecry");
                Play(p,"EX1_112");Check(p.BoardZone.Count==3 && p.Opponent.BoardZone.Count==0,"summon exactly one friendly invention");
                outcomes.Add(p.BoardZone.Single(m=>m.Card.Id!="VAN_EX1_112").Card.Id);
            }
            Check(outcomes.Count==4,"all four seeded invention results");
        });
    }
}
