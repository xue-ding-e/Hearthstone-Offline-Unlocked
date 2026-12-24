using System;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;
using static SabberStoneCore.CardSets.Client.Adventures.MonsterHunt.MonsterHuntRounds2To3;
using static SabberStoneCore.CardSets.Client.Adventures.MonsterHunt.MonsterHuntTreasures;

namespace SabberStoneCore.CardSets.Client.Adventures.MonsterHunt
{
    internal static class MonsterHuntHagatha
    {
        private const string Boss = "GILA_BOSS_61h";
        private static readonly string[] ShawPassives = { "LOOTA_801", "GILA_415", "GILA_506" };

        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            register(48954, Boss, Empty);
            register(47631, "GIL_504h", card => Passive(card, TriggerType.AFTER_PLAY_MINION, TriggerSource.MINIONS,
                new CustomTask((g, c, s, t, stack) => {
                    if (c.HandZone.IsFull) return;
                    var spell = MonsterHuntActiveTreasures.Pick(g,
                        MonsterHuntActiveTreasures.Pool(g, s, PoolDestination.Hand, candidate => candidate.Type == CardType.SPELL
                            && candidate.Class == CardClass.SHAMAN));
                    if (spell != null) Generic.AddHandPhase(c, Entity.FromCard(c, spell,
                        new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id }));
                })));
            register(48958, "GILA_BOSS_61t", card => {
                Empty(card);
                card.Power.Trigger = new Trigger(TriggerType.AFTER_CAST) {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new AddEnchantmentTask("GILA_BOSS_61te", EntityType.SOURCE)
                };
            });
            register(50789, "GILA_BOSS_61te", card => Enchant(card,
                new Effect(GameTag.DURABILITY, EffectOperator.ADD, 1)));
            register(48957, "GILA_BOSS_61t3", card => Effect(card,
                new AddEnchantmentTask("CS2_063e", EntityType.OP_MINIONS)));

            register(49564, "GILA_900h2", card => Hunter(card, 3,
                new[] { "GILA_913", "GILA_813", "LOOTA_825" },
                new[] { "EX1_277", "NEW1_012", "UNG_941", "BRM_002", "OG_090", "LOOT_106",
                    "CS2_028", "EX1_559", "AT_009", "EX1_082", "GVG_096", "GVG_119" }));
            register(49563, "GILA_600h2", card => Hunter(card, 5,
                new[] { "GILA_603", "GILA_607", "GILA_805" },
                new[] { "CS2_108", "GIL_654", "ICC_062", "OG_218", "FP1_021", "EX1_407",
                    "GIL_683", "AT_085", "GIL_682", "AT_090", "FP1_012", "AT_099" }, cannon: true));
            register(49566, "GILA_500h4", card => Hunter(card, 8,
                new[] { "GILA_513", "GILA_511", "LOOTA_832" },
                new[] { "AT_060", "EX1_611", "EX1_536", "OG_330", "CFM_781", "GIL_672",
                    "OG_080", "KAR_070", "UNG_064", "EX1_044", "GVG_114", "KAR_711" }));
        }

        internal static bool IsHunterSwap(Card card) =>
            card.Id == "GILA_900h2" || card.Id == "GILA_600h2" || card.Id == "GILA_500h4";

        internal static void OfferOpeningPassive(Game game)
        {
            var shaw = game.Player1;
            if (shaw.Hero.Card.Id != "GILA_400h" || shaw.Opponent.Hero.Card.Id != Boss) return;
            Generic.CreateChoiceCards(shaw, shaw.Hero, null, ChoiceType.GENERAL, ChoiceAction.RUN_PASSIVE,
                ShawPassives.Select(Cards.FromId).ToArray(), null);
        }

        internal static void ReportWounded(Hero hero)
        {
            if (hero.Card.Id == Boss)
                hero.Game[GameTag.MISSION_EVENT] = 106;
            else if (hero.Controller.Opponent.Hero.Card.Id == Boss &&
                (hero.Card.Id == "GILA_400h" || IsHunterSwap(hero.Card)))
                hero.Game[GameTag.MISSION_EVENT] = 105;
        }

        private static void Hunter(Card card, int damage, string[] passives, string[] deck, bool cannon = false)
        {
            Empty(card);
            card.Power.PowerTask = new DecisionBattlecryTask("monster-hunt/" + card.Id + "/v1",
                new DiscoverThenContinueTask(passives[0], passives.Skip(1).ToArray()),
                new CustomTask((g, c, s, t, stack) => {
                    var passive = stack.Playables.Single();
                    StartOfGameRules.ApplyChosenPassive(passive);
                    g.AuraUpdate();
                    new DamageTask(damage, EntityType.ALLMINIONS).Process(g, c, s, null);
                    g.DeathProcessingAndAuraUpdate();
                    foreach (string id in deck)
                    {
                        if (c.DeckZone.IsFull) break;
                        Generic.ShuffleIntoDeck(c, s, Entity.FromCard(c, Cards.FromId(id)));
                    }
                    if (cannon) new SummonTask("GILA_601").Process(g, c, s, null);
                }));
        }
    }
}
