using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Identity;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Model.RandomPools;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;
using static SabberStoneCore.CardSets.Client.Adventures.MonsterHunt.MonsterHuntTreasures;

namespace SabberStoneCore.CardSets.Client.Adventures.MonsterHunt
{
    internal static partial class MonsterHuntActiveTreasures
    {
        private static readonly string[] SharedTreasures = {
            "GILA_806", "GILA_817", "GILA_825", "GILA_506t", "GILA_854", "GILA_412", "GILA_802", "GILA_816a",
            "GILA_827", "GILA_852a", "GILA_608", "GILA_811", "GILA_821a", "GILA_851a", "GILA_853b", "GILA_810",
            "GILA_508", "GILA_801", "GILA_803", "GILA_824", "GILA_820", "GILA_804", "GILA_826", "GILA_850b", "GILA_812"
        };
        private static readonly IReadOnlyDictionary<CardClass, string[]> HunterTreasures = new Dictionary<CardClass, string[]> {
            [CardClass.WARRIOR] = new[] { "GILA_610", "GILA_611", "GILA_612" },
            [CardClass.HUNTER] = new[] { "GILA_413", "GILA_403", "GILA_411", "GILA_401", "GILA_410" },
            [CardClass.ROGUE] = new[] { "GILA_510", "GILA_501", "GILA_507", "GILA_503", "GILA_509" },
            [CardClass.MAGE] = new[] { "GILA_907", "GILA_903", "GILA_910", "GILA_901", "GILA_904", "GILA_906" }
        };

        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            ApplyShared(register);
            ApplyHunterTreasures(register);
            ApplyBossDrops(register);
        }

