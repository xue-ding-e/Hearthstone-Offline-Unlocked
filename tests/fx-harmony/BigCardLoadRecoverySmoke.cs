using System;
using System.Collections;
using System.Linq;
using System.Runtime.CompilerServices;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

internal static class BigCardLoadRecoverySmoke
{
    internal static void Run()
    {
        var harmony = new Harmony("test.local-big-card-failed-load");
        var log = new ManualLogSource();
        NativeBigCardLoadRecovery.Initialize(harmony, log);
        ClientBridge.OwnsLiveMatch = true;
        ClientBridge.DiagnosticMatchId = "local";
        try
        {
            var (processor, history) = New();
            var blocking = history.BlockingPreview(processor);
            history.Callback(blocking, null);
            history.Callback(blocking, null);
            Check(!history.IsShowingBigCard() && !processor.HistoryBlocking && processor.HistoryFinishes == 1,
                "failed blocking preview runs its own native finish once");

            (processor, history) = New();
            var queued = new PowerTaskList();
            processor.Queue.Enqueue(queued);
            blocking = history.BlockingPreview(processor);
            var loader = new AssetLoader();
            Tick(processor, history);
            Check(queued.Applications == 0, "queued history waits behind the outstanding request");
            var newerBlocking = history.BlockingPreview(processor);
            history.Request(loader, blocking);
            loader.InstantiatePrefab(null, (asset, prefab, entry) => { }, newerBlocking, default);
            loader.Accept = true;
            history.Request(loader, newerBlocking);
            Tick(processor, history);
            Check(processor.HistoryFinishes == 0 && queued.Applications == 0,
                "stale or unrelated rejection and accepted asynchronous load keep ownership");
            loader.Accept = false;
            history.Request(loader, newerBlocking);
            Tick(processor, history);
            history.Callback(newerBlocking, null);
            Tick(processor, history);
            Check(processor.HistoryFinishes == 1 && queued.Applications == 1 && processor.Queue.Count == 0,
                "rejection without callback lets the next history item run exactly once");

            (processor, history) = New();
            var failedPrefab = new GameObject();
            history.Callback(history.CreateFastBigCardFromMetaData(), failedPrefab);
            Check(!history.IsShowingBigCard() && !processor.HistoryBlocking && processor.HistoryFinishes == 0 && failedPrefab.Destroyed,
                "failed fast preview releases its showing gate without a processor finish");

            (processor, history) = New();
            var installed = new GameObject { InstallsCard = true };
            history.Callback(history.BlockingPreview(processor), installed);
            Check(history.GetCurrentBigCard() != null && history.IsShowingBigCard() && processor.HistoryBlocking && !installed.Destroyed,
                "successful callback keeps presentation ownership");

            (processor, history) = New();
            blocking = history.BlockingPreview(processor);
            history.Callback(blocking, null, stillPending: true);
            Check(history.IsShowingBigCard() && processor.HistoryBlocking && processor.HistoryFinishes == 0,
                "a pending entry keeps presentation ownership");

            (processor, history) = New();
            blocking = history.BlockingPreview(processor);
            var newer = history.CreateFastBigCardFromMetaData();
            history.Callback(blocking, null);
            history.Callback(newer, null);
            Check(!history.IsShowingBigCard() && processor.HistoryBlocking && processor.HistoryFinishes == 0,
                "stale load and fast load cannot release a blocking owner directly, but clear showing once no preview remains");

            (processor, history) = New();
            history.CounterActive = true;
            history.Callback(history.BlockingPreview(processor), null);
            Check(history.IsShowingBigCard() && !processor.HistoryBlocking && processor.HistoryFinishes == 1,
                "failed load completes its processor callback and preserves the overlapping counter preview");

            RejectedDescendant();
            ReconnectDuringLoad();
            OverlappingPrefabRequests();
            CallbackFaults(log);
            SecretPreview();

            ClientBridge.OwnsLiveMatch = false;
            int messages = log.Messages.Count;
            (processor, history) = New();
            history.Callback(history.BlockingPreview(processor), null);
            Check(history.IsShowingBigCard() && processor.HistoryBlocking, "unowned history is untouched");
            Check(log.Messages.Count == messages, "unowned callback reports no recovery");
        }
        finally
        {
            harmony.UnpatchSelf();
            ClientBridge.OwnsLiveMatch = false;
            ClientBridge.DiagnosticMatchId = null;
            GameState.Instance = null;
            HistoryManager.Instance = null;
        }
        Console.WriteLine("PASS production history preview hooks recover blocking and fast callback failures and preserve other owners");
    }

