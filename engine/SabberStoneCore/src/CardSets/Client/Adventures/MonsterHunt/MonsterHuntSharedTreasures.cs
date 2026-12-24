using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Identity;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using static SabberStoneCore.CardSets.Client.Adventures.MonsterHunt.MonsterHuntTreasures;

namespace SabberStoneCore.CardSets.Client.Adventures.MonsterHunt
{
    internal static partial class MonsterHuntActiveTreasures
    {
        private static void ApplyShared(Action<int, string, Action<Card>> register)
        {
            register(48351, "GILA_801", card => WithTrigger(card, TriggerType.AFTER_PLAY_CARD, TriggerSource.FRIENDLY,
                new CustomTask((g, c, s, t, stack) => {
                    if (t is IPlayable cardPlayed && Pick(g, c.Opponent.BoardZone.Interactable.Where(m => !m.ToBeDestroyed)) is Minion victim)
                        Generic.DamageCharFunc((IPlayable)s, victim, cardPlayed[GameTag.TAG_LAST_KNOWN_COST_IN_HAND], false);
                })));
            register(48352, "GILA_802", card => Effect(card, new CustomTask((g, c, s, t, stack) => {
                var ids = SharedTreasures.AsEnumerable();
                if (HunterTreasures.TryGetValue(c.Hero.Card.Class, out var exclusive)) ids = ids.Concat(exclusive);
                Offer(c, s, Take(g, ids.Select(Cards.FromId), 3));
            })));
            register(48353, "GILA_803", card => Targeted(card, new CustomTask((g, c, s, t, stack) => {
                t?.Destroy();
                while (!c.HandZone.IsFull) Generic.AddHandPhase(c, Entity.FromCard(c, Cards.FromId("GAME_005")));
            }), optional: true));
            register(48354, "GILA_804", card => Targeted(card, new CustomTask((g, c, s, t, stack) => {
                if (!(t is Minion minion)) return;
                Card definition = minion.Card;
                minion.Silence();
                minion.Destroy();
                g.DeathProcessingAndAuraUpdate();
                if (c.BoardZone.IsFull) return;
                var copy = (Minion)Entity.FromCard(c, definition);
                Generic.AddEnchantmentBlock(g, Cards.FromId("GILA_804e"), (IPlayable)s, copy);
                Generic.SummonBlock(g, copy, -1, s);
            })));
            register(49397, "GILA_804e", card => Enchant(card, Effects.SetAttackHealth(10)));
            register(48359, "GILA_806", card => Effect(card, new CustomTask((g, c, s, t, stack) => {
                var deck = c.DeckZone.Select(p => p.Card).Distinct(CardIdentity.Comparer).ToArray();
                for (int i = 0; i < 3; i++) Offer(c, s, Take(g, deck, 3));
            })));
            register(48368, "GILA_810", card => Effect(card, new CustomTask((g, c, s, t, stack) => {
                foreach (var minion in Take(g, c.HandZone.OfType<Minion>(), Math.Min(2, c.BoardZone.FreeSpace)))
                {
                    if (minion.Zone != c.HandZone || c.BoardZone.IsFull) continue;
                    c.HandZone.Remove(minion);
                    Generic.AddEnchantmentBlock(g, Cards.FromId("GILA_810e"), (IPlayable)s, minion);
                    Generic.SummonBlock(g, minion, -1, s);
                }
            })));
            register(50777, "GILA_810e", card => Enchant(card, new Effect(GameTag.CHARGE, EffectOperator.SET, 1)));
            register(48369, "GILA_811", card => Effect(card, new CustomTask((g, c, s, t, stack) => {
                var stolen = Pick(g, c.Opponent.HandZone);
                if (stolen != null) Generic.Copy(c, s, stolen, Zone.HAND, initialize: copy => copy.Cost = Math.Max(0, copy.Cost - 3));
            })));
            register(48370, "GILA_812", card => Effect(card, new CustomTask((g, c, s, t, stack) => {
                var minions = c.Opponent.DeckZone.OfType<Minion>().ToArray();
                if (minions.Length == 0) return;
                for (int i = 0, slots = c.BoardZone.FreeSpace; i < slots && !c.BoardZone.IsFull; i++)
                    Generic.Copy(c, s, Pick(g, minions), Zone.PLAY);
            })));
            register(48403, "GILA_816a", card => Effect(card, Chain(SummonCosts(3), "GILA_816b")));
            register(48404, "GILA_816b", card => Effect(card, Chain(SummonCosts(6), "GILA_816c")));
            register(48405, "GILA_816c", card => Effect(card, SummonCosts(3, 6, 9)));
            register(48387, "GILA_817", card => Effect(card, Chain(new EnqueueTask(3, new SummonTask("GILA_817t")), "GILA_818")));
            register(48386, "GILA_817t", Empty);
            register(48389, "GILA_818", card => Effect(card, Chain(new EnqueueTask(3, new SummonTask("GILA_818t")), "GILA_819")));
            register(48388, "GILA_818t", Empty);
            register(48391, "GILA_819", card => Effect(card, new EnqueueTask(3, new SummonTask("GILA_819t"))));
            register(48390, "GILA_819t", Empty);
            register(48399, "GILA_820", card => Effect(card, new EnqueueTask(12, new CustomTask((g, c, s, t, stack) => {
                if (c.Hero.IsDead || c.Opponent.Hero.IsDead) return;
                var targets = c.BoardZone.Interactable.Concat(c.Opponent.BoardZone.Interactable)
                    .Where(m => !m.ToBeDestroyed).Cast<ICharacter>().Concat(new[] { c.Hero, c.Opponent.Hero });
                Generic.DamageCharFunc((IPlayable)s, Pick(g, targets), 3, true);
                g.DeathProcessingAndAuraUpdate();
            }))));
            register(48400, "GILA_821a", card => Effect(card, Chain(DestroyRandom(1), "GILA_821b")));
            register(48401, "GILA_821b", card => Effect(card, Chain(DestroyRandom(2), "GILA_821c")));
            register(48402, "GILA_821c", card => Effect(card, ComplexTask.Create(
                new SilenceTask(EntityType.OP_MINIONS), new DestroyTask(EntityType.OP_MINIONS))));
            register(48816, "GILA_824", card => Targeted(card, new CustomTask((g, c, s, t, stack) => {
                int bonus = 2 * c.BoardZone.CountInteractable();
                if (t != null && bonus > 0) Generic.AddEnchantmentBlock(g, Cards.FromId("GILA_824e"), (IPlayable)s, t, bonus, bonus);
            })));
            register(48815, "GILA_824e", card => {
                Empty(card);
                card.Power.Enchant = new Enchant(Effects.Attack_N(0), Effects.Health_N(0)) { UseScriptTag = true };
            });
            register(48818, "GILA_825", card => Targeted(card, new AddEnchantmentTask("GILA_825e", EntityType.TARGET)));
            register(50764, "GILA_825d", Empty);
            register(48817, "GILA_825e", card => {
                Enchant(card, Effects.AttackHealth_N(2));
                card.Power.DeathrattleTask = new CustomTask((g, c, s, t, stack) => {
                    var recipient = Pick(g, c.BoardZone.Interactable.Where(m => m != s && !m.ToBeDestroyed));
                    if (recipient != null) Generic.AddEnchantmentBlock(g, Cards.FromId("GILA_825e"), (IPlayable)s, recipient);
                });
            });
            register(48994, "GILA_826", card => WithTrigger(card, TriggerType.TAKE_DAMAGE, TriggerSource.SELF,
                new CustomTask((g, c, s, t, stack) => {
                    if (s is Minion minion && !minion.ToBeDestroyed && minion.Health > 0) minion.HasDivineShield = true;
                })));
            register(49343, "GILA_827", card => WithTrigger(card, TriggerType.DRAW, TriggerSource.ENEMY,
                new CustomTask((g, c, s, t, stack) => {
                    if (t != null) Generic.Copy(c, s, t, Zone.HAND);
                })));
            register(48378, "GILA_850b", card => Effect(card, ComplexTask.Create(new HealFullTask(EntityType.HERO), new DrawTask(5))));
            register(48380, "GILA_851a", card => TransformAtTurnStart(card, "GILA_851b"));
            register(48382, "GILA_851b", card => TransformAtTurnStart(card, "GILA_851c"));
            register(48381, "GILA_851c", Empty);
            register(48384, "GILA_852a", card => Effect(card, Chain(new AddEnchantmentTask("GILA_852ae", EntityType.MINIONS), "GILA_852b")));
            register(49335, "GILA_852ae", card => HornEnchant(card, 1));
            register(48383, "GILA_852b", card => Effect(card, Chain(new AddEnchantmentTask("GILA_852be", EntityType.MINIONS), "GILA_852c")));
            register(49336, "GILA_852be", card => HornEnchant(card, 2));
            register(48385, "GILA_852c", card => Effect(card, new AddEnchantmentTask("GILA_852ce", EntityType.MINIONS)));
            register(49337, "GILA_852ce", card => HornEnchant(card, 4));
            register(48398, "GILA_853b", card => Effect(card, new CustomTask((g, c, s, t, stack) => {
                var drawn = Generic.Draw(c);
                if (drawn == null) return;
                for (int i = 0; i < 2; i++) Generic.Copy(c, s, drawn, Zone.HAND, initialize: copy => copy.Cost = 0);
            })));
            register(50535, "GILA_854", card => WithTrigger(card, TriggerType.AFTER_ATTACK, TriggerSource.SELF,
                new CustomTask((g, c, s, t, stack) => {
                    if (s is Minion minion && minion.Zone == c.BoardZone && !minion.ToBeDestroyed && g.CurrentEventData?.EventTarget is Minion)
                        Generic.ChangeEntityBlock(c, minion, Cards.FromId("GILA_854t"), true);
                })));
            register(50536, "GILA_854t", Empty);
            register(48494, "GILA_506t", card => Effect(card, ComplexTask.Create(new HealFullTask(EntityType.MINIONS),
                new CustomTask((g, c, s, t, stack) => {
                    foreach (var minion in c.BoardZone.Interactable)
                    {
                        minion.NumAttacksThisTurn = 0;
                        if (!minion.IsFrozen) minion.IsExhausted = false;
                    }
                }))));
            register(48761, "GILA_412", card => Effect(card, new AddEnchantmentTask("GILA_412e", EntityType.MINIONS)));
            register(48760, "GILA_412e", card => Enchant(card,
                Effects.AttackHealth_N(1).Append<IEffect>(new Effect(GameTag.LIFESTEAL, EffectOperator.SET, 1)).ToArray()));
            register(47987, "GILA_608", card => Targeted(card, new CustomTask((g, c, s, t, stack) => {
                if (!(t is Minion minion)) return;
                if (minion.Controller != c && c.HandZone.IsFull) { minion.Destroy(); return; }
                if (minion.Controller != c)
                {
                    minion.Controller.BoardZone.Remove(minion);
                    minion.Reset();
                    SwapRules.TransferController(minion, c);
                    Generic.AddHandPhase(c, minion);
                }
                else Generic.ReturnToHandBlock(c, minion);
                if (minion.Zone == c.HandZone) minion.Cost = 0;
            })));
            register(48510, "GILA_508", card => WithTrigger(card, TriggerType.ATTACK, TriggerSource.HERO,
                new CustomTask((g, c, s, t, stack) => {
                    if (g.CurrentEventData?.EventTarget is Minion defender) defender.Silence();
                })));
        }

