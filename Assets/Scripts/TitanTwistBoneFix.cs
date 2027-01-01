using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Fixes AoTWA Bip001 forearm deformation caused by the rig hierarchy:
/// In all 8 AoTWA FBXs, Bip001 L/R ForeTwist (and ForeTwist1) are siblings of Bip001 L/R Forearm
/// under Bip001 L/R UpperArm — NOT children of Forearm — at the exact same local position.
/// Because Unity Humanoid / IK only animates Bip001 L/R Forearm, ForeTwist stays stuck straight
/// along the UpperArm, tearing/flattening the forearm skin whenever the elbow bends.
///
/// Copying Forearm's localRotation directly onto ForeTwist (and locking ForeTwist1 to its bind pose
/// plus a gentle clamped wrist roll) restores the exact original FBX forearm geometry in EVERY animation
/// without modifying the mesh, vertex weights, anatomy, or scale.
/// </summary>
[DefaultExecutionOrder(28)]
[DisallowMultipleComponent]
public sealed class TitanTwistBoneFix : MonoBehaviour
{
    private struct ForeTwistLink
    {
        public Transform foreTwist;
        public Transform foreTwist1;
        public Transform foreArm;
        public Transform hand;
        public Quaternion foreTwist1BindLocalRot;
        public Quaternion handBindLocalRot;
        public Vector3 handTwistAxisLocal;
    }

    private readonly List<ForeTwistLink> links = new List<ForeTwistLink>(2);
    private bool initialized;

    // Ground-snap state for standing AoTWA titans so internal FBX scales (e.g., Gluttonous x2.6)
    // and Mixamo heightFromFeet retargeting never leave a titan walking metres above the ground.
    private Transform titanRoot;
    private Transform visualRoot;
    private TitanAI titanAi;
    private TitanHealth titanHealth;
    private Transform leftFoot;
    private Transform rightFoot;
    private Transform leftToes;
    private Transform rightToes;
    private Transform hipsBone;
    private Transform neckOrHeadBone;
    private Vector3 baseVisualLocalPos;
    private Quaternion baseVisualLocalRot = Quaternion.identity;
    private bool canGroundSnap;

    public bool disableGroundSnap;

    public bool HasTwistBones => links.Count > 0;
    public bool CanGroundSnap => canGroundSnap && !disableGroundSnap;

