using UnityEngine;

/// <summary>
/// Procedural two-bone arm IK executed in LateUpdate on the actual rig Transforms.
/// Works identically on Generic / no-avatar Animators (e.g. Mixamo scene Titans)
/// and Humanoid Animators without relying on OnAnimatorIK.
/// </summary>
[DefaultExecutionOrder(20)]
[DisallowMultipleComponent]
public sealed class TitanFaceBlindIK : MonoBehaviour
{
    private Animator animator;
    private TitanHealth titanHealth;

    private Transform leftUpperArm;
    private Transform leftForeArm;
    private Transform leftHand;
    private Transform rightUpperArm;
    private Transform rightForeArm;
    private Transform rightHand;
    private Transform headBone;
    private bool bonesResolved;

    private float currentWeight;
    private int activeEyeSide; // 1 = Left, 2 = Right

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
            headBone = animator.GetBoneTransform(HumanBodyBones.Head);
        }

        if (leftUpperArm == null || leftForeArm == null || leftHand == null ||
            rightUpperArm == null || rightForeArm == null || rightHand == null || headBone == null)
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
                else if (headBone == null && MatchesBone(n, "mixamorig:Head", "Head")) headBone = t;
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

        bool blinded = titanHealth.IsBlinded && !titanHealth.IsDead;
        int targetSide = blinded ? titanHealth.BlindedEyeSide : 0;
        if (targetSide != 0)
            activeEyeSide = targetSide;

        float blendSpeed = blinded ? 5.5f : 3.2f;
        float targetWeight = (blinded && targetSide != 0) ? 1f : 0f;
        currentWeight = Mathf.MoveTowards(currentWeight, targetWeight, Time.deltaTime * blendSpeed);

        if (currentWeight <= 0.001f && !blinded)
            activeEyeSide = 0;
    }

    void LateUpdate()
    {
        if (titanHealth == null || currentWeight <= 0.001f || activeEyeSide == 0)
            return;

        if (!bonesResolved)
            ResolveBones();

        Vector3 headForward = titanHealth.transform.forward;
        Vector3 headRight = titanHealth.transform.right;
        Vector3 headUp = titanHealth.HeadAxisDirection;
        float scale = titanHealth.HeadWorldScale;

        // Cover the face/eyes with BOTH hands regardless of which eye was hit.
        ApplyArmCoverEye(true, headForward, headRight, headUp, scale);
        ApplyArmCoverEye(false, headForward, headRight, headUp, scale);

        // Subtle head flinch slightly downward toward the injured eye side.
        if (headBone != null)
        {
            bool hitLeftEye = activeEyeSide == 1;
            Quaternion origHeadRot = headBone.rotation;
            Quaternion flinch =
                Quaternion.AngleAxis(hitLeftEye ? -10f : 10f, headUp) *
                Quaternion.AngleAxis(14f, headRight);
            headBone.rotation = Quaternion.Slerp(origHeadRot, flinch * origHeadRot, currentWeight * 0.65f);
        }
    }

    void ApplyArmCoverEye(bool isLeftEye, Vector3 headForward, Vector3 headRight, Vector3 headUp, float scale)
    {
        Transform upperArm = isLeftEye ? leftUpperArm : rightUpperArm;
        Transform foreArm = isLeftEye ? leftForeArm : rightForeArm;
        Transform hand = isLeftEye ? leftHand : rightHand;

        if (upperArm == null || foreArm == null || hand == null)
            return;

        Vector3 eyePos = titanHealth.GetEyeWorldPosition(isLeftEye);
        Vector3 outward = isLeftEye ? -headRight : headRight;

        // Position each wrist slightly outward and below its respective eye so both palms cover the face.
        Vector3 handTarget = eyePos
            + outward * (0.12f * scale)
            + headForward * (0.12f * scale)
            - headUp * (0.14f * scale);
        Vector3 elbowHint = eyePos
            + outward * (0.72f * scale)
            + headForward * (0.50f * scale)
            - headUp * (0.60f * scale);

        ApplyTwoBoneIK(upperArm, foreArm, hand, handTarget, elbowHint, currentWeight);
        OrientHandPalmTowardEye(hand, foreArm, isLeftEye, headForward, headUp, outward, currentWeight);
    }

    static bool TryComputeHandBasis(
        Transform hand,
        bool isLeftEye,
        Transform indexBase,
        Transform thumbBase,
        Transform pinkyBase,
        Transform middleBase,
        out Vector3 currentFingerDir,
        out Vector3 currentPalmNormal)
    {
        currentFingerDir = Vector3.zero;
        currentPalmNormal = Vector3.zero;

        if (indexBase != null && thumbBase != null)
        {
            currentFingerDir = indexBase.position - hand.position;
            Vector3 indexToThumb = thumbBase.position - indexBase.position;
            if (currentFingerDir.sqrMagnitude < 0.0001f || indexToThumb.sqrMagnitude < 0.0001f)
                return false;
            currentFingerDir.Normalize();
            // Unity left-handed rule (Cross(X, Y) = +Z):
            // Right hand: Cross(fingers, index->thumb) = palm normal
            // Left hand:  Cross(index->thumb, fingers) = palm normal
            currentPalmNormal = isLeftEye
                ? Vector3.Cross(indexToThumb, currentFingerDir).normalized
                : Vector3.Cross(currentFingerDir, indexToThumb).normalized;
            return true;
        }

        if (indexBase != null && pinkyBase != null)
        {
            Vector3 fingerRef = middleBase != null ? middleBase.position : (indexBase.position + pinkyBase.position) * 0.5f;
            currentFingerDir = fingerRef - hand.position;
            Vector3 indexToPinky = pinkyBase.position - indexBase.position;
            if (currentFingerDir.sqrMagnitude < 0.0001f || indexToPinky.sqrMagnitude < 0.0001f)
                return false;
            currentFingerDir.Normalize();
            currentPalmNormal = isLeftEye
                ? Vector3.Cross(indexToPinky, currentFingerDir).normalized
                : Vector3.Cross(currentFingerDir, indexToPinky).normalized;
            return true;
        }

        return false;
    }

    static void OrientHandPalmTowardEye(Transform hand, Transform foreArm, bool isLeftEye, Vector3 headForward, Vector3 headUp, Vector3 outward, float weight)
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

        if (!TryComputeHandBasis(hand, isLeftEye, indexBase, thumbBase, pinkyBase, middleBase, out Vector3 currentFingerDir, out Vector3 currentPalmNormal))
            return;

        Vector3 desiredPalmNormal = (-headForward).normalized;
        // Align desired finger direction with the forearm projected onto the face plane so the wrist never bends awkwardly.
        Vector3 forearmDir = foreArm != null ? (hand.position - foreArm.position) : headUp;
        if (forearmDir.sqrMagnitude > 0.0001f)
            forearmDir.Normalize();
        else
            forearmDir = headUp;

        Vector3 desiredFingerDir = forearmDir - desiredPalmNormal * Vector3.Dot(forearmDir, desiredPalmNormal);
        if (desiredFingerDir.sqrMagnitude < 0.001f)
            desiredFingerDir = (headUp * 0.92f - outward * 0.38f).normalized;
        else
            desiredFingerDir.Normalize();

        Quaternion currentBasis = Quaternion.LookRotation(currentPalmNormal, currentFingerDir);
        Quaternion desiredBasis = Quaternion.LookRotation(desiredPalmNormal, desiredFingerDir);
        Quaternion deltaRot = desiredBasis * Quaternion.Inverse(currentBasis);
        if (deltaRot.w < 0f)
            deltaRot = new Quaternion(-deltaRot.x, -deltaRot.y, -deltaRot.z, -deltaRot.w);

        // Share 65% of the longitudinal twist (pronation/supination) with the forearm so the wrist
        // joint doesn't pinch like a candy wrapper. Rolling foreArm around (hand - foreArm) keeps hand.position unchanged.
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

                if (!TryComputeHandBasis(hand, isLeftEye, indexBase, thumbBase, pinkyBase, middleBase, out currentFingerDir, out currentPalmNormal))
                    return;
                currentBasis = Quaternion.LookRotation(currentPalmNormal, currentFingerDir);
            }
        }

        Quaternion origHandRot = hand.rotation;
        Quaternion targetHandRot = desiredBasis * Quaternion.Inverse(currentBasis) * origHandRot;
        hand.rotation = Quaternion.Slerp(origHandRot, targetHandRot, weight);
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

        // Law of cosines for the upper arm angle relative to the root->target axis.
        float cosAngle = Mathf.Clamp(
            (upperLen * upperLen + clampedDist * clampedDist - lowerLen * lowerLen) / (2f * upperLen * clampedDist),
            -1f, 1f);
        float sinAngle = Mathf.Sqrt(Mathf.Max(0f, 1f - cosAngle * cosAngle));

        // Build bend plane normal from the elbow hint vector projected perpendicular to targetDir.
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

        // After rotating the upper arm, aim the forearm from the new elbow toward the hand target.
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
