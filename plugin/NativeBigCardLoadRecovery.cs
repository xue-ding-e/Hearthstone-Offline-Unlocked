using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

internal static class NativeBigCardLoadRecovery
{
    private static readonly NativeBigCardLoad load = new NativeBigCardLoad();
    // Overlapping fast and blocking previews can keep accepted prefabs in flight across newer admissions.
    private static readonly NativeBigCardLoad acceptedBlocking = new NativeBigCardLoad();
    private static readonly List<NativeBigCardLoad> acceptedFast = new List<NativeBigCardLoad>();
    private static readonly NativeBigCardLoad failedSecret = new NativeBigCardLoad();
    private static readonly WeakReference<PowerTaskList> secretTask = new WeakReference<PowerTaskList>(null);
    private static FieldInfo pendingEntry, finishedCallback, waitForSecret, showing;
    private static ManualLogSource log;
    private static MethodInfo loaded;

    internal static void Initialize(Harmony harmony, ManualLogSource logger)
    {
        log = logger;
        try
        {
            var waiting = AccessTools.Method(typeof(HistoryManager), "WaitForCardLoadedAndCreateBigCard");
            loaded = AccessTools.Method(typeof(HistoryManager), "BigCardLoadedCallback");
            if (waiting?.ReturnType != typeof(IEnumerator) || waiting.GetParameters().Length != 1
                || loaded == null || loaded.ReturnType != typeof(void)) return;
            var parameters = loaded.GetParameters();
            if (parameters.Length != 3 || parameters[1].ParameterType != typeof(GameObject) || parameters[2].ParameterType != typeof(object)) return;
            var entry = waiting.GetParameters()[0].ParameterType;
            pendingEntry = AccessTools.Field(typeof(HistoryManager), "m_pendingBigCardEntry");
            finishedCallback = AccessTools.Field(entry, "m_finishedCallback");
            waitForSecret = AccessTools.Field(entry, "m_waitForSecretSpell");
            showing = AccessTools.Field(typeof(HistoryManager), "m_showingBigCard");
            if (pendingEntry?.FieldType != entry || finishedCallback?.FieldType != typeof(HistoryManager.BigCardFinishedCallback)
                || waitForSecret?.FieldType != typeof(bool) || showing?.FieldType != typeof(bool) || showing.IsInitOnly) return;
            var request = typeof(AssetLoader).GetMethods().Single(method =>
            {
                var args = method.GetParameters();
                return method.Name == "InstantiatePrefab" && !method.IsStatic && method.ReturnType == typeof(bool)
                    && args.Length == 4 && args[0].ParameterType == parameters[0].ParameterType
                    && typeof(Delegate).IsAssignableFrom(args[1].ParameterType) && args[2].ParameterType == typeof(object)
                    && args[3].ParameterType.Name == "AssetLoadingOptions";
            });
            harmony.Patch(request, postfix: new HarmonyMethod(typeof(NativeBigCardLoadRecovery), nameof(OnRequested)));
            harmony.Patch(loaded, finalizer: new HarmonyMethod(typeof(NativeBigCardLoadRecovery), nameof(OnLoaded)));
            harmony.Patch(waiting, prefix: new HarmonyMethod(typeof(NativeBigCardLoadRecovery), nameof(OnWaiting)));
            foreach (var controller in new[] { typeof(SecretSpellController), typeof(SigilSpellController), typeof(SideQuestSpellController) })
            {
                var events = AccessTools.DeclaredMethod(controller, "ContinueWithSecretEvents", Type.EmptyTypes);
                harmony.Patch(AccessTools.EnumeratorMoveNext(events),
                    transpiler: new HarmonyMethod(typeof(NativeBigCardLoadRecovery), nameof(SkipFailedSecretPreview)));
            }
        }
        catch (Exception error) { log?.LogWarning("LOCAL_BIG_CARD_LOAD_HOOK_FAILED " + error.Message); }
    }

