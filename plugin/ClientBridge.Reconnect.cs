using System;
using HarmonyLib;

internal static partial class ClientBridge
{
    internal static void InstallReconnect(Harmony harmony)
    {
        var reconnectTimer = AccessTools.Field(typeof(GameState), "m_reconnectIfStuckTimer");
        if (reconnectTimer?.FieldType != typeof(float) || reconnectTimer.IsStatic || reconnectTimer.IsInitOnly)
            throw new MissingFieldException(typeof(GameState).FullName, "m_reconnectIfStuckTimer");
        harmony.Patch(AccessTools.DeclaredMethod(typeof(GameState), "ReconnectIfStuck", Type.EmptyTypes),
            prefix: new HarmonyMethod(typeof(ClientBridge), nameof(ReconnectIfStuck)));
    }

    private static bool ReconnectIfStuck(GameState __instance, ref float ___m_reconnectIfStuckTimer, ref bool __result)
    {
        bool ownsMatch = OwnsLiveMatch;
        uint seconds = ownsMatch ? GameMgr.Get()?.GetGameSetup()?.DisconnectWhenStuckSeconds ?? 0 : 0;
        if (NativeLocalReconnect.ShouldRunNativeReconnect(ownsMatch, ref ___m_reconnectIfStuckTimer, out bool reachedTimeout, seconds)) return true;
        // The native caller still runs its ordinary stuck reporting between timeout attempts.
        __result = reachedTimeout;
        if (!__result) return false;

        try
        {
            var detail = BlockingDiagnostics.Read(__instance);
            detail["matchId"] = matchId;
            var processor = __instance.GetPowerProcessor();
            var history = HistoryManager.Get();
            bool historyOnly = processor?.IsHistoryBlocking() == true
                && BlockingDiagnostics.Get(__instance, "m_serverBlockingSpells") is System.Collections.ICollection { Count: 0 }
                && BlockingDiagnostics.Get(__instance, "m_serverBlockingSpellControllers") is System.Collections.ICollection { Count: 0 };
            if (historyOnly && history != null)
            {
                if (history.IsShowingBigCard())
                    NativeBigCardWatchdog.Update(true, match.HumanChoiceId >= 0, matchId, log,
                        nativeTimeout: true, opposingChoicePending: match.OpposingChoiceId >= 0);
                else
                    NativeBigCardLoadRecovery.ReleaseOrphanedHistory(history, processor);
            }
            detail["historyReleased"] = historyOnly && !processor.IsHistoryBlocking();
            log.LogWarning("LOCAL_PRESENTATION_TIMEOUT " + MiniJSON.Json.Serialize(detail));
        }
        catch (Exception error) { log.LogWarning("LOCAL_PRESENTATION_TIMEOUT_FAILED " + error.Message); }
        return false;
    }
}
