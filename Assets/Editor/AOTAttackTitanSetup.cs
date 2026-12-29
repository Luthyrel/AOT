#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// Prepares Assets/Models/AttackTitan/eren-jaeger-attack-titan-form/source/ErenTitan.blend
/// as a clean, Humanoid, 15m URP-textured prefab at Assets/Resources/AttackTitan/ErenTitan.prefab
/// with:
/// - HairMesh parented to Head bone and Camera/Sun/Empty removed
/// - Dedicated Humanoid copies of TitanIdle, Strut Walking, PunchingLeft, PunchingRight
///   under Assets/Models/AttackTitan/Animations (leaving Assets/Titans/* untouched for enemy Titans)
/// - Dedicated AttackTitanAnimator.controller with AnyState -> PunchLeft/PunchRight transitions
/// - applyRootMotion = false so CharacterController owns movement cleanly
/// </summary>
public static class AOTAttackTitanSetup
{
    private const string BlendPath = "Assets/Models/AttackTitan/eren-jaeger-attack-titan-form/source/ErenTitan.blend";
    private const string TexturesDir = "Assets/Models/AttackTitan/eren-jaeger-attack-titan-form/textures";
    private const string MaterialsDir = "Assets/Models/AttackTitan/Materials";
    private const string AnimsSrcDir = "Assets/Titans";
    private const string AnimsDstDir = "Assets/Models/AttackTitan/Animations";
    private const string ControllerPath = "Assets/Models/AttackTitan/AttackTitanAnimator.controller";
    private const string OutputDir = "Assets/Resources/AttackTitan";
    private const string OutputPrefabPath = "Assets/Resources/AttackTitan/ErenTitan.prefab";
    private const float TargetHeight = 15.0f;

    [MenuItem("Tools/AOT/Yeager Shifter/Attack Titan Prefab Kur")]
    public static void BuildAttackTitanPrefab()
    {
        ModelImporter importer = AssetImporter.GetAtPath(BlendPath) as ModelImporter;
        if (importer == null)
        {
            Debug.LogError($"[AOT AttackTitan] Model bulunamadı: {BlendPath}");
            return;
        }

        // Configure Humanoid rig and skip unused cameras/lights
        bool reimport = false;
        if (importer.animationType != ModelImporterAnimationType.Human)
        {
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            reimport = true;
        }
        if (importer.importCameras) { importer.importCameras = false; reimport = true; }
        if (importer.importLights) { importer.importLights = false; reimport = true; }
        if (reimport)
            importer.SaveAndReimport();

        GameObject source = AssetDatabase.LoadAssetAtPath<GameObject>(BlendPath);
        if (source == null)
        {
            Debug.LogError($"[AOT AttackTitan] Model AssetDatabase'den yüklenemedi: {BlendPath}");
            return;
        }

        EnsureDir(MaterialsDir);
        EnsureDir(AnimsDstDir);
        EnsureDir(OutputDir);

        // Build dedicated Humanoid animation copies (does NOT touch enemy Titan Generic assets)
        AnimationClip idleClip = CopyAndImportHumanoidClip("TitanIdle.fbx", loopTime: true);
        AnimationClip runClip = CopyAndImportHumanoidClip("Strut Walking.fbx", loopTime: true);
        AnimationClip punchLeftClip = CopyAndImportHumanoidClip("PunchingLeft.fbx", loopTime: false);
        AnimationClip punchRightClip = CopyAndImportHumanoidClip("PunchingRight.fbx", loopTime: false);
        AnimationClip jumpClip = CopyAndImportErenJumpClip();

        AnimatorController ctrl = BuildAttackTitanController(idleClip, runClip, punchLeftClip, punchRightClip, jumpClip);

        Material bodyMat = GetOrCreateUrpMaterial(
            $"{MaterialsDir}/ErenTitan_Body.mat",
            $"{TexturesDir}/BaseColor_Body.png",
            $"{TexturesDir}/Emission.png",
            smoothness: 0.24f);

        Material hairMat = GetOrCreateUrpMaterial(
            $"{MaterialsDir}/ErenTitan_Hair.mat",
            $"{TexturesDir}/Hair_Color_Texture.png",
            null,
            smoothness: 0.18f);

        GameObject instance = UnityEngine.Object.Instantiate(source);
        instance.name = "ErenTitan";
        instance.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        instance.transform.localScale = Vector3.one;

        // Remove leftover non-character objects (Camera, Sun, Empty)
        var toRemove = new System.Collections.Generic.List<GameObject>();
        foreach (Transform t in instance.GetComponentsInChildren<Transform>(true))
        {
            if (t == null || t == instance.transform) continue;
            if (t.name == "Camera" || t.name == "Sun" || t.name == "Empty")
                toRemove.Add(t.gameObject);
        }
        for (int i = 0; i < toRemove.Count; i++)
            UnityEngine.Object.DestroyImmediate(toRemove[i]);

        // Assign Body & Hair URP materials
        foreach (Renderer r in instance.GetComponentsInChildren<Renderer>(true))
        {
            string n = r.name.ToLowerInvariant();
            if (n.Contains("hair")) r.sharedMaterial = hairMat;
            else r.sharedMaterial = bodyMat;
        }

        // Bind HairMesh to Head bone so hair always follows head rotation
        Transform headBone = null;
        Transform hairObj = null;
        Animator anim = instance.GetComponentInChildren<Animator>(true);
        if (anim != null && anim.isHuman)
            headBone = anim.GetBoneTransform(HumanBodyBones.Head);

        foreach (Transform t in instance.GetComponentsInChildren<Transform>(true))
        {
            if (headBone == null && t.name.Equals("Head", System.StringComparison.OrdinalIgnoreCase))
                headBone = t;
            if (hairObj == null && t.name.Equals("HairMesh", System.StringComparison.OrdinalIgnoreCase))
                hairObj = t;
        }
        if (hairObj != null && headBone != null && hairObj.parent != headBone)
            hairObj.SetParent(headBone, true);

        // Configure Animator cleanly (no root motion fighting CharacterController)
        if (anim != null)
        {
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            if (ctrl != null)
                anim.runtimeAnimatorController = ctrl;
        }

        // Scale proportionally to 15.0m Attack Titan height and align feet to Y = 0
        Bounds bounds = ComputeBounds(instance);
        float rawH = Mathf.Max(0.1f, bounds.size.y);
        float scale = TargetHeight / rawH;
        instance.transform.localScale = Vector3.one * scale;

        Bounds scaledBounds = ComputeBounds(instance);
        instance.transform.position = new Vector3(0f, -scaledBounds.min.y, 0f);

        GameObject saved = PrefabUtility.SaveAsPrefabAsset(instance, OutputPrefabPath);
        UnityEngine.Object.DestroyImmediate(instance);
        AssetDatabase.SaveAssets();

        if (saved != null)
            Debug.Log($"[AOT AttackTitan] Hazır! Prefab + Humanoid Animator oluşturuldu: {OutputPrefabPath} " +
                      $"(boy: {TargetHeight:F1}m, ölçek: {scale:F3}, Idle={idleClip != null}, Run={runClip != null}, " +
                      $"PunchL={punchLeftClip != null}, PunchR={punchRightClip != null})");
        else
            Debug.LogError("[AOT AttackTitan] Prefab kaydedilemedi.");
    }

