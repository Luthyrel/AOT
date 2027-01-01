using System.Collections.Generic;
using UnityEngine;

/// <summary>Resolves a sword swing from the animated blade meshes against Titan napes.</summary>
public class TitanCombat : MonoBehaviour
{
    [Header("Legacy scene reference retained for compatibility; attacks use player facing")]
    public Transform playerCamera;

    [Header("Attack area")]
    public float attackRange = 4.8f;
    public Vector3 swingBox = new Vector3(2.8f, 2.6f, 4.8f);
    public float swingForwardOffset = 0.65f;
    public float swingHeight = 1.25f;
    [Range(0f, 180f)] public float backAngle = 70f;
    public int napeDamage = 1;
    [Min(0.02f)] public float bladeContactRadius = 0.12f;
    [Min(0.05f)] public float napeStrikeRadius = 0.35f;
    [Min(0.02f)] public float napeCoreRadius = 0.12f;
    [Min(0f)] public float napeBelowCenter = 0.6f;
    [Min(0f)] public float napeAboveCenter = 0.18f;

    [Header("Audio (optional clips; generated fallback used when empty)")]
    public AudioClip swordSwingClip;
    public AudioClip titanHitClip;
    [Range(0f, 1f)] public float swingVolume = 0.55f;
    [Range(0f, 1f)] public float hitVolume = 0.75f;

    private AudioSource audioSource;
    private AudioClip fallbackSwing;
    private AudioClip fallbackHit;
    private readonly Collider[] swordContactHits = new Collider[64];
    private readonly RaycastHit[] occlusionHits = new RaycastHit[32];
    private readonly BladeProbe[] bladeProbes = new BladeProbe[2];
    private readonly Vector3[] bladeStarts = new Vector3[2];
    private readonly Vector3[] bladeTips = new Vector3[2];
    private readonly Vector3[] previousBladeStarts = new Vector3[2];
    private readonly Vector3[] previousBladeTips = new Vector3[2];
    private bool hasPreviousBladeSample;
    private bool bladeUseConsumedThisSwing;
    private bool damageAppliedThisSwing;
    private readonly HashSet<TitanHealth> damagedTitansThisSwing = new HashSet<TitanHealth>();
    private float chargeDamageMultiplier = 1f;
    private TitanHealth[] titanTargets;

    private sealed class BladeProbe
    {
        public SkinnedMeshRenderer renderer;
        public Transform hand;
        public Mesh bakedMesh;
        public List<Vector3> vertices;
    }

    void Awake()
    {
        audioSource = GetComponent<AudioSource>();
        if (audioSource == null) audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0f;
        if (swordSwingClip == null) fallbackSwing = AOTAudioSynthesis.Get(AOTSoundEvent.SwordSwing);
        if (titanHitClip == null) fallbackHit = AOTAudioSynthesis.Get(AOTSoundEvent.TitanImpact);
        InitializeBladeProbes();
    }

    /// <summary>Called as soon as the attack animation starts, whether or not it connects.</summary>
    public void PlaySwingSound()
    {
        PlayOneShot(swordSwingClip != null ? swordSwingClip : fallbackSwing, swingVolume);
    }

    public void SetChargeMultiplier(float multiplier)
    {
        chargeDamageMultiplier = Mathf.Max(1f, multiplier);
    }

    public void BeginSwing()
    {
        hasPreviousBladeSample = false;
        bladeUseConsumedThisSwing = false;
        damageAppliedThisSwing = false;
        damagedTitansThisSwing.Clear();
        chargeDamageMultiplier = 1f;
    }

