
using UnityEngine;
using UnityEngine.UI;

public class TitanHealth : MonoBehaviour
{
    [Header("Health")]
    public int maxHealth = 3;
    public Transform napePoint;
    [Header("Nape Target")]
    [Min(0f)] public float napeBackOffset = 0.35f;
    [Min(0f)] public float napeHeadwardOffset = 0.05f;

    [Header("Health Bar")]
    public float barHeight = 3.5f;
    public float barWidth = 1.5f;
    public Vector3 barOffset = new Vector3(0f, 0.5f, 0f);

    private float currentHealth;
    private Canvas healthCanvas;
    private Image healthFill;
    private Camera mainCamera;
    [Header("Damage Flash")]
    public float flashDuration = 0.4f;

    private Renderer[] titanRenderers;
    private MaterialPropertyBlock[] originalPropertyBlocks;
    private MaterialPropertyBlock flashPropertyBlock;
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private float flashTimer;
    private bool isFlashing;
    private bool deathHandled;
    private Transform neckBone;
    private Transform headBone;
    private Vector3 napeAnchorLocalPosition;
    private Vector3 initialNeckLocalPosition;
    private bool hasNapeAnchor;
    private bool networkManaged;
    private double localWeakPointMarkExpiresAt;
    private bool useNetworkWeakPointMark;
    private double networkWeakPointMarkExpiresAt;

    public int CurrentHealth => Mathf.CeilToInt(currentHealth);
    public bool IsDead => deathHandled || currentHealth <= 0;
    public bool IsWeakPointMarked
    {
        get
        {
            if (IsDead) return false;
            if (useNetworkWeakPointMark)
            {
                var nm = Unity.Netcode.NetworkManager.Singleton;
                return nm != null && nm.ServerTime.Time < networkWeakPointMarkExpiresAt;
            }
            return Time.timeAsDouble < localWeakPointMarkExpiresAt;
        }
    }
    public float WeakPointDamageMultiplier => IsWeakPointMarked ? AOTSkillSystem.WeakPointSenseDamageMultiplier : 1f;
    public Vector3 MarkerWorldPosition => headBone != null ? headBone.position + Vector3.up * 1.4f : (transform.position + Vector3.up * (barHeight + 1.2f));
    public Vector3 NapeHeadwardDirection
    {
        get
        {
            if (neckBone == null || headBone == null)
                return transform.up;

            Vector3 direction = headBone.position - neckBone.position;
            return direction.sqrMagnitude < 0.0001f ? transform.up : direction.normalized;
        }
    }

    public Vector3 NapeWorldPosition
    {
        get
        {
            if (hasNapeAnchor)
            {
                Vector3 animatedOffset = neckBone != null
                    ? transform.InverseTransformPoint(neckBone.position) - initialNeckLocalPosition
                    : Vector3.zero;
                return transform.TransformPoint(napeAnchorLocalPosition + animatedOffset);
            }

            if (neckBone != null)
                return neckBone.position + NapeHeadwardDirection * napeHeadwardOffset -
                       transform.forward * napeBackOffset;

            return napePoint != null ? napePoint.position : transform.position;
        }
    }

    public void ConfigureForMission(int health)
    {
        maxHealth = Mathf.Max(1, health);
        currentHealth = maxHealth;
        UpdateHealthBar();
    }

    void Awake()
    {
        currentHealth = maxHealth;
        Animator animator = GetComponentInChildren<Animator>();
        if (animator != null && animator.isHuman && animator.avatar != null && animator.avatar.isValid)
        {
            neckBone = animator.GetBoneTransform(HumanBodyBones.Neck);
            headBone = animator.GetBoneTransform(HumanBodyBones.Head);
        }
        if (napePoint != null)
        {
            hasNapeAnchor = true;
            napeAnchorLocalPosition = transform.InverseTransformPoint(napePoint.position);
            if (neckBone != null)
                initialNeckLocalPosition = transform.InverseTransformPoint(neckBone.position);
        }

        mainCamera = Camera.main;
        titanRenderers = GetComponentsInChildren<Renderer>();
        originalPropertyBlocks = new MaterialPropertyBlock[titanRenderers.Length];
        flashPropertyBlock = new MaterialPropertyBlock();

        for (int i = 0; i < titanRenderers.Length; i++)
        {
            originalPropertyBlocks[i] = new MaterialPropertyBlock();
            titanRenderers[i].GetPropertyBlock(originalPropertyBlocks[i]);
        }
        CreateHealthBar();
        UpdateHealthBar();
    }