    private static void OnWaiting(HistoryManager __instance, object __0)
    {
        if (!ClientBridge.OwnsLiveMatch) return;
        try
        {
            // Every prefab request goes through this coroutine, including nonblocking fast previews.
            if (!ReferenceEquals(HistoryManager.Get(), __instance)) return;
            if (BlockingOwner(FinishCallback(__0)) is PowerProcessor processor)
            {
                acceptedBlocking.Start(null, null, null);
                secretTask.SetTarget((bool)waitForSecret.GetValue(__0) ? processor.GetCurrentTaskList() : null);
            }
            load.Start(__instance, __0, ClientBridge.DiagnosticMatchId);
        }
        catch (Exception error) { log?.LogWarning("LOCAL_BIG_CARD_LOAD_TRACK_FAILED " + error.Message); }
    }

    // A rejected request never invokes its callback. Its delegate and user data identify the exact load.
    private static void OnRequested(bool __result, Delegate __1, object __2)
    {
        if (!ClientBridge.OwnsLiveMatch || __1?.Method != loaded || !(__1.Target is HistoryManager history)) return;
        if (!__result) OnLoaded(history, null, __2, null);
        else if (load.Matches(history, __2, ClientBridge.DiagnosticMatchId))
        {
            var finished = FinishCallback(__2);
            if (BlockingOwner(finished) != null) acceptedBlocking.Start(history, __2, ClientBridge.DiagnosticMatchId);
            else if (IsFastPreview(finished)) TrackAcceptedFast(history, __2);
        }
    }

    private static HistoryManager.BigCardFinishedCallback FinishCallback(object entry) =>
        finishedCallback.GetValue(entry) as HistoryManager.BigCardFinishedCallback;

    private static PowerProcessor BlockingOwner(HistoryManager.BigCardFinishedCallback finished) =>
        finished?.Method.Name == "OnBigCardFinished" ? finished.Target as PowerProcessor : null;

    private static bool IsFastPreview(HistoryManager.BigCardFinishedCallback finished) =>
        finished?.Method.DeclaringType?.DeclaringType == typeof(HistoryManager)
        && finished.Method.Name.StartsWith("<CreateFastBigCardFromMetaData>b__", StringComparison.Ordinal);

    private static Exception OnLoaded(HistoryManager __instance, GameObject __1, object __2, Exception __exception)
    {
        if (!ClientBridge.OwnsLiveMatch) return __exception;
        try
        {
            if (!ReferenceEquals(HistoryManager.Get(), __instance)) return __exception;
            bool latest = load.TryClaim(__instance, __2, ClientBridge.DiagnosticMatchId);
            bool blocking = acceptedBlocking.TryClaim(__instance, __2, ClientBridge.DiagnosticMatchId);
            bool fast = TryClaimAcceptedFast(__instance, __2);
            if (!latest && !blocking && !fast) return __exception;
            var processor = GameState.Get()?.GetPowerProcessor();
            if (processor == null || !CompleteFailedLoad(__instance, __2, __1, processor)) return __exception;
            if (__1 != null) UnityEngine.Object.Destroy(__1);
            log?.LogWarning("LOCAL_BIG_CARD_LOAD_RECOVERED " + ClientBridge.DiagnosticMatchId + (__exception == null ? "" : " fault=" + __exception));
            return null;
        }
        catch (Exception error) { log?.LogWarning("LOCAL_BIG_CARD_LOAD_RECOVERY_FAILED " + error.Message); }
        return __exception;
    }

    private static bool CompleteFailedLoad(HistoryManager history, object entry, GameObject prefab, PowerProcessor processor)
    {
        var current = history.GetCurrentBigCard();
        if (ReferenceEquals(pendingEntry.GetValue(history), entry) || (prefab != null && current != null && current.gameObject == prefab)) return false;
        var finished = FinishCallback(entry);
        if (finished == null) return false;
        if (ReferenceEquals(BlockingOwner(finished), processor))
        {
            if (!processor.IsHistoryBlocking()) return false;
            if (secretTask.TryGetTarget(out var task)) failedSecret.Start(history, task, ClientBridge.DiagnosticMatchId);
            finished();
        }
        else if (!IsFastPreview(finished)) return false;
        // The fast metadata preview uses a no-op finish callback, but its showing flag still owns the queue.
        if (!HasOutstanding(history) && history.GetCurrentBigCard() == null
            && history.GetPendingBigCardEntity() == null && !NativeBigCardWatchdog.HasCounterDisplay(history))
            showing.SetValue(history, false);
        return true;
    }

