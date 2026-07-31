using System;
using System.Reflection;
using HarmonyLib;
using Pigeon.Movement;
using UnityEngine;

internal sealed class ThirdPersonActions
{
    private static FieldInfo throwableThrowTpField;
    private static FieldInfo wingsuitFlyAnimField;
    private static FieldInfo tpAnimancerField;
    private static bool fieldsResolved;
    private float actionUntil;

    private Gun boundGun;
    private ActionKind currentAction;
    private PlayerAnimation.Key equipKey;
    private PlayerAnimation.Key fireKey;
    private int lastSelectedSlot = int.MinValue;
    private PlayerAnimation.Key reloadKey;
    private bool slotInitialized;
    private PlayerAnimation.Key stowKey;
    private bool suppressStow;
    private bool wasFiring;
    private bool wasFlying;
    private bool wasMeleeActive;

    private bool wasReloading;
    private bool wasThrowableActive;

    public bool BlocksLocomotion
    {
        get
        {
            if (currentAction == ActionKind.Fly) return true;

            if (currentAction is ActionKind.Melee or ActionKind.Throw) return Time.time < actionUntil;

            return false;
        }
    }

    public void Reset()
    {
        boundGun = null;
        equipKey = reloadKey = fireKey = stowKey = null;
        wasReloading = false;
        wasFiring = false;
        wasMeleeActive = false;
        wasThrowableActive = false;
        wasFlying = false;
        currentAction = ActionKind.None;
        actionUntil = 0f;
        lastSelectedSlot = int.MinValue;
        slotInitialized = false;

        suppressStow = true;
    }

    public void Tick(Player player, PlayerAnimation playerAnim, ThirdPersonAnimator tpAnim, bool tpActive)
    {
        if (!tpActive || player == null || playerAnim == null || tpAnim == null || !tpAnim.isActiveAndEnabled)
        {
            Reset();
            return;
        }

        ResolveFields();
        EnsureAdditiveLayer(tpAnim);

        var wingsuit = FindWingsuit(player);
        var flying = wingsuit != null && wingsuit.IsFlying;
        if (flying)
        {
            if (!wasFlying || currentAction != ActionKind.Fly)
            {
                var flyKey = GetWingsuitFlyKey(wingsuit);
                if (flyKey?.clip != null) PlayBaseLoop(tpAnim, flyKey, ActionKind.Fly);
            }

            wasFlying = true;
            wasMeleeActive = false;
            wasThrowableActive = false;

            return;
        }

        if (wasFlying)
        {
            wasFlying = false;
            currentAction = ActionKind.None;
            actionUntil = 0f;
        }

        var slot = player.SelectedGearSlot;
        if (!slotInitialized)
        {
            lastSelectedSlot = slot;
            slotInitialized = true;
            suppressStow = false;

            if (player.SelectedGear is Gun enterGun && enterGun.Active)
            {
                BindGunSet(enterGun, player.Character);
                PlayGunKey(tpAnim, equipKey, ActionKind.Equip);
                wasReloading = enterGun.Reloading;
                wasFiring = enterGun.IsFiring;
            }
        }
        else if (slot != lastSelectedSlot)
        {
            lastSelectedSlot = slot;

            var newGun = player.SelectedGear as Gun;
            var prevBound = boundGun;

            if (prevBound != null && (newGun == null || newGun != prevBound))
            {
                var meleeNow = player.Melee != null && player.Melee.Active;
                var throwNow = player.SelectedGear is Throwable t && t is not MeleeGear && t.Active;
                if (!meleeNow && !throwNow && !suppressStow) PlayGunKey(tpAnim, stowKey, ActionKind.None);

                if (newGun == null || !newGun.Active)
                {
                    boundGun = null;
                    equipKey = reloadKey = fireKey = stowKey = null;
                }
            }

            if (newGun != null && newGun.Active)
            {
                BindGunSet(newGun, player.Character);
                PlayGunKey(tpAnim, equipKey, ActionKind.Equip);
                wasReloading = newGun.Reloading;
                wasFiring = newGun.IsFiring;
            }
        }

        suppressStow = false;

        var melee = player.Melee;
        var meleeActive = melee != null && melee.Active;
        if (meleeActive && !wasMeleeActive)
        {
            var meleeKey = GetMeleeTpKey(melee, player.Character);
            PlayOneShot(tpAnim, meleeKey, ActionKind.Melee);
        }

        wasMeleeActive = meleeActive;

        if (player.SelectedGear is Throwable throwable && throwable is not MeleeGear)
        {
            var thActive = throwable.Active;
            if (thActive && !wasThrowableActive)
            {
                var throwKey = GetThrowableTpKey(throwable);
                PlayOneShot(tpAnim, throwKey, ActionKind.Throw);
            }

            wasThrowableActive = thActive;
        }
        else
        {
            wasThrowableActive = false;
        }

        if (BlocksLocomotion && currentAction is ActionKind.Melee or ActionKind.Throw) return;

        var gun = player.SelectedGear as Gun;
        if (gun == null || !gun.Active)
        {
            wasReloading = false;
            wasFiring = false;
            return;
        }

        if (boundGun != gun)
        {
            BindGunSet(gun, player.Character);

            if (currentAction != ActionKind.Equip || Time.time >= actionUntil)
                PlayGunKey(tpAnim, equipKey, ActionKind.Equip);

            wasReloading = gun.Reloading;
            wasFiring = gun.IsFiring;
            return;
        }

        var reloading = gun.Reloading;
        if (reloading && !wasReloading) PlayGunKey(tpAnim, reloadKey, ActionKind.Reload);
        wasReloading = reloading;

        var firing = gun.IsFiring;
        if (firing && !wasFiring && !reloading)
            PlayGunKey(tpAnim, fireKey, ActionKind.Fire);
        else if (firing && !reloading && currentAction == ActionKind.Fire && Time.time >= actionUntil)
            PlayGunKey(tpAnim, fireKey, ActionKind.Fire);
        wasFiring = firing;
    }

