using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;

using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;

using HarmonyLib;

using JetBrains.Annotations;

using Mirage;

using NOAutopilot.Core.Audio;
using NOAutopilot.Core.Config;
using NOAutopilot.Core.Flight;
using NOAutopilot.Core.HUD;
using NOAutopilot.Core.Map;
using NOAutopilot.Core.PID;

using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace NOAutopilot.Core;

[BepInPlugin(Guid, Name, Version)]
public class Plugin : BaseUnityPlugin
{
    public const string Guid = MyPluginInfo.PLUGIN_GUID;
    public const string Name = MyPluginInfo.PLUGIN_NAME;
    public const string Version = MyPluginInfo.PLUGIN_VERSION;

    internal static new ManualLogSource Logger;

    public static Plugin Instance { get; private set; }
    public static bool IsBroken;
    private static string s_bufAlt = "";
    private static string s_bufClimb = "40";
    private static string s_bufRoll = "";
    private static string s_bufSpeed = "";
    private static string s_bufTrack = "";

    public enum AnnouncementKind
    {
        Autopilot = 0,
        TrackHold = 1,
        Nav = 2,
        LevelChange = 3,
        SpeedHold = 4,
        SpeedReference = 5,
        Afterburner = 6,
        Gcas = 7,
        Autoland = 8,
        Fbw = 9,
        AutoJammer = 10,
    }

    private static readonly (AnnouncementKind Kind, string Key, string Description)[] AnnouncementDefs =
    [
        (AnnouncementKind.Autopilot, "01. Autopilot", "Announce AP engage/disengage"),
        (AnnouncementKind.TrackHold, "02. Track Hold", "Announce track hold engage/disengage"),
        (AnnouncementKind.Nav, "03. Nav", "Announce nav enable/disable"),
        (AnnouncementKind.LevelChange, "04. Level Change", "Announce level change state and capture"),
        (AnnouncementKind.SpeedHold, "05. Speed Hold", "Announce autothrottle state"),
        (AnnouncementKind.SpeedReference, "06. Speed Reference", "Announce Mach/TAS reference changes"),
        (AnnouncementKind.Afterburner, "07. Afterburner Limit", "Announce AB/airbrake limit changes"),
        (AnnouncementKind.Gcas, "08. GCAS", "Announce GCAS state"),
        (AnnouncementKind.Autoland, "09. Autoland", "Announce autoland state"),
        (AnnouncementKind.Fbw, "10. FBW", "Announce FBW state"),
        (AnnouncementKind.AutoJammer, "11. Auto Jammer", "Announce auto jammer state"),
    ];

    private static readonly Dictionary<AnnouncementKind, ConfigEntry<bool>> AnnouncementToggles = [];
    public static ConfigEntry<bool> AnnouncementsEnabled;
    public static ConfigEntry<float> NavReachDistance, NavPassedDistance;
    public static ConfigEntry<string> ColorNav;
    public static ConfigEntry<bool> NavCycle;

    public static ConfigEntry<float> UI_PosX, UI_PosY;
    public static ConfigEntry<float> UI_Width, UI_Height;

    // Visuals
    public static ConfigEntry<string> ColorAPOn, ColorInfo, ColorGood;
    public static ConfigEntry<string> ColorWarn, ColorCrit, ColorRange;
    public static ConfigEntry<string> FuelFormatString;

    public static ConfigEntry<float> OverlayOffsetX,
        OverlayOffsetY,
        FuelSmoothing,
        RangeSmoothing,
        FuelUpdateInterval,
        DisplayUpdateInterval;

    public static ConfigEntry<int> FuelWarnMinutes, FuelCritMinutes;
    public static ConfigEntry<bool> ShowExtraInfo;
    public static ConfigEntry<bool> ShowFuelOverlay, ShowAPOverlay;
    public static ConfigEntry<bool> ShowGCASOff, ShowGCASChevronOff, ShowOverride, ShowPlaceholders;
    public enum GCASChevronPlacementEnum { Hud = 0, Hmd = 1 };
    public static ConfigEntry<GCASChevronPlacementEnum> GCASChevronPlacement;
    public static ConfigEntry<bool> AltShowUnit;
    public static ConfigEntry<bool> DistShowUnit;
    public static ConfigEntry<bool> VertSpeedShowUnit;
    public static ConfigEntry<bool> SpeedShowUnit;
    public static ConfigEntry<bool> AngleShowUnit;

    // Sound
    public static ConfigEntry<bool> APSoundEnabled;
    public static ConfigEntry<int> APSoundVolumePercent;
    public static ConfigEntry<string> APSoundFile;
    public static ConfigEntry<float> APModeCueStartSeconds;
    public static ConfigEntry<float> APModeCueCooldown;
    private APAudio _apAudio;

    // Settings
    public static ConfigEntry<float> StickTempThreshold, StickDisengageThreshold;
    public static ConfigEntry<float> DisengageDelay, ReengageDelay;
    public static ConfigEntry<bool> InvertRoll, InvertPitch, StickDisengageEnabled;
    public static ConfigEntry<bool> Conf_InvertTrackRoll, DisableATAPKey;
    public static ConfigEntry<bool> DisableATAPGCAS, DisableATAPGUI, DisableATAPStick;
    public static ConfigEntry<bool> DisableNavAPKey, DisableNavAPStick, EnableNavonWP;
    public static ConfigEntry<bool> KeepSetAltKey, KeepSetAltStick, UnpatchIfBroken;

    // Map
    public static ConfigEntry<bool> UnlockMapPan, UnlockMapZoom, SaveMapPosition, SaveMapZoom;
    // public static ConfigEntry<float> MinimapMinZoom, MinimapMaxZoom;
    public static ConfigEntry<float> MinimapDefaultZoom;
    public static ConfigEntry<bool> EnableMinimapPatches;
    public static ConfigEntry<bool> HideMinimapPanel;
    public static ConfigEntry<bool> DisableMinimapPanelMask;
    public static ConfigEntry<bool> ClampMinimapToScreen;
    public static ConfigEntry<float> MinimapWidth, MinimapHeight;
    public static ConfigEntry<float> MinimapOffsetX, MinimapOffsetY;
    public static ConfigEntry<float> MinimapTerrainOpacity, MinimapGridOpacity;
    public static ConfigEntry<bool> HideHudMarkersUnderMinimap;
    public static ConfigEntry<bool> HideMinimapZeroDot;
    public static ConfigEntry<bool> AutoZoomTarget, AutoZoomMissile;
    public static ConfigEntry<float> AutoZoomMargin, AutoZoomMinScale, AutoZoomMaxScale, AutoZoomSmoothing;
    public static ConfigEntry<float> AutoZoomMissileDelay;

    // Auto Jammer
    public static ConfigEntry<bool> EnableAutoJammer;
    public static ConfigEntry<float> AutoJammerThreshold;
    public static ConfigEntry<bool> AutoJammerRandom;
    public static ConfigEntry<float> AutoJammerMinDelay, AutoJammerMaxDelay;
    public static ConfigEntry<float> AutoJammerReleaseMin, AutoJammerReleaseMax;

    // Controls
    public static ConfigEntry<KeyboardShortcut> MenuKey;
    public static ConfigEntry<KeyboardShortcut> ToggleKey, ToggleFBWKey, ToggleALSKey;
    public static ConfigEntry<KeyboardShortcut> AutoJammerKey, ToggleGCASKey, ClearKey;
    public static ConfigEntry<KeyboardShortcut> UpKey, DownKey, BigUpKey, BigDownKey;
    public static ConfigEntry<KeyboardShortcut> ClimbRateUpKey, ClimbRateDownKey;
    public static ConfigEntry<KeyboardShortcut> BankLeftKey, BankRightKey;
    public static ConfigEntry<KeyboardShortcut> TrackHoldKey, NavHoldKey, LvlChgKey;
    public static ConfigEntry<KeyboardShortcut> SpeedHoldKey, SpeedUpKey, SpeedDownKey;
    public static ConfigEntry<KeyboardShortcut> ToggleMachKey, ToggleABKey;

    public static ConfigEntry<string> MenuRW;
    public static ConfigEntry<string> ToggleRW, ToggleFBWRW, ToggleALSRW;
    public static ConfigEntry<string> AutoJammerRW, ToggleGCASRW, ClearRW;
    public static ConfigEntry<string> UpRW, DownRW, BigUpRW, BigDownRW;
    public static ConfigEntry<string> ClimbRateUpRW, ClimbRateDownRW;
    public static ConfigEntry<string> BankLeftRW, BankRightRW;
    public static ConfigEntry<string> TrackHoldRW, NavHoldRW, LvlChgRW;
    public static ConfigEntry<string> SpeedHoldRW, SpeedUpRW, SpeedDownRW;
    public static ConfigEntry<string> ToggleMachRW, ToggleABRW;

    // Flight Values
    public static ConfigEntry<float> AltStep, BigAltStep, ClimbRateStep, BankStep, SpeedStep, MinAltitude;

    // Limits
    public static ConfigEntry<float> DefaultMaxClimbRate, Conf_VS_MaxAngle, DefaultTrkRollLimit;
    public static ConfigEntry<float> LvlChgCaptureArmDistance;
    public static ConfigEntry<float> LvlChgVsAccelLimit;
    public static ConfigEntry<float> ConfLvlChgCaptureDecelG;
    public static ConfigEntry<float> ConfLvlChgHandoffDistance;
    public static ConfigEntry<float> ConfLvlChgHandoffVS;
    public static ConfigEntry<float> ThrottleMinLimit, ThrottleMaxLimit, MaxRollRate;

    // pid
    public static ConfigEntry<PIDTuning> ConfPidAlt, ConfPidVs, ConfPidPitch;
    public static ConfigEntry<PIDTuning> ConfPidRoll, ConfPidRollRate, ConfPidYaw;
    public static ConfigEntry<PIDTuning> ConfPidTrk, ConfPidSpd, ConfPidLvlChg, ConfPidGcas;

    public static ConfigEntry<GainSchedule> SchedPidPitch;
    public static ConfigEntry<GainSchedule> SchedPidRollRate;
    public static ConfigEntry<GainSchedule> SchedPidVs;
    public static ConfigEntry<GainSchedule> SchedPidSpd;
    public static ConfigEntry<bool> ShowQ;

    // pid logger
    public static ConfigEntry<PIDLogger.StepTarget> StepTestLoop;
    public static ConfigEntry<float> StepTestMagnitude;
    public static ConfigEntry<float> StepTestDuration;
    public static ConfigEntry<KeyboardShortcut> StepTestKey;

    // Auto GCAS
    public static ConfigEntry<bool> EnableGCAS, EnableGCASHelo, EnableGCASTiltwing;
    public static ConfigEntry<float> GcasMaxG, GcasWarnBuffer, GcasAutoBuffer, GcasDeadzone, GcasScanRadius, GcasMinAlt, GcasRollRate;

    // Random
    public static ConfigEntry<bool> RandomEnabled;
    public static ConfigEntry<float> RandomStrength, RandomSpeed;
    public static ConfigEntry<float> Rand_Alt_Inner, Rand_Alt_Outer, Rand_Alt_Scale;
    public static ConfigEntry<float> Rand_VS_Inner, Rand_VS_Outer;
    public static ConfigEntry<float> Rand_PitchSleepMin, Rand_PitchSleepMax;
    public static ConfigEntry<float> Rand_Roll_Inner, Rand_Roll_Outer, Rand_RollRate_Inner, Rand_RollRate_Outer;
    public static ConfigEntry<float> Rand_RollSleepMin, Rand_RollSleepMax;
    public static ConfigEntry<float> Rand_Spd_Inner, Rand_Spd_Outer;
    public static ConfigEntry<float> Rand_Spd_SleepMin, Rand_Spd_SleepMax;
    public static ConfigEntry<float> Rand_Acc_Inner, Rand_Acc_Outer;
    private readonly float _jitterThreshold = 7.0f;
    private readonly GUIContent _measuringContent = new();
    private readonly float _buttonWidth = 40f;

    // controls table
    private readonly string _table =
        "<b>Toggle AP GUI:</b> F8\n" +
        "<b>Toggle Autopilot:</b> = (Equals)\n" +
        "<b>Toggle FBW:</b> Delete key | Singleplayer only\n" +
        "<b>Toggle AJ:</b> / (Slash)\n" +
        "<b>Toggle GCAS:</b> \\ (Backslash)\n" +
        "<b>Toggle ALS:</b> LCtrl + = (Equals) | Autoland\n" +
        "<b>Clear/Reset:</b> ' (Quote) | Roll>Nav>Trk>Roll>Alt>Roll\n\n" +
        "<b>Target Alt Small:</b> Up / Down Arrow | Small adjustment\n" +
        "<b>Target Alt Large:</b> Left / Right Arrow | Large adjustment\n" +
        "<b>Max Climb Rate:</b> PgUp / PgDn | Limit vertical speed\n" +
        "<b>Bank/Track L/R:</b> [ and ] | Adjust roll or track\n" +
        "<b>Track Hold:</b> RShift + { | Hold current track\n" +
        "<b>Nav Hold:</b> RShift + } | Toggle nav mode\n" +
        "<b>Toggle LVL CHG:</b> RShift + ; | Needs altitude and speed hold\n\n" +
        "<b>Toggle Speed Hold:</b> ; (Semicolon) | Matches current speed\n" +
        "<b>Speed Up / Down:</b> LShift / LCtrl | Adjust target speed\n" +
        "<b>Mach/TAS Hold:</b> Home | Switch between Mach/TAS\n" +
        "<b>Toggle AB/Airbrake:</b> End | Toggle Afterburner/Airbrake\n";

