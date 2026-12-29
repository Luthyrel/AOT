using UnityEngine;

/// <summary>
/// Procedural LateUpdate IK for the Titan's non-punch attacks:
/// 1) Mouth Grab (windup -> lunge head forward -> hold raised -> throw)
/// 2) Arm Grab (windup -> reach arm out -> lift grabbed player to chest -> throw/release)
/// 3) Foot Stomp (windup lift leg high -> slam foot down)
/// Works on both Humanoid and Generic/Mixamo Titan rigs without requiring extra FBX clips.
/// </summary>
[DefaultExecutionOrder(22)]
[DisallowMultipleComponent]
public sealed class TitanAttackIK : MonoBehaviour
{
    private Animator animator;
    private TitanHealth titanHealth;
    private TitanAI titanAi;

    private Transform hipsBone;
    private Transform spineBone;
    private Transform chestBone;
    private Transform neckBone;
    private Transform headBone;
    private Transform leftUpperArm;
    private Transform leftForeArm;
    private Transform leftHand;
    private Transform rightUpperArm;
    private Transform rightForeArm;
    private Transform rightHand;
    private Transform leftUpperLeg;
    private Transform leftLowerLeg;
    private Transform leftFoot;
    private Transform rightUpperLeg;
    private Transform rightLowerLeg;
    private Transform rightFoot;
    private sealed class HandFingerRig
    {
        public Transform indexBase;
        public Transform middleBase;
        public Transform ringBase;
        public Transform pinkyBase;
        public Transform thumbBase;
        public readonly Transform[] index = new Transform[3];
        public readonly Transform[] middle = new Transform[3];
        public readonly Transform[] ring = new Transform[3];
        public readonly Transform[] pinky = new Transform[3];
        public readonly Transform[] thumb = new Transform[3];
        public bool resolved;
        public bool hasFingerBones;
    }

    private readonly HandFingerRig leftFingerRig = new HandFingerRig();
    private readonly HandFingerRig rightFingerRig = new HandFingerRig();
    private bool bonesResolved;

    private float poseWeight;
    private TitanAI.TitanAttackType lastAttackType;
    private byte lastAttackSide;
    private TitanAI.TitanAttackPhase lastAttackPhase;
    private float lastPhaseNormalized;

    public void Initialize(TitanHealth owner)
    {
        titanHealth = owner;
        if (animator == null) animator = GetComponent<Animator>();
        if (titanAi == null && titanHealth != null) titanAi = titanHealth.GetComponent<TitanAI>();
        bonesResolved = false;
        leftFingerRig.resolved = false;
        rightFingerRig.resolved = false;
        ResolveBones();
    }

    public Transform GetGrabHandTransform(bool isLeft)
    {
        if (!bonesResolved) ResolveBones();
        return isLeft ? leftHand : rightHand;
    }

    public bool TryGetGrabGripBasis(bool isLeft, out Vector3 gripWorldPos, out Vector3 palmNormalWorld, out Vector3 fingerDirWorld)
    {
        if (!bonesResolved) ResolveBones();
        Transform foreArm = isLeft ? leftForeArm : rightForeArm;
        Transform hand = isLeft ? leftHand : rightHand;
        HandFingerRig rig = isLeft ? leftFingerRig : rightFingerRig;
        if (hand != null && !rig.resolved)
            ResolveHandFingers(hand, rig);

        if (hand != null && TryComputeHandBasis(hand, isLeft, rig, out Vector3 fingerDir, out Vector3 palmNormal))
        {
            Transform refBase = rig.middleBase != null ? rig.middleBase : (rig.indexBase != null ? rig.indexBase : rig.pinkyBase);
            float palmLen = refBase != null ? Vector3.Distance(hand.position, refBase.position) : 0.45f;
            Vector3 palmCenter = hand.position + fingerDir * (palmLen * 0.50f);
            // Keep the player's torso inside the hollow cupped space without sinking into the palm mesh.
            gripWorldPos = palmCenter + palmNormal * (palmLen * 0.34f);
            palmNormalWorld = palmNormal;
            fingerDirWorld = fingerDir;
            return true;
        }

        if (hand != null)
        {
            Vector3 dir = foreArm != null ? (hand.position - foreArm.position) : Vector3.down;
            float len = dir.magnitude;
            gripWorldPos = len > 0.001f ? hand.position + (dir / len) * (len * 0.16f) : hand.position;
            palmNormalWorld = isLeft ? titanHealth.transform.right : -titanHealth.transform.right;
            fingerDirWorld = len > 0.001f ? (dir / len) : titanHealth.transform.forward;
            return true;
        }

        gripWorldPos = GetGrabHandWorldPosition(isLeft);
        palmNormalWorld = isLeft ? transform.right : -transform.right;
        fingerDirWorld = transform.forward;
        return false;
    }

