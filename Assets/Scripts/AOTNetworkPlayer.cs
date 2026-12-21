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
    public readonly NetworkVariable<int> OverallGrade = new(0);
    public readonly NetworkVariable<int> PlayerLevel = new(1);

    readonly NetworkVariable<int> animatorState = new();
    readonly NetworkVariable<float> animatorSpeed = new();
    readonly NetworkVariable<float> animatorHorizontal = new();
    readonly NetworkVariable<float> animatorVertical = new();
    readonly NetworkVariable<bool> flightPose = new();
    readonly NetworkVariable<float> flightLateral = new();
    readonly NetworkVariable<bool> groundSliding = new();
    readonly NetworkVariable<int> sideBoostSpinCounter = new();
    readonly NetworkVariable<int> sideBoostSpinDirection = new(1);
    readonly NetworkVariable<bool> leftCable = new();
    readonly NetworkVariable<bool> rightCable = new();
    readonly NetworkVariable<Vector3> leftCableEnd = new();
    readonly NetworkVariable<Vector3> rightCableEnd = new();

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
    int lastRemoteAnimatorState;
    int lastRemoteSpinCounter;
    int lastPartyKillCount = -1;
    int lastMissionKills = -1;
    bool wasDead;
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
    public readonly NetworkVariable<double> LastGasExpiresAt = new(0.0);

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
            SyncLocalProgressionToServer();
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
            UpdateServerDownedAndRevive();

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
            controller.SetNetworkRemoteVisualOnly(true, flightPose.Value, flightLateral.Value);
            controller.SetNetworkGroundSliding(groundSliding.Value);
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
        bool sliding = controller != null && controller.IsGroundSliding;
        float lateral = odm != null ? odm.FlightLateralInput : 0f;
        int spinCount = odm != null ? odm.SideBoostSpinCounter : 0;
        int spinDir = odm != null ? odm.SideBoostSpinDirection : 1;
        bool hasLeft = false, hasRight = false;
        Vector3 leftEnd = Vector3.zero, rightEnd = Vector3.zero;
        if (odm != null)
            odm.GetNetworkCableState(out hasLeft, out leftEnd, out hasRight, out rightEnd);
        if (IsServer)
        {
            animatorState.Value = state;
            animatorSpeed.Value = Mathf.Clamp(speed, 0f, 3f);
            animatorHorizontal.Value = Mathf.Clamp(horizontal, -1f, 1f);
            animatorVertical.Value = Mathf.Clamp(vertical, -1f, 1f);
            flightPose.Value = flying;
            groundSliding.Value = sliding;
            flightLateral.Value = Mathf.Clamp(lateral, -1f, 1f);
            sideBoostSpinCounter.Value = spinCount;
            sideBoostSpinDirection.Value = (spinDir == -3 || spinDir == 3 || spinDir == 2) ? spinDir : (spinDir < 0 ? -1 : 1);
            leftCable.Value = hasLeft;
            leftCableEnd.Value = leftEnd;
            rightCable.Value = hasRight;
            rightCableEnd.Value = rightEnd;
        }
        else
        {
            SendVisualStateServerRpc(state, speed, horizontal, vertical, flying, sliding, lateral,
                spinCount, spinDir, hasLeft, leftEnd, hasRight, rightEnd);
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

    [ServerRpc]
    void SetProgressionServerRpc(int grade, int level)
    {
        OverallGrade.Value = Mathf.Max(0, grade);
        PlayerLevel.Value = Mathf.Max(1, level);
    }

    [ServerRpc]
    void SendVisualStateServerRpc(int state, float speed, float horizontal, float vertical,
        bool flying, bool sliding, float lateral, int spinCount, int spinDir,
        bool hasLeft, Vector3 leftEnd, bool hasRight, Vector3 rightEnd)
    {
        animatorState.Value = state;
        animatorSpeed.Value = Mathf.Clamp(speed, 0f, 3f);
        animatorHorizontal.Value = Mathf.Clamp(horizontal, -1f, 1f);
        animatorVertical.Value = Mathf.Clamp(vertical, -1f, 1f);
        flightPose.Value = flying;
        groundSliding.Value = sliding;
        flightLateral.Value = Mathf.Clamp(lateral, -1f, 1f);
        sideBoostSpinCounter.Value = spinCount;
        sideBoostSpinDirection.Value = (spinDir == -3 || spinDir == 3 || spinDir == 2) ? spinDir : (spinDir < 0 ? -1 : 1);
        leftCable.Value = hasLeft;
        leftCableEnd.Value = leftEnd;
        rightCable.Value = hasRight;
        rightCableEnd.Value = rightEnd;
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
        CancelActiveReviveOnServer();
        Downed.Value = true;
        DownedRemaining.Value = DownedDuration;
        BeingRevived.Value = false;
        ReviveProgress.Value = 0f;
        ReviverClientId.Value = NoReviver;
        Health.Value = 0;
        if (controller != null) controller.SetDownedState(true);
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
        int restored = controller != null ? Mathf.Max(35, controller.maxHealth / 2) : 50;
        Health.Value = restored;
        Dead.Value = false;
        CompleteReviveClientRpc(restored);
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
        AOTNetworkTitan[] titans = FindObjectsByType<AOTNetworkTitan>();
        for (int i = 0; i < titans.Length; i++)
        {
            AOTNetworkTitan netTitan = titans[i];
            if (netTitan == null || !netTitan.IsSpawned || netTitan.titanHealth == null || netTitan.titanHealth.IsDead)
                continue;
            if ((netTitan.transform.position - origin).sqrMagnitude <= rangeSqr)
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

    void OnGUI()
    {
        if (!IsOwner || !IsSpawned || AOTGameRuntime.IsMenuOpen) return;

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
    }

    public void BroadcastMissionResultsFromServer(bool success, float elapsedSeconds, int teamKills, int targetTitans)
    {
        if (!IsServer || NetworkManager == null) return;
        int teamScore = 0;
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
    public void StartMissionClientRpc(int missionRank)
    {
        lastMissionKills = 0;
        holdingLocalRevive = false;
        localReviveTargetId = NoReviver;
        AOTProgression.ClearLatestMultiplayerResults();
        Time.timeScale = 1f;
        AOTProgression.BeginMission((AOTMissionRank)Mathf.Clamp(missionRank, 0, 4));
        if (IsOwner) SetSaviorPassiveServerRpc(AOTSkillSystem.HasSavior);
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
        Time.timeScale = 1f;
        StartMissionClientRpc(missionRank);
        NetworkManager.SceneManager.LoadScene("ShiganshinaDistrict", UnityEngine.SceneManagement.LoadSceneMode.Single);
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
