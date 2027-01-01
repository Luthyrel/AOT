using UnityEngine;

/// <summary>
/// Custom anatomy-matched quadruped locomotion and pounce (CartLunge) animation controller
/// for the Abnormal Cart Titan (AoTWA_Cart).
/// Uses real world-space Two-Bone IK to keep all four limbs planted on the ground while walking
/// with a diagonal quadruped gait (FL+BR, FR+BL) instead of floating/swimming on a standing Humanoid clip.
/// Runs at ExecutionOrder(20) so blind/arm-disable/attack IKs can layer cleanly on top.
/// </summary>
[DefaultExecutionOrder(20)]
[DisallowMultipleComponent]
public sealed class TitanCartCrawlerIK : MonoBehaviour
{
    private Animator animator;
    private TitanHealth titanHealth;
    private TitanAI titanAi;

    private Transform hipsBone;
    private Transform spineBone;
    private Transform chestBone;
    private Transform neckBone;
    private Transform headBone;
    private Transform leftUpperArm, leftForeArm, leftHand;
    private Transform rightUpperArm, rightForeArm, rightHand;
    private Transform leftUpperLeg, leftLowerLeg, leftFoot;
    private Transform rightUpperLeg, rightLowerLeg, rightFoot;

    // Captured bind pose so we NEVER stack rotations frame-over-frame or rely on standing Mixamo clips.
    private bool bindCaptured;
    private bool bonesResolved;
    private Vector3 hipsBindLocalPos;
    private Quaternion hipsBindLocalRot, spineBindLocalRot, chestBindLocalRot;
    private Quaternion neckBindLocalRot, headBindLocalRot;
    private Quaternion lUpperArmBind, lForeArmBind, lHandBind;
    private Quaternion rUpperArmBind, rForeArmBind, rHandBind;
    private Quaternion lUpperLegBind, lLowerLegBind, lFootBind;
    private Quaternion rUpperLegBind, rLowerLegBind, rFootBind;

    // Measured limb geometry from bind pose (in world units at current prefab scale).
    private float frontLimbReach = 1.8f;
    private float hindLimbReach = 1.6f;
    private Vector3 flRestOffsetLocal;
    private Vector3 frRestOffsetLocal;
    private Vector3 blRestOffsetLocal;
    private Vector3 brRestOffsetLocal;
    private float hipsHeightAboveGround = 1.4f;

    // Procedural animation state.
    private float gaitPhase;
    private float smoothedWalkWeight;
    private float smoothedBodyPitchDeg;
    private float smoothedHeadLiftDeg;
    private float smoothedCrouchOffset;
    private float smoothedArmReach;
    private float smoothedLegKick;
    private float idleBreathPhase;

    // Solid horizontal torso collider + snug head collider so players cannot grapple or walk inside the Cart Titan.
    private CapsuleCollider cartBodyCollider;
    private Transform cartBodyColliderTransform;
    private SphereCollider cartHeadCollider;
    private Transform cartHeadColliderTransform;

    public void Initialize(TitanHealth owner)
    {
        titanHealth = owner;
        if (animator == null) animator = GetComponent<Animator>();
        if (titanAi == null && titanHealth != null) titanAi = titanHealth.GetComponent<TitanAI>();
        bonesResolved = false;
        bindCaptured = false;
        ResolveBones();
        EnsureCartBodyCollider();
    }

    void Awake()
    {
        if (animator == null) animator = GetComponent<Animator>();
        if (titanHealth == null) titanHealth = GetComponentInParent<TitanHealth>();
        if (titanAi == null) titanAi = GetComponentInParent<TitanAI>();
        ResolveBones();
    }