    private static void Check(bool value, string name) { if (!value) throw new Exception(name); }
    private static (PowerProcessor Processor, HistoryManager History) New()
    {
        var processor = new PowerProcessor();
        GameState.Instance = new GameState(processor);
        return (processor, HistoryManager.Instance = new HistoryManager());
    }

    private static void Tick(PowerProcessor processor, HistoryManager history)
    {
        if (!history.IsShowingBigCard() && !processor.IsHistoryBlocking() && processor.Current == null && processor.Queue.Count > 0)
            processor.Queue.Dequeue().Applications++;
    }

    private static void RejectedDescendant()
    {
        var (processor, history) = New();
        var installed = new GameObject { InstallsCard = true };
        var loader = new AssetLoader();
        var older = history.BlockingPreview(processor);
        history.Callback(older, installed);
        older.m_finishedCallback();
        var visible = history.GetCurrentBigCard();
        var blocking = history.BlockingPreview(processor);
        history.Request(loader, blocking);
        history.Request(loader, blocking);
        Check(processor.HistoryFinishes == 2 && !processor.HistoryBlocking && history.IsShowingBigCard()
            && ReferenceEquals(history.GetCurrentBigCard(), visible) && !installed.Destroyed,
            "rejected descendant finishes once while the older card remains visible");
    }

    private static void ReconnectDuringLoad()
    {
        var (processor, history) = New();
        var blocking = history.BlockingPreview(processor);
        var loader = new AssetLoader { Accept = true };
        history.Request(loader, blocking);
        history.OlderDisplayClosed();
        Check(!history.IsShowingBigCard() && history.GetPendingBigCardEntity() == null
            && !NativeBigCardLoadRecovery.ReleaseOrphanedHistory(history, processor) && processor.HistoryBlocking,
            "accepted prefab request still owns history after native drops its pending entry and showing flag");
        history.Callback(blocking, null);
        processor.HistoryBlocking = true;
        Check(NativeBigCardLoadRecovery.ReleaseOrphanedHistory(history, processor) && !processor.HistoryBlocking
            && processor.HistoryFinishes == 1, "completion retires the request and a later orphan can be released");
    }

    private static void CallbackFaults(ManualLogSource log)
    {
        var (processor, history) = New();
        var fault = new Exception("injected LoadBigCard fault");
        var throwingPrefab = new GameObject { LoadFault = fault };
        var blocking = history.BlockingPreview(processor);
        history.Callback(blocking, throwingPrefab);
        Check(throwingPrefab.Destroyed && !history.IsShowingBigCard() && !processor.HistoryBlocking
            && processor.HistoryFinishes == 1 && log.Messages.Last().Contains(fault.Message),
            "failed prefab installation recovers in the finalizer and records the native exception");
        foreach (bool installs in new[] { false, true })
        {
            var prefab = new GameObject { LoadFault = fault, InstallsCard = installs };
            var entry = installs ? history.BlockingPreview(processor) : blocking;
            Exception caught = null;
            try { history.Callback(entry, prefab); } catch (Exception e) { caught = e; }
            Check(ReferenceEquals(caught, fault) && !prefab.Destroyed && processor.HistoryFinishes == 1,
                "stale and post-install exceptions retain native ownership");
        }
    }

