using System;

using HarmonyLib;

using JetBrains.Annotations;

using NOAutopilot.Core.Config;
using NOAutopilot.Core.Flight;
using NOAutopilot.Core.Map;
using NOAutopilot.Core.PID;

using UnityEngine;

namespace NOAutopilot.Core.HUD;

[HarmonyPatch(typeof(FlightHud), "SetAircraft")]
internal static class HudPatch
{
    private static Aircraft s_lastAircraft;

    public static void Reset() => s_lastAircraft = null;

    public static void Initialize()
    {
        if (Plugin.IsBroken && Plugin.UnpatchIfBroken.Value)
        {
            return;
        }

        try
        {
            FlightHud hud = SceneSingleton<FlightHud>.i;
            if (hud == null || hud.aircraft == null)
            {
                return;
            }

            Postfix(hud.aircraft);
        }
        catch (Exception ex)
        {
            Plugin.Logger.LogError($"[HudPatch] Error: {ex}");
            Plugin.IsBroken = true;
        }
    }

    [UsedImplicitly]
    private static void Postfix(Aircraft aircraft)
    {
        if (Plugin.IsBroken && Plugin.UnpatchIfBroken.Value)
        {
            return;
        }

        if (aircraft == s_lastAircraft || !aircraft)
        {
            return;
        }

        try
        {
            s_lastAircraft = aircraft;

            // Reset relevant data systems
            APData.Reset();
            ControlOverridePatch.Reset();
            HUDVisualsPatch.Reset();
            MinimapLayoutPatch.Reset();
            MinimapTerrainOpacityPatch.Reset();
            MinimapGridOpacityPatch.Reset();
            MinimapAutoZoomPatch.Reset();

            APData.LocalAircraft = aircraft;
            APData.PlayerTransform = aircraft.transform;
            Rigidbody playerRb = null;
            if (aircraft.cockpit != null)
            {
                playerRb = aircraft.cockpit.rb;
            }

            APData.PlayerRB = playerRb != null ? playerRb : aircraft.GetComponent<Rigidbody>();
            APData.LocalWeaponManager = aircraft.weaponManager;
            APData.TargetAlt = aircraft.transform.position.GlobalY();
            APData.TargetRoll = 0f;
            APData.SaveMapPosition = Plugin.SaveMapPosition.Value;
            APData.SaveMapZoom = Plugin.SaveMapZoom.Value;

            // Load PID settings for this aircraft
            string id = PidProfileManager.GetId(aircraft);
            ActivePid.ApplyForAircraft(id);

            Pilot[] pilots = APData.LocalAircraft.pilots;
            if (pilots?.Length > 0)
            {
                APData.LocalPilot = pilots[0];
                APData.GCASEnabled = APData.LocalPilot.pilotType switch
                {
                    Pilot.PilotType.Helo => Plugin.EnableGCASHelo.Value,
                    Pilot.PilotType.Tiltwing => Plugin.EnableGCASTiltwing.Value,
                    _ => Plugin.EnableGCAS.Value
                };
            }

            Plugin.SyncMenuValues();
            Plugin.CleanUpFBW();
        }
        catch (Exception ex)
        {
            Plugin.Logger.LogError($"[HudPatch] Error: {ex}");
            Plugin.IsBroken = true;
        }
    }
}