    /// <summary>
    /// Spends one blade use when an animated blade physically contacts a Titan.
    /// Damage is limited to the animated neck capsule while the player is behind
    /// the Titan. The sword pose is sampled through the swing window.
    /// </summary>
    public bool Attack()
    {
        if (damageAppliedThisSwing) return false;

        int bladeCount = UpdateBladeSegments();
        if (bladeCount == 0) return false;
        var titanTargets = TitanHealth.ActiveTitans;

        TitanHealth contactedTitan = null;
        TitanHealth napeTarget = null;
        float closestNapeDistance = float.MaxValue;
        float napeDamageScale = 0f;
        Vector3 napeHitPoint = Vector3.zero;
        Vector3 napeHitNormal = Vector3.up;
        TitanHealth faceTarget = null;
        byte faceEyeSide = 0; // 1 = Left, 2 = Right
        float closestFaceDistance = float.MaxValue;
        Vector3 faceHitPoint = Vector3.zero;
        Vector3 faceHitNormal = Vector3.forward;
        TitanHealth legTarget = null;
        byte legSide = 0; // 1 = Left, 2 = Right
        float closestLegDistance = float.MaxValue;
        Vector3 legHitPoint = Vector3.zero;
        Vector3 legHitNormal = Vector3.up;
        TitanHealth armTarget = null;
        byte armSide = 0; // 1 = Left, 2 = Right
        float closestArmDistance = float.MaxValue;
        Vector3 armHitPoint = Vector3.zero;
        Vector3 armHitNormal = Vector3.up;
        float contactRadius = Mathf.Max(0.02f, bladeContactRadius);
        float napeRadius = Mathf.Max(0.05f, napeStrikeRadius);
        float expandedNapeRadius = napeRadius + contactRadius;
        float napeRadiusSqr = expandedNapeRadius * expandedNapeRadius;
        float expandedCoreRadius = Mathf.Max(0.02f, napeCoreRadius) + contactRadius;
        float coreRadiusSqr = expandedCoreRadius * expandedCoreRadius;
        float napeBackAngle = Mathf.Min(backAngle, 55f);
        float rearDotLimit = -Mathf.Cos(napeBackAngle * Mathf.Deg2Rad);
        float frontDotLimit = Mathf.Cos(backAngle * Mathf.Deg2Rad);

        for (int bladeIndex = 0; bladeIndex < bladeCount; bladeIndex++)
        {
            int sampleCount = hasPreviousBladeSample ? 3 : 1;
            for (int sampleIndex = 0; sampleIndex < sampleCount; sampleIndex++)
            {
                float interpolation = sampleCount == 1 ? 1f : sampleIndex * 0.5f;
                Vector3 bladeStart = hasPreviousBladeSample
                    ? Vector3.Lerp(previousBladeStarts[bladeIndex], bladeStarts[bladeIndex], interpolation)
                    : bladeStarts[bladeIndex];
                Vector3 bladeTip = hasPreviousBladeSample
                    ? Vector3.Lerp(previousBladeTips[bladeIndex], bladeTips[bladeIndex], interpolation)
                    : bladeTips[bladeIndex];
                int contactCount = Physics.OverlapCapsuleNonAlloc(bladeStart, bladeTip, contactRadius,
                    swordContactHits, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);

                for (int contactIndex = 0; contactIndex < contactCount; contactIndex++)
                {
                    Collider contact = swordContactHits[contactIndex];
                    if (contact == null) continue;

                    TitanHealth titan = contact.GetComponentInParent<TitanHealth>();
                    if (titan == null || titan.IsDead) continue;

                    Vector3 bladeMidpoint = (bladeStart + bladeTip) * 0.5f;
                    Vector3 closestPoint = contact.ClosestPoint(bladeMidpoint);
                    if (IsOccludedByWorld(titan, bladeMidpoint, closestPoint)) continue;
                    contactedTitan = titan;
                }

                // The Titan prefab has only a root capsule collider. It does not
                // reach the animated neck or eyes, so nape and front face hits are
                // checked directly against the animated rig bones.
                for (int titanIndex = 0; titanTargets != null && titanIndex < titanTargets.Count; titanIndex++)
                {
                    TitanHealth titan = titanTargets[titanIndex];
                    if (titan == null || titan.IsDead) continue;

                    Vector3 toPlayer = transform.position - titan.transform.position;
                    toPlayer.y = 0f;
                    Vector3 titanForward = titan.transform.forward;
                    titanForward.y = 0f;
                    if (toPlayer.sqrMagnitude < 0.001f || titanForward.sqrMagnitude < 0.001f) continue;
                    float facingDot = Vector3.Dot(titanForward.normalized, toPlayer.normalized);

                    // Front-only eye/face blind check (does not trigger nape damage or stack while already blinded).
                    if (facingDot >= frontDotLimit && !titan.IsBlinded && titan.HasHeadBone)
                    {
                        float expandedEyeRadius = titan.FaceHitRadius + contactRadius;
                        float eyeRadiusSqr = expandedEyeRadius * expandedEyeRadius;
                        Vector3 leftEye = titan.GetEyeWorldPosition(true);
                        Vector3 rightEye = titan.GetEyeWorldPosition(false);

                        Vector3 leftBladePt = ClosestPointOnSegment(leftEye, bladeStart, bladeTip);
                        float leftDistSqr = (leftEye - leftBladePt).sqrMagnitude;
                        if (leftDistSqr <= eyeRadiusSqr && leftDistSqr < closestFaceDistance &&
                            !IsOccludedByWorld(titan, leftBladePt, leftEye))
                        {
                            closestFaceDistance = leftDistSqr;
                            faceTarget = titan;
                            faceEyeSide = 1;
                            faceHitPoint = (leftBladePt + leftEye) * 0.5f;
                            Vector3 dir = leftBladePt - leftEye;
                            faceHitNormal = dir.sqrMagnitude > 0.0001f ? dir.normalized : titan.transform.forward;
                        }

                        Vector3 rightBladePt = ClosestPointOnSegment(rightEye, bladeStart, bladeTip);
                        float rightDistSqr = (rightEye - rightBladePt).sqrMagnitude;
                        if (rightDistSqr <= eyeRadiusSqr && rightDistSqr < closestFaceDistance &&
                            !IsOccludedByWorld(titan, rightBladePt, rightEye))
                        {
                            closestFaceDistance = rightDistSqr;
                            faceTarget = titan;
                            faceEyeSide = 2;
                            faceHitPoint = (rightBladePt + rightEye) * 0.5f;
                            Vector3 dir = rightBladePt - rightEye;
                            faceHitNormal = dir.sqrMagnitude > 0.0001f ? dir.normalized : titan.transform.forward;
                        }
                    }

                    // Ankle/foot knockdown check (works from any angle around the Titan's feet).
                    if (!titan.IsKnockedDown && titan.HasLegBones)
                    {
                        float expandedAnkleRadius = titan.AnkleHitRadius + contactRadius;
                        float ankleRadiusSqr = expandedAnkleRadius * expandedAnkleRadius;
                        Vector3 leftFoot = titan.GetFootWorldPosition(true);
                        Vector3 rightFoot = titan.GetFootWorldPosition(false);

                        Vector3 leftFootBladePt = ClosestPointOnSegment(leftFoot, bladeStart, bladeTip);
                        float leftFootDistSqr = (leftFoot - leftFootBladePt).sqrMagnitude;
                        if (leftFootDistSqr <= ankleRadiusSqr && leftFootDistSqr < closestLegDistance &&
                            !IsOccludedByWorld(titan, leftFootBladePt, leftFoot))
                        {
                            closestLegDistance = leftFootDistSqr;
                            legTarget = titan;
                            legSide = 1;
                            legHitPoint = (leftFootBladePt + leftFoot) * 0.5f;
                            Vector3 dir = leftFootBladePt - leftFoot;
                            legHitNormal = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector3.up;
                        }

                        Vector3 rightFootBladePt = ClosestPointOnSegment(rightFoot, bladeStart, bladeTip);
                        float rightFootDistSqr = (rightFoot - rightFootBladePt).sqrMagnitude;
                        if (rightFootDistSqr <= ankleRadiusSqr && rightFootDistSqr < closestLegDistance &&
                            !IsOccludedByWorld(titan, rightFootBladePt, rightFoot))
                        {
                            closestLegDistance = rightFootDistSqr;
                            legTarget = titan;
                            legSide = 2;
                            legHitPoint = (rightFootBladePt + rightFoot) * 0.5f;
                            Vector3 dir = rightFootBladePt - rightFoot;
                            legHitNormal = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector3.up;
                        }
                    }

                    // Left & Right arm disable check using the exact same capsule proportions as ODM hooking
                    // (upperArm->elbow: 0.11 * refScale, elbow->hand: 0.09 * refScale).
                    float expandedUpperArmRadius = titan.UpperArmHitRadius + contactRadius;
                    float upperArmRadiusSqr = expandedUpperArmRadius * expandedUpperArmRadius;
                    float expandedForeArmRadius = titan.ForeArmHitRadius + contactRadius;
                    float foreArmRadiusSqr = expandedForeArmRadius * expandedForeArmRadius;
                    for (int sideIndex = 0; sideIndex < 2; sideIndex++)
                    {
                        byte candidateSide = (byte)(sideIndex + 1); // 1 = Left, 2 = Right
                        bool isLeftArm = candidateSide == 1;
                        if (titan.IsArmDisabled(candidateSide) || !titan.HasArmBones(isLeftArm))
                            continue;
                        if (!titan.TryGetArmSegment(isLeftArm, out Vector3 upperPos, out Vector3 elbowPos, out Vector3 handPos))
                            continue;

                        for (int step = 0; step <= 6; step++)
                        {
                            float t = step / 6f;
                            bool isUpper = t <= 0.5f;
                            Vector3 samplePt = isUpper
                                ? Vector3.Lerp(upperPos, elbowPos, t * 2f)
                                : Vector3.Lerp(elbowPos, handPos, (t - 0.5f) * 2f);
                            float segRadiusSqr = isUpper ? upperArmRadiusSqr : foreArmRadiusSqr;
                            Vector3 armBladePt = ClosestPointOnSegment(samplePt, bladeStart, bladeTip);
                            float distSqr = (samplePt - armBladePt).sqrMagnitude;
                            if (distSqr <= segRadiusSqr && distSqr < closestArmDistance &&
                                !IsOccludedByWorld(titan, armBladePt, samplePt))
                            {
                                closestArmDistance = distSqr;
                                armTarget = titan;
                                armSide = candidateSide;
                                armHitPoint = (armBladePt + samplePt) * 0.5f;
                                Vector3 dir = armBladePt - samplePt;
                                armHitNormal = dir.sqrMagnitude > 0.0001f ? dir.normalized : titan.transform.right * (isLeftArm ? -1f : 1f);
                            }
                        }
                    }

                    Vector3 exactNape = titan.NapeWorldPosition;
                    Vector3 headward = titan.NapeHeadwardDirection;

                    bool exposedTopNape = titan.IsKnockedDown || titan.IsCartAbnormal;
                    if (exposedTopNape)
                    {
                        // When kneeling or crawling low (Cart Titan), the neck shifts forward and faces upward.
                        // Measure the player angle relative to the nape itself with a wider top-down/rear allowance
                        // so forward/downward slashes into the ground-level nape register cleanly.
                        Vector3 napeToPlayer = transform.position - exactNape;
                        napeToPlayer.y = 0f;
                        float knockedRearLimit = -Mathf.Cos(Mathf.Min(backAngle, titan.IsCartAbnormal ? 78f : 65f) * Mathf.Deg2Rad);
                        if (napeToPlayer.sqrMagnitude > 0.001f)
                        {
                            float napeFacingDot = Vector3.Dot(titanForward.normalized, napeToPlayer.normalized);
                            if (napeFacingDot > knockedRearLimit && !(titan.IsCartAbnormal && transform.position.y >= exactNape.y + 0.5f)) continue;
                        }
                    }
                    else if (facingDot > rearDotLimit)
                    {
                        continue;
                    }

                    float titanHeadScale = titan.HeadWorldScale;
                    // Keep standing nape zone strictly on lower hair, neck, and top of upper back
                    // with a hard vertical cut so the capsule bottom cap cannot hit mid-back.
                    // When knocked down or crawling low (Cart Titan), allow a fuller neck margin so slashes connect cleanly
                    // even when the player stands on top of the Cart Titan's solid body collider.
                    float effectiveAbove = titan.IsCartAbnormal
                        ? Mathf.Max(0.35f, titanHeadScale * 0.55f)
                        : Mathf.Max(0.20f, titanHeadScale * (exposedTopNape ? 0.44f : 0.32f));
                    float effectiveBelow = titan.IsCartAbnormal
                        ? Mathf.Max(0.25f, titanHeadScale * 0.45f)
                        : Mathf.Max(0.10f, titanHeadScale * (exposedTopNape ? 0.34f : 0.18f));
                    float effectiveNapeRadius = (titan.IsCartAbnormal
                        ? Mathf.Max(0.48f, titanHeadScale * 0.65f)
                        : Mathf.Max(0.22f, titanHeadScale * (exposedTopNape ? 0.44f : 0.28f))) + contactRadius;
                    float effectiveNapeRadiusSqr = effectiveNapeRadius * effectiveNapeRadius;
                    float effectiveCoreRadius = (titan.IsCartAbnormal
                        ? Mathf.Max(0.30f, titanHeadScale * 0.42f)
                        : Mathf.Max(0.14f, titanHeadScale * (exposedTopNape ? 0.28f : 0.18f))) + contactRadius;
                    float effectiveCoreRadiusSqr = effectiveCoreRadius * effectiveCoreRadius;

                    Vector3 zoneLow = exactNape - headward * effectiveBelow;
                    Vector3 zoneHigh = exactNape + headward * effectiveAbove;
                    Vector3 bladePoint = bladeStart;
                    Vector3 targetPoint = exactNape;
                    float zoneDistanceSqr = float.MaxValue;
                    for (int napeStep = 0; napeStep <= 10; napeStep++)
                    {
                        Vector3 axisPoint = Vector3.Lerp(zoneLow, zoneHigh, napeStep / 10f);
                        Vector3 bladeAxisPoint = ClosestPointOnSegment(axisPoint, bladeStart, bladeTip);
                        float distanceSqr = (axisPoint - bladeAxisPoint).sqrMagnitude;
                        if (distanceSqr < zoneDistanceSqr)
                        {
                            zoneDistanceSqr = distanceSqr;
                            bladePoint = bladeAxisPoint;
                            targetPoint = axisPoint;
                        }
                    }

                    float bladeHeadwardOffset = Vector3.Dot(bladePoint - exactNape, headward);
                    if (zoneDistanceSqr > effectiveNapeRadiusSqr ||
                        (!exposedTopNape && (bladeHeadwardOffset < -effectiveBelow || bladeHeadwardOffset > effectiveAbove)) ||
                        IsOccludedByWorld(titan, bladePoint, targetPoint)) continue;

                    float damageScale = zoneDistanceSqr <= effectiveCoreRadiusSqr ? 1f : 0.5f;
                    if (zoneDistanceSqr < closestNapeDistance)
                    {
                        closestNapeDistance = zoneDistanceSqr;
                        napeTarget = titan;
                        napeDamageScale = damageScale;
                        napeHitPoint = (bladePoint + targetPoint) * 0.5f;
                        Vector3 hitDir = bladePoint - targetPoint;
                        if (hitDir.sqrMagnitude < 0.0001f)
                            hitDir = transform.position - targetPoint;
                        napeHitNormal = hitDir.sqrMagnitude > 0.0001f ? hitDir.normalized : -titan.transform.forward;
                    }
                }
            }
        }

        // Keep the previous animated blade pose so the next frame checks the
        // short swept path too; fast slashes can cross the nape between frames.
        for (int i = 0; i < bladeCount; i++)
        {
            previousBladeStarts[i] = bladeStarts[i];
            previousBladeTips[i] = bladeTips[i];
        }
        hasPreviousBladeSample = true;

        if (contactedTitan == null && napeTarget == null && faceTarget == null && legTarget == null && armTarget == null) return false;
        if (!bladeUseConsumedThisSwing)
        {
            bool ackermanNapeSave = napeTarget != null && AOTFamilySystem.IsActiveFamily(AOTFamilyId.Ackerman);
            if (!ackermanNapeSave)
            {
                if (AOTProgression.MissionActive && AOTProgression.MissionBladeUsesRemaining <= 0) return false;
                if (!AOTProgression.ConsumeBladeUse()) return false;
            }
            bladeUseConsumedThisSwing = true;
        }

        if (napeTarget == null)
        {
            if (faceTarget != null && faceEyeSide != 0)
            {
                bool triggered = faceTarget.TryTriggerFaceBlind(faceEyeSide, faceHitPoint, faceHitNormal);
                Debug.Log($"[FaceBlindDebug] HIT {(faceEyeSide == 1 ? "LEFT" : "RIGHT")} eye on {faceTarget.name} dist={Mathf.Sqrt(closestFaceDistance):F2}m hit={faceHitPoint} triggered={triggered}");
                if (triggered)
                {
                    AOTAttackTitanShifter.NotifyHumanDamageDealt(GetComponent<TitanPlayerController>(), 4.0f);
                    damageAppliedThisSwing = true;
                    PlayOneShot(titanHitClip != null ? titanHitClip : fallbackHit, hitVolume);
                    return true;
                }
            }
            if (legTarget != null && legSide != 0)
            {
                bool triggered = legTarget.TryTriggerLegKnockdown(legSide, legHitPoint, legHitNormal);
                if (triggered)
                {
                    AOTAttackTitanShifter.NotifyHumanDamageDealt(GetComponent<TitanPlayerController>(), 4.0f);
                    damageAppliedThisSwing = true;
                    PlayOneShot(titanHitClip != null ? titanHitClip : fallbackHit, hitVolume);
                    return true;
                }
            }
            if (armTarget != null && armSide != 0)
            {
                bool triggered = armTarget.TryTriggerArmDisable(armSide, armHitPoint, armHitNormal);
                if (triggered)
                {
                    AOTAttackTitanShifter.NotifyHumanDamageDealt(GetComponent<TitanPlayerController>(), 3.5f);
                    damageAppliedThisSwing = true;
                    PlayOneShot(titanHitClip != null ? titanHitClip : fallbackHit, hitVolume);
                    return true;
                }
            }
            return false;
        }

        if (damagedTitansThisSwing.Contains(napeTarget)) return false;

        float damage = AOTProgression.GetTitanNapeDamage(napeDamage) * napeDamageScale * chargeDamageMultiplier;
        // Reiss passive: +50% damage dealt when strictly below 30% max HP (applied once).
        TitanPlayerController ownerCtrl = GetComponent<TitanPlayerController>();
        if (ownerCtrl != null && ownerCtrl.maxHealth > 0 && AOTFamilySystem.IsActiveFamily(AOTFamilyId.Reiss))
        {
            float hpRatio = ownerCtrl.currentHealth / (float)ownerCtrl.maxHealth;
            if (hpRatio < 0.30f)
                damage *= 1.5f;
        }
        bool useDeadlyStrike = AOTSkillSystem.ConsumeDeadlyStrike();
        float effectiveSkillMultiplier = useDeadlyStrike
            ? Mathf.Max(napeTarget.WeakPointDamageMultiplier, AOTSkillSystem.DeadlyStrikeDamageMultiplier)
            : napeTarget.WeakPointDamageMultiplier;
        // Local stat tracks effective damage; actual HP multiplier is applied once inside TitanHealth.ApplyDamage.
        int appliedDamage = Mathf.CeilToInt(Mathf.Min(damage * effectiveSkillMultiplier, napeTarget.CurrentHealth));
        napeTarget.TakeDamage(damage, napeHitPoint, napeHitNormal, useDeadlyStrike);
        AOTProgression.RecordOdmDamage(appliedDamage);
        AOTAttackTitanShifter.NotifyHumanDamageDealt(ownerCtrl, appliedDamage);
        damagedTitansThisSwing.Add(napeTarget);
        damageAppliedThisSwing = true;
        PlayOneShot(titanHitClip != null ? titanHitClip : fallbackHit, hitVolume);
        return true;
    }

