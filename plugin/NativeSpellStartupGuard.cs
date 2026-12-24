using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;

internal static class NativeSpellStartupGuard
{
    private static readonly HashSet<PowerTaskList> recovering = new HashSet<PowerTaskList>();
    private static MethodInfo finishController, isCardBusy, moveNext;
    private static ManualLogSource log;

    internal static void Initialize(Harmony harmony, ManualLogSource logger)
    {
        log = logger;
        try
        {
            var deathVisual = AccessTools.DeclaredMethod(typeof(AttackSpellController), "ActivateSpellDeathState", new[] { typeof(Card) });
            harmony.Patch(deathVisual, prefix: new HarmonyMethod(typeof(NativeSpellStartupGuard), nameof(BeforeAttackDeathVisual)));
        }
        catch (Exception error) { log?.LogWarning("ATTACK_DEATH_VISUAL_GUARD_INSTALL_FAILED " + error); }

        try
        {
            var wait = AccessTools.DeclaredMethod(typeof(SpellController), "WaitForCardsThenDoTaskList", Type.EmptyTypes);
            finishController = AccessTools.DeclaredMethod(typeof(SpellController), "OnFinished", Type.EmptyTypes);
            isCardBusy = AccessTools.DeclaredMethod(typeof(SpellController), "IsCardBusy", new[] { typeof(Card) });
            moveNext = AccessTools.EnumeratorMoveNext(wait);
            if (isCardBusy?.ReturnType != typeof(bool) || moveNext == null)
                throw new MissingMethodException("Spell startup readiness check");
            if (finishController == null) throw new MissingMethodException(typeof(SpellController).Name, "OnFinished");
            harmony.Patch(wait, postfix: new HarmonyMethod(typeof(NativeSpellStartupGuard), nameof(AfterCreateTaskIterator)));
        }
        catch (Exception error) { log?.LogWarning("SPELL_STARTUP_GUARD_INSTALL_FAILED " + error); }
    }

    private static bool BeforeAttackDeathVisual(AttackSpellController __instance, Card __0)
    {
        if (!ClientBridge.OwnsLiveMatch) return true;
        var source = __0 == null ? __instance.GetSource() : __0;
        // A card can outlive its actor. Leave task-list completion to the controller.
        return source == null || source.GetActor() != null;
    }

    private static void AfterCreateTaskIterator(SpellController __instance, ref IEnumerator __result)
    {
        // Banner controllers already own spells whose destruction callbacks are installed at dispatch.
        if (!ClientBridge.OwnsLiveMatch || __result == null || __instance is SecretSpellController
            || __instance is SigilSpellController || __instance is SideQuestSpellController) return;
        var processor = GameState.Get()?.GetPowerProcessor();
        var task = __instance.GetPowerTaskList();
        if (task != null && ReferenceEquals(processor?.GetCurrentTaskList(), task))
            __result = RunTaskIterator(__result, __instance, processor, task, ClientBridge.DiagnosticMatchId);
    }

    private static IEnumerator RunTaskIterator(IEnumerator native, SpellController controller, PowerProcessor processor,
        PowerTaskList task, string matchId)
    {
        try
        {
            while (true)
            {
                object step;
                try
                {
                    if (!native.MoveNext()) break;
                    step = native.Current;
                }
                catch (Exception error)
                {
                    if (!FaultInReadinessCheck(error) || !TryResume(controller, processor, task, matchId, error)) throw;
                    break;
                }
                yield return step;
            }
        }
        finally { (native as IDisposable)?.Dispose(); }
    }

    // Only the iterator's direct IsCardBusy calls precede dispatch. Dispatch may already own attack flags and listeners.
    private static bool FaultInReadinessCheck(Exception error)
    {
        var frames = new StackTrace(error).GetFrames();
        if (frames == null) return false;
        bool found = false;
        for (int i = 1; i < frames.Length; i++)
        {
            if (!Equals(frames[i].GetMethod(), moveNext)) continue;
            if (found || !Equals(frames[i - 1].GetMethod(), isCardBusy)) return false;
            found = true;
        }
        return found;
    }

    private static bool TryResume(SpellController controller, PowerProcessor processor, PowerTaskList task, string matchId, Exception fault)
    {
        bool claimed = false;
        string context = " match=" + matchId;
        try
        {
            if (!ClientBridge.OwnsLiveMatch || ClientBridge.DiagnosticMatchId != matchId || controller == null
                || !ReferenceEquals(GameState.Get()?.GetPowerProcessor(), processor)
                || !ReferenceEquals(processor.GetCurrentTaskList(), task) || !ReferenceEquals(controller.GetPowerTaskList(), task)
                || !controller.IsProcessingTaskList()) return false;

            // Reset/Rewind may edit history during startup, sub-spells share a controller across blocks,
            // and cutscenes can finish the controller before releasing its task list.
            if (task.GetBlockType() == PegasusGame.HistoryBlock.Type.GAME_RESET || task.IsSubSpellTaskList()
                || controller is CutsceneAttackSpellController || !recovering.Add(task)) return false;
            claimed = true;
            context += " task=" + task.GetId() + " controller=" + controller.GetType().Name;
            // While processing, OnFinished requests cleanup after ForceKill's native task-list callback drains pending history.
            finishController.Invoke(controller, null);
            // The proposal leaves the attacker locked until its regular or canceled attack completes.
            if (controller is AttackSpellController && task.GetAttackType() is AttackType.REGULAR or AttackType.CANCELED)
            {
                var attacker = controller.GetSource();
                if (attacker != null) attacker.EnableAttacking(false);
            }
            controller.ForceKill();
            if (controller.IsProcessingTaskList() || ReferenceEquals(controller.GetPowerTaskList(), task)) return false;
            string status = ReferenceEquals(processor.GetCurrentTaskList(), task)
                ? "SPELL_STARTUP_RELEASED status=released-awaiting-tasks" : "SPELL_STARTUP_RECOVERED";
            log?.LogWarning(status + context + " fault=" + fault);
            return true;
        }
        catch (Exception error)
        {
            log?.LogWarning("SPELL_STARTUP_RECOVERY_FAILED" + context + " error=" + (error.InnerException ?? error));
            return false;
        }
        finally { if (claimed) recovering.Remove(task); }
    }
}
