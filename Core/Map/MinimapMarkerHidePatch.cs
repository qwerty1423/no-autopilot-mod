using System;

using HarmonyLib;

using JetBrains.Annotations;

using UnityEngine;
using UnityEngine.UI;

namespace NOAutopilot.Core.Map;

[HarmonyPatch(typeof(HUDUnitMarker), nameof(HUDUnitMarker.UpdatePosition))]
internal static class MinimapMarkerHidePatch
{
    [UsedImplicitly]
    private static void Postfix(HUDUnitMarker __instance)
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
            if (__instance == null || __instance.selected)
            {
                return;
            }

            Image image = __instance.image;
            if (image == null || !image.enabled)
            {
                return;
            }

            if (DynamicMap.mapMaximized)
            {
                return;
            }

            DynamicMap map = SceneSingleton<DynamicMap>.i;
            if (map == null || map.mapBackground == null || !map.gameObject.activeInHierarchy)
            {
                return;
            }

            Vector3 screenPosition = image.transform.position;
            if (RectTransformUtility.RectangleContainsScreenPoint(map.mapBackground.rectTransform, screenPosition, null))
            {
                image.enabled = false;
            }
        }
        catch (Exception ex)
        {
            Plugin.Logger.LogError($"[MinimapIconHidePatch] Error: {ex}");
            Plugin.IsBroken = true;
        }
    }
}
