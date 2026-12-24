using HarmonyLib;

namespace TransportInvariants;

internal static class TransportHooks
{
    internal static void Install()
    {
        var harmony = new Harmony("hs.headless.transport-invariants");
        HistoryShapeHooks.Install(harmony);
        HeadlessHooks.Install(harmony);
    }
}
