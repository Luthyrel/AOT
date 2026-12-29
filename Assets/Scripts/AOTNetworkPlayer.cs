using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

/// <summary>Network identity, lightweight animation/ODM presentation, and co-op score for one Eren.</summary>
public sealed class AOTNetworkPlayer : NetworkBehaviour
{
    public const float DownedDuration = 20f;
    public const float ReviveDuration = 3f;
    public const float ReviveRange = 3.8f;
    const ulong NoReviver = ulong.MaxValue;

    public readonly NetworkVariable<FixedString64Bytes> Nickname = new();
    public readonly NetworkVariable<int> MissionKills = new();
    public readonly NetworkVariable<int> PartyTitanKills = new();
    public readonly NetworkVariable<int> CurrentStreak = new();
    public readonly NetworkVariable<int> LastDeathStreak = new();
    public readonly NetworkVariable<int> ReviveCount = new();
    public readonly NetworkVariable<int> Health = new(100);
    public readonly NetworkVariable<bool> Dead = new();
    public readonly NetworkVariable<bool> Downed = new();
    public readonly NetworkVariable<float> DownedRemaining = new(DownedDuration);
    public readonly NetworkVariable<bool> BeingRevived = new();
    public readonly NetworkVariable<float> ReviveProgress = new();
    public readonly NetworkVariable<ulong> ReviverClientId = new(NoReviver);
    public readonly NetworkVariable<bool> IsReviving = new();
    public readonly NetworkVariable<bool> HasSaviorPassive = new();
    public readonly NetworkVariable<int> SelectedFamily = new(0);
    public readonly NetworkVariable<int> OverallGrade = new(0);
    public readonly NetworkVariable<int> PlayerLevel = new(1);
    public readonly NetworkVariable<float> MissionElapsedSynced = new(0f);
    public readonly NetworkVariable<bool> TookDamageThisMission = new(false);
    public readonly NetworkVariable<bool> UsedSupplyThisMission = new(false);
    public readonly NetworkVariable<FixedString64Bytes> EquippedGasTrailId = new(new FixedString64Bytes("gas_white"));
    public readonly NetworkVariable<FixedString64Bytes> EquippedBladeTrailId = new(new FixedString64Bytes("blade_steel"));
    public readonly NetworkVariable<float> TitanLocomotionX = new();
    public readonly NetworkVariable<float> TitanLocomotionY = new();
    public readonly NetworkVariable<bool> TitanLocomotionActive = new();
    public readonly NetworkVariable<bool> TitanLocomotionGrounded = new(true);

    readonly NetworkVariable<int> animatorState = new();
    readonly NetworkVariable<float> animatorSpeed = new();
    readonly NetworkVariable<float> animatorHorizontal = new();
    readonly NetworkVariable<float> animatorVertical = new();
    readonly NetworkVariable<bool> flightPose = new();
    readonly NetworkVariable<bool> freefallPose = new();
    readonly NetworkVariable<float> flightLateral = new();
    readonly NetworkVariable<bool> groundSliding = new();
    readonly NetworkVariable<int> sideBoostSpinCounter = new();
    readonly NetworkVariable<int> sideBoostSpinDirection = new(1);
    readonly NetworkVariable<bool> leftCable = new();
    readonly NetworkVariable<bool> rightCable = new();
    readonly NetworkVariable<Vector3> leftCableEnd = new();
    readonly NetworkVariable<Vector3> rightCableEnd = new();
    readonly NetworkVariable<bool> manualReloading = new();
    readonly NetworkVariable<float> manualReloadProgress = new();
    readonly NetworkVariable<bool> attackActive = new();
    readonly NetworkVariable<bool> attackCharging = new();
    readonly NetworkVariable<float> attackProgress = new();

    TitanPlayerController controller;
    TitanODMController odm;
    CharacterController characterController;
    CapsuleCollider bodyCollider;
    Animator animator;
    Camera[] playerCameras;
    TitanCombat combat;
    TitanPauseMenu pauseMenu;
    PlayerHealthUI healthUi;
    float nextVisualSync;
    float nextMissionTimerSync;
    int lastRemoteAnimatorState;
    int lastRemoteSpinCounter;
    int lastPartyKillCount = -1;
    int lastMissionKills = -1;
    bool wasDead;
    float lastSubmittedTitanLocomotionX;
    float lastSubmittedTitanLocomotionY;
    bool lastSubmittedTitanLocomotionActive;
    bool lastSubmittedTitanLocomotionGrounded = true;
    bool hasSubmittedTitanLocomotion;
    bool missionSpawnLocked;
    bool characterControllerWasEnabled;
    bool bodyColliderWasEnabled;
    bool odmWasEnabled;
    bool combatWasEnabled;
    ulong localReviveTargetId = NoReviver;
    bool holdingLocalRevive;
    AOTNetworkPlayer nearbyDownedTeammate;
    float serverInstantReviveReadyAt;
    double serverWeakPointSenseReadyAt;
    bool serverDeadlyStrikeReady;
    double serverDeadlyStrikeReadyAt;
    double serverLastGasReadyAt;
    double serverLifeSupportReadyAt;
    bool lifeSupportPending;
    float lifeSupportPendingUntil;
    bool serverBraunUsed;
    bool serverYeagerUsed;
    bool serverSmithUsed;
    public readonly NetworkVariable<double> LastGasExpiresAt = new(0.0);

    // Yeager Attack Titan Shifter synced state (server-authoritative)
    public readonly NetworkVariable<bool> IsTitanShifted = new(false);
    public readonly NetworkVariable<float> ShifterCharge = new(0f);
    public readonly NetworkVariable<bool> TitanHardeningActive = new(false);
    public readonly NetworkVariable<int> TitanActionCounter = new(0);
    public readonly NetworkVariable<byte> TitanActionType = new(0);
    float serverRoarReadyAt;
    float serverKickReadyAt;
    float serverHardeningReadyAt;
    float serverPunchReadyAt;

    bool spectating;
    bool spectatorNoTargets;
    ulong spectateTargetClientId = NoReviver;
    string spectateTargetName = string.Empty;
    Camera spectatorCam;
    Transform spectatorCamOrigParent;
    Vector3 spectatorCamOrigLocalPos;
    Quaternion spectatorCamOrigLocalRot = Quaternion.identity;
    bool spectatorCamSaved;
    float spectatorYaw;
    float spectatorPitch = 16f;

    public string DisplayName => Nickname.Value.ToString();

    public override void OnNetworkSpawn()
    {
        controller = GetComponent<TitanPlayerController>();
        odm = GetComponent<TitanODMController>();
        characterController = GetComponent<CharacterController>();
        bodyCollider = GetComponent<CapsuleCollider>();
        combat = GetComponent<TitanCombat>();
        pauseMenu = GetComponent<TitanPauseMenu>();
        healthUi = GetComponent<PlayerHealthUI>();
        animator = controller != null ? controller.animator : GetComponentInChildren<Animator>();
        playerCameras = GetComponentsInChildren<Camera>(true);

        if (IsOwner)
        {
            HideScenePlayerCopies();
            SetLocalNicknameServerRpc(GetLocalNickname());
            SetSaviorPassiveServerRpc(AOTSkillSystem.HasSavior);
            SyncSelectedFamily((int)AOTFamilySystem.SelectedFamily);
            SyncLocalProgressionToServer();
            AOTCosmetics.OnCosmeticsChanged += SyncEquippedCosmetics;
        }
        else
        {
            HideScenePlayerCopies();
            if (controller != null) controller.SetNetworkRemoteVisualOnly(true, false, 0f);
            if (odm != null) odm.enabled = false;
            if (combat != null) combat.enabled = false;
            if (pauseMenu != null) pauseMenu.enabled = false;
            if (healthUi != null) healthUi.enabled = false;
            if (playerCameras != null)
                foreach (Camera playerCamera in playerCameras)
                    if (playerCamera != null) playerCamera.enabled = false;
            foreach (AudioListener listener in GetComponentsInChildren<AudioListener>(true))
                listener.enabled = false;
        }

        LockForMissionSpawn();
        EquippedGasTrailId.OnValueChanged += OnEquippedCosmeticChanged;
        EquippedBladeTrailId.OnValueChanged += OnEquippedCosmeticChanged;
        if (IsOwner) SyncEquippedCosmetics();
        ApplyEquippedCosmeticsToVisual();
    }

    public override void OnNetworkDespawn()
    {
        AOTCosmetics.OnCosmeticsChanged -= SyncEquippedCosmetics;
        EquippedGasTrailId.OnValueChanged -= OnEquippedCosmeticChanged;
        EquippedBladeTrailId.OnValueChanged -= OnEquippedCosmeticChanged;
    }

