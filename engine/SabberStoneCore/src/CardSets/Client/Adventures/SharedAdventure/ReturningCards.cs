// SPDX-License-Identifier: AGPL-3.0-only
// Returning adventure cards adapted from OpenHS Server (Renovice), DalaranHeistCardsGenHs4-5.cs.
using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.src.Loader;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;
using static SabberStoneCore.CardSets.Client.Adventures.SharedAdventure.AdventureEffects;
using static SabberStoneCore.CardSets.Client.Adventures.SharedAdventure.AdventureTavernRules;

namespace SabberStoneCore.CardSets.Client.Adventures.SharedAdventure
{
    internal static partial class ReturningCards
    {
        internal static void Apply(Action<string, Action<Card>> register)
        {
            var cards = new Dictionary<string, CardDef>(StringComparer.Ordinal);
            Define(cards);
            cards.Add("GBL_001e", new CardDef(new Power { Enchant = new Enchant(Effects.SetCost(1)) }));
            cards.Add("GBL_009e", new CardDef(new Power { Enchant = new Enchant(Effects.SetCost(0)) }));
            foreach (var entry in cards)
                register(entry.Key, card =>
                {
                    Configure(card, entry.Value);
                    switch (card.Id)
                    {
                        case "DALA_728": case "DALA_731": case "DALA_737":
                        case "DALA_739": case "DALA_746": case "DALA_747":
                            StartOfGameRules.DeclareLoadoutPower(card);
                            StartOfGameRules.ExcludeFromOpening(card);
                            break;
                        case "DALA_747e":
                            Generic.DeclareFatigueImmunity(card);
                            break;
                        case "DALA_905e":
                            StartOfGameRules.PrioritizeOpeningUpgrade(card);
                            break;
                    }
                });
        }

