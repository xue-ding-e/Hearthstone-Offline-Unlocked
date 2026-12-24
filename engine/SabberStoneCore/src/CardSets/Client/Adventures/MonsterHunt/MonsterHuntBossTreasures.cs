using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using static SabberStoneCore.CardSets.Client.Adventures.MonsterHunt.MonsterHuntTreasures;

namespace SabberStoneCore.CardSets.Client.Adventures.MonsterHunt
{
    internal static partial class MonsterHuntActiveTreasures
    {
        // Gnomes have no gameplay race tag. This reconstructed Witchwood-era roster starts
        // with 42 database-associated cards and ends with 10 additional lore candidates.
        internal static readonly IReadOnlyList<string> Gnomes = Array.AsReadOnly(new[] {
            "UNG_020", "KAR_710", "CFM_646", "OG_315", "AT_029", "ICC_820", "GVG_082", "AT_096",
            "GVG_013", "EX1_582", "ICC_083", "CFM_659", "GVG_098", "GVG_092", "CS2_147", "GVG_089",
            "NEW1_019", "EX1_029", "GVG_097", "EX1_096", "NEW1_029", "GVG_109", "EX1_085", "KAR_062",
            "EX1_015", "EX1_522", "EX1_076", "OG_323", "LOOT_306", "GVG_108", "LOOT_415", "GVG_070",
            "CFM_341", "GVG_053", "GVG_011", "EX1_608", "GVG_102", "EX1_083", "OG_286", "OG_302",
            "GVG_122", "AT_027",
            "GIL_693", "EX1_025", "EX1_112", "ICC_407", "GVG_116", "AT_032", "ICC_702", "CFM_325",
            "GIL_549", "GVG_115"
        });

        private static void ApplyBossDrops(Action<int, string, Action<Card>> register)
        {
            register(48589, "GILA_BOSS_23t", card => Effect(card, new CustomTask((g, c, s, t, stack) => {
                var minions = c.HandZone.OfType<Minion>().ToArray();
                foreach (var minion in minions)
                {
                    if (minion.Zone != c.HandZone) continue;
                    int attack = minion.AttackDamage;
                    Generic.DiscardBlock(c, minion);
                    if (attack > 0) Generic.DamageCharFunc((IPlayable)s, c.Opponent.Hero, attack, false);
                }
            })));
            register(48264, "GILA_BOSS_26t2", card => Effect(card, new CustomTask((g, c, s, t, stack) => {
                while (!c.BoardZone.IsFull && g.State != State.COMPLETE)
                    Summon(c, s, Pick(g, Gnomes));
            })));
            register(48269, "GILA_BOSS_27t", card => Effect(card, new CustomTask((g, c, s, t, stack) => {
                var minions = c.BoardZone.Interactable.Concat(c.Opponent.BoardZone.Interactable).ToArray();
                if (minions.Length == 0) return;
                int attack = minions.Sum(m => m.AttackDamage), health = minions.Sum(m => m.Health);
                foreach (var minion in minions) minion.Destroy();
                g.DeathProcessingAndAuraUpdate();
                if (c.BoardZone.IsFull) return;
                var body = (Minion)Entity.FromCard(c, Cards.FromId("GILA_BOSS_27t2"));
                body.AttackDamage = attack;
                body.BaseHealth = health;
                Generic.SummonBlock(g, body, -1, s);
            })));
            register(48268, "GILA_BOSS_27t2", Empty);
            register(48296, "GILA_BOSS_29t", card => Effect(card, new CustomTask((g, c, s, t, stack) => {
                foreach (var minion in c.Opponent.BoardZone.Interactable.ToArray())
                {
                    if (c.BoardZone.IsFull) break;
                    new ControlTask(EntityType.TARGET).Process(g, c, s, minion);
                    if (minion.Controller != c) continue;
                    Generic.AddEnchantmentBlock(g, Cards.FromId("GILA_BOSS_29e"), (IPlayable)s, minion);
                    minion.Damage = 0;
                }
            })));
            register(48295, "GILA_BOSS_29e", card => Enchant(card, Effects.SetAttackHealth(1)));
            register(48318, "GILA_BOSS_33t", card => {
                Empty(card);
                card.Tags[GameTag.IMMUNE] = 1;
                card.Power.Trigger = new SabberStoneCore.Triggers.Trigger(TriggerType.AFTER_ATTACK) {
                    TriggerSource = TriggerSource.HERO,
                    SingleTask = new CustomTask((g, c, s, t, stack) => {
                        if (s is Weapon scythe && g.CurrentEventData?.EventTarget is Minion victim && victim.ToBeDestroyed)
                            Generic.AddEnchantmentBlock(g, Cards.FromId("GILA_BOSS_33e2"), scythe, scythe);
                    })
                };
            });
            register(48319, "GILA_BOSS_33e2", card => Enchant(card, new Effect(GameTag.ATK, EffectOperator.ADD, 1)));
            register(48329, "GILA_BOSS_35t", card => Targeted(card, new CustomTask((g, c, s, t, stack) => {
                if (!(t is Minion minion)) return;
                int health = minion.Health;
                minion.Destroy();
                HealingRules.Heal((IPlayable)s, new[] { c.Hero }, health);
            })));
            register(48330, "GILA_BOSS_37t", card => Effect(card, new AddEnchantmentTask("GILA_BOSS_37e2", EntityType.MINIONS)));
            register(49552, "GILA_BOSS_37e2", card => {
                Empty(card);
                card.Power.DeathrattleTask = new CustomTask((g, c, s, t, stack) => {
                    if (c.BoardZone.IsFull) return;
                    var murloc = Pick(g, Pool(g, s, PoolDestination.Summon, x => x.Type == CardType.MINION && x.IsRace(Race.MURLOC)));
                    if (murloc != null) Summon(c, s, murloc.Id);
                });
            });
            register(48810, "GILA_BOSS_43t", card => Effect(card, GraveMistake()));
            register(48944, "GILA_BOSS_57t", card => {
                card.ConsumesHistory = true;
                Effect(card, new CustomTask((g, c, s, t, stack) => {
                    var dead = g.HistoryFacts.Query.Deaths().Where(f => f.DefinitionKnown);
                    foreach (var death in Take(g, dead, c.BoardZone.FreeSpace))
                    {
                        if (c.BoardZone.IsFull) continue;
                        var minion = (Minion)Entity.FromCard(c, death.Definition.ReadDefinition());
                        HeraldRules.PreserveTier(death, minion);
                        Generic.SummonBlock(g, minion, -1, s);
                    }
                }));
            });
        }

        internal static ISimpleTask GraveMistake() => new EnqueueTask(2, new ActivateDeathrattleTask(EntityType.ALLMINIONS));

    }
}