    public void OnGunAttached(Gun gun, Character character, ThirdPersonAnimator tpAnim)
    {
        if (gun == null || tpAnim == null) return;

        BindGunSet(gun, character);
        EnsureAdditiveLayer(tpAnim);

        if (!slotInitialized) return;

        PlayGunKey(tpAnim, equipKey, ActionKind.Equip);
        wasReloading = gun.Reloading;
        wasFiring = gun.IsFiring;
    }

    private void BindGunSet(Gun gun, Character character)
    {
        boundGun = gun;
        equipKey = reloadKey = fireKey = stowKey = null;

        try
        {
            var gunSet = ThirdPersonReflection.GetAnimationSet(gun, character);
            if (gunSet == null) return;

            equipKey = CloneKey(gunSet.equip);
            reloadKey = CloneKey(gunSet.reload);
            fireKey = CloneKey(gunSet.fire);
            stowKey = CloneKey(gunSet.stow);
        }
        catch (Exception ex)
        {
            ThirdPersonModePlugin.Log.LogWarning($"BindGunSet failed: {ex.Message}");
        }
    }

    private void PlayGunKey(ThirdPersonAnimator tpAnim, PlayerAnimation.Key key, ActionKind kind)
    {
        if (key?.clip == null || tpAnim == null) return;

        try
        {
            EnsureAdditiveLayer(tpAnim);
            tpAnim.PlayAdditive(key);
            currentAction = kind;
            var len = key.clip.length / Mathf.Max(key.speed, 0.01f);
            actionUntil = Time.time + Mathf.Clamp(len * 0.9f, 0.05f, 2.5f);
        }
        catch (Exception ex)
        {
            ThirdPersonModePlugin.Log.LogWarning($"PlayGunKey({kind}) failed: {ex.Message}");
        }
    }

    private void PlayOneShot(ThirdPersonAnimator tpAnim, PlayerAnimation.Key key, ActionKind kind)
    {
        if (key?.clip == null || tpAnim == null) return;

        try
        {
            tpAnim.SetState(key);
            currentAction = kind;
            var len = key.clip.length / Mathf.Max(key.speed, 0.01f);
            actionUntil = Time.time + Mathf.Clamp(len * 0.95f, 0.1f, 3f);
        }
        catch (Exception ex)
        {
            ThirdPersonModePlugin.Log.LogWarning($"PlayOneShot({kind}) failed: {ex.Message}");
        }
    }

