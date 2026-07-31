using System;
using System.Reflection;
using HarmonyLib;
using Pigeon.Movement;
using UnityEngine;

internal static class ThirdPersonCamera
{
    private static FieldInfo thirdPersonModeField;
    private static FieldInfo orbitDistanceField;
    private static FieldInfo enableThirdPersonTimeField;
    private static FieldInfo minOrbitDistanceField;
    private static FieldInfo maxOrbitDistanceField;
    private static FieldInfo wasThirdPersonEnabledWithHudField;
    private static FieldInfo isAimingField;
    private static PropertyInfo allowFirstPersonRenderingProp;
    private static bool allowFirstPersonRenderingResolved;
    private static bool fieldsResolved;

    public static float AppliedOrbitDistance { get; set; } = 3.25f;

    public static void OnConfigReloaded()
    {
        AppliedOrbitDistance = Mathf.Clamp(
            ConfigManager.OrbitDistance.Value,
            ConfigManager.MinOrbitDistance.Value,
            ConfigManager.MaxOrbitDistance.Value);

        if (ThirdPersonController.IsGameplayThirdPersonActive)
            ApplyOrbitSettings(PlayerLook.Instance);
    }

    public static void ResetOrbitDistance()
    {
        AppliedOrbitDistance = ConfigManager.OrbitDistance.Value;
    }

    public static void ApplyOrbitSettings(PlayerLook look)
    {
        if (look == null) return;

        ResolveFields();

        if (orbitDistanceField != null) orbitDistanceField.SetValue(look, AppliedOrbitDistance);

        if (minOrbitDistanceField != null)
            minOrbitDistanceField.SetValue(look, ConfigManager.MinOrbitDistance.Value);

        if (maxOrbitDistanceField != null)
            maxOrbitDistanceField.SetValue(look, ConfigManager.MaxOrbitDistance.Value);

        if (ConfigManager.ScrollToZoom.Value && orbitDistanceField != null)
            try
            {
                AppliedOrbitDistance = (float)orbitDistanceField.GetValue(look);
            }
            catch
            {
            }
        else if (orbitDistanceField != null) orbitDistanceField.SetValue(look, AppliedOrbitDistance);
    }

    public static void ApplyShoulderOffset(PlayerLook look)
    {
        var x = ConfigManager.ShoulderOffset.Value;
        var y = ConfigManager.ShoulderHeightOffset.Value;
        if (Mathf.Approximately(x, 0f) && Mathf.Approximately(y, 0f)) return;

        var cam = look.transform;
        cam.position += cam.right * x + cam.up * y;
    }

    public static void MarkThirdPersonEnabled(PlayerLook look)
    {
        ResolveFields();

        if (enableThirdPersonTimeField != null) enableThirdPersonTimeField.SetValue(look, Time.time);

        if (wasThirdPersonEnabledWithHudField != null)
            wasThirdPersonEnabledWithHudField.SetValue(look, ConfigManager.HideHudInThirdPerson.Value);
    }

    public static bool IsPlayerAiming(PlayerLook look)
    {
        ResolveFields();

        if (isAimingField != null)
            try
            {
                if ((bool)isAimingField.GetValue(look)) return true;
            }
            catch
            {
            }

        try
        {
            return PlayerInput.Controls.Player.Aim.IsPressed();
        }
        catch
        {
            return false;
        }
    }

    public static bool GetThirdPersonMode(PlayerLook look)
    {
        if (look == null) return false;

        ResolveFields();

        if (thirdPersonModeField == null)
            thirdPersonModeField = AccessTools.Field(typeof(PlayerLook), "thirdPersonMode");

        try
        {
            return thirdPersonModeField != null && (bool)thirdPersonModeField.GetValue(look);
        }
        catch
        {
            return look.IsInThirdPerson;
        }
    }

    public static void SetThirdPersonMode(PlayerLook look, bool value)
    {
        ResolveFields();

        if (thirdPersonModeField == null)
            thirdPersonModeField = AccessTools.Field(typeof(PlayerLook), "thirdPersonMode");

        thirdPersonModeField?.SetValue(look, value);
    }

    public static void SetAllowFirstPersonRendering(bool allow)
    {
        if (!allowFirstPersonRenderingResolved)
        {
            allowFirstPersonRenderingResolved = true;
            try
            {
                var type = AccessTools.TypeByName("UnityEngine.Rendering.Universal.UniversalRenderer")
                           ?? AccessTools.TypeByName("UniversalRenderer");
                if (type != null)
                    allowFirstPersonRenderingProp = AccessTools.Property(type, "AllowFirstPersonRendering");

                if (allowFirstPersonRenderingProp == null)
                    ThirdPersonModePlugin.Log.LogWarning(
                        "UniversalRenderer.AllowFirstPersonRendering not found; FP arms may still render in TP.");
            }
            catch (Exception ex)
            {
                ThirdPersonModePlugin.Log.LogWarning($"Failed resolving AllowFirstPersonRendering: {ex.Message}");
            }
        }

        try
        {
            allowFirstPersonRenderingProp?.SetValue(null, allow);
        }
        catch (Exception ex)
        {
            ThirdPersonModePlugin.Log.LogWarning($"Could not set AllowFirstPersonRendering: {ex.Message}");
        }
    }

    private static void ResolveFields()
    {
        if (fieldsResolved) return;

        var lookType = typeof(PlayerLook);
        thirdPersonModeField = AccessTools.Field(lookType, "thirdPersonMode");
        orbitDistanceField = AccessTools.Field(lookType, "orbitDistance");
        enableThirdPersonTimeField = AccessTools.Field(lookType, "enableThirdPersonTime");
        minOrbitDistanceField = AccessTools.Field(lookType, "minOrbitDistance");
        maxOrbitDistanceField = AccessTools.Field(lookType, "maxOrbitDistance");
        wasThirdPersonEnabledWithHudField = AccessTools.Field(lookType, "wasThirdPersonEnabledWithHUD");
        isAimingField = AccessTools.Field(lookType, "isAiming");

        fieldsResolved = thirdPersonModeField != null && orbitDistanceField != null;
        if (!fieldsResolved)
            ThirdPersonModePlugin.Log.LogError(
                "Failed to resolve PlayerLook third-person fields. TP mode will not work.");
    }
}