    void ResolveBones()
    {
        if (bonesResolved) return;

        if (animator != null && animator.isHuman && animator.avatar != null && animator.avatar.isValid)
        {
            hipsBone = animator.GetBoneTransform(HumanBodyBones.Hips);
            spineBone = animator.GetBoneTransform(HumanBodyBones.Spine);
            chestBone = animator.GetBoneTransform(HumanBodyBones.Chest);
            neckBone = animator.GetBoneTransform(HumanBodyBones.Neck);
            headBone = animator.GetBoneTransform(HumanBodyBones.Head);
            leftUpperArm = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            leftForeArm = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            leftHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
            rightUpperArm = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            rightForeArm = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
            rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
            leftUpperLeg = animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
            leftLowerLeg = animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
            leftFoot = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
            rightUpperLeg = animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
            rightLowerLeg = animator.GetBoneTransform(HumanBodyBones.RightLowerLeg);
            rightFoot = animator.GetBoneTransform(HumanBodyBones.RightFoot);
        }

        // Disable the standing Mixamo Animator evaluation on Cart Titan so standing clips
        // never twist or lift Cart Titan's already-quadruped skeleton off the ground.
        if (animator != null && titanAi != null && titanAi.isCartTitan)
        {
            animator.enabled = false;
        }

        // Prevent Unity from frustum-culling the Cart Titan when procedural quadruped IK moves bones.
        SkinnedMeshRenderer[] cartSmrs = GetComponentsInChildren<SkinnedMeshRenderer>(true);
        for (int i = 0; i < cartSmrs.Length; i++)
        {
            if (cartSmrs[i] != null)
            {
                cartSmrs[i].updateWhenOffscreen = true;
                cartSmrs[i].enabled = true;
            }
        }

        CaptureBindPose();
        bonesResolved = true;
    }

    void CaptureBindPose()
    {
        if (bindCaptured || hipsBone == null || titanHealth == null) return;
        Transform root = titanHealth.transform;

        hipsBindLocalPos = hipsBone.localPosition;
        hipsBindLocalRot = hipsBone.localRotation;
        if (spineBone != null) spineBindLocalRot = spineBone.localRotation;
        if (chestBone != null) chestBindLocalRot = chestBone.localRotation;
        if (neckBone != null) neckBindLocalRot = neckBone.localRotation;
        if (headBone != null) headBindLocalRot = headBone.localRotation;

        if (leftUpperArm != null) lUpperArmBind = leftUpperArm.localRotation;
        if (leftForeArm != null) lForeArmBind = leftForeArm.localRotation;
        if (leftHand != null) lHandBind = leftHand.localRotation;
        if (rightUpperArm != null) rUpperArmBind = rightUpperArm.localRotation;
        if (rightForeArm != null) rForeArmBind = rightForeArm.localRotation;
        if (rightHand != null) rHandBind = rightHand.localRotation;

        if (leftUpperLeg != null) lUpperLegBind = leftUpperLeg.localRotation;
        if (leftLowerLeg != null) lLowerLegBind = leftLowerLeg.localRotation;
        if (leftFoot != null) lFootBind = leftFoot.localRotation;
        if (rightUpperLeg != null) rUpperLegBind = rightUpperLeg.localRotation;
        if (rightLowerLeg != null) rLowerLegBind = rightLowerLeg.localRotation;
        if (rightFoot != null) rFootBind = rightFoot.localRotation;

        // Measure limb lengths from bind pose.
        if (leftUpperArm != null && leftForeArm != null && leftHand != null)
            frontLimbReach = Vector3.Distance(leftUpperArm.position, leftForeArm.position)
                           + Vector3.Distance(leftForeArm.position, leftHand.position);
        if (leftUpperLeg != null && leftLowerLeg != null && leftFoot != null)
            hindLimbReach = Vector3.Distance(leftUpperLeg.position, leftLowerLeg.position)
                          + Vector3.Distance(leftLowerLeg.position, leftFoot.position);

        // Compute natural ground-plane paw/foot rest positions in root local space.
        float avgLimbLen = Mathf.Max(0.8f, (frontLimbReach + hindLimbReach) * 0.5f);
        hipsHeightAboveGround = Mathf.Clamp(avgLimbLen * 0.72f, 1.25f, 2.55f);

        float shoulderWidth = (leftUpperArm != null && rightUpperArm != null)
            ? Mathf.Max(0.45f, Vector3.Distance(leftUpperArm.position, rightUpperArm.position) * 0.55f)
            : 0.7f;
        float hipWidth = (leftUpperLeg != null && rightUpperLeg != null)
            ? Mathf.Max(0.45f, Vector3.Distance(leftUpperLeg.position, rightUpperLeg.position) * 0.58f)
            : 0.65f;

        Vector3 frontRef = (leftUpperArm != null && rightUpperArm != null)
            ? root.InverseTransformPoint((leftUpperArm.position + rightUpperArm.position) * 0.5f)
            : new Vector3(0f, hipsHeightAboveGround, avgLimbLen * 0.55f);
        Vector3 backRef = (leftUpperLeg != null && rightUpperLeg != null)
            ? root.InverseTransformPoint((leftUpperLeg.position + rightUpperLeg.position) * 0.5f)
            : new Vector3(0f, hipsHeightAboveGround, -avgLimbLen * 0.45f);

        flRestOffsetLocal = new Vector3(-shoulderWidth, 0.46f, frontRef.z + avgLimbLen * 0.10f);
        frRestOffsetLocal = new Vector3(shoulderWidth, 0.46f, frontRef.z + avgLimbLen * 0.10f);
        blRestOffsetLocal = new Vector3(-hipWidth, 0.46f, backRef.z - avgLimbLen * 0.08f);
        brRestOffsetLocal = new Vector3(hipWidth, 0.46f, backRef.z - avgLimbLen * 0.08f);

        bindCaptured = true;
    }

