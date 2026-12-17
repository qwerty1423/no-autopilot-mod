using System;
using System.Text;

using HarmonyLib;

using JetBrains.Annotations;

using NOAutopilot.Core.Flight;
using NOAutopilot.Core.PID;

using NuclearOption.PhysicalHUD;

using TMPro;

using UnityEngine;

using Object = UnityEngine.Object;

namespace NOAutopilot.Core.HUD;

[HarmonyPatch(typeof(FlightHud), "Update")]
internal static class HUDVisualsPatch
{
    private static GameObject s_infoOverlayObj;
    private static TextMeshProUGUI s_overlayText;
    private static PhysicalHUDRoot s_physicalRoot;
    private static PhysicalFuelGauge s_physicalFuelGauge;
    private static TextMeshPro s_physicalRefLabel;
    private static GameObject s_physicalOverlayObj;
    private static TextMeshPro s_physicalOverlayText;
    private static Vector3 s_physicalLabelPosOffset;

    private static GameObject s_gcasLeftObj;
    private static GameObject s_gcasRightObj;
    private static GameObject s_gcasTopObj;
    private static TextMeshProUGUI s_gcasLeftText;
    private static TextMeshProUGUI s_gcasRightText;
    private static TextMeshProUGUI s_gcasTopText;
    private static float s_smoothedConverge;

    private static float s_lastFuelMass;
    private static float s_fuelFlowEma;
    private static float s_lastUpdateTime;
    private static float s_smoothedRange;

    private static float s_lastStringUpdate;
    private static FuelGauge s_cachedFuelGauge;
    private static TextMeshProUGUI s_cachedRefLabel;
    private static Vector3 s_fuelLabelPosOffset;
    private static readonly StringBuilder SbHud = new(1024);
    private static GameObject s_lastVehicleChecked;

    // this is for the fuel time and range. yes.
    private static PIDController s_rangeFilter;
    private static PIDController s_fuelFlowFilter;

    public static void Reset()
    {
        if (s_infoOverlayObj != null)
        {
            Object.Destroy(s_infoOverlayObj);
        }

        s_infoOverlayObj = null;
        s_overlayText = null;

        if (s_physicalOverlayObj != null)
        {
            Object.Destroy(s_physicalOverlayObj);
        }

        s_physicalOverlayObj = null;
        s_physicalOverlayText = null;
        s_physicalRoot = null;
        s_physicalFuelGauge = null;
        s_physicalRefLabel = null;

        if (s_gcasLeftObj)
        {
            Object.Destroy(s_gcasLeftObj);
        }

        if (s_gcasRightObj)
        {
            Object.Destroy(s_gcasRightObj);
        }

        if (s_gcasTopObj)
        {
            Object.Destroy(s_gcasTopObj);
        }

        s_gcasLeftObj = null;
        s_gcasRightObj = null;
        s_gcasTopObj = null;
        s_smoothedConverge = 0f;

        s_lastFuelMass = 0f;
        s_fuelFlowEma = 0f;
        s_lastUpdateTime = 0f;
        s_smoothedRange = 0f;
        s_lastStringUpdate = 0f;
        s_cachedFuelGauge = null;
        s_cachedRefLabel = null;
        s_lastVehicleChecked = null;
        SbHud.Clear();

        s_rangeFilter?.Reset();
        s_fuelFlowFilter?.Reset();
    }

    [UsedImplicitly]
    private static void AppendHudLine(StringBuilder sb, string color, string text, bool hashColor = false)
    {
        if (sb.Length > 0 && sb[^1] != '\n')
        {
            sb.Append('\n');
        }

        sb.Append("<color=");
        if (hashColor)
        {
            sb.Append('#');
        }

        sb.Append(color).Append('>').Append(text).Append("</color>");
    }

    private static bool IsPhysicalHud()
    {
        HUDModeManager modeManager = SceneSingleton<HUDModeManager>.i;
        return modeManager != null && modeManager.IsPhysical3D;
    }

    private static void CachePhysicalReference()
    {
        s_physicalRoot = SceneSingleton<PhysicalHUDRoot>.i;
        if (s_physicalRoot == null || s_physicalRoot.HUDCenter == null)
        {
            s_physicalRoot = null;
            s_physicalFuelGauge = null;
            s_physicalRefLabel = null;
            return;
        }

        s_physicalFuelGauge = s_physicalRoot.GetComponentInChildren<PhysicalFuelGauge>(true);
        s_physicalRefLabel = s_physicalFuelGauge != null ? s_physicalFuelGauge.fuelLabel : null;

        if (s_physicalRefLabel == null)
        {
            s_physicalRefLabel = s_physicalRoot.GetComponentInChildren<TextMeshPro>(true);
            s_physicalLabelPosOffset = Vector3.zero;
            return;
        }

        s_physicalLabelPosOffset = s_physicalRoot.HUDCenter
            .InverseTransformPoint(s_physicalRefLabel.transform.position);
    }

