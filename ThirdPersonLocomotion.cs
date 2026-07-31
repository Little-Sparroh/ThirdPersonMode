using System;
using Pigeon.Movement;
using UnityEngine;

internal sealed class ThirdPersonLocomotion
{
    private PlayerAnimation.Key airJumpKey;

    private Character boundCharacter;
    private PlayerAnimation.Key clamberKey;
    private LocoState current;

    private PlayerAnimation.Key idleKey;
    private PlayerAnimation.Key jumpKey;
    private PlayerAnimation.Key jumpLoopKey;
    private PlayerAnimation.Key landKey;
    private float landUntil;
    private PlayerAnimation.Key runKey;
    private PlayerAnimation.Key slideKey;
    private bool usingCrouchSet;
    private PlayerAnimation.Key walkKey;
    private bool wasGrounded = true;


    public Func<bool> ShouldBlockLocomotion { get; set; }

    public void Reset()
    {
        current = LocoState.None;
        boundCharacter = null;
        usingCrouchSet = false;
        idleKey = runKey = walkKey = jumpKey = airJumpKey = jumpLoopKey = landKey = clamberKey = slideKey = null;
        landUntil = 0f;
        wasGrounded = true;
    }

    public void Tick(Player player, PlayerAnimation playerAnim, ThirdPersonAnimator tpAnim)
    {
        if (player == null || playerAnim == null || tpAnim == null || !tpAnim.isActiveAndEnabled) return;

        var character = player.Character;
        if (character == null) return;

        var crouch = player.Crouching && !player.Sliding;
        if (boundCharacter != character || usingCrouchSet != crouch) BindAnimationSet(character, crouch);

        if (idleKey == null || idleKey.clip == null) return;


        try
        {
            var pos = player.transform.localPosition;
            if (crouch) pos.y += ConfigManager.CrouchBodyOffset.Value;

            tpAnim.SetTransform(pos, player.transform.localRotation);
        }
        catch
        {
        }


        if (ShouldBlockLocomotion != null && ShouldBlockLocomotion()) return;

        var desired = ResolveDesiredState(player, playerAnim);


        if (desired == current && IsLoopingState(desired))
            if (!AnimatorDriftedFrom(tpAnim, GetKey(desired), idleKey))
                return;


        if (current == LocoState.Land && Time.time < landUntil && desired != LocoState.Jump &&
            desired != LocoState.Slide && desired != LocoState.Clamber) return;

        var key = GetKey(desired);
        if (key == null || key.clip == null)
        {
            key = idleKey;
            desired = LocoState.Idle;
        }

        try
        {
            tpAnim.SetState(key);
            current = desired;
            if (desired == LocoState.Land)
            {
                var len = key.clip != null ? key.clip.length / Mathf.Max(key.speed, 0.01f) : 0.25f;
                landUntil = Time.time + Mathf.Clamp(len * 0.85f, 0.1f, 0.6f);
            }
        }
        catch (Exception ex)
        {
            ThirdPersonModePlugin.Log.LogWarning($"TP loco SetState failed ({desired}): {ex.Message}");
        }
    }

    private void BindAnimationSet(Character character, bool crouch)
    {
        boundCharacter = character;
        usingCrouchSet = crouch;

        var set = crouch
            ? character.ThirdPersonCrouchAnimationSet ?? character.ThirdPersonAnimationSet
            : character.ThirdPersonAnimationSet;

        if (set == null)
        {
            ThirdPersonModePlugin.Log.LogWarning($"No ThirdPersonAnimationSet on character {character.name}");
            idleKey = null;
            return;
        }

        idleKey = CloneKey(set.idle);
        runKey = CloneKey(set.run);
        jumpKey = CloneKey(set.jump);
        airJumpKey = CloneKey(set.airJump);
        jumpLoopKey = CloneKey(set.jumpLoop);
        landKey = CloneKey(set.land);
        clamberKey = CloneKey(set.clamber);
        slideKey = CloneKey(set.slide);


        walkKey = null;
        if (runKey != null && runKey.walkingClip != null)
            walkKey = new PlayerAnimation.Key(runKey)
            {
                clip = runKey.walkingClip,
                walkingClip = runKey.walkingClip,
                isWalkingKey = true,
                speed = runKey.speed * (runKey.walkSpeedMultiplier > 0f ? runKey.walkSpeedMultiplier : 1f)
            };

        current = LocoState.None;
        ThirdPersonModePlugin.Log.LogInfo(
            $"Bound TP loco set for {character.name} (crouch={crouch}, idle={(idleKey?.clip != null ? idleKey.clip.name : "null")})");
    }

