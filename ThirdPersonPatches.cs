using HarmonyLib;
using Pigeon.Movement;

[HarmonyPatch]
internal static class ThirdPersonPatches
{
    [HarmonyPrefix]
    [HarmonyPatch(typeof(PlayerLook), nameof(PlayerLook.DisableThirdPerson))]
    private static bool DisableThirdPerson_Prefix(PlayerLook __instance)
    {
        if (ThirdPersonController.AllowVanillaDisable) return true;

        if (ThirdPersonController.IsGameplayThirdPersonActive || ThirdPersonController.WantGameplayThirdPerson)
            if (ThirdPersonCamera.GetThirdPersonMode(__instance))
                return false;

        return true;
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(PlayerLook), nameof(PlayerLook.EnableThirdPerson))]
    private static void EnableThirdPerson_Postfix(PlayerLook __instance, bool enableThirdPerson, bool disableHUD)
    {
        if (!ThirdPersonController.WantGameplayThirdPerson) return;

        var player = Player.LocalPlayer;
        if (player == null) return;

        try
        {
            if (player.MovementControlLocks > 0) player.MovementControlLocks--;

            if (player.GearLocks > 0) player.GearLocks--;

            if (player.InteractionLocks > 0) player.InteractionLocks--;

            player.LockFiring(false);
        }
        catch
        {
        }

        ThirdPersonController.Instance?.OnConfigReloaded();
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(PlayerLook), "LateUpdate")]
    private static void PlayerLook_LateUpdate_Postfix(PlayerLook __instance)
    {
        if (!ThirdPersonController.IsGameplayThirdPersonActive) return;

        var t = Traverse.Create(__instance);
        t.Field("minOrbitDistance").SetValue(ConfigManager.MinOrbitDistance.Value);
        t.Field("maxOrbitDistance").SetValue(ConfigManager.MaxOrbitDistance.Value);

        if (!ConfigManager.ScrollToZoom.Value)
            t.Field("orbitDistance").SetValue(ConfigManager.OrbitDistance.Value);
    }
}