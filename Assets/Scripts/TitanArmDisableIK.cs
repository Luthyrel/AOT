using UnityEngine;

/// <summary>
/// Procedural two-bone arm IK executed in LateUpdate that holds a disabled Titan arm
/// crooked, slightly bent, and pulled inward toward the torso for the disable duration.
/// Works on both Humanoid and Generic/Mixamo Titan rigs.
/// </summary>
[DefaultExecutionOrder(25)]
[DisallowMultipleComponent]
public sealed class TitanArmDisableIK : MonoBehaviour
{
    private Animator animator;
    private TitanHealth titanHealth;

    private Transform leftUpperArm;
    private Transform leftForeArm;
    private Transform leftHand;
    private Transform rightUpperArm;
    private Transform rightForeArm;
    private Transform rightHand;
    private Transform hipsBone;
    private Transform chestBone;
    private bool bonesResolved;

    private float leftWeight;
    private float rightWeight;

    public void Initialize(TitanHealth owner)
    {
        titanHealth = owner;
        if (animator == null)
            animator = GetComponent<Animator>();
        bonesResolved = false;
        ResolveBones();
    }

    void Awake()
    {
        animator = GetComponent<Animator>();
        if (titanHealth == null)
            titanHealth = GetComponentInParent<TitanHealth>();
        ResolveBones();
    }