    void RestoreBindPose()
    {
        if (!bindCaptured) return;
        hipsBone.localPosition = hipsBindLocalPos;
        hipsBone.localRotation = hipsBindLocalRot;
        if (spineBone != null) spineBone.localRotation = spineBindLocalRot;
        if (chestBone != null) chestBone.localRotation = chestBindLocalRot;
        if (neckBone != null) neckBone.localRotation = neckBindLocalRot;
        if (headBone != null) headBone.localRotation = headBindLocalRot;

        if (leftUpperArm != null) leftUpperArm.localRotation = lUpperArmBind;
        if (leftForeArm != null) leftForeArm.localRotation = lForeArmBind;
        if (leftHand != null) leftHand.localRotation = lHandBind;
        if (rightUpperArm != null) rightUpperArm.localRotation = rUpperArmBind;
        if (rightForeArm != null) rightForeArm.localRotation = rForeArmBind;
        if (rightHand != null) rightHand.localRotation = rHandBind;

        if (leftUpperLeg != null) leftUpperLeg.localRotation = lUpperLegBind;
        if (leftLowerLeg != null) leftLowerLeg.localRotation = lLowerLegBind;
        if (leftFoot != null) leftFoot.localRotation = lFootBind;
        if (rightUpperLeg != null) rightUpperLeg.localRotation = rUpperLegBind;
        if (rightLowerLeg != null) rightLowerLeg.localRotation = rLowerLegBind;
        if (rightFoot != null) rightFoot.localRotation = rFootBind;
    }

