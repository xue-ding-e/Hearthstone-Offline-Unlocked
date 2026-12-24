// SPDX-License-Identifier: AGPL-3.0-only
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.src.Loader;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;
using SabberStoneCore.CardSets.Client.Adventures.SharedAdventure;

namespace SabberStoneCore.CardSets.Client.Adventures.TombsOfTerror
{
    internal static partial class TombsCardScripts
    {
        private static void TombsSanctum(IDictionary<string, CardDef> cards)
        {
            cards.Add("ULDA_Explorers", new CardDef(new Power()));
            cards.Add("ULDA_BOSS_67d", new CardDef(new Power { PowerTask = TombsFinale.PickExplorerOrPower }));
            cards.Add("ULDA_BOSS_67h", new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.TAKE_DAMAGE) { TriggerSource = TriggerSource.HERO,
                    SingleTask = new CustomTask((g, c, s, t, stack) => TombsBossPhases.Advance(g)) }
            }));
            cards.Add("ULDA_031", new CardDef(new Power()));
            cards.Add("ULDA_032", new CardDef(new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    foreach (var minion in TombsAllMinions(c))
                        Generic.DamageCharFunc((IPlayable)s, minion, 3, false);
                    TombsSummon(g, c, "ULDA_031", s);
                })
            }));
            cards.Add("ULDA_BOSS_67p1", new CardDef(TombsFriendlyMinion, new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (t is Minion golem && golem.Card.Id == "ULDA_031")
                        Generic.ChangeEntityBlock(c, golem, Cards.FromId("ULDA_032"), true);
                })
            }) { Configure = card => card.SourceTargetingPredicate = (source, target) => target.Card.Id == "ULDA_031" });
            cards.Add("ULDA_BOSS_67p2", new CardDef(TombsEnemyMinion, new Power
                { PowerTask = new AddEnchantmentTask("ULDA_BOSS_67p2e", EntityType.TARGET) }));
            cards.Add("ULDA_BOSS_67p2e", new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.TURN_START) { EitherTurn = true,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var curse = (Enchantment)s;
                        if (curse.Target is Minion bearer && bearer.Zone == bearer.Controller.BoardZone &&
                            g.CurrentPlayer == curse.Creator.Controller)
                        {
                            foreach (var victim in TombsAllMinions(c).Cast<ICharacter>().Concat(new[] { c.Hero, c.Opponent.Hero }).ToArray())
                                Generic.DamageCharFunc(curse, victim, 5, false);
                            curse.Remove();
                        }
                    }) }
            }));
            cards.Add("ULDA_BOSS_67p3", TombsPassive(new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_PLAY_CARD) { TriggerSource = TriggerSource.ALL, EitherTurn = true,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (c.Hero.HeroPower != s || t == null) return;
                        int cost = CostRules.LastPlayedCost(t.Controller);
                        if (cost <= 0) return;
                        var hero = t.Controller.Hero;
                        bool alive = !hero.ToBeDestroyed && hero.Health > 0;
                        Generic.DamageCharFunc((IPlayable)s, hero, cost, false);
                        if (alive && t.Controller == g.Player1 && (hero.ToBeDestroyed || hero.Health <= 0))
                            TombsFinale.MarkSoulPyreLethal(g);
                    }) }
            }));
            cards.Add("ULDA_BOSS_67t", new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    foreach (var id in new[] { "OG_280", "OG_133", "OG_042", "OG_134" }) TombsSummon(g, c, id, s);
                })
            }));
            // Use the Sanctum's controller enchantment for Rakanishu's persistent Lackey watcher.
            const string watcherId = "ULDA_BOSS_67e2";
            cards.Add(watcherId, new CardDef(new Power { Trigger = RakanishuWatcher }));
            cards.Add("ULDA_033", new CardDef(new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
            {
                if (c.AppliedEnchantments?.Any(e => e.Card.Id == watcherId) != true)
                {
                    var watcher = Enchantment.GetInstance(c, (IPlayable)s, c, Cards.FromId(watcherId));
                    watcher.Power.Trigger.Activate(watcher);
                }
                foreach (var lackey in c.DeckZone.Concat(c.HandZone).Concat(c.BoardZone.Interactable).Where(TombsIsLackey).ToArray())
                    EmpowerSanctumLackey(g, (IPlayable)s, lackey);
            }) }));

        }

        private static readonly Trigger RakanishuWatcher = new MultiTrigger(
            SanctumLackeyArrival(TriggerType.ZONE), SanctumLackeyArrival(TriggerType.SHUFFLE_INTO_DECK));

        private static Trigger SanctumLackeyArrival(TriggerType type) => new Trigger(type)
        {
            TriggerSource = TriggerSource.FRIENDLY,
            Condition = new SelfCondition(TombsIsLackey),
            FastExecution = true,
            SingleTask = new CustomTask((g, c, s, t, stack) =>
            {
                if (s is Enchantment { Target: Controller } && t?.Controller == c && t is not Minion { Untouchable: true })
                    EmpowerSanctumLackey(g, (IPlayable)s, t);
            })
        };

        private static void EmpowerSanctumLackey(Game game, IPlayable source, IPlayable card)
        {
            if (!TombsIsLackey(card) || card.AppliedEnchantments?.Any(e => e.Card.Id == "ULD_168e3") == true) return;
            var effect = Cards.FromId("ULD_168e3");
            if (game.History) Generic.AddEnchantmentBlock(game, effect, source, card);
            else
            {
                Enchantment.GetInstance(source.Controller, source, card, effect);
                effect.Power.Enchant.ActivateTo(card);
            }
        }
    }
}
