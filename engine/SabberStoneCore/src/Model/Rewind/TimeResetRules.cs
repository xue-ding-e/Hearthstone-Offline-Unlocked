using System;
using System.Linq;
using System.Runtime.CompilerServices;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

namespace SabberStoneCore.Model.Rewind
{
    /// <summary>
    /// Turn-start snapshot reset runtime for Monster Hunt's Temporal Loop (<c>GILA_900p</c>),
    /// and match restarts for Rewind (<c>GILA_911</c>) and Alternate Timeline (<c>GILA_BOSS_48t</c>).
    /// </summary>
    internal static class TimeResetRules
    {
        internal const int TemporalLoopDbfId = 48553;
        private const string RestartTreasure = "GILA_911";
        private const string AlternateTimeline = "GILA_BOSS_48t";
        private const string TimelineCounter = "GILA_BOSS_48e2";
        private const string InfiniteToki = "GILA_BOSS_48h";
        private const GameTag TimelinePending = (GameTag)34704;
        private const GameTag TemporalLoopSwapTurn = (GameTag)34705;

        internal static bool IsTemporalLoop(HeroPower power) => power.Card.AssetId == TemporalLoopDbfId;

        internal static bool IsInternalTag(GameTag tag) => tag is TimelinePending or TemporalLoopSwapTurn;
        internal static void RequestAlternateTimeline(Controller caster)
        {
            if (!caster.Game.RewindDisabled) caster[TimelinePending] = 1;
        }

        internal sealed class TurnStartState
        {
            internal int Turn;
            internal int ControllerId;
            internal byte[] Snapshot;
        }

        private static readonly ConditionalWeakTable<Game, TurnStartState> TurnStarts =
            new ConditionalWeakTable<Game, TurnStartState>();

        internal static void CopyState(Game source, Game target)
        {
            if (source == null || target == null || target.RewindDisabled) return;
            RestoreTurnStart(target, SnapshotOf(source));
        }

        internal static TurnStartState SnapshotOf(Game game) =>
            TurnStarts.TryGetValue(game, out var state) && state.Turn == game.Turn &&
            state.ControllerId == game.CurrentPlayer?.Id ? state : null;

        internal static void RestoreTurnStart(Game game, TurnStartState state)
        {
            TurnStarts.Remove(game);
            if (state != null) TurnStarts.Add(game, state);
        }

        internal static bool CanUseTemporalLoop(Game game) =>
            game.CurrentPlayer != null && game.CurrentPlayer[TemporalLoopSwapTurn] != game.Turn &&
            (game.RewindDisabled || (game.Rewind == null && SnapshotOf(game) != null));

        private static bool HasLethalRewind(Controller player) =>
            player.Hero.ToBeDestroyed && (player.AppliedEnchantments?.Any(e => e.Card.Id == "GILA_911e") ?? false);

        internal static bool CanRestartAfterDeath(Game game) =>
            !game.RewindDisabled && game.State == State.RUNNING &&
            (HasLethalRewind(game.Player1) || HasLethalRewind(game.Player2));