    private static AnimationClip CopyAndImportHumanoidClip(string fileName, bool loopTime)
    {
        string srcPath = $"{AnimsSrcDir}/{fileName}";
        string dstPath = $"{AnimsDstDir}/HT_{fileName}";

        if (!File.Exists(srcPath))
        {
            Debug.LogWarning($"[AOT AttackTitan] Kaynak animasyon bulunamadı: {srcPath}");
            return null;
        }

        if (!File.Exists(dstPath))
        {
            AssetDatabase.CopyAsset(srcPath, dstPath);
            AssetDatabase.Refresh();
        }

        ModelImporter imp = AssetImporter.GetAtPath(dstPath) as ModelImporter;
        if (imp != null)
        {
            bool changed = false;
            if (imp.animationType != ModelImporterAnimationType.Human)
            {
                imp.animationType = ModelImporterAnimationType.Human;
                imp.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                changed = true;
            }
            if (!imp.importAnimation)
            {
                imp.importAnimation = true;
                changed = true;
            }

            // Configure loop and bake feet height into pose so Titan doesn't float/sink
            ModelImporterClipAnimation[] clips = imp.clipAnimations;
            if (clips == null || clips.Length == 0)
                clips = imp.defaultClipAnimations;

            if (clips != null && clips.Length > 0)
            {
                for (int i = 0; i < clips.Length; i++)
                {
                    if (clips[i].loopTime != loopTime) { clips[i].loopTime = loopTime; changed = true; }
                    if (!clips[i].lockRootHeightY) { clips[i].lockRootHeightY = true; changed = true; }
                    if (!clips[i].keepOriginalPositionY) { clips[i].keepOriginalPositionY = false; changed = true; }
                    if (!clips[i].lockRootPositionXZ) { clips[i].lockRootPositionXZ = true; changed = true; }
                    if (!clips[i].lockRootRotation) { clips[i].lockRootRotation = true; changed = true; }
                }
                if (changed)
                    imp.clipAnimations = clips;
            }

            if (changed)
                imp.SaveAndReimport();
        }

        Object[] assets = AssetDatabase.LoadAllAssetsAtPath(dstPath);
        for (int i = 0; i < assets.Length; i++)
        {
            if (assets[i] is AnimationClip clip && !clip.name.StartsWith("__preview__"))
                return clip;
        }
        return null;
    }