    void LateUpdate()
    {
        if (titanHealth == null || titanHealth.IsDead) return;
        if (titanAi == null) titanAi = titanHealth.GetComponent<TitanAI>();
        if (titanAi == null || !titanAi.isCartTitan) return;
        if (!bonesResolved) ResolveBones();
        if (!bindCaptured || hipsBone == null) return;

        // Always start from clean bind pose so rotations never accumulate or drift.
        RestoreBindPose();

        float dt = Time.deltaTime;
        Transform root = titanHealth.transform;
        Vector3 forward = root.forward;
        Vector3 right = root.right;
        Vector3 up = Vector3.up;
        float groundY = root.position.y;

        bool isLunging = titanAi.CurrentAttackType == TitanAI.TitanAttackType.CartLunge;
        TitanAI.TitanAttackPhase phase = titanAi.CurrentAttackPhase;
        float t = Mathf.Clamp01(titanAi.CurrentAttackPhaseNormalized);

        bool isMoving = !isLunging && !titanHealth.IsBlinded && !titanHealth.IsKnockedDown && titanAi.IsMovingForProcedural;
        smoothedWalkWeight = Mathf.MoveTowards(smoothedWalkWeight, isMoving ? 1f : 0f, dt * 6f);
        if (smoothedWalkWeight > 0.01f)
            gaitPhase += dt * Mathf.Max(4.2f, titanAi.moveSpeed * 2.1f);
        idleBreathPhase += dt * 1.8f;

        // Targets for torso posture and pounce choreography.
        float targetCrouch = 0f;
        float targetPitch = 0f;
        float targetHeadLift = -6f;
        float targetArmReach = 0f;
        float targetLegKick = 0f;

        if (isLunging)
        {
            if (phase == TitanAI.TitanAttackPhase.Telegraph)
            {
                float e = Smooth01(t);
                targetCrouch = Mathf.Lerp(0f, -0.45f, e);     // Coil low close to ground
                targetPitch = Mathf.Lerp(0f, 12f, e);         // Nose tilts down to launch
                targetHeadLift = Mathf.Lerp(-6f, -22f, e);    // Head locks straight on player
                targetArmReach = Mathf.Lerp(0f, -0.45f, e);   // Pull front paws back
                targetLegKick = Mathf.Lerp(0f, -0.35f, e);    // Tuck hind legs under
            }
            else if (phase == TitanAI.TitanAttackPhase.Active)
            {
                float arc = Mathf.Sin(t * Mathf.PI);
                targetCrouch = Mathf.Lerp(-0.45f, 0.25f, arc); // Spring off the ground
                targetPitch = Mathf.Lerp(12f, -14f, arc);      // Chest stretches forward nose-up
                targetHeadLift = Mathf.Lerp(-22f, 4f, arc);
                targetArmReach = Mathf.Lerp(1.2f, 0.55f, t);   // Reach paws straight ahead
                targetLegKick = Mathf.Lerp(-0.35f, 1.15f, Smooth01(t)); // Drive hind legs back
            }
            else if (phase == TitanAI.TitanAttackPhase.Recovery)
            {
                float e = Smooth01(t);
                targetCrouch = Mathf.Lerp(-0.32f, 0f, e);      // Absorb landing then rise
                targetPitch = Mathf.Lerp(10f, 0f, e);
                targetHeadLift = Mathf.Lerp(2f, -6f, e);
                targetArmReach = Mathf.Lerp(0.55f, 0f, e);
                targetLegKick = Mathf.Lerp(0.45f, 0f, e);
            }
        }
        else if (titanHealth.IsBlinded)
        {
            targetCrouch = -0.32f;
            targetPitch = 6f;
            targetHeadLift = 12f;
        }
        else if (titanHealth.IsKnockedDown)
        {
            targetCrouch = -0.58f;
            targetPitch = 14f;
            targetHeadLift = 16f;
        }

        float blend = 1f - Mathf.Exp(-(isLunging ? 12f : 7f) * dt);
        smoothedCrouchOffset = Mathf.Lerp(smoothedCrouchOffset, targetCrouch, blend);
        smoothedBodyPitchDeg = Mathf.Lerp(smoothedBodyPitchDeg, targetPitch, blend);
        smoothedHeadLiftDeg = Mathf.Lerp(smoothedHeadLiftDeg, targetHeadLift, blend);
        smoothedArmReach = Mathf.Lerp(smoothedArmReach, targetArmReach, blend);
        smoothedLegKick = Mathf.Lerp(smoothedLegKick, targetLegKick, blend);

        // Ground the hips precisely at quadruped height (no more floating 3–4m in the air!).
        float walkBob = Mathf.Abs(Mathf.Sin(gaitPhase)) * 0.14f * smoothedWalkWeight;
        float breathBob = Mathf.Sin(idleBreathPhase) * 0.04f * (1f - smoothedWalkWeight);
        Vector3 hipsWorldPos = hipsBone.position;
        hipsWorldPos.y = groundY + hipsHeightAboveGround + smoothedCrouchOffset + walkBob + breathBob;
        hipsBone.position = hipsWorldPos;

        // Subtle lateral sway while stalking on all fours.
        float sway = Mathf.Sin(gaitPhase) * 3.5f * smoothedWalkWeight;
        if (Mathf.Abs(smoothedBodyPitchDeg) > 0.01f || Mathf.Abs(sway) > 0.01f)
            hipsBone.rotation = Quaternion.AngleAxis(smoothedBodyPitchDeg, right) * Quaternion.AngleAxis(sway, forward) * hipsBone.rotation;

        if (neckBone != null)
            neckBone.rotation = Quaternion.AngleAxis(smoothedHeadLiftDeg * 0.45f, right) * neckBone.rotation;
        if (headBone != null)
            headBone.rotation = Quaternion.AngleAxis(smoothedHeadLiftDeg * 0.55f, right) * headBone.rotation;

        // Compute diagonal quadruped gait targets on the ground plane:
        // Pair A: Front-Left + Back-Right | Pair B: Front-Right + Back-Left
        float strideLen = Mathf.Clamp(frontLimbReach * 0.42f, 0.55f, 1.05f);
        float liftHeight = Mathf.Clamp(frontLimbReach * 0.24f, 0.28f, 0.55f);

        Vector3 flTarget = ComputeFootTarget(root, flRestOffsetLocal, groundY, gaitPhase, strideLen, liftHeight, smoothedWalkWeight, smoothedArmReach * 0.9f, isLunging ? 0.35f : 0f);
        Vector3 brTarget = ComputeFootTarget(root, brRestOffsetLocal, groundY, gaitPhase, strideLen, liftHeight, smoothedWalkWeight, -smoothedLegKick * 0.8f, isLunging ? 0.25f : 0f);
        Vector3 frTarget = ComputeFootTarget(root, frRestOffsetLocal, groundY, gaitPhase + Mathf.PI, strideLen, liftHeight, smoothedWalkWeight, smoothedArmReach * 0.9f, isLunging ? 0.35f : 0f);
        Vector3 blTarget = ComputeFootTarget(root, blRestOffsetLocal, groundY, gaitPhase + Mathf.PI, strideLen, liftHeight, smoothedWalkWeight, -smoothedLegKick * 0.8f, isLunging ? 0.25f : 0f);

        bool armOverride = titanAi.CurrentAttackType == TitanAI.TitanAttackType.ArmGrab
            || titanAi.CurrentAttackType == TitanAI.TitanAttackType.Punch;
        if ((!armOverride || titanAi.CurrentAttackSide != 1) && !titanHealth.IsArmDisabled(1))
        {
            Vector3 flHint = leftUpperArm != null
                ? leftUpperArm.position - forward * (frontLimbReach * 0.45f) + up * (frontLimbReach * 0.25f) - right * 0.35f
                : flTarget + up;
            ApplyTwoBoneIK(leftUpperArm, leftForeArm, leftHand, flTarget, flHint);
        }
        if ((!armOverride || titanAi.CurrentAttackSide != 2) && !titanHealth.IsArmDisabled(2))
        {
            Vector3 frHint = rightUpperArm != null
                ? rightUpperArm.position - forward * (frontLimbReach * 0.45f) + up * (frontLimbReach * 0.25f) + right * 0.35f
                : frTarget + up;
            ApplyTwoBoneIK(rightUpperArm, rightForeArm, rightHand, frTarget, frHint);
        }

        bool stompOverride = titanAi.CurrentAttackType == TitanAI.TitanAttackType.FootStomp;
        if (!stompOverride || titanAi.CurrentAttackSide != 1)
        {
            Vector3 blHint = leftUpperLeg != null
                ? leftUpperLeg.position + forward * (hindLimbReach * 0.45f) + up * (hindLimbReach * 0.30f) - right * 0.3f
                : blTarget + up;
            ApplyTwoBoneIK(leftUpperLeg, leftLowerLeg, leftFoot, blTarget, blHint);
        }
        if (!stompOverride || titanAi.CurrentAttackSide != 2)
        {
            Vector3 brHint = rightUpperLeg != null
                ? rightUpperLeg.position + forward * (hindLimbReach * 0.45f) + up * (hindLimbReach * 0.30f) + right * 0.3f
                : brTarget + up;
            ApplyTwoBoneIK(rightUpperLeg, rightLowerLeg, rightFoot, brTarget, brHint);
        }

        UpdateCartBodyCollider();
    }