    public Vector3 GetGrabHandWorldPosition(bool isLeft)
    {
        if (!bonesResolved) ResolveBones();
        Transform foreArm = isLeft ? leftForeArm : rightForeArm;
        Transform hand = isLeft ? leftHand : rightHand;
        HandFingerRig rig = isLeft ? leftFingerRig : rightFingerRig;
        if (hand != null && !rig.resolved)
            ResolveHandFingers(hand, rig);

        if (hand != null && TryComputeHandBasis(hand, isLeft, rig, out Vector3 fingerDir, out Vector3 palmNormal))
        {
            Transform refBase = rig.middleBase != null ? rig.middleBase : (rig.indexBase != null ? rig.indexBase : rig.pinkyBase);
            float palmLen = refBase != null ? Vector3.Distance(hand.position, refBase.position) : 0.45f;
            Vector3 palmCenter = hand.position + fingerDir * (palmLen * 0.50f);
            return palmCenter + palmNormal * (palmLen * 0.34f);
        }

        if (hand != null)
        {
            if (foreArm != null)
            {
                Vector3 dir = hand.position - foreArm.position;
                float len = dir.magnitude;
                if (len > 0.001f)
                    return hand.position + (dir / len) * (len * 0.16f);
            }
            return hand.position;
        }

        if (titanHealth != null && titanHealth.TryGetArmSegment(isLeft, out _, out Vector3 elbow, out Vector3 segHand))
        {
            Vector3 dir = segHand - elbow;
            float len = dir.magnitude;
            return len > 0.001f ? segHand + (dir / len) * (len * 0.16f) : segHand;
        }

        return transform.position + transform.forward * 1.8f + Vector3.up * 4.5f;
    }

    public Transform GetHeadBone()
    {
        if (!bonesResolved) ResolveBones();
        return headBone;
    }

    public Vector3 GetMouthAnchorWorldPosition()
    {
        if (!bonesResolved) ResolveBones();
        if (titanHealth != null && titanHealth.HasHeadBone && headBone != null)
        {
            Vector3 up = titanHealth.HeadAxisDirection;
            Vector3 headFwd = headBone.forward.sqrMagnitude > 0.0001f ? headBone.forward.normalized : titanHealth.transform.forward;
            float scale = Mathf.Max(0.4f, titanHealth.HeadWorldScale);
            return headBone.position
                + headFwd * (0.48f * scale)
                + up * (0.16f * scale);
        }
        return transform.position + transform.forward * 1.4f + Vector3.up * 6.5f;
    }

    void Awake()
    {
        animator = GetComponent<Animator>();
        if (titanHealth == null) titanHealth = GetComponentInParent<TitanHealth>();
        if (titanAi == null) titanAi = GetComponentInParent<TitanAI>();
        ResolveBones();
    }

    void ResolveBones()
    {
        if (bonesResolved) return;
        Transform searchRoot = titanHealth != null ? titanHealth.transform : transform;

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

        if (headBone == null || leftHand == null || rightHand == null || leftFoot == null || rightFoot == null)
        {
            Transform[] all = searchRoot.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                Transform t = all[i];
                if (t == null) continue;
                string n = t.name;
                if (hipsBone == null && MatchesBone(n, "mixamorig:Hips", "Hips")) hipsBone = t;
                else if (spineBone == null && MatchesBone(n, "mixamorig:Spine", "Spine")) spineBone = t;
                else if (chestBone == null && (MatchesBone(n, "mixamorig:Spine2", "Spine2") || MatchesBone(n, "mixamorig:Spine1", "Spine1") || MatchesBone(n, "mixamorig:Chest", "Chest"))) chestBone = t;
                else if (neckBone == null && MatchesBone(n, "mixamorig:Neck", "Neck")) neckBone = t;
                else if (headBone == null && MatchesBone(n, "mixamorig:Head", "Head")) headBone = t;
                else if (leftUpperArm == null && MatchesBone(n, "mixamorig:LeftArm", "LeftArm")) leftUpperArm = t;
                else if (leftForeArm == null && MatchesBone(n, "mixamorig:LeftForeArm", "LeftForeArm")) leftForeArm = t;
                else if (leftHand == null && MatchesBone(n, "mixamorig:LeftHand", "LeftHand")) leftHand = t;
                else if (rightUpperArm == null && MatchesBone(n, "mixamorig:RightArm", "RightArm")) rightUpperArm = t;
                else if (rightForeArm == null && MatchesBone(n, "mixamorig:RightForeArm", "RightForeArm")) rightForeArm = t;
                else if (rightHand == null && MatchesBone(n, "mixamorig:RightHand", "RightHand")) rightHand = t;
                else if (leftUpperLeg == null && MatchesBone(n, "mixamorig:LeftUpLeg", "LeftUpLeg")) leftUpperLeg = t;
                else if (leftLowerLeg == null && MatchesBone(n, "mixamorig:LeftLeg", "LeftLeg")) leftLowerLeg = t;
                else if (leftFoot == null && MatchesBone(n, "mixamorig:LeftFoot", "LeftFoot")) leftFoot = t;
                else if (rightUpperLeg == null && MatchesBone(n, "mixamorig:RightUpLeg", "RightUpLeg")) rightUpperLeg = t;
                else if (rightLowerLeg == null && MatchesBone(n, "mixamorig:RightLeg", "RightLeg")) rightLowerLeg = t;
                else if (rightFoot == null && MatchesBone(n, "mixamorig:RightFoot", "RightFoot")) rightFoot = t;
            }
        }