    private static AnimationClip CopyAndImportErenJumpClip()
    {
        const string srcPath = "Assets/Eren/aotwa-eren-yeager/Animations Eren/Jumping.fbx";
        string dstPath = $"{AnimsDstDir}/HT_Jumping.fbx";

        if (!File.Exists(srcPath))
        {
            Debug.LogWarning($"[AOT AttackTitan] Eren Jumping.fbx bulunamadı: {srcPath}");
            return null;
        }

        if (!File.Exists(dstPath))
        {
            AssetDatabase.CopyAsset(srcPath, dstPath);
            AssetDatabase.Refresh();
        }

        ModelImporter imp = AssetImporter.GetAtPath(dstPath) as ModelImporter;
        if (imp != null)
        {
            bool changed = false;
            if (imp.animationType != ModelImporterAnimationType.Human)
            {
                imp.animationType = ModelImporterAnimationType.Human;
                imp.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                changed = true;
            }
            if (!imp.importAnimation)
            {
                imp.importAnimation = true;
                changed = true;
            }

            ModelImporterClipAnimation[] clips = imp.clipAnimations;
            if (clips == null || clips.Length == 0)
                clips = imp.defaultClipAnimations;

            if (clips != null && clips.Length > 0)
            {
                for (int i = 0; i < clips.Length; i++)
                {
                    if (!Mathf.Approximately(clips[i].firstFrame, 28f) ||
                        !Mathf.Approximately(clips[i].lastFrame, 82f) ||
                        clips[i].loopTime ||
                        !clips[i].lockRootHeightY ||
                        !clips[i].lockRootPositionXZ ||
                        !clips[i].lockRootRotation ||
                        clips[i].keepOriginalPositionY ||
                        clips[i].keepOriginalPositionXZ ||
                        clips[i].keepOriginalOrientation ||
                        clips[i].heightFromFeet)
                    {
                        clips[i].firstFrame = 28f;
                        clips[i].lastFrame = 82f;
                        clips[i].loopTime = false;
                        clips[i].lockRootHeightY = true;
                        clips[i].lockRootPositionXZ = true;
                        clips[i].lockRootRotation = true;
                        clips[i].keepOriginalPositionY = false;
                        clips[i].keepOriginalPositionXZ = false;
                        clips[i].keepOriginalOrientation = false;
                        clips[i].heightFromFeet = false;
                        changed = true;
                    }
                }
                if (changed)
                    imp.clipAnimations = clips;
            }

            if (changed)
                imp.SaveAndReimport();
        }

        Object[] assets = AssetDatabase.LoadAllAssetsAtPath(dstPath);
        for (int i = 0; i < assets.Length; i++)
        {
            if (assets[i] is AnimationClip clip && !clip.name.StartsWith("__preview__"))
                return clip;
        }
        return null;
    }

