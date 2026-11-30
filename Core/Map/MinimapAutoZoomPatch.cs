using System;
using System.Collections.Generic;

using HarmonyLib;

using JetBrains.Annotations;

using UnityEngine;

namespace NOAutopilot.Core.Map;

[HarmonyPatch(typeof(DynamicMap), "CenterMinimizedMap")]
internal static class MinimapAutoZoomPatch
{
    private const float VanillaScale = 2f;
    private const float ForwardBias = 4000f;

    private static float ZoomMargin => Mathf.Clamp(Plugin.AutoZoomMargin?.Value ?? 0.8f, 0.01f, 1f);

    private static float MinScale => Mathf.Max(0.001f, Plugin.AutoZoomMinScale?.Value ?? 0.001f);

    private static float MaxScale => Mathf.Max(MinScale, Plugin.AutoZoomMaxScale?.Value ?? 2f);

    private static float Smoothing => Mathf.Max(0.1f, Plugin.AutoZoomSmoothing?.Value ?? 5f);

    private static float s_scale;
    private static bool s_applied;
    private static Unit s_subject;
    private static float s_lastMissileWarningTime = -999f;
    private static readonly Vector3[] PanelCorners = new Vector3[4];

    public static void ResetScale()
    {
        s_scale = 0f;
        s_applied = false;
    }

    public static void Reset()
    {
        s_scale = 0f;
        s_applied = false;
        s_subject = null;
        s_lastMissileWarningTime = -999f;
    }

    [UsedImplicitly]
    private static void Prefix(DynamicMap __instance)
    {
        if (Plugin.EnableMinimapPatches?.Value == false)
        {
            Restore(__instance, VanillaScale);
            return;
        }

        if (Plugin.IsBroken && Plugin.UnpatchIfBroken.Value)
        {
            return;
        }

        if (DynamicMap.mapMaximized)
        {
            return;
        }

        try
        {
            if (__instance == null || __instance.mapImage == null || __instance.mapBackground == null || __instance.mapScaleCenter == null)
            {
                return;
            }

            if (TryHandleMissileWarning(__instance))
            {
                return;
            }

            if (Plugin.AutoZoomTarget?.Value != true || !TryGetTarget(out Vector3 target))
            {
                s_subject = null;
                Restore(__instance, VanillaScale * (Plugin.MinimapDefaultZoom?.Value ?? 1f));
                return;
            }

            if (!TryGetFitScale(__instance, target, out float fitScale))
            {
                Restore(__instance, VanillaScale * (Plugin.MinimapDefaultZoom?.Value ?? 1f));
                return;
            }

            float current = s_scale > 0f ? s_scale : __instance.mapImage.transform.localScale.x;
            float desired = fitScale;
            s_scale = Mathf.Lerp(current, desired, 1f - Mathf.Exp(-Smoothing * Time.unscaledDeltaTime));
            Apply(__instance, s_scale);
            s_applied = true;
        }
        catch (Exception ex)
        {
            Plugin.Logger.LogError($"[MinimapAutoZoomPatch] Error: {ex}");
            Plugin.IsBroken = true;
        }
    }

    private static bool TryHandleMissileWarning(DynamicMap map)
    {
        if (Plugin.AutoZoomMissile?.Value != true)
        {
            s_lastMissileWarningTime = -999f;
            return false;
        }

        CombatHUD hud = SceneSingleton<CombatHUD>.i;
        Aircraft aircraft = hud != null ? hud.aircraft : null;
        if (aircraft == null)
        {
            s_lastMissileWarningTime = -999f;
            return false;
        }

        MissileWarning warning = aircraft.GetMissileWarningSystem();
        if (warning == null)
        {
            s_lastMissileWarningTime = -999f;
            return false;
        }

        bool active = warning.knownMissiles != null && warning.knownMissiles.Count > 0;
        if (active)
        {
            s_lastMissileWarningTime = Time.timeSinceLevelLoad;
        }

        float delay = Mathf.Max(0f, Plugin.AutoZoomMissileDelay?.Value ?? 1f);
        if (!active && (s_lastMissileWarningTime < 0f || Time.timeSinceLevelLoad - s_lastMissileWarningTime >= delay))
        {
            s_lastMissileWarningTime = -999f;
            return false;
        }

        float defaultScale = VanillaScale * (Plugin.MinimapDefaultZoom?.Value ?? 1f);
        float current = s_scale > 0f ? s_scale : map.mapImage.transform.localScale.x;
        s_scale = Mathf.Lerp(current, defaultScale, 1f - Mathf.Exp(-Smoothing * Time.unscaledDeltaTime));
        Apply(map, s_scale);
        s_subject = null;
        s_applied = true;
        return true;
    }