    void EnsureCartBodyCollider()
    {
        if (titanHealth == null || titanAi == null || !titanAi.isCartTitan) return;
        Transform root = titanHealth.transform;

        if (cartBodyCollider == null)
        {
            Transform existing = root.Find("CartBodyCollider");
            if (existing != null)
            {
                cartBodyColliderTransform = existing;
                cartBodyCollider = existing.GetComponent<CapsuleCollider>();
            }
            if (cartBodyCollider == null)
            {
                GameObject go = new GameObject("CartBodyCollider");
                go.layer = root.gameObject.layer;
                go.transform.SetParent(root, false);
                cartBodyColliderTransform = go.transform;
                cartBodyCollider = go.AddComponent<CapsuleCollider>();
            }
        }

        if (cartHeadCollider == null)
        {
            Transform existingHead = root.Find("CartHeadCollider");
            if (existingHead != null)
            {
                cartHeadColliderTransform = existingHead;
                cartHeadCollider = existingHead.GetComponent<SphereCollider>();
            }
            if (cartHeadCollider == null)
            {
                GameObject go = new GameObject("CartHeadCollider");
                go.layer = root.gameObject.layer;
                go.transform.SetParent(root, false);
                cartHeadColliderTransform = go.transform;
                cartHeadCollider = go.AddComponent<SphereCollider>();
            }
        }

        cartBodyCollider.isTrigger = false;
        cartBodyCollider.direction = 2; // Z-axis horizontal capsule along Cart Titan's back/torso
        cartHeadCollider.isTrigger = false;

        // Prevent Cart Titan's own CharacterController and standing collider from pushing against itself.
        Collider[] rootCols = root.GetComponents<Collider>();
        for (int i = 0; i < rootCols.Length; i++)
        {
            Collider c = rootCols[i];
            if (c != null && c != cartBodyCollider)
                Physics.IgnoreCollision(c, cartBodyCollider, true);
            if (c != null && c != cartHeadCollider)
                Physics.IgnoreCollision(c, cartHeadCollider, true);
        }
        Physics.IgnoreCollision(cartBodyCollider, cartHeadCollider, true);

        UpdateCartBodyCollider();
    }

