using System.Collections.Generic;
using System.Linq;
#if ENGINE_SOURCE
using SabberStoneCore.CardSets.Client;
using SabberStoneCore.CardSets.Client.Adventures.SharedAdventure;
#endif

// A run's next boss fight as the match to build: the player's run deck and hero at the run's Health with its passive
// treasures, the boss with its own hero and deck on the run mode's mission and board, under the mode's fight rules.
public static class RunEncounterSpec
{
    // #564: decklists and buckets name the cards a run stores, but the fight's deck entities play the cards' current
    // printings, so a Core 2026 rebalance (new numbers under a new client id) is the version the match plays.
    public static string CurrentPrinting(string id)
    {
#if ENGINE_SOURCE
        string current;
        return id != null && RebalancedCore2026.ByOriginalId.TryGetValue(id, out current) ? current : id;
#else
        // Historical prebuilt engines have no current-printing registry.
        return id;
#endif
    }

    private static List<string> Printed(IReadOnlyList<string> ids) => ids.Select(CurrentPrinting).ToList();

    public static int PhaseAt(int health, IReadOnlyList<int> thresholds) =>
        health > 0 ? thresholds.Count(threshold => health <= threshold) : 0;

    public static EncounterSpec ToSpec(this RunEncounter encounter, RunDefinition definition)
    {
        RunBoss boss = encounter.Boss;
        int bossHealth = encounter.BossHealth > 0 ? encounter.BossHealth : boss.Health;
        int phase = PhaseAt(bossHealth, boss.PhaseThresholds);
        var deckSlots = encounter.DeckSlots?.Where(slot => !slot.IsPassive).ToArray();
        var spec = new EncounterSpec {
            PlayerHero = encounter.Hero,
            PlayerDeck = Printed(encounter.Deck),
            PlayerHasNoDeck = encounter.Deck.Count == 0,
            PlayerRunLastSlot = encounter.LastDeckSlot,
            PlayerDeckSlotIds = deckSlots?.Select(slot => slot.SlotId).ToArray(),
            PlayerDeckEnchantments = deckSlots?.Select(slot => (IReadOnlyList<string>)Printed(slot.EnchantmentIds)).ToArray(),
            PlayerHeroPower = CurrentPrinting(encounter.PlayerHeroPower),
            PlayerStartingMana = encounter.PlayerStartingMana,
            PlayerExtraDraws = encounter.PlayerExtraDraws,
            PlayerStartingHealth = encounter.PlayerHealth,
            PlayerBossesDefeated = encounter.Round - 1,
            PlayerLoadout = encounter.Passives.Count == 0 ? null : Printed(encounter.Passives),
            PlayerPassiveSlotIds = encounter.Passives.Count == 0 ? null
                : encounter.DeckSlots?.Where(slot => slot.IsPassive).Select(slot => slot.SlotId).ToArray(),
            PlayerBoard = encounter.PlayerBoard.Count == 0 ? null : Printed(encounter.PlayerBoard),
            PlayerHand = encounter.Boss.PlayerHand.Count == 0 ? null : Printed(encounter.Boss.PlayerHand),
            NpcHero = encounter.Boss.Hero,
            NpcHeroPower = definition.UsesClientLoadouts || boss.HeroicHeroPower != null ? boss.PowerFor(encounter.Difficulty) : null,
            NpcHeroSkin = encounter.Boss.HeroSkin,
            NpcDeck = Printed(boss.MirrorsPlayerDeck ? encounter.Deck : boss.Deck),
            NpcHasNoDeck = (boss.MirrorsPlayerDeck ? encounter.Deck : boss.Deck).Count == 0,
            NpcBoard = encounter.Boss.Board.Count == 0 ? null : Printed(encounter.Boss.Board),
            NpcStartingWeapon = CurrentPrinting(encounter.Boss.StartingWeapon),
            NpcStartingHealth = bossHealth,
            BossPhase = phase,
            BossPhaseThresholds = boss.PhaseThresholds,
            PlayerTimer = boss.PlayerTimer,
            SkipMulligan = boss.SkipMulligan,
            PreserveBossVoice = boss.PreserveBossVoice,
#if ENGINE_SOURCE
            PreOpeningSetup = boss.PreOpeningSetup == null && !definition.UsesClientLoadouts ? null
                : new System.Action<SabberStoneCore.Model.Game>(game =>
                {
                    if (definition.UsesClientLoadouts)
                    {
                        game[SabberStoneCore.Enums.GameTag.IS_ADVENTURE_SCENARIO] = 1;
                        if (encounter.Twist != null)
                            SabberStoneCore.Actions.StartOfGameRules.AddLoadout(game.Player1, new[] { encounter.Twist });
                        if (encounter.Kind == RunEncounterKind.Tavern)
                        {
                            game[SabberStoneCore.Enums.GameTag.PUZZLE_MODE] = 1;
                            game.Player1.HeroPowerDisabled = game.Player2.HeroPowerDisabled = true;
                            AdventureHeroPowers.Activate(game.Player2);
                        }
                    }
                    boss.PreOpeningSetup?.Invoke(game, phase);
                }),
            OpeningChoice = boss.OpeningChoice,
#endif
            NpcStartingMana = encounter.BossStartingMana,
            NpcCoin = definition.BossCoin,
            FirstPlayer = boss.FirstPlayer ?? (definition.PlayerFirst ? 1 : (int?)null),
            ForceFirstPlayer = boss.FirstPlayer.HasValue,
            MissionId = encounter.Mission > 0 ? encounter.Mission : definition.ScenarioFor(encounter.ChapterId, encounter.Difficulty),
            BoardId = encounter.Boss.BoardId > 0 ? encounter.Boss.BoardId : definition.Client.Board,
            NpcCardBack = definition.Client.BossCardBackFor(encounter.Difficulty),
            Coop = encounter.Boss.Coop,
        };
#if ENGINE_SOURCE
        encounter.PrepareSpec?.Invoke(spec);
#endif
        return spec;
    }

    public static EncounterSpec ToBonusSpec(this RunBonusChallenge bonus, RunDefinition definition) => new EncounterSpec {
        PlayerHero = bonus.Hero,
        PlayerDeck = Printed(bonus.PlayerDeck),
        PlayerHasNoDeck = bonus.PlayerDeck.Count == 0,
        PlayerStartingHealth = bonus.PlayerStartingHealth,
        PlayerBoard = bonus.PlayerBoard.Count == 0 ? null : Printed(bonus.PlayerBoard),
        PlayerHand = bonus.PlayerHand.Count == 0 ? null : Printed(bonus.PlayerHand),
        NpcHero = bonus.BossHero,
        NpcDeck = Printed(bonus.BossDeck),
        NpcHasNoDeck = bonus.BossDeck.Count == 0,
        NpcStartingHealth = bonus.BossHealth,
        NpcStartingMana = bonus.BossStartingMana,
        NpcBoard = bonus.BossBoard.Count == 0 ? null : Printed(bonus.BossBoard),
        NpcStartingWeapon = CurrentPrinting(bonus.BossWeapon),
        NpcCoin = bonus.BossCoin,
        FirstPlayer = bonus.PlayerFirst ? 1 : (int?)null,
        MissionId = bonus.Scenario,
        BoardId = bonus.Board > 0 ? bonus.Board : definition.Client.Board,
        NpcCardBack = bonus.BossCardBack > 0 ? bonus.BossCardBack : definition.Client.BossCardBack,
    };
}
