using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

internal static class ThirdPersonReflection
{
    private static FieldInfo gunModelField;
    private static FieldInfo magModelField;
    private static FieldInfo mag1ModelField;
    private static FieldInfo isGunHeldField;
    private static FieldInfo thirdPersonDataField;
    private static FieldInfo thirdPersonScaleField;
    private static FieldInfo throwableModelField;
    private static bool fieldsResolved;

    public static void Resolve()
    {
        if (fieldsResolved) return;

        fieldsResolved = true;
        var gunType = typeof(Gun);
        gunModelField = AccessTools.Field(gunType, "gunModel");
        magModelField = AccessTools.Field(gunType, "magModel");
        mag1ModelField = AccessTools.Field(gunType, "mag1Model");
        isGunHeldField = AccessTools.Field(gunType, "isGunHeld");
        thirdPersonDataField = AccessTools.Field(gunType, "thirdPersonData");
        thirdPersonScaleField = AccessTools.Field(gunType, "thirdPersonScaleMultiplier");
        throwableModelField = AccessTools.Field(typeof(Throwable), "gunModel");

        if (gunModelField == null)
            ThirdPersonModePlugin.Log.LogWarning("Gun.gunModel field not found — TP gear attachment disabled.");
    }

    public static Transform GetGunModel(Gun gun)
    {
        Resolve();
        try
        {
            return gunModelField?.GetValue(gun) as Transform;
        }
        catch
        {
            return null;
        }
    }

    public static Transform GetMagModel(Gun gun)
    {
        Resolve();
        try
        {
            return magModelField?.GetValue(gun) as Transform;
        }
        catch
        {
            return null;
        }
    }

    public static Transform GetMag1Model(Gun gun)
    {
        Resolve();
        try
        {
            return mag1ModelField?.GetValue(gun) as Transform;
        }
        catch
        {
            return null;
        }
    }

    public static bool IsGunHeld(Gun gun)
    {
        Resolve();
        try
        {
            if (isGunHeldField != null) return (bool)isGunHeldField.GetValue(gun);
        }
        catch
        {
        }

        return true;
    }

    public static Transform GetThrowableModel(Throwable throwable)
    {
        Resolve();
        try
        {
            return throwableModelField?.GetValue(throwable) as Transform;
        }
        catch
        {
            return null;
        }
    }

    public static void GetThirdPersonPose(Gun gun, Character character, out Vector3 pos, out Quaternion rot,
        out float scaleMul)
    {
        pos = Vector3.zero;
        rot = Quaternion.identity;
        scaleMul = 1f;

        Resolve();

        try
        {
            if (thirdPersonScaleField != null) scaleMul = (float)thirdPersonScaleField.GetValue(gun);
        }
        catch
        {
            scaleMul = 1f;
        }

        try
        {
            if (thirdPersonDataField == null || character == null) return;

            var data = thirdPersonDataField.GetValue(gun) as Array;
            if (data == null || data.Length == 0) return;

            var index = character.Index;
            if (index < 0 || index >= data.Length) index = 0;

            var entry = data.GetValue(index);
            if (entry == null) return;

            var t = entry.GetType();
            var posF = AccessTools.Field(t, "position");
            var rotF = AccessTools.Field(t, "rotation");
            if (posF != null) pos = (Vector3)posF.GetValue(entry);

            if (rotF != null)
            {
                rot = (Quaternion)rotF.GetValue(entry);
                if (rot.x == 0f && rot.y == 0f && rot.z == 0f && rot.w == 0f) rot = Quaternion.identity;
            }
        }
        catch (Exception ex)
        {
            ThirdPersonModePlugin.Log.LogWarning($"Could not read gun thirdPersonData: {ex.Message}");
        }
    }

    public static object GetThirdPersonDataEntry(Gun gun, Character character)
    {
        Resolve();
        try
        {
            var data = thirdPersonDataField?.GetValue(gun) as Array;
            if (data == null || data.Length == 0) return null;

            var index = character != null ? character.Index : 0;
            if (index < 0 || index >= data.Length) index = 0;

            return data.GetValue(index);
        }
        catch
        {
            return null;
        }
    }

    public static ThirdPersonGearAnimationSet GetAnimationSet(Gun gun, Character character)
    {
        try
        {
            var entry = GetThirdPersonDataEntry(gun, character);
            if (entry == null) return null;

            var setField = AccessTools.Field(entry.GetType(), "animationSet");
            return setField?.GetValue(entry) as ThirdPersonGearAnimationSet;
        }
        catch
        {
            return null;
        }
    }
}