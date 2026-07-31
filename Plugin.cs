using System;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;

[BepInPlugin(PluginGUID, PluginName, PluginVersion)]
[MycoMod(null, ModFlags.IsClientSide)]
public class ThirdPersonModePlugin : BaseUnityPlugin
{
    public const string PluginGUID = "sparroh.thirdpersonmode";
    public const string PluginName = "ThirdPersonMode";
    public const string PluginVersion = "1.0.1";

    internal static ManualLogSource Log;
    internal static Harmony Harmony;

    private void Awake()
    {
        Log = Logger;

        ConfigManager.Initialize(Config, Log);

        Harmony = new Harmony(PluginGUID);
        try
        {
            Harmony.PatchAll(typeof(ThirdPersonPatches));
            Log.LogInfo($"{PluginName} v{PluginVersion} loaded.");
        }
        catch (Exception ex)
        {
            Log.LogError($"Failed to apply Harmony patches: {ex}");
        }

        gameObject.AddComponent<ThirdPersonController>();
    }

    private void Update()
    {
        ConfigManager.Tick();
    }

    private void OnDestroy()
    {
        ConfigManager.Dispose();
        Harmony?.UnpatchSelf();
    }
}