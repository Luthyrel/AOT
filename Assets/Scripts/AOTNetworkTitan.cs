using Unity.Netcode;
using UnityEngine;

/// <summary>Host owns Titan simulation and health; all clients render the same state.</summary>
public sealed class AOTNetworkTitan : NetworkBehaviour
{
    public TitanHealth titanHealth;
    public TitanAI titanAi;

    public readonly NetworkVariable<int> MaxHealth = new();
    public readonly NetworkVariable<float> Health = new();
    public readonly NetworkVariable<double> WeakPointMarkExpiresAt = new(0.0);
    public readonly NetworkVariable<double> BlindExpiresAt = new(0.0);
    public readonly NetworkVariable<byte> BlindedEyeSide = new(0);
    public readonly NetworkVariable<double> KnockdownExpiresAt = new(0.0);
    public readonly NetworkVariable<byte> KnockdownLegSide = new(0);
    public readonly NetworkVariable<byte> ActiveAttackType = new(0);
    public readonly NetworkVariable<byte> ActiveAttackSide = new(0);
    public readonly NetworkVariable<byte> ActiveAttackPhase = new(0);
    public readonly NetworkVariable<ulong> GrabbedPlayerNetId = new(0);
    public readonly NetworkVariable<double> LeftArmDisableExpiresAt = new(0.0);
    public readonly NetworkVariable<double> RightArmDisableExpiresAt = new(0.0);
    public readonly NetworkVariable<float> ScaleMultiplier = new(1f);
    readonly NetworkVariable<int> animatorState = new();

    Animator titanAnimator;
    int lastAppliedAnimatorState;
    ulong lastDamagerClientId = NetworkManager.ServerClientId;
    Vector3 baseLocalScale = Vector3.one;
    bool baseScaleCaptured;
    float pendingScaleMultiplier = 1f;
    bool hasPendingScaleMultiplier;

    public void SetInitialScaleMultiplier(float mult)
    {
        pendingScaleMultiplier = Mathf.Clamp(mult, 0.5f, 2.0f);
        hasPendingScaleMultiplier = true;
        if (IsSpawned && IsServer)
            ScaleMultiplier.Value = pendingScaleMultiplier;
    }

    void ApplyScaleMultiplier(float mult)
    {
        if (!baseScaleCaptured)
        {
            baseLocalScale = transform.localScale;
            baseScaleCaptured = true;
        }
        transform.localScale = baseLocalScale * Mathf.Clamp(mult, 0.5f, 2.0f);
    }

    void Awake()
    {
        if (!baseScaleCaptured)
        {
            baseLocalScale = transform.localScale;
            baseScaleCaptured = true;
        }
        if (titanHealth == null) titanHealth = GetComponent<TitanHealth>();
        if (titanAi == null) titanAi = GetComponent<TitanAI>();
        titanAnimator = GetComponentInChildren<Animator>();
    }

