using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

// Set the layout before the client selects its assets. Input can change while the game is running.
internal static class NativeTouchUiOption
{
    private const int CardRaycastLayerMask = 1 << 8;
    private delegate bool HitInfoMask(UniversalInputManager input, Camera camera, LayerMask mask, out RaycastHit hit, bool ignorePriority, bool filteredOnly);
    private static readonly FieldInfo ResolvedField = AccessTools.Field(typeof(PlatformDependentValue<bool>), "resolved");
    private static readonly FieldInfo DamageIndicator = AccessTools.Field(typeof(TargetReticleManager), "SHOW_DAMAGE_INDICATOR_ON_ENTITY");
    private static readonly MethodInfo UpdateTouchModeMethod = AccessTools.Method(typeof(UniversalInputManager), "UpdateIsTouchMode", Type.EmptyTypes);
    private static TouchUiSettings settings;
    private static ManualLogSource log;
    private static string running = TouchUiMode.Desktop;
    private static UIBButton button;
    private static CheckBox touchCheckbox;
    private static GameObject miniHandPress;
    private static HitInfoMask getInputHitMask;
    private static Action<InputManager> handleMouseOffCard;
    private static Func<int, Camera> findCameraByLayer;
    private static bool rightClickCloseHand;
    private static bool phoneGameplayTooltipCreated;

    internal static UIBButton OptionsButton => NativeOptionsPanels.OnScreen(button) ? button : null;
    internal static CheckBox TouchCheckbox => NativeOptionsPanels.OnScreen(touchCheckbox) ? touchCheckbox : null;
    internal static bool Available => settings != null;
    internal static string Running => running;

