using UnityEngine;

/// <summary>
/// Procedural asymmetric one-knee kneeling knockdown pose applied in LateUpdate after
/// Animator evaluation and before TitanFaceBlindIK.
/// - Healthy/front leg is planted flat in front with a vertical shin (90 deg knee).
/// - Struck/back leg kneels behind with knee near the ground and back foot planted behind.
/// - Same-side hand as the front leg rests on top of the front knee (released during punch/blind).
/// - Opposite arm remains free and relaxed.
/// Works on both Generic/no-avatar Mixamo Titans and Humanoid Animators.
/// </summary>
[DefaultExecutionOrder(10)]
[DisallowMultipleComponent]
public sealed class TitanLegKnockdownIK : MonoBehaviour
{
    private Animator animator;
    private TitanHealth titanHealth;
    private TitanAI titanAi;

    private Transform hipsBone;
    private Transform spineBone;
    private Transform spine1Bone;
    private Transform headBone;

    private Transform leftUpLeg;
    private Transform leftLeg;
    private Transform leftFoot;
    private Transform rightUpLeg;
    private Transform rightLeg;
    private Transform rightFoot;

    private Transform leftUpperArm;
    private Transform leftForeArm;
    private Transform leftHand;
    private Transform rightUpperArm;
    private Transform rightForeArm;
    private Transform rightHand;

    private bool bonesResolved;
    private float rawWeight;
    private int activeLegSide; // 1 = Left slashed, 2 = Right slashed
    private CapsuleCollider bodyCollider;
    private bool bodyColliderCaptured;
    private Vector3 origColliderCenter;
    private float origColliderHeight;

    public void Initialize(TitanHealth owner)
    {
        titanHealth = owner;
        if (titanHealth != null)
        {
            titanAi = titanHealth.GetComponent<TitanAI>();
            CaptureBodyCollider();
        }
        if (animator == null)
            animator = GetComponent<Animator>();
        bonesResolved = false;
        ResolveBones();
    }

    void CaptureBodyCollider()
    {
        if (bodyColliderCaptured || titanHealth == null) return;
        bodyCollider = titanHealth.GetComponent<CapsuleCollider>();
        if (bodyCollider != null)
        {
            origColliderCenter = bodyCollider.center;
            origColliderHeight = bodyCollider.height;
            bodyColliderCaptured = true;
        }
    }

    void Awake()
    {
        animator = GetComponent<Animator>();
        if (titanHealth == null)
            titanHealth = GetComponentInParent<TitanHealth>();
        if (titanHealth != null)
        {
            titanAi = titanHealth.GetComponent<TitanAI>();
            CaptureBodyCollider();
        }
        ResolveBones();
    }

