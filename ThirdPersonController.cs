using System;
using Pigeon.Movement;
using UnityEngine;
using UnityEngine.InputSystem;

public sealed class ThirdPersonController : MonoBehaviour
{
    internal static bool AllowVanillaDisable;

    private readonly ThirdPersonActions actions = new();
    private readonly ThirdPersonGearAttachment gearAttachment = new();
    private readonly ThirdPersonLocomotion locomotion = new();

    private bool adsForcedFirstPerson;
    private bool startInTpPending;

    public static ThirdPersonController Instance { get; private set; }

    public static bool WantGameplayThirdPerson { get; private set; }

    public static bool IsGameplayThirdPersonActive { get; private set; }

    private void Awake()
    {
        Instance = this;
        DontDestroyOnLoad(gameObject);
        gearAttachment.Actions = actions;

        locomotion.ShouldBlockLocomotion = () => actions.BlocksLocomotion;
        startInTpPending = ConfigManager.StartInThirdPerson.Value;
        ThirdPersonCamera.ResetOrbitDistance();
    }

    private void Update()
    {
        if (!TryGetLocalContext(out var player, out var look))
        {
            if (IsGameplayThirdPersonActive || WantGameplayThirdPerson) ForceExit();

            return;
        }

        if (!player.IsAlive || look.IsSpectating)
        {
            if (WantGameplayThirdPerson || IsGameplayThirdPersonActive) ExitGameplayThirdPerson(look, player, false);

            return;
        }

        if (startInTpPending)
        {
            startInTpPending = false;
            EnterGameplayThirdPerson(look, player);
        }

        if (WasTogglePressed())
        {
            if (WantGameplayThirdPerson)
            {
                WantGameplayThirdPerson = false;
                ExitGameplayThirdPerson(look, player, true);
            }
            else
            {
                EnterGameplayThirdPerson(look, player);
            }
        }

        if (!WantGameplayThirdPerson) return;

        var ads = ConfigManager.AdsReturnsToFirstPerson.Value && ThirdPersonCamera.IsPlayerAiming(look);
        if (ads)
        {
            if (!adsForcedFirstPerson)
            {
                adsForcedFirstPerson = true;
                SuspendForAds(look, player);
            }

            return;
        }

        if (adsForcedFirstPerson)
        {
            adsForcedFirstPerson = false;
            ResumeFromAds(look, player);
        }

        if (!IsGameplayThirdPersonActive || !ThirdPersonCamera.GetThirdPersonMode(look))
        {
            if (ThirdPersonCamera.GetThirdPersonMode(look) && !IsGameplayThirdPersonActive) return;

            ApplyGameplayThirdPerson(look, player);
        }
        else
        {
            ThirdPersonCamera.ApplyOrbitSettings(look);
        }

        TickLocomotion(player);
    }