        bonesResolved = true;
    }

    static bool MatchesBone(string boneName, string exactPrimary, string exactFallback)
    {
        return boneName == exactPrimary || boneName == exactFallback || boneName.EndsWith(":" + exactFallback, System.StringComparison.Ordinal);
    }

    void Update()
    {
        if (titanAi == null && titanHealth != null)
            titanAi = titanHealth.GetComponent<TitanAI>();
        if (titanHealth == null || titanAi == null)
            return;

        bool active = !titanHealth.IsDead && !titanHealth.IsBlinded && titanAi.CurrentAttackType != TitanAI.TitanAttackType.None;
        if (active)
        {
            lastAttackType = titanAi.CurrentAttackType;
            lastAttackSide = titanAi.CurrentAttackSide;
            lastAttackPhase = titanAi.CurrentAttackPhase;
            lastPhaseNormalized = titanAi.CurrentAttackPhaseNormalized;
        }

        float speed = active ? 8f : 4.5f;
        poseWeight = Mathf.MoveTowards(poseWeight, active ? 1f : 0f, Time.deltaTime * speed);
        if (poseWeight <= 0.001f && !active)
            lastAttackType = TitanAI.TitanAttackType.None;
    }

    void LateUpdate()
    {
        if (titanHealth == null || poseWeight <= 0.001f || lastAttackType == TitanAI.TitanAttackType.None)
            return;

        if (!bonesResolved) ResolveBones();

        Vector3 forward = titanHealth.transform.forward;
        Vector3 right = titanHealth.transform.right;
        Vector3 up = titanHealth.transform.up;
        float scale = Mathf.Max(0.4f, titanHealth.HeadWorldScale);

        switch (lastAttackType)
        {
            case TitanAI.TitanAttackType.MouthGrab:
                ApplyMouthGrabPose(forward, right, up, scale);
                break;
            case TitanAI.TitanAttackType.ArmGrab:
                ApplyArmGrabPose(lastAttackSide == 1, forward, right, up, scale);
                break;
            case TitanAI.TitanAttackType.FootStomp:
                ApplyFootStompPose(lastAttackSide == 1, forward, right, up, scale);
                break;
            case TitanAI.TitanAttackType.Punch:
                ApplyPunchPose(lastAttackSide == 1, forward, right, up, scale);
                break;
        }
    }

    void ApplyMouthGrabPose(Vector3 forward, Vector3 right, Vector3 up, float scale)
    {
        float t = Mathf.Clamp01(lastPhaseNormalized);
        float torsoPitch = 0f;
        float headPitch = 0f;
        float headYaw = 0f;
        float headRoll = 0f;

        if (lastAttackPhase == TitanAI.TitanAttackPhase.Telegraph)
        {
            // Quick snap-back windup cue before lunging in to bite (model has no Jaw bone).
            float e = Smooth01(t);
            torsoPitch = -22f * e;
            headPitch = -24f * e;
        }
        else if (lastAttackPhase == TitanAI.TitanAttackPhase.Active)
        {
            // Fast bite lunge straight forward toward the player.
            float e = Smooth01(t);
            torsoPitch = Mathf.Lerp(-22f, 28f, e);
            headPitch = Mathf.Lerp(-24f, 16f, e);
        }
        else if (lastAttackPhase == TitanAI.TitanAttackPhase.Holding)
        {
            // Hold player level in front while whipping the head rapidly left and right 3 times.
            float envelope = Mathf.Sin(t * Mathf.PI); // ramps cleanly into shake and centers for forward throw
            float shakePhase = Mathf.Sin(t * Mathf.PI * 6f);
            torsoPitch = Mathf.Lerp(28f, 16f, Smooth01(t));
            headPitch = Mathf.Lerp(16f, 6f, Smooth01(t));
            headYaw = shakePhase * 36f * Mathf.Clamp01(envelope * 2.2f);
            headRoll = shakePhase * 10f * Mathf.Clamp01(envelope * 2.2f);
        }
        else if (lastAttackPhase == TitanAI.TitanAttackPhase.Recovery)
        {
            // Forward whip release, then ease back to neutral.
            float e = Smooth01(t);
            torsoPitch = Mathf.Lerp(16f, 0f, e);
            headPitch = Mathf.Lerp(6f, 0f, e);
        }

        ApplyPitch(spineBone, right, torsoPitch * 0.45f * poseWeight);
        ApplyPitch(chestBone, right, torsoPitch * 0.55f * poseWeight);
        ApplyPitch(neckBone, right, headPitch * 0.45f * poseWeight);
        ApplyPitch(headBone, right, headPitch * 0.55f * poseWeight);

        if (Mathf.Abs(headYaw) > 0.01f)
        {
            if (neckBone != null)
                neckBone.rotation = Quaternion.AngleAxis(headYaw * 0.35f * poseWeight, up) * neckBone.rotation;
            if (headBone != null)
                headBone.rotation = Quaternion.AngleAxis(headYaw * 0.65f * poseWeight, up) * headBone.rotation;
        }
        if (Mathf.Abs(headRoll) > 0.01f && headBone != null)
        {
            headBone.rotation = Quaternion.AngleAxis(headRoll * poseWeight, forward) * headBone.rotation;
        }
    }

    void ApplyArmGrabPose(bool isLeft, Vector3 forward, Vector3 right, Vector3 up, float scale)
    {
        Transform upperArm = isLeft ? leftUpperArm : rightUpperArm;
        Transform foreArm = isLeft ? leftForeArm : rightForeArm;
        Transform hand = isLeft ? leftHand : rightHand;
        if (upperArm == null || foreArm == null || hand == null)
            return;

        float sideSign = isLeft ? -1f : 1f;
        float upperLen = Vector3.Distance(upperArm.position, foreArm.position);
        float lowerLen = Vector3.Distance(foreArm.position, hand.position);
        float armLen = Mathf.Max(0.4f, upperLen + lowerLen);
        Vector3 shoulder = upperArm.position;

        Vector3 telegraphTarget = shoulder
            + right * (sideSign * armLen * 0.65f)
            + up * (armLen * 0.35f)
            - forward * (armLen * 0.35f);

        Vector3 lungeTarget = titanAi != null && titanAi.HasActiveAttackWorldTarget
            ? titanAi.ActiveAttackWorldTarget
            : shoulder + forward * (armLen * 0.92f) - up * (armLen * 0.15f);

        Vector3 holdTarget = shoulder
            + forward * (armLen * 0.65f)
            - up * (armLen * 0.06f)
            + right * (sideSign * armLen * 0.08f);

        Vector3 currentTarget = telegraphTarget;
        float t = Mathf.Clamp01(lastPhaseNormalized);
        float torsoYaw = 0f;

        if (lastAttackPhase == TitanAI.TitanAttackPhase.Telegraph)
        {
            currentTarget = telegraphTarget;
            torsoYaw = sideSign * 18f * Smooth01(t);
        }
        else if (lastAttackPhase == TitanAI.TitanAttackPhase.Active)
        {
            float e = Smooth01(t);
            currentTarget = Vector3.Lerp(telegraphTarget, lungeTarget, e);
            torsoYaw = Mathf.Lerp(sideSign * 18f, -sideSign * 16f, e);
        }
        else if (lastAttackPhase == TitanAI.TitanAttackPhase.Holding)
        {
            float e = Smooth01(t);
            currentTarget = Vector3.Lerp(lungeTarget, holdTarget, Mathf.Min(1f, e * 2.2f));
            torsoYaw = Mathf.Lerp(-sideSign * 16f, 0f, Mathf.Min(1f, e * 2f));
        }
        else if (lastAttackPhase == TitanAI.TitanAttackPhase.Recovery)
        {
            float e = Smooth01(t);
            currentTarget = Vector3.Lerp(holdTarget, shoulder - up * (armLen * 0.72f) + right * (sideSign * armLen * 0.25f), e);
        }

        if (chestBone != null && Mathf.Abs(torsoYaw) > 0.01f)
            chestBone.rotation = Quaternion.Slerp(chestBone.rotation, Quaternion.AngleAxis(torsoYaw, up) * chestBone.rotation, poseWeight * 0.65f);

        Vector3 elbowHint = shoulder + right * (sideSign * armLen * 0.55f) - up * (armLen * 0.32f) - forward * (armLen * 0.15f);
        ApplyTwoBoneIK(upperArm, foreArm, hand, currentTarget, elbowHint, poseWeight);

        // Compute palm orientation & finger grip closure weights based on attack phase.
        float palmOrientWeight = 0f;
        float gripWeight = 0f;
        if (lastAttackPhase == TitanAI.TitanAttackPhase.Telegraph)
        {
            palmOrientWeight = 0.25f * Smooth01(t);
            gripWeight = 0f;
        }
        else if (lastAttackPhase == TitanAI.TitanAttackPhase.Active)
        {
            palmOrientWeight = Mathf.Lerp(0.25f, 1f, Smooth01(t));
            gripWeight = Smooth01(Mathf.InverseLerp(0.45f, 1f, t));
        }
        else if (lastAttackPhase == TitanAI.TitanAttackPhase.Holding)
        {
            palmOrientWeight = 1f;
            gripWeight = 1f;
        }
        else if (lastAttackPhase == TitanAI.TitanAttackPhase.Recovery)
        {
            float release = Smooth01(Mathf.Min(1f, t * 2.5f));
            palmOrientWeight = 1f - release;
            gripWeight = 1f - release;
        }

        HandFingerRig rig = isLeft ? leftFingerRig : rightFingerRig;
        if (!rig.resolved)
            ResolveHandFingers(hand, rig);

        if (palmOrientWeight > 0.001f)
        {
            // Orient palm inward toward the chest/opposite side and slightly up so the cupped hand holds the player naturally.
            Vector3 desiredPalmNormal = (isLeft
                ? (right * 0.82f + up * 0.36f + forward * 0.28f)
                : (-right * 0.82f + up * 0.36f + forward * 0.28f)).normalized;
            OrientHandPalmForGrab(hand, foreArm, isLeft, rig, desiredPalmNormal, forward, up, palmOrientWeight * poseWeight);
        }

        if (gripWeight > 0.001f && rig.hasFingerBones)
            ApplyFingerGripPose(hand, isLeft, rig, gripWeight * poseWeight);
    }

    static void ResolveHandFingers(Transform hand, HandFingerRig rig)
    {
        rig.resolved = true;
        rig.hasFingerBones = false;
        if (hand == null) return;

        for (int i = 0; i < hand.childCount; i++)
        {
            Transform c = hand.GetChild(i);
            if (c == null) continue;
            string n = c.name;
            if (rig.indexBase == null && n.Contains("Index"))
            {
                rig.indexBase = c;
                FillFingerChain(c, rig.index);
            }
            else if (rig.middleBase == null && n.Contains("Middle"))
            {
                rig.middleBase = c;
                FillFingerChain(c, rig.middle);
            }
            else if (rig.ringBase == null && n.Contains("Ring"))
            {
                rig.ringBase = c;
                FillFingerChain(c, rig.ring);
            }
            else if (rig.pinkyBase == null && n.Contains("Pinky"))
            {
                rig.pinkyBase = c;
                FillFingerChain(c, rig.pinky);
            }
            else if (rig.thumbBase == null && n.Contains("Thumb"))
            {
                rig.thumbBase = c;
                FillFingerChain(c, rig.thumb);
            }
        }

        rig.hasFingerBones =
            rig.indexBase != null ||
            rig.middleBase != null ||
            rig.ringBase != null ||
            rig.pinkyBase != null ||
            rig.thumbBase != null;
    }

    static void FillFingerChain(Transform proximal, Transform[] chain)
    {
        chain[0] = proximal;
        chain[1] = proximal != null && proximal.childCount > 0 ? proximal.GetChild(0) : null;
        chain[2] = chain[1] != null && chain[1].childCount > 0 ? chain[1].GetChild(0) : null;
    }

    static bool TryComputeHandBasis(
        Transform hand,
        bool isLeft,
        HandFingerRig rig,
        out Vector3 currentFingerDir,
        out Vector3 currentPalmNormal)
    {
        currentFingerDir = Vector3.zero;
        currentPalmNormal = Vector3.zero;
        if (hand == null || rig == null) return false;

        if (rig.indexBase != null && rig.thumbBase != null)
        {
            currentFingerDir = rig.indexBase.position - hand.position;
            Vector3 indexToThumb = rig.thumbBase.position - rig.indexBase.position;
            if (currentFingerDir.sqrMagnitude < 0.0001f || indexToThumb.sqrMagnitude < 0.0001f)
                return false;
            currentFingerDir.Normalize();
            // Matches verified TitanFaceBlindIK Mixamo basis convention:
            // Left hand:  Cross(index->thumb, fingers) = palm normal
            // Right hand: Cross(fingers, index->thumb) = palm normal
            currentPalmNormal = isLeft
                ? Vector3.Cross(indexToThumb, currentFingerDir).normalized
                : Vector3.Cross(currentFingerDir, indexToThumb).normalized;
            return true;
        }

        if (rig.indexBase != null && rig.pinkyBase != null)
        {
            Vector3 fingerRef = rig.middleBase != null ? rig.middleBase.position : (rig.indexBase.position + rig.pinkyBase.position) * 0.5f;
            currentFingerDir = fingerRef - hand.position;
            Vector3 indexToPinky = rig.pinkyBase.position - rig.indexBase.position;
            if (currentFingerDir.sqrMagnitude < 0.0001f || indexToPinky.sqrMagnitude < 0.0001f)
                return false;
            currentFingerDir.Normalize();
            currentPalmNormal = isLeft
                ? Vector3.Cross(indexToPinky, currentFingerDir).normalized
                : Vector3.Cross(currentFingerDir, indexToPinky).normalized;
            return true;
        }

        return false;
    }

    static void OrientHandPalmForGrab(
        Transform hand,
        Transform foreArm,
        bool isLeft,
        HandFingerRig rig,
        Vector3 desiredPalmNormal,
        Vector3 forward,
        Vector3 up,
        float weight)
    {
        if (hand == null || weight <= 0.001f) return;
        if (!TryComputeHandBasis(hand, isLeft, rig, out Vector3 currentFingerDir, out Vector3 currentPalmNormal))
            return;

        Vector3 forearmDir = foreArm != null ? (hand.position - foreArm.position) : forward;
        if (forearmDir.sqrMagnitude > 0.0001f) forearmDir.Normalize();
        else forearmDir = forward;

        Vector3 desiredFingerDir = (forward * 0.85f + up * 0.35f) - desiredPalmNormal * Vector3.Dot(forward * 0.85f + up * 0.35f, desiredPalmNormal);
        if (desiredFingerDir.sqrMagnitude < 0.001f)
            desiredFingerDir = Vector3.Cross(desiredPalmNormal, up).normalized;
        else
            desiredFingerDir.Normalize();

        Quaternion currentBasis = Quaternion.LookRotation(currentPalmNormal, currentFingerDir);
        Quaternion desiredBasis = Quaternion.LookRotation(desiredPalmNormal, desiredFingerDir);
        Quaternion deltaRot = desiredBasis * Quaternion.Inverse(currentBasis);
        if (deltaRot.w < 0f)
            deltaRot = new Quaternion(-deltaRot.x, -deltaRot.y, -deltaRot.z, -deltaRot.w);

        // Share 65% of forearm longitudinal twist to avoid pinching the wrist joint.
        if (foreArm != null)
        {
            Vector3 proj = Vector3.Project(new Vector3(deltaRot.x, deltaRot.y, deltaRot.z), forearmDir);
            Quaternion twist = new Quaternion(proj.x, proj.y, proj.z, deltaRot.w);
            float mag = Mathf.Sqrt(twist.x * twist.x + twist.y * twist.y + twist.z * twist.z + twist.w * twist.w);
            if (mag > 0.0001f)
            {
                twist.x /= mag;
                twist.y /= mag;
                twist.z /= mag;
                twist.w /= mag;
                Quaternion sharedTwist = Quaternion.Slerp(Quaternion.identity, twist, weight * 0.65f);
                foreArm.rotation = sharedTwist * foreArm.rotation;

                if (!TryComputeHandBasis(hand, isLeft, rig, out currentFingerDir, out currentPalmNormal))
                    return;
                currentBasis = Quaternion.LookRotation(currentPalmNormal, currentFingerDir);
            }
        }

        Quaternion origHandRot = hand.rotation;
        Quaternion targetHandRot = desiredBasis * Quaternion.Inverse(currentBasis) * origHandRot;
        hand.rotation = Quaternion.Slerp(origHandRot, targetHandRot, weight);
    }

    static void ApplyFingerGripPose(Transform hand, bool isLeft, HandFingerRig rig, float weight)
    {
        if (hand == null || rig == null || weight <= 0.001f) return;
        if (!TryComputeHandBasis(hand, isLeft, rig, out Vector3 fingerDir, out Vector3 palmNormal))
            return;

        // Curl the four fingers gently around the player's torso so they wrap cleanly without clipping inside.
        CurlFingerChain(rig.index, palmNormal, 42f, 50f, 34f, weight);
        CurlFingerChain(rig.middle, palmNormal, 44f, 52f, 36f, weight);
        CurlFingerChain(rig.ring, palmNormal, 46f, 54f, 38f, weight);
        CurlFingerChain(rig.pinky, palmNormal, 48f, 56f, 38f, weight);

        // Oppose the thumb across the palm toward the opposite fingers so the grip encloses the player.
        Transform oppositeRef = rig.pinkyBase != null ? rig.pinkyBase : (rig.ringBase != null ? rig.ringBase : rig.middleBase);
        Vector3 acrossPalmDir = oppositeRef != null && rig.thumbBase != null
            ? (oppositeRef.position - rig.thumbBase.position).normalized
            : fingerDir;
        Vector3 thumbOpposeDir = (palmNormal * 0.72f + acrossPalmDir * 0.68f).normalized;
        CurlFingerChain(rig.thumb, thumbOpposeDir, 34f, 38f, 26f, weight);
    }

    static void CurlFingerChain(Transform[] chain, Vector3 targetCurlDir, float proximalDeg, float intermediateDeg, float distalDeg, float weight)
    {
        float[] angles = { proximalDeg, intermediateDeg, distalDeg };
        for (int i = 0; i < 3; i++)
        {
            Transform joint = chain[i];
            if (joint == null) break;
            Transform next = i < 2 ? chain[i + 1] : (joint.childCount > 0 ? joint.GetChild(0) : null);
            if (next == null) break;

            Vector3 boneDir = next.position - joint.position;
            if (boneDir.sqrMagnitude < 0.00001f) continue;
            boneDir.Normalize();

            Vector3 curlAxis = Vector3.Cross(boneDir, targetCurlDir);
            if (curlAxis.sqrMagnitude < 0.00001f) continue;
            curlAxis.Normalize();

            float deg = angles[i] * weight;
            joint.rotation = Quaternion.AngleAxis(deg, curlAxis) * joint.rotation;
        }
    }

    void ApplyFootStompPose(bool isLeft, Vector3 forward, Vector3 right, Vector3 up, float scale)
    {
        Transform upperLeg = isLeft ? leftUpperLeg : rightUpperLeg;
        Transform lowerLeg = isLeft ? leftLowerLeg : rightLowerLeg;
        Transform foot = isLeft ? leftFoot : rightFoot;
        if (upperLeg == null || lowerLeg == null || foot == null)
            return;

        float sideSign = isLeft ? -1f : 1f;
        float upperLen = Vector3.Distance(upperLeg.position, lowerLeg.position);
        float lowerLen = Vector3.Distance(lowerLeg.position, foot.position);
        float legLen = Mathf.Max(0.4f, upperLen + lowerLen);

        Vector3 hip = upperLeg.position;
        Vector3 groundPos = new Vector3(hip.x + right.x * sideSign * 0.22f * legLen, titanHealth.transform.position.y + 0.06f, hip.z + right.z * sideSign * 0.22f * legLen)
            + forward * (legLen * 0.18f);
        Vector3 raisedPos = groundPos + up * (legLen * 0.62f) + forward * (legLen * 0.20f);

        Vector3 footTarget = groundPos;
        float t = Mathf.Clamp01(lastPhaseNormalized);

        if (lastAttackPhase == TitanAI.TitanAttackPhase.Telegraph)
            footTarget = Vector3.Lerp(groundPos, raisedPos, Smooth01(t));
        else if (lastAttackPhase == TitanAI.TitanAttackPhase.Active)
            footTarget = Vector3.Lerp(raisedPos, groundPos, t * t); // fast heavy slam
        else
            footTarget = groundPos;

        Vector3 kneeHint = hip + forward * (legLen * 0.85f) + up * (legLen * 0.25f) + right * (sideSign * legLen * 0.18f);
        ApplyTwoBoneIK(upperLeg, lowerLeg, foot, footTarget, kneeHint, poseWeight);
    }

    void ApplyPunchPose(bool isLeft, Vector3 forward, Vector3 right, Vector3 up, float scale)
    {
        Transform upperArm = isLeft ? leftUpperArm : rightUpperArm;
        Transform lowerArm = isLeft ? leftForeArm : rightForeArm;
        Transform hand = isLeft ? leftHand : rightHand;
        if (upperArm == null || lowerArm == null || hand == null)
            return;

        float sideSign = isLeft ? -1f : 1f;
        float upperLen = Vector3.Distance(upperArm.position, lowerArm.position);
        float lowerLen = Vector3.Distance(lowerArm.position, hand.position);
        float armLen = Mathf.Max(0.4f, upperLen + lowerLen);

        Vector3 shoulder = upperArm.position;
        Vector3 windupPos = shoulder - forward * (armLen * 0.36f) + right * (sideSign * armLen * 0.42f) - up * (armLen * 0.08f);
        Vector3 strikePos = shoulder + forward * (armLen * 0.96f) + up * (armLen * 0.08f) + right * (sideSign * armLen * 0.08f);
        Vector3 restPos = shoulder + forward * (armLen * 0.18f) + right * (sideSign * armLen * 0.25f) - up * (armLen * 0.55f);

        float t = Mathf.Clamp01(lastPhaseNormalized);
        Vector3 handTarget = restPos;
        if (lastAttackPhase == TitanAI.TitanAttackPhase.Telegraph)
            handTarget = Vector3.Lerp(restPos, windupPos, Smooth01(t));
        else if (lastAttackPhase == TitanAI.TitanAttackPhase.Active)
            handTarget = Vector3.Lerp(windupPos, strikePos, Mathf.Clamp01(t * 1.4f));
        else
            handTarget = Vector3.Lerp(strikePos, restPos, Smooth01(t));

        Vector3 elbowHint = shoulder - forward * (armLen * 0.3f) + right * (sideSign * armLen * 0.7f) - up * (armLen * 0.15f);
        ApplyTwoBoneIK(upperArm, lowerArm, hand, handTarget, elbowHint, poseWeight);
    }

    static void ApplyPitch(Transform bone, Vector3 rightAxis, float degrees)
    {
        if (bone == null || Mathf.Abs(degrees) < 0.01f) return;
        bone.rotation = Quaternion.AngleAxis(degrees, rightAxis) * bone.rotation;
    }

    static float Smooth01(float x)
    {
        x = Mathf.Clamp01(x);
        return x * x * (3f - 2f * x);
    }

    static void ApplyTwoBoneIK(Transform upper, Transform mid, Transform tip, Vector3 targetPos, Vector3 hintPos, float weight)
    {
        if (weight <= 0.001f) return;

        Vector3 rootPos = upper.position;
        Vector3 midPos = mid.position;
        Vector3 tipPos = tip.position;
        float upperLen = Vector3.Distance(rootPos, midPos);
        float lowerLen = Vector3.Distance(midPos, tipPos);
        if (upperLen < 0.001f || lowerLen < 0.001f) return;

        Quaternion origUpperRot = upper.rotation;
        Quaternion origMidRot = mid.rotation;

        Vector3 toTarget = targetPos - rootPos;
        float targetDist = toTarget.magnitude;
        if (targetDist < 0.0001f) return;

        Vector3 targetDir = toTarget / targetDist;
        float maxReach = Mathf.Max(0.001f, (upperLen + lowerLen) * 0.995f);
        float minReach = Mathf.Abs(upperLen - lowerLen) + 0.001f;
        float clampedDist = Mathf.Clamp(targetDist, minReach, maxReach);

        float cosAngle = Mathf.Clamp(
            (upperLen * upperLen + clampedDist * clampedDist - lowerLen * lowerLen) / (2f * upperLen * clampedDist),
            -1f, 1f);
        float sinAngle = Mathf.Sqrt(Mathf.Max(0f, 1f - cosAngle * cosAngle));

        Vector3 hintDir = hintPos - rootPos;
        Vector3 bendOrtho = hintDir - targetDir * Vector3.Dot(hintDir, targetDir);
        if (bendOrtho.sqrMagnitude < 0.0001f)
        {
            Vector3 currentMidDir = midPos - rootPos;
            bendOrtho = currentMidDir - targetDir * Vector3.Dot(currentMidDir, targetDir);
            if (bendOrtho.sqrMagnitude < 0.0001f)
                bendOrtho = Vector3.Cross(targetDir, Vector3.up);
        }
        bendOrtho.Normalize();

        Vector3 desiredBendDir = (targetDir * cosAngle + bendOrtho * sinAngle).normalized;
        Vector3 currentUpperDir = (midPos - rootPos).normalized;
        Quaternion targetUpperRot = Quaternion.FromToRotation(currentUpperDir, desiredBendDir) * origUpperRot;
        upper.rotation = Quaternion.Slerp(origUpperRot, targetUpperRot, weight);

        Vector3 newMidPos = mid.position;
        Vector3 newTipPos = tip.position;
        Vector3 currentLowerDir = newTipPos - newMidPos;
        Vector3 desiredLowerDir = targetPos - newMidPos;
        if (currentLowerDir.sqrMagnitude > 0.0001f && desiredLowerDir.sqrMagnitude > 0.0001f)
        {
            Quaternion targetMidRot = Quaternion.FromToRotation(currentLowerDir.normalized, desiredLowerDir.normalized) * mid.rotation;
            mid.rotation = Quaternion.Slerp(origMidRot, targetMidRot, weight);
        }
    }
}
