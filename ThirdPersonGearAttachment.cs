using System;
using Pigeon.Movement;
using UnityEngine;

internal sealed class ThirdPersonGearAttachment
{
    private Gun attachedGun;
    private bool attachedIsThrowable;
    private Transform fpWeaponRoot;
    private Transform gunModel;
    private bool isAttached;
    private Transform mag1Model;
    private bool mag1WasActive;
    private Transform magModel;
    private bool magWasActive;
    private Vector3 savedLocalPos;
    private Quaternion savedLocalRot;
    private Vector3 savedLocalScale;

    public ThirdPersonActions Actions { get; set; }

    public void Reset()
    {
        if (isAttached)
            try
            {
                DetachInternal(true);
            }
            catch (Exception ex)
            {
                ThirdPersonModePlugin.Log.LogWarning($"Gear attachment Reset detach failed: {ex.Message}");
                ClearState();
            }
        else
            ClearState();
    }

    public void Tick(Player player, PlayerAnimation playerAnim, bool tpActive)
    {
        if (!tpActive || player == null || playerAnim == null)
        {
            if (isAttached) DetachInternal(true);

            return;
        }

        var gun = player.SelectedGear as Gun;
        Throwable throwable = null;
        if (gun == null || !gun.Active)
        {
            if (player.SelectedGear is Throwable t && t.Active)
                throwable = t;
            else if (player.Melee != null && player.Melee.Active) throwable = player.Melee;
        }

        if ((gun == null || !gun.Active) && throwable == null)
        {
            if (isAttached) DetachInternal(true);

            return;
        }

        if (gun != null && gun.Active)
        {
            if (isAttached && (attachedGun != gun || attachedIsThrowable)) DetachInternal(true);

            if (!isAttached)
                TryAttachGun(player, playerAnim, gun);
            else if (gunModel != null && !gunModel.gameObject.activeSelf) gunModel.gameObject.SetActive(true);

            return;
        }

        if (isAttached && attachedIsThrowable)
        {
            if (gunModel != null && !gunModel.gameObject.activeSelf) gunModel.gameObject.SetActive(true);

            return;
        }

        if (isAttached) DetachInternal(true);

        TryAttachThrowable(player, playerAnim, throwable);
    }

    private void TryAttachGun(Player player, PlayerAnimation playerAnim, Gun gun)
    {
        var model = ThirdPersonReflection.GetGunModel(gun);
        if (model == null) return;

        if (!ThirdPersonReflection.IsGunHeld(gun)) return;

        var tpRoot = GetTpWeaponRoot(playerAnim);
        if (tpRoot == null)
        {
            ThirdPersonModePlugin.Log.LogWarning("TP WeaponRootThirdPerson not found; cannot attach gun.");
            return;
        }

        fpWeaponRoot = playerAnim.WeaponRoot;
        gunModel = model;
        magModel = ThirdPersonReflection.GetMagModel(gun);
        mag1Model = ThirdPersonReflection.GetMag1Model(gun);
        attachedGun = gun;
        attachedIsThrowable = false;

        savedLocalPos = gunModel.localPosition;
        savedLocalRot = gunModel.localRotation;
        savedLocalScale = gunModel.localScale;

        if (magModel != null)
        {
            magWasActive = magModel.gameObject.activeSelf;
            magModel.gameObject.SetActive(false);
        }

        if (mag1Model != null)
        {
            mag1WasActive = mag1Model.gameObject.activeSelf;
            mag1Model.gameObject.SetActive(false);
        }

        ThirdPersonReflection.GetThirdPersonPose(gun, player.Character, out var tpPos, out var tpRot, out var scaleMul);

        try
        {
            try
            {
                IGear.SetGunRenderingLayerRecursive(gunModel, 1u);
            }
            catch
            {
                SetLayerRecursive(gunModel, 0);
            }

            gunModel.SetParent(tpRoot, false);
            gunModel.SetLocalPositionAndRotation(tpPos, tpRot);

            Transform prefabModel = null;
            try
            {
                if (gun.Prefab is Gun prefabGun) prefabModel = ThirdPersonReflection.GetGunModel(prefabGun);
            }
            catch
            {
            }

            var baseScale = prefabModel != null ? prefabModel.localScale : savedLocalScale;
            gunModel.localScale = baseScale * scaleMul;
            gunModel.gameObject.SetActive(true);

            isAttached = true;

            var tpAnim = playerAnim.SelfThirdPersonAnimator;
            Actions?.OnGunAttached(gun, player.Character, tpAnim);
        }
        catch (Exception ex)
        {
            ThirdPersonModePlugin.Log.LogWarning($"Failed to attach gun to TP root: {ex.Message}");
            ClearState();
        }
    }