    private static void OverlappingPrefabRequests()
    {
        foreach (bool fastFirst in new[] { true, false })
        {
            var (processor, history) = New();
            var loader = new AssetLoader { Accept = true };
            var blocking = history.BlockingPreview(processor);
            history.Request(loader, blocking);
            history.OlderDisplayClosed();
            var fast = history.CreateFastBigCardFromMetaData();
            history.Request(loader, fast);
            history.Callback(fastFirst ? fast : blocking, null);
            Check(history.IsShowingBigCard() && processor.HistoryBlocking == fastFirst,
                "first failed callback preserves the other request's ownership");
            if (fastFirst)
            {
                history.OlderDisplayClosed();
                Check(!NativeBigCardLoadRecovery.ReleaseOrphanedHistory(history, processor) && processor.HistoryBlocking,
                    "retired fast preview cannot orphan an earlier accepted blocking prefab");
            }
            history.Callback(fastFirst ? blocking : fast, null);
            Check(!history.IsShowingBigCard() && !processor.HistoryBlocking && processor.HistoryFinishes == 1,
                "both failures retire their own request in either callback order");
        }

        // Reverse admission order: multiple accepted fast previews stay live across a rejected blocking descendant.
        foreach (bool fastInstalls in new[] { true, false })
        {
            var (processor, history) = New();
            var accepted = new AssetLoader { Accept = true };
            var rejected = new AssetLoader { Accept = false };
            var fast1 = history.CreateFastBigCardFromMetaData();
            history.Request(accepted, fast1);
            var fast2 = history.CreateFastBigCardFromMetaData();
            history.Request(accepted, fast2);
            var blocking = history.BlockingPreview(processor);
            history.Request(rejected, blocking);
            Check(!processor.HistoryBlocking && processor.HistoryFinishes == 1 && history.IsShowingBigCard(),
                "rejected descendant blocking preview releases history while keeping IsShowingBigCard for in-flight fast previews");
            processor.HistoryBlocking = true;
            Check(!NativeBigCardLoadRecovery.ReleaseOrphanedHistory(history, processor) && processor.HistoryBlocking,
                "in-flight fast previews prevent reconnect orphan release while history is blocked");
            history.Callback(fast2, null);
            Check(history.IsShowingBigCard()
                && !NativeBigCardLoadRecovery.ReleaseOrphanedHistory(history, processor) && processor.HistoryBlocking,
                "failed second fast preview preserves IsShowingBigCard and reconnect protection while first fast preview is still loading");
            history.Callback(fast1, fastInstalls ? new GameObject { InstallsCard = true } : null);
            Check(history.IsShowingBigCard() == fastInstalls && (history.GetCurrentBigCard() != null) == fastInstalls
                && processor.HistoryBlocking,
                "late first fast callback preserves showing when installed, clears showing when null, and preserves processor block for reconnect");
            if (!fastInstalls)
                Check(NativeBigCardLoadRecovery.ReleaseOrphanedHistory(history, processor) && !processor.HistoryBlocking,
                    "once all fast previews settle without a card, reconnect releases the orphaned history block");
        }
    }

    private static void SecretPreview()
    {
        foreach (bool rejectBeforeWait in new[] { true, false })
        foreach (var secret in new BannerController[] { new SecretSpellController(), new SigilSpellController(), new SideQuestSpellController() })
        {
            var (processor, history) = New();
            var secretTask = processor.Current = new PowerTaskList();
            var iterator = secret.Begin(processor, secretTask);
            var blocking = history.BlockingPreview(processor, secret: true);
            var next = new PowerTaskList();
            processor.Queue.Enqueue(next);
            if (!rejectBeforeWait)
            {
                secret.StartWaiting(iterator);
                Check(secret.Pending.MoveNext() && secret.Pending.Current == null, "Secret reached the preview wait");
            }
            history.Request(new AssetLoader(), blocking);
            Tick(processor, history);
            Check(next.Applications == 0, "queued item waits for the Secret controller after its preview fails");
            if (rejectBeforeWait) secret.StartWaiting(iterator);
            // A different controller polling the same history must still wait for its own preview.
            var other = new SecretSpellController();
            other.Begin(processor, new PowerTaskList());
            var unrelated = other.Events();
            Check(unrelated.MoveNext() && unrelated.MoveNext() && unrelated.Current == null, "unrelated Secret still waits");
            Check(secret.Pending.MoveNext() && secret.Pending.Current == BannerController.AfterPreview
                && !secret.Pending.MoveNext() && !secret.Pending.MoveNext() && secret.Cleanups == 1
                && history.SecretNotifications == 0 && secretTask.Applications == 1 && processor.HistoryFinishes == 1,
                "failed Secret skips only its missing preview and finishes natively once");
            Tick(processor, history);
            Tick(processor, history);
            Check(next.Applications == 1 && processor.Queue.Count == 0, "next queued item runs once after Secret finishes");
        }

        var (owner, manager) = New();
        var task = owner.Current = new PowerTaskList();
        var controller = new SecretSpellController();
        controller.StartWaiting(controller.Begin(owner, task));
        manager.Callback(manager.BlockingPreview(owner, secret: true), new GameObject { InstallsCard = true });
        Check(controller.Pending.MoveNext() && controller.Pending.Current == BannerController.AfterPreview
            && manager.SecretNotifications == 1 && !controller.Pending.MoveNext(), "loaded Secret notifies the visible card normally");
    }
}

