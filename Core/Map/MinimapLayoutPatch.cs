using System;

using HarmonyLib;

using JetBrains.Annotations;

using UnityEngine;
using UnityEngine.UI;

namespace NOAutopilot.Core.Map;

[HarmonyPatch(typeof(DynamicMap), "CenterMinimizedMap")]
internal static class MinimapLayoutPatch
{
    private const float MapBorderPadding = 20f;

    private static RectTransform s_lowerLeftPanel;
    private static RectTransform s_hudMapAnchorRect;
    private static Image s_panelImage;
    private static Mask s_panelMask;
    private static RectMask2D s_panelRectMask;
    private static RectTransform s_canvasRect;
    private static Transform s_forwardRef;
    private static Vector2? s_baseHudMapAnchorPos;
    private static readonly Vector3[] CanvasCorners = new Vector3[4];
    private static Vector2 s_cachedCanvasSize;
    private static bool s_canvasValid;
    private const string BaseMarkerName = "NOA_MinimapBase";

    public static void Reset()
    {
        s_lowerLeftPanel = null;
        s_hudMapAnchorRect = null;
        s_panelImage = null;
        s_panelMask = null;
        s_panelRectMask = null;
        s_canvasRect = null;
        s_forwardRef = null;
        s_baseHudMapAnchorPos = null;
        s_canvasValid = false;
    }

    [UsedImplicitly]
    private static void Postfix(
        DynamicMap __instance,
        RectTransform ___hudMapAnchor,
        RectTransform ___mapRectTransform,
        RectTransform ___backgroundRectTransform)
    {
        if (Plugin.EnableMinimapPatches?.Value == false)
        {
            return;
        }

        if (Plugin.IsBroken && Plugin.UnpatchIfBroken.Value)
        {
            return;
        }

        try
        {
            if (DynamicMap.mapMaximized)
            {
                return;
            }

            if (__instance == null || ___hudMapAnchor == null || ___mapRectTransform == null || ___backgroundRectTransform == null)
            {
                return;
            }

            CombatHUD hud = SceneSingleton<CombatHUD>.i;
            if (hud == null || hud.aircraft == null || hud.aircraft.disabled)
            {
                return;
            }

            if (!TryCacheRefs(___hudMapAnchor))
            {
                return;
            }

            ApplyPanelVisualSettings();
            ApplyZeroDot();
            ApplyMapSize(__instance, ___mapRectTransform, ___backgroundRectTransform);
            ApplyHudMapAnchorOffset();
            ClampMapToCanvas(___mapRectTransform, s_hudMapAnchorRect, s_canvasRect);
        }
        catch (Exception ex)
        {
            Plugin.Logger.LogError($"[MinimapLayoutPatch] Error: {ex}");
            Plugin.IsBroken = true;
        }
    }

    private static Vector2 GetOrCreateBasePosition(RectTransform hudMapAnchorRect)
    {
        Transform existing = hudMapAnchorRect.Find(BaseMarkerName);
        RectTransform marker;

        if (existing == null)
        {
            GameObject go = new(BaseMarkerName, typeof(RectTransform));
            marker = go.GetComponent<RectTransform>();
            marker.SetParent(hudMapAnchorRect, false);
            marker.anchorMin = Vector2.zero;
            marker.anchorMax = Vector2.zero;
            marker.pivot = Vector2.zero;
            marker.sizeDelta = Vector2.zero;

            marker.anchoredPosition = hudMapAnchorRect.anchoredPosition;
        }
        else
        {
            marker = (RectTransform)existing;
        }

        return marker.anchoredPosition;
    }

    private static bool TryCacheRefs(RectTransform hudMapAnchor)
    {
        if (s_hudMapAnchorRect == null || s_hudMapAnchorRect != hudMapAnchor)
        {
            s_hudMapAnchorRect = hudMapAnchor;
            s_baseHudMapAnchorPos = GetOrCreateBasePosition(s_hudMapAnchorRect);
        }
        else if (s_baseHudMapAnchorPos == null)
        {
            s_baseHudMapAnchorPos = GetOrCreateBasePosition(s_hudMapAnchorRect);
        }

        if (s_lowerLeftPanel == null)
        {
            Transform parent = hudMapAnchor.parent;
            if (parent == null || parent.name != "LowerLeftPanel")
            {
                string parentName = parent != null ? parent.name : "null";
                Plugin.Logger.LogError($"[MinimapLayoutPatch] Expected LowerLeftPanel, got '{parentName}'");
                Plugin.IsBroken = true;
                return false;
            }

            s_lowerLeftPanel = parent as RectTransform;
            s_panelImage = parent.GetComponent<Image>();
            s_panelMask = parent.GetComponent<Mask>();
            s_panelRectMask = parent.GetComponent<RectMask2D>();
        }

        if (s_canvasRect == null)
        {
            Canvas canvas = hudMapAnchor.GetComponentInParent<Canvas>();
            if (canvas != null)
            {
                s_canvasRect = canvas.GetComponent<RectTransform>();
            }
        }

        return true;
    }