    private void TryAttachThrowable(Player player, PlayerAnimation playerAnim, Throwable throwable)
    {
        if (throwable == null) return;

        var model = ThirdPersonReflection.GetThrowableModel(throwable);
        if (model == null) return;

        var tpRoot = GetTpWeaponRoot(playerAnim);
        if (tpRoot == null) return;

        fpWeaponRoot = playerAnim.WeaponRoot;
        gunModel = model;
        magModel = null;
        mag1Model = null;
        attachedGun = null;
        attachedIsThrowable = true;

        savedLocalPos = gunModel.localPosition;
        savedLocalRot = gunModel.localRotation;
        savedLocalScale = gunModel.localScale;

        try
        {
            try
            {
                IGear.SetGunRenderingLayerRecursive(gunModel, 1u);
            }
            catch
            {
                SetLayerRecursive(gunModel, 0);
            }

            gunModel.SetParent(tpRoot, false);
            gunModel.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            gunModel.localScale = savedLocalScale;
            gunModel.gameObject.SetActive(true);
            isAttached = true;
        }
        catch (Exception ex)
        {
            ThirdPersonModePlugin.Log.LogWarning($"Failed to attach throwable to TP root: {ex.Message}");
            ClearState();
        }
    }

    private void DetachInternal(bool restoreFp)
    {
        if (!isAttached || gunModel == null)
        {
            ClearState();
            return;
        }

        try
        {
            if (restoreFp && fpWeaponRoot != null)
            {
                gunModel.SetParent(fpWeaponRoot, false);
                gunModel.SetLocalPositionAndRotation(savedLocalPos, savedLocalRot);
                gunModel.localScale = savedLocalScale;

                try
                {
                    IGear.SetGunRenderingLayerRecursive(gunModel, 2u);
                }
                catch
                {
                }

                if (attachedGun != null && attachedGun.Active) gunModel.gameObject.SetActive(true);
            }

            if (magModel != null)
                magModel.gameObject.SetActive(magWasActive && attachedGun != null && attachedGun.Active);

            if (mag1Model != null)
                mag1Model.gameObject.SetActive(mag1WasActive && attachedGun != null && attachedGun.Active);
        }
        catch (Exception ex)
        {
            ThirdPersonModePlugin.Log.LogWarning($"Failed to restore FP gun parenting: {ex.Message}");
        }

        ClearState();
    }

    private void ClearState()
    {
        attachedGun = null;
        gunModel = null;
        magModel = null;
        mag1Model = null;
        fpWeaponRoot = null;
        isAttached = false;
        attachedIsThrowable = false;
    }

    private static Transform GetTpWeaponRoot(PlayerAnimation playerAnim)
    {
        try
        {
            var tp = playerAnim.SelfThirdPersonAnimator;
            if (tp == null) return null;

            var rig = tp.Rig;
            if (rig != null && rig.WeaponRootThirdPerson != null) return rig.WeaponRootThirdPerson;
        }
        catch
        {
        }

        try
        {
            if (playerAnim.WeaponRootThirdPerson != null) return playerAnim.WeaponRootThirdPerson;
        }
        catch
        {
        }

        return null;
    }

    private static void SetLayerRecursive(Transform t, int layer)
    {
        if (t == null) return;

        t.gameObject.layer = layer;
        for (var i = 0; i < t.childCount; i++) SetLayerRecursive(t.GetChild(i), layer);
    }
}