    private RectEdge _activeEdge = RectEdge.None;
    private GUIContent _cachedExtraInfoContent;
    private GUIContent _cachedTableContent;

    private string _currentHoverTarget = "";

    private float _dynamicLabelWidth = 60f;
    private bool _firstWindowInit = true;
    private Harmony _harmony;
    private bool _isResizing;
    private bool _isTooltipVisible;
    private string _lastActiveTooltip = "";

    private Vector2 _scrollPos;
    private bool _showMenu;
    private bool _showRegenNotice;
    private Vector2 _stationaryPos;
    private float _stationaryTimer;
    private GUIStyle _styleButton;
    private GUIStyle _styleLabel;
    private GUIStyle _styleReadout;
    private bool _stylesInitialized;

    private GUIStyle _styleWindow;
    private bool _wasShownForThisTarget;
    private Rect _windowRect = new(50, 50, 227, 330);

    [UsedImplicitly]
    private void Awake()
    {
        Instance = this;
        Logger = base.Logger;

        bool wasRegenerated = ConfigBackup.EnsureConfigValid(Guid, Logger, Config);
        if (wasRegenerated)
        {
            _showRegenNotice = true;
            Logger.LogInfo("[ConfigBackup] Config was regenerated from defaults.");
        }

        TomlTypeConverter.AddConverter(typeof(PIDTuning), new TypeConverter
        {
            ConvertToString = static (obj, _) => ((PIDTuning)obj).ToString(),
            ConvertToObject = static (str, _) => PIDTuning.Parse(str)
        });

        TomlTypeConverter.AddConverter(typeof(GainSchedule), new TypeConverter
        {
            ConvertToString = static (obj, _) => ((GainSchedule)obj).ToString(),
            ConvertToObject = static (str, _) => GainSchedule.Parse(str)
        });

        // Visuals
        ColorAPOn = Config.Bind("Visuals - Colors", "1. Color AP On", "#00FF00", "Green");
        ColorInfo = Config.Bind("Visuals - Colors", "2. Color Info", "#ffffff80", "color for override, gcas off");
        ColorGood = Config.Bind("Visuals - Colors", "3. Color Good", "#00FF00", "Green");
        ColorWarn = Config.Bind("Visuals - Colors", "4. Color Warning", "#FFFF00", "Yellow");
        ColorCrit = Config.Bind("Visuals - Colors", "5. Color Critical", "#FF0000", "Red");
        ColorRange = Config.Bind("Visuals - Colors", "6. Range display color", "#00FFFF", "color for range");
        ColorNav = Config.Bind("Visuals - Colors", "7. Navigation Color", "#ff00ffcc", "color for flight path lines.");
        OverlayOffsetX = Config.Bind("Visuals - Layout", "1. Stack Start X", -18f, "HUD Horizontal position");
        OverlayOffsetY = Config.Bind("Visuals - Layout", "2. Stack Start Y", -10f, "HUD Vertical position");
        DisplayUpdateInterval = Config.Bind("Visuals", "HUD overlay update interval", 0.02f, "seconds");
        ShowExtraInfo = Config.Bind("Visuals", "Show Fuel/AP Info", true, "Show extra info on Fuel Gauge");
        ShowFuelOverlay = Config.Bind("Visuals", "Show Fuel Overlay", true, "Draw fuel info text on the HUD.");
        ShowAPOverlay = Config.Bind("Visuals", "Show AP Overlay", true,
            "Draw AP status text on the HUD. Turn off if you want, there's a window now.");
        ShowGCASOff = Config.Bind("Visuals", "Show GCAS state on HUD", false, "Show GCAS- on HUD");
        ShowGCASChevronOff = Config.Bind("Visuals", "Show GCAS chevron while disabled", true,
            "Show chevron while GCAS disabled");
        GCASChevronPlacement = Config.Bind("Visuals", "GCAS chevron placement", GCASChevronPlacementEnum.Hud,
            "GCAS chevron placement (respawn to apply changes to this setting)");
        ShowOverride = Config.Bind("Visuals", "Show Override Delay", true, "Show Override on HUD");
        ShowPlaceholders = Config.Bind("Visuals", "Show Overlay Placeholders", false,
            "Show the A, V, W, when values default/null");
        FuelFormatString = Config.Bind("Visuals", "Fuel time format string", "hh\\:mm",
            "e.g. hh\\:mm\\:ss, hh\\:mm, mm\\:ss, h\\h\\ m\\m\\ s\\s, etc.\nhttps://learn.microsoft.com/en-us/dotnet/standard/base-types/custom-timespan-format-strings");
        AltShowUnit = Config.Bind("Visuals - Units", "1. Show unit for alt", false, "(example) on: 10m, off: 10");
        DistShowUnit = Config.Bind("Visuals - Units", "2. Show unit for dist", true, "(example) on: 10km, off: 10");
        VertSpeedShowUnit = Config.Bind("Visuals - Units", "3. Show unit for vertical speed", false,
            "(example) on: 10m/s, off: 10");
        SpeedShowUnit = Config.Bind("Visuals - Units", "4. Show unit for speed", false,
            "(example) on: 10km/h, off: 10");
        AngleShowUnit = Config.Bind("Visuals - Units", "5. Show unit for angle", false, "on: 10°, off: 10");

        UI_PosX = Config.Bind("Visuals - UI", "1. Window Position X", -1f,
            "-1 = Auto Bottom Right, otherwise pixel value");
        UI_PosY = Config.Bind("Visuals - UI", "2. Window Position Y", -1f,
            "-1 = Auto Bottom Right, otherwise pixel value");
        UI_Width = Config.Bind("Visuals - UI", "3. Window Width", 227f, "Saved Width");
        UI_Height = Config.Bind("Visuals - UI", "4. Window Height", 330f, "Saved Height");

        APSoundEnabled = Config.Bind("Sound", "1. Enable AP Sounds", true,
            "Play autopilot disconnect and mode change sounds.");
        APSoundVolumePercent = Config.Bind("Sound", "2. Volume Percent", 10,
            "AP sound volume");
        APSoundFile = Config.Bind("Sound", "3. Sound File", "ap_disconnect.ogg",
            "Audio file name inside the Audio folder, or absolute path. Use WAV, MP3, or OGG Vorbis.");
        APModeCueStartSeconds = Config.Bind("Sound", "4. Mode Change Start Seconds", 2.0f,
            "Where in the sound file the mode change begins.");
        APModeCueCooldown = Config.Bind("Sound", "5. Mode Change Cooldown", 0.25f,
            "Minimum seconds between mode change sounds.");

        FuelSmoothing = Config.Bind("Calculations", "1. Fuel flow smoothing filter Tf", 1.0f, "Time constant for the second-order signal filter.");
        RangeSmoothing = Config.Bind("Calculations", "2. Range smoothing filter Tf", 1.0f, "Time constant for the second-order signal filter.");
        FuelUpdateInterval = Config.Bind("Calculations", "3. Fuel Update Interval", 1.0f, "Seconds");
        FuelWarnMinutes = Config.Bind("Calculations", "4. Fuel Warning Time", 15, "Minutes");
        FuelCritMinutes = Config.Bind("Calculations", "5. Fuel Critical Time", 5, "Minutes");

        // Settings
        StickTempThreshold = Config.Bind("Settings", "1. Temp disengage Stick Threshold", 0.01f,
            "for AP disengage via manual input");
        ReengageDelay = Config.Bind("Settings", "2. Reengage Delay (temp disengage)", 0.4f,
            "Seconds to wait after stick release before AP resumes control");
        DisengageDelay = Config.Bind("Settings", "3. Disengage Delay", 10f,
            "Seconds of continuous input before AP disengages (0 = off) (uses temp deadzone)");
        StickDisengageEnabled = Config.Bind("Settings", "4. Disengage on Large Input", true,
            "If true, moving the stick past a threshold turns AP OFF entirely.");
        StickDisengageThreshold = Config.Bind("Settings", "5. Large Input Disengage Threshold", 0.8f,
            "Stick input (0.0 to 1.0) required to disengage AP entirely");
        InvertRoll = Config.Bind("Settings", "6. Invert Roll", true, "Flip Roll");
        InvertPitch = Config.Bind("Settings", "7. Invert Pitch", true, "Flip Pitch");
        Conf_InvertTrackRoll =
            Config.Bind("Settings", "8. Invert Bank Direction", true, "Toggle if plane turns wrong way");
        DisableATAPGCAS = Config.Bind("Settings - Misc", "Disable autothrottle with AP (GCAS)", false,
            "Disable autothrottle when AP is disengaged by GCAS");
        DisableATAPGUI = Config.Bind("Settings - Misc", "Disable autothrottle with AP (GUI)", false,
            "Disable autothrottle when AP is disengaged by GUI");
        DisableATAPKey = Config.Bind("Settings - Misc", "Disable autothrottle with AP (key)", false,
            "Disable autothrottle when AP is disengaged by keyboard key");
        DisableATAPStick = Config.Bind("Settings - Misc", "Disable autothrottle with AP (stick)", false,
            "Disable autothrottle when AP is disengaged by stick input");
        DisableNavAPKey = Config.Bind("Settings - Misc", "Disable nav mode with AP (key)", false,
            "Disable nav mode when AP is disengaged by key");
        DisableNavAPStick = Config.Bind("Settings - Misc", "Disable nav mode with AP (stick)", false,
            "Disable nav mode when AP is disengaged by stick input");
        EnableNavonWP = Config.Bind("Settings - Misc", "Enable nav mode on WP creation", false,
            "Whether to enable nav mode on creation of new waypoint");
        KeepSetAltKey = Config.Bind("Settings - Misc", "Keep set altitude when AP engaged (key)", false,
            "AP will use previously set alt instead of current alt when engaged by keyboard key");
        KeepSetAltStick = Config.Bind("Settings - Misc", "Keep set altitude when stick inputs made", true,
            "AP will not reset alt to current alt when stick inputs are made");
        UnpatchIfBroken = Config.Bind("Settings - Misc", "Unpatch on error", true,
            "Unload this mod when it throws an error");

        UnlockMapPan = Config.Bind("Settings - Map", "Unlock Map Pan", true, "Requires restart to apply.");
        UnlockMapZoom = Config.Bind("Settings - Map", "Unlock Map Zoom", true, "Requires restart to apply.");
        SaveMapPosition = Config.Bind("Settings - Map", "Save Map Position", false, "Prevent map from resetting position when reopened.");
        SaveMapZoom = Config.Bind("Settings - Map", "Save Map Zoom", false,
            "Prevent map from resetting zoom when reopened.");
        // MinimapMinZoom = Config.Bind("Settings - Map - Minimap", "Minimap Min Zoom", 0.01f, "Minimum zoom level");
        // MinimapMaxZoom = Config.Bind("Settings - Map - Minimap", "Minimap Max Zoom", 100f, "Maximum zoom level");

        EnableMinimapPatches = Config.Bind("Settings - Map - Minimap", "01. Enable Minimap Patches", false, "Enable the minimap patches, allows you to use the values below. Probably needs a restart to disable.");

        MinimapDefaultZoom = Config.Bind("Settings - Map - Minimap", "02. Minimap Zoom", 0.75f, "Minimap zoom level. Requires a minimap reload after a change, so either enter the pause menu or open and close the map.");

        HideMinimapPanel = Config.Bind("Settings - Map - Minimap", "03. Hide Panel", true, "Hide the dark background behind the minimap.");

        DisableMinimapPanelMask = Config.Bind("Settings - Map - Minimap", "04. Disable Panel Mask", true, "Disable the panel mask so the minimap is not clipped. Probably shouldn't even be an option but whatever.");

        ClampMinimapToScreen = Config.Bind("Settings - Map - Minimap", "05. Clamp to window", true, "Keep the minimap on screen.");

        MinimapWidth = Config.Bind("Settings - Map - Minimap", "06. Width", 640f, "Minimap width in UI units.");

        MinimapHeight = Config.Bind("Settings - Map - Minimap", "07. Height", 2000f, "Minimap height in UI units.");

        MinimapOffsetX = Config.Bind("Settings - Map - Minimap", "08. Offset X", 160f, "Horizontal minimap offset in UI units.");

        MinimapOffsetY = Config.Bind("Settings - Map - Minimap", "09. Offset Y", 200f, "Vertical minimap offset in UI units.");

        MinimapTerrainOpacity = Config.Bind("Settings - Map - Minimap", "10. Terrain Opacity", 1f, "Terrain opacity on the minimap.");

        MinimapGridOpacity = Config.Bind("Settings - Map - Minimap", "11. Grid Opacity", 0f, "Opacity of grid lines and labels on the minimap");

        HideHudMarkersUnderMinimap = Config.Bind("Settings - Map - Minimap", "12. Hide unit markers in the minimap area", true, "Hide unit and building markers while they are inside the minimap area.");

        AutoZoomTarget = Config.Bind("Settings - Map - Minimap", "13. Auto zoom to selected target", false, "Tries to fit the selected target inside the minimap.");

        AutoZoomMissile = Config.Bind("Settings - Map - Minimap", "14. Reset zoom on missile warning", false, "Return to the default minimap zoom while missile warnings are active.");

        AutoZoomMargin = Config.Bind("Settings - Map - Minimap", "15. Auto zoom margin", 0.8f, "Lower values zoom out more.");

        AutoZoomMinScale = Config.Bind("Settings - Map - Minimap", "16. Auto zoom min scale", 0.001f, "Lowest minimap scale the autozoom may use.");

        AutoZoomMaxScale = Config.Bind("Settings - Map - Minimap", "17. Auto zoom max scale", 2f, "Highest minimap scale the autozoom may use.");

        AutoZoomSmoothing = Config.Bind("Settings - Map - Minimap", "18. Auto zoom smoothing", 5f, "Lower is smoother.");

        AutoZoomMissileDelay = Config.Bind("Settings - Map - Minimap", "19. Missile warning zoom reset delay", 1f, "Seconds to keep the default minimap zoom after the last missile warning.");

        HideMinimapZeroDot = Config.Bind("Settings - Map - Minimap", "20. Hide green minimap dot", true, "Hide the forwardRef dot on the minimap.");

        // nav
        NavReachDistance = Config.Bind("Settings - Navigation", "1. Reach Distance", 2500f,
            "Distance in meters to consider a waypoint reached.");
        NavPassedDistance = Config.Bind("Settings - Navigation", "2. Passed Distance", 10000f,
            "Distance in meters after waypoint is behind plane to consider it reached");
        NavCycle = Config.Bind("Settings - Navigation", "3. Cycle wp", true,
            "On: cycles to next wp upon reaching wp, Off: Deletes wp upon reaching wp");

        // Auto Jammer
        EnableAutoJammer = Config.Bind("Auto Jammer", "1. Enable Auto Jammer", true, "Allow the feature");
        AutoJammerThreshold = Config.Bind("Auto Jammer", "3. Energy Threshold", 0.99f, "Fire when energy > this %");
        AutoJammerRandom = Config.Bind("Auto Jammer", "4. Random Delay", false, "Add random delay");
        AutoJammerMinDelay = Config.Bind("Auto Jammer", "5. Delay Min", 0.02f, "Seconds");
        AutoJammerMaxDelay = Config.Bind("Auto Jammer", "6. Delay Max", 0.04f, "Seconds");
        AutoJammerReleaseMin = Config.Bind("Auto Jammer", "7. Release Delay Min", 0.02f, "Seconds");
        AutoJammerReleaseMax = Config.Bind("Auto Jammer", "8. Release Delay Max", 0.04f, "Seconds");

        // Controls
        MenuKey = Config.Bind("Controls", "1. Menu Key", new KeyboardShortcut(KeyCode.F8), "Open the Autopilot Menu");
        ToggleKey = Config.Bind("Controls", "2. Toggle AP Key", new KeyboardShortcut(KeyCode.Equals), "AP On/Off");
        ToggleFBWKey = Config.Bind("Controls", "3. Toggle FBW Key", new KeyboardShortcut(KeyCode.Delete),
            "works in singleplayer");
        AutoJammerKey = Config.Bind("Controls", "4. Auto Jammer Key", new KeyboardShortcut(KeyCode.Slash),
            "Key to toggle jamming");
        ToggleGCASKey = Config.Bind("Controls", "5. Toggle GCAS Key", new KeyboardShortcut(KeyCode.Backslash),
            "Turn Auto-GCAS on/off");
        ToggleALSKey = Config.Bind("Controls", "5.1 Toggle ALS Key",
            new KeyboardShortcut(KeyCode.Equals, KeyCode.LeftControl), "Turn autoland on/off");
        ClearKey = Config.Bind("Controls", "6. clear roll/nav/trk/roll/alt/roll", new KeyboardShortcut(KeyCode.Quote),
            "every press will clear/reset first thing it sees isn't clear from left to right");
        TrackHoldKey = Config.Bind("Controls", "7. Track Hold Key",
            new KeyboardShortcut(KeyCode.LeftBracket, KeyCode.RightShift), "Toggle track hold");
        NavHoldKey = Config.Bind("Controls", "8. Nav Hold Key",
            new KeyboardShortcut(KeyCode.RightBracket, KeyCode.RightShift), "Toggle nav mode");
        LvlChgKey = Config.Bind("Controls", "9. Toggle LVL CHG Key",
            new KeyboardShortcut(KeyCode.Semicolon, KeyCode.RightShift), "Toggle level change");
        UpKey = Config.Bind("Controls - Altitude", "1. Altitude Up (Small)", new KeyboardShortcut(KeyCode.UpArrow),
            "small increase");
        DownKey = Config.Bind("Controls - Altitude", "2. Altitude Down (Small)",
            new KeyboardShortcut(KeyCode.DownArrow), "small decrease");
        BigUpKey = Config.Bind("Controls - Altitude", "3. Altitude Up (Big)", new KeyboardShortcut(KeyCode.LeftArrow),
            "large increase");
        BigDownKey = Config.Bind("Controls - Altitude", "4. Altitude Down (Big)",
            new KeyboardShortcut(KeyCode.RightArrow), "large decrease");
        ClimbRateUpKey = Config.Bind("Controls - Altitude", "5. Climb Rate Increase",
            new KeyboardShortcut(KeyCode.PageUp), "Increase Max VS");
        ClimbRateDownKey = Config.Bind("Controls - Altitude", "6. Climb Rate Decrease",
            new KeyboardShortcut(KeyCode.PageDown), "Decrease Max VS");
        BankLeftKey = Config.Bind("Controls - Bank", "1. Bank Left", new KeyboardShortcut(KeyCode.LeftBracket),
            "Roll/track Left");
        BankRightKey = Config.Bind("Controls - Bank", "2. Bank Right", new KeyboardShortcut(KeyCode.RightBracket),
            "Roll/track right");
        SpeedHoldKey = Config.Bind("Controls - Speed", "1. Speed Hold Toggle", new KeyboardShortcut(KeyCode.Semicolon),
            "speed hold/clear");
        SpeedUpKey = Config.Bind("Controls - Speed", "2. Target Speed Increase",
            new KeyboardShortcut(KeyCode.LeftShift), "Increase target speed");
        SpeedDownKey = Config.Bind("Controls - Speed", "3. Target Speed Decrease",
            new KeyboardShortcut(KeyCode.LeftControl), "Decrease target speed");
        ToggleMachKey = Config.Bind("Controls - Speed", "4. Toggle Mach/TAS", new KeyboardShortcut(KeyCode.Home),
            "Toggle between Mach and TAS hold");
        ToggleABKey = Config.Bind("Controls - Speed", "5. Toggle Afterburner/Airbrake",
            new KeyboardShortcut(KeyCode.End), "Toggle AB/Airbrake limits");

        // Controls (Rewired)
        MenuRW = RewiredConfigManager.BindRW(Config, "Controls (Rewired)", "1. Menu", "Open the Autopilot Menu");
        ToggleRW = RewiredConfigManager.BindRW(Config, "Controls (Rewired)", "2. Toggle AP", "AP On/Off");
        ToggleFBWRW =
            RewiredConfigManager.BindRW(Config, "Controls (Rewired)", "3. Toggle FBW", "works in singleplayer");
        AutoJammerRW = RewiredConfigManager.BindRW(Config, "Controls (Rewired)", "4. Toggle AJ",
            "Toggle auto jamming with jamming pods");
        ToggleGCASRW =
            RewiredConfigManager.BindRW(Config, "Controls (Rewired)", "5. Toggle GCAS", "Turn Auto-GCAS on/off");
        ToggleALSRW =
            RewiredConfigManager.BindRW(Config, "Controls (Rewired)", "5.1 Toggle ALS", "Turn autoland on/off");
        ClearRW = RewiredConfigManager.BindRW(Config, "Controls (Rewired)", "6. clear roll/nav/trk/roll/alt/roll",
            "every use will clear/reset first thing it sees isn't clear from left to right");
        TrackHoldRW = RewiredConfigManager.BindRW(Config, "Controls (Rewired)", "7. Track Hold",
            "Toggle track hold");
        NavHoldRW = RewiredConfigManager.BindRW(Config, "Controls (Rewired)", "8. Nav Hold",
            "Toggle nav mode");
        LvlChgRW = RewiredConfigManager.BindRW(Config, "Controls (Rewired)", "9. Toggle LVL CHG",
            "Toggle level change");
        UpRW = RewiredConfigManager.BindRW(Config, "Controls - Altitude (Rewired)", "1. Altitude Up (Small)",
            "small increase");
        DownRW = RewiredConfigManager.BindRW(Config, "Controls - Altitude (Rewired)", "2. Altitude Down (Small)",
            "small decrease");
        BigUpRW = RewiredConfigManager.BindRW(Config, "Controls - Altitude (Rewired)", "3. Altitude Up (Big)",
            "large increase");
        BigDownRW = RewiredConfigManager.BindRW(Config, "Controls - Altitude (Rewired)", "4. Altitude Down (Big)",
            "large decrease");
        ClimbRateUpRW = RewiredConfigManager.BindRW(Config, "Controls - Altitude (Rewired)", "5. Climb Rate Increase",
            "Increase Max VS");
        ClimbRateDownRW = RewiredConfigManager.BindRW(Config, "Controls - Altitude (Rewired)", "6. Climb Rate Decrease",
            "Decrease Max VS");
        BankLeftRW =
            RewiredConfigManager.BindRW(Config, "Controls - Bank (Rewired)", "1. Bank Left", "Roll/track Left");
        BankRightRW =
            RewiredConfigManager.BindRW(Config, "Controls - Bank (Rewired)", "2. Bank Right", "Roll/track right");
        SpeedHoldRW = RewiredConfigManager.BindRW(Config, "Controls - Speed (Rewired)", "1. Speed Hold Toggle",
            "speed hold/clear");
        SpeedUpRW = RewiredConfigManager.BindRW(Config, "Controls - Speed (Rewired)", "2. Target Speed Increase",
            "Increase target speed");
        SpeedDownRW = RewiredConfigManager.BindRW(Config, "Controls - Speed (Rewired)", "3. Target Speed Decrease",
            "Decrease target speed");
        ToggleMachRW = RewiredConfigManager.BindRW(Config, "Controls - Speed (Rewired)", "4. Toggle Mach/TAS",
            "Toggle between Mach and TAS hold");
        ToggleABRW = RewiredConfigManager.BindRW(Config, "Controls - Speed (Rewired)", "5. Toggle Afterburner/Airbrake",
            "Toggle AB/Airbrake limits");

        // control values
        AltStep = Config.Bind("Controls - Values", "17. Altitude Increment (Small)", 0.1f, "Meters per frame (60fps)");
        BigAltStep = Config.Bind("Controls - Values", "18. Altitude Increment (Big)", 100f, "Meters per frame (60fps)");
        ClimbRateStep = Config.Bind("Controls - Values", "19. Climb Rate Step", 0.5f, "m/s per frame (60fps)");
        BankStep = Config.Bind("Controls - Values", "20. Bank Step", 0.5f, "Degrees per frame (60fps)");
        SpeedStep = Config.Bind("Controls - Values", "21. Speed Step", 1.0f, "m/s per frame (60fps)");
        MinAltitude = Config.Bind("Controls - Values", "22. Minimum Target Altitude", 20f, "Safety floor");

        // Announcements
        const string announceSect = "Announcements";
        AnnouncementsEnabled = Config.Bind(announceSect, "00. Enable HMD announcements", true,
            "Toggle for all HMD mode announcements");
        foreach ((AnnouncementKind kind, string key, string description) in AnnouncementDefs)
        {
            AnnouncementToggles[kind] = Config.Bind(announceSect, key, true, description);
        }

        // Auto GCAS
        EnableGCAS = Config.Bind("Auto GCAS", "01. Enable GCAS on start", false,
            "GCAS off at start if disabled (anything that isn't a helo)");
        EnableGCASHelo = Config.Bind("Auto GCAS", "02. Enable GCAS on start (Helo)", false,
            "If disabled, GCAS starts off for helicopters.");
        EnableGCASTiltwing = Config.Bind("Auto GCAS", "03. Enable GCAS on start (Tiltwing)", false,
            "If disabled, gcas starts off for tiltwings.");
        GcasMaxG = Config.Bind("Auto GCAS", "04. Max G-Pull", 5.0f, "Assumed G-Force capability for calculation");
        GcasWarnBuffer =
            Config.Bind("Auto GCAS", "05. Warning Buffer", 20.0f, "GCAS warning indicator first appearance");
        GcasAutoBuffer = Config.Bind("Auto GCAS", "06. Auto-Pull Buffer", 1.0f, "Safety margin seconds");
        GcasDeadzone = Config.Bind("Auto GCAS", "07. GCAS Deadzone", 0.5f, "GCAS override deadzone (default 0.5 = 50%)");
        GcasScanRadius = Config.Bind("Auto GCAS", "08. Scan Radius", 2.0f, "Width of the spherecast (m)");
        GcasMinAlt = Config.Bind("Auto GCAS", "09. Minimum altitude", 2.0f, "Minimum altitude (m)");
        GcasRollRate = Config.Bind("Auto GCAS", "10. Estimated roll rate", 30.0f, "Estimate of roll rate for GCAS (deg/s)");

        DefaultMaxClimbRate = Config.Bind("Limits", "1. Default Max Climb Rate", 10f, "Startup value");
        Conf_VS_MaxAngle = Config.Bind("Limits", "2. Max Pitch Angle", 85.0f, "angle from horizon limit");
        DefaultTrkRollLimit = Config.Bind("Limits", "3. Default track roll limit", 10.0f,
            "default roll limit when turning in track/nav mode");
        LvlChgCaptureArmDistance = Config.Bind("Limits", "7. LVL CHG Capture Arm Distance", 100f,
            "Minimum distance from target altitude to begin LVL CHG capture");
        LvlChgVsAccelLimit = Config.Bind("Limits", "8. LVL CHG VS Accel Limit", 2.0f,
            "Maximum rate of change of the LVL CHG target vertical speed");
        ThrottleMinLimit = Config.Bind("Limits", "4. Safe Min Throttle", 0.01f,
            "Minimum throttle when limiter is active (prevents Airbrake)");
        ThrottleMaxLimit = Config.Bind("Limits", "5. Safe Max Throttle", 0.89f,
            "Maximum throttle when limiter is active (prevents Afterburner)");
        MaxRollRate = Config.Bind("Limits", "6. Max Roll Rate", 360f,
            "Maximum commanded roll rate in deg/s");

        // PID Loops
        const string pidSect = "PID (Warning: Improper values may cause instability.)";

        Config.Bind(pidSect, "00. Aircraft Overrides", "",
            new ConfigDescription("Individual aircraft tuning", null,
            new ConfigurationManagerAttributes
            {
                CustomDrawer = PidProfileManager.DrawConfigManagerControls
            }));

        ConfPidAlt = PIDTuningBinder.Bind(Config, pidSect, "01. Altitude > VS",
            new PIDTuning(), "Altitude > Vertical Speed");

        ConfPidVs = PIDTuningBinder.Bind(Config, pidSect, "02. VS > Pitch",
            new PIDTuning(), "Vertical Speed > Pitch Angle");

        ConfPidPitch = PIDTuningBinder.Bind(Config, pidSect, "03. Pitch > Stick",
            new PIDTuning(), "Pitch Angle > Stick");

        ConfPidRoll = PIDTuningBinder.Bind(Config, pidSect, "05. Roll > Roll Rate",
            new PIDTuning(), "Roll > Roll rate");

        ConfPidRollRate = PIDTuningBinder.Bind(Config, pidSect, "06. Roll Rate > Stick",
            new PIDTuning(), "Roll rate > Stick");

        ConfPidYaw = PIDTuningBinder.Bind(Config, pidSect, "07. Yaw",
            new PIDTuning(), "Yaw error > Stick");

        ConfPidTrk = PIDTuningBinder.Bind(Config, pidSect, "08. Track > Track Rate",
            new PIDTuning(), "Track Error > Track Rate");

        ConfPidSpd = PIDTuningBinder.Bind(Config, pidSect, "09. Speed > Throttle",
            new PIDTuning(), "Speed Error > Throttle");

        ConfPidGcas = PIDTuningBinder.Bind(Config, pidSect, "10. G-Force > Stick",
            new PIDTuning(), "GCAS G Error > Stick");

        ConfPidLvlChg = PIDTuningBinder.Bind(Config, pidSect, "11. LVL CHG Speed > VS",
            new PIDTuning(), "Speed Error > Target Vertical Speed");

        const string lvlChgSect = "LVL CHG Capture";
        ConfLvlChgCaptureDecelG = Config.Bind(lvlChgSect, "01. Capture Decel (g)", 0.05f,
            "LVL CHG capture flight-path deceleration");
        ConfLvlChgHandoffDistance = Config.Bind(lvlChgSect, "02. Handoff Distance (m)", 2f,
            "Altitude error at which capture hands off to altitude hold");
        ConfLvlChgHandoffVS = Config.Bind(lvlChgSect, "03. Handoff Vertical Speed (m/s)", 0.5f,
            "Vertical speed at which capture hands off to altitude hold");

        const string schedSect = "PID Gain Scheduling (much basic)";
        SchedPidVs = GainScheduleBinder.Bind(Config, schedSect, "01. VS > Pitch Schedule",
            new GainSchedule(),
            "Scales Pitch > Angle PID");

        SchedPidPitch = GainScheduleBinder.Bind(Config, schedSect, "02. Pitch > Stick Schedule",
            new GainSchedule(),
            "Scales VS > Pitch PID");

        SchedPidRollRate = GainScheduleBinder.Bind(Config, schedSect, "03. Roll > Stick Schedule",
            new GainSchedule(),
            "Scales Roll > Stick PID");

        SchedPidSpd = GainScheduleBinder.Bind(Config, schedSect, "04. Speed > Throttle Schedule",
            new GainSchedule(),
            "Scales Speed > Throttle PID");

        ShowQ = Config.Bind(schedSect, "Show Q values", false,
            new ConfigDescription("For viewing current Q values.", null,
            new ConfigurationManagerAttributes { CustomDrawer = GainScheduleDrawer.DrawShowQSetting }));

        // PID logging
        StepTestLoop = Config.Bind("PID logging", "1. Target Loop", PIDLogger.StepTarget.None, "Which loop to run step response on");
        StepTestMagnitude = Config.Bind("PID logging", "2. Step Magnitude", 10.0f, "Amount to step the setpoint by (deg, m/s, etc)");
        StepTestDuration = Config.Bind("PID logging", "3. Record Duration", 5.0f, "How long to record data (seconds)");
        StepTestKey = Config.Bind("PID logging", "4. Start/Stop Key", new KeyboardShortcut(KeyCode.None), "Key to start/stop step logging");

        // Random
        RandomEnabled = Config.Bind("Settings - Random", "01. Random Enabled", false,
            "Add imperfections (needs some work i think)");
        RandomStrength = Config.Bind("Settings - Random", "02. Noise Strength", 0.01f, "Jitter amount");
        RandomSpeed = Config.Bind("Settings - Random", "03. Noise Speed", 1.0f, "Jitter freq");
        Rand_Alt_Inner = Config.Bind("Settings - Random", "04. Alt Tolerance Inner", 0.1f, "Start Sleeping (m)");
        Rand_Alt_Outer = Config.Bind("Settings - Random", "05. Alt Tolerance Outer", 1.0f, "Wake Up (m)");
        Rand_Alt_Scale = Config.Bind("Settings - Random", "06. Alt Scale", 0.01f, "Increase per meter alt");
        Rand_VS_Inner = Config.Bind("Settings - Random", "07. VS Tolerance Inner", 0.01f, "Start Sleeping (m/s)");
        Rand_VS_Outer = Config.Bind("Settings - Random", "08. VS Tolerance Outer", 5.0f, "Wake Up (m/s)");
        Rand_PitchSleepMin = Config.Bind("Settings - Random", "09. Pitch Sleep Min", 2.0f, "Seconds");
        Rand_PitchSleepMax = Config.Bind("Settings - Random", "10. Pitch Sleep Max", 60.0f, "Seconds");
        Rand_Roll_Inner = Config.Bind("Settings - Random", "11. Roll Tolerance Inner", 0.1f, "Start Sleeping (deg)");
        Rand_Roll_Outer = Config.Bind("Settings - Random", "12. Roll Tolerance Outer", 1.0f, "Wake Up (deg)");
        Rand_RollRate_Inner = Config.Bind("Settings - Random", "13. Roll Rate Tolerance Inner", 1.0f,
            "Start Sleeping (deg/s)");
        Rand_RollRate_Outer =
            Config.Bind("Settings - Random", "14. Roll Rate Tolerance Outer", 20.0f, "Wake Up (deg/s)");
        Rand_RollSleepMin = Config.Bind("Settings - Random", "15. Roll Sleep Min", 1.5f, "Seconds");
        Rand_RollSleepMax = Config.Bind("Settings - Random", "16. Roll Sleep Max", 60.0f, "Seconds");
        Rand_Spd_Inner = Config.Bind("Settings - Random", "17. Speed Tolerance Inner", 0.5f,
            "Start Sleeping (m/s error)");
        Rand_Spd_Outer = Config.Bind("Settings - Random", "18. Speed Tolerance Outer", 2.0f, "Wake Up (m/s error)");
        Rand_Spd_SleepMin = Config.Bind("Settings - Random", "19. Speed Sleep Min", 2.0f, "Seconds");
        Rand_Spd_SleepMax = Config.Bind("Settings - Random", "20. Speed Sleep Max", 60.0f, "Seconds");
        Rand_Acc_Inner = Config.Bind("Settings - Random", "21. Accel Tolerance Inner", 0.05f,
            "Start Sleeping (m/s² acceleration)");
        Rand_Acc_Outer = Config.Bind("Settings - Random", "22. Accel Tolerance Outer", 0.5f,
            "Wake Up (m/s² acceleration)");

        ConfigBackup.BindBackupSettings(Config);

        ConfigBackup.WriteSchemaVersion(Config);

        ActivePid.CacheGlobalDefaults();
        ActivePid.LoadGlobalDefaults();
        ActivePid.WriteGlobalDefaultsToConfig();

        _apAudio = new APAudio(gameObject);
        _apAudio.Load();

        _harmony = new Harmony(Guid);
        try
        {
            HudPatch.Reset();
            APData.Reset();
            ControlOverridePatch.Reset();
            HUDVisualsPatch.Reset();
            MinimapLayoutPatch.Reset();
            MinimapTerrainOpacityPatch.Reset();
            MinimapGridOpacityPatch.Reset();

            _harmony.PatchAll();
            SceneManager.sceneUnloaded += OnSceneUnloaded;
            HudPatch.Initialize();
            Logger.LogInfo($"v{Version} loaded.");
        }
        catch (Exception ex)
        {
            Logger.LogError(ex);
            IsBroken = true;
        }
    }