    private static bool TryGetTarget(out Vector3 position)
    {
        position = default;
        CombatHUD hud = SceneSingleton<CombatHUD>.i;
        if (hud == null || hud.aircraft == null)
        {
            return false;
        }

        List<Unit> targets = hud.GetTargetList();
        if (targets == null || targets.Count == 0)
        {
            return false;
        }

        Unit target = targets[0];
        if (target == null || target.disabled)
        {
            return false;
        }

        position = target.GlobalPosition().AsVector3();
        s_subject = target;
        return true;
    }

    private static bool TryGetFitScale(DynamicMap map, Vector3 target, out float fitScale)
    {
        fitScale = 0f;
        bool hasWorld = TryGetWorldFitScale(map, target, out float worldFit);
        bool hasIcon = TryGetIconFitScale(map, out float iconFit);
        if (!hasWorld && !hasIcon)
        {
            return false;
        }

        float fit = hasIcon ? iconFit : worldFit;
        fitScale = Mathf.Clamp(fit, MinScale, MaxScale);
        return true;
    }

    private static bool TryGetIconFitScale(DynamicMap map, out float fitScale)
    {
        fitScale = 0f;
        Unit subject = s_subject;
        if (subject == null || map.mapImage == null || !map.TryGetIcon(subject, out UnitMapIcon icon) || icon == null || icon.iconImage == null)
        {
            return false;
        }

        RectTransform panelRect = map.mapBackground.rectTransform;
        Vector3[] corners = PanelCorners;
        panelRect.GetWorldCorners(corners);

        Canvas panelCanvas = map.mapBackground.canvas;
        if (panelCanvas != null && panelCanvas.renderMode != RenderMode.ScreenSpaceOverlay && panelCanvas.worldCamera != null)
        {
            for (int i = 0; i < corners.Length; i++)
            {
                Vector2 point = RectTransformUtility.WorldToScreenPoint(panelCanvas.worldCamera, corners[i]);
                corners[i] = (Vector3)point;
            }
        }

        Vector3 iconPosition = icon.iconImage.transform.position;
        Canvas iconCanvas = icon.iconImage.canvas;
        if (iconCanvas != null && iconCanvas.renderMode != RenderMode.ScreenSpaceOverlay && iconCanvas.worldCamera != null)
        {
            Vector2 point = RectTransformUtility.WorldToScreenPoint(iconCanvas.worldCamera, iconPosition);
            iconPosition = (Vector3)point;
        }

        float left = Mathf.Min(Mathf.Min(corners[0].x, corners[1].x), Mathf.Min(corners[2].x, corners[3].x));
        float right = Mathf.Max(Mathf.Max(corners[0].x, corners[1].x), Mathf.Max(corners[2].x, corners[3].x));
        float bottom = Mathf.Min(Mathf.Min(corners[0].y, corners[1].y), Mathf.Min(corners[2].y, corners[3].y));
        float top = Mathf.Max(Mathf.Max(corners[0].y, corners[1].y), Mathf.Max(corners[2].y, corners[3].y));
        left = Mathf.Max(left, 0f);
        right = Mathf.Min(right, Screen.width);
        bottom = Mathf.Max(bottom, 0f);
        top = Mathf.Min(top, Screen.height);

        float width = right - left;
        float height = top - bottom;
        if (width <= 1f || height <= 1f)
        {
            return false;
        }

        Vector3 panelCenter = (corners[0] + corners[1] + corners[2] + corners[3]) * 0.25f;
        Vector3 visibleCenter = new((left + right) * 0.5f, (bottom + top) * 0.5f, 0f);
        float halfWidth = width * 0.5f;
        float halfHeight = height * 0.5f;
        float limitLeft = visibleCenter.x - (ZoomMargin * halfWidth);
        float limitRight = visibleCenter.x + (ZoomMargin * halfWidth);
        float limitBottom = visibleCenter.y - (ZoomMargin * halfHeight);
        float limitTop = visibleCenter.y + (ZoomMargin * halfHeight);

        float currentScale = map.mapImage.transform.localScale.x;
        float dx = iconPosition.x - panelCenter.x;
        float dy = iconPosition.y - panelCenter.y;
        if (currentScale <= 0f)
        {
            return false;
        }

        float factor = float.PositiveInfinity;
        if (Mathf.Abs(dx) > 0.01f)
        {
            float limit = dx > 0f ? limitRight : limitLeft;
            factor = Mathf.Min(factor, (limit - panelCenter.x) / dx);
        }
        else if (panelCenter.x < limitLeft || panelCenter.x > limitRight)
        {
            return false;
        }

        if (Mathf.Abs(dy) > 0.01f)
        {
            float limit = dy > 0f ? limitTop : limitBottom;
            factor = Mathf.Min(factor, (limit - panelCenter.y) / dy);
        }
        else if (panelCenter.y < limitBottom || panelCenter.y > limitTop)
        {
            return false;
        }

        if (factor <= 0f || float.IsPositiveInfinity(factor))
        {
            return false;
        }

        fitScale = currentScale * factor;
        return true;
    }