    void ResolveBones()
    {
        if (bonesResolved)
            return;

        Transform searchRoot = titanHealth != null ? titanHealth.transform : transform;
        if (animator != null && animator.isHuman && animator.avatar != null && animator.avatar.isValid)
        {
            hipsBone = animator.GetBoneTransform(HumanBodyBones.Hips);
            spineBone = animator.GetBoneTransform(HumanBodyBones.Spine);
            spine1Bone = animator.GetBoneTransform(HumanBodyBones.Chest);
            headBone = animator.GetBoneTransform(HumanBodyBones.Head);
            leftUpLeg = animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
            leftLeg = animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
            leftFoot = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
            rightUpLeg = animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
            rightLeg = animator.GetBoneTransform(HumanBodyBones.RightLowerLeg);
            rightFoot = animator.GetBoneTransform(HumanBodyBones.RightFoot);
            leftUpperArm = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            leftForeArm = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            leftHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
            rightUpperArm = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            rightForeArm = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
            rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
        }

        if (hipsBone == null || leftUpLeg == null || leftLeg == null || rightUpLeg == null || rightLeg == null ||
            leftUpperArm == null || rightUpperArm == null)
        {
            Transform[] all = searchRoot.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                Transform t = all[i];
                if (t == null) continue;
                string n = t.name;

                if (hipsBone == null && MatchesBone(n, "mixamorig:Hips", "Hips")) hipsBone = t;
                else if (spineBone == null && MatchesBone(n, "mixamorig:Spine", "Spine")) spineBone = t;
                else if (spine1Bone == null && MatchesBone(n, "mixamorig:Spine1", "Spine1")) spine1Bone = t;
                else if (headBone == null && MatchesBone(n, "mixamorig:Head", "Head")) headBone = t;
                else if (leftUpLeg == null && MatchesBone(n, "mixamorig:LeftUpLeg", "LeftUpLeg")) leftUpLeg = t;
                else if (leftLeg == null && MatchesBone(n, "mixamorig:LeftLeg", "LeftLeg")) leftLeg = t;
                else if (leftFoot == null && MatchesBone(n, "mixamorig:LeftFoot", "LeftFoot")) leftFoot = t;
                else if (rightUpLeg == null && MatchesBone(n, "mixamorig:RightUpLeg", "RightUpLeg")) rightUpLeg = t;
                else if (rightLeg == null && MatchesBone(n, "mixamorig:RightLeg", "RightLeg")) rightLeg = t;
                else if (rightFoot == null && MatchesBone(n, "mixamorig:RightFoot", "RightFoot")) rightFoot = t;
                else if (leftUpperArm == null && MatchesBone(n, "mixamorig:LeftArm", "LeftArm")) leftUpperArm = t;
                else if (leftForeArm == null && MatchesBone(n, "mixamorig:LeftForeArm", "LeftForeArm")) leftForeArm = t;
                else if (leftHand == null && MatchesBone(n, "mixamorig:LeftHand", "LeftHand")) leftHand = t;
                else if (rightUpperArm == null && MatchesBone(n, "mixamorig:RightArm", "RightArm")) rightUpperArm = t;
                else if (rightForeArm == null && MatchesBone(n, "mixamorig:RightForeArm", "RightForeArm")) rightForeArm = t;
                else if (rightHand == null && MatchesBone(n, "mixamorig:RightHand", "RightHand")) rightHand = t;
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
        if (titanHealth == null)
            return;

        bool knockedDown = titanHealth.IsKnockedDown && !titanHealth.IsDead;
        int targetSide = knockedDown ? titanHealth.KnockdownLegSide : 0;
        if (targetSide != 0)
            activeLegSide = targetSide;

        // Fall quickly when ankles are slashed; rise more deliberately when recovering.
        float blendSpeed = knockedDown ? 3.8f : 1.6f;
        float targetWeight = knockedDown ? 1f : 0f;
        rawWeight = Mathf.MoveTowards(rawWeight, targetWeight, Time.deltaTime * blendSpeed);

        if (rawWeight <= 0.001f && !knockedDown)
            activeLegSide = 0;
    }

    void LateUpdate()
    {
        if (titanHealth == null || rawWeight <= 0.001f)
        {
            if (bodyColliderCaptured && bodyCollider != null && (bodyCollider.center != origColliderCenter || !Mathf.Approximately(bodyCollider.height, origColliderHeight)))
            {
                bodyCollider.center = origColliderCenter;
                bodyCollider.height = origColliderHeight;
            }
            return;
        }

        if (!bonesResolved)
            ResolveBones();

        if (hipsBone == null || leftUpLeg == null || leftLeg == null || leftFoot == null ||
            rightUpLeg == null || rightLeg == null || rightFoot == null)
            return;

        float w = Mathf.SmoothStep(0f, 1f, rawWeight);
        Transform root = titanHealth.transform;
        Vector3 rootRight = root.right;
        Vector3 rootForward = root.forward;
        Vector3 rootUp = root.up;
        float groundY = root.position.y;

        // Measure dynamic segment lengths so the kneeling pose fits any Titan scale accurately.
        float thighLen = Mathf.Max(
            Vector3.Distance(leftUpLeg.position, leftLeg.position),
            Vector3.Distance(rightUpLeg.position, rightLeg.position));
        float shinLen = Mathf.Max(
            Vector3.Distance(leftLeg.position, leftFoot.position),
            Vector3.Distance(rightLeg.position, rightFoot.position));
        float legLen = Mathf.Max(0.4f, thighLen + shinLen);
        float footSoleOffset = legLen * 0.06f;

        // Slashed leg kneels behind; healthy leg plants flat in front.
        bool frontIsLeft = activeLegSide == 2; // if right leg slashed -> left leg forward, else right leg forward
        Transform frontUpLeg = frontIsLeft ? leftUpLeg : rightUpLeg;
        Transform frontLeg = frontIsLeft ? leftLeg : rightLeg;
        Transform frontFoot = frontIsLeft ? leftFoot : rightFoot;
        Vector3 frontSideDir = frontIsLeft ? -rootRight : rootRight;

        Transform backUpLeg = frontIsLeft ? rightUpLeg : leftUpLeg;
        Transform backLeg = frontIsLeft ? rightLeg : leftLeg;
        Transform backFoot = frontIsLeft ? rightFoot : leftFoot;
        Vector3 backSideDir = -frontSideDir;

        // 1) Drop hips straight down to one-knee kneeling height (so front shin stands ~vertical & back knee touches ground).
        float desiredHipHeight = Mathf.Max(shinLen * 0.96f, thighLen * 0.92f) + footSoleOffset;
        Vector3 animatedHipPos = hipsBone.position;
        float targetHipY = groundY + desiredHipHeight;
        Vector3 targetHipPos = new Vector3(animatedHipPos.x, targetHipY, animatedHipPos.z);
        hipsBone.position = Vector3.Lerp(animatedHipPos, targetHipPos, w);

        // Lean torso forward moderately so the nape is accessible while the head faces slightly downward.
        float sideSign = frontIsLeft ? -1f : 1f;
        Quaternion hipsDelta =
            Quaternion.AngleAxis(28f * w, rootRight) *
            Quaternion.AngleAxis(4f * sideSign * w, rootForward);
        hipsBone.rotation = hipsDelta * hipsBone.rotation;

        if (spineBone != null)
            spineBone.rotation = Quaternion.AngleAxis(8f * w, rootRight) * spineBone.rotation;
        if (spine1Bone != null)
            spine1Bone.rotation = Quaternion.AngleAxis(6f * w, rootRight) * spine1Bone.rotation;
        if (headBone != null)
            headBone.rotation = Quaternion.AngleAxis(12f * w, rootRight) * headBone.rotation;

        // 2) Compute ground-planted foot targets relative to root forward/right.
        Vector3 rootBase = new Vector3(root.position.x, groundY + footSoleOffset, root.position.z);

        // Front leg: planted flat ahead with knee directly above the ankle.
        Vector3 frontFootTarget = rootBase
            + frontSideDir * (thighLen * 0.30f)
            + rootForward * (thighLen * 0.95f);
        Vector3 frontKneeHint = frontFootTarget
            + rootUp * (shinLen * 1.15f)
            + rootForward * (shinLen * 0.15f);

        // Back leg: kneels straight down behind hip with back foot planted flat on the ground behind.
        Vector3 backFootTarget = rootBase
            + backSideDir * (thighLen * 0.32f)
            - rootForward * (shinLen * 0.88f);
        Vector3 backKneeHint = rootBase
            + backSideDir * (thighLen * 0.32f)
            - rootForward * (thighLen * 0.12f)
            + rootUp * (footSoleOffset * 0.8f);

        // Record foot forward directions before IK so we can keep soles flat on the ground afterward.
        ApplyTwoBoneIK(frontUpLeg, frontLeg, frontFoot, frontFootTarget, frontKneeHint, w);
        ApplyTwoBoneIK(backUpLeg, backLeg, backFoot, backFootTarget, backKneeHint, w);

        // 3) Ground correction pass: if both feet are still hovering above root floor plane, shift hips down.
        float lowestFootY = Mathf.Min(frontFoot.position.y, backFoot.position.y);
        float desiredFloorY = groundY + footSoleOffset;
        if (lowestFootY > desiredFloorY + 0.02f)
        {
            float drop = (lowestFootY - desiredFloorY) * w;
            hipsBone.position -= rootUp * drop;
        }

        // 4) Rest the front-leg's same-side hand on top of the front knee (keep free when attacking or blinded).
        bool canRestHandOnKnee = !titanHealth.IsBlinded && (titanAi == null || !titanAi.IsAttacking);
        if (canRestHandOnKnee)
        {
            Transform supportUpper = frontIsLeft ? leftUpperArm : rightUpperArm;
            Transform supportFore = frontIsLeft ? leftForeArm : rightForeArm;
            Transform supportHand = frontIsLeft ? leftHand : rightHand;

            if (supportUpper != null && supportFore != null && supportHand != null)
            {
                Vector3 kneeRestTarget = frontLeg.position
                    + rootUp * (shinLen * 0.16f)
                    + frontSideDir * (thighLen * 0.08f)
                    + rootForward * (thighLen * 0.06f);
                Vector3 elbowHint = supportUpper.position
                    + frontSideDir * (thighLen * 0.90f)
                    - rootUp * (thighLen * 0.30f)
                    - rootForward * (thighLen * 0.15f);
                ApplyTwoBoneIK(supportUpper, supportFore, supportHand, kneeRestTarget, elbowHint, w);
            }
        }

        // Shift the root CapsuleCollider forward/down to match the kneeling torso and head
        // so grappling players collide with the visible body instead of passing through empty space.
        if (bodyColliderCaptured && bodyCollider != null && headBone != null)
        {
            Vector3 worldTorsoCenter = Vector3.Lerp(hipsBone.position, headBone.position, 0.55f);
            Vector3 targetLocalCenter = root.InverseTransformPoint(worldTorsoCenter);
            targetLocalCenter.x = origColliderCenter.x;
            float torsoSpan = Vector3.Distance(hipsBone.position, headBone.position) / Mathf.Max(0.001f, Mathf.Abs(root.lossyScale.y));
            float targetHeight = Mathf.Clamp(torsoSpan * 1.35f, bodyCollider.radius * 2f, origColliderHeight);
            bodyCollider.center = Vector3.Lerp(origColliderCenter, targetLocalCenter, w);
            bodyCollider.height = Mathf.Lerp(origColliderHeight, targetHeight, w);
        }

        // Refresh any ODM hook cables anchored on this Titan so they follow the lowered IK bones
        // instead of rendering at the pre-IK standing Animator height from earlier in the frame.
        TitanODMController.RefreshHooksForTitan(root);
    }

    static void ApplyTwoBoneIK(Transform upper, Transform mid, Transform tip, Vector3 targetPos, Vector3 hintPos, float weight)
    {
        if (upper == null || mid == null || tip == null || weight <= 0.001f)
            return;

        Vector3 rootPos = upper.position;
        Vector3 midPos = mid.position;
        Vector3 tipPos = tip.position;

        float upperLen = Vector3.Distance(rootPos, midPos);
        float lowerLen = Vector3.Distance(midPos, tipPos);
        if (upperLen < 0.001f || lowerLen < 0.001f)
            return;

        Quaternion origUpperRot = upper.rotation;
        Quaternion origMidRot = mid.rotation;

        Vector3 toTarget = targetPos - rootPos;
        float targetDist = toTarget.magnitude;
        if (targetDist < 0.0001f)
            return;

        Vector3 targetDir = toTarget / targetDist;
        float maxReach = Mathf.Max(0.001f, (upperLen + lowerLen) * 0.995f);
        float minReach = Mathf.Abs(upperLen - lowerLen) + 0.001f;
        float clampedDist = Mathf.Clamp(targetDist, minReach, maxReach);

        float cosAngle = Mathf.Clamp(
            (upperLen * upperLen + clampedDist * clampedDist - lowerLen * lowerLen) / (2f * upperLen * clampedDist),
            -1f, 1f);
        float sinAngle = Mathf.Sqrt(Mathf.Max(0f, 1f - cosAngle * cosAngle));

        Vector3 hintDir = hintPos - rootPos;
        Vector3 bendAxis = Vector3.Cross(targetDir, hintDir);
        if (bendAxis.sqrMagnitude < 0.0001f)
        {
            Vector3 currentMidDir = midPos - rootPos;
            bendAxis = Vector3.Cross(targetDir, currentMidDir);
            if (bendAxis.sqrMagnitude < 0.0001f)
                return;
        }
        bendAxis.Normalize();

        Vector3 orthoDir = Vector3.Cross(bendAxis, targetDir).normalized;
        Vector3 desiredUpperDir = targetDir * cosAngle + orthoDir * sinAngle;
        Vector3 desiredMidPos = rootPos + desiredUpperDir * upperLen;
        Vector3 desiredLowerDir = (targetPos - desiredMidPos).normalized;

        Vector3 currentUpperDir = (midPos - rootPos).normalized;
        Quaternion upperDelta = Quaternion.FromToRotation(currentUpperDir, desiredUpperDir);
        upper.rotation = upperDelta * origUpperRot;

        Vector3 newCurrentLowerDir = (tip.position - mid.position).normalized;
        Quaternion lowerDelta = Quaternion.FromToRotation(newCurrentLowerDir, desiredLowerDir);
        mid.rotation = lowerDelta * mid.rotation;

        if (weight < 0.999f)
        {
            Quaternion solvedUpper = upper.rotation;
            Quaternion solvedMid = mid.rotation;
            upper.rotation = Quaternion.Slerp(origUpperRot, solvedUpper, weight);
            mid.rotation = Quaternion.Slerp(origMidRot, solvedMid, weight);
        }
    }
}