        private static void ApplyHunterTreasures(Action<int, string, Action<Card>> register)
        {
            // Shaw's minions and weapon.
            register(48421, "GILA_401", card => Effect(card, new CustomTask((g, c, s, t, stack) => {
                var candidates = c.DeckZone.OfType<Minion>().ToList();
                for (int i = 0; i < 3 && candidates.Count > 0 && !c.BoardZone.IsFull; i++)
                {
                    int highest = candidates.Max(m => m.AttackDamage);
                    var minion = Pick(g, candidates.Where(m => m.AttackDamage == highest));
                    candidates.Remove(minion);
                    if (minion.Zone != c.DeckZone) continue;
                    c.DeckZone.Remove(minion);
                    Generic.SummonBlock(g, minion, -1, s);
                }
            })));
            register(48424, "GILA_403", card => {
                card.ConsumesHistory = true;
                ScalingStats(card, p => p.Game.HistoryFacts.Query.Deaths().Count(f =>
                    f.ControllerId == p.Controller.Id && f.DefinitionKnown && f.Definition.ReadDefinition().IsRace(Race.BEAST)));
            });
            register(48497, "GILA_410", card => Targeted(card, new CustomTask((g, c, s, t, stack) => {
                if (!(t is Minion prey)) return;
                var hounds = new List<Minion>();
                while (hounds.Count < 6 && !c.BoardZone.IsFull)
                    hounds.Add(Summon(c, s, "GILA_400t"));
                foreach (var hound in hounds)
                {
                    if (prey.Zone != prey.Controller.BoardZone || prey.ToBeDestroyed) break;
                    if (hound.Zone == c.BoardZone) ForceAttack(hound, prey);
                }
            }), optional: true, enemy: true));
            register(48500, "GILA_411", card => Effect(card, new CustomTask((g, c, s, t, stack) => {
                var candidates = c.DeckZone.OfType<Minion>().Where(m => m.Card.Power?.DeathrattleTask != null).ToList();
                foreach (var original in Take(g, candidates, 3))
                    Generic.AddEnchantmentBlock(g, Cards.FromId("GILA_411e"), (IPlayable)s, s, entityId: original.Id);
            })));
            register(50524, "GILA_411e", card => {
                Empty(card);
                card.Power.DeathrattleTask = new CustomTask((g, c, s, t, stack) => {
                    if (t is Enchantment bone)
                        bone.CapturedCard?.Power?.DeathrattleTask?.Process(g, c, s, null, stack);
                });
            });
            register(49157, "GILA_413", card => {
                Empty(card);
                card.Power.Aura = new AdaptiveEffect(GameTag.ATK, EffectOperator.ADD,
                    p => p.Controller.BoardZone.CountInteractable(), applyAttackToWeapon: true);
            });

            // Darius's Cannon support.
            register(49187, "GILA_610", card => Effect(card, new SummonTask("GILA_601")));
            register(49488, "GILA_611", card => WithTrigger(card, TriggerType.AFTER_ATTACK, TriggerSource.SELF,
                new CustomTask((g, c, s, t, stack) => CannonRules.FireCannons(c))));
            register(49491, "GILA_612", card => {
                Empty(card);
                card.Power.Aura = new AdaptiveCostEffect(p => p.Controller[CannonRules.FiresThisGame]);
            });

            // Tess's three weapons and repeatable Discover.
            register(48454, "GILA_500t", Empty);
            register(48453, "GILA_500t2", Empty);
            register(48452, "GILA_500t3", card => {
                Empty(card);
                card.Tags[CombatRules.Cleave] = 1;
            });
            register(49155, "GILA_510", card => Effect(card, new CustomTask((g, c, s, t, stack) =>
                Offer(c, s, new[] { "GILA_500t", "GILA_500t2", "GILA_500t3" }.Select(Cards.FromId),
                    ComplexTask.Create(new CustomTask(DetachSelection), new WeaponTask(), new CustomTask((game, owner, source, target, chosen) => {
                        if (source is Spell spell)
                            Generic.Copy(owner, source, spell, Zone.HAND);
                    }))))));
            register(48457, "GILA_501", card => Targeted(card, new CustomTask((g, c, s, t, stack) => {
                if (!(t is Minion minion)) return;
                int health = minion.Health;
                int damage = Generic.DamageCharFunc((IPlayable)s, minion, 10, true);
                if (damage > health) Generic.DamageCharFunc((IPlayable)s, c.Opponent.Hero, damage - health, false);
            })));
            register(48462, "GILA_503", card => Effect(card, new AddEnchantmentTask("GILA_503e", EntityType.HAND)));
            register(48461, "GILA_503e", card => Enchant(card, Effects.AddCost(-3)));
            register(48511, "GILA_507", card => WithTrigger(card, TriggerType.CAST_SPELL, TriggerSource.FRIENDLY,
                new AddEnchantmentTask("GILA_507e", EntityType.SOURCE)));
            register(49079, "GILA_507e", card => Enchant(card, new Effect(GameTag.SPELLPOWER, EffectOperator.ADD, 2)));
            register(48512, "GILA_509", card => Effect(card, new CustomTask((g, c, s, t, stack) => {
                var secrets = Pool(g, s, PoolDestination.Other, x => x.IsSecret && x.Class == CardClass.HUNTER && c.SecretZone.All(p => !p.Card.IsSameCardAs(x)));
                foreach (var secret in Take(g, secrets, 5))
                {
                    if (c.SecretZone.IsFull) break;
                    var generated = (Spell)Entity.FromCard(c, secret, new EntityData { [GameTag.CREATOR] = s.Id });
                    ComplexTask.PlaceSecret(generated);
                }
            })));

            // Toki's random generation, transforms, and spell scaling.
            register(48613, "GILA_901", card => Effect(card, new CustomTask((g, c, s, t, stack) => {
                var spells = c.HandZone.Concat(c.Opponent.HandZone).OfType<Spell>().ToArray();
                foreach (var spell in spells)
                    if (spell.Zone == spell.Controller.HandZone && !c.Hero.IsDead && !c.Opponent.Hero.IsDead)
                        AutoPlayRules.Play(spell, s);
            })));
            register(48615, "GILA_903", card => Effect(card, new CustomTask((g, c, s, t, stack) => {
                foreach (var spells in Pool(g, s, PoolDestination.Hand, x => x.Type == CardType.SPELL && MonsterHuntClass(x.Class)).GroupBy(x => x.Class))
                {
                    if (c.HandZone.IsFull) break;
                    Generic.AddHandPhase(c, Entity.FromCard(c, Pick(g, spells)));
                }
            })));
            register(48617, "GILA_904", card => Effect(card, DestroyRandom(1)));
            register(48619, "GILA_906", card => Effect(card, new CustomTask((g, c, s, t, stack) => SwapRules.ExchangeHands(c))));
            register(48620, "GILA_907", card => {
                card.ConsumesHistory = true;
                ScalingStats(card, p => p.Game.HistoryFacts.Query.Casts().Count(f =>
                    f.ControllerId == p.Controller.Id && f.Outcome == HistoryCastOutcome.Started));
            });
            register(49318, "GILA_910", card => Effect(card, new CustomTask((g, c, s, t, stack) => {
                var minions = c.BoardZone.Interactable.Concat(c.Opponent.BoardZone.Interactable).ToArray();
                var pool = Pool(g, s, PoolDestination.Transform, x => x.Type == CardType.MINION);
                foreach (var minion in minions)
                {
                    var form = Pick(g, pool.Where(x => x.Cost == minion.Card.Cost + 3));
                    if (form != null) Generic.ChangeEntityBlock(minion.Controller, minion, form, true);
                }
            })));
        }