    private void LateUpdate()
    {
        if (!IsGameplayThirdPersonActive || adsForcedFirstPerson) return;

        if (!TryGetLocalContext(out var player, out var look)) return;

        ThirdPersonCamera.ApplyShoulderOffset(look);
        TickLocomotion(player);
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            ForceExit();
            Instance = null;
        }
    }

    internal void OnConfigReloaded()
    {
        ThirdPersonCamera.OnConfigReloaded();
    }

    private void TickLocomotion(Player player)
    {
        if (!IsGameplayThirdPersonActive || adsForcedFirstPerson || player == null)
        {
            gearAttachment.Tick(player, player?.Animator, false);
            actions.Tick(player, player?.Animator, null, false);
            return;
        }

        var playerAnim = player.Animator;
        var tpAnim = playerAnim != null ? playerAnim.SelfThirdPersonAnimator : null;

        actions.Tick(player, playerAnim, tpAnim, true);
        locomotion.Tick(player, playerAnim, tpAnim);
        gearAttachment.Tick(player, playerAnim, true);
    }

    private static bool TryGetLocalContext(out Player player, out PlayerLook look)
    {
        player = Player.LocalPlayer;
        look = PlayerLook.Instance;
        return player != null && look != null && player.IsLocalPlayer;
    }

    private static bool WasTogglePressed()
    {
        var keyboard = Keyboard.current;
        if (keyboard == null) return false;

        var key = ConfigManager.ToggleKey.Value;
        try
        {
            return keyboard[key].wasPressedThisFrame;
        }
        catch
        {
            return false;
        }
    }

    private void EnterGameplayThirdPerson(PlayerLook look, Player player)
    {
        WantGameplayThirdPerson = true;
        adsForcedFirstPerson = false;
        ThirdPersonCamera.ResetOrbitDistance();
        locomotion.Reset();
        actions.Reset();
        gearAttachment.Reset();
        ApplyGameplayThirdPerson(look, player);
        TickLocomotion(player);
        ThirdPersonModePlugin.Log.LogInfo("Gameplay third-person enabled.");
    }

    private void ExitGameplayThirdPerson(PlayerLook look, Player player, bool clearWant)
    {
        if (clearWant) WantGameplayThirdPerson = false;

        adsForcedFirstPerson = false;
        gearAttachment.Reset();
        actions.Reset();
        locomotion.Reset();
        RestoreFirstPerson(look, player);
        ThirdPersonModePlugin.Log.LogInfo("Gameplay third-person disabled.");
    }

    private void ForceExit()
    {
        WantGameplayThirdPerson = false;
        adsForcedFirstPerson = false;
        IsGameplayThirdPersonActive = false;
        gearAttachment.Reset();
        actions.Reset();
        locomotion.Reset();

        var look = PlayerLook.Instance;
        var player = Player.LocalPlayer;
        if (look != null && player != null) RestoreFirstPerson(look, player);
    }

    private void SuspendForAds(PlayerLook look, Player player)
    {
        gearAttachment.Reset();
        actions.Reset();
        locomotion.Reset();
        RestoreFirstPerson(look, player, true);
    }

    private void ResumeFromAds(PlayerLook look, Player player)
    {
        if (WantGameplayThirdPerson && player.IsAlive && !look.IsSpectating)
        {
            locomotion.Reset();
            actions.Reset();
            gearAttachment.Reset();
            ApplyGameplayThirdPerson(look, player);
            TickLocomotion(player);
        }
    }

    private void ApplyGameplayThirdPerson(PlayerLook look, Player player)
    {
        var alreadyTp = ThirdPersonCamera.GetThirdPersonMode(look);

        ThirdPersonCamera.SetThirdPersonMode(look, true);
        ThirdPersonCamera.ApplyOrbitSettings(look);
        ThirdPersonCamera.MarkThirdPersonEnabled(look);
        ThirdPersonCamera.SetAllowFirstPersonRendering(false);

        try
        {
            player.Animator?.EnableThirdPerson();
        }
        catch (Exception ex)
        {
            ThirdPersonModePlugin.Log.LogWarning($"EnableThirdPerson body failed: {ex.Message}");
        }

        if (look.ArmsModelParent != null) look.ArmsModelParent.SetActive(false);

        if (ConfigManager.HideHudInThirdPerson.Value && !alreadyTp)
            try
            {
                look.DisableMainHUD = true;
            }
            catch
            {
            }

        IsGameplayThirdPersonActive = true;
    }

    private void RestoreFirstPerson(PlayerLook look, Player player, bool keepWantFlag = false)
    {
        var wasActive = IsGameplayThirdPersonActive;
        IsGameplayThirdPersonActive = false;

        if (ThirdPersonCamera.GetThirdPersonMode(look)) ThirdPersonCamera.SetThirdPersonMode(look, false);

        ThirdPersonCamera.SetAllowFirstPersonRendering(true);

        try
        {
            player.Animator?.DisableThirdPerson();
        }
        catch
        {
        }

        if (look.ArmsModelParent != null) look.ArmsModelParent.SetActive(true);

        if (wasActive && ConfigManager.HideHudInThirdPerson.Value)
            try
            {
                look.DisableMainHUD = false;
            }
            catch
            {
            }

        if (!keepWantFlag) WantGameplayThirdPerson = false;
    }
}