    private static bool TryGetWorldFitScale(DynamicMap map, Vector3 target, out float fitScale)
    {
        fitScale = 0f;
        CombatHUD hud = SceneSingleton<CombatHUD>.i;
        CameraStateManager cameraState = SceneSingleton<CameraStateManager>.i;
        if (hud == null || hud.aircraft == null || cameraState == null)
        {
            return false;
        }

        float display = map.mapDisplayFactor;
        if (display <= 0f)
        {
            return false;
        }

        Rect panel = map.mapBackground.rectTransform.rect;
        if (panel.width <= 0f || panel.height <= 0f)
        {
            return false;
        }

        Vector3 forward = hud.aircraft.transform.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.0001f)
        {
            return false;
        }

        Vector3 center = cameraState.transform.GlobalPosition().AsVector3() + (forward.normalized * ForwardBias);
        Vector3 offset = target - center;
        offset.y = 0f;
        Vector3 local = Quaternion.Euler(0f, 0f, -hud.aircraft.transform.eulerAngles.y) * offset;

        float x = Mathf.Abs(local.x);
        float y = Mathf.Abs(local.y);
        float limitX = x > 1f ? ZoomMargin * panel.width * 0.5f / (display * x) : float.PositiveInfinity;
        float limitY = y > 1f ? ZoomMargin * panel.height * 0.5f / (display * y) : float.PositiveInfinity;
        fitScale = Mathf.Min(limitX, limitY);
        return !float.IsPositiveInfinity(fitScale);
    }

    private static void Restore(DynamicMap map, float scale)
    {
        if (!s_applied || map == null || map.mapImage == null || map.mapScaleCenter == null)
        {
            return;
        }

        float current = s_scale > 0f ? s_scale : map.mapImage.transform.localScale.x;
        float next = Mathf.Lerp(current, scale, 1f - Mathf.Exp(-Smoothing * Time.unscaledDeltaTime));
        Apply(map, next);
        s_scale = next;
        if (Mathf.Abs(next - scale) <= 0.001f)
        {
            s_scale = 0f;
            s_applied = false;
        }
    }

    private static void Apply(DynamicMap map, float scale)
    {
        Vector3 vector = Vector3.one * scale;
        map.mapScaleCenter.localScale = vector;
        map.mapImage.transform.localScale = vector;
    }
}