    public override void OnNetworkSpawn()
    {
        if (titanHealth == null) titanHealth = GetComponent<TitanHealth>();
        if (titanAi == null) titanAi = GetComponent<TitanAI>();
        if (titanAnimator == null) titanAnimator = GetComponentInChildren<Animator>();

        if (IsServer)
        {
            if (hasPendingScaleMultiplier)
                ScaleMultiplier.Value = pendingScaleMultiplier;
            if (titanHealth != null)
            {
                MaxHealth.Value = titanHealth.maxHealth;
                Health.Value = titanHealth.CurrentHealth;
            }
        }
        else
        {
            ApplyScaleMultiplier(ScaleMultiplier.Value);
        }
        ScaleMultiplier.OnValueChanged += OnScaleMultiplierChanged;

        if (titanHealth != null)
        {
            titanHealth.SetNetworkAuthority(true);
            titanHealth.SetNetworkWeakPointMarkExpiry(WeakPointMarkExpiresAt.Value);
            titanHealth.SetNetworkBlindState(BlindExpiresAt.Value, BlindedEyeSide.Value);
            titanHealth.SetNetworkKnockdownState(KnockdownExpiresAt.Value, KnockdownLegSide.Value);
            titanHealth.SetNetworkArmDisableState(LeftArmDisableExpiresAt.Value, RightArmDisableExpiresAt.Value);
            if (!IsServer)
            {
                titanHealth.SetNetworkMaximumHealth(MaxHealth.Value);
                titanHealth.SetReplicatedHealth(Health.Value);
            }
            MaxHealth.OnValueChanged += OnMaxHealthChanged;
            Health.OnValueChanged += OnHealthChanged;
            WeakPointMarkExpiresAt.OnValueChanged += OnWeakPointMarkChanged;
            BlindExpiresAt.OnValueChanged += OnBlindExpiresAtChanged;
            BlindedEyeSide.OnValueChanged += OnBlindedEyeSideChanged;
            KnockdownExpiresAt.OnValueChanged += OnKnockdownExpiresAtChanged;
            KnockdownLegSide.OnValueChanged += OnKnockdownLegSideChanged;
            LeftArmDisableExpiresAt.OnValueChanged += OnArmDisableExpiresAtChanged;
            RightArmDisableExpiresAt.OnValueChanged += OnArmDisableExpiresAtChanged;
        }
        if (titanAi != null)
        {
            titanAi.SetNetworkAuthority(IsServer);
            if (!IsServer)
                titanAi.ApplyNetworkAttackState(ActiveAttackType.Value, ActiveAttackSide.Value, ActiveAttackPhase.Value);
        }
        ActiveAttackType.OnValueChanged += OnAttackStateChanged;
        ActiveAttackSide.OnValueChanged += OnAttackStateChanged;
        ActiveAttackPhase.OnValueChanged += OnAttackStateChanged;
    }

    void OnScaleMultiplierChanged(float previousValue, float newValue)
    {
        if (!IsServer)
            ApplyScaleMultiplier(newValue);
    }

    public override void OnNetworkDespawn()
    {
        ScaleMultiplier.OnValueChanged -= OnScaleMultiplierChanged;
        MaxHealth.OnValueChanged -= OnMaxHealthChanged;
        Health.OnValueChanged -= OnHealthChanged;
        WeakPointMarkExpiresAt.OnValueChanged -= OnWeakPointMarkChanged;
        BlindExpiresAt.OnValueChanged -= OnBlindExpiresAtChanged;
        BlindedEyeSide.OnValueChanged -= OnBlindedEyeSideChanged;
        KnockdownExpiresAt.OnValueChanged -= OnKnockdownExpiresAtChanged;
        KnockdownLegSide.OnValueChanged -= OnKnockdownLegSideChanged;
        LeftArmDisableExpiresAt.OnValueChanged -= OnArmDisableExpiresAtChanged;
        RightArmDisableExpiresAt.OnValueChanged -= OnArmDisableExpiresAtChanged;
        if (titanHealth != null) titanHealth.ClearNetworkArmDisableState();
        ActiveAttackType.OnValueChanged -= OnAttackStateChanged;
        ActiveAttackSide.OnValueChanged -= OnAttackStateChanged;
        ActiveAttackPhase.OnValueChanged -= OnAttackStateChanged;
        TitanODMController[] controllers = FindObjectsByType<TitanODMController>();
        foreach (TitanODMController controller in controllers)
            if (controller != null) controller.ReleaseHooksOnTarget(transform);
    }

    void Update()
    {
        if (IsServer)
        {
            if (titanAnimator != null && titanAnimator.isActiveAndEnabled)
            {
                int state = titanAnimator.GetCurrentAnimatorStateInfo(0).fullPathHash;
                if (state != animatorState.Value) animatorState.Value = state;
            }
            return;
        }

        if (titanAnimator != null && animatorState.Value != 0 && animatorState.Value != lastAppliedAnimatorState)
        {
            lastAppliedAnimatorState = animatorState.Value;
            titanAnimator.Play(lastAppliedAnimatorState, 0, 0f);
        }
    }