    private static PlayerAnimation.Key CloneKey(PlayerAnimation.Key source)
    {
        if (source == null) return null;


        return new PlayerAnimation.Key(source)
        {
            autoTransitionTo = null,
            autoTransitionToKey = null,
            canBeInterruptedBy = null,
            canBeInterruptedByRunState = false
        };
    }


    private static bool AnimatorDriftedFrom(ThirdPersonAnimator tpAnim, PlayerAnimation.Key key,
        PlayerAnimation.Key fallbackIdle)
    {
        var expected = key ?? fallbackIdle;
        if (expected == null || expected.clip == null) return false;

        try
        {
            var actual = tpAnim.CurrentStateKey;
            if (actual == null) return true;

            if (ReferenceEquals(actual, expected)) return false;


            if (actual.clip != null && expected.clip != null && actual.clip == (object)expected.clip) return false;

            return true;
        }
        catch
        {
            return false;
        }
    }

    private LocoState ResolveDesiredState(Player player, PlayerAnimation playerAnim)
    {
        var grounded = player.Grounded || playerAnim.Grounded > 0;
        if (grounded && !wasGrounded)
        {
            wasGrounded = true;
            if (landKey?.clip != null && !player.Sliding) return LocoState.Land;
        }
        else if (!grounded)
        {
            wasGrounded = false;
        }

        if (player.Sliding || playerAnim.Sliding) return LocoState.Slide;

        if (playerAnim.Clambering) return LocoState.Clamber;

        if (!grounded)
        {
            if (player.AirJumpCount > 0 && airJumpKey?.clip != null && Time.time - player.LastJumpTime < 0.35f)
                return LocoState.AirJump;


            if (Time.time - player.LastJumpTime < 0.4f && jumpKey?.clip != null) return LocoState.Jump;

            return jumpLoopKey?.clip != null ? LocoState.JumpLoop : LocoState.Jump;
        }

        var moving = player.IsRunning || playerAnim.Running > 0 || player.Speed > 0.35f;
        if (moving)
        {
            var sprinting = player.IsSprinting || playerAnim.Running >= 2;
            if (!sprinting && walkKey?.clip != null) return LocoState.Walk;

            return LocoState.Run;
        }

        return LocoState.Idle;
    }

    private PlayerAnimation.Key GetKey(LocoState state)
    {
        return state switch
        {
            LocoState.Walk => walkKey ?? runKey,
            LocoState.Run => runKey,
            LocoState.Jump => jumpKey,
            LocoState.AirJump => airJumpKey ?? jumpKey,
            LocoState.JumpLoop => jumpLoopKey ?? jumpKey,
            LocoState.Land => landKey,
            LocoState.Clamber => clamberKey,
            LocoState.Slide => slideKey,
            _ => idleKey
        };
    }

    private static bool IsLoopingState(LocoState state)
    {
        return state is LocoState.Idle or LocoState.Walk or LocoState.Run or LocoState.JumpLoop or LocoState.Slide;
    }

    private enum LocoState
    {
        None = 0,
        Idle = 1,
        Walk = 2,
        Run = 3,
        Jump = 4,
        AirJump = 5,
        JumpLoop = 6,
        Land = 7,
        Clamber = 8,
        Slide = 9
    }
}