using System;

internal static class NativeLocalReconnect
{
    internal const uint TimeoutSeconds = 120;

    internal static bool ShouldRunNativeReconnect(bool ownsMatch, ref float elapsed, out bool reachedTimeout, uint seconds = TimeoutSeconds)
    {
        reachedTimeout = ownsMatch && elapsed >= (seconds == 0 ? TimeoutSeconds : seconds);
        if (reachedTimeout) elapsed = 0;
        return !ownsMatch;
    }

    internal static bool ReleaseOrphanedHistory(PowerProcessor processor, bool hasHistoryOwner)
    {
        if (hasHistoryOwner || !processor.IsHistoryBlocking()) return false;
        processor.ForceStopHistoryBlocking();
        return true;
    }
}

internal sealed class NativeBigCardLoad
{
    private readonly WeakReference<object> history = new WeakReference<object>(null);
    private readonly WeakReference<object> entry = new WeakReference<object>(null);
    private string match;

    internal void Start(object owner, object pendingEntry, string matchId)
    {
        history.SetTarget(owner);
        entry.SetTarget(pendingEntry);
        match = matchId;
    }

    private bool OwnsHistory(object owner, string matchId) =>
        match == matchId && history.TryGetTarget(out var startedOwner) && ReferenceEquals(startedOwner, owner);

    internal bool HasOutstanding(object owner, string matchId) => OwnsHistory(owner, matchId) && entry.TryGetTarget(out _);

    internal bool Matches(object owner, object callbackEntry, string matchId) =>
        callbackEntry != null && OwnsHistory(owner, matchId)
        && entry.TryGetTarget(out var startedEntry) && ReferenceEquals(startedEntry, callbackEntry);

    internal bool TryClaim(object owner, object callbackEntry, string matchId)
    {
        if (!Matches(owner, callbackEntry, matchId)) return false;
        Start(null, null, null);
        return true;
    }
}