    internal static void Initialize(Harmony harmony, ManualLogSource logger, ConfigFile file)
    {
        log = logger;
        ScreenCategory previousScreen = default;
        InputCategory previousInput = default;
        bool applying = false;
        try
        {
            settings = new TouchUiSettings(file);
            running = settings.Mode;
            if (ResolvedField == null) throw new MissingFieldException("PlatformDependentValue<bool>", "resolved");
            if (DamageIndicator?.FieldType != typeof(PlatformDependentValue<bool>))
                throw new MissingFieldException("TargetReticleManager", "SHOW_DAMAGE_INDICATOR_ON_ENTITY");
            if (UpdateTouchModeMethod == null) throw new MissingMethodException("UniversalInputManager", "UpdateIsTouchMode");
            MethodInfo recompute = AccessTools.Method(typeof(PlatformSettings), "RecomputeDeviceSettings", Type.EmptyTypes)
                ?? throw new MissingMethodException("PlatformSettings", "RecomputeDeviceSettings");
            previousScreen = PlatformSettings.s_screen;
            previousInput = PlatformSettings.s_input;
            harmony.Patch(recompute, postfix: new HarmonyMethod(typeof(NativeTouchUiOption), nameof(AfterRecompute)));
            harmony.Patch(UpdateTouchModeMethod, postfix: new HarmonyMethod(typeof(NativeTouchUiOption), nameof(AfterUpdateIsTouchMode)));
            applying = true;
            if (TouchUiMode.IsActive(running)) ApplyScreen(running);
            ApplyTouchControls(settings.TouchControls);
            if (TouchUiMode.IsActive(running))
            {
                try
                {
                    harmony.Patch(AccessTools.Method(typeof(OptionsMenu), "Awake", Type.EmptyTypes),
                        transpiler: new HarmonyMethod(typeof(NativeTouchUiOption), nameof(PatchGraphicsSetup)));
                }
                catch (Exception error) { log?.LogWarning("UI_MODE graphics options unavailable: " + error.Message); }
                try
                {
                    MethodInfo scrollAwake = AccessTools.Method(typeof(UIBScrollable), "Awake", Type.EmptyTypes)
                        ?? throw new MissingMethodException("UIBScrollable", "Awake");
                    harmony.Patch(scrollAwake, postfix: new HarmonyMethod(typeof(NativeTouchUiOption), nameof(EnableDragScroll)));
                }
                catch (Exception error) { log?.LogWarning("UI_MODE drag scroll unavailable: " + error.Message); }
                if (TouchUiMode.UsesPhoneScreen(running))
                {
                    try
                    {
                        harmony.Patch(AccessTools.Method(typeof(InputManager), "HandleLeftMouseUp", Type.EmptyTypes),
                            transpiler: new HarmonyMethod(typeof(NativeTouchUiOption), nameof(PatchMiniHandRelease)));
                        harmony.Patch(AccessTools.Method(typeof(InputManager), "HandleLeftMouseDown", Type.EmptyTypes),
                            postfix: new HarmonyMethod(typeof(NativeTouchUiOption), nameof(AfterMiniHandPress)));
                    }
                    catch (Exception error) { log?.LogWarning("UI_MODE mini-hand unavailable: " + error.Message); }
                    try
                    {
                        MethodInfo hitMethod = AccessTools.Method(typeof(UniversalInputManager), "GetInputHitInfo",
                            new[] { typeof(Camera), typeof(LayerMask), typeof(RaycastHit).MakeByRefType(), typeof(bool), typeof(bool) })
                            ?? throw new MissingMethodException("UniversalInputManager", "GetInputHitInfo");
                        getInputHitMask = (HitInfoMask)Delegate.CreateDelegate(typeof(HitInfoMask), hitMethod);
                        MethodInfo mouseOffMethod = AccessTools.Method(typeof(InputManager), "HandleMouseOffCard", Type.EmptyTypes)
                            ?? throw new MissingMethodException("InputManager", "HandleMouseOffCard");
                        handleMouseOffCard = (Action<InputManager>)Delegate.CreateDelegate(typeof(Action<InputManager>), mouseOffMethod);
                        harmony.Patch(AccessTools.Method(typeof(ZoneHand), "GetMousedOverCard", Type.EmptyTypes),
                            postfix: new HarmonyMethod(typeof(NativeTouchUiOption), nameof(AfterHandMouseOver)));
                        harmony.Patch(AccessTools.Method(typeof(InputManager), "HandleUpdateWhileNotHoldingCard", Type.EmptyTypes),
                            postfix: new HarmonyMethod(typeof(NativeTouchUiOption), nameof(AfterHoverBoardToHand)));
                        harmony.Patch(AccessTools.Method(typeof(InputManager), "HandleUpdateWhileLeftMouseButtonIsDown", Type.EmptyTypes),
                            prefix: new HarmonyMethod(typeof(NativeTouchUiOption), nameof(BeforeExpandedHandHold)));
                        harmony.Patch(AccessTools.Method(typeof(InputManager), "TryHandleClickOnCard", new[] { typeof(GameObject), typeof(CardStandIn) }),
                            prefix: new HarmonyMethod(typeof(NativeTouchUiOption), nameof(BeforeExpandedHandRelease)));
                        harmony.Patch(AccessTools.Method(typeof(InputManager), "HandleRightMouseUp", Type.EmptyTypes),
                            prefix: new HarmonyMethod(typeof(NativeTouchUiOption), nameof(BeforeRightClickClose)),
                            postfix: new HarmonyMethod(typeof(NativeTouchUiOption), nameof(AfterRightClickClose)));
                    }
                    catch (Exception error) { log?.LogWarning("UI_MODE phone hand mouse controls unavailable: " + error.Message); }
                    try
                    {
                        var skipTooltip = new HarmonyMethod(typeof(NativeTouchUiOption), nameof(SkipPhoneHoverTooltip));
                        harmony.Patch(AccessTools.Method(typeof(BnetBarMenuButton), "ShowGameMenuTooltip",
                            new[] { typeof(TooltipZone), typeof(string), typeof(string) }), prefix: skipTooltip);
                        harmony.Patch(AccessTools.Method(typeof(RankedPlayDisplay), "ShowMedalTooltip", Type.EmptyTypes), prefix: skipTooltip);
                        harmony.Patch(AccessTools.Method(typeof(RankedPlayDisplay), "ShowChestTooltip", Type.EmptyTypes), prefix: skipTooltip);
                        var findCameraMethod = AccessTools.Method(typeof(CameraUtils), "FindFirstByLayer", new[] { typeof(int) });
                        if (findCameraMethod != null)
                            findCameraByLayer = (Func<int, Camera>)Delegate.CreateDelegate(typeof(Func<int, Camera>), findCameraMethod);
                        var gameplayTooltipArgs = new[] { typeof(string), typeof(string), typeof(Vector3), typeof(int) };
                        harmony.Patch(AccessTools.Method(typeof(TooltipZone), "ShowGameplayTooltip", gameplayTooltipArgs),
                            prefix: new HarmonyMethod(typeof(NativeTouchUiOption), nameof(BeforePhoneGameplayTooltip)));
                        harmony.Patch(AccessTools.Method(typeof(TooltipZone), "ShowGameplayTooltipLarge", gameplayTooltipArgs),
                            prefix: new HarmonyMethod(typeof(NativeTouchUiOption), nameof(BeforePhoneGameplayTooltipLarge)),
                            postfix: new HarmonyMethod(typeof(NativeTouchUiOption), nameof(AfterPhoneGameplayTooltipLarge)));
                    }
                    catch (Exception error) { log?.LogWarning("UI_MODE phone hover tooltips unavailable: " + error.Message); }
                    try
                    {
                        var noShadows = new HarmonyMethod(typeof(NativeTouchUiOption), nameof(DisablePhoneManaTrayShadows));
                        harmony.Patch(AccessTools.Method(typeof(ManaCrystalMgr), "Start", Type.EmptyTypes), postfix: noShadows);
                        harmony.Patch(AccessTools.Method(typeof(ManaCrystalMgr), "UpdateLayout", Type.EmptyTypes), postfix: noShadows);
                    }
                    catch (Exception error) { log?.LogWarning("UI_MODE phone mana tray shadows unavailable: " + error.Message); }
                }
            }
            log?.LogInfo("UI_MODE mode=" + running + " screen=" + PlatformSettings.s_screen
                + " input=" + PlatformSettings.s_input + " os=" + PlatformSettings.s_os);
        }
        catch (Exception error)
        {
            settings = null; // Let the native touch-mode calculation run during rollback.
            if (applying)
            {
                try
                {
                    PlatformSettings.s_screen = previousScreen;
                    PlatformSettings.s_input = previousInput;
                    ResetCachedValue(UniversalInputManager.UsePhoneUI);
                    RefreshTouchMode();
                }
                catch (Exception) { }
            }
            running = TouchUiMode.Desktop;
            log?.LogWarning("UI_MODE unavailable, keeping default PC UI: " + error.Message);
        }
    }