// Models asset completion separately from admission so Harmony runs the production hooks across both boundaries.
internal sealed class HistoryManager
{
    internal delegate void BigCardFinishedCallback();
    internal sealed class Entry { internal BigCardFinishedCallback m_finishedCallback; internal bool m_waitForSecretSpell; }
    internal static HistoryManager Instance;
    private Entry m_pendingBigCardEntry;
    private bool m_showingBigCard;
    private HistoryCard current;
    internal bool CounterActive;
    internal int SecretNotifications;

    public static HistoryManager Get() => Instance;
    public bool IsShowingBigCard() => m_showingBigCard;
    public HistoryCard GetCurrentBigCard() => current;
    public object GetPendingBigCardEntity() => m_pendingBigCardEntry;
    public bool HasBigCard() => current != null;
    public void NotifyOfSecretSpellFinished() => SecretNotifications++;
    internal void OlderDisplayClosed() => m_showingBigCard = false;

    internal Entry BlockingPreview(PowerProcessor processor, bool secret = false)
    {
        processor.HistoryBlocking = true;
        return Admit(processor.OnBigCardFinished, secret);
    }

    internal Entry CreateFastBigCardFromMetaData() => Admit(() => { });

    private Entry Admit(BigCardFinishedCallback finished, bool secret = false)
    {
        m_showingBigCard = true;
        var entry = new Entry { m_finishedCallback = finished, m_waitForSecretSpell = secret };
        WaitForCardLoadedAndCreateBigCard(entry);
        return entry;
    }

    internal void Request(AssetLoader loader, Entry entry)
    {
        m_pendingBigCardEntry = null;
        loader.InstantiatePrefab(null, BigCardLoadedCallback, entry, default);
    }

    internal void Callback(Entry entry, GameObject prefab, bool stillPending = false)
    {
        if (!stillPending) m_pendingBigCardEntry = null;
        BigCardLoadedCallback(null, prefab, entry);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private IEnumerator WaitForCardLoadedAndCreateBigCard(Entry entry)
    {
        m_pendingBigCardEntry = entry;
        return null;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void BigCardLoadedCallback(object asset, GameObject prefab, object entry)
    {
        if (prefab?.InstallsCard == true) current = new HistoryCard { gameObject = prefab };
        if (prefab?.LoadFault != null) throw prefab.LoadFault;
    }
}

internal sealed class HistoryCard { internal GameObject gameObject; }

internal abstract class BannerController : SpellController
{
    internal static readonly object AfterPreview = new object();
    internal IEnumerator Pending;
    internal IEnumerator Events() => ContinueWithSecretEvents();
    protected abstract IEnumerator ContinueWithSecretEvents();
    internal void StartWaiting(IEnumerator startup)
    {
        Dispatch = () => Pending = Events();
        if (!startup.MoveNext() || startup.MoveNext() || !Pending.MoveNext())
            throw new Exception("Secret banner failed to start");
    }
}

internal sealed class SecretSpellController : BannerController
{
    protected override IEnumerator ContinueWithSecretEvents()
    {
        yield return Pause;
        while (!HistoryManager.Get().HasBigCard()) yield return null;
        HistoryManager.Get().NotifyOfSecretSpellFinished();
        yield return AfterPreview;
        Complete();
    }
}

internal sealed class SigilSpellController : BannerController
{
    protected override IEnumerator ContinueWithSecretEvents()
    {
        yield return Pause;
        while (!HistoryManager.Get().HasBigCard()) yield return null;
        HistoryManager.Get().NotifyOfSecretSpellFinished();
        yield return AfterPreview;
        Complete();
    }
}

internal sealed class SideQuestSpellController : BannerController
{
    protected override IEnumerator ContinueWithSecretEvents()
    {
        yield return Pause;
        while (!HistoryManager.Get().HasBigCard()) yield return null;
        HistoryManager.Get().NotifyOfSecretSpellFinished();
        yield return AfterPreview;
        Complete();
    }
}

internal static class NativeBigCardWatchdog
{
    internal static bool HasCounterDisplay(object history) => ((HistoryManager)history).CounterActive;
}

namespace UnityEngine
{
    internal class Object
    {
        internal bool Destroyed;
        public static void Destroy(Object value) => value.Destroyed = true;
    }

    internal sealed class GameObject : Object { internal bool InstallsCard; internal Exception LoadFault; }
}

internal enum AssetLoadingOptions { Default }
internal sealed class AssetLoader
{
    internal delegate void PrefabCallback(object asset, GameObject prefab, object entry);
    internal bool Accept;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public bool InstantiatePrefab(object asset, PrefabCallback callback, object entry, AssetLoadingOptions options) => Accept;
}