    void InitializeBladeProbes()
    {
        Animator animator = GetComponentInChildren<Animator>();
        if (animator == null) return;

        Transform leftHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
        Transform rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
        SkinnedMeshRenderer[] renderers = GetComponentsInChildren<SkinnedMeshRenderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            SkinnedMeshRenderer candidate = renderers[i];
            if (bladeProbes[0] == null && candidate.name.Contains("SwordL"))
                bladeProbes[0] = CreateBladeProbe(candidate, leftHand);
            else if (bladeProbes[1] == null && candidate.name.Contains("SwordR"))
                bladeProbes[1] = CreateBladeProbe(candidate, rightHand);
        }
    }

    static BladeProbe CreateBladeProbe(SkinnedMeshRenderer renderer, Transform hand)
    {
        if (renderer == null || hand == null || renderer.sharedMesh == null)
            return null;

        return new BladeProbe
        {
            renderer = renderer,
            hand = hand,
            bakedMesh = new Mesh { name = renderer.name + "_CombatProbeRuntime", hideFlags = HideFlags.DontSave },
            vertices = new List<Vector3>(renderer.sharedMesh.vertexCount)
        };
    }

    int UpdateBladeSegments()
    {
        int segmentCount = 0;
        for (int i = 0; i < bladeProbes.Length; i++)
        {
            BladeProbe probe = bladeProbes[i];
            if (probe == null || probe.renderer == null || probe.hand == null || probe.bakedMesh == null)
                continue;

            probe.renderer.BakeMesh(probe.bakedMesh);
            probe.bakedMesh.GetVertices(probe.vertices);
            Vector3 grip = probe.hand.position;
            Vector3 tip = grip;
            float closestSqrDistance = float.MaxValue;
            float farthestSqrDistance = 0f;
            for (int vertexIndex = 0; vertexIndex < probe.vertices.Count; vertexIndex++)
            {
                Vector3 worldVertex = probe.renderer.transform.TransformPoint(probe.vertices[vertexIndex]);
                float distance = (worldVertex - probe.hand.position).sqrMagnitude;
                if (distance < closestSqrDistance)
                {
                    closestSqrDistance = distance;
                    grip = worldVertex;
                }
                if (distance > farthestSqrDistance)
                {
                    farthestSqrDistance = distance;
                    tip = worldVertex;
                }
            }

            if (farthestSqrDistance < 0.01f)
                continue;

            bladeStarts[segmentCount] = grip;
            bladeTips[segmentCount] = tip;
            segmentCount++;
        }

        return segmentCount;
    }

    /// <summary>Updates and returns the current animated world-space grip and tip of both swords.</summary>
    public int GetLiveBladeSegments(Vector3[] outStarts, Vector3[] outTips)
    {
        int count = UpdateBladeSegments();
        int copyCount = Mathf.Min(count, Mathf.Min(outStarts.Length, outTips.Length));
        for (int i = 0; i < copyCount; i++)
        {
            outStarts[i] = bladeStarts[i];
            outTips[i] = bladeTips[i];
        }
        return copyCount;
    }

    static Vector3 ClosestPointOnSegment(Vector3 point, Vector3 start, Vector3 end)
    {
        Vector3 segment = end - start;
        float lengthSquared = segment.sqrMagnitude;
        if (lengthSquared < 0.0001f) return start;
        float amount = Mathf.Clamp01(Vector3.Dot(point - start, segment) / lengthSquared);
        return start + segment * amount;
    }

    void OnDestroy()
    {
        for (int i = 0; i < bladeProbes.Length; i++)
        {
            if (bladeProbes[i] != null && bladeProbes[i].bakedMesh != null)
                Destroy(bladeProbes[i].bakedMesh);
        }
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