    void ResolveBones()
    {
        if (bonesResolved)
            return;

        Transform searchRoot = titanHealth != null ? titanHealth.transform : transform;
        if (animator != null && animator.isHuman && animator.avatar != null && animator.avatar.isValid)
        {
            leftUpperArm = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            leftForeArm = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            leftHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
            rightUpperArm = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            rightForeArm = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
            rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
            hipsBone = animator.GetBoneTransform(HumanBodyBones.Hips);
            chestBone = animator.GetBoneTransform(HumanBodyBones.Chest);
            if (chestBone == null)
                chestBone = animator.GetBoneTransform(HumanBodyBones.Spine);
        }

        if (leftUpperArm == null || leftForeArm == null || leftHand == null ||
            rightUpperArm == null || rightForeArm == null || rightHand == null || hipsBone == null)
        {
            Transform[] all = searchRoot.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                Transform t = all[i];
                if (t == null) continue;
                string n = t.name;

                if (leftUpperArm == null && MatchesBone(n, "mixamorig:LeftArm", "LeftArm")) leftUpperArm = t;
                else if (leftForeArm == null && MatchesBone(n, "mixamorig:LeftForeArm", "LeftForeArm")) leftForeArm = t;
                else if (leftHand == null && MatchesBone(n, "mixamorig:LeftHand", "LeftHand")) leftHand = t;
                else if (rightUpperArm == null && MatchesBone(n, "mixamorig:RightArm", "RightArm")) rightUpperArm = t;
                else if (rightForeArm == null && MatchesBone(n, "mixamorig:RightForeArm", "RightForeArm")) rightForeArm = t;
                else if (rightHand == null && MatchesBone(n, "mixamorig:RightHand", "RightHand")) rightHand = t;
                else if (hipsBone == null && MatchesBone(n, "mixamorig:Hips", "Hips")) hipsBone = t;
                else if (chestBone == null && (MatchesBone(n, "mixamorig:Spine2", "Spine2") || MatchesBone(n, "mixamorig:Spine1", "Spine1") || MatchesBone(n, "mixamorig:Chest", "Chest")))
                    chestBone = t;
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

        bool dead = titanHealth.IsDead;
        bool blinded = titanHealth.IsBlinded;
        bool leftDisabled = !dead && !blinded && titanHealth.IsLeftArmDisabled;
        bool rightDisabled = !dead && !blinded && titanHealth.IsRightArmDisabled;

        float leftSpeed = blinded ? 12f : (leftDisabled ? 6.5f : 2.8f);
        float rightSpeed = blinded ? 12f : (rightDisabled ? 6.5f : 2.8f);
        leftWeight = Mathf.MoveTowards(leftWeight, leftDisabled ? 1f : 0f, Time.deltaTime * leftSpeed);
        rightWeight = Mathf.MoveTowards(rightWeight, rightDisabled ? 1f : 0f, Time.deltaTime * rightSpeed);
    }

    void LateUpdate()
    {
        if (titanHealth == null || titanHealth.IsBlinded || (leftWeight <= 0.001f && rightWeight <= 0.001f))
            return;

        if (!bonesResolved)
            ResolveBones();

        Vector3 forward = titanHealth.transform.forward;
        Vector3 right = titanHealth.transform.right;
        Vector3 up = titanHealth.transform.up;
        float scale = Mathf.Max(0.4f, titanHealth.HeadWorldScale);

        if (leftWeight > 0.001f)
            ApplyDisabledArmPose(true, leftUpperArm, leftForeArm, leftHand, forward, right, up, scale, leftWeight);

        if (rightWeight > 0.001f)
            ApplyDisabledArmPose(false, rightUpperArm, rightForeArm, rightHand, forward, right, up, scale, rightWeight);
    }

    void ApplyDisabledArmPose(
        bool isLeft,
        Transform upperArm,
        Transform foreArm,
        Transform hand,
        Vector3 forward,
        Vector3 right,
        Vector3 up,
        float scale,
        float weight)
    {
        if (upperArm == null || foreArm == null || hand == null || weight <= 0.001f)
            return;

        float sideSign = isLeft ? -1f : 1f;
        Vector3 shoulderPos = upperArm.position;
        Vector3 waistRef = hipsBone != null
            ? hipsBone.position
            : (chestBone != null ? chestBone.position - up * (0.45f * scale) : shoulderPos - up * (0.75f * scale));

        float upperLen = Vector3.Distance(upperArm.position, foreArm.position);
        float lowerLen = Vector3.Distance(foreArm.position, hand.position);
        float armLen = Mathf.Max(0.3f, upperLen + lowerLen);

        // Hang the disabled arm nearly straight down alongside the waist (no sharp '<' elbow bend),
        // slightly inward toward the hip and slightly forward so it reads as limp and unusable.
        Vector3 waistSidePos = waistRef
            + right * (sideSign * (armLen * 0.24f))
            + forward * (armLen * 0.08f);
        Vector3 toWaist = waistSidePos - shoulderPos;
        if (toWaist.sqrMagnitude < 0.0001f)
            toWaist = -up;
        Vector3 waistHandTarget = shoulderPos + toWaist.normalized * (armLen * 0.96f);

        Vector3 straightElbowHint = shoulderPos
            + right * (sideSign * (armLen * 0.14f))
            - up * (armLen * 0.48f)
            - forward * (armLen * 0.04f);

        ApplyTwoBoneIK(upperArm, foreArm, hand, waistHandTarget, straightElbowHint, weight);
        OrientHandPalmTowardWaist(hand, isLeft, right * (-sideSign), (-up * 0.95f + forward * 0.20f).normalized, weight);
    }

    static void OrientHandPalmTowardWaist(Transform hand, bool isLeft, Vector3 desiredPalmNormal, Vector3 desiredFingerDir, float weight)
    {
        if (hand == null || weight <= 0.001f)
            return;

        Transform indexBase = null;
        Transform thumbBase = null;
        Transform pinkyBase = null;
        Transform middleBase = null;
        for (int i = 0; i < hand.childCount; i++)
        {
            Transform c = hand.GetChild(i);
            if (c == null) continue;
            string n = c.name;
            if (indexBase == null && n.Contains("Index")) indexBase = c;
            else if (thumbBase == null && n.Contains("Thumb")) thumbBase = c;
            else if (pinkyBase == null && n.Contains("Pinky")) pinkyBase = c;
            else if (middleBase == null && n.Contains("Middle")) middleBase = c;
        }

        Vector3 currentFingerDir;
        Vector3 currentPalmNormal;
        if (indexBase != null && thumbBase != null)
        {
            currentFingerDir = indexBase.position - hand.position;
            Vector3 indexToThumb = thumbBase.position - indexBase.position;
            if (currentFingerDir.sqrMagnitude < 0.0001f || indexToThumb.sqrMagnitude < 0.0001f)
                return;
            currentFingerDir.Normalize();
            currentPalmNormal = isLeft
                ? Vector3.Cross(indexToThumb, currentFingerDir).normalized
                : Vector3.Cross(currentFingerDir, indexToThumb).normalized;
        }
        else if (indexBase != null && pinkyBase != null)
        {
            Vector3 fingerRef = middleBase != null ? middleBase.position : (indexBase.position + pinkyBase.position) * 0.5f;
            currentFingerDir = fingerRef - hand.position;
            Vector3 indexToPinky = pinkyBase.position - indexBase.position;
            if (currentFingerDir.sqrMagnitude < 0.0001f || indexToPinky.sqrMagnitude < 0.0001f)
                return;
            currentFingerDir.Normalize();
            currentPalmNormal = isLeft
                ? Vector3.Cross(indexToPinky, currentFingerDir).normalized
                : Vector3.Cross(currentFingerDir, indexToPinky).normalized;
        }
        else
        {
            return;
        }

        Vector3 orthoFingerDir = desiredFingerDir - desiredPalmNormal * Vector3.Dot(desiredFingerDir, desiredPalmNormal);
        if (orthoFingerDir.sqrMagnitude < 0.0001f) return;
        orthoFingerDir.Normalize();

        Quaternion origRot = hand.rotation;
        Quaternion currentBasis = Quaternion.LookRotation(currentPalmNormal, currentFingerDir);
        Quaternion desiredBasis = Quaternion.LookRotation(desiredPalmNormal, orthoFingerDir);
        Quaternion targetRot = desiredBasis * Quaternion.Inverse(currentBasis) * origRot;
        hand.rotation = Quaternion.Slerp(origRot, targetRot, weight);
    }

    static void ApplyTwoBoneIK(Transform upper, Transform mid, Transform tip, Vector3 targetPos, Vector3 hintPos, float weight)
    {
        if (weight <= 0.001f)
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
        Vector3 bendOrtho = hintDir - targetDir * Vector3.Dot(hintDir, targetDir);
        if (bendOrtho.sqrMagnitude < 0.0001f)
        {
            Vector3 currentMidDir = midPos - rootPos;
            bendOrtho = currentMidDir - targetDir * Vector3.Dot(currentMidDir, targetDir);
            if (bendOrtho.sqrMagnitude < 0.0001f)
                bendOrtho = Vector3.Cross(targetDir, Vector3.up);
        }
        bendOrtho.Normalize();

        Vector3 desiredElbowDir = (targetDir * cosAngle + bendOrtho * sinAngle).normalized;
        Vector3 currentUpperDir = (midPos - rootPos).normalized;
        Quaternion targetUpperRot = Quaternion.FromToRotation(currentUpperDir, desiredElbowDir) * origUpperRot;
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
