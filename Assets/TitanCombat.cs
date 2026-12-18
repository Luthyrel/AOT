using UnityEngine;

/// <summary>Resolves one sword swing against Titan napes in the space swept in front of the player.</summary>
public class TitanCombat : MonoBehaviour
{
    [Header("Legacy scene reference retained for compatibility; attacks use player facing")]
    public Transform playerCamera;

    [Header("Attack area")]
    public float attackRange = 4.8f;
    public Vector3 swingBox = new Vector3(2.8f, 2.6f, 4.8f);
    public float swingForwardOffset = 1.65f;
    public float swingHeight = 1.25f;
    [Range(0f, 180f)] public float backAngle = 70f;
    public int napeDamage = 1;

    [Header("Audio (optional clips; generated fallback used when empty)")]
    public AudioClip swordSwingClip;
    public AudioClip titanHitClip;
    [Range(0f, 1f)] public float swingVolume = 0.55f;
    [Range(0f, 1f)] public float hitVolume = 0.75f;

    private AudioSource audioSource;
    private AudioClip fallbackSwing;
    private AudioClip fallbackHit;
    private readonly RaycastHit[] occlusionHits = new RaycastHit[32];

    void Awake()
    {
        audioSource = GetComponent<AudioSource>();
        if (audioSource == null) audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0f;
        if (swordSwingClip == null) fallbackSwing = AOTAudioSynthesis.Get(AOTSoundEvent.SwordSwing);
        if (titanHitClip == null) fallbackHit = AOTAudioSynthesis.Get(AOTSoundEvent.TitanImpact);
    }

    /// <summary>Called as soon as the attack animation starts, whether or not it connects.</summary>
    public void PlaySwingSound()
    {
        PlayOneShot(swordSwingClip != null ? swordSwingClip : fallbackSwing, swingVolume);
    }

    /// <summary>Returns true only when a single valid rear nape has been hit.</summary>
    public bool Attack()
    {
        Vector3 forward = transform.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.001f) return false;
        forward.Normalize();

        Vector3 center = transform.position + Vector3.up * swingHeight + forward * swingForwardOffset;
        Quaternion orientation = Quaternion.LookRotation(forward, Vector3.up);
        Vector3 halfExtents = new Vector3(
            Mathf.Max(0.1f, swingBox.x * 0.5f),
            Mathf.Max(0.1f, swingBox.y * 0.5f),
            Mathf.Min(Mathf.Max(0.1f, swingBox.z * 0.5f), Mathf.Max(0.1f, attackRange * 0.5f)));

        TitanHealth[] titans = FindObjectsByType<TitanHealth>();
        TitanHealth bestTarget = null;
        float bestDistance = float.MaxValue;
        foreach (TitanHealth titan in titans)
        {
            if (titan == null || titan.napePoint == null || titan.IsDead) continue;

            Vector3 toPlayer = transform.position - titan.transform.position;
            toPlayer.y = 0f;
            Vector3 titanForward = titan.transform.forward;
            titanForward.y = 0f;
            if (toPlayer.sqrMagnitude < 0.001f || titanForward.sqrMagnitude < 0.001f) continue;

            // Keep the rear-only rule independent of the camera and the nape's visible placement.
            float rearDotLimit = -Mathf.Cos(backAngle * Mathf.Deg2Rad);
            if (Vector3.Dot(titanForward.normalized, toPlayer.normalized) > rearDotLimit) continue;

            Vector3 napeOffset = titan.napePoint.position - center;
            Vector3 localNape = Quaternion.Inverse(orientation) * napeOffset;
            if (Mathf.Abs(localNape.x) > halfExtents.x ||
                Mathf.Abs(localNape.y) > halfExtents.y ||
                Mathf.Abs(localNape.z) > halfExtents.z) continue;

            if (IsOccludedByWorld(titan, center, titan.napePoint.position)) continue;

            float distance = (titan.napePoint.position - transform.position).sqrMagnitude;
            if (distance < bestDistance)
            {
                bestDistance = distance;
                bestTarget = titan;
            }
        }

        if (bestTarget == null) return false;
        if (AOTProgression.MissionActive && AOTProgression.MissionBladeUsesRemaining <= 0) return false;
        if (!AOTProgression.ConsumeBladeUse()) return false;

        int damage = Mathf.Max(1, Mathf.RoundToInt(napeDamage * AOTProgression.GetDamageMultiplier()));
        bestTarget.TakeDamage(damage);
        PlayOneShot(titanHitClip != null ? titanHitClip : fallbackHit, hitVolume);
        return true;
    }

    void PlayOneShot(AudioClip clip, float volume)
    {
        if (audioSource != null && clip != null) audioSource.PlayOneShot(clip, volume * AOTAudioSettings.EffectGain);
    }

    bool IsOccludedByWorld(TitanHealth titan, Vector3 origin, Vector3 targetPoint)
    {
        Vector3 delta = targetPoint - origin;
        float distance = delta.magnitude;
        if (distance <= 0.01f) return false;
        int count = Physics.RaycastNonAlloc(origin, delta / distance, occlusionHits, distance,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        float nearestDistance = float.MaxValue;
        Transform nearestTransform = null;
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = occlusionHits[i];
            if (hit.collider == null || hit.transform == transform || hit.transform.IsChildOf(transform)) continue;
            if (hit.distance >= nearestDistance) continue;
            nearestDistance = hit.distance;
            nearestTransform = hit.transform;
        }
        if (nearestTransform == null) return false;
        return nearestTransform != titan.transform && !nearestTransform.IsChildOf(titan.transform);
    }

}