    [UsedImplicitly]
    private void Update()
    {
        try
        {
            if (IsBroken && UnpatchIfBroken.Value)
            {
                Logger.LogWarning("Unloading mod because it broke. You can disable this in Config - Misc.");
                _harmony?.UnpatchSelf();

                SceneManager.sceneUnloaded -= OnSceneUnloaded;

                APData.Reset();
                ControlOverridePatch.Reset();
                HUDVisualsPatch.Reset();
                HudPatch.Reset();
                MinimapLayoutPatch.Reset();
                MinimapTerrainOpacityPatch.Reset();
                MinimapGridOpacityPatch.Reset();
                _apAudio?.Destroy();
                _apAudio = null;

                if (APData.NavVisuals != null)
                {
                    foreach (GameObject obj in APData.NavVisuals)
                    {
                        if (obj != null)
                        {
                            Destroy(obj);
                        }
                    }
                }

                ClearAllStatics();

                _harmony = null;
                Logger = null;
                enabled = false;
            }

            RewiredConfigManager.Update();
            _apAudio?.Update();

            if (APData.PlayerRB != null)
            {
                float rawSpeed = APData.PlayerRB.linearVelocity.magnitude;
                float alpha = 1.0f - Mathf.Exp(-Time.deltaTime * 2.0f);
                APData.SpeedEma = Mathf.Max(Mathf.Lerp(APData.SpeedEma, rawSpeed, alpha), 0.0001f);
            }

            if (CursorManager.GetFlag(CursorFlags.Chat))
            {
                return;
            }

            if (InputHelper.IsDown(MenuRW) || MenuKey.Value.IsDown())
            {
                _showMenu = !_showMenu;
                if (_showMenu)
                {
                    SyncMenuValues();
                }
            }

            if (_showMenu && APData.Enabled)
            {
                bool isAdjusting =
                    InputHelper.IsPressed(UpRW) || UpKey.Value.IsPressed() ||
                    InputHelper.IsPressed(DownRW) || DownKey.Value.IsPressed() ||
                    InputHelper.IsPressed(BigUpRW) || BigUpKey.Value.IsPressed() ||
                    InputHelper.IsPressed(BigDownRW) || BigDownKey.Value.IsPressed() ||
                    InputHelper.IsPressed(ClimbRateUpRW) || ClimbRateUpKey.Value.IsPressed() ||
                    InputHelper.IsPressed(ClimbRateDownRW) || ClimbRateDownKey.Value.IsPressed() ||
                    InputHelper.IsPressed(BankLeftRW) || BankLeftKey.Value.IsPressed() ||
                    InputHelper.IsPressed(BankRightRW) || BankRightKey.Value.IsPressed() ||
                    InputHelper.IsPressed(ClearRW) || ClearKey.Value.IsPressed();

                if (isAdjusting)
                {
                    SyncMenuValues();
                }
            }

            if (InputHelper.IsDown(ToggleRW) || ToggleKey.Value.IsDown())
            {
                APData.Enabled = !APData.Enabled;
                if (!APData.Enabled)
                {
                    APData.LvlChgEnabled = false;

                    if (DisableNavAPKey.Value)
                    {
                        APData.NavEnabled = false;
                    }

                    if (DisableATAPKey.Value)
                    {
                        APData.TargetSpeed = -1f;
                    }
                }
                else if (!KeepSetAltKey.Value)
                {
                    APData.TargetAlt = APData.CurrentAlt;
                }

                Announce(AnnouncementKind.Autopilot, APData.Enabled ? "Autopilot <b>Engaged</b>" : "Autopilot <b>Disengaged</b>");
                SyncMenuValues();
            }

            if (!APData.Enabled)
            {
                APData.LvlChgEnabled = false;
            }

            if (InputHelper.IsDown(TrackHoldRW) || TrackHoldKey.Value.IsDown())
            {
                bool wasNav = APData.NavEnabled;
                APData.NavEnabled = false;

                if (APData.TargetTrack >= 0f && !wasNav)
                {
                    APData.TargetTrack = -1f;
                    APData.TargetRoll = 0f;
                }
                else if (APData.PlayerRB != null && APData.PlayerRB.linearVelocity.sqrMagnitude > 1f)
                {
                    Vector3 flatVel = Vector3.ProjectOnPlane(APData.PlayerRB.linearVelocity, Vector3.up);
                    APData.TargetTrack = Quaternion.LookRotation(flatVel).eulerAngles.y;
                    if (APData.TargetRoll == -999f || APData.TargetRoll == 0f)
                    {
                        APData.TargetRoll = DefaultTrkRollLimit.Value;
                    }
                }

                Announce(AnnouncementKind.TrackHold, APData.TargetTrack >= 0f
                    ? "Track Hold <b>Engaged</b>"
                    : "Track Hold <b>Disengaged</b>");
                SyncMenuValues();
            }

            if (InputHelper.IsDown(NavHoldRW) || NavHoldKey.Value.IsDown())
            {
                APData.NavEnabled = !APData.NavEnabled;
                if (APData.NavEnabled && (APData.TargetRoll == -999f || APData.TargetRoll == 0f))
                {
                    APData.TargetRoll = DefaultTrkRollLimit.Value;
                }

                Announce(AnnouncementKind.Nav, APData.NavEnabled ? "Nav <b>Enabled</b>" : "Nav <b>Disabled</b>");
                SyncMenuValues();
            }

            if (InputHelper.IsDown(LvlChgRW) || LvlChgKey.Value.IsDown())
            {
                ToggleLevelChange();
            }

            if (EnableAutoJammer.Value && (InputHelper.IsDown(AutoJammerRW) || AutoJammerKey.Value.IsDown()))
            {
                APData.AutoJammerActive = !APData.AutoJammerActive;
                Announce(AnnouncementKind.AutoJammer, APData.AutoJammerActive
                    ? "Auto Jammer <b>Enabled</b>"
                    : "Auto Jammer <b>Disabled</b>");
            }

            if (InputHelper.IsDown(ToggleGCASRW) || ToggleGCASKey.Value.IsDown())
            {
                APData.GCASEnabled = !APData.GCASEnabled;
                if (!APData.GCASEnabled)
                {
                    APData.GCASActive = false;
                    APData.GCASWarning = false;
                }

                Announce(AnnouncementKind.Gcas, APData.GCASEnabled ? "GCAS <b>Enabled</b>" : "GCAS <b>Disabled</b>");
            }

            if (InputHelper.IsDown(ToggleALSRW) || ToggleALSKey.Value.IsDown())
            {
                ToggleAutoland();
            }

            if (InputHelper.IsDown(SpeedHoldRW) || SpeedHoldKey.Value.IsDown())
            {
                if (APData.TargetSpeed >= 0)
                {
                    APData.TargetSpeed = -1f;
                    s_bufSpeed = "";
                    Announce(AnnouncementKind.SpeedHold, "Speed Hold <b>Disabled</b>");
                }
                else if (APData.IsOnGround)
                {
                    Announce(AnnouncementKind.SpeedHold, "Speed Hold <b>Unavailable</b>");
                }
                else if (APData.PlayerRB != null && APData.LocalAircraft != null)
                {
                    float currentTAS = APData.LocalAircraft != null
                        ? APData.LocalAircraft.speed
                        : APData.PlayerRB.linearVelocity.magnitude;
                    if (APData.SpeedHoldIsMach)
                    {
                        float currentAlt = APData.LocalAircraft != null ? APData.LocalAircraft.GlobalPosition().y : 0f;
                        float sos = LevelInfo.GetSpeedOfSound(currentAlt);
                        APData.TargetSpeed = currentTAS / sos;
                        s_bufSpeed = APData.TargetSpeed.ToString("F2");
                    }
                    else
                    {
                        APData.TargetSpeed = currentTAS;
                        s_bufSpeed = ModUtils.ConvertSpeed_ToDisplay(currentTAS).ToString("F0");
                    }

                    Announce(AnnouncementKind.SpeedHold, "Speed Hold <b>Enabled</b>");
                }

                SyncMenuValues();
                GUI.FocusControl(null);
            }

            if (APData.TargetSpeed >= 0f && APData.IsOnGround)
            {
                APData.TargetSpeed = -1f;
                s_bufSpeed = "";
                Announce(AnnouncementKind.SpeedHold, "Speed Hold <b>Disabled</b>");
                SyncMenuValues();
            }

            if (APData.TargetSpeed >= 0f)
            {
                bool speedUp = InputHelper.IsPressed(SpeedUpRW) || SpeedUpKey.Value.IsPressed();
                bool speedDown = InputHelper.IsPressed(SpeedDownRW) || SpeedDownKey.Value.IsPressed();
                if (speedUp || speedDown)
                {
                    if (APData.TargetSpeed < 0)
                    {
                        float currentTAS = APData.LocalAircraft != null
                            ? APData.LocalAircraft.speed
                            : APData.PlayerRB.linearVelocity.magnitude;
                        if (APData.SpeedHoldIsMach)
                        {
                            float currentAlt = APData.LocalAircraft != null ? APData.LocalAircraft.GlobalPosition().y : 0f;
                            APData.TargetSpeed = currentTAS / LevelInfo.GetSpeedOfSound(currentAlt);
                        }
                        else
                        {
                            APData.TargetSpeed = currentTAS;
                        }
                    }

                    float step = SpeedStep.Value * 60f * Time.deltaTime;
                    if (APData.SpeedHoldIsMach)
                    {
                        float currentAlt = APData.LocalAircraft != null ? APData.LocalAircraft.GlobalPosition().y : 0f;
                        float sos = LevelInfo.GetSpeedOfSound(currentAlt);
                        step /= Mathf.Max(sos, 1f);
                    }

                    if (speedUp)
                    {
                        APData.TargetSpeed += step;
                    }

                    if (speedDown)
                    {
                        APData.TargetSpeed = Mathf.Max(0, APData.TargetSpeed - step);
                    }

                    SyncMenuValues();
                }
                else if (InputHelper.IsDown(ToggleMachRW) || ToggleMachKey.Value.IsDown())
                {
                    if (float.TryParse(s_bufSpeed, out float val))
                    {
                        float currentAlt = APData.LocalAircraft != null ? APData.LocalAircraft.GlobalPosition().y : 0f;
                        float sos = LevelInfo.GetSpeedOfSound(currentAlt);
                        if (!APData.SpeedHoldIsMach)
                        {
                            float ms = ModUtils.ConvertSpeed_FromDisplay(val);
                            APData.TargetSpeed = Mathf.Max(0, ms / sos);
                        }
                        else
                        {
                            float ms = val * sos;
                            APData.TargetSpeed = Mathf.Max(0, ms);
                        }
                    }

                    APData.SpeedHoldIsMach = !APData.SpeedHoldIsMach;
                    Announce(AnnouncementKind.SpeedReference, APData.SpeedHoldIsMach
                        ? "Speed Reference <b>Mach</b>"
                        : "Speed Reference <b>TAS</b>");
                    SyncMenuValues();
                }

                if (InputHelper.IsDown(ToggleABRW) || ToggleABKey.Value.IsDown())
                {
                    APData.AllowExtremeThrottle = !APData.AllowExtremeThrottle;
                    Announce(AnnouncementKind.Afterburner, APData.AllowExtremeThrottle
                        ? "Afterburner/Airbrake <b>Enabled</b>"
                        : "Afterburner/Airbrake <b>Disabled</b>");
                }
            }

            if (InputHelper.IsDown(ToggleFBWRW) || ToggleFBWKey.Value.IsDown())
            {
                APData.NextMultiplayerCheck = 0f;
                bool wasDisabled = APData.FBWDisabled;
                APData.FBWDisabled = !IsMultiplayer() && !APData.FBWDisabled;

                UpdateFBWState();

                if (APData.FBWDisabled != wasDisabled)
                {
                    AnnounceFBWState(APData.FBWDisabled);
                }
            }

            // no need because plane respawns and the toggle above exists
            // not worth the lag spikes
            // if (APData.FBWDisabled && IsMultiplayer())
            // {
            //     APData.FBWDisabled = false;
            //     UpdateFBWState();
            // }
        }
        catch (Exception ex)
        {
            Logger.LogError($"[Update] Error: {ex}");
            IsBroken = true;
        }
    }