        private static void Define(IDictionary<string, CardDef> cards)
        {
            // [DALA_728] Recycling — After a friendly minion dies, gain 2 armor. Live (live-session-20261003-184102 5529): TRIGGER on
            // DALA_728e (TRIGGER_VISUAL), the Armor, then the dummy DALA_728d played at the hero (PlayDummyEffect).
            cards.Add("DALA_728", new CardDef(new Power { PowerTask = new AddEnchantmentTask("DALA_728e", EntityType.CONTROLLER) }));
            cards.Add("DALA_728e", new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.DEATH)
                {
                    TriggerSource = TriggerSource.MINIONS, EitherTurn = true, // (live: TriggerKeyword TRIGGER_VISUAL)
                    SingleTask = new ArmorTask(2)
                }
            }));
            // [DALA_731] Rocket Backpacks — Your minions have Rush. (DALA_731e on the player; DALA_731e2 "Has Rush" on the minions)
            cards.Add("DALA_731", new CardDef(new Power { PowerTask = new AddEnchantmentTask("DALA_731e", EntityType.CONTROLLER) }));
            cards.Add("DALA_731e", new CardDef(new Power { Aura = new Aura(AuraType.BOARD, "DALA_731e2") }));
            cards.Add("DALA_731e2", new CardDef(new Power { Enchant = new Enchant(Effects.Rush) }));
            // [DALA_737] Resourcefulness — At the start of the game, equip a random weapon. Give it +1/+1. (DALA_737e "E.V.I.L. Upgrade:
            // +1 Attack and +1 Durability"; any collectible weapon — the text names no class)
            cards.Add("DALA_737", new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    Card weapon = RandomCard(g, x => x.Type == CardType.WEAPON);
                    if (weapon == null) return;
                    new WeaponTask(weapon.Id).Process(g, c, s, null);
                    if (c.Hero.Weapon != null) Give(g, s, c.Hero.Weapon, "DALA_737e");
                })
            }));
            cards.Add("DALA_737e", new CardDef(new Power
            {
                Enchant = new Enchant(new Effect(GameTag.ATK, EffectOperator.ADD, 1),
                    new Effect(GameTag.DURABILITY, EffectOperator.ADD, 1))
            }));
            // [DALA_739] Book of Wonders — At the start of the game, shuffle 10 'Scrolls of Wonder' into your deck. Live
            // (heist-session-20260929-114419): two POWER blocks (index 0 and 1) of 5 Scrolls each (LOOT_106t, the client's related card).
            ISimpleTask scrolls = new CustomTask((g, c, s, t, stack) =>
            {
                for (int i = 0; i < 10 / 2 && !c.DeckZone.IsFull; i++)
                    Generic.ShuffleIntoDeck(c, s, Entity.FromCard(c, Cards.FromId("LOOT_106t"), new EntityData { [GameTag.CREATOR] = s.Id }));
            });
            cards.Add("DALA_739", new CardDef(new Power { PowerTask = ComplexTask.Create(scrolls, scrolls) }));
            // [DALA_746] Elixir of Vigor — After you play a minion, shuffle two copies of it into your deck. They cost (1). (DALA_746e on
            // the player, TRIGGER_VISUAL; DALA_746d its dummy effect)
            cards.Add("DALA_746", new CardDef(new Power { PowerTask = new AddEnchantmentTask("DALA_746e", EntityType.CONTROLLER) }));
            cards.Add("DALA_746e", new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_PLAY_MINION)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (t == null) return;
                        for (int i = 0; i < 2 && !c.DeckZone.IsFull; i++)
                        {
                            IPlayable copy = Entity.FromCard(c, t.Card, new EntityData { [GameTag.CREATOR] = s.Id });
                            if (Generic.ShuffleIntoDeck(c, s, copy)) Give(g, s, copy, "GBL_001e");
                        }
                    })
                }
            }));
            // [DALA_747] Elixir of Vim — You draw an additional two cards each turn. You are Immune to Fatigue. Live: DALA_747e "Draw 2
            // additional cards each turn" on the player (heist-session RecordedBlockMeta 4/4). (SoloStone: the immunity is the engine's draw
            // rule — Actions/Draw.cs PreDrawPhase skips Fatigue for a player with DALA_747e.)
            cards.Add("DALA_747", new CardDef(new Power { PowerTask = new AddEnchantmentTask("DALA_747e", EntityType.CONTROLLER) }));
            cards.Add("DALA_747e", new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.TURN_START) { SingleTask = new DrawTask(2) }
            }));
            // [DALA_705] Grimmer Patron (3) — At the end of your turn, summon a copy of this minion.
            cards.Add("DALA_705", new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END) { SingleTask = new SummonCopyTask(EntityType.SOURCE) }
            }));
            // [DALA_712] Orb of the Untold (4) — Deal 20 damage split between all enemies. (random 1-damage hits like Avenging Wrath, Spell
            // Damage adds hits; live live-session-20261005-140614 31540: one TARGET + damage per hit)
            cards.Add("DALA_712", new CardDef(new Power
            {
                PowerTask = new EnqueueTask(20, ComplexTask.DamageRandomTargets(1, EntityType.ENEMIES, 1), true)
            }));
            // [DALA_902] Dismiss (0) — Choose a friendly minion. Remove it from your Adventure Deck.
            cards.Add("DALA_902", new CardDef(TavernFriendlyMinion, new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) => TavernDismiss(c, TavernTarget(c, t)))
            }));

            // [DALA_903] Take a Chance (1) — Reduce the cost of a random card in your Adventure Deck to (0).
            cards.Add("DALA_903", new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var eligible = TavernRunDeckCards(c).Where(card => TavernRunDeckCost(c, card) > 0).ToArray();
                    if (eligible.Length > 0)
                        TavernRunBuff(c, s, eligible[g.Random.Next(eligible.Length)], "DALA_903e", revealTarget: true);
                })
            }));
            cards.Add("DALA_903e", new CardDef(new Power { Enchant = new Enchant(Effects.SetCost(0)) }));

            // [DALA_904] Good Food (1) — Increase your starting Health by 5.
            cards.Add("DALA_904", new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) => AddStartingHealth(c, 5))
            }));

            // [DALA_905] Right Hand Man (1) — Choose a friendly minion. It always starts in your hand. (its run enchantment DALA_905e; later
            // games put the card in the opening hand — the adventure's game setup reads it)
            cards.Add("DALA_905", new CardDef(TavernFriendlyMinion, new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) => TavernRunBuff(c, s, TavernTarget(c, t), "DALA_905e"))
            }));
            cards.Add("DALA_905e", new CardDef(new Power()));

            // [DALA_906] Round of Drinks (1) — Add all enemy minions to your Adventure Deck. They gain +1/+1 for this run.
            cards.Add("DALA_906", new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    foreach (Minion m in c.Opponent.BoardZone.Interactable.ToList())
                        if (TavernRecruit(c, s, m)) TavernRunBuff(c, s, m, "DALA_906e");
                })
            }));
            cards.Add("DALA_906e", new CardDef(new Power { Enchant = new Enchant(Effects.AttackHealth_N(1)) }));

            // [DALA_907] Recruit a Veteran (1) — Discover a Legendary minion. Add it to your Adventure Deck. (any class)
            cards.Add("DALA_907", new CardDef(new Power
            {
                PowerTask = new DecisionSpellTask("adventure/DALA_907/v1",
                    DiscoverOffers((g, c) => GenerationPool(g, c).Where(card => card.Type == CardType.MINION
                        && card.Rarity == Rarity.LEGENDARY && ColossalRules.AppendagesFor(card.Id) == null)),
                    new CustomTask((g, c, source, target, stack) =>
                    {
                        if (stack.Playables.FirstOrDefault() is IPlayable picked)
                            TavernNewDeckCards(c, source, picked.Card, 1);
                    }))
            }));

            // [DALA_908] Tell a Story (1) — Give a friendly minion +2/+2 for this run.
            cards.Add("DALA_908", new CardDef(TavernFriendlyMinion, new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) => TavernRunBuff(c, s, TavernTarget(c, t), "DALA_908e"))
            }));
            cards.Add("DALA_908e", new CardDef(new Power { Enchant = new Enchant(Effects.AttackHealth_N(2)) }));

            // [DALA_909] You're All Fired! (0) — Remove all friendly minions in play from your Adventure Deck.
            cards.Add("DALA_909", new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    foreach (Minion m in c.BoardZone.Interactable.ToList()) TavernDismiss(c, m);
                })
            }));

            // [DALA_910] The Gang's All Here! (1) — Choose a friendly minion. Add three new copies of it to your Adventure Deck.
            cards.Add("DALA_910", new CardDef(TavernFriendlyMinion, new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (TavernTarget(c, t) is Minion m) TavernNewDeckCards(c, s, m.Card, 3, m);
                })
            }));

            // [DALA_912] Brood (0) — Fill the tavern with new minions. Both sides refill to the tavern's current capacity.
            cards.Add("DALA_912", new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    foreach (Minion m in c.BoardZone.Interactable.Concat(c.Opponent.BoardZone.Interactable))
                        ReturnTavernMinion(s, m);
                    RefreshTavern(g, c, s);
                })
            }));

            // [DALA_913] Tall Tales (1) — Choose a friendly minion. It gains +4/+4 but costs (2) more for this run.
            cards.Add("DALA_913", new CardDef(TavernFriendlyMinion, new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) => TavernRunBuff(c, s, TavernTarget(c, t), "DALA_913e"))
            }));
            cards.Add("DALA_913e", new CardDef(new Power
            {
                Enchant = new Enchant(Effects.AttackHealth_N(4).Append(Effects.AddCost(2)).ToArray())
            }));

            // [DALA_914] The Upper Hand (1) — Look at four spells from your deck. Reduce the cost of one by (3) for this run.
            cards.Add("DALA_914", new CardDef(new Power
            {
                PowerTask = TavernDeckSpellChoice("adventure/DALA_914/v1",
                    (g, c, s, card) => TavernRunBuff(c, s, card, "DALA_914e", revealTarget: true))
            }));
            cards.Add("DALA_914e", new CardDef(new Power { Enchant = new Enchant(Effects.ReduceCost(3)) }));
        }
    }
}