    void LateUpdate()
    {
        if (healthCanvas == null)
            return;

        if (mainCamera == null)
            mainCamera = Camera.main;

        healthCanvas.transform.position =
            transform.position + Vector3.up * barHeight + barOffset;
        float inheritedScale = Mathf.Max(0.0001f,
            Mathf.Max(Mathf.Abs(transform.lossyScale.x), Mathf.Max(Mathf.Abs(transform.lossyScale.y), Mathf.Abs(transform.lossyScale.z))));
        healthCanvas.transform.localScale = Vector3.one * (0.01f / inheritedScale);

        if (mainCamera != null)
        {
            healthCanvas.transform.rotation =
                mainCamera.transform.rotation;
        }
    }

    void CreateHealthBar()
    {
        GameObject canvasObject = new GameObject("Titan Health Bar");

        canvasObject.transform.SetParent(transform);
        canvasObject.transform.localPosition = Vector3.zero;

        healthCanvas = canvasObject.AddComponent<Canvas>();
        healthCanvas.renderMode = RenderMode.WorldSpace;
        healthCanvas.sortingOrder = 10;

        CanvasScaler scaler = canvasObject.AddComponent<CanvasScaler>();
        scaler.dynamicPixelsPerUnit = 10f;

        RectTransform canvasRect =
            canvasObject.GetComponent<RectTransform>();

        canvasRect.sizeDelta = new Vector2(Mathf.Max(0.2f, barWidth) * 100f, 20f);
        canvasRect.localScale = Vector3.one;

        GameObject backgroundObject = new GameObject("Background");
        backgroundObject.transform.SetParent(canvasObject.transform, false);

        Image background = backgroundObject.AddComponent<Image>();
        background.color = Color.black;

        RectTransform backgroundRect =
            background.GetComponent<RectTransform>();

        backgroundRect.anchorMin = Vector2.zero;
        backgroundRect.anchorMax = Vector2.one;
        backgroundRect.offsetMin = Vector2.zero;
        backgroundRect.offsetMax = Vector2.zero;

        GameObject fillObject = new GameObject("Health Fill");
        fillObject.transform.SetParent(backgroundObject.transform, false);

        healthFill = fillObject.AddComponent<Image>();
        healthFill.color = Color.red;
        healthFill.type = Image.Type.Filled;
        healthFill.fillMethod = Image.FillMethod.Horizontal;
        healthFill.fillOrigin = (int)Image.OriginHorizontal.Left;
        healthFill.fillAmount = 1f;

        RectTransform fillRect =
            fillObject.GetComponent<RectTransform>();

        fillRect.anchorMin = Vector2.zero;
        fillRect.anchorMax = Vector2.one;
        fillRect.offsetMin = new Vector2(0.02f, 0.02f);
        fillRect.offsetMax = new Vector2(-0.02f, -0.02f);
    }

    public void TakeDamage(int damage) => TakeDamage((float)damage, NapeWorldPosition, -transform.forward);

    public void TakeDamage(float damage) => TakeDamage(damage, NapeWorldPosition, -transform.forward);

    public void TakeDamage(float damage, Vector3 hitPoint, Vector3 hitNormal, bool deadlyStrike = false)
    {
        AOTNetworkTitan networkTitan = GetComponent<AOTNetworkTitan>();
        if (networkManaged && networkTitan != null && networkTitan.IsSpawned)
        {
            networkTitan.RequestDamage(damage, hitPoint, hitNormal, deadlyStrike);
            return;
        }

        ApplyDamage(damage, false, hitPoint, hitNormal, deadlyStrike);
    }

    public void SetNetworkAuthority(bool enabled)
    {
        networkManaged = enabled;
    }

    public void SetNetworkMaximumHealth(int value)
    {
        maxHealth = Mathf.Max(1, value);
        currentHealth = Mathf.Clamp(currentHealth, 0f, maxHealth);
        UpdateHealthBar();
    }

    public void SetReplicatedHealth(float health, bool showDamageFlash = false)
    {
        currentHealth = Mathf.Clamp(health, 0f, maxHealth);
        if (currentHealth <= 0f) deathHandled = true;
        UpdateHealthBar();
    }

