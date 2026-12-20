using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

/// <summary>Network identity, lightweight animation/ODM presentation, and co-op score for one Eren.</summary>
public sealed class AOTNetworkPlayer : NetworkBehaviour
{
    public readonly NetworkVariable<FixedString64Bytes> Nickname = new();
    public readonly NetworkVariable<int> MissionKills = new();
    public readonly NetworkVariable<int> PartyTitanKills = new();
    public readonly NetworkVariable<int> CurrentStreak = new();
    public readonly NetworkVariable<int> LastDeathStreak = new();
    public readonly NetworkVariable<int> Health = new(100);
    public readonly NetworkVariable<bool> Dead = new();

    readonly NetworkVariable<int> animatorState = new();
    readonly NetworkVariable<float> animatorSpeed = new();
    readonly NetworkVariable<float> animatorHorizontal = new();
    readonly NetworkVariable<float> animatorVertical = new();
    readonly NetworkVariable<bool> flightPose = new();
    readonly NetworkVariable<float> flightLateral = new();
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
    int lastPartyKillCount = -1;
    int lastMissionKills = -1;
    bool wasDead;
    bool missionSpawnLocked;
    bool characterControllerWasEnabled;
    bool bodyColliderWasEnabled;
    bool odmWasEnabled;
    bool combatWasEnabled;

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
        if (IsServer && controller != null)
        {
            Health.Value = Mathf.Clamp(controller.currentHealth, 0, controller.maxHealth);
            Dead.Value = controller.isDead;
            if (Dead.Value && !wasDead) RecordDeathOnServer();
            wasDead = Dead.Value;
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
        if (controller != null)
            controller.SetNetworkRemoteVisualOnly(true, flightPose.Value, flightLateral.Value);
    }

    void LateUpdate()
    {
        // Draw after NetworkTransform interpolation so cable origins follow the
        // latest rendered player pose on every receiving client.
        if (!IsOwner && odm != null)
            odm.SetRemoteCableVisual(leftCable.Value, leftCableEnd.Value, rightCable.Value, rightCableEnd.Value);

        if (controller != null && Health.Value >= 0 && controller.currentHealth != Health.Value)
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
        float lateral = odm != null ? odm.FlightLateralInput : 0f;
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
            flightLateral.Value = Mathf.Clamp(lateral, -1f, 1f);
            leftCable.Value = hasLeft;
            leftCableEnd.Value = leftEnd;
            rightCable.Value = hasRight;
            rightCableEnd.Value = rightEnd;
        }
        else
        {
            SendVisualStateServerRpc(state, speed, horizontal, vertical, flying, lateral,
                hasLeft, leftEnd, hasRight, rightEnd);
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
    void SendVisualStateServerRpc(int state, float speed, float horizontal, float vertical,
        bool flying, float lateral,
        bool hasLeft, Vector3 leftEnd, bool hasRight, Vector3 rightEnd)
    {
        animatorState.Value = state;
        animatorSpeed.Value = Mathf.Clamp(speed, 0f, 3f);
        animatorHorizontal.Value = Mathf.Clamp(horizontal, -1f, 1f);
        animatorVertical.Value = Mathf.Clamp(vertical, -1f, 1f);
        flightPose.Value = flying;
        flightLateral.Value = Mathf.Clamp(lateral, -1f, 1f);
        leftCable.Value = hasLeft;
        leftCableEnd.Value = leftEnd;
        rightCable.Value = hasRight;
        rightCableEnd.Value = rightEnd;
    }

    [ClientRpc]
    public void StartMissionClientRpc(int missionRank)
    {
        lastMissionKills = 0;
        Time.timeScale = 1f;
        AOTProgression.BeginMission((AOTMissionRank)Mathf.Clamp(missionRank, 0, 4));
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