    private static void UpdatePhysicalOverlay(float currentSize, float scaleRatio)
    {
        if (s_physicalRoot == null || s_physicalRoot.HUDCenter == null || s_physicalRefLabel == null)
        {
            return;
        }

        if (!s_physicalOverlayObj)
        {
            s_physicalOverlayObj = Object.Instantiate(s_physicalRefLabel.gameObject, s_physicalRoot.HUDCenter);
            s_physicalOverlayObj.name = "AP_CombinedOverlay_Physical";
            s_physicalOverlayText = s_physicalOverlayObj.GetComponent<TextMeshPro>();
            if (s_physicalOverlayText == null)
            {
                Object.Destroy(s_physicalOverlayObj);
                s_physicalOverlayObj = null;
                return;
            }

            s_physicalOverlayText.enabled = true;
            s_physicalOverlayText.enableAutoSizing = false;
            s_physicalOverlayText.richText = true;
            s_physicalOverlayText.alignment = TextAlignmentOptions.TopLeft;
            s_physicalOverlayText.textWrappingMode = TextWrappingModes.NoWrap;
            s_physicalOverlayText.overflowMode = TextOverflowModes.Overflow;
            RectTransform rect = s_physicalOverlayObj.GetComponent<RectTransform>();
            rect.pivot = new Vector2(0, 1);
            rect.anchorMin = new Vector2(0, 1);
            rect.anchorMax = new Vector2(0, 1);
            rect.localScale = s_physicalRefLabel.transform.localScale;
            rect.localRotation = Quaternion.identity;
        }

        s_physicalOverlayObj.SetActive(true);
        s_physicalOverlayText.fontSize = s_physicalRefLabel.fontSize * scaleRatio;

        float worldPerPixel = s_physicalRoot.CollimatedHalfHeight /
                              Mathf.Max(1f, Screen.height * 0.5f);
        float finalX = Plugin.OverlayOffsetX.Value * scaleRatio * worldPerPixel;
        float finalY = Plugin.OverlayOffsetY.Value * scaleRatio * worldPerPixel;
        s_physicalOverlayObj.transform.localPosition =
            s_physicalLabelPosOffset + new Vector3(finalX, finalY, 0f);
    }