    private static void ApplyPanelVisualSettings()
    {
        bool hidePanel = Plugin.HideMinimapPanel?.Value ?? false;
        bool disableMask = Plugin.DisableMinimapPanelMask?.Value ?? hidePanel;

        if (s_panelImage != null)
        {
            s_panelImage.enabled = !hidePanel;
        }

        if (s_panelMask != null)
        {
            s_panelMask.enabled = !disableMask;
        }

        if (s_panelRectMask != null)
        {
            s_panelRectMask.enabled = !disableMask;
        }
    }

    private static void ApplyZeroDot()
    {
        if (s_hudMapAnchorRect == null)
        {
            return;
        }

        s_forwardRef = s_forwardRef != null
            ? s_forwardRef
            : s_hudMapAnchorRect.Find("forwardRef");
        if (s_forwardRef == null)
        {
            return;
        }

        bool hide = Plugin.HideMinimapZeroDot?.Value ?? false;
        if (s_forwardRef.gameObject.activeSelf == hide)
        {
            s_forwardRef.gameObject.SetActive(!hide);
        }
    }

    private static void ApplyMapSize(
        DynamicMap map,
        RectTransform mapRectTransform,
        RectTransform backgroundRectTransform)
    {
        float width = Plugin.MinimapWidth?.Value ?? 0f;
        float height = Plugin.MinimapHeight?.Value ?? 0f;
        if (width <= 0f || height <= 0f)
        {
            return;
        }

        Vector2 mapSize = new(width, height);
        mapRectTransform.sizeDelta = mapSize;
        backgroundRectTransform.sizeDelta = mapSize + new Vector2(MapBorderPadding, MapBorderPadding);

        float scale = Mathf.Max(width, height);
        map.mapScaleMinimized = scale;
        map.mapScaleCurrent = scale;
    }

    private static void ApplyHudMapAnchorOffset()
    {
        if (s_hudMapAnchorRect == null || s_baseHudMapAnchorPos == null)
        {
            return;
        }

        float offsetX = Plugin.MinimapOffsetX?.Value ?? 0f;
        float offsetY = Plugin.MinimapOffsetY?.Value ?? 0f;

        s_hudMapAnchorRect.anchoredPosition = s_baseHudMapAnchorPos.Value + new Vector2(offsetX, offsetY);
    }

    private static void ClampMapToCanvas(
    RectTransform mapRectTransform,
    RectTransform hudMapAnchorRect,
    RectTransform canvasRect)
    {
        if (!(Plugin.ClampMinimapToScreen?.Value ?? true))
        {
            return;
        }

        if (mapRectTransform == null || hudMapAnchorRect == null || canvasRect == null)
        {
            return;
        }

        Vector2 currentSize = canvasRect.rect.size;
        if (!s_canvasValid || currentSize != s_cachedCanvasSize)
        {
            Canvas.ForceUpdateCanvases();
            canvasRect.GetWorldCorners(CanvasCorners);
            s_cachedCanvasSize = currentSize;
            s_canvasValid = true;
        }

        Vector3 mapCenter = mapRectTransform.position;

        float canvasMinX = CanvasCorners[0].x;
        float canvasMaxX = CanvasCorners[2].x;
        float canvasMinY = CanvasCorners[0].y;
        float canvasMaxY = CanvasCorners[2].y;

        Vector3 delta = Vector3.zero;

        if (mapCenter.x < canvasMinX)
        {
            delta.x = canvasMinX - mapCenter.x;
        }
        else if (mapCenter.x > canvasMaxX)
        {
            delta.x = canvasMaxX - mapCenter.x;
        }

        if (mapCenter.y < canvasMinY)
        {
            delta.y = canvasMinY - mapCenter.y;
        }
        else if (mapCenter.y > canvasMaxY)
        {
            delta.y = canvasMaxY - mapCenter.y;
        }

        if (delta != Vector3.zero)
        {
            hudMapAnchorRect.position += delta;
        }
    }
}
