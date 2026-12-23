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
    readonly NetworkVariable<int> animatorState = new();

    Animator titanAnimator;
    int lastAppliedAnimatorState;
    ulong lastDamagerClientId = NetworkManager.ServerClientId;

    void Awake()
    {
        if (titanHealth == null) titanHealth = GetComponent<TitanHealth>();
        if (titanAi == null) titanAi = GetComponent<TitanAI>();
        titanAnimator = GetComponentInChildren<Animator>();
    }

    public override void OnNetworkSpawn()
    {
        if (titanHealth == null) titanHealth = GetComponent<TitanHealth>();
        if (titanAi == null) titanAi = GetComponent<TitanAI>();
        if (titanAnimator == null) titanAnimator = GetComponentInChildren<Animator>();

        if (IsServer && titanHealth != null)
        {
            MaxHealth.Value = titanHealth.maxHealth;
            Health.Value = titanHealth.CurrentHealth;
        }
        if (titanHealth != null)
        {
            titanHealth.SetNetworkAuthority(true);
            titanHealth.SetNetworkWeakPointMarkExpiry(WeakPointMarkExpiresAt.Value);
            if (!IsServer)
            {
                titanHealth.SetNetworkMaximumHealth(MaxHealth.Value);
                titanHealth.SetReplicatedHealth(Health.Value);
            }
            MaxHealth.OnValueChanged += OnMaxHealthChanged;
            Health.OnValueChanged += OnHealthChanged;
            WeakPointMarkExpiresAt.OnValueChanged += OnWeakPointMarkChanged;
        }
        if (titanAi != null) titanAi.SetNetworkAuthority(IsServer);
    }

    public override void OnNetworkDespawn()
    {
        MaxHealth.OnValueChanged -= OnMaxHealthChanged;
        Health.OnValueChanged -= OnHealthChanged;
        WeakPointMarkExpiresAt.OnValueChanged -= OnWeakPointMarkChanged;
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