    void OnHealthChanged(float oldValue, float newValue)
    {
        if (titanHealth != null)
            titanHealth.SetReplicatedHealth(newValue, !IsServer && newValue < oldValue);
    }

    void OnMaxHealthChanged(int oldValue, int newValue)
    {
        if (titanHealth == null) return;
        titanHealth.SetNetworkMaximumHealth(newValue);
        titanHealth.SetReplicatedHealth(Health.Value);
    }

    void OnWeakPointMarkChanged(double oldValue, double newValue)
    {
        if (titanHealth != null)
            titanHealth.SetNetworkWeakPointMarkExpiry(newValue);
    }

    void OnBlindExpiresAtChanged(double oldValue, double newValue)
    {
        if (titanHealth != null)
            titanHealth.SetNetworkBlindState(newValue, BlindedEyeSide.Value);
    }

    void OnBlindedEyeSideChanged(byte oldValue, byte newValue)
    {
        if (titanHealth != null)
            titanHealth.SetNetworkBlindState(BlindExpiresAt.Value, newValue);
    }

    void OnKnockdownExpiresAtChanged(double oldValue, double newValue)
    {
        if (titanHealth != null)
            titanHealth.SetNetworkKnockdownState(newValue, KnockdownLegSide.Value);
    }

    void OnKnockdownLegSideChanged(byte oldValue, byte newValue)
    {
        if (titanHealth != null)
            titanHealth.SetNetworkKnockdownState(KnockdownExpiresAt.Value, newValue);
    }

    void OnArmDisableExpiresAtChanged(double oldValue, double newValue)
    {
        if (titanHealth != null)
            titanHealth.SetNetworkArmDisableState(LeftArmDisableExpiresAt.Value, RightArmDisableExpiresAt.Value);
    }

