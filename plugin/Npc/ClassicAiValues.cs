// Measured by the engine probes in GoldenTests --classic-ai-values with the Classic catalog installed.
internal static class ClassicAiValues
{
    internal static bool Available => LocalDecks.ClassicCards.Value.Length != 0;
    internal const string Deaths = @"
VAN_EX1_012||0,0,0,0,0,0,1,0,0,0,0,0,0,0,0,0,0,0,0,0|
VAN_EX1_016||1,5.25,5.75,5,0,0,0,0,0,0,-1,-5.25,-5.75,0,0,0,0,0,0,0|
VAN_EX1_029||0,0,0,0,0,0,0,0,0,-2,0,0,0,0,0,0,0,0,0,0|
VAN_EX1_096||0,0,0,0,0,0,1,0,0,0,0,0,0,0,0,0,0,0,0,0|
VAN_EX1_097||0,0,-4,0,0,0,0,0,-2,-2,-1,-3,-4,0,0,0,0,0,0,0|
VAN_EX1_110||1,4,5,4,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0|
VAN_EX1_158e||1,2,2,1,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0|
VAN_EX1_383||0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,15,0,0,0|
VAN_EX1_534||2,4,4,4,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0|
VAN_EX1_556||1,2,1,1,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0|
VAN_EX1_577||0,0,0,0,0,0,0,0,0,0,1,3,3,0,0,0,0,0,0,0|";
    internal const string Triggers = @"
VAN_CS2_237|OwnMinion|Partial|0.111|0,0,0,0,0,0,1,0,0,0,0,0,0,0,0,0,0,0,0,0
VAN_EX1_007|SelfDamage|Priced|1|0,0,0,0,0,0,1,0,0,0,0,0,0,0,0,0,0,0,0,0
VAN_EX1_044|OwnCard|Priced|1|0,1,1,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0
VAN_EX1_055|OwnSpell|Priced|1|0,2,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0
VAN_EX1_084|OwnMinion|NoEffect|0|
VAN_EX1_095|OwnSpell|Priced|1|0,0,0,0,0,0,1,0,0,0,0,0,0,0,0,0,0,0,0,0
VAN_EX1_399|SelfDamage|Priced|1|0,3,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0
VAN_EX1_559|OwnSpell|Priced|1|0,0,0,0,0,0,1,0,0,0,0,0,0,0,0,1,0,0,0,0
VAN_EX1_614|OwnCard|Priced|1|1,2,1,1,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0
VAN_NEW1_012|OwnSpell|Priced|1|0,1,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0
VAN_NEW1_019|OwnMinion|Priced|1|0,0,0,0,0,0,0,0,0,-0.125,0,0,-0.875,0,0,0,0,0,0,0
VAN_NEW1_020|OwnSpell|Priced|1|0,0,-3,0,0,0,0,0,0,0,0,0,-1.688,0,0,0,0,0,0,0
VAN_NEW1_026|OwnSpell|Priced|1|1,1,1,1,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0";
    internal const string Powers = " VAN_HERO_03bp VAN_HERO_03bp2 VAN_HERO_06bp VAN_HERO_06bp2 VAN_HERO_10bp VAN_HERO_10bp2";
}
