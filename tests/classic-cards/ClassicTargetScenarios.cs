using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class ClassicScenarios
{
    private static void TargetOutcomes()
    {
        foreach (var (id, threshold) in new[] { ("EX1_005",7), ("EX1_622",5) })
            Case("VAN_"+id+"-attack-threshold", () => {
                foreach (bool opposing in new[]{true,false}) {
                    var g=Match(); var p=g.Player1; var side=opposing?p.Opponent:p;
                    var low=Summon(side,"CS2_182"); var exact=Summon(side,"CS2_182"); var high=Summon(side,"CS2_182");
                    low.AttackDamage=threshold-1; exact.AttackDamage=threshold; high.AttackDamage=threshold+1;
                    var card=Generic.DrawCard(p,Cards.FromId("VAN_"+id));
                    var options=p.Options().Where(t=>t.PlayerTaskType==PlayerTaskType.PLAY_CARD && t.Source==card).ToArray();
                    Check(options.Any(t=>t.Target==exact) && options.Any(t=>t.Target==high) && !options.Any(t=>t.Target==low),"legal attack threshold");
                    Check(g.Process(options.First(t=>t.Target==exact)) && exact.Zone.Type==Zone.GRAVEYARD && side.BoardZone.Contains(low) && side.BoardZone.Contains(high),"destroy selected qualifying minion");
                }
            });
        foreach (string id in new[]{"EX1_048","EX1_332","EX1_245"})
            Case("VAN_"+id+"-target-silence", () => {
                foreach (bool opposing in new[]{true,false}) {
                    var p=Match().Player1; var side=opposing?p.Opponent:p;
                    var target=Summon(side,"EX1_008"); var bystander=Summon(side,"EX1_008");
                    Play(p,id,target);
                    Check(!target.HasDivineShield && bystander.HasDivineShield && bystander.Damage==0,"selected shield silenced");
                    Check(id=="EX1_245" ? target.Zone.Type==Zone.GRAVEYARD : side.BoardZone.Contains(target) && target.Damage==0,"damage after silence");
                }
            });
        foreach(var (id,stat,amount) in new[]{("EX1_623","health",3),("EX1_587","windfury",1),("EX1_355","double",2),("EX1_603","damage",1)}) {
            Case("VAN_"+id+"-selected-minion", () => {
                var p=Match().Player1;
                foreach(bool opposing in new[]{false,true}) {
                    if (opposing && (id=="EX1_623" || id=="EX1_587")) {
                        var foe=Summon(p.Opponent,"CS2_182");
                        p.UsedMana=0;
                        var card=Generic.DrawCard(p,Cards.FromId("VAN_"+id));
                        var options=p.Options().Where(t=>t.PlayerTaskType==PlayerTaskType.PLAY_CARD && t.Source==card).ToArray();
                        Check(options.Any(t=>t.Target is Minion) && options.All(t=>t.Target!=foe),"friendly targets only");
                        continue;
                    }
                    var side=opposing?p.Opponent:p; var m=Summon(side,"CS2_182");
                    var other=Summon(side,"CS2_182");
                    Play(p,id,m);
                    Check(other.AttackDamage==4 && other.Health==5 && !other.HasWindfury,"bystander");
                    switch (stat) {
                        case "health": Check(m.Health==5+amount && m.AttackDamage==4,"health buff"); break;
                        case "windfury": Check(m.HasWindfury && m.Health==5,"Windfury"); break;
                        case "double": Check(m.AttackDamage==8 && m.Health==5,"attack doubled"); break;
                        case "damage": Check(m.Damage==1 && m.AttackDamage==6,"damage and attack buff"); break;
                    }
                    m.Silence(); Check(!m.HasWindfury && m.AttackDamage==4 && m.Health==5-m.Damage,"buff removed");
                }
            });
        }
        foreach(var (id,heal,damage) in new[]{("EX1_624",5,5),("EX1_309",3,0)})
            Case("VAN_"+id+"-heal-caster", () => {
                foreach(int missing in new[]{0,2,9}) {
                    var p=Match().Player1; var other=p.Opponent;
                    p.Hero.Damage=missing; var target=Summon(other,"CS2_200");
                    Play(p,id,target);
                    Check(p.Hero.Damage==Math.Max(0,missing-heal) && other.Hero.Damage==0,"heal caster up to maximum");
                    Check(damage==0 ? target.Zone.Type==Zone.GRAVEYARD : target.Damage==damage,"selected minion");
                }
            });
        foreach(string id in new[]{"DS1_055","EX1_621"})
            Case("VAN_"+id+"-group-healing", () => {
                var p=Match().Player1; var other=p.Opponent;
                var ally=Summon(p,"CS2_200"); var enemy=Summon(other,"CS2_200");
                ally.Damage=enemy.Damage=p.Hero.Damage=other.Hero.Damage=5;
                Play(p,id);
                bool all=id=="EX1_621";
                Check(ally.Damage==(all?1:3) && enemy.Damage==(all?1:5),"affected minions");
                Check(p.Hero.Damage==(all?5:3) && other.Hero.Damage==5,"affected heroes");
            });
    }
}
