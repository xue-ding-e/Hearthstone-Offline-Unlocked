using System;
using System.Collections.Generic;

internal sealed class TyphoonDeathOverride
{
    private readonly object entity;
    internal readonly object Spell;
    internal bool EnteredDeck;
    internal readonly bool PreviousSuppression, InstalledSuppression;
    internal readonly float PreviousDelay, InstalledDelay;

    internal TyphoonDeathOverride(object entity, object spell, bool enteredDeck, bool previousSuppression,
        float previousDelay, bool installedSuppression, float installedDelay)
    {
        this.entity = entity;
        Spell = spell;
        EnteredDeck = enteredDeck;
        PreviousSuppression = previousSuppression;
        PreviousDelay = previousDelay;
        InstalledSuppression = installedSuppression;
        InstalledDelay = installedDelay;
    }

    internal bool ShouldRelease(object currentEntity, object currentSpell) =>
        EnteredDeck && ReferenceEquals(entity, currentEntity) && ReferenceEquals(Spell, currentSpell);
}

internal sealed class GuardSorrySlot<T> where T : class
{
    private readonly List<T> options;
    private readonly int index;
    private readonly T displaced, sorry;
    private readonly bool displacedWasActive, sorryWasActive;

    private GuardSorrySlot(List<T> options, int index, T sorry, Func<T, bool> isActive)
    {
        this.options = options;
        this.index = index;
        this.sorry = sorry;
        displaced = options[index];
        displacedWasActive = isActive(displaced);
        sorryWasActive = isActive(sorry);
    }

    internal static GuardSorrySlot<T> Replace(List<T> options, int index, T sorry, Func<T, bool> isActive, Action<T, bool> setActive)
    {
        if (index < 0 || index >= options.Count || options[index] == null || options.Contains(sorry)) return null;
        var slot = new GuardSorrySlot<T>(options, index, sorry, isActive);
        setActive(slot.displaced, false);
        options[index] = sorry;
        setActive(sorry, true);
        return slot;
    }

    internal void Restore(Action<T, bool> setActive)
    {
        if (index >= options.Count || !ReferenceEquals(options[index], sorry)) return;
        options[index] = displaced;
        setActive(sorry, sorryWasActive);
        setActive(displaced, displacedWasActive);
    }
}