        internal static bool TryRestartMatch(Game game, GameConfig original)
        {
            if (game.RewindDisabled || game.State != State.RUNNING || !game.Resolution.IsQuiescent || !game.TaskQueue.IsQuiescent)
                return false;
            var caster = game.Player1[TimelinePending] != 0 ? game.Player1 : game.Player2[TimelinePending] != 0
                ? game.Player2 : null;
            bool firstConsumed = HasLethalRewind(game.Player1), secondConsumed = HasLethalRewind(game.Player2);
            if (caster == null && !firstConsumed && !secondConsumed) return false;
            var survivor = caster?.Opponent;
            int currentHealth = survivor?.Hero.Health ?? 0;
            int baseHealth = survivor?.Hero.BaseHealth ?? 0;
            var toki = game.Player2.Hero.Card.Id == InfiniteToki ? game.Player2
                : game.Player1.Hero.Card.Id == InfiniteToki ? game.Player1 : null;
            var oldCounter = toki?.AppliedEnchantments?.FirstOrDefault(e => e.Card.Id == TimelineCounter);
            int timelines = oldCounter?[GameTag.TAG_SCRIPT_DATA_NUM_1] ?? 0;
            if (caster != null) timelines++;

            var config = original.Clone();
            var removedFirst = RunDeckRules.RemovedPassives(game.Player1);
            var removedSecond = RunDeckRules.RemovedPassives(game.Player2);
            if (config.Player1Loadout != null)
            {
                var kept = Enumerable.Range(0, config.Player1Loadout.Count).Where(index =>
                {
                    string id = config.Player1Loadout[index];
                    return !removedFirst.Contains(id) && (!firstConsumed || id != RestartTreasure);
                }).ToArray();
                config.Player1Loadout = kept.Select(index => config.Player1Loadout[index]).ToArray();
                if (config.Player1RunPassiveSlotIds != null)
                    config.Player1RunPassiveSlotIds = kept.Select(index => config.Player1RunPassiveSlotIds[index]).ToArray();
            }
            config.Player2Loadout = config.Player2Loadout?.Where(id => !removedSecond.Contains(id) &&
                (!secondConsumed || id != RestartTreasure)).ToArray();
            // Infinite Toki brings one Timeline to the encounter. Further casts must come from generated copies.
            if (timelines > 0 && toki == game.Player1 && config.Player1Deck != null)
            {
                var kept = Enumerable.Range(0, config.Player1Deck.Count)
                    .Where(index => config.Player1Deck[index].Id != AlternateTimeline).ToArray();
                config.Player1Deck = kept.Select(index => config.Player1Deck[index]).ToList();
                if (config.Player1RunSlotIds != null)
                    config.Player1RunSlotIds = kept.Select(index => config.Player1RunSlotIds[index]).ToArray();
                if (config.Player1RunEnchantments != null)
                    config.Player1RunEnchantments = kept.Select(index => config.Player1RunEnchantments[index]).ToArray();
            }
            if (timelines > 0 && toki == game.Player2)
                config.Player2Deck = config.Player2Deck?.Where(card => card.Id != AlternateTimeline).ToList();
            config.StartPlayer = game.FirstPlayer.PlayerId;
            config.SkipMulligan = true;
            config.RandomSeed = game.Random.Next();
            config.ReplayPools = game.OfflinePools;

            var fresh = new Game(config);
            if (firstConsumed) RunDeckRules.RemovePassive(fresh.Player1, RestartTreasure);
            if (secondConsumed) RunDeckRules.RemovePassive(fresh.Player2, RestartTreasure);
            // A second restart keeps any passive already consumed in an earlier timeline.
            foreach (var removed in removedFirst) RunDeckRules.RemovePassive(fresh.Player1, removed);
            foreach (var removed in removedSecond) RunDeckRules.RemovePassive(fresh.Player2, removed);
            if (survivor != null && !survivor.Hero.ToBeDestroyed && currentHealth > 0)
            {
                var hero = fresh.ControllerById(survivor.Id).Hero;
                hero.BaseHealth = baseHealth;
                hero.Damage = Math.Max(0, baseHealth - currentHealth);
            }
            if (timelines > 0 && toki != null)
            {
                var boss = fresh.ControllerById(toki.Id);
                var counter = Enchantment.GetInstance(boss, boss.Hero, boss, Cards.FromId(TimelineCounter));
                counter[GameTag.TAG_SCRIPT_DATA_NUM_1] = timelines;
            }
            fresh.StartGame();
            byte[] baseline = fresh.SaveSnapshot();
            game.BeginRewindAnswer();
            game.RestoreRewindBaseline(baseline, fresh);
            EmitReset(game, game.Id);
            game.RefreshHistoryDisplays();
            game.SettleTerminalState();
            return true;
        }

