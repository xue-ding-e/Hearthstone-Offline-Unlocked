using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Conditions;
using SabberStoneCore.EffectSystem;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Model.Zones;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.CardSets.Client.Sets.Wild
{
    internal static class WildDemonHunterCards
    {
        internal static readonly string[] CollectibleIds = new[]
        {
            "BT_175", "BT_173", "BT_187", "BT_429", "BT_490", "BT_601",
            "BT_937", "BT_427", "BT_430", "BT_753", "BT_814", "SCH_600",
            "AV_118", "AV_204", "AV_261", "AV_265", "AV_269", "BAR_325",
            "BAR_326", "BAR_327", "BAR_328", "BAR_329", "BAR_330", "BAR_333", "SCH_357"
        };

        private static readonly string[] DemonCompanions = { "SCH_600t1", "SCH_600t2", "SCH_600t3" };

        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            void Register(int dbfId, string id, Action<Card> configure = null)
            {
                register(dbfId, id, card => {
                    card.Implemented = true;
                    card.ExcludeFromLegacyRandomPools = true;
                    configure?.Invoke(card);
                });
            }

            Register(56928, "BT_175", card => card.Power = new Power { PowerTask = ComplexTask.Create(
                new AddEnchantmentTask("BT_175e", EntityType.HERO), new AddCardTo("BT_175t", EntityType.HAND)) });
            Register(56938, "BT_175e", card => ConfigureEnchant(card, Effects.Attack_N(2), oneTurn: true));
            Register(56935, "BT_175t", card => card.Power = new Power {
                PowerTask = new AddEnchantmentTask("BT_175e", EntityType.HERO)
            });
            Register(56841, "BT_173", card => ConfigureSummonSpell(card, new SummonTask("BT_036t", 6)));
            Register(56927, "BT_036t");
            Register(58202, "BT_187", KaynSunfury.Configure);
            Register(60283, "BT_187e");
            Register(60284, "BT_187e2");

            Register(56899, "BT_429", card => card.Power = new Power { PowerTask = new CustomTask(StartMetamorphosis) });
            Register(56877, "BT_429p", ConfigureDemonicBlast);
            Register(56876, "BT_429p2", ConfigureDemonicBlast);
            Register(58452, "BT_490", card => {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> {
                    { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_ENEMY_TARGET, 0 }
                });
                card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) => {
                    if (t is Minion minion && !minion.Untouchable && minion.Zone == c.Opponent.BoardZone)
                        minion.Silence();
                    if (OutcastRules.PlayedFromEdge((IPlayable)s)) Generic.Draw(c);
                }) };
            });
            Register(58201, "BT_601", card => card.Power = new Power { PowerTask = new CustomTask(DrawSkullCards) });
            Register(58605, "BT_601e", card => ConfigureEnchant(card, Effects.ReduceCost(3)));
            Register(56652, "BT_937", card => {
                card.ConsumesHistory = true;
                card.Power = new Power { Trigger = new Trigger(TriggerType.AFTER_PLAY_CARD) {
                    TriggerSource = TriggerSource.FRIENDLY,
                    Condition = new SelfCondition(WasPlayedFromHandEdge),
                    SingleTask = new DamageTask(1, EntityType.ENEMIES)
                } };
            });
            Register(56873, "BT_427", card => {
                card.HistoryDisplay(GameTag.TAG_SCRIPT_DATA_NUM_1, FriendlyDeathsThisTurn);
                card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                    new DrawTask(c.NumFriendlyMinionsThatDiedThisTurn).Process(g, c, s, t, stack)) };
            });
            Register(56900, "BT_430", card => card.Power = new Power { Trigger = new Trigger(TriggerType.AFTER_ATTACK) {
                TriggerSource = TriggerSource.HERO,
                OwnerCondition = new SelfCondition(p => p == p.Controller.Hero.Weapon && p.Game.CurrentEventData?.EventTarget is Minion),
                SingleTask = new CustomTask((g, c, s, t, stack) => c.Hero.IsExhausted = false)
            } });
            Register(58610, "BT_753", card => card.Power = new Power {
                PowerTask = new AddEnchantmentTask("BT_753e", EntityType.OP_CONTROLLER)
            });
            Register(58608, "BT_753e", card => card.Power = new Power { Trigger = new Trigger(TriggerType.TURN_START) {
                EitherTurn = true,
                OwnerCondition = new SelfCondition(p => p is Enchantment e && e.Target == p.Game.CurrentPlayer),
                RemoveAfterTriggered = true,
                SingleTask = new CustomTask(BurnMana)
            } });
            Register(58524, "BT_814", card => card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) => {
                if (s is Minion { Untouchable: false } minion && minion.Zone == c.BoardZone
                    && OutcastRules.PlayedFromEdge(minion))
                    Generic.AddEnchantmentBlock(g, Cards.FromId("BT_814e"), minion, minion);
            }) });
            Register(58525, "BT_814e", card => ConfigureEnchant(card, Effects.Immune, oneTurn: true));
            Register(59394, "SCH_600", card => ConfigureSummonSpell(card, new CustomTask((g, c, s, t, stack) => {
                if (c.BoardZone.IsFull) return;
                string companion = DemonCompanions[g.Random.Next(DemonCompanions.Length)];
                g.OnRandomHappened(true);
                new SummonTask(companion).Process(g, c, s, t, stack);
            })));
            Register(59391, "SCH_600t1");
            Register(59392, "SCH_600t2");
            Register(59393, "SCH_600t3", card => card.Power = new Power {
                Aura = new Aura(AuraType.BOARD_EXCEPT_SOURCE, "SCH_600t3e")
            });
            Register(59688, "SCH_600t3e", card => ConfigureEnchant(card, Effects.Attack_N(1)));

            Register(69577, "AV_118", card => card.Power = new Power { Trigger = new Trigger(TriggerType.AFTER_ATTACK) {
                TriggerSource = TriggerSource.HERO,
                SingleTask = new SummonTask("BT_922t", 2)
            } });
            Register(56592, "BT_922t");
            Register(66951, "AV_204", card => {
                card.Tags[GameTag.HERO_POWER] = 66952;
                card.ConsumesHistory = true;
                card.HistoryDisplay(GameTag.TAG_SCRIPT_DATA_NUM_1, FelbatAttack);
                card.Power = new Power { PowerTask = new CustomTask(SummonFelbats) };
            });
            Register(66952, "AV_204p", card => card.Power = new Power {
                PowerTask = new AddEnchantmentTask("AV_204e", EntityType.HERO),
                Trigger = new Trigger(TriggerType.AFTER_ATTACK) {
                    TriggerSource = TriggerSource.MINIONS,
                    OwnerCondition = new SelfCondition(p => p == p.Controller.Hero.HeroPower && p.IsExhausted),
                    SingleTask = new CustomTask((g, c, s, t, stack) => ((HeroPower)s).IsExhausted = false)
                }
            });
            Register(66956, "AV_204e", card => ConfigureEnchant(card, Effects.Attack_N(2), oneTurn: true));
            Register(67880, "AV_204t2");
            Register(67886, "AV_261", card => card.Power = new Power { Trigger = new Trigger(TriggerType.DEATH) {
                TriggerSource = TriggerSource.MINIONS,
                OwnerCondition = new SelfCondition(p => p is Minion { Untouchable: false }),
                SingleTask = new AddEnchantmentTask("AV_261e", EntityType.SOURCE)
            } });
            Register(68060, "AV_261e", card => ConfigureEnchant(card, Effects.Attack_N(1)));
            Register(67894, "AV_265", card => {
                card.ConsumesHistory = true;
                card.Power = new Power { Aura = new AdaptiveCostEffect(p =>
                    p.Game.HistoryFacts.Query.Deaths().Count(death => death.ControllerId == p.Controller.Id)) };
            });
            Register(68216, "AV_269", card => ConfigureSummonSpell(card, new CustomTask(SummonFlankingSatyr)));
            Register(68217, "AV_269e", card => card.Power = new Power { Trigger = new Trigger(TriggerType.DEATH) {
                TriggerSource = TriggerSource.ENCHANTMENT_TARGET,
                RemoveAfterTriggered = true,
                SingleTask = new SummonTask("AV_269t", SummonSide.DEATHRATTLE)
            } });
            Register(69575, "AV_269t");

            Register(63163, "BAR_325", card => card.Power = new Power { DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                RecruitDeathrattleMinions(g, c, s, c.HandZone, 3, 1, EffectContext.DeathrattlePosition(c, s))) });
            Register(63164, "BAR_326", card => card.Power = new Power { DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                RecruitDeathrattleMinions(g, c, s, c.HandZone, 4, 1, EffectContext.DeathrattlePosition(c, s))) });
            Register(63165, "BAR_327", card => ConfigureSummonSpell(card, new SummonTask("BAR_327t", 2)));
            Register(63410, "BAR_327t");
            Register(63166, "BAR_328", card => card.Power = new Power { PowerTask = EffectContext.Task(ctx =>
                ctx.PlayedFromEdge ? ctx.RunLegacy(DrawDeathrattleMinions(2)) : TaskState.COMPLETE) });
            Register(63167, "BAR_329", card => card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                RecruitDeathrattleMinions(g, c, s, c.DeckZone, 5, 3, ((Minion)s).ZonePosition + 1)) });
            Register(63229, "BAR_330", card => card.Power = new Power { DeathrattleTask = DrawDeathrattleMinions(1) });
            Register(63260, "BAR_333", card => card.Power = new Power { PowerTask = new CustomTask(AttackEnemyEdges) });
            Register(63501, "BAR_333e", card => ConfigureEnchant(card, Effects.Immune, oneTurn: true));
            Register(60164, "SCH_357", card => {
                ConfigureSummonSpell(card, new SummonTask("SCH_357t", 3));
                card.Power.Trigger = new Trigger(TriggerType.DEATH) {
                    TriggerActivation = TriggerActivation.HAND,
                    TriggerSource = TriggerSource.MINIONS,
                    SingleTask = new AddEnchantmentTask("SCH_357e", EntityType.SOURCE)
                };
            });
            Register(60166, "SCH_357e", card => ConfigureEnchant(card, Effects.ReduceCost(1)));
            Register(60165, "SCH_357t");
        }

        private static void ConfigureEnchant(Card card, IEffect effect, bool oneTurn = false)
        {
            card.Power = new Power { Enchant = new Enchant(effect) { IsOneTurnEffect = oneTurn } };
        }

        private static void ConfigureSummonSpell(Card card, ISimpleTask task)
        {
            card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_NUM_MINION_SLOTS, 1 } });
            card.Power = new Power { PowerTask = task };
        }

        private static void StartMetamorphosis(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var current = c.Hero.HeroPower;
            int originalId = current.Card.Id == "BT_429p" || current.Card.Id == "BT_429p2"
                ? current[GameTag.TAG_SCRIPT_DATA_ENT_1] : current.Id;
            var blast = (HeroPower)Entity.FromCard(c, Cards.FromId("BT_429p"), new EntityData {
                [GameTag.CREATOR] = source.Id,
                [GameTag.TAG_SCRIPT_DATA_ENT_1] = originalId
            });
            c.SetasideZone.Add(current);
            c.Hero.HeroPower = blast;
            BasicHeroPowerRules.EnrollPowerAuras(c, blast);
        }

        private static void ConfigureDemonicBlast(Card card)
        {
            card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 } });
            card.Power = new Power {
                PowerTask = new DamageTask(5, EntityType.TARGET),
                // Inspire fires once per activation, after any extra resolutions of the damage effect.
                Trigger = new Trigger(TriggerType.INSPIRE) {
                    TriggerSource = TriggerSource.SELF,
                    OwnerCondition = new SelfCondition(p => p == p.Controller.Hero.HeroPower),
                    SingleTask = new CustomTask(AdvanceMetamorphosis)
                }
            };
        }

        private static void AdvanceMetamorphosis(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var blast = (HeroPower)source;
            if (c.Hero.HeroPower != blast) return;
            if (blast.Card.Id == "BT_429p")
            {
                blast.Card = Cards.FromId("BT_429p2");
                game.Facts.AdmitDefinition(blast.Card);
                if (game.History) game.PowerHistory.Add(new PowerHistoryChangeEntity {
                    CardId = blast.Card.Id, Entity = PowerHistoryBuilder.FullEntity(blast).Entity
                });
            }
            else if (game.IdEntityDic.TryGetValue(blast[GameTag.TAG_SCRIPT_DATA_ENT_1], out var saved)
                && saved is HeroPower original && original.Zone == c.SetasideZone)
            {
                c.SetasideZone.Add(blast);
                c.SetasideZone.Remove(original);
                original[GameTag.ZONE] = (int)Zone.PLAY;
                original.IsExhausted = false;
                c.Hero.HeroPower = original;
                BasicHeroPowerRules.EnrollPowerAuras(c, original);
                game.AuraUpdate();
            }
        }

        private static bool WasPlayedFromHandEdge(IPlayable played)
        {
            var play = played.Game.HistoryFacts.Query.LatestPlay(played.Id);
            return play != null && play.HandPosition >= 0
                && (play.HandPosition == 0 || play.HandPosition == play.HandCount - 1);
        }

        private static void DrawSkullCards(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            bool discount = OutcastRules.PlayedFromEdge((IPlayable)source);
            for (int i = 0; i < 3 && game.State != State.COMPLETE; i++)
            {
                var drawn = Generic.Draw(c);
                if (discount && drawn?.Zone == c.HandZone)
                    Generic.AddEnchantmentBlock(game, Cards.FromId("BT_601e"), (IPlayable)source, drawn);
            }
        }

        private static void BurnMana(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var enchantment = (Enchantment)source;
            var opponent = (Controller)enchantment.Target;
            opponent.UsedMana += Math.Min(2, Math.Max(0, opponent.RemainingMana));
            enchantment.Remove();
        }

        private static int FriendlyDeathsThisTurn(IPlayable source) => source.Controller.NumFriendlyMinionsThatDiedThisTurn;

        private static int FelbatAttack(IPlayable source) => 1 + source.Game.HistoryFacts.Query.AttacksFinished()
            .Count(attack => attack.ControllerId == source.Controller.Id && attack.AttackerType == CardType.HERO && attack.ReachedCombat);

        private static void SummonFelbats(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            int attack = FelbatAttack((IPlayable)source);
            var definition = Cards.FromId("AV_204t2");
            for (int i = 0; i < 2 && !c.BoardZone.IsFull; i++)
            {
                var felbat = (Minion)Entity.FromCard(c, definition, new EntityData {
                    [GameTag.ATK] = attack, [GameTag.DISPLAYED_CREATOR] = source.Id
                });
                felbat.AttackDamage = attack;
                Generic.SummonBlock(game, felbat, -1, source);
            }
        }

        private static void SummonFlankingSatyr(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var context = new EffectContext(game, c.Id, source.Id);
            int summoned = context.Summon("AV_269t");
            if (summoned != 0 && game.IdEntityDic[summoned] is Minion { Untouchable: false } satyr && satyr.Zone == c.BoardZone)
                Generic.AddEnchantmentBlock(game, Cards.FromId("AV_269e"), (IPlayable)source, satyr);
        }

        private static ISimpleTask DrawDeathrattleMinions(int count) => ComplexTask.DrawFromDeck(count,
            new SelfCondition(p => p is Minion && p.HasDeathrattle));

        private static void RecruitDeathrattleMinions(Game game, Controller c, IEntity source, Zone<IPlayable> zone,
            int maximumCost, int count, int position)
        {
            for (int i = 0; i < count && !c.BoardZone.IsFull; i++)
            {
                var candidates = zone.OfType<Minion>().Where(m => m.HasDeathrattle && m.Cost <= maximumCost).ToArray();
                if (candidates.Length == 0) return;
                var minion = candidates.Length == 1 ? candidates[0] : candidates[game.Random.Next(candidates.Length)];
                if (candidates.Length > 1) game.OnRandomHappened(true);
                zone.Remove(minion);
                Generic.SummonBlock(game, minion, Math.Min(position, c.BoardZone.SlotCount), source);
                if (minion.Zone == c.BoardZone) position = minion.ZonePosition + 1;
            }
        }

        private static void AttackEnemyEdges(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var kurtrus = (Minion)source;
            if (kurtrus.Zone != c.BoardZone || kurtrus.IsDead || kurtrus.Untouchable) return;
            if (OutcastRules.PlayedFromEdge(kurtrus))
                Generic.AddEnchantmentBlock(game, Cards.FromId("BAR_333e"), kurtrus, kurtrus);

            var enemies = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).ToArray();
            if (enemies.Length == 0) return;
            var attack = new AttackTask(EntityType.SOURCE, EntityType.TARGET);
            attack.Process(game, c, kurtrus, enemies[0], stack);
            var right = enemies[enemies.Length - 1];
            if (enemies.Length > 1 && kurtrus.Zone == c.BoardZone && !kurtrus.IsDead && !kurtrus.Untouchable
                && right.Zone == c.Opponent.BoardZone && !right.IsDead && !right.Untouchable)
                attack.Process(game, c, kurtrus, right, stack);
        }
    }
}