    private static void AfterRecompute()
    {
        try
        {
            if (settings == null) return;
            if (TouchUiMode.IsActive(running)) ApplyScreen(running);
            ApplyTouchControls(settings.TouchControls);
        }
        catch (Exception error)
        {
            log?.LogWarning("UI_MODE reapply failed: " + error.Message);
        }
    }

    private static void ApplyScreen(string mode)
    {
        if (TouchUiMode.UsesPhoneScreen(mode)) PlatformSettings.s_screen = ScreenCategory.Phone;
        else if (TouchUiMode.UsesTabletScreen(mode)) PlatformSettings.s_screen = ScreenCategory.Tablet;
        else return;

        ResetCachedValue(UniversalInputManager.UsePhoneUI);
    }

    private static void ApplyTouchControls(bool enabled)
    {
        PlatformSettings.s_input = enabled ? InputCategory.Touch : InputCategory.Mouse;
        RefreshTouchMode();
    }

    private static void RefreshTouchMode()
    {
        ResetCachedValue(UniversalInputManager.IsTouchDevice);
        ResetCachedValue((PlatformDependentValue<bool>)DamageIndicator.GetValue(null));
        var input = UniversalInputManager.Get();
        if (input != null) UpdateTouchModeMethod.Invoke(input, null);
    }

    private static void AfterUpdateIsTouchMode(ref bool ___m_isTouchMode)
    {
        if (settings != null) ___m_isTouchMode = settings.TouchControls;
    }

