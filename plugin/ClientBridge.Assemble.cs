using HarmonyLib;

internal static partial class ClientBridge
{
    internal static void InstallAssemblePicker(Harmony harmony)
    {
        harmony.Patch(AccessTools.Method(typeof(AlternateChoiceDisplayController), "ShouldUseAssembleDisplayOption",
                new[] { typeof(ChoiceCardMgr.ChoiceState), typeof(Entity) }),
            prefix: new HarmonyMethod(typeof(ClientBridge), nameof(CheckAssembleDisplay)));
    }

    // The pinned Assemble display cleans up without showing anything unless it has two pairs.
    // Our second prompt offers the finished variants directly. The ordinary picker renders their component text.
    private static bool CheckAssembleDisplay(ChoiceCardMgr.ChoiceState __0, ref bool __result)
    {
        if (!OwnsLiveMatch || __0 == null || __0.m_cards.Count == 4) return true;
        __result = false;
        return false;
    }
}
