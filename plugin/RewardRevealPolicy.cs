using System.Collections.Generic;

// Reveal All on the post-match reward boxes: while two or more boxes wait, one button opens the rest through each
// box's own native click path (PegUIElement.TriggerOver/TriggerPress -> RewardPackage.OnPress: the box FSM's "Death"
// event, RewardBoxesDisplay.OpenReward, then the box disables itself), staggered so each opening's sound and FX read
// on their own. Retail has no such button on quest/arena reward boxes; mass pack opening keeps its native Reveal All.
// The presentation's safety nets are untouched: the watchdog still proves boxes and Done on screen, Done-ready still
// drives the acknowledgement, and a stalled run only ever leaves the remaining boxes for a manual click. Pure
// sequencing and text: no Unity or client types, so the ladder suite runs it directly.
internal static class RewardRevealText
{
    internal const string ButtonLabel = "Reveal All", ButtonObject = "LocalRevealAllButton", ButtonId = "rewards.reveal-all";
}

// One reward box as the presentation has it this frame.
internal struct RewardRevealBox
{
    // Created, unopened and openable now: live in the hierarchy with its hit plate enabled, so a click would open it.
    internal bool Live;
    internal bool Opened;
    internal RewardRevealBox(bool live, bool opened) { Live = live; Opened = opened; }
}

internal enum RewardRevealStep { Idle, Wait, Reveal }

// Per presentation (owner = the live RewardBoxesDisplay instance; a retry or fallback makes a new one). Interrupting
// is free: a new owner, no owner (fallback, destroy, quit) or no waiting box ends the run; the acknowledgement never
// depends on it. A box that is still unopened after its press stalls the run for this presentation: the player clicks it.
internal sealed class RewardRevealSequence
{
    internal const float StaggerSeconds = 0.45f;     // between openings: each box's own sound and FX still read
    private object owner;
    private bool running, stalled;
    private float next;
    private readonly HashSet<int> attempted = new HashSet<int>();

    internal bool Running => running;
    internal bool Stalled => stalled;

    // Every requested box either opened or openable now, and at least one still waits.
    internal static bool Landed(IReadOnlyList<RewardRevealBox> boxes)
    {
        if (boxes == null || boxes.Count == 0) return false;
        bool waiting = false;
        foreach (RewardRevealBox box in boxes) { if (!box.Opened && !box.Live) return false; waiting |= !box.Opened; }
        return waiting;
    }

    // The leftmost waiting box (the native layout lays them out in index order), or -1.
    internal static int NextBox(IReadOnlyList<RewardRevealBox> boxes)
    {
        int best = -1;
        for (int i = 0; i < (boxes?.Count ?? 0); i++)
            if (boxes[i].Live && !boxes[i].Opened) { best = i; break; }
        return best;
    }

    // The button shows while this presentation waits on two or more boxes, no run is going, and nothing covers the screen.
    internal bool ButtonVisible(object display, IReadOnlyList<RewardRevealBox> boxes, bool paused) =>
        display != null && ReferenceEquals(display, owner) && !running && !stalled && !paused
        && boxes != null && boxes.Count >= 2 && Landed(boxes);

    // The button's press: starts at once. False when there is nothing to reveal.
    internal bool Start(object display, IReadOnlyList<RewardRevealBox> boxes, float now)
    {
        Own(display);
        if (display == null || running || stalled || boxes == null || boxes.Count < 2 || !Landed(boxes)) return false;
        running = true; next = now;
        return true;
    }

    // Once per frame. paused: a dialog or menu covers the screen (the run waits, then resumes).
    internal RewardRevealStep Step(object display, IReadOnlyList<RewardRevealBox> boxes, float now, bool paused, out int index)
    {
        index = -1;
        Own(display);
        if (display == null || !Landed(boxes)) { running = false; return RewardRevealStep.Idle; }
        if (!running) return RewardRevealStep.Idle;
        if (paused) { if (next < now + StaggerSeconds) next = now + StaggerSeconds; return RewardRevealStep.Wait; }
        if (now < next) return RewardRevealStep.Wait;
        index = NextBox(boxes);
        if (index < 0) { running = false; return RewardRevealStep.Idle; }
        if (!attempted.Add(index)) { running = false; stalled = true; index = -1; return RewardRevealStep.Idle; }
        next = now + StaggerSeconds;
        return RewardRevealStep.Reveal;
    }

    internal void Reset()
    {
        owner = null; running = false; stalled = false; attempted.Clear();
    }

    private void Own(object display)
    {
        if (ReferenceEquals(display, owner)) return;
        owner = display; running = false; stalled = false; attempted.Clear();
    }
}