        private static ISimpleTask Chain(ISimpleTask effect, string upgrade) => ComplexTask.Create(effect,
            new CustomTask((g, c, s, t, stack) => Generic.ShuffleIntoDeck(c, s, Entity.FromCard(c, Cards.FromId(upgrade)), revealGenerated: true)));

        private static ISimpleTask SummonCosts(params int[] costs) => new CustomTask((g, c, s, t, stack) => {
            var pool = Pool(g, s, PoolDestination.Summon, x => x.Type == CardType.MINION);
            foreach (int cost in costs)
            {
                if (c.BoardZone.IsFull) break;
                var minion = Pick(g, pool.Where(x => x.Cost == cost));
                if (minion != null) Generic.SummonBlock(g, (Minion)Entity.FromCard(c, minion), -1, s);
            }
        });

        private static void TransformAtTurnStart(Card card, string form) =>
            WithTrigger(card, TriggerType.TURN_START, TriggerSource.ALL, new CustomTask((g, c, s, t, stack) =>
                Generic.ChangeEntityBlock(c, (IPlayable)s, Cards.FromId(form), true)));

        private static void HornEnchant(Card card, int bonus)
        {
            var effects = Effects.AttackHealth_N(bonus).Append<IEffect>(new Effect(GameTag.TAUNT, EffectOperator.SET, 1));
            if (bonus == 4) effects = effects.Append(new Effect(GameTag.DIVINE_SHIELD, EffectOperator.SET, 1));
            Enchant(card, effects.ToArray());
        }
    }
}
