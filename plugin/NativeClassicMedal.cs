using HarmonyLib;
using PegasusShared;
using UnityEngine;

// The native widget can rebind the same model in place, including after a format switch.
internal sealed class NativeClassicMedal : MonoBehaviour
{
    private static readonly System.Reflection.FieldInfo widgetField = AccessTools.Field(typeof(RankedMedal), "m_widget");
    private Hearthstone.UI.Widget widget;
    private Transform rose, twist, vines;

    internal static void Initialize(Harmony harmony)
    {
        harmony.Patch(AccessTools.Method(typeof(RankedMedal), "Awake"),
            postfix: new HarmonyMethod(typeof(NativeClassicMedal), nameof(Attach)));
    }

    private static void Attach(RankedMedal __instance)
    {
        if (!NativeUIProbe.IsolatedLaunch) return;
        var rose = __instance.transform.Find("root/ClassicRose");
        var widget = widgetField.GetValue(__instance) as Hearthstone.UI.Widget;
        if (rose == null || widget == null) return;
        var overlay = __instance.gameObject.AddComponent<NativeClassicMedal>();
        overlay.widget = widget;
        overlay.rose = rose;
        overlay.twist = rose.parent.Find("TwistBranch");
        overlay.vines = rose.parent.Find("WildVines");
    }

    private void LateUpdate()
    {
        widget.GetDataModel(Hearthstone.DataModels.RankedPlayDataModel.ModelId, out var bound);
        bool classic = bound is Hearthstone.DataModels.RankedPlayDataModel model && model.FormatType == FormatType.FT_CLASSIC;
        if (rose.gameObject.activeSelf != classic) rose.gameObject.SetActive(classic);
        if (!classic) return;
        if (twist != null && twist.gameObject.activeSelf) twist.gameObject.SetActive(false);
        if (vines != null && vines.gameObject.activeSelf) vines.gameObject.SetActive(false);
    }
}