    void UpdateCartBodyCollider()
    {
        if (cartBodyCollider == null || cartHeadCollider == null)
        {
            if (titanHealth != null && titanAi != null && titanAi.isCartTitan)
                EnsureCartBodyCollider();
            if (cartBodyCollider == null) return;
        }

        if (titanHealth == null || titanHealth.IsDead)
        {
            cartBodyCollider.enabled = false;
            if (cartHeadCollider != null) cartHeadCollider.enabled = false;
            return;
        }
        cartBodyCollider.enabled = true;

        Transform root = titanHealth.transform;
        Vector3 backPos = hipsBone != null
            ? root.InverseTransformPoint(hipsBone.position)
            : new Vector3(0f, hipsHeightAboveGround, -1.0f);
        Vector3 frontRefWorld = neckBone != null
            ? neckBone.position
            : (chestBone != null ? chestBone.position : root.TransformPoint(new Vector3(0f, hipsHeightAboveGround, 1.5f)));
        Vector3 frontPos = root.InverseTransformPoint(frontRefWorld);

        float minZ = Mathf.Min(backPos.z, frontPos.z) - 0.45f;
        float maxZ = Mathf.Max(backPos.z, frontPos.z) + 0.35f;
        float midZ = (minZ + maxZ) * 0.5f;

        float shoulderWidth = (leftUpperArm != null && rightUpperArm != null)
            ? Vector3.Distance(leftUpperArm.position, rightUpperArm.position) * 0.44f
            : 0.80f;
        float radius = Mathf.Clamp(shoulderWidth, 0.65f, 0.95f);
        // Keep the top of the capsule just below the nape so players stand ON the Cart Titan's back
        // without sinking inside, while still leaving the nape fully hittable above the surface.
        float torsoCenterY = (backPos.y + frontPos.y) * 0.5f - radius * 0.15f;
        float maxAllowedCenterY = 2.2f;
        if (titanHealth.napePoint != null)
        {
            float napeLocalY = root.InverseTransformPoint(titanHealth.napePoint.position).y;
            maxAllowedCenterY = Mathf.Max(0.95f, napeLocalY - radius - 0.16f);
        }
        float midY = Mathf.Clamp(torsoCenterY, 0.85f, maxAllowedCenterY);
        float height = Mathf.Max(radius * 2.1f, maxZ - minZ);

        cartBodyColliderTransform.localPosition = Vector3.zero;
        cartBodyColliderTransform.localRotation = Quaternion.identity;
        cartBodyCollider.center = new Vector3(0f, midY, midZ);
        cartBodyCollider.radius = radius;
        cartBodyCollider.height = height;

        // Snug head sphere collider so players cannot walk or grapple inside Cart Titan's head/snout
        // while keeping the eyes and nape fully exposed for blade hits.
        if (cartHeadCollider != null)
        {
            cartHeadCollider.enabled = headBone != null;
            if (headBone != null)
            {
                Vector3 headLocal = root.InverseTransformPoint(headBone.position);
                float headRadius = Mathf.Clamp(titanHealth.HeadWorldScale * 0.52f, 0.42f, 0.68f);
                cartHeadColliderTransform.localPosition = Vector3.zero;
                cartHeadColliderTransform.localRotation = Quaternion.identity;
                cartHeadCollider.center = headLocal + new Vector3(0f, 0.08f, 0.18f);
                cartHeadCollider.radius = headRadius;
            }
        }
    }