        private static void Effect(Card card, ISimpleTask task)
        {
            Empty(card);
            card.Power.PowerTask = task;
        }

        private static void Targeted(Card card, ISimpleTask task, bool optional = false, bool enemy = false)
        {
            var requirements = new Dictionary<PlayReq, int> {
                { optional ? PlayReq.REQ_TARGET_IF_AVAILABLE : PlayReq.REQ_TARGET_TO_PLAY, 0 },
                { PlayReq.REQ_MINION_TARGET, 0 }
            };
            if (enemy) requirements.Add(PlayReq.REQ_ENEMY_TARGET, 0);
            card.SetPlayRequirements(requirements);
            Effect(card, task);
        }

        private static void WithTrigger(Card card, TriggerType kind, TriggerSource source, ISimpleTask task)
        {
            Empty(card);
            card.Power.Trigger = new Trigger(kind) { TriggerSource = source, SingleTask = task };
        }

        private static void ScalingStats(Card card, Func<IPlayable, int> amount)
        {
            Empty(card);
            card.Power.Aura = new MultiAura(
                new AdaptiveEffect(GameTag.ATK, EffectOperator.ADD, amount),
                new AdaptiveEffect(GameTag.HEALTH, EffectOperator.ADD, amount));
        }

        internal static T Pick<T>(Game game, IEnumerable<T> candidates)
        {
            var pool = candidates as IReadOnlyList<T> ?? candidates.ToArray();
            return pool.Count == 0 ? default : pool[MonsterHuntCards.Pick(game, pool.Count)];
        }

        private static IEnumerable<T> Take<T>(Game game, IEnumerable<T> candidates, int count)
        {
            var pool = candidates.ToList();
            for (int i = 0; i < count && pool.Count > 0; i++)
            {
                int index = MonsterHuntCards.Pick(game, pool.Count);
                yield return pool[index];
                pool.RemoveAt(index);
            }
        }

        internal static Card[] Pool(Game game, IEntity source, PoolDestination destination, Func<Card, bool> condition) =>
            MatchRandomPool.For(game, destination, source).All
                .Where(card => card.Collectible && card.Implemented && condition(card))
                .OrderBy(card => card.Id, StringComparer.Ordinal).Distinct(CardIdentity.Comparer).ToArray();

        private static bool MonsterHuntClass(CardClass cls) => cls == CardClass.DRUID || cls == CardClass.HUNTER ||
            cls == CardClass.MAGE || cls == CardClass.PALADIN || cls == CardClass.PRIEST || cls == CardClass.ROGUE ||
            cls == CardClass.SHAMAN || cls == CardClass.WARLOCK || cls == CardClass.WARRIOR;

        private static Minion Summon(Controller owner, IEntity source, string id)
        {
            var token = (Minion)Entity.FromCard(owner, Cards.FromId(id));
            Generic.SummonBlock(owner.Game, token, -1, source);
            return token;
        }

        private static void Offer(Controller controller, IEntity source, IEnumerable<Card> cards, ISimpleTask afterPick = null)
        {
            var offer = cards.ToArray();
            if (offer.Length == 0) return;
            Generic.CreateChoiceCards.Invoke(controller, source, null, ChoiceType.GENERAL,
                afterPick == null ? ChoiceAction.HAND : ChoiceAction.STACK, offer, afterPick);
            var choice = controller.Choice;
            while (choice?.NextChoice != null) choice = choice.NextChoice;
            if (choice != null)
                foreach (int id in choice.Choices) DiscoverRealRules.PrepareDiscover(source, controller.Game.IdEntityDic[id]);
        }

        private static void DetachSelection(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            foreach (var card in stack.Playables) card.Zone?.Remove(card);
        }

        internal static void ForceAttack(Minion attacker, Minion defender)
        {
            var game = attacker.Game;
            var context = game.CurrentEventData;
            if (Generic.AttackBlock(attacker.Controller, attacker, defender, true, false))
                attacker.Controller.NumOptionsPlayedThisTurn--;
            game.CurrentEventData = context;
        }

        private static ISimpleTask DestroyRandom(int count) => new CustomTask((g, c, s, t, stack) => {
            foreach (var minion in Take(g, c.Opponent.BoardZone.Interactable.Where(m => !m.ToBeDestroyed), count))
                minion.Destroy();
        });
    }
}