    public void Initialize(Animator animator)
    {
        links.Clear();
        initialized = true;
        canGroundSnap = false;
        if (animator == null) return;

        Transform root = animator.transform;
        visualRoot = root;
        baseVisualLocalPos = root.localPosition;
        baseVisualLocalRot = root.localRotation;
        titanHealth = GetComponentInParent<TitanHealth>();
        titanAi = GetComponentInParent<TitanAI>();
        titanRoot = titanHealth != null ? titanHealth.transform : root.parent;

        hipsBone = animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Hips) : null;
        neckOrHeadBone = animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Neck) : null;
        if (neckOrHeadBone == null && animator.isHuman)
            neckOrHeadBone = animator.GetBoneTransform(HumanBodyBones.Head);

        Transform lFore = animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.LeftLowerArm) : null;
        Transform lHand = animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.LeftHand) : null;
        Transform rFore = animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.RightLowerArm) : null;
        Transform rHand = animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.RightHand) : null;

        leftFoot = animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.LeftFoot) : null;
        rightFoot = animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.RightFoot) : null;
        leftToes = animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.LeftToes) : null;
        rightToes = animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.RightToes) : null;

        Transform lTwist = null, lTwist1 = null;
        Transform rTwist = null, rTwist1 = null;

        Transform[] all = root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < all.Length; i++)
        {
            Transform t = all[i];
            if (t == null) continue;
            string n = t.name;

            if (n == "Bip001 L ForeTwist") lTwist = t;
            else if (n == "Bip001 L ForeTwist1") lTwist1 = t;
            else if (n == "Bip001 R ForeTwist") rTwist = t;
            else if (n == "Bip001 R ForeTwist1") rTwist1 = t;
            else if (lFore == null && n == "Bip001 L Forearm") lFore = t;
            else if (lHand == null && n == "Bip001 L Hand") lHand = t;
            else if (rFore == null && n == "Bip001 R Forearm") rFore = t;
            else if (rHand == null && n == "Bip001 R Hand") rHand = t;
            else if (hipsBone == null && (n == "Bip001 Pelvis" || n == "Bip001")) hipsBone = t;
            else if (neckOrHeadBone == null && (n == "Bip001 Neck" || n == "Bip001 Head")) neckOrHeadBone = t;
            else if (leftFoot == null && n == "Bip001 L Foot") leftFoot = t;
            else if (rightFoot == null && n == "Bip001 R Foot") rightFoot = t;
            else if (leftToes == null && n == "Bip001 L Toe0") leftToes = t;
            else if (rightToes == null && n == "Bip001 R Toe0") rightToes = t;
        }

        if (lTwist != null && lFore != null)
            AddLink(lTwist, lTwist1, lFore, lHand);
        if (rTwist != null && rFore != null)
            AddLink(rTwist, rTwist1, rFore, rHand);

        canGroundSnap = visualRoot != null
            && titanRoot != null
            && visualRoot != titanRoot
            && (leftFoot != null || rightFoot != null);

        // Prevent Unity from frustum-culling titans whose animated/upright-corrected bones
        // shift outside the static bind-pose bounding box (leaving only the health bar visible).
        SkinnedMeshRenderer[] smrs = root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        for (int i = 0; i < smrs.Length; i++)
        {
            if (smrs[i] != null)
            {
                smrs[i].updateWhenOffscreen = true;
                smrs[i].enabled = true;
            }
        }
    }

    private void AddLink(Transform foreTwist, Transform foreTwist1, Transform foreArm, Transform hand)
    {
        Vector3 axis = Vector3.right;
        if (hand != null && hand.localPosition.sqrMagnitude > 0.0001f)
            axis = hand.localPosition.normalized;

        links.Add(new ForeTwistLink
        {
            foreTwist = foreTwist,
            foreTwist1 = foreTwist1,
            foreArm = foreArm,
            hand = hand,
            foreTwist1BindLocalRot = foreTwist1 != null ? foreTwist1.localRotation : Quaternion.identity,
            handBindLocalRot = hand != null ? hand.localRotation : Quaternion.identity,
            handTwistAxisLocal = axis
        });
    }

    private void LateUpdate()
    {
        if (!initialized) return;

        for (int i = 0; i < links.Count; i++)
        {
            ForeTwistLink link = links[i];
            if (link.foreTwist == null || link.foreArm == null) continue;

            // Core fix: keep the sibling ForeTwist locked to the exact position and elbow-bend rotation
            // of Bip001 L/R Forearm so the forearm mesh never tears or pinches flat.
            link.foreTwist.localPosition = link.foreArm.localPosition;
            link.foreTwist.localRotation = link.foreArm.localRotation;

            // Keep ForeTwist1 cleanly aligned (optionally absorbing a gentle clamped wrist roll).
            if (link.foreTwist1 != null)
            {
                if (link.hand != null)
                {
                    Quaternion delta = Quaternion.Inverse(link.handBindLocalRot) * link.hand.localRotation;
                    delta.ToAngleAxis(out float angleDeg, out Vector3 rotAxis);
                    if (angleDeg > 180f) angleDeg -= 360f;
                    float rollDeg = Mathf.Clamp(angleDeg * Vector3.Dot(rotAxis, link.handTwistAxisLocal), -35f, 35f) * 0.45f;
                    link.foreTwist1.localRotation = link.foreTwist1BindLocalRot * Quaternion.AngleAxis(rollDeg, link.handTwistAxisLocal);
                }
                else
                {
                    link.foreTwist1.localRotation = link.foreTwist1BindLocalRot;
                }
            }
        }

        // Upright & ground-snap correction for standing AoTWA titans.
        // Fixes tilted Bip001 bind poses (e.g. AoTWA_BigHeaded / monster_wugoujuren_07 leaning backward ~22°)
        // and Mixamo heightFromFeet vertical offsets that make titans walk metres above the ground.
        if (!disableGroundSnap && canGroundSnap && (titanAi == null || !titanAi.isCartTitan)
            && (titanHealth == null || (!titanHealth.IsDead && !titanHealth.IsKnockedDown)))
        {
            // ALWAYS reset all three axes (X, Y, Z) so upright pivot corrections never accumulate
            // frame-over-frame and launch the visual mesh away from the root collider/health bar.
            visualRoot.localPosition = baseVisualLocalPos;
            visualRoot.localRotation = baseVisualLocalRot;

            // Smoothly correct only extreme bind-pose lean (e.g. AoTWA_BigHeaded's ~22° backward tilt)
            // without snapping the entire body every frame across a hard 10° cutoff during normal walk sway.
            if (hipsBone != null && neckOrHeadBone != null)
            {
                Vector3 torsoUp = neckOrHeadBone.position - hipsBone.position;
                if (torsoUp.sqrMagnitude > 0.01f)
                {
                    torsoUp.Normalize();
                    float tiltDeg = Vector3.Angle(torsoUp, Vector3.up);
                    if (tiltDeg > 16f && tiltDeg < 65f)
                    {
                        float excessFrac = Mathf.Clamp01((tiltDeg - 16f) / tiltDeg);
                        Quaternion fullUpright = Quaternion.FromToRotation(torsoUp, Vector3.up);
                        Quaternion uprightDelta = Quaternion.Slerp(Quaternion.identity, fullUpright, excessFrac);
                        Vector3 pivot = hipsBone.position;
                        visualRoot.rotation = uprightDelta * visualRoot.rotation;
                        Vector3 afterOffset = hipsBone.position - pivot;
                        visualRoot.position -= afterOffset;
                    }
                }
            }

            float lowestY = float.MaxValue;
            if (leftFoot != null) lowestY = Mathf.Min(lowestY, leftFoot.position.y);
            if (rightFoot != null) lowestY = Mathf.Min(lowestY, rightFoot.position.y);
            if (leftToes != null) lowestY = Mathf.Min(lowestY, leftToes.position.y);
            if (rightToes != null) lowestY = Mathf.Min(lowestY, rightToes.position.y);

            if (lowestY < float.MaxValue * 0.5f)
            {
                float targetGroundY = titanRoot.position.y + 0.08f;
                float deltaY = targetGroundY - lowestY;
                if (Mathf.Abs(deltaY) > 0.02f)
                {
                    deltaY = Mathf.Clamp(deltaY, -12f, 4f);
                    visualRoot.position += Vector3.up * deltaY;
                }
            }
        }
    }
}