    private static void TrackAcceptedFast(HistoryManager history, object entry)
    {
        string matchId = ClientBridge.DiagnosticMatchId;
        PruneAcceptedFast(history, matchId);
        if (acceptedFast.Any(tracked => tracked.Matches(history, entry, matchId))) return;
        var trackedLoad = new NativeBigCardLoad();
        trackedLoad.Start(history, entry, matchId);
        acceptedFast.Add(trackedLoad);
    }

    private static bool TryClaimAcceptedFast(HistoryManager history, object entry)
    {
        string matchId = ClientBridge.DiagnosticMatchId;
        bool claimed = false;
        for (int i = acceptedFast.Count - 1; i >= 0; i--)
        {
            if (acceptedFast[i].TryClaim(history, entry, matchId))
            {
                acceptedFast.RemoveAt(i);
                claimed = true;
            }
            else if (!acceptedFast[i].HasOutstanding(history, matchId))
                acceptedFast.RemoveAt(i);
        }
        return claimed;
    }

    private static void PruneAcceptedFast(HistoryManager history, string matchId)
    {
        for (int i = acceptedFast.Count - 1; i >= 0; i--)
            if (!acceptedFast[i].HasOutstanding(history, matchId))
                acceptedFast.RemoveAt(i);
    }

    private static bool HasOutstanding(HistoryManager history)
    {
        string matchId = ClientBridge.DiagnosticMatchId;
        PruneAcceptedFast(history, matchId);
        return load.HasOutstanding(history, matchId)
            || acceptedBlocking.HasOutstanding(history, matchId)
            || acceptedFast.Count > 0;
    }

    internal static bool ReleaseOrphanedHistory(HistoryManager history, PowerProcessor processor) =>
        NativeLocalReconnect.ReleaseOrphanedHistory(processor, HasOutstanding(history)
            || history.GetCurrentBigCard() != null || history.GetPendingBigCardEntity() != null);

    private static bool ConsumeFailedSecret(SpellController controller) => ClientBridge.OwnsLiveMatch
        && failedSecret.TryClaim(HistoryManager.Get(), controller.GetPowerTaskList(), ClientBridge.DiagnosticMatchId);

    // Branch past the preview wait and its notification together. The banner, trigger and task still finish natively.
    private static IEnumerable<CodeInstruction> SkipFailedSecretPreview(IEnumerable<CodeInstruction> instructions, ILGenerator generator, MethodBase __originalMethod)
    {
        var code = instructions.ToList();
        var get = AccessTools.Method(typeof(HistoryManager), nameof(HistoryManager.Get), Type.EmptyTypes);
        var hasCard = AccessTools.Method(typeof(HistoryManager), nameof(HistoryManager.HasBigCard), Type.EmptyTypes);
        var notify = AccessTools.Method(typeof(HistoryManager), nameof(HistoryManager.NotifyOfSecretSpellFinished), Type.EmptyTypes);
        int check = code.FindIndex(i => i.Calls(hasCard)) - 1;
        if (check < 0 || check + 5 >= code.Count || !code[check].Calls(get)
            || code[check + 2].opcode.FlowControl != FlowControl.Cond_Branch || !code[check + 3].Calls(get) || !code[check + 4].Calls(notify))
            throw new InvalidOperationException("Unsupported Secret preview wait");
        var owner = code.Select(i => i.operand).OfType<FieldInfo>().Distinct().Single(f => f.FieldType == __originalMethod.DeclaringType.DeclaringType);
        var resume = generator.DefineLabel();
        code[check + 5].labels.Add(resume);
        var iterator = new CodeInstruction(OpCodes.Ldarg_0);
        iterator.labels.AddRange(code[check].labels);
        code[check].labels.Clear();
        code.InsertRange(check, new[] { iterator, new CodeInstruction(OpCodes.Ldfld, owner),
            new CodeInstruction(OpCodes.Call, ((Func<SpellController, bool>)ConsumeFailedSecret).Method),
            new CodeInstruction(OpCodes.Brtrue, resume) });
        return code;
    }
}