        internal static void MaybeCaptureTurnStart(Game game)
        {
            if (game == null || game.RewindDisabled || game.Rewind != null || game.State != State.RUNNING || game.Step != Step.MAIN_ACTION
                || game.CurrentPlayer == null || game.Player1.Choice != null || game.Player2.Choice != null
                || !game.IsSnapshotBoundary)
                return;

            Controller current = game.CurrentPlayer;
            bool needsSnapshot = current.HeroPowers.Any(IsTemporalLoop)
                || current.HandZone.Any(c => c.Card.Id == "GILA_900h2");
            if (!needsSnapshot) return;

            if (SnapshotOf(game) != null) return;
            RestoreTurnStart(game, new TurnStartState
            {
                Turn = game.Turn,
                ControllerId = current.Id,
                Snapshot = new Snapshots.SnapshotCodec().Save(game, includeTurnStart: false)
            });
        }

        internal static bool TryExecuteTemporalLoop(Game game, PlayerTask task)
        {
            if (game == null || game.RewindDisabled || !CanUseTemporalLoop(game)
                || game.State != State.RUNNING || game.Step != Step.MAIN_ACTION
                || game.Player1.Choice != null || game.Player2.Choice != null
                || game.Resolution.HasSuspendedEffect || game.SpellCompletion != null
                || !(task is HeroPowerTask hpTask) || hpTask.Controller?.Id != game.CurrentPlayer?.Id)
                return false;

            HeroPower power = hpTask.Source as HeroPower ?? game.CurrentPlayer.Hero?.HeroPower;
            if (power == null || !IsTemporalLoop(power)
                || !game.CurrentPlayer.HeroPowers.Contains(power) || !power.IsPlayable)
                return false;

            TurnStartState state = SnapshotOf(game);
            if (state == null) return false;

            Game baseline = Game.LoadRewindBaseline(state.Snapshot, game.OfflinePools, strictEvidence: false);
            int controllerId = game.CurrentPlayer.Id;
            int powerId = power.Id;
            int nextActivations = game.CurrentPlayer.HeroPowerActivationsThisTurn + 1;
            int nextGameUses = game.CurrentPlayer.NumTimesHeroPowerUsedThisGame + 1;

            if (!baseline.HistoryFacts.EvidenceValid)
                game.InvalidateHistoryEvidence(baseline.HistoryFacts.EvidenceFailure);
            game.BeginRewindAnswer();
            game.RestoreRewindBaseline(state.Snapshot, baseline);
            RestoreTurnStart(game, state);
            // Advance RNG so replayed turns re-roll random outcomes even if the rewound turn consumed no RNG.
            _ = game.Random.Next();

            Controller restoredController = game.ControllerById(controllerId);
            HeroPower restoredPower = restoredController.HeroPowers.FirstOrDefault(p => p.Id == powerId && IsTemporalLoop(p));
            // A swap undone by the reset has no power to exhaust. Prevent replaying it for a fresh use this turn.
            if (restoredPower == null) restoredController[TemporalLoopSwapTurn] = game.Turn;
            EmitReset(game, restoredPower?.Id ?? game.Id);
            if (restoredPower != null) restoredPower.IsExhausted = true;
            restoredController.HeroPowerActivationsThisTurn = nextActivations;
            restoredController.NumTimesHeroPowerUsedThisGame = Math.Max(restoredController.NumTimesHeroPowerUsedThisGame + 1, nextGameUses);

            game.AuraUpdate();
            game.RefreshHistoryDisplays();
            game.SettleTerminalState();
            return true;
        }

        private static void EmitReset(Game game, int sourceId)
        {
            if (!game.History) return;
            game.PowerHistory.Add(PowerHistoryBuilder.BlockStart(BlockType.GAME_RESET, sourceId, "", -1, 0));
            game.PowerHistory.Add(PowerHistoryBuilder.ResetGame(game, sourceIsRewind: false));
            foreach (var entity in game.IdEntityDic.Select(p => p.Value).OrderBy(e => e.Id))
                game.PowerHistory.Add(PowerHistoryBuilder.FullEntity(entity, reset: true));
            game.PowerHistory.Add(PowerHistoryBuilder.BlockEnd());
        }
    }
}