    void SyncEquippedCosmetics()
    {
        if (!IsOwner || !IsSpawned) return;
        var gasId = new FixedString64Bytes(AOTCosmetics.GetEquippedId(AOTCosmeticCategory.GasTrail));
        var bladeId = new FixedString64Bytes(AOTCosmetics.GetEquippedId(AOTCosmeticCategory.BladeTrail));
        if (IsServer) SetEquippedCosmeticsOnServer(gasId, bladeId);
        else SetEquippedCosmeticsServerRpc(gasId, bladeId);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    void SetEquippedCosmeticsServerRpc(FixedString64Bytes gasId, FixedString64Bytes bladeId)
    {
        SetEquippedCosmeticsOnServer(gasId, bladeId);
    }

    void SetEquippedCosmeticsOnServer(FixedString64Bytes gasId, FixedString64Bytes bladeId)
    {
        if (!IsServer) return;
        AOTCosmeticItem gasItem = AOTCosmetics.GetById(gasId.ToString());
        AOTCosmeticItem bladeItem = AOTCosmetics.GetById(bladeId.ToString());
        if (gasItem == null || gasItem.category != AOTCosmeticCategory.GasTrail ||
            bladeItem == null || bladeItem.category != AOTCosmeticCategory.BladeTrail)
            return;

        EquippedGasTrailId.Value = gasId;
        EquippedBladeTrailId.Value = bladeId;
    }

    void OnEquippedCosmeticChanged(FixedString64Bytes oldValue, FixedString64Bytes newValue)
    {
        ApplyEquippedCosmeticsToVisual();
    }

    void ApplyEquippedCosmeticsToVisual()
    {
        AOTCosmeticApplier applier = GetComponent<AOTCosmeticApplier>();
        if (applier != null) applier.ApplyEquippedCosmetics();
    }

    void LockForMissionSpawn()
    {
        if (missionSpawnLocked) return;
        missionSpawnLocked = true;
        characterControllerWasEnabled = characterController != null && characterController.enabled;
        bodyColliderWasEnabled = bodyCollider != null && bodyCollider.enabled;
        odmWasEnabled = odm != null && odm.enabled;
        combatWasEnabled = combat != null && combat.enabled;

        if (controller != null) controller.SetNetworkSpawnLocked(true);
        if (characterController != null) characterController.enabled = false;
        if (bodyCollider != null) bodyCollider.enabled = false;
        if (odm != null) odm.enabled = false;
        if (combat != null) combat.enabled = false;
    }

    void UnlockAfterMissionSpawn()
    {
        if (!missionSpawnLocked) return;
        missionSpawnLocked = false;

        if (controller != null) controller.SetNetworkSpawnLocked(false);
        if (characterController != null) characterController.enabled = characterControllerWasEnabled;
        if (bodyCollider != null) bodyCollider.enabled = bodyColliderWasEnabled;
        if (odm != null) odm.enabled = odmWasEnabled;
        if (combat != null) combat.enabled = combatWasEnabled;
    }

    [ClientRpc]
    public void LockForMissionSpawnClientRpc()
    {
        LockForMissionSpawn();
    }

    [ClientRpc]
    public void ApplyMissionSpawnClientRpc(Vector3 position, Quaternion rotation)
    {
        if (IsServer)
        {
            serverBraunUsed = false;
            serverYeagerUsed = false;
            serverSmithUsed = false;
        }

        LockForMissionSpawn();

        AOTOwnerNetworkTransform networkTransform = GetComponent<AOTOwnerNetworkTransform>();
        if (networkTransform != null && networkTransform.CanCommitToTransform)
            networkTransform.Teleport(position, rotation, transform.localScale);
        else
            transform.SetPositionAndRotation(position, rotation);

        UnlockAfterMissionSpawn();
    }

    void HideScenePlayerCopies()
    {
        // The district scene retains its original, non-network Player for offline play.
        // In a party that copy is hidden while this network-owned Eren is active.
        TitanPlayerController[] players = FindObjectsByType<TitanPlayerController>();
        foreach (TitanPlayerController candidate in players)
        {
            if (candidate == null || candidate.gameObject == gameObject) continue;
            NetworkObject networkObject = candidate.GetComponent<NetworkObject>();
            if (networkObject == null || !networkObject.IsSpawned)
                candidate.gameObject.SetActive(false);
        }
    }

    void Update()
    {
        if (IsServer)
        {
            UpdateServerDownedAndRevive();
            UpdateServerTitanShifter();
        }
        if (IsServer && AOTProgression.MissionActive && Time.unscaledTime >= nextMissionTimerSync)
        {
            nextMissionTimerSync = Time.unscaledTime + 0.5f;
            MissionElapsedSynced.Value = AOTProgression.MissionElapsed;
        }
        else if (!IsServer && IsOwner && AOTProgression.MissionActive)
        {
            AOTProgression.SyncMissionElapsedFromServer(MissionElapsedSynced.Value);
        }

        if (IsServer && controller != null)
        {
            Health.Value = Mathf.Clamp(controller.currentHealth, 0, controller.maxHealth);
            Dead.Value = controller.isDead;
            if (Dead.Value && !wasDead) RecordDeathOnServer();
            wasDead = Dead.Value;
        }

        if (controller != null)
        {
            controller.SetDownedState(Downed.Value);
            controller.SetRevivingState(IsReviving.Value);
        }

        // Tybur passive: anime energy barrier active while downed, removed on revive/death/mission end.
        if (AOTProgression.MissionActive && Downed.Value && !Dead.Value && SelectedFamily.Value == (int)AOTFamilyId.Tybur)
            AOTTyburBarrier.EnsureForPlayer(transform);
        else
            AOTTyburBarrier.RemoveForPlayer(transform);

        if (IsServer && PartyTitanKills.Value != AOTMultiplayer.SharedTitanKills)
            PartyTitanKills.Value = AOTMultiplayer.SharedTitanKills;
        if (PartyTitanKills.Value != lastPartyKillCount)
        {
            lastPartyKillCount = PartyTitanKills.Value;
            AOTProgression.SetMultiplayerPartyKills(lastPartyKillCount);
        }

        if (IsOwner)
        {
            if (lastMissionKills < 0) lastMissionKills = MissionKills.Value;
            while (MissionKills.Value > lastMissionKills)
            {
                lastMissionKills++;
                AOTProgression.RecordMultiplayerPersonalKill();
            }
            AOTProgression.SetMultiplayerPlayerStats(MissionKills.Value, CurrentStreak.Value, LastDeathStreak.Value);
            UpdateLocalReviveInput();
            if (Time.unscaledTime >= nextVisualSync)
            {
                nextVisualSync = Time.unscaledTime + 0.075f;
                ReadAndSendVisualState();
            }

            if (!IsServer && controller != null)
            {
                controller.currentHealth = Health.Value;
                controller.isDead = Dead.Value;
            }
            return;
        }

        if (animator != null && animatorState.Value != 0 && animatorState.Value != lastRemoteAnimatorState)
        {
            lastRemoteAnimatorState = animatorState.Value;
            animator.Play(lastRemoteAnimatorState, 0, 0f);
        }
        if (animator != null && animator.isActiveAndEnabled)
        {
            animator.SetFloat(Animator.StringToHash("Speed"), animatorSpeed.Value);
            if (animator.HasParameterOfType("Horizontal", AnimatorControllerParameterType.Float))
                animator.SetFloat(Animator.StringToHash("Horizontal"), animatorHorizontal.Value);
            if (animator.HasParameterOfType("Vertical", AnimatorControllerParameterType.Float))
                animator.SetFloat(Animator.StringToHash("Vertical"), animatorVertical.Value);
        }
        if (sideBoostSpinCounter.Value != lastRemoteSpinCounter)
        {
            lastRemoteSpinCounter = sideBoostSpinCounter.Value;
            if (controller != null)
            {
                float spinDuration = odm != null ? odm.SideJumpVisualDuration : 0.36f;
                controller.TriggerSideBoostSpin(sideBoostSpinDirection.Value, spinDuration);
            }
        }
        if (controller != null)
        {
            controller.SetNetworkRemoteVisualOnly(true, flightPose.Value, flightLateral.Value, freefallPose.Value);
            controller.SetNetworkGroundSliding(groundSliding.Value);
            controller.SetNetworkManualReloadState(manualReloading.Value, manualReloadProgress.Value);
            controller.SetNetworkAttackState(attackActive.Value, attackCharging.Value, attackProgress.Value);
        }
    }

    void LateUpdate()
    {
        // Draw after NetworkTransform interpolation so cable origins follow the
        // latest rendered player pose on every receiving client.
        if (!IsOwner && odm != null)
            odm.SetRemoteCableVisual(leftCable.Value, leftCableEnd.Value, rightCable.Value, rightCableEnd.Value);

        if (!IsServer && controller != null && Health.Value >= 0 && controller.currentHealth != Health.Value)
        {
            controller.currentHealth = Health.Value;
            controller.isDead = Dead.Value;
        }

        if (IsOwner && IsSpawned)
            UpdateSpectator();
    }

    void ReadAndSendVisualState()
    {
        int state = 0;
        float speed = 0f;
        float horizontal = 0f;
        float vertical = 0f;
        if (animator != null && animator.isActiveAndEnabled)
        {
            AnimatorStateInfo info = animator.GetCurrentAnimatorStateInfo(0);
            state = info.fullPathHash;
            if (animator.HasParameterOfType("Speed", AnimatorControllerParameterType.Float))
                speed = animator.GetFloat("Speed");
            if (animator.HasParameterOfType("Horizontal", AnimatorControllerParameterType.Float))
                horizontal = animator.GetFloat("Horizontal");
            if (animator.HasParameterOfType("Vertical", AnimatorControllerParameterType.Float))
                vertical = animator.GetFloat("Vertical");
        }
        bool flying = odm != null && odm.IsFlightPoseActive;
        bool freefalling = controller != null && controller.IsFreefallingVisual;
        bool sliding = controller != null && controller.IsGroundSliding;
        float lateral = odm != null ? odm.FlightLateralInput : 0f;
        int spinCount = odm != null ? odm.SideBoostSpinCounter : 0;
        int spinDir = odm != null ? odm.SideBoostSpinDirection : 1;
        bool hasLeft = false, hasRight = false;
        Vector3 leftEnd = Vector3.zero, rightEnd = Vector3.zero;
        if (odm != null)
            odm.GetNetworkCableState(out hasLeft, out leftEnd, out hasRight, out rightEnd);
        bool reloading = controller != null && controller.IsManualReloading;
        float reloadProgress = controller != null ? controller.ManualReloadNormalizedProgress : 0f;
        bool attacking = controller != null && controller.IsAttackingVisual;
        bool charging = controller != null && controller.IsChargingAttackVisual;
        float atkProgress = controller != null ? controller.AttackNormalizedTimeVisual : 0f;
        if (IsServer)
        {
            animatorState.Value = state;
            animatorSpeed.Value = Mathf.Clamp(speed, 0f, 3f);
            animatorHorizontal.Value = Mathf.Clamp(horizontal, -1f, 1f);
            animatorVertical.Value = Mathf.Clamp(vertical, -1f, 1f);
            flightPose.Value = flying;
            freefallPose.Value = freefalling;
            groundSliding.Value = sliding;
            flightLateral.Value = Mathf.Clamp(lateral, -1f, 1f);
            sideBoostSpinCounter.Value = spinCount;
            sideBoostSpinDirection.Value = (spinDir == -3 || spinDir == 3 || spinDir == 2) ? spinDir : (spinDir < 0 ? -1 : 1);
            leftCable.Value = hasLeft;
            leftCableEnd.Value = leftEnd;
            rightCable.Value = hasRight;
            rightCableEnd.Value = rightEnd;
            manualReloading.Value = reloading;
            manualReloadProgress.Value = Mathf.Clamp01(reloadProgress);
            attackActive.Value = attacking;
            attackCharging.Value = charging;
            attackProgress.Value = Mathf.Clamp01(atkProgress);
        }
        else
        {
            SendVisualStateServerRpc(state, speed, horizontal, vertical, flying, freefalling, sliding, lateral,
                spinCount, spinDir, hasLeft, leftEnd, hasRight, rightEnd, reloading, reloadProgress,
                attacking, charging, atkProgress);
        }
    }

    [ServerRpc]
    void SetLocalNicknameServerRpc(string nickname)
    {
        string clean = string.IsNullOrWhiteSpace(nickname) ? "Scout" : nickname.Trim();
        if (clean.Length > 24) clean = clean.Substring(0, 24);
        Nickname.Value = new FixedString64Bytes(clean);
    }

    [ServerRpc]
    void SetSaviorPassiveServerRpc(bool hasSavior)
    {
        HasSaviorPassive.Value = hasSavior;
    }

    public void SyncLocalProgressionToServer()
    {
        if (!IsOwner || !IsSpawned) return;
        int grade = AOTProgression.GetOverallGrade();
        int level = AOTSkillSystem.Level;
        if (OverallGrade.Value == grade && PlayerLevel.Value == level) return;
        SetProgressionServerRpc(grade, level);
    }

    public void SyncTitanLocomotion(float moveX, float moveY, bool moving, bool grounded)
    {
        if (!IsOwner || !IsSpawned) return;

        moveX = Mathf.Clamp(moveX, -1f, 1f);
        moveY = Mathf.Clamp(moveY, -1f, 1f);
        if (hasSubmittedTitanLocomotion &&
            Mathf.Abs(moveX - lastSubmittedTitanLocomotionX) < 0.08f &&
            Mathf.Abs(moveY - lastSubmittedTitanLocomotionY) < 0.08f &&
            moving == lastSubmittedTitanLocomotionActive &&
            grounded == lastSubmittedTitanLocomotionGrounded)
            return;

        hasSubmittedTitanLocomotion = true;
        lastSubmittedTitanLocomotionX = moveX;
        lastSubmittedTitanLocomotionY = moveY;
        lastSubmittedTitanLocomotionActive = moving;
        lastSubmittedTitanLocomotionGrounded = grounded;

        if (IsServer)
            ApplyTitanLocomotionOnServer(moveX, moveY, moving, grounded);
        else
            SyncTitanLocomotionServerRpc(moveX, moveY, moving, grounded);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    void SyncTitanLocomotionServerRpc(float moveX, float moveY, bool moving, bool grounded)
    {
        ApplyTitanLocomotionOnServer(moveX, moveY, moving, grounded);
    }

    void ApplyTitanLocomotionOnServer(float moveX, float moveY, bool moving, bool grounded)
    {
        if (!IsServer) return;
        TitanLocomotionX.Value = Mathf.Clamp(moveX, -1f, 1f);
        TitanLocomotionY.Value = Mathf.Clamp(moveY, -1f, 1f);
        TitanLocomotionActive.Value = moving;
        TitanLocomotionGrounded.Value = grounded;
    }

    [ServerRpc]
    void SetProgressionServerRpc(int grade, int level)
    {
        OverallGrade.Value = Mathf.Max(0, grade);
        PlayerLevel.Value = Mathf.Max(1, level);
    }

    [ServerRpc]
    void SendVisualStateServerRpc(int state, float speed, float horizontal, float vertical,
        bool flying, bool freefalling, bool sliding, float lateral, int spinCount, int spinDir,
        bool hasLeft, Vector3 leftEnd, bool hasRight, Vector3 rightEnd,
        bool reloading, float reloadProgress,
        bool attacking, bool charging, float atkProgress)
    {
        animatorState.Value = state;
        animatorSpeed.Value = Mathf.Clamp(speed, 0f, 3f);
        animatorHorizontal.Value = Mathf.Clamp(horizontal, -1f, 1f);
        animatorVertical.Value = Mathf.Clamp(vertical, -1f, 1f);
        flightPose.Value = flying;
        freefallPose.Value = freefalling;
        groundSliding.Value = sliding;
        flightLateral.Value = Mathf.Clamp(lateral, -1f, 1f);
        sideBoostSpinCounter.Value = spinCount;
        sideBoostSpinDirection.Value = (spinDir == -3 || spinDir == 3 || spinDir == 2) ? spinDir : (spinDir < 0 ? -1 : 1);
        leftCable.Value = hasLeft;
        leftCableEnd.Value = leftEnd;
        rightCable.Value = hasRight;
        rightCableEnd.Value = rightEnd;
        manualReloading.Value = reloading;
        manualReloadProgress.Value = Mathf.Clamp01(reloadProgress);
        attackActive.Value = attacking;
        attackCharging.Value = charging;
        attackProgress.Value = Mathf.Clamp01(atkProgress);
    }

    public void NotifyDownedFromDamage()
    {
        if ((!IsOwner && !IsServer) || Downed.Value || Dead.Value) return;
        if (IsServer) EnterDownedOnServer();
        else RequestEnterDownedServerRpc();
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    void RequestEnterDownedServerRpc()
    {
        EnterDownedOnServer();
    }

    void EnterDownedOnServer()
    {
        if (!IsServer || Downed.Value || Dead.Value) return;

        // Braun passive: block lethal damage once per mission, keep 50% HP without going down.
        if (SelectedFamily.Value == (int)AOTFamilyId.Braun && !serverBraunUsed)
        {
            serverBraunUsed = true;
            int keptHp = controller != null ? Mathf.Max(1, Mathf.RoundToInt(controller.maxHealth * 0.50f)) : 50;
            if (controller != null) controller.ReviveFromDowned(keptHp);
            Health.Value = keptHp;
            return;
        }

        // Yeager passive: auto-revive once per mission with 100% HP, gas, and blades.
        if (SelectedFamily.Value == (int)AOTFamilyId.Yeager && !serverYeagerUsed)
        {
            serverYeagerUsed = true;
            int fullHp = controller != null ? controller.maxHealth : 100;
            if (controller != null) controller.ReviveFromDowned(fullHp);
            Health.Value = fullHp;
            Downed.Value = false;
            Dead.Value = false;
            CompleteReviveClientRpc(fullHp);
            RefillGasAndBladesClientRpc();
            return;
        }

        CancelActiveReviveOnServer();
        Downed.Value = true;
        DownedRemaining.Value = DownedDuration;
        BeingRevived.Value = false;
        ReviveProgress.Value = 0f;
        ReviverClientId.Value = NoReviver;
        Health.Value = 0;
        if (controller != null) controller.SetDownedState(true);

        // Smith passive: if all connected players are now downed/dead, revive all downed teammates once per mission.
        TryTriggerSmithTeamSaveOnServer();
    }

    void TryTriggerSmithTeamSaveOnServer()
    {
        if (!IsServer || NetworkManager == null) return;
        AOTNetworkPlayer smithOwner = null;
        bool anyStanding = false;
        var allPlayers = new List<AOTNetworkPlayer>();
        foreach (NetworkClient client in NetworkManager.ConnectedClientsList)
        {
            if (client.PlayerObject == null) continue;
            AOTNetworkPlayer np = client.PlayerObject.GetComponent<AOTNetworkPlayer>();
            if (np == null) continue;
            allPlayers.Add(np);
            if (!np.Downed.Value && !np.Dead.Value)
                anyStanding = true;
            if (smithOwner == null && np.SelectedFamily.Value == (int)AOTFamilyId.Smith && !np.serverSmithUsed)
                smithOwner = np;
        }
        if (anyStanding || smithOwner == null) return;
        smithOwner.serverSmithUsed = true;
        for (int i = 0; i < allPlayers.Count; i++)
        {
            AOTNetworkPlayer np = allPlayers[i];
            if (!np.Downed.Value || np.Dead.Value) continue;
            np.CancelActiveReviveOnServer();
            np.Downed.Value = false;
            np.BeingRevived.Value = false;
            np.ReviveProgress.Value = 0f;
            np.ReviverClientId.Value = NoReviver;
            np.DownedRemaining.Value = DownedDuration;
            int restored = np.controller != null ? Mathf.Max(1, Mathf.RoundToInt(np.controller.maxHealth * 0.50f)) : 50;
            if (np.controller != null) np.controller.ReviveFromDowned(restored);
            np.Health.Value = restored;
            np.CompleteReviveClientRpc(restored);
        }
    }

    void UpdateServerDownedAndRevive()
    {
        if (!IsServer || !Downed.Value) return;

        if (BeingRevived.Value)
        {
            AOTNetworkPlayer reviver = FindPlayerByClientId(ReviverClientId.Value);
            bool validReviver = reviver != null && !reviver.Dead.Value && !reviver.Downed.Value &&
                                Vector3.Distance(reviver.transform.position, transform.position) <= ReviveRange;
            if (!validReviver)
            {
                CancelActiveReviveOnServer();
            }
            else
            {
                float effectiveDuration = ReviveDuration * (reviver.HasSaviorPassive.Value ? AOTSkillSystem.SaviorReviveDurationMultiplier : 1f);
                ReviveProgress.Value = Mathf.Clamp01(ReviveProgress.Value + Time.deltaTime / Mathf.Max(0.25f, effectiveDuration));
                if (ReviveProgress.Value >= 1f)
                {
                    CompleteReviveOnServer(reviver);
                    return;
                }
            }
        }

        DownedRemaining.Value = Mathf.Max(0f, DownedRemaining.Value - Time.deltaTime);
        if (DownedRemaining.Value <= 0f)
        {
            CancelActiveReviveOnServer();
            Downed.Value = false;
            Dead.Value = true;
            TriggerFinalDeathClientRpc();
        }
    }

    void CompleteReviveOnServer(AOTNetworkPlayer reviver)
    {
        if (!IsServer || !Downed.Value || reviver == null) return;
        reviver.ReviveCount.Value++;
        reviver.IsReviving.Value = false;
        Downed.Value = false;
        BeingRevived.Value = false;
        ReviveProgress.Value = 0f;
        ReviverClientId.Value = NoReviver;
        DownedRemaining.Value = DownedDuration;

        bool isGriceReviver = reviver.SelectedFamily.Value == (int)AOTFamilyId.Grice;
        int targetMax = controller != null ? controller.maxHealth : 100;
        int restored = isGriceReviver ? targetMax : Mathf.Max(35, targetMax / 2);
        Health.Value = restored;
        Dead.Value = false;
        CompleteReviveClientRpc(restored);

        // Grice passive: reviver heals 35% of their own max HP on a successful revive.
        if (isGriceReviver && reviver.controller != null && !reviver.Downed.Value && !reviver.Dead.Value)
        {
            int selfHeal = Mathf.Max(1, Mathf.RoundToInt(reviver.controller.maxHealth * 0.35f));
            reviver.controller.Heal(selfHeal);
            reviver.Health.Value = Mathf.Clamp(reviver.controller.currentHealth, 0, reviver.controller.maxHealth);
        }
    }

    public void SyncSelectedFamily(int familyId)
    {
        if (!IsOwner || !IsSpawned) return;
        if (IsServer) SelectedFamily.Value = familyId;
        else SetSelectedFamilyServerRpc(familyId);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    void SetSelectedFamilyServerRpc(int familyId)
    {
        SelectedFamily.Value = Mathf.Clamp(familyId, 0, (int)AOTFamilyId.Yeager);
    }

    [Rpc(SendTo.Owner)]
    void RefillGasAndBladesClientRpc()
    {
        if (odm != null) odm.RefillGas();
        AOTProgression.RefillBladesInstant();
    }

    public void NotifyStationReloadCompleted(bool hasSupplyHeal)
    {
        if (!IsOwner || !IsSpawned || Downed.Value || Dead.Value) return;
        if (IsServer) ApplyStationReloadHealingOnServer(hasSupplyHeal);
        else NotifyStationReloadCompletedServerRpc(hasSupplyHeal);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    void NotifyStationReloadCompletedServerRpc(bool hasSupplyHeal)
    {
        ApplyStationReloadHealingOnServer(hasSupplyHeal);
    }

    public void NotifyDamageTakenForObjectives()
    {
        if (!IsOwner || !IsSpawned) return;
        if (IsServer) TookDamageThisMission.Value = true;
        else NotifyDamageTakenServerRpc();
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    void NotifyDamageTakenServerRpc()
    {
        TookDamageThisMission.Value = true;
    }

    [Rpc(SendTo.Owner)]
    void GrantObjectiveRewardsClientRpc(int objectiveXp, int objectiveCredits, int serverCompletedMask, int serverFailedMask, bool wonTopKiller)
    {
        AOTOptionalObjectives.ApplyServerVerifiedRewards(objectiveXp, objectiveCredits, serverCompletedMask, serverFailedMask, wonTopKiller);
    }

    void ApplyStationReloadHealingOnServer(bool hasSupplyHeal)
    {
        if (!IsServer) return;
        UsedSupplyThisMission.Value = true;
        if (Downed.Value || Dead.Value || controller == null) return;

        // Blouse (+50%) and SupplyHeal (+25%) stack cleanly up to 75% max HP on the resupplying player.
        float selfHealPct = 0f;
        if (SelectedFamily.Value == (int)AOTFamilyId.Blouse) selfHealPct += 0.50f;
        if (hasSupplyHeal) selfHealPct += AOTSkillSystem.SupplyHealPercent;
        if (selfHealPct > 0f)
        {
            int amt = Mathf.Max(1, Mathf.RoundToInt(controller.maxHealth * selfHealPct));
            controller.Heal(amt);
            Health.Value = Mathf.Clamp(controller.currentHealth, 0, controller.maxHealth);
        }

        // Arlert passive: heals ALL OTHER living teammates by 30% max HP (never self, never revives).
        if (SelectedFamily.Value == (int)AOTFamilyId.Arlert && NetworkManager != null)
        {
            foreach (NetworkClient client in NetworkManager.ConnectedClientsList)
            {
                if (client.PlayerObject == null) continue;
                AOTNetworkPlayer teammate = client.PlayerObject.GetComponent<AOTNetworkPlayer>();
                if (teammate == null || teammate == this || teammate.Downed.Value || teammate.Dead.Value || teammate.controller == null)
                    continue;
                int teamHeal = Mathf.Max(1, Mathf.RoundToInt(teammate.controller.maxHealth * 0.30f));
                teammate.controller.Heal(teamHeal);
                teammate.Health.Value = Mathf.Clamp(teammate.controller.currentHealth, 0, teammate.controller.maxHealth);
            }
        }
    }

    public bool TryUseInstantRevive()
    {
        if (!IsOwner || !IsSpawned || Downed.Value || Dead.Value) return false;
        AOTNetworkPlayer target = FindNearestDownedTeammate();
        if (target == null) return false;
        target.RequestInstantReviveServerRpc();
        return true;
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    void RequestInstantReviveServerRpc(RpcParams rpcParams = default)
    {
        if (!Downed.Value || Dead.Value) return;
        ulong senderId = rpcParams.Receive.SenderClientId;
        if (senderId == OwnerClientId) return;

        AOTNetworkPlayer reviver = FindPlayerByClientId(senderId);
        if (reviver == null || reviver.Dead.Value || reviver.Downed.Value) return;
        if (Vector3.Distance(reviver.transform.position, transform.position) > ReviveRange) return;
        if (Time.time < reviver.serverInstantReviveReadyAt) return;

        AOTSkillDefinition def = AOTSkillSystem.GetDefinition(AOTSkillId.InstantRevive);
        float cd = def != null ? def.CooldownSeconds : 25f;
        reviver.serverInstantReviveReadyAt = Time.time + cd;
        CompleteReviveOnServer(reviver);
    }

    public void ActivateWeakPointSense()
    {
        if (!IsOwner || !IsSpawned || Downed.Value || Dead.Value) return;
        if (IsServer) ApplyWeakPointSenseOnServer();
        else RequestWeakPointSenseServerRpc();
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    void RequestWeakPointSenseServerRpc()
    {
        ApplyWeakPointSenseOnServer();
    }

    void ApplyWeakPointSenseOnServer()
    {
        if (!IsServer || Downed.Value || Dead.Value) return;
        double now = NetworkManager != null ? NetworkManager.ServerTime.Time : Time.timeAsDouble;
        if (now < serverWeakPointSenseReadyAt) return;

        AOTSkillDefinition def = AOTSkillSystem.GetDefinition(AOTSkillId.WeakPointSense);
        float cd = def != null ? def.CooldownSeconds : 18f;
        serverWeakPointSenseReadyAt = now + Mathf.Max(1f, cd - 0.5f);

        float rangeSqr = AOTSkillSystem.WeakPointSenseRange * AOTSkillSystem.WeakPointSenseRange;
        Vector3 origin = transform.position;
        var titans = TitanHealth.ActiveTitans;
        for (int i = 0; i < titans.Count; i++)
        {
            TitanHealth titan = titans[i];
            if (titan == null || titan.IsDead || !titan.gameObject.activeInHierarchy)
                continue;
            if ((titan.transform.position - origin).sqrMagnitude > rangeSqr)
                continue;
            AOTNetworkTitan netTitan = titan.GetComponent<AOTNetworkTitan>();
            if (netTitan != null && netTitan.IsSpawned)
                netTitan.ApplyWeakPointMarkOnServer(AOTSkillSystem.WeakPointSenseDuration);
        }
    }

    public void ActivateDeadlyStrike()
    {
        if (!IsOwner || !IsSpawned || Downed.Value || Dead.Value) return;
        if (IsServer) ApplyDeadlyStrikeOnServer();
        else RequestDeadlyStrikeServerRpc();
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    void RequestDeadlyStrikeServerRpc()
    {
        ApplyDeadlyStrikeOnServer();
    }

    void ApplyDeadlyStrikeOnServer()
    {
        if (!IsServer || Downed.Value || Dead.Value) return;
        double now = NetworkManager != null ? NetworkManager.ServerTime.Time : Time.timeAsDouble;
        if (now < serverDeadlyStrikeReadyAt) return;

        serverDeadlyStrikeReadyAt = now + Mathf.Max(1f, AOTSkillSystem.DeadlyStrikeCooldown - 0.5f);
        serverDeadlyStrikeReady = true;
    }

    public bool TryConsumeDeadlyStrikeOnServer()
    {
        if (!IsServer || !serverDeadlyStrikeReady) return false;
        serverDeadlyStrikeReady = false;
        return true;
    }

    public void ActivateLastGas()
    {
        if (!IsOwner || !IsSpawned || Downed.Value || Dead.Value) return;
        if (IsServer) ApplyLastGasOnServer();
        else RequestLastGasServerRpc();
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    void RequestLastGasServerRpc()
    {
        ApplyLastGasOnServer();
    }

    void ApplyLastGasOnServer()
    {
        if (!IsServer || Downed.Value || Dead.Value) return;
        double now = NetworkManager != null ? NetworkManager.ServerTime.Time : Time.timeAsDouble;
        if (now < serverLastGasReadyAt) return;

        serverLastGasReadyAt = now + Mathf.Max(1f, AOTSkillSystem.LastGasCooldown - 0.5f);
        LastGasExpiresAt.Value = now + AOTSkillSystem.LastGasDuration;
    }

    public bool TryRequestLifeSupport()
    {
        if (!IsOwner || !IsSpawned || Downed.Value || Dead.Value || controller == null) return false;
        if (controller.currentHealth >= controller.maxHealth) return false;
        if (lifeSupportPending && Time.unscaledTime < lifeSupportPendingUntil) return false;

        if (IsServer)
        {
            ApplyLifeSupportOnServer();
            return true;
        }

        lifeSupportPending = true;
        lifeSupportPendingUntil = Time.unscaledTime + 3f;
        RequestLifeSupportServerRpc();
        return true;
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    void RequestLifeSupportServerRpc()
    {
        ApplyLifeSupportOnServer();
    }

    void ApplyLifeSupportOnServer()
    {
        if (!IsServer || Downed.Value || Dead.Value || controller == null)
        {
            if (IsServer) NotifyLifeSupportResult(false, 0);
            return;
        }

        double now = NetworkManager != null ? NetworkManager.ServerTime.Time : Time.timeAsDouble;
        if (now < serverLifeSupportReadyAt || controller.currentHealth >= controller.maxHealth)
        {
            NotifyLifeSupportResult(false, 0);
            return;
        }

        int healAmount = Mathf.Max(1, Mathf.RoundToInt(controller.maxHealth * AOTSkillSystem.LifeSupportHealPercent));
        int healed = controller.Heal(healAmount);
        if (healed <= 0)
        {
            NotifyLifeSupportResult(false, 0);
            return;
        }

        serverLifeSupportReadyAt = now + Mathf.Max(1f, AOTSkillSystem.LifeSupportCooldown - 0.5f);
        Health.Value = Mathf.Clamp(controller.currentHealth, 0, controller.maxHealth);
        NotifyLifeSupportResult(true, healed);
    }

    void NotifyLifeSupportResult(bool succeeded, int healedAmount)
    {
        if (IsOwner)
            HandleLifeSupportResolved(succeeded, healedAmount);
        else
            NotifyLifeSupportResultClientRpc(succeeded, healedAmount);
    }

    [Rpc(SendTo.Owner)]
    void NotifyLifeSupportResultClientRpc(bool succeeded, int healedAmount)
    {
        HandleLifeSupportResolved(succeeded, healedAmount);
    }

    void HandleLifeSupportResolved(bool succeeded, int healedAmount)
    {
        lifeSupportPending = false;
        AOTSkillEffects skillEffects = FindAnyObjectByType<AOTSkillEffects>();
        if (skillEffects != null)
            skillEffects.OnLifeSupportResolved(succeeded, healedAmount);
    }

    void CancelActiveReviveOnServer()
    {
        if (ReviverClientId.Value != NoReviver)
        {
            AOTNetworkPlayer reviver = FindPlayerByClientId(ReviverClientId.Value);
            if (reviver != null) reviver.IsReviving.Value = false;
        }
        BeingRevived.Value = false;
        ReviveProgress.Value = 0f;
        ReviverClientId.Value = NoReviver;
    }

    [ClientRpc]
    void CompleteReviveClientRpc(int restoredHealth)
    {
        if (IsOwner)
            ExitSpectator();
        if (controller != null)
            controller.ReviveFromDowned(restoredHealth);
    }

    [ClientRpc]
    void TriggerFinalDeathClientRpc()
    {
        if (controller != null)
            controller.Die();
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    void RequestStartReviveServerRpc(RpcParams rpcParams = default)
    {
        if (!Downed.Value || Dead.Value) return;
        ulong senderId = rpcParams.Receive.SenderClientId;
        if (senderId == OwnerClientId) return;
        if (BeingRevived.Value && ReviverClientId.Value != senderId) return;

        AOTNetworkPlayer reviver = FindPlayerByClientId(senderId);
        if (reviver == null || reviver.Dead.Value || reviver.Downed.Value) return;
        if (Vector3.Distance(reviver.transform.position, transform.position) > ReviveRange) return;

        BeingRevived.Value = true;
        ReviverClientId.Value = senderId;
        reviver.IsReviving.Value = true;
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    void RequestCancelReviveServerRpc(RpcParams rpcParams = default)
    {
        ulong senderId = rpcParams.Receive.SenderClientId;
        if (BeingRevived.Value && ReviverClientId.Value == senderId)
            CancelActiveReviveOnServer();
    }

    void UpdateLocalReviveInput()
    {
        if (AOTGameRuntime.IsMenuOpen || TitanPauseMenu.IsLocalPaused || Downed.Value || Dead.Value)
        {
            CancelLocalReviveIfActive();
            nearbyDownedTeammate = null;
            return;
        }

        nearbyDownedTeammate = FindNearestDownedTeammate();
        bool wantsHold = nearbyDownedTeammate != null && Input.GetKey(KeyCode.F);

        if (wantsHold)
        {
            if (!holdingLocalRevive || localReviveTargetId != nearbyDownedTeammate.OwnerClientId)
            {
                CancelLocalReviveIfActive();
                holdingLocalRevive = true;
                localReviveTargetId = nearbyDownedTeammate.OwnerClientId;
                nearbyDownedTeammate.RequestStartReviveServerRpc();
            }
        }
        else if (holdingLocalRevive)
        {
            CancelLocalReviveIfActive();
        }
    }

    void CancelLocalReviveIfActive()
    {
        if (!holdingLocalRevive) return;
        AOTNetworkPlayer target = FindPlayerByClientId(localReviveTargetId);
        if (target != null) target.RequestCancelReviveServerRpc();
        holdingLocalRevive = false;
        localReviveTargetId = NoReviver;
    }

    AOTNetworkPlayer FindNearestDownedTeammate()
    {
        if (NetworkManager == null || !NetworkManager.IsListening) return null;
        AOTNetworkPlayer best = null;
        float bestDist = ReviveRange;
        foreach (NetworkClient client in NetworkManager.ConnectedClientsList)
        {
            if (client.PlayerObject == null) continue;
            AOTNetworkPlayer candidate = client.PlayerObject.GetComponent<AOTNetworkPlayer>();
            if (candidate == null || candidate == this || !candidate.Downed.Value || candidate.Dead.Value) continue;
            float dist = Vector3.Distance(transform.position, candidate.transform.position);
            if (dist <= bestDist)
            {
                bestDist = dist;
                best = candidate;
            }
        }
        return best;
    }

    AOTNetworkPlayer FindPlayerByClientId(ulong clientId)
    {
        if (clientId == NoReviver || NetworkManager == null) return null;
        if (NetworkManager.ConnectedClients.TryGetValue(clientId, out NetworkClient client) &&
            client.PlayerObject != null)
            return client.PlayerObject.GetComponent<AOTNetworkPlayer>();
        return null;
    }

    void UpdateSpectator()
    {
        bool shouldSpectate = (Downed.Value || Dead.Value) && !AOTGameRuntime.IsMenuOpen;
        if (!shouldSpectate)
        {
            if (spectating) ExitSpectator();
            return;
        }

        if (!spectating)
        {
            spectating = true;
            spectatorCam = (playerCameras != null && playerCameras.Length > 0 && playerCameras[0] != null)
                ? playerCameras[0]
                : (controller != null ? controller.GetComponentInChildren<Camera>(true) : null);
            if (spectatorCam != null && !spectatorCamSaved)
            {
                spectatorCamOrigParent = spectatorCam.transform.parent;
                spectatorCamOrigLocalPos = spectatorCam.transform.localPosition;
                spectatorCamOrigLocalRot = spectatorCam.transform.localRotation;
                spectatorCamSaved = true;
            }
            spectateTargetClientId = NoReviver;
            spectateTargetName = string.Empty;
        }

        // Gather eligible living teammates (never self).
        var aliveTargets = FindAliveSpectateTargets();
        if (aliveTargets.Count == 0)
        {
            spectatorNoTargets = true;
            spectateTargetClientId = NoReviver;
            spectateTargetName = string.Empty;
            return;
        }

        spectatorNoTargets = false;
        int currentIndex = -1;
        for (int i = 0; i < aliveTargets.Count; i++)
        {
            if (aliveTargets[i].OwnerClientId == spectateTargetClientId)
            {
                currentIndex = i;
                break;
            }
        }

        // Auto-switch if current target died, went downed, or disconnected.
        if (currentIndex < 0)
            currentIndex = 0;

        if (!TitanPauseMenu.IsLocalPaused && !AOTMultiplayer.IsRosterVisible)
        {
            if (Input.GetMouseButtonDown(0))
                currentIndex = (currentIndex + 1) % aliveTargets.Count;
            else if (Input.GetMouseButtonDown(1))
                currentIndex = (currentIndex - 1 + aliveTargets.Count) % aliveTargets.Count;
        }

        AOTNetworkPlayer target = aliveTargets[currentIndex];
        spectateTargetClientId = target.OwnerClientId;
        spectateTargetName = string.IsNullOrEmpty(target.DisplayName) ? "Scout" : target.DisplayName;
        ApplySpectatorCamera(target);
    }

    System.Collections.Generic.List<AOTNetworkPlayer> FindAliveSpectateTargets()
    {
        var list = new System.Collections.Generic.List<AOTNetworkPlayer>(AOTMultiplayer.PartyCapacity);
        if (NetworkManager == null || !NetworkManager.IsListening) return list;

        IReadOnlyList<ulong> ids = NetworkManager.ConnectedClientsIds;
        for (int i = 0; i < ids.Count; i++)
        {
            if (!NetworkManager.ConnectedClients.TryGetValue(ids[i], out NetworkClient client) ||
                client.PlayerObject == null) continue;
            AOTNetworkPlayer candidate = client.PlayerObject.GetComponent<AOTNetworkPlayer>();
            if (candidate == null || !candidate.IsSpawned) continue;
            // Allow watching alive teammates AND self when downed/dead.
            if (candidate != this && (candidate.Dead.Value || candidate.Downed.Value)) continue;
            list.Add(candidate);
        }
        return list;
    }

    void ApplySpectatorCamera(AOTNetworkPlayer target)
    {
        if (spectatorCam == null || target == null) return;

        Transform t = target.transform;
        Vector3 focus = t.position + Vector3.up * 1.55f;

        // Follow behind the target's facing direction with smooth damping.
        float targetYaw = t.eulerAngles.y;
        spectatorYaw = Mathf.LerpAngle(spectatorYaw, targetYaw, Mathf.Clamp01(Time.unscaledDeltaTime * 7f));
        Quaternion orbit = Quaternion.Euler(spectatorPitch, spectatorYaw, 0f);
        float desiredDist = 4.6f;
        Vector3 desiredPos = focus - (orbit * Vector3.forward) * desiredDist;

        // Pull camera closer if a solid wall sits between target and camera.
        if (Physics.Linecast(focus, desiredPos, out RaycastHit hit,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
        {
            if (hit.transform != null && !hit.transform.IsChildOf(target.transform) && !hit.transform.IsChildOf(transform))
                desiredPos = hit.point + hit.normal * 0.25f;
        }

        if (spectatorCam.transform.parent != null)
            spectatorCam.transform.SetParent(null, true);
        spectatorCam.transform.position = Vector3.Lerp(spectatorCam.transform.position, desiredPos,
            Mathf.Clamp01(Time.unscaledDeltaTime * 12f));
        spectatorCam.transform.rotation = Quaternion.LookRotation((focus - spectatorCam.transform.position).normalized, Vector3.up);
        spectatorCam.enabled = true;
    }

    void ExitSpectator()
    {
        spectating = false;
        spectatorNoTargets = false;
        spectateTargetClientId = NoReviver;
        spectateTargetName = string.Empty;

        if (spectatorCam != null && spectatorCamSaved)
        {
            spectatorCam.transform.SetParent(spectatorCamOrigParent, false);
            spectatorCam.transform.localPosition = spectatorCamOrigLocalPos;
            spectatorCam.transform.localRotation = spectatorCamOrigLocalRot;
            spectatorCamSaved = false;
        }
    }

    void OnGUI()
    {
        if (!IsOwner || !IsSpawned || AOTGameRuntime.IsMenuOpen) return;
        if (AOTMultiplayer.IsRosterVisible) return;

        float cx = Screen.width * 0.5f;
        if (Downed.Value)
        {
            float w = 360f, h = 68f;
            float y = Screen.height * 0.68f;
            GUI.color = new Color(0.05f, 0.04f, 0.04f, 0.88f);
            GUI.DrawTexture(new Rect(cx - w * 0.5f, y, w, h), Texture2D.whiteTexture);
            GUI.color = Color.white;
            string label = BeingRevived.Value
                ? "CANLANDIRILIYORSUN… " + Mathf.RoundToInt(ReviveProgress.Value * 100f) + "%"
                : "YERE DÜŞTÜN  /  " + Mathf.CeilToInt(DownedRemaining.Value) + "s";
            GUI.Label(new Rect(cx - w * 0.5f + 14f, y + 10f, w - 28f, 26f), label, GUI.skin.label);
            float fill = BeingRevived.Value ? ReviveProgress.Value : Mathf.Clamp01(DownedRemaining.Value / DownedDuration);
            GUI.color = BeingRevived.Value ? new Color(0.25f, 0.82f, 0.45f) : new Color(0.85f, 0.2f, 0.18f);
            GUI.DrawTexture(new Rect(cx - w * 0.5f + 14f, y + 42f, (w - 28f) * fill, 12f), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }
        else if (nearbyDownedTeammate != null)
        {
            float w = 320f, h = 64f;
            float y = Screen.height * 0.68f;
            GUI.color = new Color(0.04f, 0.05f, 0.06f, 0.88f);
            GUI.DrawTexture(new Rect(cx - w * 0.5f, y, w, h), Texture2D.whiteTexture);
            GUI.color = Color.white;
            string label = nearbyDownedTeammate.BeingRevived.Value
                ? "CANLANDIRILIYOR… " + Mathf.RoundToInt(nearbyDownedTeammate.ReviveProgress.Value * 100f) + "%"
                : "F BASILI TUT  /  CANLANDIR";
            GUI.Label(new Rect(cx - w * 0.5f + 14f, y + 10f, w - 28f, 24f), label, GUI.skin.label);
            if (nearbyDownedTeammate.BeingRevived.Value)
            {
                GUI.color = new Color(0.25f, 0.82f, 0.45f);
                GUI.DrawTexture(new Rect(cx - w * 0.5f + 14f, y + 40f,
                    (w - 28f) * Mathf.Clamp01(nearbyDownedTeammate.ReviveProgress.Value), 12f), Texture2D.whiteTexture);
                GUI.color = Color.white;
            }
        }

        if (spectating)
        {
            float sw = 380f;
            float sh = spectatorNoTargets ? 58f : 78f;
            float sy = Screen.height - sh - 28f;
            float sx = cx - sw * 0.5f;

            GUI.color = new Color(0.88f, 0.68f, 0.30f, 0.65f);
            GUI.DrawTexture(new Rect(sx - 1f, sy - 1f, sw + 2f, sh + 2f), Texture2D.whiteTexture);
            GUI.color = new Color(0.05f, 0.06f, 0.075f, 0.92f);
            GUI.DrawTexture(new Rect(sx, sy, sw, sh), Texture2D.whiteTexture);

            GUIStyle eyebrow = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            eyebrow.normal.textColor = new Color(0.88f, 0.68f, 0.30f, 1f);

            GUIStyle nameStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 18,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            nameStyle.normal.textColor = Color.white;

            GUIStyle hintStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                alignment = TextAnchor.MiddleCenter
            };
            hintStyle.normal.textColor = new Color(0.72f, 0.76f, 0.80f, 1f);

            GUI.color = Color.white;
            if (spectatorNoTargets)
            {
                GUI.Label(new Rect(sx + 10f, sy + 14f, sw - 20f, 30f), "HAYATTA KALAN OYUNCU BEKLENİYOR…", eyebrow);
            }
            else
            {
                string headerLabel = spectateTargetClientId == OwnerClientId ? "KENDİNİ İZLİYORSUN" : "İZLENİYOR";
                GUI.Label(new Rect(sx + 10f, sy + 6f, sw - 20f, 18f), headerLabel, eyebrow);
                GUI.Label(new Rect(sx + 10f, sy + 24f, sw - 20f, 28f), spectateTargetName, nameStyle);
                GUI.Label(new Rect(sx + 10f, sy + 52f, sw - 20f, 20f), "Sol Tık: Sonraki  •  Sağ Tık: Önceki", hintStyle);
            }
        }
    }

    public void BroadcastMissionResultsFromServer(bool success, float elapsedSeconds, int teamKills, int targetTitans)
    {
        if (!IsServer || NetworkManager == null) return;
        int teamScore = 0;
        int maxPartyKills = 0;
        foreach (NetworkClient client in NetworkManager.ConnectedClientsList)
        {
            if (client.PlayerObject == null) continue;
            AOTNetworkPlayer p = client.PlayerObject.GetComponent<AOTNetworkPlayer>();
            if (p == null) continue;
            if (p.MissionKills.Value > maxPartyKills) maxPartyKills = p.MissionKills.Value;
        }
        var sb = new System.Text.StringBuilder(256);
        var rowsSb = new System.Text.StringBuilder(200);
        foreach (NetworkClient client in NetworkManager.ConnectedClientsList)
        {
            if (client.PlayerObject == null) continue;
            AOTNetworkPlayer player = client.PlayerObject.GetComponent<AOTNetworkPlayer>();
            if (player == null) continue;
            string cleanName = string.IsNullOrEmpty(player.DisplayName) ? "Scout" : player.DisplayName;
            cleanName = cleanName.Replace("|", "").Replace(";", "").Replace("~", "");
            int kills = player.MissionKills.Value;
            int revives = player.ReviveCount.Value;
            int score = AOTProgression.CalculateContributionScore(kills, revives);
            teamScore += score;
            if (rowsSb.Length > 0) rowsSb.Append(';');
            rowsSb.Append(cleanName).Append('~').Append(kills).Append('~').Append(revives).Append('~').Append(score);

            AOTOptionalObjectives.EvaluatePlayerOnServer(success, AOTProgression.SelectedMission,
                teamKills, targetTitans, kills, maxPartyKills,
                player.TookDamageThisMission.Value, player.UsedSupplyThisMission.Value,
                out int compMask, out int failMask, out bool wonTopKiller,
                out int objXp, out int objCr);
            if (player.IsOwner)
                AOTOptionalObjectives.ApplyServerVerifiedRewards(objXp, objCr, compMask, failMask, wonTopKiller);
            else
                player.GrantObjectiveRewardsClientRpc(objXp, objCr, compMask, failMask, wonTopKiller);
        }
        sb.Append(success ? '1' : '0').Append('|')
          .Append(elapsedSeconds.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)).Append('|')
          .Append(teamKills).Append('|')
          .Append(targetTitans).Append('|')
          .Append(teamScore).Append('|')
          .Append(rowsSb);
        BroadcastMissionResultsClientRpc(new FixedString512Bytes(sb.ToString()));
    }

    [ClientRpc]
    void BroadcastMissionResultsClientRpc(FixedString512Bytes payload)
    {
        string raw = payload.ToString();
        string[] parts = raw.Split('|');
        if (parts.Length < 6) return;

        AOTMissionResultSnapshot snapshot = new AOTMissionResultSnapshot
        {
            success = parts[0] == "1",
            elapsedSeconds = float.TryParse(parts[1], System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out float elapsed) ? elapsed : 0f,
            teamKills = int.TryParse(parts[2], out int tk) ? tk : 0,
            targetTitans = int.TryParse(parts[3], out int tt) ? tt : 0,
            teamScore = int.TryParse(parts[4], out int ts) ? ts : 0
        };

        if (!string.IsNullOrEmpty(parts[5]))
        {
            string[] rowTokens = parts[5].Split(';');
            for (int i = 0; i < rowTokens.Length; i++)
            {
                string[] cols = rowTokens[i].Split('~');
                if (cols.Length < 4) continue;
                snapshot.players.Add(new AOTMissionResultRow
                {
                    nickname = cols[0],
                    kills = int.TryParse(cols[1], out int k) ? k : 0,
                    revives = int.TryParse(cols[2], out int r) ? r : 0,
                    score = int.TryParse(cols[3], out int s) ? s : 0
                });
            }
        }

        AOTProgression.SetLatestMultiplayerResults(snapshot);
        AOTGameRuntime.ApplySyncedMissionResults(snapshot.success);
    }

    [ClientRpc]
    public void StartMissionClientRpc(int missionRank, int objectivesMask)
    {
        lastMissionKills = 0;
        holdingLocalRevive = false;
        localReviveTargetId = NoReviver;
        AOTProgression.ClearLatestMultiplayerResults();
        Time.timeScale = 1f;
        AOTProgression.BeginMission((AOTMissionRank)Mathf.Clamp(missionRank, 0, 4));
        AOTOptionalObjectives.ApplySyncedMask(objectivesMask);
        if (IsOwner) SetSaviorPassiveServerRpc(AOTSkillSystem.HasSavior);
        if (IsServer) MissionElapsedSynced.Value = 0f;
    }

    [ClientRpc]
    void FinishMissionClientRpc(bool success)
    {
        AOTProgression.FinishMission(success);
    }

    public void RecordKillOnServer()
    {
        if (!IsServer) return;
        MissionKills.Value++;
        CurrentStreak.Value++;
    }

    public void RecordDeathOnServer()
    {
        if (!IsServer || CurrentStreak.Value <= 0) return;
        LastDeathStreak.Value = CurrentStreak.Value;
        CurrentStreak.Value = 0;
    }

    public void AwardKillToOwnerOnServer()
    {
        if (IsServer) RecordKillOnServer();
    }

    public void SetPartyKillsOnServer(int count)
    {
        if (IsServer) PartyTitanKills.Value = Mathf.Max(0, count);
    }

    public void ResetMissionScoreOnServer()
    {
        if (!IsServer) return;
        MissionKills.Value = 0;
        CurrentStreak.Value = 0;
        LastDeathStreak.Value = 0;
        ReviveCount.Value = 0;
        TookDamageThisMission.Value = false;
        UsedSupplyThisMission.Value = false;
        Downed.Value = false;
        DownedRemaining.Value = DownedDuration;
        BeingRevived.Value = false;
        ReviveProgress.Value = 0f;
        ReviverClientId.Value = NoReviver;
        IsReviving.Value = false;
    }

    public void StartMissionForParty(int missionRank)
    {
        if (!IsServer) return;
        AOTMultiplayer.BeginPartyMissionSpawn();
        AOTMultiplayer.ResetPartyMissionStats();
        AOTOptionalObjectives.Clear();
        int objectivesMask = AOTOptionalObjectives.GenerateForMission((AOTMissionRank)Mathf.Clamp(missionRank, 0, 4), true);
        Time.timeScale = 1f;
        StartMissionClientRpc(missionRank, objectivesMask);
        NetworkManager.SceneManager.LoadScene("ShiganshinaDistrict", UnityEngine.SceneManagement.LoadSceneMode.Single);
    }

    // -------------------------------------------------------------------------
    // Yeager Attack Titan Shifter — Server-Authoritative Multiplayer Sync
    // -------------------------------------------------------------------------

    void UpdateServerTitanShifter()
    {
        if (!IsServer) return;

        if (!AOTProgression.MissionActive || Dead.Value || Downed.Value)
        {
            if (IsTitanShifted.Value)
                RevertTitanOnServer();
            return;
        }

        if (!IsTitanShifted.Value)
            return;

        float dt = Time.deltaTime;

        AOTAttackTitanShifter shifter = GetComponent<AOTAttackTitanShifter>();
        float drain = shifter != null ? shifter.shifterDrainPerSecond : 1.15f;
        if (TitanHardeningActive.Value)
            drain += shifter != null ? shifter.hardeningExtraDrainPerSecond : 3.25f;
        ShifterCharge.Value = Mathf.Max(0f, ShifterCharge.Value - drain * dt);
        if (ShifterCharge.Value <= 0f)
            RevertTitanOnServer();
    }

    public void NotifyHumanDamageForShifter(float damage)
    {
        if (!IsOwner || !IsSpawned || damage <= 0f) return;
        if (IsServer) AddShifterChargeOnServer(damage);
        else NotifyHumanDamageForShifterServerRpc(damage);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    void NotifyHumanDamageForShifterServerRpc(float damage)
    {
        AddShifterChargeOnServer(damage);
    }

    void AddShifterChargeOnServer(float damage)
    {
        if (!IsServer || SelectedFamily.Value != (int)AOTFamilyId.Yeager || IsTitanShifted.Value) return;
        if (damage <= 0f || Dead.Value || Downed.Value) return;
        AOTAttackTitanShifter shifter = GetComponent<AOTAttackTitanShifter>();
        float req = shifter != null ? Mathf.Max(1f, shifter.damagePerFullCharge) : 36f;
        float gain = (Mathf.Clamp(damage, 0f, 5000f) / req) * 100f;
        ShifterCharge.Value = Mathf.Clamp(ShifterCharge.Value + gain, 0f, 100f);
    }

    public void RequestTitanTransform()
    {
        if (!IsOwner || !IsSpawned) return;
        if (IsServer) TransformToTitanOnServer();
        else RequestTitanTransformServerRpc();
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    void RequestTitanTransformServerRpc()
    {
        TransformToTitanOnServer();
    }

    void TransformToTitanOnServer()
    {
        if (!IsServer || IsTitanShifted.Value || Dead.Value || Downed.Value) return;
        if (SelectedFamily.Value != (int)AOTFamilyId.Yeager) return;
        if (ShifterCharge.Value < 99.9f) return;

        IsTitanShifted.Value = true;
        ShifterCharge.Value = 100f;
        TitanHardeningActive.Value = false;
        TitanActionType.Value = 6; // dedicated transformation VFX (not roar sphere)
        TitanActionCounter.Value++;

        if (controller != null)
        {
            controller.currentHealth = controller.maxHealth;
            Health.Value = controller.maxHealth;
        }
    }

    public void RequestTitanRevert()
    {
        if (!IsOwner || !IsSpawned) return;
        if (IsServer) RevertTitanOnServer();
        else RequestTitanRevertServerRpc();
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    void RequestTitanRevertServerRpc()
    {
        RevertTitanOnServer();
    }

    void RevertTitanOnServer()
    {
        if (!IsServer || !IsTitanShifted.Value) return;
        IsTitanShifted.Value = false;
        TitanHardeningActive.Value = false;

        if (controller != null)
        {
            controller.currentHealth = controller.maxHealth;
            Health.Value = controller.maxHealth;
        }
    }

    public void RequestTitanSkill(byte skillCode)
    {
        if (!IsOwner || !IsSpawned || !IsTitanShifted.Value) return;
        if (IsServer) ExecuteTitanSkillOnServer(skillCode);
        else RequestTitanSkillServerRpc(skillCode);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    void RequestTitanSkillServerRpc(byte skillCode)
    {
        ExecuteTitanSkillOnServer(skillCode);
    }

    void ExecuteTitanSkillOnServer(byte skillCode)
    {
        if (!IsServer || !IsTitanShifted.Value || Dead.Value || Downed.Value) return;
        AOTAttackTitanShifter shifter = GetComponent<AOTAttackTitanShifter>();
        float now = Time.time;

        // 1 = Roar, 2 = Kick, 3 = Hardening, 10 = PunchL, 11 = PunchR
        if (skillCode == 1)
        {
            float cd = shifter != null ? shifter.roarCooldown : 12f;
            if (now < serverRoarReadyAt) return;
            serverRoarReadyAt = now + Mathf.Max(0.5f, cd - 0.3f);

            float radius = shifter != null ? shifter.roarRadius : 28f;
            float gainPerHit = shifter != null ? shifter.roarShifterGainPerHit : 1.5f;
            StartCoroutine(ServerRoarPulseCoroutine(radius, gainPerHit));

            TitanActionType.Value = 1;
            TitanActionCounter.Value++;
        }
        else if (skillCode == 2)
        {
            float cd = shifter != null ? shifter.kickCooldown : 7f;
            if (now < serverKickReadyAt) return;
            serverKickReadyAt = now + Mathf.Max(0.5f, cd - 0.3f);

            TitanActionType.Value = 2;
            TitanActionCounter.Value++;
            float impactDelay = shifter != null ? Mathf.Clamp(shifter.kickHitDelay, 0.05f, 0.8f) : 0.36f;
            StartCoroutine(ResolveAttackTitanMeleeAfterDelay(skillCode, impactDelay));
        }
        else if (skillCode == 3)
        {
            if (now < serverHardeningReadyAt) return;
            serverHardeningReadyAt = now + 0.4f;
            bool nextState = !TitanHardeningActive.Value;
            TitanHardeningActive.Value = nextState;
        }
        else if (skillCode == 10 || skillCode == 11)
        {
            float cd = shifter != null ? shifter.punchCooldown : 0.85f;
            if (now < serverPunchReadyAt) return;
            serverPunchReadyAt = now + Mathf.Max(0.2f, cd - 0.1f);

            TitanActionType.Value = skillCode == 10 ? (byte)3 : (byte)4;
            TitanActionCounter.Value++;
            float impactDelay = shifter != null ? Mathf.Clamp(shifter.punchHitDelay, 0.05f, 0.8f) : 0.22f;
            StartCoroutine(ResolveAttackTitanMeleeAfterDelay(skillCode, impactDelay));
        }
        else if (skillCode == 12)
        {
            TitanActionType.Value = 5; // jump takeoff sync
            TitanActionCounter.Value++;
        }
    }

    System.Collections.IEnumerator ResolveAttackTitanMeleeAfterDelay(byte skillCode, float delay)
    {
        yield return new WaitForSeconds(delay);
        if (!IsServer || !IsTitanShifted.Value || Dead.Value || Downed.Value) yield break;

        AOTAttackTitanShifter shifter = GetComponent<AOTAttackTitanShifter>();
        if (skillCode == 2)
        {
            float range = shifter != null ? shifter.kickRange : 13.5f;
            float radius = shifter != null ? shifter.kickRadius : 6.0f;
            float baseDamage = shifter != null ? shifter.kickDamage : 55f;
            float kickDamage = TitanHardeningActive.Value ? 99999f : baseDamage;
            Vector3 hitCenter = transform.position + transform.forward * (range * 0.55f);
            ApplyServerTitanAreaDamage(hitCenter, radius, kickDamage);

            // House damage is restricted to the animated foot's contact point.
            if (shifter != null)
                ReplicateAttackTitanHouseDestruction(shifter.DestroyNearbyHousesAtKickContact());
            yield break;
        }

        if (skillCode != 10 && skillCode != 11) yield break;
        float punchRange = shifter != null ? shifter.punchRange : 11.5f;
        float punchRadius = shifter != null ? shifter.punchRadius : 5.0f;
        Vector3 punchCenter = transform.position + transform.forward * (punchRange * 0.55f);
        bool hardened = TitanHardeningActive.Value;
        float radiusSquared = punchRadius * punchRadius;
        var titans = TitanHealth.ActiveTitans;
        for (int i = titans.Count - 1; i >= 0; i--)
        {
            TitanHealth titan = titans[i];
            if (titan == null || titan.IsDead) continue;
            Vector3 diff = titan.transform.position - punchCenter;
            diff.y = 0f;
            if (diff.sqrMagnitude > radiusSquared) continue;

            float damage = Mathf.Max(1f, Mathf.Max(2f, titan.maxHealth) * (hardened ? 1.15f : 0.51f));
            Vector3 knockDirection = transform.forward;
            knockDirection.y = 0f;
            if (knockDirection.sqrMagnitude > 0.001f) knockDirection.Normalize();
            AOTNetworkTitan netTitan = titan.GetComponent<AOTNetworkTitan>();
            if (netTitan != null && netTitan.IsSpawned)
                netTitan.ApplyReflectedDamageOnServer(damage);
            else
                titan.TakeDamage(damage, titan.NapeWorldPosition, -knockDirection, false);

            if (!titan.IsDead)
            {
                TitanAI titanAi = titan.GetComponent<TitanAI>();
                if (titanAi != null)
                    titanAi.ApplyExternalKnockback(knockDirection * 14f);
            }
        }

        if (shifter != null)
            ReplicateAttackTitanHouseDestruction(shifter.DestroyNearbyHousesOnPunch(punchCenter + Vector3.up * 5f, punchRadius * 1.25f));
    }

    void ReplicateAttackTitanHouseDestruction(int[] houseSiblingIndices)
    {
        if (houseSiblingIndices == null || houseSiblingIndices.Length == 0) return;
        ReplicateAttackTitanHouseDestructionClientRpc(houseSiblingIndices);
    }

    [ClientRpc]
    void ReplicateAttackTitanHouseDestructionClientRpc(int[] houseSiblingIndices)
    {
        AOTAttackTitanShifter shifter = GetComponent<AOTAttackTitanShifter>();
        if (shifter != null) shifter.ApplyReplicatedHouseDestruction(houseSiblingIndices);
    }

    int ApplyServerTitanAreaDamage(Vector3 center, float radius, float damage)
    {
        int hits = 0;
        float rSqr = radius * radius;
        var titans = TitanHealth.ActiveTitans;
        for (int i = titans.Count - 1; i >= 0; i--)
        {
            TitanHealth t = titans[i];
            if (t == null || t.IsDead) continue;
            Vector3 diff = t.transform.position - center;
            diff.y = 0f;
            if (diff.sqrMagnitude > rSqr) continue;

            AOTNetworkTitan netTitan = t.GetComponent<AOTNetworkTitan>();
            if (netTitan != null && netTitan.IsSpawned)
                netTitan.ApplyReflectedDamageOnServer(damage);
            else
                t.TakeDamage(damage, t.NapeWorldPosition, -transform.forward, false);
            hits++;
        }
        return hits;
    }

    System.Collections.IEnumerator ServerRoarPulseCoroutine(float radius, float gainPerHit)
    {
        // 4 gentle pulses over ~1.4s — never 1-shots Titans, nudges them back gently
        const int pulseCount = 4;
        const float pulseInterval = 0.35f;
        float rSqr = radius * radius;
        Vector3 origin = transform.position;
        for (int p = 0; p < pulseCount; p++)
        {
            if (!IsServer || !IsTitanShifted.Value) yield break;
            int hits = 0;
            var titans = TitanHealth.ActiveTitans;
            for (int i = titans.Count - 1; i >= 0; i--)
            {
                TitanHealth t = titans[i];
                if (t == null || t.IsDead) continue;
                Vector3 diff = t.transform.position - origin;
                diff.y = 0f;
                if (diff.sqrMagnitude > rSqr) continue;

                float dmg = Mathf.Max(1f, Mathf.Max(2f, t.maxHealth) * 0.14f);
                Vector3 pushDir = diff.sqrMagnitude > 0.001f ? diff.normalized : transform.forward;
                AOTNetworkTitan netTitan = t.GetComponent<AOTNetworkTitan>();
                if (netTitan != null && netTitan.IsSpawned)
                    netTitan.ApplyReflectedDamageOnServer(dmg);
                else
                    t.TakeDamage(dmg, t.NapeWorldPosition, -pushDir, false);

                if (!t.IsDead)
                {
                    CharacterController tcc = t.GetComponent<CharacterController>();
                    Vector3 nudge = pushDir * 3.2f;
                    if (tcc != null && tcc.enabled) tcc.Move(nudge);
                    else t.transform.position += nudge;
                }
                hits++;
            }
            if (hits > 0 && gainPerHit > 0f)
                ShifterCharge.Value = Mathf.Clamp(ShifterCharge.Value + hits * (gainPerHit * 0.35f), 0f, 100f);

            if (p < pulseCount - 1)
                yield return new WaitForSeconds(pulseInterval);
        }
    }

    static string GetLocalNickname()
    {
        AOTCloudProfileService cloud = AOTCloudProfileService.Instance;
        string nickname = cloud != null ? cloud.Nickname : string.Empty;
        if (string.IsNullOrWhiteSpace(nickname)) nickname = PlayerPrefs.GetString("AOT_OnlineNickname", string.Empty);
        if (string.IsNullOrWhiteSpace(nickname)) nickname = "Scout";
        return nickname.Trim();
    }
}

static class AOTAnimatorParameterExtensions
{
    public static bool HasParameterOfType(this Animator animator, string name, AnimatorControllerParameterType type)
    {
        if (animator == null) return false;
        foreach (AnimatorControllerParameter parameter in animator.parameters)
            if (parameter.name == name && parameter.type == type) return true;
        return false;
    }
}