    [UsedImplicitly]
    private void OnDestroy()
    {
        _harmony?.UnpatchSelf();

        SceneManager.sceneUnloaded -= OnSceneUnloaded;

        APData.Reset();
        ControlOverridePatch.Reset();
        HUDVisualsPatch.Reset();
        HudPatch.Reset();
        MapInteractionPatch.Reset();
        MapWaypointPatch.Reset();
        MinimapLayoutPatch.Reset();
        MinimapTerrainOpacityPatch.Reset();
        MinimapGridOpacityPatch.Reset();
        RewiredConfigManager.Reset();
        InputHelper.Reset();
        _apAudio?.Destroy();
        _apAudio = null;
        if (APData.NavVisuals != null)
        {
            foreach (GameObject obj in APData.NavVisuals)
            {
                if (obj != null)
                {
                    Destroy(obj);
                }
            }
        }

        ClearAllStatics();

        Instance = null;
        _harmony = null;
        Logger = null;
    }

    [UsedImplicitly]
    // gui
    private void OnGUI()
    {
        if (_cachedTableContent == null)
        {
            _cachedTableContent = new GUIContent("(Hover for controls)", _table);
            _cachedExtraInfoContent = new GUIContent("(Hover above for some info)\n(Hover here for controls)", _table);
        }

        if (_showRegenNotice)
        {
            float cx = Screen.width / 2f;
            float cy = Screen.height / 3f;
            GUI.ModalWindow(998, new Rect(cx - 200f, cy - 60f, 600f, 140f), _ =>
            {
                GUILayout.Label(
                    "Config was outdated and has been regenerated from defaults.\n" +
                    $"Backup saved to:\n{ConfigBackup.LastBackupPath}");

                if (GUILayout.Button("OK"))
                {
                    _showRegenNotice = false;
                }
            }, $"NOAutopilot {Version}");
        }

        if (!_showMenu)
        {
            return;
        }

        float guiAlpha = !APData.IsConscious ? 0f : Mathf.Clamp01((APData.BloodPressure - 0.2f) / 0.4f);
        if (guiAlpha <= 0f)
        {
            _isResizing = false;
            return;
        }

        if (!_stylesInitialized)
        {
            InitStyles();
        }

        Color oldGuiColor = GUI.color;
        try
        {
            GUI.color = new Color(1, 1, 1, guiAlpha);

            if (_isResizing)
            {
                if (Event.current.type == EventType.MouseUp)
                {
                    _isResizing = false;
                    _activeEdge = RectEdge.None;
                }
                else if (Event.current.type == EventType.MouseDrag)
                {
                    Vector2 delta = Event.current.delta;
                    const float minW = 227f;
                    const float minH = 330f;

                    if (_activeEdge == RectEdge.Right || _activeEdge == RectEdge.TopRight ||
                        _activeEdge == RectEdge.BottomRight)
                    {
                        _windowRect.width = Mathf.Max(minW, _windowRect.width + delta.x);
                    }

                    if (_activeEdge == RectEdge.Bottom || _activeEdge == RectEdge.BottomLeft ||
                        _activeEdge == RectEdge.BottomRight)
                    {
                        _windowRect.height = Mathf.Max(minH, _windowRect.height + delta.y);
                    }

                    if (_activeEdge == RectEdge.Left || _activeEdge == RectEdge.TopLeft ||
                        _activeEdge == RectEdge.BottomLeft)
                    {
                        float oldX = _windowRect.x;
                        _windowRect.x = Mathf.Min(_windowRect.xMax - minW, _windowRect.x + delta.x);
                        _windowRect.width += oldX - _windowRect.x;
                    }

                    if (_activeEdge == RectEdge.Top || _activeEdge == RectEdge.TopLeft ||
                        _activeEdge == RectEdge.TopRight)
                    {
                        float oldY = _windowRect.y;
                        _windowRect.y = Mathf.Min(_windowRect.yMax - minH, _windowRect.y + delta.y);
                        _windowRect.height += oldY - _windowRect.y;
                    }

                    Event.current.Use();
                }
            }

            if (_firstWindowInit)
            {
                float x = UI_PosX.Value;
                float y = UI_PosY.Value;
                float w = Mathf.Max(227f, UI_Width.Value);
                float h = Mathf.Max(330f, UI_Height.Value);

                if (x < 0)
                {
                    x = Screen.width - w - 20;
                }

                if (y < 0)
                {
                    y = Screen.height - h - 50;
                }

                _windowRect = new Rect(x, y, w, h);
                _firstWindowInit = false;
            }

            Vector2 mousePos = Event.current.mousePosition;
            const float thickness = 8f;

            if (Event.current.type == EventType.MouseDown && _showMenu)
            {
                bool withinVertical = mousePos.y >= _windowRect.y - thickness &&
                                      mousePos.y <= _windowRect.yMax + thickness;
                bool withinHorizontal = mousePos.x >= _windowRect.x - thickness &&
                                        mousePos.x <= _windowRect.xMax + thickness;

                bool closeLeft = Mathf.Abs(mousePos.x - _windowRect.x) < thickness && withinVertical;
                bool closeRight = Mathf.Abs(mousePos.x - _windowRect.xMax) < thickness && withinVertical;
                bool closeTop = Mathf.Abs(mousePos.y - _windowRect.y) < thickness && withinHorizontal;
                bool closeBottom = Mathf.Abs(mousePos.y - _windowRect.yMax) < thickness && withinHorizontal;

                if (closeLeft && closeTop)
                {
                    _activeEdge = RectEdge.TopLeft;
                }
                else if (closeRight && closeTop)
                {
                    _activeEdge = RectEdge.TopRight;
                }
                else if (closeLeft && closeBottom)
                {
                    _activeEdge = RectEdge.BottomLeft;
                }
                else if (closeRight && closeBottom)
                {
                    _activeEdge = RectEdge.BottomRight;
                }
                else if (closeLeft)
                {
                    _activeEdge = RectEdge.Left;
                }
                else if (closeRight)
                {
                    _activeEdge = RectEdge.Right;
                }
                else if (closeTop)
                {
                    _activeEdge = RectEdge.Top;
                }
                else if (closeBottom)
                {
                    _activeEdge = RectEdge.Bottom;
                }

                if (_activeEdge != RectEdge.None)
                {
                    _isResizing = true;
                    Event.current.Use();
                }
            }

            if (Event.current.type == EventType.MouseUp && _showMenu)
            {
                if (_windowRect.x != UI_PosX.Value || _windowRect.y != UI_PosY.Value ||
                    _windowRect.width != UI_Width.Value || _windowRect.height != UI_Height.Value)
                {
                    UI_PosX.Value = _windowRect.x;
                    UI_PosY.Value = _windowRect.y;
                    UI_Width.Value = _windowRect.width;
                    UI_Height.Value = _windowRect.height;
                }

                _isResizing = false;
                _activeEdge = RectEdge.None;
            }

            _windowRect.width = Mathf.Min(_windowRect.width, Screen.width);
            _windowRect.height = Mathf.Min(_windowRect.height, Screen.height);

            GUI.depth = 0;
            _windowRect = GUI.Window(999, _windowRect, DrawAPWindow, "Autopilot controls", _styleWindow);

            float clampedX = Mathf.Clamp(_windowRect.x, 0, Screen.width - _windowRect.width);
            float clampedY = Mathf.Clamp(_windowRect.y, 0, Screen.height - _windowRect.height);

            if (clampedX != _windowRect.x || clampedY != _windowRect.y)
            {
                _windowRect.x = clampedX;
                _windowRect.y = clampedY;
            }

            GUI.depth = -1;
            DrawCustomTooltip();
        }
        catch (Exception ex)
        {
            Logger.LogError($"[OnGUI] Error: {ex}");
            IsBroken = true;
        }
        finally
        {
            GUI.color = oldGuiColor;
        }
    }