    private void PlayBaseLoop(ThirdPersonAnimator tpAnim, PlayerAnimation.Key key, ActionKind kind)
    {
        if (key?.clip == null || tpAnim == null) return;

        try
        {
            tpAnim.SetState(key);
            currentAction = kind;

            actionUntil = float.MaxValue;
        }
        catch (Exception ex)
        {
            ThirdPersonModePlugin.Log.LogWarning($"PlayBaseLoop({kind}) failed: {ex.Message}");
        }
    }

    private static Wingsuit FindWingsuit(Player player)
    {
        try
        {
            if (player.SelectedGear is Wingsuit w) return w;

            var gear = player.Gear;
            if (gear == null) return null;

            for (var i = 0; i < gear.Length; i++)
                if (gear[i] is Wingsuit ww)
                    return ww;
        }
        catch
        {
        }

        return null;
    }

    private static PlayerAnimation.Key GetWingsuitFlyKey(Wingsuit wingsuit)
    {
        ResolveFields();
        try
        {
            if (wingsuitFlyAnimField != null)
            {
                var key = wingsuitFlyAnimField.GetValue(wingsuit) as PlayerAnimation.Key;
                if (key?.clip != null) return CloneKey(key);
            }
        }
        catch
        {
        }

        return null;
    }

    private static PlayerAnimation.Key GetMeleeTpKey(MeleeGear melee, Character character)
    {
        ResolveFields();
        try
        {
            if (throwableThrowTpField != null)
            {
                var key = throwableThrowTpField.GetValue(melee) as PlayerAnimation.Key;
                if (key?.clip != null) return CloneKey(key);
            }
        }
        catch
        {
        }

        if (character?.MeleeAnimationThirdPerson != null)
            return new PlayerAnimation.Key(character.MeleeAnimationThirdPerson)
            {
                fadeDuration = 0.1f,
                speed = 1f
            };

        return null;
    }

    private static PlayerAnimation.Key GetThrowableTpKey(Throwable throwable)
    {
        ResolveFields();
        try
        {
            if (throwableThrowTpField != null)
            {
                var key = throwableThrowTpField.GetValue(throwable) as PlayerAnimation.Key;
                if (key?.clip != null) return CloneKey(key);
            }
        }
        catch
        {
        }

        return null;
    }

    private static PlayerAnimation.Key CloneKey(PlayerAnimation.Key source)
    {
        if (source == null || source.clip == null) return null;

        return new PlayerAnimation.Key(source);
    }

    private static void EnsureAdditiveLayer(ThirdPersonAnimator tpAnim)
    {
        try
        {
            if (tpAnimancerField == null) tpAnimancerField = AccessTools.Field(typeof(ThirdPersonAnimator), "animator");

            var animancer = tpAnimancerField?.GetValue(tpAnim);
            if (animancer == null) return;

            var layers = AccessTools.Property(animancer.GetType(), "Layers")?.GetValue(animancer);
            if (layers == null) return;

            var countProp = AccessTools.Property(layers.GetType(), "Count");
            var count = countProp != null ? (int)countProp.GetValue(layers) : 0;
            if (count <= 1) return;

            var itemProp = AccessTools.Property(layers.GetType(), "Item");
            var layer1 = itemProp != null
                ? itemProp.GetValue(layers, new object[] { 1 })
                : null;
            if (layer1 == null) return;

            var weightProp = AccessTools.Property(layer1.GetType(), "Weight");
            if (weightProp == null) return;

            var w = (float)weightProp.GetValue(layer1);
            if (w < 0.99f) weightProp.SetValue(layer1, 1f);
        }
        catch
        {
        }
    }

    private static void ResolveFields()
    {
        if (fieldsResolved) return;

        fieldsResolved = true;
        throwableThrowTpField = AccessTools.Field(typeof(Throwable), "throwAnimationThirdPerson");
        wingsuitFlyAnimField = AccessTools.Field(typeof(Wingsuit), "thirdPersonFlyAnimation");
        tpAnimancerField = AccessTools.Field(typeof(ThirdPersonAnimator), "animator");
    }

    private enum ActionKind
    {
        None,
        Equip,
        Reload,
        Fire,
        Melee,
        Throw,
        Fly
    }
}