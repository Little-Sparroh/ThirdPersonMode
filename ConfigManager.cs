using System;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using UnityEngine;
using UnityEngine.InputSystem;

public static class ConfigManager
{
    private const float DebounceSeconds = 0.25f;

    private static ConfigFile config;
    private static ManualLogSource logger;
    private static FileSystemWatcher configWatcher;
    private static volatile bool reloadPending;
    private static float lastReloadTime;
    public static ConfigEntry<Key> ToggleKey { get; private set; }
    public static ConfigEntry<float> OrbitDistance { get; private set; }
    public static ConfigEntry<float> ShoulderOffset { get; private set; }
    public static ConfigEntry<float> ShoulderHeightOffset { get; private set; }
    public static ConfigEntry<bool> HideHudInThirdPerson { get; private set; }
    public static ConfigEntry<bool> AdsReturnsToFirstPerson { get; private set; }
    public static ConfigEntry<bool> StartInThirdPerson { get; private set; }
    public static ConfigEntry<bool> ScrollToZoom { get; private set; }
    public static ConfigEntry<float> MinOrbitDistance { get; private set; }
    public static ConfigEntry<float> MaxOrbitDistance { get; private set; }
    public static ConfigEntry<float> CrouchBodyOffset { get; private set; }

    public static void Initialize(ConfigFile configFile, ManualLogSource log)
    {
        config = configFile;
        logger = log;

        ToggleKey = config.Bind(
            "General",
            "ToggleKey",
            Key.Digit0,
            "Key used to toggle gameplay third-person mode. Uses Unity Input System key names (e.g. Digit0, V, F5).");

        OrbitDistance = config.Bind(
            "Camera",
            "OrbitDistance",
            3.25f,
            new ConfigDescription("Default camera distance behind the player.",
                new AcceptableValueRange<float>(1.5f, 8f)));

        MinOrbitDistance = config.Bind(
            "Camera",
            "MinOrbitDistance",
            1.5f,
            new ConfigDescription("Minimum scroll-zoom distance.", new AcceptableValueRange<float>(0.75f, 5f)));

        MaxOrbitDistance = config.Bind(
            "Camera",
            "MaxOrbitDistance",
            5.5f,
            new ConfigDescription("Maximum scroll-zoom distance.", new AcceptableValueRange<float>(2f, 12f)));

        ShoulderOffset = config.Bind(
            "Camera",
            "ShoulderOffset",
            0.9f,
            new ConfigDescription(
                "Over-the-shoulder horizontal offset (positive = right shoulder). Higher values clear the body from the crosshair.",
                new AcceptableValueRange<float>(-2f, 2f)));

        ShoulderHeightOffset = config.Bind(
            "Camera",
            "ShoulderHeightOffset",
            1f,
            new ConfigDescription("Extra camera height while in third person.",
                new AcceptableValueRange<float>(-1f, 2f)));

        ScrollToZoom = config.Bind(
            "Camera",
            "ScrollToZoom",
            true,
            "Allow mouse wheel to change orbit distance while in third person.");

        HideHudInThirdPerson = config.Bind(
            "Gameplay",
            "HideHudInThirdPerson",
            false,
            "Hide the main HUD while gameplay third-person is active.");

        AdsReturnsToFirstPerson = config.Bind(
            "Gameplay",
            "AdsReturnsToFirstPerson",
            true,
            "Temporarily switch back to first person while aiming (ADS), then restore third person when you stop aiming.");

        StartInThirdPerson = config.Bind(
            "Gameplay",
            "StartInThirdPerson",
            false,
            "Automatically enter third person when the local player spawns.");

        CrouchBodyOffset = config.Bind(
            "Camera",
            "CrouchBodyOffset",
            -0.55f,
            new ConfigDescription(
                "Extra world-space Y applied to the third-person body while crouching (negative lowers the model so feet stay planted).",
                new AcceptableValueRange<float>(-1.5f, 0.5f)));

        config.SettingChanged += OnSettingChanged;

        try
        {
            SetupFileWatcher();
        }
        catch (Exception ex)
        {
            logger.LogError($"Error setting up config file watcher: {ex.Message}");
        }
    }


    public static void Tick()
    {
        if (!reloadPending)
            return;

        if (Time.unscaledTime - lastReloadTime < DebounceSeconds)
            return;

        reloadPending = false;
        lastReloadTime = Time.unscaledTime;

        try
        {
            config.Reload();
            logger.LogInfo("Config reloaded from disk.");
            NotifyConfigReloaded();
        }
        catch (Exception ex)
        {
            logger.LogError($"Error reloading config: {ex.Message}");
        }
    }

    public static void Dispose()
    {
        if (config != null)
            config.SettingChanged -= OnSettingChanged;

        if (configWatcher != null)
        {
            configWatcher.EnableRaisingEvents = false;
            configWatcher.Changed -= OnConfigFileChanged;
            configWatcher.Created -= OnConfigFileChanged;
            configWatcher.Renamed -= OnConfigFileChanged;
            configWatcher.Dispose();
            configWatcher = null;
        }
    }

    private static void SetupFileWatcher()
    {
        configWatcher = new FileSystemWatcher(Paths.ConfigPath, $"{ThirdPersonModePlugin.PluginGUID}.cfg");
        configWatcher.NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName;
        configWatcher.Changed += OnConfigFileChanged;
        configWatcher.Created += OnConfigFileChanged;
        configWatcher.Renamed += OnConfigFileChanged;
        configWatcher.EnableRaisingEvents = true;
    }

    private static void OnConfigFileChanged(object sender, FileSystemEventArgs e)
    {
        reloadPending = true;
    }

    private static void OnSettingChanged(object sender, EventArgs e)
    {
        NotifyConfigReloaded();
    }

    private static void NotifyConfigReloaded()
    {
        ThirdPersonController.Instance?.OnConfigReloaded();
    }
}