    public void ApplyWeakPointMarkLocal(float duration)
    {
        if (IsDead || duration <= 0f) return;
        double candidate = Time.timeAsDouble + duration;
        if (candidate > localWeakPointMarkExpiresAt)
            localWeakPointMarkExpiresAt = candidate;
    }

    public void SetNetworkWeakPointMarkExpiry(double serverExpiryTime)
    {
        useNetworkWeakPointMark = true;
        networkWeakPointMarkExpiresAt = serverExpiryTime;
    }

    public void ApplyNetworkDamage(float damage, bool deadlyStrike = false)
    {
        ApplyDamage(damage, true, NapeWorldPosition, -transform.forward, deadlyStrike);
    }

    /// <summary>Non-recursive reflected damage used by Leonhart passive so reflection can never loop.</summary>
    public void ApplyReflectedDamage(float damage)
    {
        if (currentHealth <= 0f || damage <= 0f) return;
        if (networkManaged)
        {
            AOTNetworkTitan networkTitan = GetComponent<AOTNetworkTitan>();
            if (networkTitan != null && networkTitan.IsSpawned)
            {
                if (networkTitan.IsServer)
                    networkTitan.ApplyReflectedDamageOnServer(damage);
                return;
            }
        }
        ApplyDamage(damage, false, NapeWorldPosition, -transform.forward, false);
    }

    public void PlayLocalHitEffect(Vector3 hitPoint, Vector3 hitNormal)
    {
        AOTTitanHitEffectPool.Spawn(hitPoint, hitNormal);
    }

    void ApplyDamage(float damage, bool networkDamage, Vector3 hitPoint, Vector3 hitNormal, bool deadlyStrike = false)
    {
        if (currentHealth <= 0 || damage <= 0)
            return;

        // Apply the strongest active skill bonus once without multiplying them together.
        float skillMultiplier = deadlyStrike
            ? Mathf.Max(WeakPointDamageMultiplier, AOTSkillSystem.DeadlyStrikeDamageMultiplier)
            : WeakPointDamageMultiplier;
        float finalDamage = damage * skillMultiplier;
        currentHealth = Mathf.Max(0f, currentHealth - finalDamage);
        if (!networkDamage)
            PlayLocalHitEffect(hitPoint, hitNormal);

        UpdateHealthBar();

        if (currentHealth <= 0)
        {
            deathHandled = true;
            localWeakPointMarkExpiresAt = 0.0;
            networkWeakPointMarkExpiresAt = 0.0;
            if (networkDamage) return;
            AOTProgression.RecordTitanKilled();

            // Titan yok edilmeden önce ona bağlı kancaları bırak.
            TitanODMController[] controllers =
                FindObjectsByType<TitanODMController>();

            foreach (TitanODMController odm in controllers)
            {
                if (odm != null)
                    odm.ReleaseHooksOnTarget(transform);
            }

            Destroy(gameObject);
        }
    }

    void Update()
    {
        if (!isFlashing)
            return;

        flashTimer -= Time.deltaTime;

        if (flashTimer <= 0f)
        {
            for (int i = 0; i < titanRenderers.Length; i++)
            {
                if (titanRenderers[i] != null)
                    titanRenderers[i].SetPropertyBlock(originalPropertyBlocks[i]);
            }

            isFlashing = false;
        }
    }
    
    void FlashRed()
    {
        // Full-body red flash replaced by localized pooled hit VFX.
    }

    void UpdateHealthBar()
    {
        if (healthFill == null)
            return;

        float healthPercent = maxHealth > 0
            ? (float)currentHealth / maxHealth
            : 0f;

        RectTransform fillRect = healthFill.rectTransform;
        fillRect.anchorMin = new Vector2(0f, 0f);
        fillRect.anchorMax = new Vector2(0f, 1f);
        fillRect.pivot = new Vector2(0f, 0.5f);
        fillRect.offsetMin = new Vector2(0.02f, 0.02f);
        fillRect.offsetMax = new Vector2(0f, -0.02f);

        RectTransform backgroundRect =
            healthFill.transform.parent.GetComponent<RectTransform>();

        float inset = 0.04f;
        fillRect.sizeDelta = new Vector2(
            Mathf.Max(0f, (backgroundRect.rect.width - inset) * healthPercent),
            -0.04f
        );

        if (currentHealth >= 3f)
            healthFill.color = Color.green;
        else if (currentHealth > 1.5f)
            healthFill.color = Color.yellow;
        else
            healthFill.color = Color.red;
    }
}