    public void RequestArmDisable(byte armSide, Vector3 hitPoint, Vector3 hitNormal)
    {
        if (armSide != 1 && armSide != 2) return;
        if (IsServer) ApplyArmDisableOnServer(armSide, NetworkManager.ServerClientId, hitPoint, hitNormal);
        else RequestArmDisableServerRpc(armSide, hitPoint, hitNormal);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    void RequestArmDisableServerRpc(byte armSide, Vector3 hitPoint, Vector3 hitNormal, RpcParams rpcParams = default)
    {
        if (armSide != 1 && armSide != 2) return;
        ulong clientId = rpcParams.Receive.SenderClientId;
        if (!NetworkManager.ConnectedClients.TryGetValue(clientId, out NetworkClient client) ||
            client.PlayerObject == null || Vector3.Distance(client.PlayerObject.transform.position, transform.position) > 9f)
            return;
        ApplyArmDisableOnServer(armSide, clientId, hitPoint, hitNormal);
    }

    void ApplyArmDisableOnServer(byte armSide, ulong attackerId, Vector3 hitPoint, Vector3 hitNormal)
    {
        if (!IsServer || titanHealth == null || titanHealth.IsDead || titanHealth.IsBlinded || titanHealth.IsArmDisabled(armSide)) return;
        if (armSide != 1 && armSide != 2) return;

        double expiry = NetworkManager != null ? NetworkManager.ServerTime.Time + titanHealth.ArmDisableDuration : Time.timeAsDouble + titanHealth.ArmDisableDuration;
        if (armSide == 1) LeftArmDisableExpiresAt.Value = expiry;
        else RightArmDisableExpiresAt.Value = expiry;
        titanHealth.SetNetworkArmDisableState(LeftArmDisableExpiresAt.Value, RightArmDisableExpiresAt.Value);
        PlayHitEffectClientRpc(hitPoint, hitNormal);
    }

    public void RequestFaceBlind(byte eyeSide, Vector3 hitPoint, Vector3 hitNormal)
    {
        if (eyeSide != 1 && eyeSide != 2) return;
        if (IsServer) ApplyFaceBlindOnServer(eyeSide, NetworkManager.ServerClientId, hitPoint, hitNormal);
        else RequestFaceBlindServerRpc(eyeSide, hitPoint, hitNormal);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    void RequestFaceBlindServerRpc(byte eyeSide, Vector3 hitPoint, Vector3 hitNormal, RpcParams rpcParams = default)
    {
        ulong clientId = rpcParams.Receive.SenderClientId;
        Vector3 headRef = titanHealth != null ? titanHealth.GetEyeWorldPosition(eyeSide == 1) : transform.position;
        if (!NetworkManager.ConnectedClients.TryGetValue(clientId, out NetworkClient client) ||
            client.PlayerObject == null || Vector3.Distance(client.PlayerObject.transform.position, headRef) > 9f)
            return;
        ApplyFaceBlindOnServer(eyeSide, clientId, hitPoint, hitNormal);
    }

    void ApplyFaceBlindOnServer(byte eyeSide, ulong attackerId, Vector3 hitPoint, Vector3 hitNormal)
    {
        if (!IsServer || titanHealth == null || titanHealth.IsDead || titanHealth.IsBlinded) return;
        if (eyeSide != 1 && eyeSide != 2) return;

        double now = NetworkManager != null ? NetworkManager.ServerTime.Time : Time.timeAsDouble;
        double expiry = now + titanHealth.FaceBlindDuration;
        BlindedEyeSide.Value = eyeSide;
        BlindExpiresAt.Value = expiry;
        titanHealth.SetNetworkBlindState(expiry, eyeSide);
        PlayHitEffectClientRpc(hitPoint, hitNormal);
    }

    public void RequestLegKnockdown(byte legSide, Vector3 hitPoint, Vector3 hitNormal)
    {
        if (legSide != 1 && legSide != 2) return;
        if (IsServer) ApplyLegKnockdownOnServer(legSide, NetworkManager.ServerClientId, hitPoint, hitNormal);
        else RequestLegKnockdownServerRpc(legSide, hitPoint, hitNormal);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    void RequestLegKnockdownServerRpc(byte legSide, Vector3 hitPoint, Vector3 hitNormal, RpcParams rpcParams = default)
    {
        ulong clientId = rpcParams.Receive.SenderClientId;
        Vector3 footRef = titanHealth != null ? titanHealth.GetFootWorldPosition(legSide == 1) : transform.position;
        if (!NetworkManager.ConnectedClients.TryGetValue(clientId, out NetworkClient client) ||
            client.PlayerObject == null || Vector3.Distance(client.PlayerObject.transform.position, footRef) > 9f)
            return;
        ApplyLegKnockdownOnServer(legSide, clientId, hitPoint, hitNormal);
    }

    void ApplyLegKnockdownOnServer(byte legSide, ulong attackerId, Vector3 hitPoint, Vector3 hitNormal)
    {
        if (!IsServer || titanHealth == null || titanHealth.IsDead || titanHealth.IsKnockedDown) return;
        if (legSide != 1 && legSide != 2) return;

        double now = NetworkManager != null ? NetworkManager.ServerTime.Time : Time.timeAsDouble;
        double expiry = now + titanHealth.KnockdownDuration;
        KnockdownLegSide.Value = legSide;
        KnockdownExpiresAt.Value = expiry;
        titanHealth.SetNetworkKnockdownState(expiry, legSide);
        PlayHitEffectClientRpc(hitPoint, hitNormal);
    }

    public void ApplyWeakPointMarkOnServer(float duration)
    {
        if (!IsServer || titanHealth == null || titanHealth.IsDead || duration <= 0f) return;
        double now = NetworkManager != null ? NetworkManager.ServerTime.Time : Time.timeAsDouble;
        double candidate = now + duration;
        if (candidate > WeakPointMarkExpiresAt.Value)
        {
            WeakPointMarkExpiresAt.Value = candidate;
            titanHealth.SetNetworkWeakPointMarkExpiry(candidate);
        }
    }

    public void RequestDamage(float damage)
    {
        Vector3 fallbackPoint = titanHealth != null ? titanHealth.NapeWorldPosition : transform.position;
        RequestDamage(damage, fallbackPoint, -transform.forward);
    }

    public void RequestDamage(float damage, Vector3 hitPoint, Vector3 hitNormal, bool requestDeadlyStrike = false)
    {
        if (damage <= 0f) return;
        if (IsServer) ApplyDamageOnServer(damage, NetworkManager.ServerClientId, hitPoint, hitNormal, requestDeadlyStrike);
        else RequestDamageServerRpc(damage, hitPoint, hitNormal, requestDeadlyStrike);
    }

    // Titan NetworkObjects are server-owned. Join clients may request damage
    // after their local blade/nape test; ownership must not block that request.
    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    void RequestDamageServerRpc(float damage, Vector3 hitPoint, Vector3 hitNormal, bool requestDeadlyStrike = false, RpcParams rpcParams = default)
    {
        // Friend-group co-op only: clamp requests and require the source to be near the Titan.
        ulong clientId = rpcParams.Receive.SenderClientId;
        if (!NetworkManager.ConnectedClients.TryGetValue(clientId, out NetworkClient client) ||
            client.PlayerObject == null || Vector3.Distance(client.PlayerObject.transform.position, transform.position) > 9f)
            return;
        ApplyDamageOnServer(damage, clientId, hitPoint, hitNormal, requestDeadlyStrike);
    }

    void ApplyDamageOnServer(float damage, ulong attackerId, Vector3 hitPoint, Vector3 hitNormal, bool requestDeadlyStrike = false)
    {
        if (!IsServer || titanHealth == null || titanHealth.IsDead) return;
        bool deadlyApplied = false;
        if (requestDeadlyStrike && NetworkManager != null && NetworkManager.ConnectedClients.TryGetValue(attackerId, out NetworkClient attackerClient) && attackerClient.PlayerObject != null)
        {
            AOTNetworkPlayer attacker = attackerClient.PlayerObject.GetComponent<AOTNetworkPlayer>();
            deadlyApplied = attacker != null && attacker.TryConsumeDeadlyStrikeOnServer();
        }
        lastDamagerClientId = attackerId;
        titanHealth.ApplyNetworkDamage(Mathf.Clamp(damage, 0f, 10000f), deadlyApplied);
        Health.Value = titanHealth.CurrentHealth;
        PlayHitEffectClientRpc(hitPoint, hitNormal);
        if (titanHealth.IsDead) HandleDeathOnServer();
    }

    /// <summary>Server-side non-recursive reflected damage for Leonhart passive.</summary>
    public void ApplyReflectedDamageOnServer(float damage)
    {
        if (!IsServer || titanHealth == null || titanHealth.IsDead || damage <= 0f) return;
        titanHealth.ApplyNetworkDamage(Mathf.Clamp(damage, 0f, 10000f), false);
        Health.Value = titanHealth.CurrentHealth;
        PlayHitEffectClientRpc(titanHealth.NapeWorldPosition, -transform.forward);
        if (titanHealth.IsDead) HandleDeathOnServer();
    }

    void OnAttackStateChanged(byte oldValue, byte newValue)
    {
        if (!IsServer && titanAi != null)
            titanAi.ApplyNetworkAttackState(ActiveAttackType.Value, ActiveAttackSide.Value, ActiveAttackPhase.Value);
    }

    public void SetServerAttackState(byte type, byte side, byte phase)
    {
        if (!IsServer) return;
        if (ActiveAttackType.Value != type) ActiveAttackType.Value = type;
        if (ActiveAttackSide.Value != side) ActiveAttackSide.Value = side;
        if (ActiveAttackPhase.Value != phase) ActiveAttackPhase.Value = phase;
    }

    [ClientRpc]
    public void ReplicateHouseDestructionClientRpc(int[] houseSiblingIndices)
    {
        if (titanAi != null)
            titanAi.ApplyReplicatedHouseDestruction(houseSiblingIndices);
    }

    public void SetGrabbedPlayerNetId(ulong netObjId)
    {
        if (!IsServer) return;
        if (GrabbedPlayerNetId.Value != netObjId)
            GrabbedPlayerNetId.Value = netObjId;
    }

    public void ReportArmGrabQteResult(bool escaped)
    {
        if (IsServer)
        {
            if (titanAi != null)
                titanAi.ResolveArmGrabResult(escaped, ActiveAttackSide.Value);
        }
        else
        {
            ReportArmGrabQteResultServerRpc(escaped);
        }
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    void ReportArmGrabQteResultServerRpc(bool escaped, RpcParams rpcParams = default)
    {
        if (GrabbedPlayerNetId.Value == 0 || NetworkManager == null) return;
        if (!NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(GrabbedPlayerNetId.Value, out NetworkObject grabbedObj))
            return;
        if (grabbedObj.OwnerClientId != rpcParams.Receive.SenderClientId)
            return;
        if (titanAi != null)
            titanAi.ResolveArmGrabResult(escaped, ActiveAttackSide.Value);
    }

    [ClientRpc]
    public void NotifyGrabStartedClientRpc(ulong victimNetId, bool mouthGrab, byte armSide, int requiredPresses, float duration)
    {
        if (NetworkManager == null || titanAi == null) return;
        if (!NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(victimNetId, out NetworkObject victimObj))
            return;
        TitanPlayerController victim = victimObj.GetComponent<TitanPlayerController>();
        if (victim == null) return;
        bool isLocalVictim = victimObj.IsOwner;
        titanAi.ApplyGrabToPlayerLocal(victim, mouthGrab, armSide, isLocalVictim, requiredPresses, duration);
    }

    [ClientRpc]
    public void NotifyGrabEndedClientRpc(ulong victimNetId, Vector3 releaseVelocity, int damage)
    {
        if (NetworkManager == null) return;
        if (!NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(victimNetId, out NetworkObject victimObj))
            return;
        TitanGrabController grabCtrl = victimObj.GetComponent<TitanGrabController>();
        if (grabCtrl != null)
            grabCtrl.EndGrab(releaseVelocity);
        if (damage > 0 && victimObj.IsOwner)
        {
            TitanPlayerController victim = victimObj.GetComponent<TitanPlayerController>();
            if (victim != null)
                victim.TakeDamage(damage, titanHealth);
        }
    }

    [ClientRpc]
    public void NotifyStompHitClientRpc(ulong victimNetId, Vector3 impulse, int damage)
    {
        if (NetworkManager == null) return;
        if (!NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(victimNetId, out NetworkObject victimObj))
            return;
        if (!victimObj.IsOwner) return;
        TitanPlayerController victim = victimObj.GetComponent<TitanPlayerController>();
        if (victim == null) return;
        if (damage > 0)
            victim.TakeDamage(damage, titanHealth);
        victim.ApplyExternalThrowImpulse(impulse);
    }

    [ClientRpc]
    void PlayHitEffectClientRpc(Vector3 hitPoint, Vector3 hitNormal)
    {
        if (titanHealth != null)
            titanHealth.PlayLocalHitEffect(hitPoint, hitNormal);
        else
            AOTTitanHitEffectPool.Spawn(hitPoint, hitNormal);
    }

    void HandleDeathOnServer()
    {
        if (!IsServer) return;
        AOTMultiplayer.RecordPartyTitanKilled(lastDamagerClientId);

        if (NetworkObject != null && NetworkObject.IsSpawned)
            NetworkObject.Despawn(true);
        else
            Destroy(gameObject);
    }
}