    [UsedImplicitly]
    private static void Postfix(FlightHud __instance)
    {
        if (Plugin.IsBroken && Plugin.UnpatchIfBroken.Value)
        {
            return;
        }

        if (!Plugin.ShowExtraInfo.Value)
        {
            if (s_infoOverlayObj != null)
            {
                s_infoOverlayObj.SetActive(false);
            }

            if (s_physicalOverlayObj != null)
            {
                s_physicalOverlayObj.SetActive(false);
            }

            if (s_gcasLeftObj != null)
            {
                s_gcasLeftObj.SetActive(false);
            }

            if (s_gcasRightObj != null)
            {
                s_gcasRightObj.SetActive(false);
            }

            if (s_gcasTopObj != null)
            {
                s_gcasTopObj.SetActive(false);
            }
            return;
        }

        try
        {
            if (__instance == null)
            {
                return;
            }

            Aircraft vehicleRaw = __instance.aircraft;
            Object unityObj = vehicleRaw;

            if (unityObj == null)
            {
                return;
            }

            if (vehicleRaw is not Component vehicleComponent)
            {
                return;
            }

            GameObject currentVehicleObj = vehicleComponent.gameObject;
            if (currentVehicleObj == null)
            {
                return;
            }

            bool physicalHud = IsPhysicalHud();

            if (s_lastVehicleChecked != currentVehicleObj || s_cachedFuelGauge == null ||
                (physicalHud && s_physicalRefLabel == null))
            {
                bool vehicleChanged = s_lastVehicleChecked != currentVehicleObj;
                if (vehicleChanged)
                {
                    s_lastVehicleChecked = currentVehicleObj;
                    s_cachedFuelGauge = null;
                    s_cachedRefLabel = null;
                    s_physicalFuelGauge = null;
                    s_physicalRefLabel = null;
                    s_rangeFilter?.Reset();
                    s_fuelFlowFilter?.Reset();
                }

                if (s_cachedFuelGauge == null)
                {
                    s_cachedFuelGauge = __instance.GetComponentInChildren<FuelGauge>(true);

                    if (s_cachedFuelGauge != null)
                    {
                        s_cachedRefLabel = s_cachedFuelGauge.fuelLabel;
                        if (s_cachedRefLabel != null)
                        {
                            s_fuelLabelPosOffset = __instance.GetHUDCenter()
                                .InverseTransformPoint(s_cachedRefLabel.transform.position);
                        }
                    }
                }

                if (physicalHud && s_physicalRefLabel == null)
                {
                    CachePhysicalReference();
                }
            }

            if (s_cachedFuelGauge == null || s_cachedRefLabel == null)
            {
                return;
            }

            float currentSize = PlayerSettings.hudTextSize;
            float scaleRatio = currentSize / 40f;

            if (physicalHud)
            {
                if (s_infoOverlayObj != null && s_infoOverlayObj.activeSelf)
                {
                    s_infoOverlayObj.SetActive(false);
                }

                UpdatePhysicalOverlay(currentSize, scaleRatio);
            }
            else
            {
                if (s_physicalOverlayObj != null && s_physicalOverlayObj.activeSelf)
                {
                    s_physicalOverlayObj.SetActive(false);
                }

                if (!s_infoOverlayObj)
                {
                    s_infoOverlayObj = Object.Instantiate(s_cachedRefLabel.gameObject, __instance.GetHUDCenter());
                    s_infoOverlayObj.name = "AP_CombinedOverlay";
                    s_infoOverlayObj.transform.localPosition = s_fuelLabelPosOffset;
                    s_overlayText = s_infoOverlayObj.GetComponent<TextMeshProUGUI>();
                    s_overlayText.enabled = true;
                    s_overlayText.enableAutoSizing = false;
                    s_overlayText.richText = true;
                    s_overlayText.alignment = TextAlignmentOptions.TopLeft;
                    s_overlayText.textWrappingMode = TextWrappingModes.NoWrap;
                    s_overlayText.overflowMode = TextOverflowModes.Overflow;
                    RectTransform rect = s_infoOverlayObj.GetComponent<RectTransform>();
                    rect.pivot = new Vector2(0, 1);
                    rect.anchorMin = new Vector2(0, 1);
                    rect.anchorMax = new Vector2(0, 1);
                    rect.localScale = s_cachedRefLabel.transform.localScale;
                    rect.localRotation = Quaternion.identity;
                    s_infoOverlayObj.SetActive(true);
                }

                s_overlayText.fontSize = (int)currentSize;

                // Vector3 refLocalPos = _cachedRefLabel.transform.localPosition;
                float finalX = Plugin.OverlayOffsetX.Value * scaleRatio;
                float finalY = Plugin.OverlayOffsetY.Value * scaleRatio;
                s_infoOverlayObj.transform.localPosition = s_fuelLabelPosOffset + new Vector3(finalX, finalY, 0);
            }

            Aircraft aircraft = APData.LocalAircraft;
            if (aircraft != null)
            {
                float currentFuel = aircraft.fuelCapacity * aircraft.GetFuelLevel();
                float time = Time.time;
                if (s_lastUpdateTime != 0f && s_lastFuelMass > 0f)
                {
                    float dt = time - s_lastUpdateTime;
                    if (dt >= Plugin.FuelUpdateInterval.Value)
                    {
                        float burned = s_lastFuelMass - currentFuel;
                        float flow = Mathf.Max(0f, burned / dt);

                        if (s_fuelFlowFilter == null)
                        {
                            s_fuelFlowFilter = new PIDController
                            {
                                FilterTf = Plugin.FuelSmoothing.Value,
                                Ts = dt
                            };
                        }
                        else
                        {
                            s_fuelFlowFilter.Ts = dt;
                        }
                        s_fuelFlowEma = (float)s_fuelFlowFilter.Filter(flow);

                        s_lastUpdateTime = time;
                        s_lastFuelMass = currentFuel;
                    }
                }
                else
                {
                    s_lastUpdateTime = time;
                    s_lastFuelMass = currentFuel;
                }

                if (Time.time - s_lastStringUpdate >= Plugin.DisplayUpdateInterval.Value)
                {
                    s_lastStringUpdate = Time.time;
                    SbHud.Clear();

                    if (Plugin.ShowFuelOverlay.Value)
                    {
                        if (currentFuel <= 0f)
                        {
                            string sTime = "";
                            try
                            {
                                sTime = TimeSpan.FromSeconds(0).ToString(Plugin.FuelFormatString.Value);
                            }
                            catch (FormatException) { }

                            SbHud.Append("<color=").Append(Plugin.ColorCrit.Value).Append(">").Append(sTime)
                                .Append("\n----</color>\n");
                        }
                        else
                        {
                            float calcFlow = Mathf.Max(s_fuelFlowEma, 0.0001f);
                            float secs = currentFuel / calcFlow;
                            if (secs > 359999f)
                            {
                                secs = 0f;
                            }
                            string sTime = "";
                            try
                            {
                                sTime = TimeSpan.FromSeconds(Mathf.Min(secs, 359999f))
                                    .ToString(Plugin.FuelFormatString.Value);
                            }
                            catch (FormatException) { }

                            float mins = secs / 60f;

                            string fuelCol = Plugin.ColorGood.Value;
                            if (mins < Plugin.FuelCritMinutes.Value)
                            {
                                fuelCol = Plugin.ColorCrit.Value;
                            }
                            else if (mins < Plugin.FuelWarnMinutes.Value)
                            {
                                fuelCol = Plugin.ColorWarn.Value;
                            }

                            SbHud.Append("<color=").Append(fuelCol).Append(">").Append(sTime).Append("</color>\n");

                            float distMeters = secs * APData.SpeedEma;
                            if (distMeters > 99999000f)
                            {
                                distMeters = 0f;
                            }

                            if (s_rangeFilter == null)
                            {
                                s_rangeFilter = new PIDController
                                {
                                    FilterTf = Plugin.RangeSmoothing.Value,
                                    Ts = Time.deltaTime
                                };
                            }
                            else
                            {
                                s_rangeFilter.Ts = Time.deltaTime;
                            }

                            s_smoothedRange = (float)s_rangeFilter.Filter(distMeters);

                            string sRange = ModUtils.ProcessGameString(UnitConverter.DistanceReading(s_smoothedRange),
                                Plugin.DistShowUnit.Value);
                            SbHud.Append("<color=").Append(Plugin.ColorRange.Value).Append(">").Append(sRange)
                                .Append("</color>\n\n");
                        }
                    }

                    // (AP was on before GCAS) or (AP is on and no GCAS)
                    bool apActive = (ControlOverridePatch.ApStateBeforeGCAS && APData.GCASActive) ||
                                    (APData.Enabled && !APData.GCASActive);
                    bool speedActive = APData.TargetSpeed >= 0f;

                    if ((apActive || speedActive) && Plugin.ShowAPOverlay.Value)
                    {
                        bool placeholders = Plugin.ShowPlaceholders.Value;

                        if (apActive || speedActive)
                        {
                            SbHud.Append("<color=").Append(Plugin.ColorAPOn.Value).Append(">");
                        }

                        bool hasLine1 = false;
                        if (speedActive)
                        {
                            if (APData.SpeedHoldIsMach)
                            {
                                SbHud.Append("M").Append(APData.TargetSpeed.ToString("F2"));
                            }
                            else
                            {
                                SbHud.Append("S").Append(ModUtils.ProcessGameString(
                                    UnitConverter.SpeedReading(APData.TargetSpeed), Plugin.SpeedShowUnit.Value));
                            }

                            hasLine1 = true;
                        }
                        else if (placeholders)
                        {
                            SbHud.Append("S");
                            hasLine1 = true;
                        }

                        if (apActive)
                        {
                            string degUnit = Plugin.AngleShowUnit.Value ? "°" : "";
                            if (APData.TargetRoll != -999f)
                            {
                                if (hasLine1)
                                {
                                    SbHud.Append(" ");
                                }

                                SbHud.Append("R").Append(APData.TargetRoll.ToString("F0")).Append(degUnit);
                                hasLine1 = true;
                            }
                            else if (placeholders)
                            {
                                if (hasLine1)
                                {
                                    SbHud.Append(" ");
                                }

                                SbHud.Append("R");
                                hasLine1 = true;
                            }
                        }

                        if (hasLine1)
                        {
                            SbHud.Append("\n");
                        }

                        bool hasLine2 = false;
                        if (apActive)
                        {
                            if (APData.TargetAlt > 0)
                            {
                                SbHud.Append("A").Append(ModUtils.ProcessGameString(
                                    UnitConverter.AltitudeReading(APData.TargetAlt), Plugin.AltShowUnit.Value));
                                hasLine2 = true;
                            }
                            else if (placeholders)
                            {
                                SbHud.Append("A");
                                hasLine2 = true;
                            }

                            if (APData.CurrentMaxClimbRate > 0 &&
                                APData.CurrentMaxClimbRate != Plugin.DefaultMaxClimbRate.Value)
                            {
                                if (hasLine2)
                                {
                                    SbHud.Append(" ");
                                }

                                SbHud.Append("V").Append(ModUtils.ProcessGameString(
                                    UnitConverter.ClimbRateReading(APData.CurrentMaxClimbRate),
                                    Plugin.VertSpeedShowUnit.Value));
                                hasLine2 = true;
                            }
                            else if (placeholders)
                            {
                                if (hasLine2)
                                {
                                    SbHud.Append(" ");
                                }

                                SbHud.Append("V");
                                hasLine2 = true;
                            }
                        }

                        if (hasLine2)
                        {
                            SbHud.Append("\n");
                        }

                        bool hasLine3 = false;
                        if (apActive)
                        {
                            string degUnit = Plugin.AngleShowUnit.Value ? "°" : "";
                            if (APData.TargetTrack >= 0)
                            {
                                SbHud.Append("T").Append(APData.TargetTrack.ToString("F0")).Append(degUnit);
                                hasLine3 = true;
                            }
                            else if (placeholders)
                            {
                                SbHud.Append("T");
                                hasLine3 = true;
                            }

                            if (APData.NavEnabled && APData.NavQueue.Count > 0 && APData.PlayerRB != null)
                            {
                                if (hasLine3)
                                {
                                    SbHud.Append(" ");
                                }

                                float d = Vector3.Distance(APData.PlayerRB.position.ToGlobalPosition().AsVector3(),
                                    APData.NavQueue[0]);
                                SbHud.Append("W>").Append(ModUtils.ProcessGameString(UnitConverter.DistanceReading(d),
                                    Plugin.DistShowUnit.Value));
                                hasLine3 = true;
                            }
                            else if (placeholders)
                            {
                                if (hasLine3)
                                {
                                    SbHud.Append(" ");
                                }

                                SbHud.Append("W");
                                hasLine3 = true;
                            }
                        }

                        if (hasLine3)
                        {
                            SbHud.Append("\n");
                        }

                        if (apActive || speedActive)
                        {
                            SbHud.Append("</color>");
                        }
                    }

                    if (!APData.GCASEnabled && Plugin.ShowGCASOff.Value)
                    {
                        SbHud.Append("<color=").Append(Plugin.ColorInfo.Value).Append(">GCAS-</color>\n");
                    }

                    if (Plugin.ShowOverride.Value && APData.Enabled && !APData.GCASActive)
                    {
                        float overrideRemaining =
                            Plugin.ReengageDelay.Value - (Time.time - APData.LastOverrideInputTime);
                        if (overrideRemaining > 0)
                        {
                            SbHud.Append("<color=").Append(Plugin.ColorInfo.Value).Append(">")
                                .Append(overrideRemaining.ToString("F1")).Append("s</color>\n");
                        }
                    }

                    if (APData.AutoJammerActive)
                    {
                        SbHud.Append("<color=").Append(Plugin.ColorAPOn.Value).Append(">AJ\n</color>");
                    }

                    if (APData.FBWDisabled)
                    {
                        AppendHudLine(SbHud, Plugin.ColorCrit.Value, "FBW OFF");
                    }

                    if (APData.LvlChgEnabled)
                    {
                        AppendHudLine(SbHud, Plugin.ColorInfo.Value, "LVL CHG");
                    }

                    if (APData.ALSActive || !string.IsNullOrEmpty(APData.ALSStatusText))
                    {
                        string hexColor = ColorUtility.ToHtmlStringRGBA(APData.ALSStatusColor);
                        AppendHudLine(SbHud, hexColor, APData.ALSStatusText, true);
                    }

                    string newText = SbHud.ToString();
                    if (s_overlayText != null && s_overlayText.text != newText)
                    {
                        s_overlayText.text = newText;
                    }

                    if (s_physicalOverlayText != null && s_physicalOverlayText.text != newText)
                    {
                        s_physicalOverlayText.text = newText;
                    }
                }
            }

            if (!APData.ALSActive && (APData.GCASActive || (APData.GCASWarning && !APData.IsOnGround)))
            {
                if (s_gcasLeftObj == null)
                {
                    Transform hudCenter = Plugin.GCASChevronPlacement.Value switch
                    {
                        Plugin.GCASChevronPlacementEnum.Hud => __instance.GetHUDCenter(),
                        Plugin.GCASChevronPlacementEnum.Hmd => SceneSingleton<CombatHUD>.i.transform,
                        _ => throw new Exception("Invalid GCAS Chevron placement")
                    };

                    GameObject CreateObj(string name, string txt)
                    {
                        GameObject obj = Object.Instantiate(s_cachedRefLabel.gameObject, hudCenter);
                        obj.name = name;
                        TextMeshProUGUI t = obj.GetComponent<TextMeshProUGUI>();
                        t.enabled = true;
                        t.fontStyle = FontStyles.Normal;
                        t.text = txt;
                        t.alignment = TextAlignmentOptions.Center;
                        t.textWrappingMode = TextWrappingModes.NoWrap;
                        t.overflowMode = TextOverflowModes.Overflow;
                        t.enableAutoSizing = false;

                        obj.transform.localRotation = Quaternion.identity;
                        obj.transform.localScale = Vector3.one;

                        RectTransform rt = obj.GetComponent<RectTransform>();
                        rt.pivot = new Vector2(0.5f, 0.5f);
                        rt.anchorMin = new Vector2(0.5f, 0.5f);
                        rt.anchorMax = new Vector2(0.5f, 0.5f);
                        rt.sizeDelta = new Vector2(200, 100);

                        return obj;
                    }

                    s_gcasLeftObj = CreateObj("GCAS_Left", ">");
                    s_gcasLeftText = s_gcasLeftObj.GetComponent<TextMeshProUGUI>();

                    s_gcasRightObj = CreateObj("GCAS_Right", "<");
                    s_gcasRightText = s_gcasRightObj.GetComponent<TextMeshProUGUI>();

                    s_gcasTopObj = CreateObj("GCAS_Top", "FLYUP");
                    s_gcasTopText = s_gcasTopObj.GetComponent<TextMeshProUGUI>();
                }

                float target = APData.GCASConverge;
                s_smoothedConverge = Mathf.Lerp(s_smoothedConverge, target, Time.deltaTime * 10f);

                s_gcasLeftObj.SetActive(true);
                s_gcasRightObj.SetActive(true);
                s_gcasTopObj.SetActive(target >= 1);

                Color gcasColor = ModUtils.GetColor(Plugin.ColorCrit.Value, Color.red);

                int arrowSize = (int)currentSize;
                int textSize = (int)(currentSize * 0.7);

                s_gcasLeftText.fontSize = arrowSize;
                s_gcasLeftText.color = gcasColor;
                s_gcasRightText.fontSize = arrowSize;
                s_gcasRightText.color = gcasColor;
                s_gcasTopText.fontSize = textSize;
                s_gcasTopText.color = gcasColor;

                float alpha = s_smoothedConverge;
                Color c = s_gcasLeftText.color;
                c.a = alpha;
                s_gcasLeftText.color = c;
                c = s_gcasRightText.color;
                c.a = alpha;
                s_gcasRightText.color = c;
                c = s_gcasTopText.color;
                c.a = alpha;
                s_gcasTopText.color = c;

                float offsetX = Mathf.Lerp(200f, 5f, s_smoothedConverge);

                float yOffset = -(arrowSize * 0.25f);

                s_gcasLeftObj.transform.localPosition = new Vector3(-offsetX, yOffset, 0);
                s_gcasRightObj.transform.localPosition = new Vector3(offsetX, yOffset, 0);
                s_gcasTopObj.transform.localPosition = new Vector3(0, 40, 0);
            }
            else
            {
                if (s_gcasLeftObj && s_gcasLeftObj.activeSelf)
                {
                    s_gcasLeftObj.SetActive(false);
                }

                if (s_gcasRightObj && s_gcasRightObj.activeSelf)
                {
                    s_gcasRightObj.SetActive(false);
                }

                if (s_gcasTopObj && s_gcasTopObj.activeSelf)
                {
                    s_gcasTopObj.SetActive(false);
                }
            }
        }
        catch (Exception ex)
        {
            Plugin.Logger.LogError($"[HUDVisualsPatch] Error: {ex}");
            Plugin.IsBroken = true;
        }
    }
}
