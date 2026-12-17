using System;

using HarmonyLib;

using JetBrains.Annotations;

using NuclearOption.PhysicalHUD;

using Unity.Collections;
using Unity.Jobs;

using UnityEngine;

namespace NOAutopilot.Core.Map;

[HarmonyPatch(typeof(PhysicalHUDMarkerManager), nameof(PhysicalHUDMarkerManager.Refresh))]
internal static class PhysicalMinimapMarkerHidePatch
{
    private static readonly Vector3[] PanelCorners = new Vector3[4];

    [UsedImplicitly]
    private static void Prefix(PhysicalHUDMarkerManager __instance, ref JobHandle ___jobHandle)
    {
        if (Plugin.EnableMinimapPatches?.Value == false)
        {
            return;
        }

        if (Plugin.HideHudMarkersUnderMinimap?.Value != true)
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

            CombatHUD hud = SceneSingleton<CombatHUD>.i;
            if (hud == null || hud.drawUnitMarkers)
            {
                return;
            }

            DynamicMap map = SceneSingleton<DynamicMap>.i;
            if (map == null || map.mapBackground == null || !map.gameObject.activeInHierarchy)
            {
                return;
            }

            NativeList<PhysicalHUDMarkerManager.MarkerData> markers = __instance.ActiveMarkers;
            if (!markers.IsCreated)
            {
                return;
            }

            ___jobHandle.Complete();
            ___jobHandle = default;

            int count = markers.Length;
            if (count == 0)
            {
                return;
            }

            if (!TryGetMinimapScreenRect(map.mapBackground.rectTransform, map.mapBackground.canvas,
                    out float minX, out float maxX, out float minY, out float maxY))
            {
                return;
            }

            System.Collections.Generic.IReadOnlyList<Unit> targets = hud.TargetList;
            bool hasTargets = targets != null && targets.Count > 0;

            for (int i = count - 1; i >= 0; i--)
            {
                ref PhysicalHUDMarkerManager.MarkerData marker = ref markers.ElementAt(i);
                Vector2 screenPos = marker.screenPos;
                if (screenPos.x < minX || screenPos.x > maxX ||
                    screenPos.y < minY || screenPos.y > maxY)
                {
                    continue;
                }

                if (hasTargets && IsSelected(targets, marker.persistentId))
                {
                    continue;
                }

                markers.RemoveAtSwapBack(i);
            }
        }
        catch (Exception ex)
        {
            Plugin.Logger.LogError($"[PhysicalMinimapMarkerHidePatch] Error: {ex}");
            Plugin.IsBroken = true;
        }
    }

    private static bool IsSelected(System.Collections.Generic.IReadOnlyList<Unit> targets, uint persistentId)
    {
        if (targets == null)
        {
            return false;
        }

        for (int i = 0; i < targets.Count; i++)
        {
            Unit target = targets[i];
            if (target != null && target.persistentID.Id == persistentId)
            {
                return true;
            }
        }

        return false;
    }

    private static bool TryGetMinimapScreenRect(
        RectTransform rectTransform,
        Canvas canvas,
        out float minX,
        out float maxX,
        out float minY,
        out float maxY)
    {
        minX = maxX = minY = maxY = 0f;
        if (rectTransform == null)
        {
            return false;
        }

        rectTransform.GetWorldCorners(PanelCorners);

        if (canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay)
        {
            Camera worldCamera = canvas.worldCamera;
            if (worldCamera == null)
            {
                return false;
            }

            for (int i = 0; i < PanelCorners.Length; i++)
            {
                Vector2 screenPoint = RectTransformUtility.WorldToScreenPoint(worldCamera, PanelCorners[i]);
                PanelCorners[i] = (Vector3)screenPoint;
            }
        }

        minX = Mathf.Min(Mathf.Min(PanelCorners[0].x, PanelCorners[1].x),
            Mathf.Min(PanelCorners[2].x, PanelCorners[3].x));
        maxX = Mathf.Max(Mathf.Max(PanelCorners[0].x, PanelCorners[1].x),
            Mathf.Max(PanelCorners[2].x, PanelCorners[3].x));
        minY = Mathf.Min(Mathf.Min(PanelCorners[0].y, PanelCorners[1].y),
            Mathf.Min(PanelCorners[2].y, PanelCorners[3].y));
        maxY = Mathf.Max(Mathf.Max(PanelCorners[0].y, PanelCorners[1].y),
            Mathf.Max(PanelCorners[2].y, PanelCorners[3].y));

        return maxX - minX > 1f && maxY - minY > 1f;
    }
}