    private static ZoneHand CollapsedHandForClick(InputManager input)
    {
        if (UniversalInputManager.Get()?.IsTouchMode() == true) return null;
        if (!UniversalInputManager.UsePhoneUI || !input.UseHandEnlarge() || input.GetHeldCard() != null
            || input.GetBattlecrySourceCard() != null) return null;
        var hand = input.GetFriendlyHand();
        if (hand == null || hand.HandEnlarged()) return null;
        var game = GameState.Get();
        if (game == null || game.IsMulliganManagerActive() || game.IsMulliganPhaseNowOrPending() || game.IsGameOver()) return null;
        var mode = game.GetResponseMode();
        if (mode != GameState.ResponseMode.OPTION && mode != GameState.ResponseMode.NONE) return null;
        var choices = ChoiceCardMgr.Get();
        return choices != null && !choices.IsFriendlyShown() && choices.GetSubOptionParentCard() == null ? hand : null;
    }

    private static void AfterMiniHandPress(InputManager __instance, bool ___m_dragging, GameObject ___m_lastObjectTwoFingerDown,
        GameObject ___m_lastObjectMousedDown)
    {
        miniHandPress = null;
        if (!__instance.LeftMouseButtonDown || ___m_dragging || ___m_lastObjectTwoFingerDown != null || ___m_lastObjectMousedDown == null) return;
        var hand = CollapsedHandForClick(__instance);
        if (hand == null) return;
        var standIn = ___m_lastObjectMousedDown.GetComponent<CardStandIn>();
        var card = standIn != null ? standIn.linkedCard : ___m_lastObjectMousedDown.GetComponent<Card>();
        if (card != null && card.GetZone() == hand) miniHandPress = ___m_lastObjectMousedDown;
    }

    private static bool IsMiniHandClick(InputManager input, GameObject pressed, ref RaycastHit hit, bool wasDrag)
    {
        bool matchesPress = pressed != null && pressed == miniHandPress;
        miniHandPress = null;
        if (wasDrag || !matchesPress) return false;
        var hand = CollapsedHandForClick(input);
        if (hand == null) return false;
        var upStandIn = hit.transform.GetComponentInParent<CardStandIn>();
        var upCard = upStandIn != null ? upStandIn.linkedCard : hit.transform.GetComponentInParent<Actor>()?.GetCard();
        return upCard != null && upCard.GetZone() == hand;
    }