    static Vector3 ComputeFootTarget(
        Transform root,
        Vector3 restLocal,
        float groundY,
        float phase,
        float strideLen,
        float liftHeight,
        float walkWeight,
        float lungeForwardOffset,
        float lungeLift)
    {
        float s = Mathf.Sin(phase);
        float c = Mathf.Cos(phase);
        float forwardStep = s * strideLen * walkWeight + lungeForwardOffset;
        float lift = Mathf.Max(0f, c) * liftHeight * walkWeight + lungeLift;

        Vector3 world = root.TransformPoint(new Vector3(restLocal.x, 0f, restLocal.z + forwardStep));
        world.y = groundY + restLocal.y + lift;
        return world;
    }

    static void ApplyTwoBoneIK(Transform upper, Transform mid, Transform tip, Vector3 targetPos, Vector3 hintPos)
    {
        if (upper == null || mid == null || tip == null) return;

        Vector3 rootPos = upper.position;
        Vector3 midPos = mid.position;
        Vector3 tipPos = tip.position;

        float upperLen = Vector3.Distance(rootPos, midPos);
        float lowerLen = Vector3.Distance(midPos, tipPos);
        if (upperLen < 0.01f || lowerLen < 0.01f) return;

        Vector3 toTarget = targetPos - rootPos;
        float dist = toTarget.magnitude;
        if (dist < 0.001f) return;

        Vector3 targetDir = toTarget / dist;
        float maxReach = Mathf.Max(0.01f, (upperLen + lowerLen) * 0.992f);
        float minReach = Mathf.Abs(upperLen - lowerLen) + 0.01f;
        float clampedDist = Mathf.Clamp(dist, minReach, maxReach);

        float cosAngle = Mathf.Clamp(
            (upperLen * upperLen + clampedDist * clampedDist - lowerLen * lowerLen) / (2f * upperLen * clampedDist),
            -1f, 1f);
        float sinAngle = Mathf.Sqrt(Mathf.Max(0f, 1f - cosAngle * cosAngle));

        Vector3 hintDir = hintPos - rootPos;
        Vector3 bendOrtho = hintDir - targetDir * Vector3.Dot(hintDir, targetDir);
        if (bendOrtho.sqrMagnitude < 0.0001f)
        {
            bendOrtho = Vector3.Cross(targetDir, Vector3.right);
            if (bendOrtho.sqrMagnitude < 0.0001f)
                bendOrtho = Vector3.up;
        }
        bendOrtho.Normalize();

        Vector3 desiredUpperDir = (targetDir * cosAngle + bendOrtho * sinAngle).normalized;
        Vector3 currentUpperDir = (midPos - rootPos).normalized;
        upper.rotation = Quaternion.FromToRotation(currentUpperDir, desiredUpperDir) * upper.rotation;

        Vector3 newMidPos = mid.position;
        Vector3 newTipPos = tip.position;
        Vector3 curLower = newTipPos - newMidPos;
        Vector3 desLower = targetPos - newMidPos;
        if (curLower.sqrMagnitude > 0.0001f && desLower.sqrMagnitude > 0.0001f)
            mid.rotation = Quaternion.FromToRotation(curLower.normalized, desLower.normalized) * mid.rotation;
    }

    static float Smooth01(float x)
    {
        x = Mathf.Clamp01(x);
        return x * x * (3f - 2f * x);
    }
}
