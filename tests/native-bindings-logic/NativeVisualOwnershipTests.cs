internal static class NativeVisualOwnershipTests
{
    internal static void Run()
    {
        var entity = new object();
        var typhoonSpell = new object();
        var unrelated = new object();
        var tracked = new TyphoonDeathOverride(entity, typhoonSpell, false, true, 0.8f, false, 0.1f);
        Check(!tracked.ShouldRelease(entity, typhoonSpell), "original flight keeps its spell until a deck re-entry");
        tracked.EnteredDeck = true;
        Check(tracked.ShouldRelease(entity, typhoonSpell), "replayed body releases the exact Typhoon spell");
        Check(!tracked.ShouldRelease(entity, unrelated) && !tracked.ShouldRelease(new object(), typhoonSpell),
            "replacement death override and recycled card entity retain their spells");
        Check(tracked.PreviousSuppression && tracked.PreviousDelay == 0.8f
            && !tracked.InstalledSuppression && tracked.InstalledDelay == 0.1f, "Typhoon preserves the previous keyword settings");

        var wow = new Option { Active = true };
        var sorry = new Option { Active = true };
        var other = new Option { Active = true };
        var nativeEvent = new List<Option> { other, sorry };
        GuardSorrySlot<Option> Replace(List<Option> options) =>
            GuardSorrySlot<Option>.Replace(options, 1, sorry, option => option.Active, SetActive);
        Check(Replace(nativeEvent) == null && nativeEvent[1] == sorry && sorry.Active, "native event Sorry remains native-owned");

        sorry.Active = false;
        var menu = new List<Option> { other, wow };
        var owned = Replace(menu);
        Check(owned != null && menu[1] == sorry && sorry.Active && !wow.Active, "Guard substitutes its own Sorry slot");
        owned.Restore(SetActive);
        Check(menu[0] == other && menu[1] == wow && wow.Active && !sorry.Active, "completion restores the native menu and active states");

        owned = Replace(menu);
        var replacement = new Option { Active = true };
        menu[1] = replacement;
        owned.Restore(SetActive);
        Check(menu[1] == replacement && replacement.Active, "cleanup leaves a different native option intact");
        Console.WriteLine("PASS Typhoon death override and Guard Sorry slot ownership");
    }

    private sealed class Option { internal bool Active; }
    private static void SetActive(Option option, bool active) => option.Active = active;
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
}