    private void InitStyles()
    {
        _styleWindow = new GUIStyle(GUI.skin.window);

        _styleLabel = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperLeft, richText = true };

        _styleReadout = new GUIStyle(GUI.skin.box)
        {
            alignment = TextAnchor.UpperLeft,
            richText = true,
            padding = new RectOffset(3, 3, 3, 3)
        };

        _styleButton = new GUIStyle(GUI.skin.button);

        _stylesInitialized = true;
    }

    public static void SyncMenuValues()
    {
        s_bufAlt = APData.TargetAlt > 0
            ? ModUtils.ConvertAlt_ToDisplay(APData.TargetAlt).ToString("F0")
            : "";

        s_bufClimb = APData.CurrentMaxClimbRate > 0
            ? ModUtils.ConvertVS_ToDisplay(APData.CurrentMaxClimbRate).ToString("F0")
            : DefaultMaxClimbRate.Value.ToString(CultureInfo.CurrentCulture);

        s_bufRoll = APData.TargetRoll != -999f ? APData.TargetRoll.ToString("F0") : "";

        s_bufSpeed = APData.TargetSpeed < 0
            ? ""
            : APData.SpeedHoldIsMach
            ? APData.TargetSpeed.ToString("F2")
            : ModUtils.ConvertSpeed_ToDisplay(APData.TargetSpeed).ToString("F0");

        s_bufTrack = APData.TargetTrack >= 0 ? APData.TargetTrack.ToString("F0") : "";
    }

    // gui
    private void DrawAPWindow(int windowID)
    {
        GUI.DragWindow(new Rect(0, 0, 10000, 25));

        if (!APData.PlayerRB || !APData.LocalAircraft || !APData.LocalPilot)
        {
            GUILayout.Label("No player aircraft.");
            return;
        }

        _scrollPos = GUILayout.BeginScrollView(_scrollPos, false, false, GUIStyle.none, GUIStyle.none,
            GUILayout.Height(_windowRect.height - 30));

        GUILayout.BeginVertical();

        float currentVS = APData.PlayerRB.linearVelocity.y;

        float currentAlt = APData.LocalAircraft.GlobalPosition().y;
        float sos = LevelInfo.GetSpeedOfSound(currentAlt);
        float currentSpeed = APData.PlayerRB.linearVelocity.magnitude;

        float currentTrack = 0f;
        if (APData.PlayerRB.linearVelocity.sqrMagnitude > 1f)
        {
            Vector3 flatVel = Vector3.ProjectOnPlane(APData.PlayerRB.linearVelocity, Vector3.up);
            currentTrack = Quaternion.LookRotation(flatVel).eulerAngles.y;
        }

        string sAlt = ModUtils.ProcessGameString(UnitConverter.AltitudeReading(APData.CurrentAlt), true);
        string sVS = ModUtils.ProcessGameString(UnitConverter.ClimbRateReading(currentVS), true);
        string sRoll = $"{APData.CurrentRoll:F0}°";

        string sSpd;
        if (APData.SpeedHoldIsMach)
        {
            float currentMach = currentSpeed / Mathf.Max(sos, 1f);
            sSpd = $"M{currentMach:F2}";
        }
        else
        {
            sSpd = ModUtils.ProcessGameString(UnitConverter.SpeedReading(currentSpeed), true);
        }

        string sTrk = $"{currentTrack:F0}°";

        _measuringContent.text = sAlt;
        float wAlt = _styleLabel.CalcSize(_measuringContent).x;
        _measuringContent.text = sVS;
        float wVS = _styleLabel.CalcSize(_measuringContent).x;
        _measuringContent.text = sRoll;
        float wRoll = _styleLabel.CalcSize(_measuringContent).x;
        _measuringContent.text = sSpd;
        float wSpd = _styleLabel.CalcSize(_measuringContent).x;
        _measuringContent.text = sTrk;
        float wTrk = _styleLabel.CalcSize(_measuringContent).x;

        float targetWidth = Mathf.Max(wAlt, wVS, wRoll, wSpd, wTrk) + 6;
        _dynamicLabelWidth = Mathf.Lerp(_dynamicLabelWidth, targetWidth, 0.15f);

        // altitude
        GUILayout.BeginHorizontal();
        GUI.color = APData.Enabled && APData.TargetAlt > 0 ? Color.green : Color.white;
        if (GUILayout.Button(new GUIContent($"{sAlt}", "Current altitude\nGreen if alt AP on\nClick to copy"),
                _styleReadout, GUILayout.Width(_dynamicLabelWidth)))
        {
            s_bufAlt = ModUtils.ConvertAlt_ToDisplay(APData.CurrentAlt).ToString("F0");
        }

        GUI.color = Color.white;
        s_bufAlt = GUILayout.TextField(s_bufAlt);
        GUI.Label(GUILayoutUtility.GetLastRect(), new GUIContent("", "Target altitude"));

        GUI.backgroundColor = APData.LvlChgEnabled ? Color.green : Color.white;
        if (GUILayout.Button(new GUIContent("LC", "Toggle level change\n applies the target altitude\nrequires target altitude and speed"),
                _styleButton, GUILayout.Width(_buttonWidth)))
        {
            APData.TargetAlt = float.TryParse(s_bufAlt, out float alt)
                ? ModUtils.ConvertAlt_FromDisplay(alt)
                : -1f;
            ToggleLevelChange();
            SyncMenuValues();
            GUI.FocusControl(null);
        }

        GUI.backgroundColor = Color.white;
        if (GUILayout.Button(new GUIContent("CLR", "disable alt hold"), _styleButton, GUILayout.Width(_buttonWidth)))
        {
            APData.TargetAlt = -1f;
            s_bufAlt = "";
            GUI.FocusControl(null);
        }

        GUILayout.EndHorizontal();

        // vertical speed
        GUILayout.BeginHorizontal();
        bool isDefaultVS = Mathf.Abs(APData.CurrentMaxClimbRate - DefaultMaxClimbRate.Value) < 0.1f;
        GUI.color = isDefaultVS ? Color.white : Color.cyan;
        if (GUILayout.Button(new GUIContent($"{sVS}", "Current climb/descent rate\nCyan if not default\nClick to copy"),
                _styleReadout, GUILayout.Width(_dynamicLabelWidth)))
        {
            s_bufClimb = ModUtils.ConvertVS_ToDisplay(Mathf.Abs(currentVS)).ToString("F0");
        }

        GUI.color = Color.white;
        s_bufClimb = GUILayout.TextField(s_bufClimb);
        GUI.Label(GUILayoutUtility.GetLastRect(), new GUIContent("", "Max vertical speed"));

        if (GUILayout.Button(new GUIContent("RST", "Reset to default"), _styleButton, GUILayout.Width(_buttonWidth)))
        {
            APData.CurrentMaxClimbRate = DefaultMaxClimbRate.Value;
            s_bufClimb = ModUtils.ConvertVS_ToDisplay(APData.CurrentMaxClimbRate).ToString("F0");
            GUI.FocusControl(null);
        }

        GUILayout.EndHorizontal();

        // bank angle
        GUILayout.BeginHorizontal();
        GUI.color = APData.NavEnabled && APData.Enabled
            ? Color.cyan
            : APData.Enabled && APData.TargetRoll != -999f
                ? Color.green : Color.white;

        if (GUILayout.Button(
                new GUIContent($"{sRoll}",
                    "Current bank angle\nCyan if Nav mode on\nGreen if roll AP on\nClick to copy"), _styleReadout,
                GUILayout.Width(_dynamicLabelWidth)))
        {
            s_bufRoll = APData.NavEnabled || APData.TargetTrack >= 0
                ? Mathf.Abs(APData.CurrentRoll).ToString("F0")
                : APData.CurrentRoll.ToString("F0");
        }

        GUI.color = Color.white;
        s_bufRoll = GUILayout.TextField(s_bufRoll);
        GUI.Label(GUILayoutUtility.GetLastRect(), new GUIContent("", "Target/limit bank angle"));

        if (GUILayout.Button(new GUIContent("CLR", "disable roll hold"), _styleButton, GUILayout.Width(_buttonWidth)))
        {
            APData.TargetRoll = -999f;
            s_bufRoll = "";
            GUI.FocusControl(null);
        }

        GUILayout.EndHorizontal();

        // speed
        GUILayout.BeginHorizontal();
        GUI.color = APData.TargetSpeed >= 0 ? Color.green : Color.white;
        if (GUILayout.Button(new GUIContent($"{sSpd}", "Current speed\nGreen if autothrottle on\nClick to copy"),
                _styleReadout, GUILayout.Width(_dynamicLabelWidth)))
        {
            if (APData.SpeedHoldIsMach)
            {
                float currentMach = currentSpeed / Mathf.Max(sos, 1f);
                s_bufSpeed = currentMach.ToString("F2");
            }
            else
            {
                s_bufSpeed = ModUtils.ConvertSpeed_ToDisplay(currentSpeed).ToString("F0");
            }
        }

        GUI.color = Color.white;
        s_bufSpeed = GUILayout.TextField(s_bufSpeed);
        GUI.Label(GUILayoutUtility.GetLastRect(), new GUIContent("", "Target speed"));

        // mach hold button
        string machText = APData.SpeedHoldIsMach ? "M" : "Spd";
        if (GUILayout.Button(new GUIContent(machText, "Mach Hold / TAS Hold"), _styleButton,
                GUILayout.Width(_buttonWidth)))
        {
            if (float.TryParse(s_bufSpeed, out float val))
            {
                if (!APData.SpeedHoldIsMach)
                {
                    float ms = ModUtils.ConvertSpeed_FromDisplay(val);
                    float mach = Mathf.Max(0, ms / sos);
                    s_bufSpeed = mach.ToString("F2");
                    if (APData.TargetSpeed >= 0)
                    {
                        APData.TargetSpeed = mach;
                    }
                }
                else
                {
                    float ms = Mathf.Max(0, val * sos);
                    float display = ModUtils.ConvertSpeed_ToDisplay(ms);
                    s_bufSpeed = display.ToString("F0");
                    if (APData.TargetSpeed >= 0)
                    {
                        APData.TargetSpeed = ms;
                    }
                }
            }

            APData.SpeedHoldIsMach = !APData.SpeedHoldIsMach;
            Announce(AnnouncementKind.SpeedReference, APData.SpeedHoldIsMach
                ? "Speed Reference <b>Mach</b>"
                : "Speed Reference <b>TAS</b>");
            GUI.FocusControl(null);
        }

        Color oldCol = GUI.backgroundColor;
        if (APData.AllowExtremeThrottle)
        {
            GUI.backgroundColor = Color.red;
        }

        string limitText = APData.AllowExtremeThrottle ? "AB1" : "AB0";
        if (GUILayout.Button(new GUIContent(limitText, "Toggle afterburner/airbrake"), _styleButton,
                GUILayout.Width(_buttonWidth)))
        {
            APData.AllowExtremeThrottle = !APData.AllowExtremeThrottle;
            Announce(AnnouncementKind.Afterburner, APData.AllowExtremeThrottle
                        ? "Afterburner/Airbrake <b>Enabled</b>"
                        : "Afterburner/Airbrake <b>Disabled</b>");
            GUI.FocusControl(null);
        }

        GUI.backgroundColor = oldCol;
        GUILayout.EndHorizontal();

        // track
        GUILayout.BeginHorizontal();
        GUI.color = APData.NavEnabled && APData.Enabled
            ? Color.cyan
            : APData.Enabled && APData.TargetTrack >= 0
                ? Color.green : Color.white;

        if (GUILayout.Button(
                new GUIContent($"{sTrk}", "Current track\nCyan if Nav mode on\nGreen if Track AP on\nClick to copy"),
                _styleReadout, GUILayout.Width(_dynamicLabelWidth)))
        {
            s_bufTrack = currentTrack.ToString("F0");
        }

        GUI.color = Color.white;
        if (APData.NavEnabled && APData.TargetTrack >= 0)
        {
            s_bufTrack = APData.TargetTrack.ToString("F0");
        }

        s_bufTrack = GUILayout.TextField(s_bufTrack);
        GUI.Label(GUILayoutUtility.GetLastRect(), new GUIContent("", "Target track"));
        if (GUILayout.Button(new GUIContent("CLR", "Disable track hold/nav"), _styleButton,
                GUILayout.Width(_buttonWidth)))
        {
            APData.TargetTrack = -1f;
            s_bufTrack = "";
            APData.NavEnabled = false;
            APData.TargetRoll = 0;
            s_bufRoll = "0";
            GUI.FocusControl(null);
        }

        GUILayout.EndHorizontal();

        // set values
        GUILayout.BeginHorizontal();
        if (GUILayout.Button(new GUIContent("Apply", "Applies typed values"), _styleButton))
        {
            APData.TargetAlt = float.TryParse(s_bufAlt, out float a)
                ? ModUtils.ConvertAlt_FromDisplay(a) : -1f;

            if (float.TryParse(s_bufClimb, out float c))
            {
                APData.CurrentMaxClimbRate = Mathf.Max(0.5f, ModUtils.ConvertVS_FromDisplay(c));
            }

            float applySpeed = float.TryParse(s_bufSpeed, out float s)
                ? APData.SpeedHoldIsMach
                    ? s : ModUtils.ConvertSpeed_FromDisplay(s)
                : -1f;
            APData.TargetSpeed = APData.IsOnGround ? -1f : applySpeed;

            APData.TargetTrack = float.TryParse(s_bufTrack, out float trk) ? trk : -1f;

            if (float.TryParse(s_bufRoll, out float r))
            {
                APData.TargetRoll = (APData.NavEnabled || APData.TargetTrack >= 0) &&
                                    APData.TargetRoll == 0
                    ? DefaultTrkRollLimit.Value : r;
            }
            else if (APData.TargetTrack >= 0f || APData.NavEnabled)
            {
                APData.TargetRoll = DefaultTrkRollLimit.Value;
                s_bufRoll = APData.TargetRoll.ToString("F0");
            }
            else
            {
                APData.TargetRoll = -999f;
                s_bufRoll = "";
            }

            bool wasEnabled = APData.Enabled;
            APData.Enabled = true;
            APData.UseSetValues = true;
            if (!wasEnabled)
            {
                Announce(AnnouncementKind.Autopilot, "Autopilot <b>Engaged</b>");
            }

            SyncMenuValues();
            GUI.FocusControl(null);
        }

        // engage/disengage
        GUI.backgroundColor = APData.Enabled ? Color.green : Color.red;
        if (GUILayout.Button(new GUIContent(APData.Enabled ? "Disengage" : "Engage", "toggle AP"), _styleButton))
        {
            APData.Enabled = !APData.Enabled;
            if (APData.Enabled)
            {
                if (string.IsNullOrEmpty(s_bufAlt))
                {
                    APData.TargetAlt = APData.CurrentAlt;
                    s_bufAlt = ModUtils.ConvertAlt_ToDisplay(APData.TargetAlt).ToString("F0");
                }

                if (string.IsNullOrEmpty(s_bufTrack) && string.IsNullOrEmpty(s_bufRoll))
                {
                    if (APData.NavEnabled || APData.TargetTrack >= 0)
                    {
                        APData.TargetRoll = DefaultTrkRollLimit.Value;
                        s_bufRoll = APData.TargetRoll.ToString("F0");
                    }
                    else
                    {
                        APData.TargetRoll = 0f;
                        s_bufRoll = "0";
                    }
                }

                SyncMenuValues();
                APData.UseSetValues = true;
            }
            else if (DisableATAPGUI.Value)
            {
                APData.TargetSpeed = -1f;
                SyncMenuValues();
            }

            Announce(AnnouncementKind.Autopilot, APData.Enabled ? "Autopilot <b>Engaged</b>" : "Autopilot <b>Disengaged</b>");
            GUI.FocusControl(null);
        }

        GUI.backgroundColor = Color.white;
        GUILayout.EndHorizontal();

        // auto jam/gcas
        GUILayout.BeginHorizontal();
        GUI.backgroundColor = APData.AutoJammerActive ? Color.green : Color.white;
        string ajText = APData.AutoJammerActive ? "AJ" : "AJ-";
        if (GUILayout.Button(new GUIContent(ajText, "Toggle Auto Jammer"), _styleButton))
        {
            APData.AutoJammerActive = !APData.AutoJammerActive;
            Announce(AnnouncementKind.AutoJammer, APData.AutoJammerActive
                ? "Auto Jammer <b>Enabled</b>"
                : "Auto Jammer <b>Disabled</b>");
            GUI.FocusControl(null);
        }

        GUI.backgroundColor = APData.GCASEnabled ? Color.green : Color.white;
        string gcasText = APData.GCASEnabled ? "GCAS" : "GCAS-";
        if (GUILayout.Button(new GUIContent(gcasText, "Toggle Auto-GCAS"), _styleButton))
        {
            APData.GCASEnabled = !APData.GCASEnabled;
            if (!APData.GCASEnabled)
            {
                APData.GCASActive = false;
            }

            Announce(AnnouncementKind.Gcas, APData.GCASEnabled ? "GCAS <b>Enabled</b>" : "GCAS <b>Disabled</b>");
            GUI.FocusControl(null);
        }

        GUI.backgroundColor = APData.ALSActive ? Color.green : Color.white;
        if (GUILayout.Button(new GUIContent(APData.ALSActive ? "ALS" : "ALS-", "autoland"), _styleButton))
        {
            ToggleAutoland();
            GUI.FocusControl(null);
        }

        GUI.backgroundColor = Color.white;
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        bool newSavePos = GUILayout.Toggle(APData.SaveMapPosition,
    new GUIContent("LP", "Keep map position when reopening."));
        if (newSavePos != APData.SaveMapPosition)
        {
            APData.SaveMapPosition = newSavePos;
            if (!newSavePos)
            {
                APData.MapPositionStored = false;
            }
        }

        bool newSaveZoom = GUILayout.Toggle(APData.SaveMapZoom,
            new GUIContent("LZ", "Keep map zoom when reopening."));
        if (newSaveZoom != APData.SaveMapZoom)
        {
            APData.SaveMapZoom = newSaveZoom;
            SaveMapZoom.Value = newSaveZoom;
            if (!newSaveZoom)
            {
                APData.MapZoomStored = false;
            }
        }

        if (GUILayout.Button(new GUIContent("Center", "Pan to the center of the map"), _styleButton))
        {
            DynamicMap map = SceneSingleton<DynamicMap>.i;
            if (map != null)
            {
                Vector2 stationary = map.stationaryOffset;
                map.positionOffset = -stationary;
                map.followingCamera = false;
            }

            GUI.FocusControl(null);
        }

        if (GUILayout.Button(new GUIContent("Aircraft", "Pan map to your aircraft"), _styleButton))
        {
            DynamicMap map = SceneSingleton<DynamicMap>.i;
            if (map != null)
            {
                map.positionOffset = Vector2.zero;
                map.CenterMap();
            }

            GUI.FocusControl(null);
        }

        GUILayout.EndHorizontal();

        // nav
        GUILayout.BeginHorizontal();
        bool newNavState =
            GUILayout.Toggle(APData.NavEnabled, new GUIContent("Nav mode", "switch for waypoint ap mode."));
        if (newNavState != APData.NavEnabled)
        {
            APData.NavEnabled = newNavState;
            if (APData.NavEnabled && (APData.TargetRoll == -999f || APData.TargetRoll == 0f))
            {
                APData.TargetRoll = DefaultTrkRollLimit.Value;
            }

            SyncMenuValues();
        }

        NavCycle.Value = GUILayout.Toggle(NavCycle.Value,
            new GUIContent("Cycle wp", "On: cycles to next wp upon reaching wp, Off: Deletes upon reaching wp"));
        GUILayout.EndHorizontal();

        GUILayout.BeginHorizontal();
        // Nav waypoint list
        if (APData.NavQueue.Count > 0)
        {
            Vector3 playerPos = APData.PlayerRB != null
                ? APData.PlayerRB.position.ToGlobalPosition().AsVector3()
                : Vector3.zero;
            float distNext = Vector2.Distance(new Vector2(playerPos.x, playerPos.z),
                new Vector2(APData.NavQueue[0].x, APData.NavQueue[0].z));

            // next wp row
            string nextDistStr =
                ModUtils.ProcessGameString(UnitConverter.DistanceReading(distNext), DistShowUnit.Value);
            GUILayout.Label(new GUIContent($"Next: {nextDistStr}", "Distance to next wp"), _styleLabel);

            float etaNext = distNext / APData.SpeedEma;
            string sEtaNext = etaNext > 3599
                ? TimeSpan.FromSeconds(etaNext).ToString(@"h\:mm\:ss")
                : TimeSpan.FromSeconds(etaNext).ToString(@"mm\:ss");
            GUILayout.Label($" ETA: {sEtaNext}", _styleLabel);

            GUILayout.EndHorizontal();

            // total row
            GUILayout.BeginHorizontal();
            if (APData.NavQueue.Count > 1)
            {
                float distTotal = distNext;
                for (int i = 0; i < APData.NavQueue.Count - 1; i++)
                {
                    distTotal += Vector3.Distance(APData.NavQueue[i], APData.NavQueue[i + 1]);
                }

                string totalDistStr =
                    ModUtils.ProcessGameString(UnitConverter.DistanceReading(distTotal), DistShowUnit.Value);
                GUILayout.Label(new GUIContent($"Total: {totalDistStr}", "Total distance of flight plan"), _styleLabel);

                float etaTotal = distTotal / APData.SpeedEma;
                string sEtaTotal = etaTotal > 3599
                    ? TimeSpan.FromSeconds(etaTotal).ToString(@"h\:mm\:ss")
                    : TimeSpan.FromSeconds(etaTotal).ToString(@"mm\:ss");
                GUILayout.Label($" ETA: {sEtaTotal}", _styleLabel);
            }

            GUILayout.EndHorizontal();
            // nav control row
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(new GUIContent("Skip wp", "delete next point"), _styleButton))
            {
                APData.NavQueue.RemoveAt(0);
                if (APData.NavQueue.Count == 0)
                {
                    APData.NavEnabled = false;
                }

                RefreshNavVisuals();
            }

            if (GUILayout.Button(new GUIContent("Undo wp", "delete last point"), _styleButton))
            {
                if (APData.NavQueue.Count > 0)
                {
                    APData.NavQueue.RemoveAt(APData.NavQueue.Count - 1);
                    if (APData.NavQueue.Count == 0)
                    {
                        APData.NavEnabled = false;
                    }

                    RefreshNavVisuals();
                }
            }

            if (GUILayout.Button(new GUIContent("Clear all", "delete all points. (much self explanatory)"),
                    _styleButton))
            {
                APData.NavQueue.Clear();
                APData.NavEnabled = false;
                RefreshNavVisuals();
            }

            GUILayout.EndHorizontal();
            GUILayout.Label(_cachedTableContent, _styleLabel);
        }
        else
        {
            // display massive tooltips??
            GUILayout.EndHorizontal();
            GUILayout.Label(
                new GUIContent("RMB the map to set wp.\nShift+RMB for multiple.",
                    "Here, RMB means Right Mouse Button click.\nShift + RMB means Shift key + Right Mouse Button.\nThis will only work on the map screen.\nIf nothing is happening after you drew a hundred lines on screen,\nthen you may have just forgotten to engage the autopilot with the equals key/set values button/engage button\n(tbh the original text was probably self explanatory)\n\nAlso if you see the last waypoint hovering around, just ignore it for now, afaik it's only a cosmetic defect.\n\nOh also, the tooltip logic is inspired by Firefox.\nIf you hover over something for some time on gui, it will show tooltip.\nIf you then your mouse away from the position you held your mouse in,\nthe tooltip will disappear and won't reappear until your mouse leaves the item."),
                _styleLabel);

            GUILayout.Label(_cachedExtraInfoContent, _styleLabel);
        }

        GUILayout.EndVertical();

        GUILayout.EndScrollView();

        if (Event.current.type == EventType.Repaint && !string.IsNullOrEmpty(GUI.tooltip))
        {
            _lastActiveTooltip = GUI.tooltip;
        }
    }

    private void DrawCustomTooltip()
    {
        if (Event.current.type != EventType.Repaint)
        {
            return;
        }

        string tooltipUnderMouse = _lastActiveTooltip;

        if (!_windowRect.Contains(Event.current.mousePosition))
        {
            tooltipUnderMouse = "";
        }

        Vector2 mousePos = Event.current.mousePosition;
        float now = Time.realtimeSinceStartup;

        if (tooltipUnderMouse != _currentHoverTarget)
        {
            _currentHoverTarget = tooltipUnderMouse;
            _stationaryPos = mousePos;
            _stationaryTimer = now;
            _isTooltipVisible = false;
            _wasShownForThisTarget = false;
        }

        float distFromStart = Vector2.Distance(mousePos, _stationaryPos);
        if (distFromStart > _jitterThreshold)
        {
            if (!_isTooltipVisible)
            {
                _stationaryPos = mousePos;
                _stationaryTimer = now;
            }
            else
            {
                _isTooltipVisible = false;
                _wasShownForThisTarget = true;
            }
        }

        if (!string.IsNullOrEmpty(_currentHoverTarget) && !_wasShownForThisTarget && !_isTooltipVisible)
        {
            if (now - _stationaryTimer >= 0.4f)
            {
                _isTooltipVisible = true;
            }
        }

        if (_isTooltipVisible && !string.IsNullOrEmpty(_currentHoverTarget))
        {
            GUIContent content = new(_currentHoverTarget);
            GUIStyle style = GUI.skin.box;
            Vector2 size = style.CalcSize(content);

            Rect tooltipRect = new(_stationaryPos.x + 12, _stationaryPos.y + 12, size.x, size.y);

            if (tooltipRect.xMax > Screen.width)
            {
                tooltipRect.x = _stationaryPos.x - size.x - 5;
            }

            if (tooltipRect.yMax > Screen.height)
            {
                tooltipRect.y = _stationaryPos.y - size.y - 5;
            }

            GUI.Box(tooltipRect, content, style);
        }

        if (Event.current.type == EventType.Repaint)
        {
            _lastActiveTooltip = "";
        }
    }

    public static void RefreshNavVisuals()
    {
        try
        {
            foreach (GameObject obj in APData.NavVisuals)
            {
                if (obj != null)
                {
                    Destroy(obj);
                }
            }

            APData.NavVisuals.Clear();

            DynamicMap map = SceneSingleton<DynamicMap>.i;
            if (APData.NavQueue.Count == 0 ||
                map == null ||
                map.mapImage == null ||
                APData.PlayerRB == null)
            {
                return;
            }

            float factor = 900f / map.mapDimension;
            float zoom = map.mapImage.transform.localScale.x;
            Color navCol = ModUtils.GetColor(ColorNav.Value, Color.cyan);

            Vector3 pPosG = APData.PlayerRB.position.ToGlobalPosition().AsVector3();
            Vector3 lastPoint = new(pPosG.x * factor, pPosG.z * factor, 0f);

            void DrawLine(Vector3 start, Vector3 end, string name, bool isLoop = false)
            {
                GameObject line = Instantiate(map.mapWaypointVector, map.mapImage.transform);
                line.name = name;

                line.transform.localPosition = end;

                float angle = (-Mathf.Atan2(end.x - start.x, end.y - start.y) * Mathf.Rad2Deg) + 180f;

                line.transform.localEulerAngles = new Vector3(0, 0, angle);

                line.transform.localScale = new Vector3(4f / zoom, Vector3.Distance(start, end), 4f / zoom);

                if (line.TryGetComponent(out Image img))
                {
                    img.color = isLoop ? new Color(navCol.r, navCol.g, navCol.b, navCol.a * 0.4f) : navCol;
                }

                APData.NavVisuals.Add(line);
            }

            for (int i = 0; i < APData.NavQueue.Count; i++)
            {
                Vector3 currentMap = new(APData.NavQueue[i].x * factor, APData.NavQueue[i].z * factor, 0f);

                if (i == APData.NavQueue.Count - 1)
                {
                    GameObject marker = Instantiate(map.mapWaypoint, map.mapImage.transform);
                    marker.name = "AP_NavMarker";
                    marker.transform.localPosition = currentMap;
                    marker.transform.localScale = Vector3.one * (1f / zoom);
                    if (marker.TryGetComponent(out Image mImg))
                    {
                        mImg.color = navCol;
                    }

                    APData.NavVisuals.Add(marker);
                }

                DrawLine(lastPoint, currentMap, i == 0 ? "AP_NavLine_Player" : "AP_NavLine");
                lastPoint = currentMap;
            }

            if (!NavCycle.Value || APData.NavQueue.Count <= 1)
            {
                return;
            }

            Vector3 firstMap = new(APData.NavQueue[0].x * factor, APData.NavQueue[0].z * factor, 0f);
            DrawLine(lastPoint, firstMap, "AP_NavLine_Loop", true);
        }
        catch (Exception ex)
        {
            Logger.LogError($"[RefreshNavVisuals] Error: {ex}");
            IsBroken = true;
        }
    }

    public static void CleanUpFBW()
    {
        if (!APData.FBWDisabled)
        {
            return;
        }

        APData.FBWDisabled = false;
        UpdateFBWState();
    }

    public static void UpdateFBWState()
    {
        if (APData.LocalAircraft == null)
        {
            return;
        }

        bool shouldDisable = APData.FBWDisabled;
        if (APData.IsMultiplayerCached)
        {
            shouldDisable = false;
            APData.FBWDisabled = false;
        }

        try
        {
            ControlsFilter filterObj = APData.LocalAircraft.controlsFilter;
            if (filterObj == null)
            {
                return;
            }

            (bool, float[]) tupleResult = filterObj.GetFlyByWireParameters();
            float[] currentTuning = tupleResult.Item2;
            filterObj.SetFlyByWireParameters(!shouldDisable, currentTuning);
        }
        catch (Exception ex)
        {
            Logger.LogError($"[UpdateFBWState] Error: {ex.Message}");
            IsBroken = true;
        }
    }

    public static void Announce(AnnouncementKind kind, string text)
    {
        if (AnnouncementsEnabled != null && !AnnouncementsEnabled.Value)
        {
            return;
        }

        if (AnnouncementToggles.TryGetValue(kind, out ConfigEntry<bool> toggle) && !toggle.Value)
        {
            return;
        }

        try
        {
            AircraftActionsReport report = SceneSingleton<AircraftActionsReport>.i;
            if (report != null)
            {
                report.ReportText(text, 1f);
            }
        }
        catch (Exception ex)
        {
            Logger.LogWarning($"[Announce] Error: {ex.Message}");
        }
    }

    private static void ToggleLevelChange()
    {
        float altError = Mathf.Abs(APData.TargetAlt - APData.CurrentAlt);
        bool ready = APData.Enabled && APData.TargetAlt > 0f && APData.TargetSpeed >= 0f &&
                     !APData.GCASActive && !APData.ALSActive &&
                     altError > LvlChgCaptureArmDistance.Value;

        if (ready)
        {
            APData.LvlChgEnabled = !APData.LvlChgEnabled;
            Announce(AnnouncementKind.LevelChange, APData.LvlChgEnabled
                ? "Level Change <b>Enabled</b>"
                : "Level Change <b>Disabled</b>");
            return;
        }

        APData.LvlChgEnabled = false;
        Announce(AnnouncementKind.LevelChange, APData.TargetAlt > 0f && APData.TargetSpeed >= 0f &&
                 altError <= LvlChgCaptureArmDistance.Value
            ? "LC Altitude Reached"
            : "LC: Needs Altitude and Speed Target");
    }

    private static void AnnounceFBWState(bool fbwDisabled)
    {
        Announce(AnnouncementKind.Fbw, fbwDisabled ? "FBW <b>Disabled</b>" : "FBW <b>Enabled</b>");
    }

    private static void ToggleAutoland()
    {
        if (APData.ALSActive)
        {
            APData.ALSActive = false;
            APData.ALSStatusText = "";

            Pilot localPilot = APData.LocalPilot;
            if (localPilot != null)
            {
                localPilot.SwitchState(localPilot.playerState);
            }

            Announce(AnnouncementKind.Autoland, "Autoland <b>Disengaged</b>");
            return;
        }

        if (StartAutoland())
        {
            Announce(AnnouncementKind.Autoland, "Autoland <b>Engaged</b>");
        }
        else
        {
            Announce(AnnouncementKind.Autoland, "Autoland <b>Unavailable</b>");
        }
    }

    private static bool StartAutoland()
    {
        APData.ALSActive = false;
        Pilot pilot = APData.LocalPilot;
        Aircraft aircraft = APData.LocalAircraft;

        if (pilot == null || aircraft == null)
        {
            APData.ALSStatusText = "ALS: NO PILOT";
            return false;
        }

        FactionHQ hq = aircraft.NetworkHQ;

        if (hq == null || hq.GetAirbases().Any() != true)
        {
            APData.ALSStatusText = "ALS: NO AIRBASE";
            return false;
        }

        if (pilot.pilotType == Pilot.PilotType.Plane)
        {
            pilot.AILandingState ??= new AIPilotLandingState();

            pilot.SwitchState(pilot.AILandingState);
        }
        else if (pilot.pilotType == Pilot.PilotType.Helo)
        {
            pilot.AIHeloLandingState ??= new AIHeloLandingState();
            pilot.SwitchState(pilot.AIHeloLandingState);
        }
        else
        {
            APData.ALSStatusText = "ALS: UNSUPPORTED AIRCRAFT";
            return false;
        }

        APData.ALSStatusText = "ALS: SEARCH";
        APData.ALSActive = true;
        return true;
    }

    private void OnSceneUnloaded(Scene scene)
    {
        try
        {
            APData.Reset();
            HudPatch.Reset();
            ControlOverridePatch.Reset();
            HUDVisualsPatch.Reset();
            MinimapLayoutPatch.Reset();
            MinimapTerrainOpacityPatch.Reset();
            MinimapGridOpacityPatch.Reset();
            RewiredConfigManager.Reset();
            InputHelper.Reset();
            CleanUpFBW();
        }
        catch (Exception ex)
        {
            Logger.LogError($"[OnSceneUnloaded] Error: {ex}");
            IsBroken = true;
        }
    }

    public static bool IsMultiplayer()
    {
        if (Time.time < APData.NextMultiplayerCheck)
        {
            return APData.IsMultiplayerCached;
        }

        APData.NextMultiplayerCheck = Time.time + 2.0f;

        try
        {
            NetworkServer serverInstance = FindFirstObjectByType<NetworkServer>();
            if (serverInstance != null)
            {
                bool isServerActive = serverInstance.Active;
                if (isServerActive)
                {
                    if (serverInstance.AllPlayers is { } players &&
                        players.Count > 1)
                    {
                        APData.IsMultiplayerCached = true;
                        return true;
                    }
                }
            }

            NetworkClient clientInstance = FindFirstObjectByType<NetworkClient>();
            if (clientInstance != null)
            {
                bool isClientActive = clientInstance.Active;
                bool isHost = clientInstance.IsHost;

                if (isClientActive && !isHost)
                {
                    APData.IsMultiplayerCached = true;
                    return true;
                }
            }
        }
        catch (Exception ex)
        {
            Logger.LogError($"[IsMultiplayer] Error: {ex}");
            IsBroken = true;
        }

        APData.IsMultiplayerCached = false;
        return false;
    }

    private void ClearAllStatics()
    {
        Assembly assembly = Assembly.GetExecutingAssembly();

        foreach (Type type in assembly.GetTypes())
        {
            FieldInfo[] fields = type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);

            foreach (FieldInfo field in fields)
            {
                if (field.IsLiteral || field.IsInitOnly)
                {
                    continue;
                }

                try
                {
                    object defaultValue =
                        field.FieldType.IsValueType ? Activator.CreateInstance(field.FieldType) : null;
                    field.SetValue(null, defaultValue);
                }
                catch
                {
                    // ignored
                }
            }
        }
    }

    private enum RectEdge { None, Top, Bottom, Left, Right, TopLeft, TopRight, BottomLeft, BottomRight }
}