    private static AnimatorController BuildAttackTitanController(
        AnimationClip idleClip,
        AnimationClip runClip,
        AnimationClip punchLeftClip,
        AnimationClip punchRightClip,
        AnimationClip jumpClip)
    {
        if (File.Exists(ControllerPath))
            AssetDatabase.DeleteAsset(ControllerPath);

        AnimatorController ctrl = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
        ctrl.AddParameter("IsWalking", AnimatorControllerParameterType.Bool);
        ctrl.AddParameter("IsGrounded", AnimatorControllerParameterType.Bool);
        ctrl.AddParameter("LeftPunch", AnimatorControllerParameterType.Trigger);
        ctrl.AddParameter("RightPunch", AnimatorControllerParameterType.Trigger);
        ctrl.AddParameter("Jump", AnimatorControllerParameterType.Trigger);

        AnimatorStateMachine sm = ctrl.layers[0].stateMachine;
        AnimatorState idle = sm.AddState("Idle", new Vector3(280, 120, 0));
        idle.motion = idleClip;
        sm.defaultState = idle;

        AnimatorState run = sm.AddState("Run", new Vector3(280, 20, 0));
        run.motion = runClip;
        run.speed = 1.45f; // Energetic continuous Attack Titan run cadence

        AnimatorState punchL = sm.AddState("PunchLeft", new Vector3(40, -70, 0));
        punchL.motion = punchLeftClip;
        punchL.speed = 1.35f;

        AnimatorState punchR = sm.AddState("PunchRight", new Vector3(520, -70, 0));
        punchR.motion = punchRightClip;
        punchR.speed = 1.35f;

        AnimatorState jump = sm.AddState("Jumping", new Vector3(280, -140, 0));
        jump.motion = jumpClip;
        jump.speed = 1.05f;

        // Idle <-> Run
        var toRun = idle.AddTransition(run);
        toRun.hasExitTime = false;
        toRun.duration = 0.14f;
        toRun.AddCondition(AnimatorConditionMode.If, 0f, "IsWalking");

        var toIdle = run.AddTransition(idle);
        toIdle.hasExitTime = false;
        toIdle.duration = 0.18f;
        toIdle.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsWalking");

        // AnyState -> Jumping (Eren Yeager's real Humanoid Mixamo jump clip, frames 28-82!)
        if (jumpClip != null)
        {
            var anyToJump = sm.AddAnyStateTransition(jump);
            anyToJump.hasExitTime = false;
            anyToJump.canTransitionToSelf = false;
            anyToJump.duration = 0.10f;
            anyToJump.AddCondition(AnimatorConditionMode.If, 0f, "Jump");

            var jumpToRun = jump.AddTransition(run);
            jumpToRun.hasExitTime = true;
            jumpToRun.exitTime = 0.85f;
            jumpToRun.duration = 0.16f;
            jumpToRun.AddCondition(AnimatorConditionMode.If, 0f, "IsWalking");

            var jumpToIdle = jump.AddTransition(idle);
            jumpToIdle.hasExitTime = true;
            jumpToIdle.exitTime = 0.85f;
            jumpToIdle.duration = 0.18f;
            jumpToIdle.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsWalking");
        }

        // AnyState -> PunchLeft / PunchRight (works while standing OR running!)
        var anyToPunchL = sm.AddAnyStateTransition(punchL);
        anyToPunchL.hasExitTime = false;
        anyToPunchL.canTransitionToSelf = false;
        anyToPunchL.duration = 0.08f;
        anyToPunchL.AddCondition(AnimatorConditionMode.If, 0f, "LeftPunch");

        var anyToPunchR = sm.AddAnyStateTransition(punchR);
        anyToPunchR.hasExitTime = false;
        anyToPunchR.canTransitionToSelf = false;
        anyToPunchR.duration = 0.08f;
        anyToPunchR.AddCondition(AnimatorConditionMode.If, 0f, "RightPunch");

        // Punch exit -> Idle or Run smoothly
        var pLToRun = punchL.AddTransition(run);
        pLToRun.hasExitTime = true;
        pLToRun.exitTime = 0.88f;
        pLToRun.duration = 0.14f;
        pLToRun.AddCondition(AnimatorConditionMode.If, 0f, "IsWalking");

        var pLToIdle = punchL.AddTransition(idle);
        pLToIdle.hasExitTime = true;
        pLToIdle.exitTime = 0.88f;
        pLToIdle.duration = 0.16f;
        pLToIdle.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsWalking");

        var pRToRun = punchR.AddTransition(run);
        pRToRun.hasExitTime = true;
        pRToRun.exitTime = 0.88f;
        pRToRun.duration = 0.14f;
        pRToRun.AddCondition(AnimatorConditionMode.If, 0f, "IsWalking");

        var pRToIdle = punchR.AddTransition(idle);
        pRToIdle.hasExitTime = true;
        pRToIdle.exitTime = 0.88f;
        pRToIdle.duration = 0.16f;
        pRToIdle.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsWalking");

        EditorUtility.SetDirty(ctrl);
        AssetDatabase.SaveAssets();
        return ctrl;
    }

    private static Material GetOrCreateUrpMaterial(string path, string baseTexPath, string emissionTexPath, float smoothness)
    {
        Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (existing != null) return existing;

        Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material mat = new Material(shader);

        Texture2D baseTex = AssetDatabase.LoadAssetAtPath<Texture2D>(baseTexPath);
        if (baseTex != null)
        {
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", baseTex);
            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", baseTex);
        }

        if (!string.IsNullOrEmpty(emissionTexPath))
        {
            Texture2D emTex = AssetDatabase.LoadAssetAtPath<Texture2D>(emissionTexPath);
            if (emTex != null && mat.HasProperty("_EmissionMap"))
            {
                mat.SetTexture("_EmissionMap", emTex);
                mat.SetColor("_EmissionColor", Color.white * 1.4f);
                mat.EnableKeyword("_EMISSION");
            }
        }

        if (mat.HasProperty("_Smoothness"))
            mat.SetFloat("_Smoothness", smoothness);

        AssetDatabase.CreateAsset(mat, path);
        return mat;
    }

    private static Bounds ComputeBounds(GameObject root)
    {
        Renderer[] rs = root.GetComponentsInChildren<Renderer>(true);
        if (rs.Length == 0) return new Bounds(Vector3.zero, Vector3.one);
        Bounds b = rs[0].bounds;
        for (int i = 1; i < rs.Length; i++)
            b.Encapsulate(rs[i].bounds);
        return b;
    }

    private static void EnsureDir(string assetDir)
    {
        if (!AssetDatabase.IsValidFolder(assetDir))
        {
            Directory.CreateDirectory(assetDir);
            AssetDatabase.Refresh();
        }
    }
}
#endif
