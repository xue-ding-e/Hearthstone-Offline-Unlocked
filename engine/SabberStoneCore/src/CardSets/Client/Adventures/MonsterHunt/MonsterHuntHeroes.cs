using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Model.Rewind;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;

namespace SabberStoneCore.CardSets.Client.Adventures.MonsterHunt
{
    /// <summary>
    /// The 4 playable Monster Hunters (<c>GILA_400h</c>, <c>GILA_500h3</c>, <c>GILA_600h</c>, <c>GILA_900h</c>),
    /// their Hero Powers, and signature tokens/starting cards.
    /// </summary>
    internal static class MonsterHuntHeroes
    {
        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            // Houndmaster Shaw (20 Health). Dog Whistle (2): Summon a 1/1 Bloodhound with Rush.
            register(48420, "GILA_400h", MonsterHuntCards.Plain);
            register(48419, "GILA_400p", card => {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_NUM_MINION_SLOTS, 1 } });
                card.Power = new Power { PowerTask = new SummonTask("GILA_400t", 1) };
                MonsterHuntCards.Plain(card);
            });
            register(48418, "GILA_400t", MonsterHuntCards.Plain);

            // Tess Greymane (20 Health). Scavenge (2): Discover a class spell that has been played this game
            // (by either player; adds A Small Rock if none have been played).
            register(48486, "GILA_500h3", MonsterHuntCards.Plain);
            register(48590, "GILA_500p2", card => {
                card.ConsumesHistory = true;
                card.Power = new Power {
                    PowerTask = new CustomTask((game, controller, source, target, stack) => {
                        var pool = game.HistoryFacts.Query.Plays()
                            .Where(f => f.CardType == CardType.SPELL && f.DefinitionKnown)
                            .Select(f => f.Definition.ReadDefinition())
                            .Where(c => c != null && c.Type == CardType.SPELL
                                && c.Class != CardClass.NEUTRAL && c.Class != CardClass.INVALID && c.Class != CardClass.DREAM)
                            .GroupBy(c => c.Identity)
                            .Select(g => g.OrderBy(c => c.Id, StringComparer.Ordinal).First())
                            .OrderBy(c => c.Id, StringComparer.Ordinal)
                            .ToList();

                        if (pool.Count == 0)
                        {
                            var rock = Entity.FromCard(controller, Cards.FromId("GILA_500p2t"), new EntityData {
                                { GameTag.CREATOR, source.Id }, { GameTag.DISPLAYED_CREATOR, source.Id }
                            });
                            Generic.AddHandPhase(controller, rock);
                            return;
                        }

                        var offer = new List<Card>();
                        while (offer.Count < 3 && pool.Count > 0)
                        {
                            int i = MonsterHuntCards.Pick(game, pool.Count);
                            offer.Add(pool[i]);
                            pool.RemoveAt(i);
                        }

                        Generic.CreateChoiceCards.Invoke(controller, source, null,
                            ChoiceType.GENERAL, ChoiceAction.HAND, offer.ToArray(), null);
                        Choice choice = controller.Choice;
                        while (choice?.NextChoice != null) choice = choice.NextChoice;
                        if (choice != null)
                        {
                            foreach (int id in choice.Choices)
                                DiscoverRealRules.PrepareDiscover(source, game.IdEntityDic[id]);
                        }
                    })
                };
                MonsterHuntCards.Plain(card);
            });
            register(49268, "GILA_500p2t", card => {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 } });
                card.Power = new Power { PowerTask = new DamageTask(1, EntityType.TARGET, true) };
                MonsterHuntCards.Plain(card);
            });

            // Darius Crowley (20 Health). Fire! (2): Fire your Cannons! If they kill any minions, refresh this.
            register(47787, "GILA_600h", MonsterHuntCards.Plain);
            register(47847, "GILA_600p", card => {
                card.Power = new Power {
                    PowerTask = new CustomTask((game, controller, source, target, stack) => {
                        if (CannonRules.FireCannons(controller) && source is HeroPower power)
                            BasicHeroPowerRules.RequestRefresh(power);
                    })
                };
                MonsterHuntCards.Plain(card);
            });
            register(47639, "GILA_601", MonsterHuntCards.Plain);
            register(47966, "GILA_604", card => {
                card.Power = new Power {
                    PowerTask = new CustomTask((game, controller, source, target, stack) => {
                        var enchantment = Enchantment.GetInstance(controller, (IPlayable)source, controller, Cards.FromId("GILA_604e2"));
                        enchantment.ExpireAtEndOfTurn();
                        CannonRules.RefreshCannons(controller);
                    })
                };
                MonsterHuntCards.Plain(card);
            });
            register(47965, "GILA_604e2", card => {
                card.Power = new Power();
                MonsterHuntCards.Plain(card);
            });

            // Toki, Time-Tinker (20 Health). Temporal Loop (0): Start your turn over.
            // Live resets run through TimeResetRules; the empty PowerTask lets RewindDisabled AI search clones
            // treat the Hero Power cleanly without recursive snapshot restoration.
            register(48554, "GILA_900h", MonsterHuntCards.Plain);
            register(Model.Rewind.TimeResetRules.TemporalLoopDbfId, "GILA_900p", card => {
                card.Power = new Power { PowerTask = new CustomTask((game, controller, source, target, stack) => { }) };
                MonsterHuntCards.Plain(card);
            });
        }
    }
}