    // Branch around card dispatch only. The client owns release cleanup, cancellation, other controls and drag/drop.
    private static IEnumerable<CodeInstruction> PatchMiniHandRelease(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
    {
        var code = instructions.ToList();
        var pressed = AccessTools.Field(typeof(InputManager), "m_lastObjectMousedDown");
        var drag = AccessTools.Field(typeof(InputManager), "m_lastInputDrag");
        var touched = AccessTools.Field(typeof(InputManager), "m_touchedDownOnSmallHand");
        var show = AccessTools.Method(typeof(InputManager), "ShowPhoneHand", Type.EmptyTypes);
        var packClick = AccessTools.Method(typeof(GameOpenPack), "HandleClick", Type.EmptyTypes);
        var cancel = AccessTools.Method(typeof(InputManager), "CancelOption", new[] { typeof(bool) });
        int save = code.FindIndex(op => op.LoadsField(pressed));
        int pack = code.FindIndex(op => op.Calls(packClick));
        int hit = pack + 2;
        int cleanup = pack >= 0 && pack + 1 < code.Count && code[pack + 1].operand is Label target
            ? code.FindIndex(op => op.labels.Contains(target)) : -1;
        if (save < 0 || save + 1 >= code.Count || code[save + 1].opcode != OpCodes.Stloc_0
            || pack <= save || pack != code.FindLastIndex(op => op.Calls(packClick)) || hit + 1 >= code.Count
            || (code[pack + 1].opcode != OpCodes.Br && code[pack + 1].opcode != OpCodes.Br_S)
            || cleanup <= pack || cleanup + 4 >= code.Count || cancel == null || !code[cleanup + 4].Calls(cancel)
            || (code[hit].opcode != OpCodes.Ldloca_S && code[hit].opcode != OpCodes.Ldloca)
            || !code[hit + 1].Calls(AccessTools.PropertyGetter(typeof(RaycastHit), nameof(RaycastHit.transform)))
            || drag?.FieldType != typeof(bool) || touched?.FieldType != typeof(bool) || show?.ReturnType != typeof(void))
            throw new InvalidOperationException("Unsupported mini-hand release dispatch");

        var originalHit = code[hit];
        var first = new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(originalHit);
        var nativeDispatch = generator.DefineLabel();
        originalHit.labels.Add(nativeDispatch);
        code.InsertRange(hit, new[] {
            first, new CodeInstruction(OpCodes.Ldloc_0), new CodeInstruction(originalHit.opcode, originalHit.operand),
            new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldfld, drag),
            new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(NativeTouchUiOption), nameof(IsMiniHandClick))),
            new CodeInstruction(OpCodes.Brfalse, nativeDispatch),
            new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldc_I4_0), new CodeInstruction(OpCodes.Stfld, touched),
            new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Call, show),
            new CodeInstruction(OpCodes.Br, code[pack + 1].operand)
        });
        return code;
    }

    private static bool EmotesOpen() =>
        EmoteHandler.Get()?.AreEmotesActive() == true || EnemyEmoteHandler.Get()?.AreEmotesActive() == true;

    private static bool HandTargetingActive(GameState game) =>
        game != null && (game.IsInTargetMode() || game.IsInChoiceMode()) && game.CanTargetCardsInHand();

    private static void AfterHandMouseOver(ZoneHand __instance, ref Card __result)
    {
        if (__instance == null || !UniversalInputManager.UsePhoneUI) return;
        var universal = UniversalInputManager.Get();
        if (universal == null || universal.IsTouchMode()) return;
        var input = InputManager.Get();
        if (input == null || input.GetFriendlyHand() != __instance) return;
        if (input.GetHeldCard() != null) return;
        var game = GameState.Get();
        if (game == null || game.IsMulliganManagerActive() || game.IsGameOver()) return;
        if (input.GetBattlecrySourceCard() != null && !HandTargetingActive(game)) return;
        if (!__instance.HandEnlarged() || !input.LeftMouseButtonDown)
        {
            __result = null;
            return;
        }
        if (__result != null) return;
        var camera = Camera.main;
        if (camera == null || getInputHitMask == null
            || !getInputHitMask(universal, camera, (LayerMask)CardRaycastLayerMask, out RaycastHit hit, false, false)) return;
        var standIn = hit.transform == null ? null : hit.transform.GetComponentInParent<CardStandIn>();
        if (standIn != null && standIn.linkedCard != null && standIn.linkedCard.GetZone() == __instance)
            __result = standIn.linkedCard;
    }

    private static bool IsHoldingExpandedHandCard(InputManager input, bool dragging, GameObject lastDown) =>
        UniversalInputManager.UsePhoneUI && UniversalInputManager.Get()?.IsTouchMode() == false
        && !dragging && input.GetHeldCard() == null && input.GetFriendlyHand() is ZoneHand hand && hand.HandEnlarged()
        && lastDown != null && lastDown.GetComponent<CardStandIn>() is CardStandIn standIn
        && standIn.linkedCard != null && standIn.linkedCard.GetZone() == hand
        && GameState.Get() is GameState game && (input.GetBattlecrySourceCard() == null || HandTargetingActive(game))
        && !game.IsMulliganManagerActive() && !game.IsGameOver() && !game.IsInChoiceMode()
        && ChoiceCardMgr.Get()?.IsFriendlyShown() != true;

    private static bool BeforeExpandedHandHold(InputManager __instance, bool ___m_dragging,
        ref GameObject ___m_lastObjectMousedDown, ref Vector3 ___m_lastMouseDownPosition)
    {
        if (!IsHoldingExpandedHandCard(__instance, ___m_dragging, ___m_lastObjectMousedDown)) return true;
        var hand = __instance.GetFriendlyHand();
        hand.HandleInput();
        var currentStandIn = hand.CurrentStandIn;
        float y = InputCollection.GetMousePosition().y;
        if (currentStandIn != null && currentStandIn.linkedCard?.GetZone() == hand && currentStandIn.gameObject != ___m_lastObjectMousedDown)
        {
            ___m_lastObjectMousedDown = currentStandIn.gameObject;
            ___m_lastMouseDownPosition.y = y;
        }
        return y - ___m_lastMouseDownPosition.y > Mathf.Max(45f, Screen.height * 0.06f);
    }

    private static bool BeforeExpandedHandRelease(InputManager __instance, CardStandIn __1) =>
        !(UniversalInputManager.UsePhoneUI && UniversalInputManager.Get()?.IsTouchMode() == false
        && __instance.GetHeldCard() == null && !HandTargetingActive(GameState.Get())
        && __instance.GetFriendlyHand() is ZoneHand hand && hand.HandEnlarged()
        && __1 != null && __1.linkedCard != null && __1.linkedCard.GetZone() == hand);

    private static void AfterHoverBoardToHand(InputManager __instance)
    {
        if (__instance == null || handleMouseOffCard == null || !UniversalInputManager.UsePhoneUI) return;
        var universal = UniversalInputManager.Get();
        if (universal == null || universal.IsTouchMode()) return;
        var over = __instance.GetMousedOverCard();
        var hand = __instance.GetFriendlyHand();
        if (over == null || hand == null || over.GetZone() == hand) return;
        var game = GameState.Get();
        if (game == null || game.IsMulliganManagerActive() || game.IsGameOver()) return;
        var camera = Camera.main;
        if (camera == null || getInputHitMask == null
            || !getInputHitMask(universal, camera, (LayerMask)CardRaycastLayerMask, out RaycastHit hit, false, false)) return;
        var standIn = hit.transform == null ? null : hit.transform.GetComponentInParent<CardStandIn>();
        if (standIn != null && standIn.linkedCard != null && standIn.linkedCard.GetZone() == hand)
            handleMouseOffCard(__instance);
    }

    private static bool SkipPhoneHoverTooltip() => !UniversalInputManager.UsePhoneUI;

    private static bool BeforePhoneGameplayTooltip(TooltipZone __instance, string headline, string bodytext, Vector3 localOffset, int index)
    {
        if (!UniversalInputManager.UsePhoneUI || __instance == null) return true;
        __instance.ShowGameplayTooltipLarge(headline, bodytext, localOffset, index);
        return false;
    }

    private static void BeforePhoneGameplayTooltipLarge(TooltipZone __instance, int index) =>
        phoneGameplayTooltipCreated = UniversalInputManager.UsePhoneUI && __instance != null && !__instance.IsShowingTooltip(index);

    private static void AfterPhoneGameplayTooltipLarge(TooltipZone __instance, Vector3 localOffset, int index)
    {
        bool created = phoneGameplayTooltipCreated;
        phoneGameplayTooltipCreated = false;
        if (!created || __instance == null) return;
        var tooltipGo = __instance.GetTooltipObject(index);
        if (tooltipGo == null) return;
        var universal = UniversalInputManager.Get();
        if (universal != null && !universal.IsTouchMode() && __instance.touchTooltipLocation != null)
        {
            if (__instance.tooltipDisplayLocation != null)
                tooltipGo.transform.position += __instance.touchTooltipLocation.position - __instance.tooltipDisplayLocation.position;
            else
            {
                tooltipGo.transform.position = __instance.touchTooltipLocation.position;
                tooltipGo.transform.localPosition += localOffset;
            }
            tooltipGo.transform.rotation = __instance.touchTooltipLocation.rotation;
        }
        ClampTooltipToViewport(tooltipGo, __instance.gameObject.layer);
    }

    private static void ClampTooltipToViewport(GameObject tooltipGo, int fallbackLayer)
    {
        var camera = (findCameraByLayer?.Invoke(tooltipGo.layer))
            ?? (findCameraByLayer?.Invoke(fallbackLayer))
            ?? Camera.main;
        if (camera == null) return;
        var bounds = TransformUtil.ComputeSetPointBounds(tooltipGo);
        if (bounds.size == Vector3.zero) return;
        Vector3 min = bounds.min, max = bounds.max;
        float minX = float.PositiveInfinity, maxX = float.NegativeInfinity;
        float minY = float.PositiveInfinity, maxY = float.NegativeInfinity;
        for (int i = 0; i < 8; i++)
        {
            var corner = new Vector3(
                (i & 1) == 0 ? min.x : max.x,
                (i & 2) == 0 ? min.y : max.y,
                (i & 4) == 0 ? min.z : max.z);
            var vp = camera.WorldToViewportPoint(corner);
            if (vp.z <= 0f) return;
            if (vp.x < minX) minX = vp.x;
            if (vp.x > maxX) maxX = vp.x;
            if (vp.y < minY) minY = vp.y;
            if (vp.y > maxY) maxY = vp.y;
        }
        const float margin = 0.02f;
        float dx = TouchUiMode.ViewportClampDelta(minX, maxX, margin);
        float dy = TouchUiMode.ViewportClampDelta(minY, maxY, margin);
        if (dx == 0f && dy == 0f) return;
        var centerVp = camera.WorldToViewportPoint(bounds.center);
        if (centerVp.z <= 0f) return;
        var targetWorld = camera.ViewportToWorldPoint(new Vector3(centerVp.x + dx, centerVp.y + dy, centerVp.z));
        tooltipGo.transform.position += targetWorld - bounds.center;
    }

    private static void DisablePhoneManaTrayShadows(ManaCrystalMgr __instance)
    {
        if (!UniversalInputManager.UsePhoneUI || __instance == null || __instance.manaTrayPhone == null) return;
        foreach (var renderer in __instance.manaTrayPhone.GetComponentsInChildren<Renderer>(true))
            if (renderer.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off)
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    private static void BeforeRightClickClose(InputManager __instance)
    {
        rightClickCloseHand = false;
        if (__instance == null || !UniversalInputManager.UsePhoneUI) return;
        var universal = UniversalInputManager.Get();
        if (universal == null || universal.IsTouchMode()) return;
        var hand = __instance.GetFriendlyHand();
        if (hand == null || !hand.HandEnlarged()) return;
        if (__instance.GetHeldCard() != null || __instance.GetBattlecrySourceCard() != null) return;
        var game = GameState.Get();
        if (game == null || game.IsMulliganManagerActive() || game.IsGameOver()
            || game.IsInTargetMode() || game.IsInReverseTargetMode() || game.IsInSubOptionMode()) return;
        var mode = game.GetResponseMode();
        if (mode != GameState.ResponseMode.OPTION && mode != GameState.ResponseMode.NONE) return;
        if (universal.IsDialogActive() || DialogManager.Get()?.ShowingDialog() == true || RewindUIManager.IsShowingRewindUI) return;
        var choices = ChoiceCardMgr.Get();
        if (choices != null && (choices.IsFriendlyShown() || choices.GetSubOptionParentCard() != null)) return;
        if (EmotesOpen()) return;
        rightClickCloseHand = true;
    }

    private static void AfterRightClickClose(InputManager __instance)
    {
        bool close = rightClickCloseHand;
        rightClickCloseHand = false;
        if (!close || __instance == null || EmotesOpen()) return;
        var hand = __instance.GetFriendlyHand();
        if (hand != null && hand.HandEnlarged()) __instance.HidePhoneHand();
    }

    private static void EnableDragScroll(UIBScrollable __instance)
    {
        try
        {
            if (__instance != null && TouchUiMode.IsActive(running)) __instance.m_ScrollOnMouseDrag = true;
        }
        catch (Exception) { }
    }

    private static bool PcTouchGraphics => PlatformSettings.s_os == OSCategory.PC && TouchUiMode.IsActive(running);

    private static IEnumerable<CodeInstruction> PatchGraphicsSetup(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        var phone = AccessTools.Field(typeof(UniversalInputManager), nameof(UniversalInputManager.UsePhoneUI));
        var resolution = AccessTools.Field(typeof(OptionsMenu), nameof(OptionsMenu.m_graphicsRes));
        var choices = AccessTools.Method(typeof(OptionsMenu), "GetGoodGraphicsResolution", Type.EmptyTypes);
        int i = phone == null ? -1 : code.FindIndex(op => op.LoadsField(phone));
        int list = choices?.ReturnType == typeof(List<GraphicsResolution>) ? code.FindIndex(op => op.Calls(choices)) : -1;
        if (i < 0 || i + 4 >= code.Count || resolution == null || i != code.FindLastIndex(op => op.LoadsField(phone))
            || code[i + 1].opcode != OpCodes.Call || !(code[i + 1].operand is MethodInfo read)
            || read.DeclaringType != typeof(PlatformDependentValue<bool>) || read.Name != "op_Implicit"
            || (code[i + 2].opcode != OpCodes.Brtrue && code[i + 2].opcode != OpCodes.Brtrue_S)
            || code[i + 3].opcode != OpCodes.Ldarg_0 || !code[i + 4].LoadsField(resolution)
            || list <= i + 4 || list != code.FindLastIndex(op => op.Calls(choices)))
        {
            log?.LogWarning("UI_MODE unsupported Options graphics setup");
            return code;
        }

        code[i].opcode = OpCodes.Ldarg_0;
        code[i].operand = null;
        code[i + 1].operand = ((Func<OptionsMenu, bool>)SkipGraphicsSetup).Method;
        code.Insert(list + 1, new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(NativeTouchUiOption), nameof(Include720p))));
        return code;
    }

    private static bool SkipGraphicsSetup(OptionsMenu menu)
    {
        if (!PcTouchGraphics) return UniversalInputManager.UsePhoneUI;
        if (menu.m_graphicsRes == null || menu.m_graphicsQuality == null || menu.m_fullScreenCheckbox == null)
        {
            log?.LogWarning("UI_MODE graphics controls missing from Options");
            return true;
        }
        menu.m_graphicsRes.gameObject.SetActive(true);
        menu.m_graphicsQuality.gameObject.SetActive(true);
        menu.m_fullScreenCheckbox.gameObject.SetActive(true);
        return false;
    }

    private static List<GraphicsResolution> Include720p(List<GraphicsResolution> choices)
    {
        if (!PcTouchGraphics) return choices;
        var mode = GraphicsResolution.list.Find(r => r.x == 1280 && r.y == 720);
        if (mode != null && !choices.Contains(mode)) choices.Add(mode);
        return choices;
    }

    private static void ResetCachedValue(PlatformDependentValue<bool> value)
    {
        if (value == null) return;
        ResolvedField.SetValue(value, false);
    }

    internal static void Attach(UIBButton plank)
    {
        if (settings == null) throw new InvalidOperationException("UI Mode settings unavailable");
        NativeButtonKit.Fit(plank, 1f);
        plank.AddEventListener(UIEventType.RELEASE, _ => Cycle());
        button = plank;
        Sync();
    }

    internal static void Sync()
    {
        try
        {
            if (button != null && settings != null)
            {
                string next = TouchUiMode.Parse(settings.Mode);
                string label = LocalUiText.Format(TouchUiMode.Id, "UI Mode: {0}", LocalUiText.Get("options.ui-mode." + next, next));
                button.SetText(next == TouchUiMode.Parse(running) ? label : LocalUiText.Format("options.restart", "{0} (restart)", label));
            }
        }
        catch (Exception error)
        {
            log?.LogWarning("UI_MODE sync: " + error.Message);
        }
    }

    internal static void AttachTouch(CheckBox box)
    {
        if (settings == null) throw new InvalidOperationException("Touch Controls settings unavailable");
        box.AddEventListener(UIEventType.RELEASE, _ => {
            bool previous = settings.TouchControls;
            bool next = box.IsChecked();
            try
            {
                settings.SetTouchControls(next, ApplyTouchControls);
            }
            catch (Exception error)
            {
                log?.LogWarning("UI_MODE touch controls change failed: " + error.Message);
                try { ApplyTouchControls(previous); }
                catch (Exception rollback) { log?.LogWarning("UI_MODE touch controls rollback failed: " + rollback.Message); }
                return;
            }
            finally { SyncTouch(); }
            log?.LogInfo("UI_MODE touchControls=" + next + " applies=now");
        });
        touchCheckbox = box;
        SyncTouch();
    }

    internal static void SyncTouch()
    {
        try
        {
            if (touchCheckbox != null && settings != null) touchCheckbox.SetChecked(settings.TouchControls);
        }
        catch (Exception error) { log?.LogWarning("UI_MODE touch controls sync: " + error.Message); }
    }

    private static void Cycle()
    {
        try
        {
            if (settings == null) return;
            string next = TouchUiMode.Next(settings.Mode);
            settings.Set(next);
            log?.LogInfo("UI_MODE next=" + next + " running=" + running + " applies=next-start");
        }
        catch (Exception error)
        {
            log?.LogWarning("UI_MODE not saved: " + error.Message);
        }
        Sync();
    }
}
